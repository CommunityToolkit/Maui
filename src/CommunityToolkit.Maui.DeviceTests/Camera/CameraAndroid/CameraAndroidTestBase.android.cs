using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using System.Text;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Runtime;
using Android.Widget;
using AndroidX.Camera.Core;
using AndroidX.Camera.Lifecycle;
using AndroidX.Camera.View;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.DeviceTests.Runners.HeadlessRunner;
using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.DependencyInjection;
using AView = Android.Views.View;
using CameraInfo = CommunityToolkit.Maui.Core.CameraInfo;
using ICameraProvider = CommunityToolkit.Maui.Core.ICameraProvider;

namespace CommunityToolkit.Maui.DeviceTests;

public abstract class CameraAndroidTestBase : CameraHandlerTestBase
{
	internal const string CameraPermission = "android.permission.CAMERA";
	internal const string RecordAudioPermission = "android.permission.RECORD_AUDIO";

	// Only an upper bound: reached when a test fails or the machine is overloaded.
	internal static readonly TimeSpan CameraTimeout = TimeSpan.FromSeconds(45);

	// Nearly every camera test waits on these polls, so a coarse interval adds half of it to every test.
	const int frequentPollIntervalMilliseconds = 20;

	const string cameraWedgeLogTag = "CameraWedge";

	// Process-wide, because the wedge never recovers in this process.
	static string? wedgedCameraStack;
	static int artDumpRequested;
	internal static string? LastDroppedClosedPublication { get; set; }

	readonly List<Action> cleanups = [];
	readonly AsyncVoidExceptionGuard asyncVoidGuard = new();
	SynchronizationContext? mainThreadSynchronizationContext;
	bool asyncVoidGuardInstalled;
	bool usedCameraSession;

	// Every test of a class that derives from this base may grant permissions for good (EnsureCameraPermissions), so the class must run in
	// the PermanentAndroidGrants collection.
	protected CameraAndroidTestBase() => TestCollections.EnsureInPermanentAndroidGrantsCollection(GetType());

	protected static Context AppContext => MauiProgramDefaults.DefaultContext;

	protected static Task WaitForFutureAsync(Google.Common.Util.Concurrent.IListenableFuture future)
	{
		var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		future.AddListenerOnMainThread(AppContext, () =>
		{
			try
			{
				future.Get();
				done.TrySetResult();
			}
			catch (Exception ex)
			{
				done.TrySetException(ex);
			}
		});

		return done.Task.WaitAsync(CameraTimeout);
	}

	protected void SetupBuilder(Action<MauiAppBuilder>? configureBuilder = null, [CallerMemberName] string? testName = null)
	{
		// The runner only reports results when the whole run ends, so a crash of the app (the camera HAL, the media codec or
		// the toolkit) loses them all. This marker in the device log tells which test was running.
		Android.Util.Log.Info("CameraDeviceTests", $"START {GetType().Name}.{testName}");
		FailIfAnEarlierTestWedgedTheCameraStack();

		base.SetupBuilder(configureBuilder);
		InstallAsyncVoidGuard();
	}

	// Without the guard, an exception that escapes from async void code (CameraViewHandler.ConnectHandler, the CameraX listener callbacks
	// of CameraManager) would crash the whole test run.
	void InstallAsyncVoidGuard()
	{
		if (asyncVoidGuardInstalled)
		{
			return;
		}

		asyncVoidGuardInstalled = true;
		TestDispatcher.Current.Dispatch(() =>
		{
			mainThreadSynchronizationContext = SynchronizationContext.Current;
			asyncVoidGuard.Inner = mainThreadSynchronizationContext;
			SynchronizationContext.SetSynchronizationContext(asyncVoidGuard);
		});
	}

	protected IReadOnlyList<Exception> UnhandledAsyncVoidExceptions => asyncVoidGuard.Snapshot();

	protected static void EnsureCameraPermissions(bool includeRecordAudio = false) =>
		AndroidRuntimePermissions.EnsureGranted(includeRecordAudio ? [CameraPermission, RecordAudioPermission] : [CameraPermission]);

	// The accelerometer connections that OrientationEventListener.enable registers (and disable removes) appear in dumpsys sensorservice
	// as "android.view.OrientationEventListener | WakeLockRefCount 0 | uid 10216 | ...".
	protected static async Task<int> CountOrientationListenersOfThisAppAsync()
	{
		string dump;
		try
		{
			dump = await Task.Run(() => AndroidRuntimePermissions.RunShellCommand("dumpsys sensorservice"));
		}
		catch (InvalidOperationException ex)
		{
			throw new SkipException(ex.Message);
		}

		Skip.IfNot(dump.Contains("Active sensors", StringComparison.Ordinal), "The sensor service dump of this device has no list of active sensors.");
		var uid = Android.OS.Process.MyUid();
		return dump.Split('\n').Count(line => line.Contains("android.view.OrientationEventListener |", StringComparison.Ordinal) && line.Contains($"| uid {uid} |", StringComparison.Ordinal));
	}

	// The managed peer of the process-wide CameraX provider is shared by every CameraManager of the process: never dispose it.
	protected static async Task<ProcessCameraProvider> GetNativeCameraProviderAsync()
	{
		var context = AppContext;
		var completion = new TaskCompletionSource<ProcessCameraProvider>(TaskCreationOptions.RunContinuationsAsynchronously);
		var future = ProcessCameraProvider.GetInstance(context);
		future.AddListenerOnMainThread(context, () =>
		{
			try
			{
				completion.TrySetResult((ProcessCameraProvider)future.Get()!);
			}
			catch (Exception ex)
			{
				completion.TrySetException(ex);
			}
		});

		return await completion.Task.WaitAsync(CameraTimeout);
	}

	protected static string GetNativeCameraId(ICameraInfo nativeInfo) =>
		AndroidX.Camera.Camera2.InterOp.Camera2CameraInfo.From(nativeInfo)?.CameraId ?? throw new InvalidOperationException("The native camera has no id.");

	protected static async Task<ICameraInfo> GetNativeCameraInfoAsync(string cameraId)
	{
		var provider = await GetNativeCameraProviderAsync();
		return provider.AvailableCameraInfos.FirstOrDefault(info => GetNativeCameraId(info) == cameraId)
			?? throw new InvalidOperationException($"CameraX does not know a camera with id {cameraId}.");
	}

