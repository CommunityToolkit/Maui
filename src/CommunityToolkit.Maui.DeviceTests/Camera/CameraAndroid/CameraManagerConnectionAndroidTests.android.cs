using System.Runtime.Versioning;
using Android.Content.PM;
using Android.Runtime;
using AndroidX.Camera.Core;
using AndroidX.Camera.Extensions;
using AndroidX.Camera.View;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Maui.Views;
using CameraInfo = CommunityToolkit.Maui.Core.CameraInfo;
using ICameraProvider = CommunityToolkit.Maui.Core.ICameraProvider;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.CameraManagerAndroid)]
[Collection(TestCollections.PermanentAndroidGrants)]
public class CameraManagerConnectionAndroidTests : CameraAndroidTestBase
{
	[Fact]
	public void ConstructorThrowsCameraExceptionWhenTheMauiContextHasNoAndroidContext()
	{
		SetupBuilder();

		var exception = Assert.Throws<CameraException>(() => new CameraManager(new TestMauiContext(MauiContext, null), new CameraView(), new StubCameraProvider(), () => { }));

		Assert.Equal("Unable to retrieve Context", exception.Message);
	}

	[Fact]
	public async Task ConstructorAcceptsAnAndroidContextThatIsNotAnActivity()
	{
		SetupBuilder();
		CameraManager? manager = null;

		await InvokeOnMainThreadAsync(() =>
		{
			manager = new CameraManager(new TestMauiContext(MauiContext, Android.App.Application.Context), new CameraView(), new StubCameraProvider(), () => { });
			RegisterCleanup(manager.Dispose);
		});

		Assert.NotNull(manager);
	}

