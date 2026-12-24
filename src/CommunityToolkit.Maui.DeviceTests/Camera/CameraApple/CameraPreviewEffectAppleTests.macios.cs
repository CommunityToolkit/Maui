using System.Runtime.CompilerServices;
using AVFoundation;
using CommunityToolkit.Maui.Core;
using CoreFoundation;
using CoreGraphics;
using CoreImage;
using CoreMedia;
using CoreVideo;
using Metal;
using MetalKit;
using ObjCRuntime;
using UIKit;

namespace CommunityToolkit.Maui.DeviceTests;

// Like CameraScenarioAppleTests, the manager attaches the effect to a FakeCaptureSession through the same private methods that a preview start and stop call.
[Category(TestCategory.CameraApple)]
[Collection(TestCollections.DisableParallelization)]
public class CameraPreviewEffectAppleTests : CameraHandlerTestBase
{
	[Fact]
	public async Task PreviewEffectWithoutAScenarioAddsItsOwnOutputAndAHiddenView()
	{
		await RunWithFakeSessionAsync((scope, session, previewView) =>
		{
			scope.View.PreviewEffect = new TestPreviewEffect();

			AttachPreviewEffect(scope.Manager, session);

			Assert.IsType<AVCaptureVideoDataOutput>(Assert.Single(session.Outputs));
			Assert.True(Assert.Single(previewView.Subviews.OfType<MTKView>()).Hidden);

			DetachPreviewEffect(scope.Manager);

			Assert.Empty(session.Outputs);
			Assert.Empty(previewView.Subviews.OfType<MTKView>());
		});
	}

	[Fact]
	public async Task PreviewEffectSharesTheFrameAnalysisOutput()
	{
		await RunWithFakeSessionAsync(async (scope, session, previewView) =>
		{
			var scenario = new CountingScenario { FrameFormat = CameraFrameFormat.Bgra8888 };
			scope.View.Scenario = scenario;
			scope.View.PreviewEffect = new TestPreviewEffect();

			AttachScenario(scope.Manager, session);
			AttachPreviewEffect(scope.Manager, session);

			var output = Assert.IsType<AVCaptureVideoDataOutput>(Assert.Single(session.Outputs));
			var receiver = GetPreviewFrameReceiver(scope.Manager) ?? throw new InvalidOperationException("The effect has no frame receiver.");
			using var pixels = CreateBgraPixelBuffer(64, 48);
			using var sampleBuffer = CreateSampleBuffer(pixels);
			var outputDelegate = output.SampleBufferDelegate as AVCaptureVideoDataOutputSampleBufferDelegate ?? throw new InvalidOperationException("The output has no delegate.");

			outputDelegate.DidOutputSampleBuffer(output, sampleBuffer, null!);

			using var received = receiver.TakeFrame();
			Assert.NotNull(received);
			await AssertHelpers.AssertEventually(() => scenario.AnalyzedFrameCount is 1, timeout: 5000, message: "The shared output did not deliver the frame to frame analysis.");
			DetachPreviewEffect(scope.Manager);
			DetachScenario(scope.Manager);
		});
	}

	[Fact]
	public async Task PreviewEffectNextToAPlatformScenarioAddsASecondOutput()
	{
		await RunWithFakeSessionAsync((scope, session, previewView) =>
		{
			var scenario = new VideoDataScenario();
			scope.View.Scenario = scenario;
			scope.View.PreviewEffect = new TestPreviewEffect();
			AttachScenario(scope.Manager, session);

			AttachPreviewEffect(scope.Manager, session);

			Assert.Equal(2, session.Outputs.Length);
			DetachPreviewEffect(scope.Manager);
			Assert.Same(scenario.Output, Assert.Single(session.Outputs));
			DetachScenario(scope.Manager);
		});
	}