	// CameraState.GetType() is CameraX's getType(), not Object.GetType(): PENDING_OPEN, OPENING, OPEN, CLOSING or CLOSED.
	protected static string GetNativeCameraState(ICameraInfo nativeInfo) =>
		(nativeInfo.CameraState!.Value as CameraState)?.GetType()?.ToString() ?? "UNKNOWN";

	protected static async Task<string> GetNativeCameraStateAsync(string cameraId) =>
		GetNativeCameraState(await GetNativeCameraInfoAsync(cameraId));

	// JavaCast, as CameraProvider reads it: in a trimmed (Release) app the value is a plain Java.Lang.Object, which a cast to IZoomState rejects.
	protected static IZoomState GetNativeZoomState(ICameraInfo nativeInfo) =>
		nativeInfo.ZoomState!.Value?.JavaCast<IZoomState>() ?? throw new InvalidOperationException("The native camera has no zoom state.");

	protected static float GetNativeZoomRatio(ICameraInfo nativeInfo) => GetNativeZoomState(nativeInfo).ZoomRatio;

	protected static bool IsNativeTorchOn(ICameraInfo nativeInfo) =>
		(nativeInfo.TorchState!.Value as Java.Lang.Integer)?.IntValue() == 1;

	protected static async Task WaitForNativeCameraStateAsync(string cameraId, string expectedState, int timeoutMilliseconds = 30000)
	{
		var last = "never read";
		try
		{
			await AssertionExtensions.AssertEventuallyAsync(async () =>
			{
				last = await GetNativeCameraStateAsync(cameraId);
				return last == expectedState;
			}, timeoutMilliseconds, 100, $"Camera {cameraId} never reached the native state {expectedState}.");
		}
		catch (Exception ex) when (ex is not Xunit.Sdk.XunitException || ex.Message.Contains("never reached", StringComparison.Ordinal))
		{
			var all = string.Join(", ", (await GetNativeCameraProviderAsync()).AvailableCameraInfos.Select(info => $"{GetNativeCameraId(info)}={GetNativeCameraState(info)}"));
			throw new Xunit.Sdk.XunitException($"Camera {cameraId} never reached the native state {expectedState} (last state {last}; every camera: {all}).");
		}
	}

	// The manager reports a failed bind only through ErrorOccurred, so without the recorder "never started streaming" is the only clue.
	internal static async Task WaitForStreamingAsync(PreviewView previewView, int timeoutMilliseconds = 60000, CameraErrorRecorder? errors = null)
	{
		try
		{
			await AssertionExtensions.AssertEventually(() => IsStreaming(previewView), timeoutMilliseconds, frequentPollIntervalMilliseconds, "The preview never started streaming.");
		}
		catch (Xunit.Sdk.XunitException ex) when (ex.Message.Contains("never started streaming", StringComparison.Ordinal))
		{
			var all = string.Join(", ", (await GetNativeCameraProviderAsync()).AvailableCameraInfos.Select(info => $"{GetNativeCameraId(info)}={GetNativeCameraState(info)}"));
			var reported = errors is null || errors.Errors.Count == 0
				? string.Empty
				: $" Errors the view reported: {string.Join("; ", errors.Errors.Select(error => $"{error.GetType().FullName}: {error.Message}"))}.";
			throw new Xunit.Sdk.XunitException($"The preview never started streaming (stream state {previewView.PreviewStreamState!.Value}; every camera: {all}).{reported}");
		}
	}

	protected static bool IsStreaming(PreviewView previewView) =>
		previewView.PreviewStreamState!.Value?.ToString() == "STREAMING";

	protected static async Task WaitForAllCamerasClosedAsync(int timeoutMilliseconds = 30000) =>
		await WaitForClosedAsync(null, timeoutMilliseconds, "A camera is still open");

	protected static Task WaitForCameraClosedAsync(string cameraId, int timeoutMilliseconds = 30000) =>
		WaitForClosedAsync([cameraId], timeoutMilliseconds, $"Camera {cameraId} is not closed");

	// Waits out the stable window from now: a camera that was freed a moment ago, or is about to be opened, must not pass as closed.
	protected static async Task AssertCameraIsClosedAsync(string cameraId) =>
		await AssertClosedNowAsync([cameraId]);

	static async Task WaitForClosedAsync(IReadOnlyCollection<string>? cameraIds, int timeoutMilliseconds, string failureMessage)
	{
		var monitor = await CameraAvailabilityMonitor.GetAsync();
		var ids = cameraIds ?? monitor.CameraIds;
		var stopwatch = System.Diagnostics.Stopwatch.StartNew();
		var result = EvaluateSince(stopwatch, monitor, ids);
		while (result.Verdict is not CameraClosedVerdict.Closed)
		{
			if (stopwatch.ElapsedMilliseconds > timeoutMilliseconds)
			{
				throw new Xunit.Sdk.XunitException($"{failureMessage} (camera service: {result.Description}; CameraX: {await DescribeNativeCameraStatesAsync()}).");
			}

			await Task.Delay(CameraClosedCheck.GetDelayBeforeTheNextCheck(result, TimeSpan.FromMilliseconds(100)));
			result = EvaluateSince(stopwatch, monitor, ids);
		}

		await LogDroppedClosedPublicationAsync(ids, result);
	}

	static CameraClosedResult EvaluateSince(System.Diagnostics.Stopwatch checkStarted, CameraAvailabilityMonitor monitor, IReadOnlyCollection<string> cameraIds) =>
		CameraClosedCheck.Evaluate(cameraIds, monitor.Snapshot(), CameraClosedCheck.StableWindow, checkStarted.Elapsed);