	[Fact]
	public async Task CreatePlatformViewReturnsAFitCenterPreviewViewInTheActivity()
	{
		SetupBuilder();
		var session = await CreateSessionAsync();

		var previewView = session.PreviewView!;

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Equal(PreviewView.ScaleType.FitCenter, previewView.GetScaleType());
			Assert.Same(AppContext, previewView.Context);
		});
	}

	[Fact]
	[SupportedOSPlatform("android26.0")]
	public async Task ACroppedPreviewStaysInsideItsView()
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(26))
		{
			throw new SkipException("PixelCopy needs Android 8 (API 26) or later.");
		}

		SetupBuilder();

		await RunWithStreamingSessionAsync(async session =>
		{
			// Arrange
			const int previewSize = 240;
			const int margin = 20;
			var previewView = session.PreviewView!;
			var parent = (Android.Views.ViewGroup)previewView.Parent!;
			// MAUI's layouts do not clip their children
			parent.SetClipChildren(false);
			parent.SetBackgroundColor(Android.Graphics.Color.Magenta);
			previewView.LayoutParameters = new Android.Widget.FrameLayout.LayoutParams(previewSize, previewSize) { Gravity = Android.Views.GravityFlags.Center };
			await AssertionExtensions.AssertEventually(() => previewView.Width == previewSize && previewView.Height == previewSize, 5000, 20, "The preview was not resized.");

			// Act
			session.View.PreviewAspect = Aspect.AspectFill;
			session.Manager.UpdatePreviewAspect();

			// Assert: the picture is larger than the view, so only clipping keeps it off the parent
			await AssertionExtensions.AssertEventually(() => IsViewfinderLargerThan(previewView, previewSize), 10000, 20, "The viewfinder never grew beyond the preview's bounds.");
			for (var frame = 0; frame < 3; frame++)
			{
				await WaitForNextFrameAsync(previewView);
			}

			var location = new int[2];
			previewView.GetLocationInWindow(location);
			using var area = new Android.Graphics.Rect(location[0] - margin, location[1] - margin, location[0] + previewSize + margin, location[1] + previewSize + margin);
			Android.Graphics.Bitmap? copiedArea = null;
			await AssertionExtensions.AssertEventuallyAsync(async () => (copiedArea = await CopyWindowAreaAsync(area)) is not null, 10000, 50, "Android never copied the window.");
			using var bitmap = copiedArea ?? throw new InvalidOperationException("Android never copied the window.");
			var middle = bitmap.Width / 2;
			var last = bitmap.Width - 1;
			foreach (var (side, x, y) in new[] { ("left", 0, middle), ("right", last, middle), ("top", middle, 0), ("bottom", middle, last) })
			{
				var pixel = new Android.Graphics.Color(bitmap.GetPixel(x, y));
				Assert.True(pixel.R > 247 && pixel.G < 8 && pixel.B > 247, $"The preview drew over its parent at the {side}: ({pixel.R}, {pixel.G}, {pixel.B}).");
			}
		});
	}

	static bool IsViewfinderLargerThan(PreviewView previewView, int size) =>
		Enumerable.Range(0, previewView.ChildCount)
			.Select(previewView.GetChildAt)
			.OfType<Android.Views.View>()
			.Where(child => child is Android.Views.SurfaceView or Android.Views.TextureView)
			.Any(viewfinder => viewfinder.Width * viewfinder.ScaleX > size + 1 || viewfinder.Height * viewfinder.ScaleY > size + 1);

	static Task WaitForNextFrameAsync(Android.Views.View view)
	{
		var frameStartedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		view.PostOnAnimation(new Java.Lang.Runnable(() => frameStartedSource.TrySetResult()));
		return frameStartedSource.Task.WaitAsync(TimeSpan.FromSeconds(5));
	}

	[Fact]
	public async Task StreamingPreviewHoldsATextureViewAndNoSurfaceViewOnlyOnAndroid8Through12()
	{
		SetupBuilder();
		EnsureCameraPermissions();

		await RunWithSessionAsync(async session =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);
			await WaitUntilCameraIsStreamingAsync(session);

			var previewView = session.PreviewView!;
			var expectsATextureView = ExpectedDefaultImplementationMode == PreviewView.ImplementationMode.Compatible;
			var (surfaceViewCount, textureViewCount) = await InvokeOnMainThreadAsync(() => (CountDescendants<Android.Views.SurfaceView>(previewView), CountDescendants<Android.Views.TextureView>(previewView)));

			if (expectsATextureView)
			{
				Assert.Equal(0, surfaceViewCount);
				Assert.Equal(1, textureViewCount);
			}
			else
			{
				Assert.Equal(1, surfaceViewCount + textureViewCount);
			}
		});
	}

	[Fact]
	public async Task AdoptedPreviewViewKeepsTheImplementationModeOfTheApp()
	{
		SetupBuilder();
		var session = await CreateSessionAsync(createPlatformView: false);
		PreviewView? previewViewOfTheApp = null;

		await InvokeOnMainThreadAsync(() =>
		{
			previewViewOfTheApp = new PreviewView(AppContext);
			previewViewOfTheApp.SetImplementationMode(PreviewView.ImplementationMode.Performance ?? throw new InvalidOperationException("AndroidX has no Performance mode."));
			session.Manager.AdoptPlatformView(previewViewOfTheApp);
		});

		var mode = await InvokeOnMainThreadAsync(() => previewViewOfTheApp!.GetImplementationMode());

		Assert.Equal(PreviewView.ImplementationMode.Performance, mode);
	}

	internal static int CountDescendants<TView>(Android.Views.View view) where TView : Android.Views.View
	{
		var count = view is TView ? 1 : 0;
		if (view is Android.Views.ViewGroup group)
		{
			for (var index = 0; index < group.ChildCount; index++)
			{
				count += CountDescendants<TView>(group.GetChildAt(index)!);
			}
		}

		return count;
	}

	[Fact]
	public async Task CreatePlatformViewEnablesTheOrientationListenerAndDisposeDisablesIt()
	{
		SetupBuilder();
		var registeredBefore = await CountOrientationListenersOfThisAppAsync();

		var session = await CreateSessionAsync();

		await AssertionExtensions.AssertEventuallyAsync(async () => await CountOrientationListenersOfThisAppAsync() == registeredBefore + 1, 10000, 100,
			"CreatePlatformView never registered an orientation listener with the sensor service.");

		await InvokeOnMainThreadAsync(session.Manager.Dispose);

		// Disposing the managed listener alone would leave the Java listener registered, so disable has to remove it.
		await AssertionExtensions.AssertEventuallyAsync(async () => await CountOrientationListenersOfThisAppAsync() == registeredBefore, 10000, 100,
			"Dispose left the orientation listener registered with the sensor service.");
	}

	[Fact]
	public async Task CreatePlatformViewDoesNotOpenAnyCamera()
	{
		SetupBuilder();
		var session = await CreateSessionAsync();

		await SettleUiThreadAsync();

		Assert.False(IsStreaming(session.PreviewView!));
		await AssertEveryCameraIsClosedAsync();
	}

	[Fact]
	public async Task CreatePlatformViewOffTheUiThreadThrowsIllegalStateException()
	{
		SetupBuilder();
		var session = await CreateSessionAsync(createPlatformView: false);

		// PreviewView.setScaleType insists on the main thread.
		var exception = Assert.Throws<Java.Lang.IllegalStateException>(() => session.Manager.CreatePlatformView());

		Assert.Contains("main thread", exception.Message);
	}

	[Fact]
	public async Task ConnectCameraBindsPreviewAndImageCaptureAndOpensTheSelectedCamera()
	{
		SetupBuilder();
		EnsureCameraPermissions();

		await RunWithSessionAsync(async session =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);

			var selected = session.View.SelectedCamera;
			Assert.NotNull(selected);
			await WaitUntilCameraIsStreamingAsync(session);
			await WaitForNativeCameraStateAsync(selected.DeviceId, "OPEN");
			Assert.Equal(1, session.LoadedCount);
			Assert.True(await IsNativelyBoundAsync(session.Native<Preview>("cameraPreview")!));
			Assert.True(await IsNativelyBoundAsync(session.Native<ImageCapture>("imageCapture")!));
			Assert.False(await IsNativelyBoundAsync(session.Native<AndroidX.Camera.Video.VideoCapture>("videoCapture")!));
			// The emulators offer only one quality, so a recording can not show that the recorder asks CameraX for the highest one.
			Assert.Contains("name=HIGHEST", session.Native<AndroidX.Camera.Video.Recorder>("videoRecorder")!.QualitySelector!.ToString());
			foreach (var other in session.Provider.AvailableCameras!.Where(camera => camera.DeviceId != selected.DeviceId))
			{
				await AssertCameraIsClosedAsync(other.DeviceId);
			}
		});
	}

	[Fact]
	public async Task ConnectCameraSelectsTheFirstAvailableCameraWhenNoneIsSelected()
	{
		SetupBuilder();
		EnsureCameraPermissions();

		await RunWithSessionAsync(async session =>
		{
			Assert.Null(session.View.SelectedCamera);
			Assert.Null(session.Provider.AvailableCameras);

			await session.ConnectAsync().WaitAsync(CameraTimeout);

			Assert.NotNull(session.Provider.AvailableCameras);
			Assert.Equal(session.Provider.AvailableCameras[0].DeviceId, session.View.SelectedCamera?.DeviceId);
			await WaitUntilCameraIsStreamingAsync(session);
		});
	}

	[Fact]
	public async Task ConnectCameraKeepsTheCameraThatIsAlreadySelected()
	{
		SetupBuilder();
		EnsureCameraPermissions();
		var cameras = await GetRealCamerasAsync();
		DeviceTestCapabilities.Require(DeviceTestCapabilities.SecondCamera, cameras.Count >= 2, "Needs two cameras to tell the selected one from the first one; this device has one.");

		await RunWithSessionAsync(async session =>
		{
			await session.Provider.RefreshAvailableCameras(CancellationToken.None);
			var second = session.Provider.AvailableCameras![1];
			session.View.SelectedCamera = second;

			await session.ConnectAsync().WaitAsync(CameraTimeout);

			Assert.Same(second, session.View.SelectedCamera);
			await WaitForNativeCameraStateAsync(second.DeviceId, "OPEN");
			await AssertCameraIsClosedAsync(session.Provider.AvailableCameras[0].DeviceId);
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ConnectCameraRefreshesTheProviderOnlyWhenItHasNoCameras(bool providerKnowsTheCameras)
	{
		SetupBuilder();
		EnsureCameraPermissions();
		var cameras = await GetRealCamerasAsync();
		var provider = new StubCameraProvider
		{
			AvailableCameras = providerKnowsTheCameras ? cameras : null,
			CamerasAfterRefresh = cameras
		};

		await RunWithSessionAsync(async session =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);

			Assert.Equal(providerKnowsTheCameras ? 0 : 1, provider.RefreshCount);
			Assert.Equal(cameras[0].DeviceId, session.View.SelectedCamera?.DeviceId);
			await WaitUntilCameraIsStreamingAsync(session);
		}, provider);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ConnectCameraRaisesErrorOccurredWhenNoCameraIsAvailable(bool providerHasAnEmptyList)
	{
		SetupBuilder();
		var provider = new StubCameraProvider { AvailableCameras = providerHasAnEmptyList ? [] : null, CamerasAfterRefresh = null };
		var session = await CreateSessionAsync(provider);
		using var errors = new CameraErrorRecorder(session.View);

		await session.Manager.ConnectCamera(CancellationToken.None);

		var exception = Assert.IsType<CameraException>(Assert.Single(errors.Errors));
		Assert.Equal("Couldn't connect to camera; no cameras available", exception.Message);
		Assert.Null(session.View.SelectedCamera);
		Assert.Equal(providerHasAnEmptyList ? 0 : 1, provider.RefreshCount);
		Assert.Equal(0, session.LoadedCount);
	}

	[Fact]
	public async Task ConnectCameraWithoutAPlatformViewBindsNothing()
	{
		SetupBuilder();
		EnsureCameraPermissions();
		var session = await CreateSessionAsync(createPlatformView: false);

		await session.Manager.UpdateCaptureResolution(Size.Zero, CancellationToken.None);
		await session.Manager.ConnectCamera(CancellationToken.None).WaitAsync(CameraTimeout);
		await SettleUiThreadAsync();

		Assert.Equal(0, session.LoadedCount);
		await AssertEveryCameraIsClosedAsync();
	}

	[Fact]
	public async Task ConnectCameraTwiceBuildsNewUseCasesAndBindsThem()
	{
		SetupBuilder();
		EnsureCameraPermissions();

		await RunWithSessionAsync(async session =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);
			var firstPreview = session.Native<Preview>("cameraPreview");
			var firstImageCapture = session.Native<ImageCapture>("imageCapture");
			var firstVideoCapture = session.Native<AndroidX.Camera.Video.VideoCapture>("videoCapture");

			await session.Manager.ConnectCamera(CancellationToken.None).WaitAsync(CameraTimeout);

			var preview = session.Native<Preview>("cameraPreview")!;
			var imageCapture = session.Native<ImageCapture>("imageCapture")!;
			Assert.NotSame(firstPreview, preview);
			Assert.NotSame(firstImageCapture, imageCapture);
			Assert.NotSame(firstVideoCapture, session.Native<AndroidX.Camera.Video.VideoCapture>("videoCapture"));
			Assert.True(await IsNativelyBoundAsync(preview));
			Assert.True(await IsNativelyBoundAsync(imageCapture));
			Assert.Equal(2, session.LoadedCount);
			await WaitUntilCameraIsStreamingAsync(session);
		});
	}

	[Fact]
	public async Task ConnectCameraWithACancelledTokenThrowsOperationCanceledExceptionBeforeAskingTheProviderForCameras()
	{
		SetupBuilder();
		var provider = new StubCameraProvider { CamerasAfterRefresh = await GetRealCamerasAsync() };
		var session = await CreateSessionAsync(provider);
		using var cancellation = new CancellationTokenSource();
		await cancellation.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.Manager.ConnectCamera(cancellation.Token));

		Assert.Null(session.View.SelectedCamera);
		Assert.Equal(0, session.LoadedCount);
		await AssertEveryCameraIsClosedAsync();
	}

	[Fact]
	public async Task ConnectCameraCancelledWhileConnectingEndsQuietly()
	{
		SetupBuilder();
		EnsureCameraPermissions();

		// Reading the real cameras initializes CameraX, so the listener of ConnectCamera is posted to the UI thread at once.
		var provider = new StubCameraProvider { AvailableCameras = await GetRealCamerasAsync() };

		await RunWithSessionAsync(async session =>
		{
			await session.Manager.UpdateCaptureResolution(Size.Zero, CancellationToken.None);
			using var errors = new CameraErrorRecorder(session.View);
			using var cancellation = new CancellationTokenSource();

			// The CameraX listener is posted to the UI thread, so the cancellation (same message) comes first.
			var connect = session.Manager.ConnectCamera(cancellation.Token);
			cancellation.Cancel();

			await connect.WaitAsync(CameraTimeout);
			Assert.Empty(errors.Errors);

			// The listener still runs, with the cancelled token, and must not let anything escape: an escape fails the test when it ends
			// (see ConnectCameraCancelledWhileConnectingDoesNotLetAnExceptionEscapeFromTheCameraXListener).
			await SettleUiThreadAsync();
		}, provider);
	}

	[Fact]
	public async Task ConnectCameraCancelledWhileConnectingDoesNotLetAnExceptionEscapeFromTheCameraXListener()
	{
		SetupBuilder();
		EnsureCameraPermissions();
		var provider = new StubCameraProvider { AvailableCameras = await GetRealCamerasAsync() };

		await RunWithSessionAsync(async session =>
		{
			await session.Manager.UpdateCaptureResolution(Size.Zero, CancellationToken.None);
			using var cancellation = new CancellationTokenSource();

			var connect = session.Manager.ConnectCamera(cancellation.Token);
			cancellation.Cancel();
			await connect.WaitAsync(CameraTimeout);
			await SettleUiThreadAsync();

			Assert.Empty(UnhandledAsyncVoidExceptions);
		}, provider);
	}

	// The preconditions of the use cases are the capture resolution (CameraViewHandler maps it before the camera connects), the camera
	// executor (CreatePlatformView creates it) and a Context that is a LifecycleOwner (CameraX binds the camera to one). The guards
	// themselves are tested in CameraManagerGuardAndroidTests.
	[Theory]
	[InlineData("previewResolutionSelector")]
	[InlineData("cameraExecutor")]
	[InlineData("lifecycleOwner")]
	public async Task ConnectCameraWithoutAPreconditionOfTheUseCasesReportsItsExceptionAndLetsNothingEscape(string missing)
	{
		SetupBuilder();
		EnsureCameraPermissions();

		// Reading the real cameras initializes CameraX, so the listener of ConnectCamera runs within a few UI-thread messages.
		var provider = new StubCameraProvider { AvailableCameras = await GetRealCamerasAsync() };
		var session = await CreateSessionAsync(provider, missing is "lifecycleOwner" ? new TestMauiContext(MauiContext, Android.App.Application.Context) : null);
		if (missing is not "previewResolutionSelector")
		{
			await session.Manager.UpdateCaptureResolution(Size.Zero, CancellationToken.None);
		}

		if (missing is "cameraExecutor")
		{
			SetPrivateField(session.Manager, "cameraExecutor", null);
		}

		using var errors = new CameraErrorRecorder(session.View);
		var connect = session.Manager.ConnectCamera(CancellationToken.None);

		await AssertionExtensions.AssertEventually(() => connect.IsCompleted || UnhandledAsyncVoidExceptions.Count > 0, 30000, 50,
			"ConnectCamera neither completed nor did anything escape from its CameraX listener.");
		await SettleUiThreadAsync();

		Assert.Empty(UnhandledAsyncVoidExceptions);
		Assert.True(connect.IsCompleted, "ConnectCamera did not complete although its CameraX listener failed.");
		await connect;
		var exception = Assert.Single(errors.Errors);
		if (missing is "lifecycleOwner")
		{
			Assert.IsType<InvalidCastException>(exception, exactMatch: false);
		}
		else
		{
			Assert.Equal(missing, Assert.IsType<ArgumentNullException>(exception, exactMatch: false).ParamName);
		}

		Assert.Equal(0, session.LoadedCount);
		await AssertEveryCameraIsClosedAsync();
	}

	[Fact]
	public async Task DisposeWhileConnectingDoesNotLetAnExceptionEscapeFromTheCameraXListener()
	{
		SetupBuilder();
		EnsureCameraPermissions();
		var cameras = await GetRealCamerasAsync();
		var provider = new StubCameraProvider { AvailableCameras = cameras };
		var session = await CreateSessionAsync(provider);
		await session.Manager.UpdateCaptureResolution(Size.Zero, CancellationToken.None);

		await InvokeOnMainThreadAsync(() =>
		{
			_ = session.Manager.ConnectCamera(CancellationToken.None);
			session.Manager.Dispose();
		});
		await SettleUiThreadAsync();

		Assert.Empty(UnhandledAsyncVoidExceptions);
	}

	// A handler that is disconnected while its camera connects (the page closed at once) releases the manager before CameraX answers. The view
	// is gone, so the connection ends like a cancelled one: before, ConnectCamera reported the ObjectDisposedException of the released manager
	// through ErrorOccurred, which an app shows for a page that the user already left.
	[Fact]
	public async Task DisposeWhileConnectingEndsTheConnectionQuietly()
	{
		SetupBuilder();
		EnsureCameraPermissions();
		var cameras = await GetRealCamerasAsync();
		var provider = new StubCameraProvider { AvailableCameras = cameras };
		var session = await CreateSessionAsync(provider);
		await session.Manager.UpdateCaptureResolution(Size.Zero, CancellationToken.None);
		using var errors = new CameraErrorRecorder(session.View);
		Task? connect = null;

		await InvokeOnMainThreadAsync(() =>
		{
			connect = session.Manager.ConnectCamera(CancellationToken.None);
			session.Manager.Dispose();
		});
		await connect!.WaitAsync(CameraTimeout);
		await SettleUiThreadAsync();

		Assert.Empty(errors.Errors);
		Assert.Equal(0, session.LoadedCount);
	}

	[Fact]
	public async Task DisconnectDoesNotStopTheCamera()
	{
		SetupBuilder();

		await RunWithStreamingSessionAsync(async session =>
		{
			session.Manager.Disconnect();
			await SettleUiThreadAsync();

			Assert.Equal("OPEN", await GetNativeCameraStateAsync(session.View.SelectedCamera!.DeviceId));
			Assert.True(IsStreaming(session.PreviewView!));
			Assert.True(await IsNativelyBoundAsync(session.CameraPreview));
			Assert.True(await IsNativelyBoundAsync(session.ImageCapture));
		});
	}

	[Fact]
	public async Task StopCameraPreviewUnbindsTheUseCasesAndClosesTheCamera()
	{
		SetupBuilder();
		EnsureCameraPermissions();

		await RunWithSessionAsync(async session =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);
			await WaitUntilCameraIsStreamingAsync(session);
			var preview = session.Native<Preview>("cameraPreview")!;
			var imageCapture = session.Native<ImageCapture>("imageCapture")!;

			session.Manager.StopCameraPreview();

			Assert.False(await IsNativelyBoundAsync(preview));
			Assert.False(await IsNativelyBoundAsync(imageCapture));
			await WaitForCameraClosedAsync(session.View.SelectedCamera!.DeviceId);
			await AssertionExtensions.AssertEventually(() => !IsStreaming(session.PreviewView!), 30000, 100, "The preview kept streaming after StopCameraPreview.");
		});
	}

	[Fact]
	public async Task StopCameraPreviewBeforeConnectingDoesNothing()
	{
		SetupBuilder();
		var session = await CreateSessionAsync();

		var exception = await InvokeOnMainThreadAsync(() => Record.Exception(session.Manager.StopCameraPreview));

		Assert.Null(exception);
		await AssertEveryCameraIsClosedAsync();
	}

	[Fact]
	public async Task StopCameraPreviewOffTheUiThreadThrowsIllegalStateException()
	{
		SetupBuilder();
		EnsureCameraPermissions();

		await RunWithSessionAsync(async session =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);

			// ProcessCameraProvider.unbindAll insists on the main thread.
			var exception = await Assert.ThrowsAsync<Java.Lang.IllegalStateException>(() => Task.Run(session.Manager.StopCameraPreview));
			Assert.Contains("main thread", exception.Message);
		});
	}

	[Fact]
	public async Task StartCameraPreviewRestartsAStoppedPreview()
	{
		SetupBuilder();
		EnsureCameraPermissions();

		await RunWithSessionAsync(async session =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);
			await WaitUntilCameraIsStreamingAsync(session);
			session.Manager.StopCameraPreview();
			await WaitForCameraClosedAsync(session.View.SelectedCamera!.DeviceId);

			await session.Manager.StartCameraPreview(CancellationToken.None).WaitAsync(CameraTimeout);

			Assert.Equal(2, session.LoadedCount);
			Assert.True(await IsNativelyBoundAsync(session.Native<Preview>("cameraPreview")!));
			Assert.True(await IsNativelyBoundAsync(session.Native<ImageCapture>("imageCapture")!));
			await WaitUntilCameraIsStreamingAsync(session);
			await WaitForNativeCameraStateAsync(session.View.SelectedCamera!.DeviceId, "OPEN");
		});
	}

	[Fact]
	public async Task StartCameraPreviewWithACancelledTokenThrowsOperationCanceledExceptionAndKeepsTheCameraClosed()
	{
		SetupBuilder();

		await RunWithStreamingSessionAsync(async session =>
		{
			var cameraId = session.View.SelectedCamera!.DeviceId;
			session.Manager.StopCameraPreview();
			await WaitForCameraClosedAsync(cameraId);
			var loadedBefore = session.LoadedCount;
			using var cancellation = new CancellationTokenSource();
			await cancellation.CancelAsync();

			// The stopped session has to be bound again, which waits for CameraX with the token (CameraView.StartCameraPreview(token)).
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.Manager.StartCameraPreview(cancellation.Token));

			Assert.Equal(loadedBefore, session.LoadedCount);
			Assert.False(await IsNativelyBoundAsync(session.CameraPreview));
			await AssertEveryCameraIsClosedAsync();

			// Selecting a camera only restarts a running preview, so it does not open the stopped one.
			await session.Manager.UpdateCurrentCamera(session.View.SelectedCamera, CancellationToken.None).AsTask().WaitAsync(CameraTimeout);
			await SettleUiThreadAsync();
			Assert.Equal(loadedBefore, session.LoadedCount);
			await AssertEveryCameraIsClosedAsync();

			await session.Manager.StartCameraPreview(CancellationToken.None).WaitAsync(CameraTimeout);
			Assert.Equal(loadedBefore + 1, session.LoadedCount);
			await WaitUntilCameraIsStreamingAsync(session);
		});
	}

	[Fact]
	public async Task StartCameraPreviewBindsAgainWhenOnlyTheImageCaptureWasUnbound()
	{
		SetupBuilder();

		await RunWithStreamingSessionAsync(async session =>
		{
			var provider = await GetNativeCameraProviderAsync();
			provider.Unbind(session.ImageCapture);
			Assert.True(provider.IsBound(session.CameraPreview));
			Assert.False(provider.IsBound(session.ImageCapture));
			var loadedBefore = session.LoadedCount;

			await session.Manager.StartCameraPreview(CancellationToken.None).WaitAsync(CameraTimeout);

			Assert.True(await IsNativelyBoundAsync(session.CameraPreview));
			Assert.True(await IsNativelyBoundAsync(session.ImageCapture));
			Assert.Equal(loadedBefore + 1, session.LoadedCount);
			await WaitUntilCameraIsStreamingAsync(session);
		});
	}

	[Fact]
	public async Task StartCameraPreviewWhileTheUseCasesAreBoundDoesNotRebindTheCamera()
	{
		SetupBuilder();
		EnsureCameraPermissions();

		await RunWithSessionAsync(async session =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);
			await WaitUntilCameraIsStreamingAsync(session);
			var provider = await GetNativeCameraProviderAsync();
			var preview = session.Native<Preview>("cameraPreview")!;

			// A rebind unbinds everything and waits for CameraX before binding again, so the task could not be complete here.
			var start = session.Manager.StartCameraPreview(CancellationToken.None);

			Assert.True(start.IsCompletedSuccessfully);
			Assert.True(provider.IsBound(preview));
			Assert.Equal(2, session.LoadedCount);
		});
	}

	// CameraX runs one focus and metering action per camera and fails the running one as soon as another one starts
	// ("Cancelled by another startFocusAndMetering()"), which is how the test sees the toolkit's request: its own action, started right
	// before StartCameraPreview, is cancelled by the toolkit's action.
	[Fact]
	public async Task StartCameraPreviewStartsAFocusAndMeteringActionOnTheCamera()
	{
		SetupBuilder();

		await RunWithStreamingSessionAsync(async session =>
		{
			var camera = session.Native<ICamera>("camera")!;
			var previewView = session.PreviewView!;
			var point = previewView.MeteringPointFactory!.CreatePoint(previewView.Width / 2f, previewView.Height / 2f, 0.1f);
			var probe = new FocusMeteringAction.Builder(point).DisableAutoCancel()!.Build()!;
			Skip.IfNot(camera.CameraInfo!.IsFocusMeteringSupported(probe),
				"The camera supports no AF, AE or AWB metering region, so CameraX rejects every focus and metering action.");

			// The probe is started first, in the same UI-thread message that starts the preview: CameraX handles both requests in this order,
			// long before a capture result could complete the first one. The bound session is not bound again, so nothing else can end the test's action.
			var probeOutcome = ObserveFailureAsync(camera.CameraControl!.StartFocusAndMetering(probe)!);
			var start = session.Manager.StartCameraPreview(CancellationToken.None);

			Assert.True(start.IsCompletedSuccessfully, "StartCameraPreview bound the camera again although its use cases were bound.");
			var failure = await probeOutcome.WaitAsync(CameraTimeout)
				?? throw new Xunit.Sdk.XunitException("The test's focus and metering action completed: StartCameraPreview started no action of its own.");
			Assert.Equal("Cancelled by another startFocusAndMetering()", failure.Message);
		});
	}

	// CameraX 1.5 answers startFocusAndMetering only after its camera thread ran a task, and that thread can hang in CameraDevice.close():
	// the start must not hold the UI thread while the camera thread is stuck.
	[Fact]
	public async Task StartCameraPreviewDoesNotBlockTheUiThreadWhileTheCameraThreadIsStuck()
	{
		SetupBuilder();
		var cameraThread = new GatedExecutor();
		await ConfigureCameraXToUseAsync(cameraThread);

		await RunWithStreamingSessionAsync(async session =>
		{
			var cameraId = session.View.SelectedCamera!.DeviceId;
			await InvokeOnMainThreadAsync(session.Manager.StopCameraPreview);
			await WaitForCameraClosedAsync(cameraId);

			cameraThread.Close();
			var uiThreadStaysFree = Task.Run(() => PingTheUiThreadWhileTheCameraThreadIsStuckAsync(cameraThread));

			var start = session.Manager.StartCameraPreview(CancellationToken.None);

			Assert.True(await uiThreadStaysFree, "The UI thread did not answer a ping within 2 s: StartCameraPreview blocked it while the camera thread was stuck.");
			await start.WaitAsync(CameraTimeout);
			await WaitUntilCameraIsStreamingAsync(session);
		});
	}

	// The gate stays shut for a fixed window, so a block that starts late in the preview start (after its main-executor hops) is still caught.
	// It is opened from a pool thread, so a start that blocks the UI thread cannot keep it shut and wedge the run.
	static async Task<bool> PingTheUiThreadWhileTheCameraThreadIsStuckAsync(GatedExecutor cameraThread)
	{
		try
		{
			var stuckWindow = System.Diagnostics.Stopwatch.StartNew();
			while (stuckWindow.Elapsed < TimeSpan.FromSeconds(5))
			{
				var uiThreadAnswered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				new Android.OS.Handler(Android.OS.Looper.MainLooper!).Post(() => uiThreadAnswered.TrySetResult());
				if (await Task.WhenAny(uiThreadAnswered.Task, Task.Delay(2000)) != uiThreadAnswered.Task)
				{
					return false;
				}

				await Task.Delay(50);
			}

			return true;
		}
		finally
		{
			cameraThread.Open();
		}
	}

	// CameraX reports a failed initialization through the future that EnableModes reads in a listener on the UI thread: the exception escaped
	// from that listener and terminated the app, and the rebind never completed.
	[Fact]
	public async Task SetExtensionModeThrowsTheErrorOfCameraXWhenCameraXCanNotInitialize()
	{
		SetupBuilder();
		Skip.IfNot(AppContext.PackageManager?.HasSystemFeature(PackageManager.FeatureCamera) is true,
			"Needs a device that declares a back camera (android.hardware.camera): CameraX only fails to initialize when it misses a camera that the device declares.");

		await RunWithStreamingSessionAsync(async session =>
		{
			await MakeCameraXFailToInitializeAsync();

			var exception = await Assert.ThrowsAsync<Java.Util.Concurrent.ExecutionException>(
				() => session.Manager.SetExtensionMode(ExtensionMode.None, CancellationToken.None).WaitAsync(CameraTimeout));

			var initializationException = Assert.IsType<InitializationException>(exception.Cause);
			Assert.IsType<CameraUnavailableException>(initializationException.Cause);
		});
	}

	// Shutting down and then configuring is how CameraX's own tests reconfigure it. The cleanup shuts CameraX down once more, so that the next
	// test starts it with its default configuration again.
	async Task ConfigureCameraXToUseAsync(Java.Util.Concurrent.IExecutor cameraExecutor)
	{
		var native = await GetNativeCameraProviderAsync();
		RegisterCleanup(() => native.ShutdownAsync());

		await InvokeOnMainThreadAsync(() => WaitForFutureAsync(native.ShutdownAsync()));
		var configuration = CameraXConfig.Builder.FromConfig(AndroidX.Camera.Camera2.Camera2Config.DefaultConfig())!.SetCameraExecutor(cameraExecutor)!;
		AndroidX.Camera.Lifecycle.ProcessCameraProvider.ConfigureInstance(configuration.Build()!);
	}

	sealed class GatedExecutor : Java.Lang.Object, Java.Util.Concurrent.IExecutor
	{
		readonly Lock gate = new();
		readonly List<Java.Lang.IRunnable> held = [];
		bool isOpen = true;

		public void Execute(Java.Lang.IRunnable? command)
		{
			if (command is null)
			{
				return;
			}

			lock (gate)
			{
				if (!isOpen)
				{
					held.Add(command);
					return;
				}
			}

			ThreadPool.QueueUserWorkItem(_ => command.Run());
		}

		public void Close()
		{
			lock (gate)
			{
				isOpen = false;
			}
		}

		public void Open()
		{
			List<Java.Lang.IRunnable> released;
			lock (gate)
			{
				isOpen = true;
				released = [.. held];
				held.Clear();
			}

			foreach (var command in released)
			{
				ThreadPool.QueueUserWorkItem(_ => command.Run());
			}
		}
	}

	static Task<Java.Lang.Throwable?> ObserveFailureAsync(Google.Common.Util.Concurrent.IListenableFuture future)
	{
		var outcome = new TaskCompletionSource<Java.Lang.Throwable?>(TaskCreationOptions.RunContinuationsAsynchronously);
		future.AddListenerOnMainThread(AppContext, () =>
		{
			try
			{
				future.Get();
				outcome.TrySetResult(null);
			}
			catch (Java.Util.Concurrent.ExecutionException ex)
			{
				outcome.TrySetResult(ex.Cause);
			}
			catch (Exception ex)
			{
				outcome.TrySetException(ex);
			}
		});

		return outcome.Task;
	}

	[Fact]
	public async Task StartCameraPreviewBeforeConnectingDoesNothing()
	{
		SetupBuilder();
		EnsureCameraPermissions();
		var withoutPlatformView = await CreateSessionAsync(createPlatformView: false);
		var withPlatformView = await CreateSessionAsync();

		await withoutPlatformView.Manager.StartCameraPreview(CancellationToken.None);
		await withPlatformView.Manager.StartCameraPreview(CancellationToken.None);
		await SettleUiThreadAsync();

		Assert.Equal(0, withoutPlatformView.LoadedCount);
		Assert.Equal(0, withPlatformView.LoadedCount);
		Assert.Null(withPlatformView.View.SelectedCamera);
		await AssertEveryCameraIsClosedAsync();
	}

	[Theory]
	[InlineData("cameraPreview")]
	[InlineData("imageCapture")]
	public async Task StartCameraPreviewDoesNothingWhenAUseCaseIsMissing(string missingUseCase)
	{
		SetupBuilder();
		EnsureCameraPermissions();

		await RunWithSessionAsync(async session =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);
			var loadedBefore = session.LoadedCount;
			var original = GetPrivateField<object>(session.Manager, missingUseCase);
			SetPrivateField(session.Manager, missingUseCase, null);

			try
			{
				await session.Manager.StartCameraPreview(CancellationToken.None).WaitAsync(CameraTimeout);

				Assert.Equal(loadedBefore, session.LoadedCount);
			}
			finally
			{
				// The manager must find its use cases again to unbind them (and close the camera) when the test ends.
				SetPrivateField(session.Manager, missingUseCase, original);
			}
		});
	}

	[Fact]
	public async Task StartCameraPreviewSelectsTheFirstCameraWhenTheSelectionWasCleared()
	{
		SetupBuilder();
		EnsureCameraPermissions();

		await RunWithSessionAsync(async session =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);
			await WaitUntilCameraIsStreamingAsync(session);
			session.View.SelectedCamera = null;

			await session.Manager.StartCameraPreview(CancellationToken.None).WaitAsync(CameraTimeout);

			Assert.Equal(session.Provider.AvailableCameras![0].DeviceId, session.View.SelectedCamera?.DeviceId);
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task StartCameraPreviewRaisesErrorOccurredWhenNoCameraIsAvailableAnymore(bool providerHasNoList)
	{
		SetupBuilder();
		EnsureCameraPermissions();
		var provider = new StubCameraProvider { AvailableCameras = await GetRealCamerasAsync() };

		await RunWithSessionAsync(async session =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);
			await WaitUntilCameraIsStreamingAsync(session);
			provider.AvailableCameras = providerHasNoList ? null : [];
			session.View.SelectedCamera = null;

			var exception = await CameraErrorRecorder.AssertReportsAsync<CameraException>(session.View, () => session.Manager.StartCameraPreview(CancellationToken.None));

			Assert.Equal("No camera available on device", exception.Message);
		}, provider);
	}

	[Fact]
	public async Task StartCameraPreviewWithoutACameraSelectorRaisesErrorOccurred()
	{
		SetupBuilder();
		EnsureCameraPermissions();

		await RunWithSessionAsync(async session =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);
			session.Manager.StopCameraPreview();
			session.View.SelectedCamera = new CameraInfo("Selector-less camera", "no-selector", CameraPosition.Rear, false, 1, 1, [], null!);

			var exception = await CameraErrorRecorder.AssertReportsAsync<CameraException>(session.View, () => session.Manager.StartCameraPreview(CancellationToken.None));

			Assert.Equal("Unable to retrieve CameraSelector", exception.Message);
		});
	}

	[Fact]
	public async Task StartCameraPreviewOfACameraThatCanNotBeBoundRaisesErrorOccurred()
	{
		SetupBuilder();

		await RunWithStreamingSessionAsync(async session =>
		{
			session.Manager.StopCameraPreview();
			session.View.SelectedCamera = CreateCameraThatCanNotBeBound();
			var loadedBefore = session.LoadedCount;
			using var errors = new CameraErrorRecorder(session.View);

			await session.Manager.StartCameraPreview(CancellationToken.None).WaitAsync(CameraTimeout);

			Assert.IsType<Java.Lang.IllegalArgumentException>(Assert.Single(errors.Errors), exactMatch: false);
			Assert.Equal(loadedBefore, session.LoadedCount);
		});
	}

	[Fact]
	public async Task StartCameraPreviewOfACameraThatCanNotBeBoundLeavesThePreviewStartedForTheNextSelectedCamera()
	{
		SetupBuilder();

		await RunWithStreamingSessionAsync(async session =>
		{
			var valid = session.View.SelectedCamera ?? throw new InvalidOperationException("The connected session has no selected camera.");
			session.Manager.StopCameraPreview();
			session.View.SelectedCamera = CreateCameraThatCanNotBeBound();
			using var errors = new CameraErrorRecorder(session.View);
			await session.Manager.StartCameraPreview(CancellationToken.None).WaitAsync(CameraTimeout);
			Assert.Single(errors.Errors);
			// CameraX publishes OPEN again only for a camera that went through CLOSED (see WaitUntilCameraIsStreamingAsync)
			await WaitForNativeCameraStateAsync(valid.DeviceId, "CLOSED");
			var loadedBefore = session.LoadedCount;

			session.View.SelectedCamera = valid;
			await session.Manager.UpdateCurrentCamera(valid, CancellationToken.None).AsTask().WaitAsync(CameraTimeout);

			Assert.Equal(loadedBefore + 1, session.LoadedCount);
			await WaitForNativeCameraStateAsync(valid.DeviceId, "OPEN");
			await WaitUntilCameraIsStreamingAsync(session);
		});
	}

	// Android kills the app when a granted runtime permission is revoked, so the manager's Context denies it. The start that a resume of the
	// activity retries once the app has the permission is tested in CameraPermissionResumeAndroidTests.
	[Fact]
	public async Task StartCameraPreviewWithoutTheCameraPermissionRaisesErrorOccurredAndLeavesThePreviewStopped()
	{
		SetupBuilder();
		EnsureCameraPermissions();
		var cameras = await GetRealCamerasAsync();
		var provider = new StubCameraProvider { AvailableCameras = cameras };
		var context = new ConfigurableContext(AppContext);
		context.DeniedPermissions.Add(CameraPermission);

		await RunWithSessionAsync(async session =>
		{
			using var errors = new CameraErrorRecorder(session.View);

			await session.ConnectAsync().WaitAsync(CameraTimeout);

			var exception = Assert.IsType<CameraException>(Assert.Single(errors.Errors));
			Assert.Equal("Camera permission is not granted. Please enable it in the app settings.", exception.Message);
			Assert.Equal(0, session.LoadedCount);
			Assert.False(GetPrivateField<bool>(session.Manager, "isInitialized"));
			Assert.False(await IsNativelyBoundAsync(session.CameraPreview));
			await AssertEveryCameraIsClosedAsync();

			session.View.SelectedCamera = cameras[^1];
			await session.Manager.UpdateCurrentCamera(cameras[^1], CancellationToken.None).AsTask().WaitAsync(CameraTimeout);
			await SettleUiThreadAsync();
			Assert.Equal(0, session.LoadedCount);
			await AssertEveryCameraIsClosedAsync();

			context.DeniedPermissions.Clear();
			await session.Manager.StartCameraPreview(CancellationToken.None).WaitAsync(CameraTimeout);

			Assert.Single(errors.Errors);
			Assert.Equal(1, session.LoadedCount);
			await WaitForNativeCameraStateAsync(cameras[^1].DeviceId, "OPEN");
			await WaitUntilCameraIsStreamingAsync(session);
		}, provider, new TestMauiContext(MauiContext, context));
	}

	[Fact]
	public async Task UpdateCurrentCameraWithNullDoesNothing()
	{
		SetupBuilder();
		EnsureCameraPermissions();

		await RunWithSessionAsync(async session =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);
			await WaitUntilCameraIsStreamingAsync(session);
			var provider = await GetNativeCameraProviderAsync();
			var preview = session.Native<Preview>("cameraPreview")!;

			var update = session.Manager.UpdateCurrentCamera(null, CancellationToken.None);

			Assert.True(update.IsCompletedSuccessfully);
			Assert.True(provider.IsBound(preview));
			Assert.Equal(1, session.LoadedCount);
		});
	}

	[Fact]
	public async Task UpdateCurrentCameraBeforeTheCameraWasStartedDoesNotStartThePreview()
	{
		SetupBuilder();
		EnsureCameraPermissions();
		var cameras = await GetRealCamerasAsync();
		var session = await CreateSessionAsync();

		await session.Manager.UpdateCurrentCamera(cameras[0], CancellationToken.None);
		await SettleUiThreadAsync();

		Assert.Equal(0, session.LoadedCount);
		await AssertEveryCameraIsClosedAsync();
	}

	[Fact]
	public async Task UpdateCurrentCameraAfterTheCameraWasStoppedDoesNotRestartThePreview()
	{
		SetupBuilder();
		EnsureCameraPermissions();

		await RunWithSessionAsync(async session =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);
			await WaitUntilCameraIsStreamingAsync(session);
			session.Manager.StopCameraPreview();
			await WaitForCameraClosedAsync(session.View.SelectedCamera!.DeviceId);

			await session.Manager.UpdateCurrentCamera(session.View.SelectedCamera, CancellationToken.None);
			await SettleUiThreadAsync();

			Assert.Equal(1, session.LoadedCount);
			await AssertEveryCameraIsClosedAsync();
		});
	}

	[Fact]
	public async Task UpdateCurrentCameraSwitchesTheNativeCamera()
	{
		SetupBuilder();
		EnsureCameraPermissions();
		var cameras = await GetRealCamerasAsync();
		DeviceTestCapabilities.Require(DeviceTestCapabilities.SecondCamera, cameras.Count >= 2, "Needs two cameras to switch between; this device has one.");

		await RunWithSessionAsync(async session =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);
			await WaitUntilCameraIsStreamingAsync(session);
			var first = session.View.SelectedCamera!;
			var other = session.Provider.AvailableCameras!.First(camera => camera.DeviceId != first.DeviceId);
			session.View.SelectedCamera = other;

			await session.Manager.UpdateCurrentCamera(other, CancellationToken.None).AsTask().WaitAsync(CameraTimeout);

			Assert.Equal(2, session.LoadedCount);
			await WaitForNativeCameraStateAsync(other.DeviceId, "OPEN");
			await WaitForCameraClosedAsync(first.DeviceId);
			await WaitUntilCameraIsStreamingAsync(session);
		});
	}

	[Fact]
	public async Task UpdateCurrentCameraToACameraThatCanNotBeBoundThrowsTheIllegalArgumentExceptionOfCameraX()
	{
		SetupBuilder();

		await RunWithStreamingSessionAsync(async session =>
		{
			var unbindable = CreateCameraThatCanNotBeBound();
			session.View.SelectedCamera = unbindable;
			var loadedBefore = session.LoadedCount;

			// BindToLifecycle finds no camera for the selector (the manager has already unbound the running camera then).
			await Assert.ThrowsAnyAsync<Java.Lang.IllegalArgumentException>(() => session.Manager.UpdateCurrentCamera(unbindable, CancellationToken.None).AsTask().WaitAsync(CameraTimeout));

			Assert.Equal(loadedBefore, session.LoadedCount);
		});
	}

	// The failed switch to a camera that can not be bound (for example an unplugged USB camera) leaves the preview started: when the app
	// selects a valid camera again, the manager opens it.
	[Fact]
	public async Task UpdateCurrentCameraToAValidCameraAfterOneThatCanNotBeBoundOpensTheValidCamera()
	{
		SetupBuilder();

		await RunWithStreamingSessionAsync(async session =>
		{
			var valid = session.View.SelectedCamera!;
			var unbindable = CreateCameraThatCanNotBeBound();
			session.View.SelectedCamera = unbindable;
			await Assert.ThrowsAnyAsync<Java.Lang.IllegalArgumentException>(() => session.Manager.UpdateCurrentCamera(unbindable, CancellationToken.None).AsTask().WaitAsync(CameraTimeout));
			var loadedBefore = session.LoadedCount;

			// The failed bind leaves the valid camera OPENED internally; CameraX publishes OPEN again only for a camera that went through CLOSED.
			await WaitForNativeCameraStateAsync(valid.DeviceId, "CLOSED");

			session.View.SelectedCamera = valid;
			await session.Manager.UpdateCurrentCamera(valid, CancellationToken.None).AsTask().WaitAsync(CameraTimeout);

			Assert.Equal(loadedBefore + 1, session.LoadedCount);
			Assert.True(await IsNativelyBoundAsync(session.CameraPreview));
			Assert.True(await IsNativelyBoundAsync(session.ImageCapture));
			await WaitForNativeCameraStateAsync(valid.DeviceId, "OPEN");
			await WaitUntilCameraIsStreamingAsync(session);
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DisposeBeforeConnectingIsSafeAndRepeatable(bool withPlatformView)
	{
		SetupBuilder();
		var session = await CreateSessionAsync(createPlatformView: withPlatformView);

		var exception = await InvokeOnMainThreadAsync(() => Record.Exception(() =>
		{
			session.Manager.Dispose();
			session.Manager.Dispose();
		}));

		Assert.Null(exception);
		await AssertEveryCameraIsClosedAsync();
	}

	// The page closes while the camera is being bound again (a new extension mode, capture resolution or camera): Dispose runs while
	// RebindCamera waits for the CameraX futures of EnableModes. The rebind has to end without binding the use cases of the disposed
	// manager, which would open the camera again with nothing left to close it.
	[Fact]
	public async Task DisposeWhileARebindWaitsForCameraXEndsTheRebindWithoutOpeningTheCamera()
	{
		SetupBuilder();

		await RunWithStreamingSessionAsync(async session =>
		{
			var cameraId = session.View.SelectedCamera!.DeviceId;

			// One UI-thread message: the CameraX listeners the rebind waits for can only run after Dispose.
			var rebind = session.Manager.SetExtensionMode(AndroidX.Camera.Extensions.ExtensionMode.None, CancellationToken.None);
			Assert.False(rebind.IsCompleted, "SetExtensionMode completed without waiting for CameraX.");
			session.Manager.Dispose();

			var exception = await Record.ExceptionAsync(() => rebind.WaitAsync(CameraTimeout));
			Assert.True(exception is null or ObjectDisposedException or OperationCanceledException, $"The rebind failed with {exception}");
			await SettleUiThreadAsync();

			Assert.Null(GetPrivateField<object>(session.Manager, "camera"));
			await WaitForCameraClosedAsync(cameraId);
			await AssertEveryCameraIsClosedAsync();
		});
	}

	[Fact]
	public async Task CameraCommandsAfterDisposeDoNothing()
	{
		SetupBuilder();

		await RunWithStreamingSessionAsync(async session =>
		{
			var cameraId = session.View.SelectedCamera!.DeviceId;
			session.Manager.Dispose();
			await WaitForCameraClosedAsync(cameraId);
			var loadedBefore = session.LoadedCount;

			// The manager still counts as initialized and the view still has its selected camera, but every native object the manager
			// would use is gone (SetExtensionMode returns because there is no ProcessCameraProvider any more).
			await session.Manager.StartCameraPreview(CancellationToken.None);
			session.Manager.StopCameraPreview();
			await session.Manager.UpdateCurrentCamera(session.View.SelectedCamera, CancellationToken.None);
			var extension = session.Manager.SetExtensionMode(AndroidX.Camera.Extensions.ExtensionMode.None, CancellationToken.None);
			Assert.True(extension.IsCompletedSuccessfully, "SetExtensionMode of a disposed manager waited for CameraX.");
			await SettleUiThreadAsync();

			Assert.Equal(loadedBefore, session.LoadedCount);
			Assert.Null(GetPrivateField<object>(session.Manager, "camera"));
			await AssertEveryCameraIsClosedAsync();
		});
	}

	[Fact]
	public async Task DisposeClosesTheCameraAndReleasesTheNativeObjects()
	{
		SetupBuilder();
		EnsureCameraPermissions();

		await RunWithSessionAsync(async session =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);
			await WaitUntilCameraIsStreamingAsync(session);
			var cameraId = session.View.SelectedCamera!.DeviceId;
			var streamState = session.PreviewView!.PreviewStreamState!;
			var nativeObjects = new[]
			{
				"camera", "cameraControl", "cameraPreview", "cameraExecutor", "imageCapture", "videoCapture", "videoRecorder",
				"imageCallback", "previewView", "processCameraProvider", "resolutionSelector", "resolutionFilter", "previewResolutionSelector",
				"previewResolutionFilter", "orientationListener"
			}.ToDictionary(name => name, name => GetPrivateField<Java.Lang.Object>(session.Manager, name));
			AotSafeAssert.All(nativeObjects, entry => Assert.NotNull(entry.Value));

			session.Manager.Dispose();

			await WaitForCameraClosedAsync(cameraId);
			await AssertionExtensions.AssertEventually(() => streamState.Value?.ToString() == "IDLE", 30000, 100, "The preview kept streaming after Dispose.");

			// CameraX's ProcessCameraProvider, camera and camera control are shared: every manager that binds to the same LifecycleOwner gets the
			// same managed peers, so they are only released (that they stay usable is asserted by
			// DisposeLeavesTheProcessCameraProviderThatEveryManagerSharesUsable, DisposingOneManagerDoesNotBreakAnotherManager and
			// DisposingOneManagerDoesNotBreakTheZoomAndTorchOfAnotherManager).
			AotSafeAssert.All(nativeObjects.Where(entry => !IsSharedCameraXObject(entry.Key)), entry => Assert.True(entry.Value!.Handle == IntPtr.Zero, $"{entry.Key} was not disposed."));
			Assert.All(nativeObjects.Keys, name => Assert.Null(GetPrivateField<object>(session.Manager, name)));
		});
	}

	[Fact]
	public async Task DisposeShutsTheCameraExecutorDown()
	{
		SetupBuilder();
		var session = await CreateSessionAsync();

		var (shutdownBefore, shutdownAfter) = await InvokeOnMainThreadAsync(() =>
		{
			var executor = session.Native<Java.Lang.Object>("cameraExecutor")!;

			// A global reference of the test keeps the Java executor reachable after Dispose released the managed peer.
			var reference = JNIEnv.NewGlobalRef(executor.Handle);
			try
			{
				var before = IsExecutorShutdown(reference);
				session.Manager.Dispose();
				return (before, IsExecutorShutdown(reference));
			}
			finally
			{
				JNIEnv.DeleteGlobalRef(reference);
			}
		});

		Assert.False(shutdownBefore);
		Assert.True(shutdownAfter, "Dispose left the camera executor running: its Java thread lives on.");
	}

	// The Recorder still finalizes recordings and releases its encoders on its executor after its VideoCapture is unbound, which the
	// camera executor rejects once Dispose shut it down. Recorder.getExecutor() returns only an executor that the app provided: without
	// one the Recorder runs on the I/O executor of CameraX.
	[Fact]
	public async Task RecorderDoesNotRunOnTheCameraExecutorThatDisposeShutsDown()
	{
		SetupBuilder();
		EnsureCameraPermissions();

		await RunWithSessionAsync(async session =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);

			var recorder = session.Native<AndroidX.Camera.Video.Recorder>("videoRecorder")!;
			Assert.Null(recorder.Executor);
		});
	}

	[Fact]
	public async Task DisposeLeavesTheProcessCameraProviderThatEveryManagerSharesUsable()
	{
		SetupBuilder();

		await RunWithStreamingSessionAsync(async session =>
		{
			var shared = await GetNativeCameraProviderAsync();

			session.Manager.Dispose();

			Assert.True(shared.Handle != IntPtr.Zero, "Dispose disposed the managed peer of the process-wide ProcessCameraProvider that every CameraManager shares.");
			Assert.NotEmpty(shared.AvailableCameraInfos);
		});
	}

	[Fact]
	public async Task DisposingOneManagerDoesNotBreakTheZoomAndTorchOfAnotherManager()
	{
		SetupBuilder();
		EnsureCameraPermissions();
		var first = await CreateSessionAsync();
		var second = await CreateSessionAsync();

		await HostAsync(async () =>
		{
			await first.ConnectAsync().WaitAsync(CameraTimeout);
			await WaitForStreamingAsync(first);

			// A second CameraView on the same camera binds to the same LifecycleOwner, so both managers share the camera objects.
			await second.ConnectAsync().WaitAsync(CameraTimeout);
			await WaitForStreamingAsync(second);
			second.Manager.Dispose();

			// CameraViewHandler maps a new ZoomFactor or IsTorchOn of the first CameraView to its manager at any time.
			var zoom = Record.Exception(() => first.Manager.UpdateZoom(1f));
			var torch = Record.Exception(() => first.Manager.UpdateIsTorchOn(false));

			Assert.True(zoom is null, $"UpdateZoom of the first manager failed after the second one was disposed: {zoom}");
			Assert.True(torch is null, $"UpdateIsTorchOn of the first manager failed after the second one was disposed: {torch}");
		}, first.PreviewView!, second.PreviewView!);
	}

	[Fact]
	public async Task DisposingOneManagerDoesNotBreakAnotherManager()
	{
		SetupBuilder();
		EnsureCameraPermissions();
		var first = await CreateSessionAsync();
		var second = await CreateSessionAsync();

		await HostAsync(async () =>
		{
			await first.ConnectAsync().WaitAsync(CameraTimeout);
			await WaitForStreamingAsync(first);

			// A second CameraView, for example on the next page, takes the camera over, so the first one has to start its preview again.
			await second.ConnectAsync().WaitAsync(CameraTimeout);
			await WaitForStreamingAsync(second);
			second.Manager.Dispose();

			await first.Manager.StartCameraPreview(CancellationToken.None).WaitAsync(CameraTimeout);
			Assert.True(await IsNativelyBoundAsync(first.ImageCapture));
			Assert.True(await IsNativelyBoundAsync(first.CameraPreview));
			await WaitForStreamingAsync(first);

			first.Manager.Dispose();
			Assert.Null(GetPrivateField<object>(first.Manager, "orientationListener"));
		}, first.PreviewView!, second.PreviewView!);
	}

	internal static bool IsSharedCameraXObject(string field) => field is "processCameraProvider" or "camera" or "cameraControl";

	[Fact]
	public async Task ManagerViewAndPreviewViewAreCollectedAfterDispose()
	{
		SetupBuilder();
		EnsureCameraPermissions();

		var (view, manager, previewView) = await CreateConnectAndDisposeAsync();
		await WaitForAllCamerasClosedAsync();

		await AssertCollectedAsync(("CameraView", view), ("CameraManager", manager), ("PreviewView", previewView));
	}

	async Task<(WeakReference View, WeakReference Manager, WeakReference PreviewView)> CreateConnectAndDisposeAsync()
	{
		WeakReference? view = null, manager = null, previewView = null;
		var session = await CreateSessionAsync(track: false);

		await HostAsync(async () =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);
			await WaitUntilCameraIsStreamingAsync(session);
			view = new WeakReference(session.View);
			manager = new WeakReference(session.Manager);
			previewView = new WeakReference(session.PreviewView);
			session.Manager.Dispose();
			(session.Provider as CameraProvider)?.Dispose();
		}, session.PreviewView!);

		MarkCameraSessionUsed();
		return (view!, manager!, previewView!);
	}
}