	[Fact]
	public async Task PreviewEffectOutputThatTheSessionCannotAddIsReported()
	{
		await RunWithFakeSessionAsync((scope, session, previewView) =>
		{
			session.CanAddOutputResult = false;
			scope.View.PreviewEffect = new TestPreviewEffect();
			using var errors = new CameraErrorRecorder(scope.View);

			AttachPreviewEffect(scope.Manager, session);
			ReportPendingPreviewEffectFailure(scope.Manager);

			var error = Assert.IsType<CameraPreviewEffectException>(Assert.Single(errors.Errors));
			Assert.IsType<CameraException>(error.InnerException);
			Assert.Empty(session.Outputs);
			Assert.Empty(previewView.Subviews.OfType<MTKView>());
		});
	}

	[Fact]
	public async Task PreviewEffectPausesForARecordingOnIos15()
	{
		Skip.IfNot(OperatingSystem.IsIOS(), "Only iOS 15 pauses the effect while it records.");
		await RunWithFakeSessionAsync((scope, session, previewView) =>
		{
			using var olderOs = new AppleRuntimeOsVersionOverride(new Version(15, 5));
			scope.View.PreviewEffect = new TestPreviewEffect();
			scope.Access.VideoOutput = new AVCaptureMovieFileOutput();
			scope.Access.IsInitialized = true;
			session.IsRunning = true;
			using var errors = new CameraErrorRecorder(scope.View);

			AttachPreviewEffect(scope.Manager, session);
			ReportPendingPreviewEffectFailure(scope.Manager);

			Assert.Empty(session.Outputs);
			Assert.Empty(previewView.Subviews.OfType<MTKView>());
			Assert.Empty(errors.Errors);

			CleanupVideoRecordingResources(scope.Manager, null);

			Assert.IsType<AVCaptureVideoDataOutput>(Assert.Single(session.Outputs));
			Assert.Single(previewView.Subviews.OfType<MTKView>());
			DetachPreviewEffect(scope.Manager);
		});
	}

	[Fact]
	public async Task ChangingThePreviewEffectNextToFrameAnalysisDoesNotReconfigureTheRunningSession()
	{
		await RunWithFakeSessionAsync((scope, session, previewView) =>
		{
			scope.View.Scenario = new CountingScenario { FrameFormat = CameraFrameFormat.Bgra8888 };
			AttachScenario(scope.Manager, session);
			scope.Access.IsInitialized = true;
			session.IsRunning = true;
			var configurationsBefore = CountConfigurations(session);

			scope.View.PreviewEffect = new TestPreviewEffect();
			scope.Manager.UpdatePreviewEffect();

			Assert.Single(session.Outputs);
			Assert.Single(previewView.Subviews.OfType<MTKView>());

			scope.View.PreviewEffect = null;
			scope.Manager.UpdatePreviewEffect();

			Assert.Equal(configurationsBefore, CountConfigurations(session));
			Assert.Single(session.Outputs);
			Assert.Empty(previewView.Subviews.OfType<MTKView>());
			DetachScenario(scope.Manager);
		});
	}

	[Fact]
	public async Task ChangingThePreviewEffectWithoutFrameAnalysisReconfiguresTheRunningSessionOncePerChange()
	{
		await RunWithFakeSessionAsync((scope, session, previewView) =>
		{
			scope.Access.IsInitialized = true;
			session.IsRunning = true;
			var configurationsBefore = CountConfigurations(session);

			scope.View.PreviewEffect = new TestPreviewEffect();
			scope.Manager.UpdatePreviewEffect();

			Assert.Equal(configurationsBefore + 1, CountConfigurations(session));
			Assert.Single(session.Outputs);

			scope.View.PreviewEffect = null;
			scope.Manager.UpdatePreviewEffect();

			Assert.Equal(configurationsBefore + 2, CountConfigurations(session));
			Assert.Empty(session.Outputs);
			Assert.False(session.IsConfiguring);
		});
	}