	static async Task AssertClosedNowAsync(IReadOnlyCollection<string>? cameraIds)
	{
		var monitor = await CameraAvailabilityMonitor.GetAsync();
		var ids = cameraIds ?? monitor.CameraIds;
		var stopwatch = System.Diagnostics.Stopwatch.StartNew();
		var result = EvaluateSince(stopwatch, monitor, ids);
		while (true)
		{
			var canStillBecomeClosed = result.Verdict is CameraClosedVerdict.Settling || (result.Verdict is CameraClosedVerdict.Unknown && stopwatch.Elapsed < TimeSpan.FromSeconds(2));
			if (!canStillBecomeClosed)
			{
				break;
			}

			await Task.Delay(CameraClosedCheck.GetDelayBeforeTheNextCheck(result, TimeSpan.FromMilliseconds(50)));
			result = EvaluateSince(stopwatch, monitor, ids);
		}

		if (result.Verdict is not CameraClosedVerdict.Closed)
		{
			throw new Xunit.Sdk.XunitException($"A camera is not closed (camera service: {result.Description}; CameraX: {await DescribeNativeCameraStatesAsync()}).");
		}

		await LogDroppedClosedPublicationAsync(ids, result);
	}

	// CameraX's public state is only a diagnostic here: it is exactly what drops the CLOSED that these checks must not depend on.
	static async Task LogDroppedClosedPublicationAsync(IReadOnlyCollection<string> cameraIds, CameraClosedResult closed)
	{
		try
		{
			var provider = await GetNativeCameraProviderAsync();
			var cameraXStates = provider.AvailableCameraInfos
				.Select(info => (CameraId: GetNativeCameraId(info), State: GetNativeCameraState(info)))
				.Where(camera => cameraIds.Contains(camera.CameraId, StringComparer.Ordinal))
				.ToList();

			if (CameraClosedCheck.DescribeDroppedClosedPublication(closed, cameraXStates) is string dropped)
			{
				LastDroppedClosedPublication = dropped;
				Android.Util.Log.Warn(cameraWedgeLogTag, dropped);
			}
		}
		catch (Exception ex)
		{
			Android.Util.Log.Warn(cameraWedgeLogTag, $"CameraX's camera states could not be compared with the camera service: {ex.Message}");
		}
	}

	protected static async Task<bool> IsNativelyBoundAsync(UseCase useCase) =>
		(await GetNativeCameraProviderAsync()).IsBound(useCase);

	// Streaming proves that the bound camera is open, so this deliberately does not wait for CameraX's public camera state
	// (ICameraInfo.CameraState) to become OPEN. When the toolkit rebinds a camera that is already open (UnbindAll followed by
	// BindToLifecycle in one UI-thread message: a new capture resolution, an extension mode, a recording that starts or stops, a
	// restarted preview), CameraX's camera thread goes CLOSING, REOPENING and OPENED before the UI thread dispatched the states it
	// posted, and CameraStateMachine drops the final OPEN because LiveData still holds the OPEN of before (logcat:
	// "Transitioning camera internal state: REOPENING --> OPENED" without a following "Publishing new public camera state ... OPEN").
	// The public state then stays OPENING for good while the camera streams. It drops the final CLOSED the same way (see
	// CameraClosedCheck). A camera that was closed before (never rebound while open)
	// does publish OPEN: tests that open a camera for the first time assert it with WaitForNativeCameraStateAsync.
	internal static Task WaitUntilCameraIsStreamingAsync(ManagerSession session) =>
		WaitUntilCameraIsStreamingAsync(session.View, session.PreviewView ?? throw new InvalidOperationException("The session has no PreviewView."), session.Errors);

	internal static Task WaitUntilCameraIsStreamingAsync(HostedView host) =>
		WaitUntilCameraIsStreamingAsync(host.View, host.PreviewView, host.Errors);

	internal static Task WaitForStreamingAsync(ManagerSession session) =>
		WaitForStreamingAsync(session.PreviewView ?? throw new InvalidOperationException("The session has no PreviewView."), errors: session.Errors);

	internal static Task WaitForStreamingAsync(HostedView host) =>
		WaitForStreamingAsync(host.PreviewView, errors: host.Errors);

	// The handler selects a camera only once its camera provider has found the cameras, which takes longest for the first camera of the process
	static async Task WaitUntilCameraIsStreamingAsync(CameraView view, PreviewView previewView, CameraErrorRecorder errors)
	{
		await AssertionExtensions.AssertEventually(() => view.SelectedCamera is not null, 30000, 50, "The handler never selected a camera.");
		await WaitForStreamingAsync(previewView, errors: errors);
	}

	protected static Task WaitForNativeTorchAsync(string cameraId, bool on, int timeoutMilliseconds = 30000, string? message = null) =>
		AssertionExtensions.AssertEventuallyAsync(async () => IsNativeTorchOn(await GetNativeCameraInfoAsync(cameraId)) == on, timeoutMilliseconds, 50,
			message ?? $"The torch of camera {cameraId} never became {(on ? "on" : "off")}.");

	protected static Task WaitForNativeZoomAsync(string cameraId, float ratio, int timeoutMilliseconds = 30000, string? message = null) =>
		AssertionExtensions.AssertEventuallyAsync(async () => Math.Abs(GetNativeZoomRatio(await GetNativeCameraInfoAsync(cameraId)) - ratio) < 0.01f, timeoutMilliseconds, 50,
			message ?? $"The zoom ratio of camera {cameraId} never became {ratio}.");

	// Simulates another app component that uses CameraX. Must run on the UI thread.
	protected static async Task UnbindAllNativeAsync() => (await GetNativeCameraProviderAsync()).UnbindAll();

	// CameraX must find the back camera that the device declares, but its camera limiter selects no camera. Without retries it fails at
	// once, instead of after retrying for 6 seconds.
	protected Task MakeCameraXFailToInitializeAsync() => ReconfigureCameraXAsync(
		new CameraSelector.Builder().RequireLensFacing(CameraSelector.LensFacingBack)!.AddCameraFilter(new NoCameraFilter())!.Build()!,
		RetryPolicy.Never);

	// Shutting down and then configuring is how CameraX's own tests reconfigure it (ProcessCameraProvider.ShutdownAsync, then
	// ConfigureInstance). The cleanup shuts CameraX down once more, so that the next test starts it with its default configuration again.
	protected async Task ReconfigureCameraXAsync(CameraSelector availableCamerasLimiter, IRetryPolicy? initializationRetryPolicy = null)
	{
		var native = await GetNativeCameraProviderAsync();
		RegisterCleanup(() => native.ShutdownAsync());

		await InvokeOnMainThreadAsync(() => WaitForFutureAsync(native.ShutdownAsync()));
		var configuration = CameraXConfig.Builder.FromConfig(AndroidX.Camera.Camera2.Camera2Config.DefaultConfig())!.SetAvailableCamerasLimiter(availableCamerasLimiter)!;
		if (initializationRetryPolicy is not null)
		{
			configuration = configuration.SetCameraProviderInitRetryPolicy(initializationRetryPolicy)!;
		}

		AndroidX.Camera.Lifecycle.ProcessCameraProvider.ConfigureInstance(configuration.Build()!);
	}

	protected sealed class NoCameraFilter : Java.Lang.Object, ICameraFilter
	{
		public IList<ICameraInfo> Filter(IList<ICameraInfo>? cameraInfos) => [];
	}

	// A 4:3 capture size that is smaller than what the cameras of the emulators capture by default (the largest 4:3 size: 640x480 on
	// the Android 9 emulator, 2048x1536 and more on newer ones), so that restricting the capture resolution to it visibly changes the
	// resolution CameraX negotiates.
	protected static Size SmallResolution => new(320, 240);

	protected static (int Width, int Height) SmallSize => (320, 240);

	protected static string GetBoundCameraId(ICamera camera) => GetNativeCameraId(camera.CameraInfo!);

	protected static (int Width, int Height)? GetNativeResolution(ResolutionInfo? info) =>
		info?.Resolution is Android.Util.Size size ? (size.Width, size.Height) : null;

	protected Task SettleUiThreadAsync() =>
		InvokeOnMainThreadAsync(() => { }).ContinueWith(_ => InvokeOnMainThreadAsync(() => { }), TaskScheduler.Default).Unwrap();

	// Work that the manager starts on its own (a camera switch that a view starts in the async void MapSelectedCamera, a start that the resume
	// of the activity retries) returns no task to await. It waits for the listeners of CameraX futures that completed before, which run on the
	// UI thread within a few messages: once these messages ran, that work has bound its camera or given up.
	protected async Task WaitForTheListenersOfCameraXAsync()
	{
		for (var i = 0; i < 10; i++)
		{
			await SettleUiThreadAsync();
		}
	}

	// Waiting for the state to read STREAMING could return before the rebind took effect, while the PreviewView still reports the stream of the
	// old session. Must be called on the UI thread: LiveData observers are added there.
	protected async Task RunAndWaitForANewPreviewStreamAsync(PreviewView previewView, Func<Task> action)
	{
		var streamStates = new LiveDataRecorder(previewView.PreviewStreamState!);
		var stateCountBeforeTheAction = streamStates.Values.Count;

		// CameraX posts the stream states with LiveData.postValue, which drops an IDLE when STREAMING is posted before the UI thread delivers
		// it (1-2 ms apart when a rebind keeps the camera device open). CameraX posts STREAMING only after an IDLE of the same stream.
		bool HasANewStreamStarted() => streamStates.Values.Skip(stateCountBeforeTheAction).Contains("STREAMING");

		try
		{
			await action();
			try
			{
				await AssertionExtensions.AssertEventually(HasANewStreamStarted, 30000, 50, "The preview did not restart its stream.");
			}
			catch (Xunit.Sdk.XunitException)
			{
				throw new Xunit.Sdk.XunitException($"The preview did not restart its stream (stream states delivered since the recorder subscribed: {string.Join(", ", streamStates.Values)}).");
			}

			// A dropped IDLE leaves STREAMING to the task that the IDLE post queued, which can run before the zoom and torch resets that
			// CameraX posted when it detached the use cases.
			await SettleUiThreadAsync();
		}
		finally
		{
			streamStates.Stop();
		}
	}

	// The selector matches no camera of the device, like an external USB camera that is not plugged in or a CameraInfo that outlived its camera.
	protected static CameraInfo CreateCameraThatCanNotBeBound() =>
		new("External Camera", "unplugged-camera", CameraPosition.Unknown, false, 1, 1, [],
			new CameraSelector.Builder().RequireLensFacing(CameraSelector.LensFacingExternal)!.Build()!);

	internal static async Task<Stream> TakePictureAsync(ManagerSession session)
	{
		var outcome = new TaskCompletionSource<Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
		EventHandler<MediaCapturedEventArgs> onCaptured = (_, e) => outcome.TrySetResult(e.Media);
		EventHandler<MediaCaptureFailedEventArgs> onFailed = (_, e) => outcome.TrySetException(new CameraException(e.FailureReason));
		session.View.MediaCaptured += onCaptured;
		session.View.MediaCaptureFailed += onFailed;
		try
		{
			await session.Manager.TakePicture(CancellationToken.None);
			return await outcome.Task.WaitAsync(CameraTimeout);
		}
		finally
		{
			session.View.MediaCaptured -= onCaptured;
			session.View.MediaCaptureFailed -= onFailed;
		}
	}

	protected static void RequireStillCapture() =>
		Skip.If(IsAndroid9OrOlderEmulator,
			"The camera HAL of the Android 9 (and older) emulator images crashes with SIGSEGV (camera.ranchu JpegCompressor/createThumbnail) on every still capture, so this device can not produce a JPEG.");

	protected static void RequireVideoRecording() =>
		Skip.If(IsAndroid9OrOlderEmulator,
			"The software H.264 encoder of the Android 9 (and older) emulator images aborts (media.codec: Codec2BufferUtils.cpp:214 'Check failed: (src.width() & 1) == 0') as soon as a recording receives frames and takes the app down with it, so this device can not record a video.");

	// Mirrors the toolkit's own check: Android 8.0 through 12 (API 26-31) get a TextureView, because removing a SurfaceView there can crash natively
	protected static PreviewView.ImplementationMode ExpectedDefaultImplementationMode =>
		OperatingSystem.IsAndroidVersionAtLeast(26) && !OperatingSystem.IsAndroidVersionAtLeast(32)
			? PreviewView.ImplementationMode.Compatible ?? throw new InvalidOperationException("AndroidX has no Compatible mode.")
			: PreviewView.ImplementationMode.Performance ?? throw new InvalidOperationException("AndroidX has no Performance mode.");