	[Fact]
	public async Task AnEffectTurnedOnDuringARecordingWithoutAFrameAnalysisScenarioWaitsForTheRecordingToEnd()
	{
		await RunWithFakeSessionAsync((scope, session, previewView) =>
		{
			scope.Access.IsInitialized = true;
			session.IsRunning = true;
			scope.Access.VideoOutput = new AVCaptureMovieFileOutput();
			var configurationsBefore = CountConfigurations(session);

			scope.View.PreviewEffect = new TestPreviewEffect();
			scope.Manager.UpdatePreviewEffect();

			Assert.Equal(configurationsBefore, CountConfigurations(session));
			Assert.Empty(session.Outputs);
			Assert.Empty(previewView.Subviews.OfType<MTKView>());

			CleanupVideoRecordingResources(scope.Manager, null);

			Assert.IsType<AVCaptureVideoDataOutput>(Assert.Single(session.Outputs));
			Assert.Single(previewView.Subviews.OfType<MTKView>());

			scope.Access.VideoOutput = new AVCaptureMovieFileOutput();
			var configurationsBeforeRemoval = CountConfigurations(session);
			scope.View.PreviewEffect = null;
			scope.Manager.UpdatePreviewEffect();

			Assert.Equal(configurationsBeforeRemoval, CountConfigurations(session));
			Assert.Single(session.Outputs);
			Assert.Empty(previewView.Subviews.OfType<MTKView>());

			CleanupVideoRecordingResources(scope.Manager, null);

			Assert.Empty(session.Outputs);
		});
	}

	[Theory]
	[InlineData(Aspect.AspectFit)]
	[InlineData(Aspect.AspectFill)]
	public async Task PreviewEffectScalesThePictureLikeThePreviewBehindIt(Aspect previewAspect)
	{
		await RunWithFakeSessionAsync((scope, session, previewView) =>
		{
			// Arrange
			previewView.BackgroundColor = UIColor.Green;
			scope.View.PreviewEffect = new TestPreviewEffect();
			scope.View.PreviewAspect = previewAspect is Aspect.AspectFit ? Aspect.AspectFill : Aspect.AspectFit;
			scope.Manager.UpdatePreviewAspect();
			AttachPreviewEffect(scope.Manager, session);
			var renderer = GetPreviewEffectRenderer(scope.Manager) ?? throw new InvalidOperationException("The manager has no renderer.");
			using var bluePixels = CreateBgraPixelBuffer(4, 2);
			using var frame = CIImage.FromImageBuffer(bluePixels);
			var viewfinder = new CGRect(0, 0, 4, 4);

			// Act
			scope.View.PreviewAspect = previewAspect;
			scope.Manager.UpdatePreviewAspect();
			using var image = renderer.CreateViewfinderImage(frame, frame.Extent, viewfinder);

			// Assert
			// A 4 x 2 picture leaves the first and the last row of a 4 x 4 viewfinder to the bars, unless it fills the viewfinder
			string[] expectedRows = previewAspect is Aspect.AspectFit ? ["green", "blue", "blue", "green"] : ["blue", "blue", "blue", "blue"];
			AotSafeAssert.SequenceEqual(expectedRows, GetRowColors(image, viewfinder));
			DetachPreviewEffect(scope.Manager);
		});
	}

	static int CountConfigurations(FakeCaptureSession session) => session.Calls.Count(static call => call is "begin");