	static bool IsAndroid9OrOlderEmulator => !OperatingSystem.IsAndroidVersionAtLeast(29) && Android.OS.Build.Hardware is "ranchu" or "goldfish";

	// Null when Android could not copy the window, for example before its first frame. A SurfaceView shows up as a hole in the window.
	[SupportedOSPlatform("android26.0")]
	protected static async Task<Android.Graphics.Bitmap?> CopyWindowAreaAsync(Android.Graphics.Rect area)
	{
		var window = ((Activity)AppContext).Window ?? throw new InvalidOperationException("No window.");
		var bitmap = Android.Graphics.Bitmap.CreateBitmap(area.Width(), area.Height(), Android.Graphics.Bitmap.Config.Argb8888 ?? throw new InvalidOperationException("No ARGB bitmap config."))
			?? throw new InvalidOperationException("No bitmap.");
		var copyFinishedSource = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var listener = new PixelCopyListener(copyFinishedSource);
		using var handler = new Android.OS.Handler(Android.OS.Looper.MainLooper ?? throw new InvalidOperationException("No main looper."));
		Android.Views.PixelCopy.Request(window, area, bitmap, listener, handler);
		if (await copyFinishedSource.Task.WaitAsync(TimeSpan.FromSeconds(5)) == (int)Android.Views.PixelCopyResult.Success)
		{
			return bitmap;
		}

		bitmap.Dispose();
		return null;
	}

	sealed class PixelCopyListener(TaskCompletionSource<int> copyFinishedSource) : Java.Lang.Object, Android.Views.PixelCopy.IOnPixelCopyFinishedListener
	{
		public void OnPixelCopyFinished(int copyResult) => copyFinishedSource.TrySetResult(copyResult);
	}

	protected static (int Width, int Height) GetJpegSize(byte[] jpeg)
	{
		var options = new Android.Graphics.BitmapFactory.Options { InJustDecodeBounds = true };
		Android.Graphics.BitmapFactory.DecodeByteArray(jpeg, 0, jpeg.Length, options);
		return (options.OutWidth, options.OutHeight);
	}

	protected static async Task<byte[]> ReadAllBytesAsync(Stream stream)
	{
		using var copy = new MemoryStream();
		await stream.CopyToAsync(copy);
		return copy.ToArray();
	}

	protected static bool IsJpeg(byte[] data) =>
		data.Length > 4 && data[0] == 0xFF && data[1] == 0xD8 && data[^2] == 0xFF && data[^1] == 0xD9;

	protected static IReadOnlyList<string> ListRecordingFiles() =>
		AppContext.CacheDir?.ListFiles()?.Where(file => file.Name.EndsWith(".mp4", StringComparison.Ordinal)).Select(file => file.AbsolutePath).Order().ToList() ?? [];

	// MediaMuxer writes the MP4 header before any sample, so a file that holds only the header is not a video yet.
	protected static async Task<string> WaitForRecordedVideoAsync(IReadOnlyCollection<string> before, string message = "The recording never wrote any data into the cache directory.")
	{
		string? path = null;
		long headerLength = 0;
		// A poll during MediaMuxer.start can see a partly written header, so this one stays coarse.
		await AssertionExtensions.AssertEventually(() =>
		{
			path = ListRecordingFiles().Except(before).SingleOrDefault();
			headerLength = path is null ? 0 : new FileInfo(path).Length;
			return headerLength > 0;
		}, 40000, 100, message);

		await AssertionExtensions.AssertEventually(() => new FileInfo(path!).Length > headerLength, 40000, frequentPollIntervalMilliseconds, "The recording never wrote a sample after the MP4 header.");

		return path!;
	}

	protected static void AssertIsAPlayableVideo(byte[] mp4)
	{
		Assert.True(mp4.Length > 8 && Encoding.ASCII.GetString(mp4, 4, 4) == "ftyp", "The stream does not start with an MP4 'ftyp' box.");
		var (hasVideo, durationMilliseconds, width, height) = ReadVideoInfo(mp4);
		Assert.True(hasVideo, "Android does not find a video track in the recording.");
		Assert.True(durationMilliseconds > 0, "The recording has no duration.");
		Assert.True(width > 0 && height > 0, $"The recording has no size ({width}x{height}).");
	}

	protected static (bool HasVideo, long DurationMilliseconds, int Width, int Height) ReadVideoInfo(byte[] mp4)
	{
		var path = System.IO.Path.Combine(AppContext.CacheDir!.AbsolutePath, $"probe-{Guid.NewGuid():N}.probe");
		File.WriteAllBytes(path, mp4);

		try
		{
			using var retriever = new Android.Media.MediaMetadataRetriever();
			try
			{
				retriever.SetDataSource(path);
				_ = long.TryParse(retriever.ExtractMetadata(Android.Media.MetadataKey.Duration), out var duration);
				_ = int.TryParse(retriever.ExtractMetadata(Android.Media.MetadataKey.VideoWidth), out var width);
				_ = int.TryParse(retriever.ExtractMetadata(Android.Media.MetadataKey.VideoHeight), out var height);
				return (retriever.ExtractMetadata(Android.Media.MetadataKey.HasVideo) == "yes", duration, width, height);
			}
			finally
			{
				retriever.Release();
			}
		}
		finally
		{
			File.Delete(path);
		}
	}

	// The Java peers of a view are released by CameraX and the Android runtime a little later than the managed objects, so this retries for up
	// to 20 seconds. Unlike AssertionExtensions.WaitForGC it lists the survivors by type name: the toolkit disposes the Java peers of its views,
	// and ToString on a disposed peer throws.
	protected static async Task AssertCollectedAsync(params (string Name, WeakReference Reference)[] references)
	{
		var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
		while (references.Any(entry => entry.Reference.IsAlive) && DateTime.UtcNow < deadline)
		{
			await AssertionExtensions.Collect();
			await Task.Delay(100);
		}

		var survivors = references.Where(entry => entry.Reference.IsAlive).Select(entry => $"{entry.Name} ({entry.Reference.Target?.GetType().FullName})").ToList();
		Assert.True(survivors.Count is 0, $"Expected every reference to be collected, but these are still alive after 20 seconds of garbage collections: {string.Join(", ", survivors)}.");
	}

	protected static bool IsExecutorShutdown(IntPtr executor)
	{
		var type = JNIEnv.GetObjectClass(executor);
		try
		{
			return JNIEnv.CallBooleanMethod(executor, JNIEnv.GetMethodID(type, "isShutdown", "()Z"));
		}
		finally
		{
			JNIEnv.DeleteLocalRef(type);
		}
	}

	// White box on purpose: the tests assert the native objects that CameraManager holds in its private fields, never its flags.
	protected static T? GetPrivateField<T>(object target, string name) =>
		(T?)GetFieldInfo(target, name).GetValue(target);

	protected static void SetPrivateField(object target, string name, object? value) =>
		GetFieldInfo(target, name).SetValue(target, value);

	static FieldInfo GetFieldInfo(object target, string name)
	{
		var type = GetTypeWithPrivateFields(target);
		return type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
			?? throw new MissingFieldException(type.FullName, name);
	}

	// NativeAOT keeps the private fields only of types that the code names or annotates, which target.GetType() does not.
	[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.NonPublicFields)]
	static Type GetTypeWithPrivateFields(object target) => target switch
	{
		CameraManager => typeof(CameraManager),
		CameraProvider => typeof(CameraProvider),
		_ => throw new InvalidOperationException($"{target.GetType().FullName} has no private fields that the camera tests read.")
	};

	// Unlike AttachAndRun, this can host several views at once, and AttachAndRun can not be nested.
	protected Task HostAsync(Func<Task> body, params AView[] views) =>
		InvokeOnMainThreadAsync(async () =>
		{
			var activity = (Activity)AppContext;
			var root = activity.FindViewById<FrameLayout>(Android.Resource.Id.Content)!;
			var container = new FrameLayout(activity)
			{
				LayoutParameters = new FrameLayout.LayoutParams(Android.Views.ViewGroup.LayoutParams.MatchParent, Android.Views.ViewGroup.LayoutParams.MatchParent)
			};

			foreach (var view in views)
			{
				container.AddView(view, new FrameLayout.LayoutParams(320, 240) { Gravity = Android.Views.GravityFlags.Center });
			}

			root.AddView(container);
			try
			{
				await AssertionExtensions.AssertEventually(() => views[0].IsLaidOut && views[0].Width > 0 && views[0].Height > 0, 5000, 20, "The hosted view was not laid out.");
				await body();
			}
			finally
			{
				root.RemoveView(container);
				container.RemoveAllViews();
			}
		});

	internal sealed class ManagerSession
	{
		public required CameraView View { get; init; }

		public required CameraErrorRecorder Errors { get; init; }

		public required CameraManager Manager { get; init; }

		public required ICameraProvider Provider { get; init; }

		public PreviewView? PreviewView { get; set; }

		public int LoadedCount { get; set; }

		public T? Native<T>(string field) where T : class => GetPrivateField<T>(Manager, field);

		// Not cached: the manager replaces its use cases whenever it rebuilds them.
		public ImageCapture ImageCapture => Native<ImageCapture>("imageCapture") ?? throw new InvalidOperationException("The manager has no ImageCapture.");

		public Preview CameraPreview => Native<Preview>("cameraPreview") ?? throw new InvalidOperationException("The manager has no Preview.");

		public AndroidX.Camera.Video.VideoCapture VideoCapture => Native<AndroidX.Camera.Video.VideoCapture>("videoCapture") ?? throw new InvalidOperationException("The manager has no VideoCapture.");

		public (int Width, int Height) CaptureResolution => GetNativeResolution(ImageCapture.ResolutionInfo) ?? throw new InvalidOperationException("The ImageCapture is not bound.");

		public (int Width, int Height) PreviewResolution => GetNativeResolution(CameraPreview.ResolutionInfo) ?? throw new InvalidOperationException("The Preview is not bound.");

		// Like CameraViewHandler, this maps the capture resolution first: it creates the ResolutionSelector that the use cases need.
		public async Task ConnectAsync(CancellationToken token = default)
		{
			await Manager.UpdateCaptureResolution(View.ImageCaptureResolution, token);
			await Manager.ConnectCamera(token);
		}
	}

	internal async Task<ManagerSession> CreateSessionAsync(ICameraProvider? provider = null, IMauiContext? mauiContext = null, bool createPlatformView = true, CameraView? view = null, bool track = true)
	{
		usedCameraSession = true;
		provider ??= new CameraProvider();
		view ??= new CameraView();
		var session = (ManagerSession?)null;

		await InvokeOnMainThreadAsync(() =>
		{
			var manager = new CameraManager(mauiContext ?? MauiContext, view, provider, () => session!.LoadedCount++);
			session = new ManagerSession { View = view, Errors = new CameraErrorRecorder(view), Manager = manager, Provider = provider };
			if (track)
			{
				cleanups.Add(() =>
				{
					manager.Dispose();
					if (provider is CameraProvider ownProvider)
					{
						ownProvider.Dispose();
					}
				});
			}

			if (createPlatformView)
			{
				session.PreviewView = manager.CreatePlatformView();
			}
		});

		return session!;
	}

	internal async Task RunWithSessionAsync(Func<ManagerSession, Task> body, ICameraProvider? provider = null, IMauiContext? mauiContext = null, CameraView? view = null, Func<CameraView>? createView = null)
	{
		var hostActivity = AppContext;
		view ??= createView?.Invoke();
		var session = await CreateSessionAsync(provider, mauiContext, true, view);

		try
		{
			await HostAsync(() => body(session), session.PreviewView!);
		}
		// Android can relaunch the runner's activity during a test (new overlays did on a just-booted CI emulator), which closes the camera of
		// the session for good (TakePictureWhileTheActivityIsDestroyedRaisesMediaCaptureFailed): the test runs once more in the new activity.
		// Only when this method created the provider and the view (or the caller's createView makes a fresh one): a caller's own view keeps the state the first attempt left on it.
		catch (Exception exception) when (exception is not SkipException && mauiContext is null && provider is null && (view is null || createView is not null)
			&& !ReferenceEquals(hostActivity, AppContext))
		{
			Android.Util.Log.Warn("CameraAndroidTests", $"The runner's activity was recreated during the test, which runs once more in the new activity. The failure: {exception}");
			var sessionInTheNewActivity = await CreateSessionAsync(provider, null, true, createView?.Invoke());
			await HostAsync(() => body(sessionInTheNewActivity), sessionInTheNewActivity.PreviewView!);
		}
	}

	internal sealed class HostedView
	{
		public required CameraView View { get; init; }

		public required CameraErrorRecorder Errors { get; init; }

		public required CameraViewHandler Handler { get; init; }

		public required PreviewView PreviewView { get; init; }

		public CameraManager Manager => Handler.CameraManager;

		public T? Native<T>(string field) where T : class => GetPrivateField<T>(Manager, field);

		public string SelectedCameraId => (View.SelectedCamera ?? throw new InvalidOperationException("No camera is selected.")).DeviceId;
	}

	internal async Task RunWithCameraViewAsync(Func<HostedView, Task> body, CameraView? view = null, bool includeRecordAudio = false, bool waitForStreaming = true, bool disconnectWhenDone = true)
	{
		EnsureCameraPermissions(includeRecordAudio);
		view ??= new CameraView();
		using var errors = new CameraErrorRecorder(view);

		await AttachAndRun(view, async handler =>
		{
			var cameraViewHandler = (CameraViewHandler)handler;
			if (disconnectWhenDone)
			{
				RegisterHandlerCleanup(cameraViewHandler);
			}
			else
			{
				MarkCameraSessionUsed();
			}

			var previewView = (PreviewView)handler.PlatformView!;

			var host = new HostedView { View = view, Errors = errors, Handler = cameraViewHandler, PreviewView = previewView };
			if (waitForStreaming)
			{
				await WaitUntilCameraIsStreamingAsync(host);
			}

			await body(host);
		});
	}

	// The handler connects the camera in its async void ConnectHandler, which returns no task to await. A handler that is disconnected
	// before the connection has finished ends it without a camera (like a cancelled one), so a test that is not about that waits for the
	// connection first. It takes longest for the first camera of the process (CameraX and its extensions start).
	protected static Task WaitUntilTheHandlerConnectedTheCameraAsync(CameraViewHandler handler) =>
		AssertionExtensions.AssertEventually(() => GetPrivateField<bool>(handler.CameraManager, "isInitialized"), 30000, 50,
			"The handler never finished connecting the camera.");

	// CameraView and CameraViewHandler resolve their ICameraProvider from IPlatformApplication.Current.
	protected void UseCameraProvider(ICameraProvider provider)
	{
		var previous = IPlatformApplication.Current;
		var services = new ServiceCollection().AddSingleton(provider).BuildServiceProvider();
		IPlatformApplication.Current = new StubPlatformApplication(services, previous?.Application ?? throw new InvalidOperationException("The runner has no IPlatformApplication."));
		RegisterCleanup(() => IPlatformApplication.Current = previous);
	}

	internal async Task RunWithStreamingSessionAsync(Func<ManagerSession, Task> body, ICameraProvider? provider = null, CameraView? view = null, bool includeRecordAudio = false, IMauiContext? mauiContext = null, Func<CameraView>? createView = null)
	{
		EnsureCameraPermissions(includeRecordAudio);

		await RunWithSessionAsync(async session =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);
			await WaitUntilCameraIsStreamingAsync(session);
			await body(session);
		}, provider, mauiContext, view, createView);
	}

	protected static async Task<IReadOnlyList<CameraInfo>> GetRealCamerasAsync()
	{
		using var provider = new CameraProvider();
		await provider.RefreshAvailableCameras(CancellationToken.None).WaitAsync(CameraTimeout);
		return provider.AvailableCameras!;
	}

	protected static async Task AssertEveryCameraIsClosedAsync() => await AssertClosedNowAsync(null);

	protected void MarkCameraSessionUsed() => usedCameraSession = true;

	protected void RegisterCleanup(Action cleanup) => cleanups.Add(cleanup);

	protected void RegisterHandlerCleanup(IElementHandler handler)
	{
		usedCameraSession = true;
		cleanups.Add(() => handler.DisconnectHandler());
	}

	// CameraX keeps its state (ProcessCameraProvider, bound use cases, open cameras) for the whole process, so every camera session that a
	// test opened is closed again here.
	protected override async ValueTask DisposeAsyncCore()
	{
		var failures = new List<Exception>();
		try
		{
			if (cleanups.Count > 0)
			{
				await InvokeOnMainThreadAsync(() =>
				{
					for (var i = cleanups.Count - 1; i >= 0; i--)
					{
						try
						{
							cleanups[i]();
						}
						catch (Exception ex)
						{
							failures.Add(ex);
						}
					}
				});
			}

			if (usedCameraSession)
			{
				try
				{
					await WaitForAllCamerasClosedAsync();
				}
				catch (Exception ex)
				{
					failures.Add(ex);
					await DiagnoseACameraThatStaysOpenAsync(failures);
				}

				if (Volatile.Read(ref wedgedCameraStack) is null)
				{
					await DiagnoseCameraXWithoutItsCamerasAsync(failures);
				}
			}
		}
		finally
		{
			try
			{
				if (asyncVoidGuardInstalled)
				{
					await InvokeOnMainThreadAsync(() => SynchronizationContext.SetSynchronizationContext(mainThreadSynchronizationContext));
				}
			}
			finally
			{
				await base.DisposeAsyncCore();
			}
		}

		failures.AddRange(asyncVoidGuard.Snapshot());
		if (failures.Count > 0)
		{
			throw new AggregateException("The test left failures behind (cleanup, or exceptions that escaped from async void code).", failures);
		}
	}

	static void FailIfAnEarlierTestWedgedTheCameraStack()
	{
		if (Volatile.Read(ref wedgedCameraStack) is string reason)
		{
			Assert.Fail($"An earlier camera test left the camera stack of this process wedged, so this camera test can not run. {reason}");
		}
	}

	static async Task DiagnoseACameraThatStaysOpenAsync(List<Exception> failures)
	{
		try
		{
			var states = await DescribeNativeCameraStatesAsync();
			var first = JavaThreadDump.Capture();
			JavaThreadDump.Write(cameraWedgeLogTag, "A camera is still open: Java stacks, sample 1", first);
			var artDump = RequestArtDumpOnce();
			await Task.Delay(CameraWedgeSignature.ConfirmationDelay);
			var second = JavaThreadDump.Capture();
			JavaThreadDump.Write(cameraWedgeLogTag, "A camera is still open: Java stacks, sample 2", second);

			if (CameraWedgeSignature.FindStuckClose(first, second, CameraWedgeSignature.ConfirmationDelay) is string stuck)
			{
				MarkTheCameraStackWedged($"{stuck} Camera states: {states}. Java stacks: logcat tag {cameraWedgeLogTag} at {DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)}. {artDump}", failures);
			}
			else
			{
				// Not wedged: CameraX can also drop the CLOSED of a camera, so the camera service's view is logged next to CameraX's.
				var cameraService = await DescribeCameraServiceAsync();
				Android.Util.Log.Warn(cameraWedgeLogTag, $"No thread is stuck in CameraDeviceImpl.close, so later camera tests run as usual. CameraX: {states}; camera service: {cameraService}.");
			}
		}
		catch (Exception ex)
		{
			failures.Add(new Xunit.Sdk.XunitException($"Diagnosing the camera that stays open failed: {ex}"));
		}
	}

	static async Task DiagnoseCameraXWithoutItsCamerasAsync(List<Exception> failures)
	{
		try
		{
			var provider = await GetNativeCameraProviderAsync();
			var cameraXCamerasFirst = provider.AvailableCameraInfos.Count;
			if (cameraXCamerasFirst > 0)
			{
				return;
			}

			await Task.Delay(CameraWedgeSignature.ConfirmationDelay);
			var cameraXCamerasSecond = provider.AvailableCameraInfos.Count;
			var platformCameraIds = await ReadCamera2CameraIdsAsync();

			if (CameraWedgeSignature.FindLostCameras(cameraXCamerasFirst, cameraXCamerasSecond, platformCameraIds, CameraWedgeSignature.ConfirmationDelay) is string lost)
			{
				JavaThreadDump.Write(cameraWedgeLogTag, "CameraX lost its cameras: Java stacks", JavaThreadDump.Capture());
				// In the failure that this detects the camera thread was still stuck in close, so the ART dump names its native frame.
				var artDump = RequestArtDumpOnce();
				MarkTheCameraStackWedged($"{lost} Java stacks: logcat tag {cameraWedgeLogTag}. {artDump}", failures);
			}
		}
		catch (Exception ex)
		{
			failures.Add(new Xunit.Sdk.XunitException($"Diagnosing CameraX without its cameras failed: {ex}"));
		}
	}

	static async Task<string> DescribeCameraServiceAsync()
	{
		try
		{
			var monitor = await CameraAvailabilityMonitor.GetAsync();
			return CameraClosedCheck.Evaluate(monitor.CameraIds, monitor.Snapshot(), CameraClosedCheck.StableWindow).Description;
		}
		catch (Exception ex)
		{
			return $"unavailable ({ex.Message})";
		}
	}

	static async Task<string> DescribeNativeCameraStatesAsync()
	{
		var provider = await GetNativeCameraProviderAsync();
		var states = provider.AvailableCameraInfos.Select(info => $"{GetNativeCameraId(info)}={GetNativeCameraState(info)}").ToList();
		return states.Count == 0 ? "none" : string.Join(", ", states);
	}

	static async Task<IReadOnlyList<string>?> ReadCamera2CameraIdsAsync()
	{
		try
		{
			var manager = (Android.Hardware.Camera2.CameraManager?)AppContext.GetSystemService(Context.CameraService)
				?? throw new InvalidOperationException("The app has no Camera2 CameraManager.");

			// A hung cameraserver must not hang the cleanup.
			return await Task.Run(() => (IReadOnlyList<string>)(manager.GetCameraIdList() ?? [])).WaitAsync(TimeSpan.FromSeconds(10));
		}
		catch (Exception ex)
		{
			Android.Util.Log.Warn(cameraWedgeLogTag, $"Camera2 did not list its cameras: {ex.Message}");
			return null;
		}
	}

	static string RequestArtDumpOnce()
	{
		if (!JavaThreadDump.CanRequestArtDump)
		{
			return "ART dump: not requested on Android 7, where SIGQUIT aborts the app.";
		}

		var pid = Android.OS.Process.MyPid();
		if (Interlocked.Exchange(ref artDumpRequested, 1) != 0)
		{
			return $"ART dump: sent once already for pid {pid} by an earlier diagnosis.";
		}

		JavaThreadDump.RequestArtDump();
		return $"ART dump of every thread (Java and native): SIGQUIT sent at {DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)}; ART writes it under /data/anr for pid {pid}; reading it needs adb root.";
	}

	static void MarkTheCameraStackWedged(string reason, List<Exception> failures)
	{
		Interlocked.CompareExchange(ref wedgedCameraStack, reason, null);
		Android.Util.Log.Error(cameraWedgeLogTag, "WEDGED: " + reason);
		failures.Add(new Xunit.Sdk.XunitException($"The camera stack of this process is wedged; later camera tests fail at once. {reason}"));
	}

	sealed class AsyncVoidExceptionGuard : SynchronizationContext
	{
		readonly List<Exception> exceptions = [];

		public SynchronizationContext? Inner { get; set; }

		public IReadOnlyList<Exception> Snapshot()
		{
			lock (exceptions)
			{
				return [.. exceptions];
			}
		}

		public override void Post(SendOrPostCallback d, object? state)
		{
			void Run(object? callbackState)
			{
				try
				{
					d(callbackState);
				}
				catch (Exception ex)
				{
					lock (exceptions)
					{
						exceptions.Add(ex);
					}
				}
			}

			if (Inner is null)
			{
				ThreadPool.QueueUserWorkItem(Run, state);
			}
			else
			{
				Inner.Post(Run, state);
			}
		}

		public override void Send(SendOrPostCallback d, object? state) => d(state);

		public override SynchronizationContext CreateCopy() => this;
	}
}