	[Fact]
	public async Task RendererAppliesTheEffectToReceivedFramesOnTheMainThread()
	{
		DeviceTestCapabilities.Require(DeviceTestCapabilities.Metal, MTLDevice.SystemDefault is not null, "Needs Metal.");
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var effect = new TestPreviewEffect();
			using var receiver = new PreviewFrameReceiver();
			var reporter = new CameraPreviewEffectFailureReporter(effect, _ => { });
			using var host = new UIView(new CGRect(0, 0, 320, 240));
			using var renderer = new PreviewEffectRenderer(MTLDevice.SystemDefault!, receiver, effect, reporter, 0, () => null);
			renderer.Attach(host);
			var metalView = renderer.View ?? throw new InvalidOperationException("The renderer has no view.");
			metalView.Paused = true;
			using var pixels = CreateBgraPixelBuffer(64, 48);
			receiver.ReceiveFrame(pixels);

			renderer.Draw(metalView);

			Assert.Equal(1, effect.ApplyCount);
			Assert.True(effect.AllCallsWereOnTheMainThread);
			AotSafeAssert.Equal(new CGSize(64, 48), effect.LastFrameSize);
			Assert.False(metalView.Hidden);
			renderer.Detach();
		});
	}

	[Theory]
	[InlineData(CameraFrameRotation.None, false)]
	[InlineData(CameraFrameRotation.Clockwise90Degrees, false)]
	[InlineData(CameraFrameRotation.Clockwise180Degrees, false)]
	[InlineData(CameraFrameRotation.Clockwise270Degrees, false)]
	[InlineData(CameraFrameRotation.None, true)]
	[InlineData(CameraFrameRotation.Clockwise90Degrees, true)]
	[InlineData(CameraFrameRotation.Clockwise180Degrees, true)]
	[InlineData(CameraFrameRotation.Clockwise270Degrees, true)]
	public void PreviewFrameOrientationTable(CameraFrameRotation rotation, bool isMirrored)
	{
		using var pixels = CreateBgraPixelBuffer(4, 2, redTopLeft: true);
		using var frame = CIImage.FromImageBuffer(pixels);
		var oriented = PreviewEffectRenderer.OrientPreviewFrame(frame, rotation, isMirrored);

		var extent = oriented.Extent;
		var expectedSize = rotation is CameraFrameRotation.Clockwise90Degrees or CameraFrameRotation.Clockwise270Degrees ? new CGSize(2, 4) : new CGSize(4, 2);
		AotSafeAssert.Equal(expectedSize, extent.Size);
		var (column, row) = FindRedPixel(oriented);
		AotSafeAssert.Equal(GetExpectedCorner(rotation, isMirrored), (column is 0 ? "left" : "right", row is 0 ? "top" : "bottom"));
	}

	[Fact]
	public async Task SwappingEffectsKeepsTheOutputAndView()
	{
		await RunWithFakeSessionAsync((scope, session, previewView) =>
		{
			var effectA = new TestPreviewEffect();
			var effectB = new TestPreviewEffect();
			scope.View.PreviewEffect = effectA;
			AttachPreviewEffect(scope.Manager, session);
			var metalView = Assert.Single(previewView.Subviews.OfType<MTKView>());
			var output = Assert.Single(session.Outputs);
			scope.Access.IsInitialized = true;
			session.IsRunning = true;

			scope.View.PreviewEffect = effectB;
			scope.Manager.UpdatePreviewEffect();

			Assert.Same(metalView, Assert.Single(previewView.Subviews.OfType<MTKView>()));
			Assert.Same(output, Assert.Single(session.Outputs));
			var queuedBefore = effectA.InvalidationSubscriberCount;
			Assert.Equal(0, queuedBefore);
			Assert.Equal(1, effectB.InvalidationSubscriberCount);
			DetachPreviewEffect(scope.Manager);
		});
	}

	[Fact]
	public async Task ThrowingApplyPreviewEffectHidesTheViewReportsOnceAndResumesAfterInvalidation()
	{
		DeviceTestCapabilities.Require(DeviceTestCapabilities.Metal, MTLDevice.SystemDefault is not null, "Needs Metal.");
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var effect = new TestPreviewEffect { Throws = true };
			var reports = new List<(CameraPreviewEffectException Exception, bool IsMainThread)>();
			using var receiver = new PreviewFrameReceiver();
			var reporter = new CameraPreviewEffectFailureReporter(effect, exception => reports.Add((exception, MainThread.IsMainThread)));
			using var host = new UIView(new CGRect(0, 0, 320, 240));
			using var renderer = new PreviewEffectRenderer(MTLDevice.SystemDefault!, receiver, effect, reporter, 0, () => null);
			renderer.Attach(host);
			var metalView = renderer.View ?? throw new InvalidOperationException("The renderer has no view.");
			metalView.Paused = true;
			using var pixels = CreateBgraPixelBuffer(64, 48);

			receiver.ReceiveFrame(pixels);
			renderer.Draw(metalView);
			receiver.ReceiveFrame(pixels);
			renderer.Draw(metalView);

			Assert.True(metalView.Hidden);
			await AssertHelpers.AssertEventually(() => reports.Count is 1, timeout: 5000, message: "The failure was not reported.");
			Assert.True(reports[0].IsMainThread);
			Assert.Equal(1, effect.ApplyCount);

			effect.Throws = false;
			await Task.Run(effect.Invalidate);
			await AssertHelpers.AssertEventually(() => !metalView.Paused, timeout: 5000, message: "The invalidation did not resume the view.");
			metalView.Paused = true;
			receiver.ReceiveFrame(pixels);
			renderer.Draw(metalView);

			Assert.Equal(2, effect.ApplyCount);
			Assert.False(metalView.Hidden);
			Assert.Single(reports);
			renderer.Detach();
		});
	}

	[Fact]
	public async Task DisposeLeavesNoViewOrSubscription()
	{
		await RunWithFakeSessionAsync((scope, session, previewView) =>
		{
			var effect = new TestPreviewEffect();
			scope.View.PreviewEffect = effect;
			AttachPreviewEffect(scope.Manager, session);
			Assert.Equal(1, effect.InvalidationSubscriberCount);
			var metalView = Assert.Single(previewView.Subviews.OfType<MTKView>());

			scope.Manager.Dispose();

			// The manager disposes the preview view, so the Metal view can only be told apart by its own release
			AotSafeAssert.Equal(NativeHandle.Zero, metalView.Handle);
			Assert.Empty(session.Outputs);
			Assert.Equal(0, effect.InvalidationSubscriberCount);
		});
	}

	[Fact]
	public async Task PreviewEffectThatOutlivesTheManagerDoesNotKeepTheViewAlive()
	{
		DeviceTestCapabilities.Require(DeviceTestCapabilities.Metal, MTLDevice.SystemDefault is not null, "Needs Metal.");
		SetupBuilder();
		var effectHeldByTheTest = new TestPreviewEffect();

		var viewReference = await InvokeOnMainThreadAsync(() => AttachAndReleaseAView(effectHeldByTheTest));

		await AssertHelpers.AssertEventually(() =>
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
			return !viewReference.IsAlive;
		}, timeout: 10000, message: "A preview effect that outlives the manager kept the camera view alive.");
		GC.KeepAlive(effectHeldByTheTest);
	}

	// Not inlined, so that no local of the test keeps the view alive
	[MethodImpl(MethodImplOptions.NoInlining)]
	WeakReference AttachAndReleaseAView(CameraPreviewEffect previewEffect)
	{
		using var scope = new AppleCameraManagerScope(MauiContext);
		scope.Manager.CreatePlatformView();
		var session = new FakeCaptureSession();
		scope.Access.CaptureSession = session;
		scope.View.SelectedCamera = AppleFakeCameras.WithoutCaptureDevice("fake-preview-effect-camera");
		scope.View.PreviewEffect = previewEffect;
		AttachPreviewEffect(scope.Manager, session);
		return new WeakReference(scope.View);
	}

	async Task RunWithFakeSessionAsync(Func<AppleCameraManagerScope, FakeCaptureSession, UIView, Task> test)
	{
		DeviceTestCapabilities.Require(DeviceTestCapabilities.Metal, MTLDevice.SystemDefault is not null, "Needs Metal.");
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			using var scope = new AppleCameraManagerScope(MauiContext);
			var previewView = scope.Manager.CreatePlatformView();
			previewView.Frame = new CGRect(0, 0, 320, 240);
			var session = new FakeCaptureSession();
			scope.Access.CaptureSession = session;
			scope.View.SelectedCamera = AppleFakeCameras.WithoutCaptureDevice("fake-preview-effect-camera");
			await test(scope, session, previewView);
		});
	}

	Task RunWithFakeSessionAsync(Action<AppleCameraManagerScope, FakeCaptureSession, UIView> test) =>
		RunWithFakeSessionAsync((scope, session, previewView) =>
		{
			test(scope, session, previewView);
			return Task.CompletedTask;
		});

	static CVPixelBuffer CreateBgraPixelBuffer(int width, int height, bool redTopLeft = false)
	{
		var buffer = new CVPixelBuffer(width, height, CVPixelFormatType.CV32BGRA);
		buffer.Lock(CVPixelBufferLock.None);
		try
		{
			var stride = (int)buffer.BytesPerRow;
			var bytes = new byte[stride * height];
			for (var offset = 0; offset < bytes.Length; offset += 4)
			{
				bytes[offset] = 255;
				bytes[offset + 3] = 255;
			}

			if (redTopLeft)
			{
				bytes[0] = 0;
				bytes[1] = 0;
				bytes[2] = 255;
			}

			System.Runtime.InteropServices.Marshal.Copy(bytes, 0, buffer.BaseAddress, bytes.Length);
		}
		finally
		{
			buffer.Unlock(CVPixelBufferLock.None);
		}

		return buffer;
	}

	static CMSampleBuffer CreateSampleBuffer(CVPixelBuffer pixels)
	{
		var description = CMVideoFormatDescription.CreateForImageBuffer(pixels, out var descriptionError) ?? throw new InvalidOperationException($"No format description: {descriptionError}");
		var timing = new CMSampleTimingInfo { PresentationTimeStamp = CMTime.FromSeconds(1, 600), Duration = CMTime.FromSeconds(1.0 / 30, 600), DecodeTimeStamp = CMTime.Invalid };
		return CMSampleBuffer.CreateForImageBuffer(pixels, true, description, timing, out var bufferError) ?? throw new InvalidOperationException($"No sample buffer: {bufferError}");
	}

	// RGBA bytes of the area, with row 0 at the top
	static byte[] RenderPixels(CIImage image, CGRect area)
	{
		using var context = new CIContext();
		var width = (int)area.Width;
		var height = (int)area.Height;
		using var cgImage = context.CreateCGImage(image, area) ?? throw new InvalidOperationException("No CGImage.");
		var bytes = new byte[width * height * 4];
		using var colorSpace = CGColorSpace.CreateDeviceRGB();
		using (var bitmap = new CGBitmapContext(bytes, width, height, 8, width * 4, colorSpace, CGImageAlphaInfo.PremultipliedLast))
		{
			bitmap.DrawImage(new CGRect(0, 0, width, height), cgImage);
		}

		return bytes;
	}

	// The dominant color of each row of the area, read away from its left and right edges
	static string[] GetRowColors(CIImage image, CGRect area)
	{
		var bytes = RenderPixels(image, area);
		var width = (int)area.Width;

		return [.. Enumerable.Range(0, (int)area.Height).Select(row =>
		{
			var offset = (row * width + width / 2) * 4;
			var (red, green, blue) = (bytes[offset], bytes[offset + 1], bytes[offset + 2]);

			// Core Image blends the outermost row of a scaled picture with what is behind it, so only the stronger channel tells them apart
			return (red < 60, green > 200 && green > blue, blue > 200 && blue > green) switch
			{
				(true, true, _) => "green",
				(true, _, true) => "blue",
				_ => $"({red}, {green}, {blue})"
			};
		})];
	}

	static (int Column, int Row) FindRedPixel(CIImage image)
	{
		var width = (int)image.Extent.Width;
		var height = (int)image.Extent.Height;
		var bytes = RenderPixels(image, image.Extent);

		for (var row = 0; row < height; row++)
		{
			for (var column = 0; column < width; column++)
			{
				var offset = (row * width + column) * 4;
				if (bytes[offset] > 200 && bytes[offset + 1] < 60 && bytes[offset + 2] < 60)
				{
					return (column, row);
				}
			}
		}

		throw new InvalidOperationException("The image has no red pixel.");
	}

	// The red pixel starts in the top-left corner; each quarter turn clockwise moves it to the next corner, and mirroring flips left and right
	static (string Horizontal, string Vertical) GetExpectedCorner(CameraFrameRotation rotation, bool isMirrored)
	{
		var corners = new[] { ("left", "top"), ("right", "top"), ("right", "bottom"), ("left", "bottom") };
		var (horizontal, vertical) = corners[(int)rotation / 90];
		if (isMirrored)
		{
			horizontal = horizontal is "left" ? "right" : "left";
		}

		return (horizontal, vertical);
	}

	[UnsafeAccessor(UnsafeAccessorKind.Method)]
	static extern void AttachScenario(CameraManager manager, AVCaptureSession session);

	[UnsafeAccessor(UnsafeAccessorKind.Method)]
	static extern void DetachScenario(CameraManager manager);

	[UnsafeAccessor(UnsafeAccessorKind.Method)]
	static extern void AttachPreviewEffect(CameraManager manager, AVCaptureSession session);

	[UnsafeAccessor(UnsafeAccessorKind.Method)]
	static extern void DetachPreviewEffect(CameraManager manager);

	[UnsafeAccessor(UnsafeAccessorKind.Method)]
	static extern void ReportPendingPreviewEffectFailure(CameraManager manager);

	[UnsafeAccessor(UnsafeAccessorKind.Method)]
	static extern void CleanupVideoRecordingResources(CameraManager manager, VideoRecordingState? expectedState);

	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "previewFrameReceiver")]
	static extern ref PreviewFrameReceiver? GetPreviewFrameReceiver(CameraManager manager);

	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "previewEffectRenderer")]
	static extern ref PreviewEffectRenderer? GetPreviewEffectRenderer(CameraManager manager);

	sealed class TestPreviewEffect : CameraPreviewEffect
	{
		int applyCount;
		bool allCallsWereOnTheMainThread = true;
		CGSize lastFrameSize;

		public bool Throws { get; set; }
		public int ApplyCount => Volatile.Read(ref applyCount);
		public bool AllCallsWereOnTheMainThread => allCallsWereOnTheMainThread;
		public CGSize LastFrameSize => lastFrameSize;

		public int InvalidationSubscriberCount => PreviewEffectInvalidatedSubscribers();

		public void Invalidate() => InvalidatePreviewEffect();

		public override CIImage? ApplyPreviewEffect(CIImage frame)
		{
			Interlocked.Increment(ref applyCount);
			allCallsWereOnTheMainThread &= MainThread.IsMainThread;
			lastFrameSize = frame.Extent.Size;
			if (Throws)
			{
				throw new InvalidOperationException("Test preview effect failure.");
			}

			return frame;
		}

		int PreviewEffectInvalidatedSubscribers() => GetSubscriberCount(this);

		[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "PreviewEffectInvalidated")]
		static extern ref Action? GetInvalidatedDelegate(CameraPreviewEffect effect);

		static int GetSubscriberCount(CameraPreviewEffect effect) => GetInvalidatedDelegate(effect)?.GetInvocationList().Length ?? 0;
	}

	sealed class CountingScenario : FrameAnalysisCameraScenario
	{
		int analyzedFrameCount;

		public int AnalyzedFrameCount => Volatile.Read(ref analyzedFrameCount);

		public override void AnalyzeFrame(CameraFrame frame) => Interlocked.Increment(ref analyzedFrameCount);
	}

	sealed class VideoDataScenario : PlatformCameraScenario
	{
		public AVCaptureVideoDataOutput Output { get; } = new();

		protected override AVCaptureOutput CreateCaptureOutput(PlatformCameraSession session) => Output;
	}
}