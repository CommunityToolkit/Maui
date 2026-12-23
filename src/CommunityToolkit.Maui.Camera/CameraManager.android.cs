using System.Diagnostics;
using Android.Content;
using Android.Runtime;
using Android.Views;
using AndroidX.Camera.Camera2.InterOp;
using AndroidX.Camera.Core;
using AndroidX.Camera.Core.ResolutionSelector;
using AndroidX.Camera.Extensions;
using AndroidX.Camera.Lifecycle;
using AndroidX.Camera.Video;
using AndroidX.Core.Content;
using AndroidX.Core.Util;
using AndroidX.Lifecycle;
using CommunityToolkit.Maui.Extensions;
using Java.Lang;
using Java.Util.Concurrent;
using Image = Android.Media.Image;
using Math = System.Math;
using Object = Java.Lang.Object;

namespace CommunityToolkit.Maui.Core;

public class CameraConsumer : Object, IConsumer
{
	readonly TaskCompletionSource? finalizeTcs;
	readonly VideoRecordingState? recordingState;

	public CameraConsumer(TaskCompletionSource finalizeTcs)
	{
		this.finalizeTcs = finalizeTcs;
	}

	internal CameraConsumer(VideoRecordingState recordingState)
	{
		this.recordingState = recordingState;
	}

	internal int Error { get; private set; } = VideoRecordEvent.Finalize.ErrorNone;

	internal string? FailureReason { get; private set; }

	public void Accept(Object? videoRecordEvent)
	{
		switch (videoRecordEvent)
		{
			case VideoRecordEvent.Start:
				recordingState?.OnStarted();
				break;
			case VideoRecordEvent.Finalize finalizeEvent:
				// CameraX finalizes a recording that failed with an error (the storage is full, the camera closed, ...) also when the video
				// recorded until then is in the file, so the error is kept for StopVideoRecording to decide whether that video can be played
				if (finalizeEvent.HasError)
				{
					Error = finalizeEvent.Error;
					var error = $"CameraX finalized the recording with VideoRecordEvent.Finalize error code {finalizeEvent.Error}";
					FailureReason = finalizeEvent.Cause?.Message is { Length: > 0 } causeMessage
						? $"{error} - {causeMessage}"
						: error;
				}

				recordingState?.OnFinalized(new CameraException($"Video recording finished before it started (CameraX error {finalizeEvent.Error})."));
				finalizeTcs?.TrySetResult();
				break;
		}
	}
}
partial class CameraManager
{
	const string cameraPermissionNotGrantedMessage = "Camera permission is not granted. Please enable it in the app settings.";

	readonly Context context = mauiContext.Context ?? throw new CameraException($"Unable to retrieve {nameof(Context)}");

	// StartVideoRecording and StopVideoRecording both wait for CameraX: without this, one could work on a recording that the other one
	// is ending or replacing
	readonly SemaphoreSlim videoRecordingSemaphoreSlim = new(1, 1);
	readonly SemaphoreSlim cameraPreviewSemaphoreSlim = new(1, 1);

	NativePlatformCameraPreviewView? previewView;
	PreviewEffectAdapter? previewEffectAdapter;
	CameraPreviewEffectFailureReporter? previewEffectFailureReporter;
	(CameraPreviewEffectFailureReporter Reporter, System.Exception Failure)? pendingPreviewEffectFailure;

	// Set while the toolkit switched the viewfinder to the Compatible mode in this session, so that the session end gives back the mode it found
	NativePlatformCameraPreviewView.ImplementationMode? viewfinderModeToRestore;
	IExecutorService? cameraExecutor;
	IExecutorService? frameAnalysisExecutor;
	PlatformCameraScenario? activeScenario;
	UseCase? scenarioUseCase;
	CameraScenarioFailureReporter? scenarioFailureReporter;
	CameraScenario? claimedScenario;
	IExecutorService? focusAndMeteringExecutor;
	ProcessCameraProvider? processCameraProvider;
	ImageCapture? imageCapture;
	ImageCallBack? imageCallback;
	VideoCapture? videoCapture;
	Recorder? videoRecorder;

	// CameraX's Recorder runs the source-state changes of a detached VideoCapture only after it finishes the recording it is still ending,
	// so a recording that it starts in that window is finalized with ERROR_SOURCE_INACTIVE
	bool hasVideoRecorderRecorded;
	Recording? videoRecording;
	ICamera? camera;
	ICameraControl? cameraControl;
	Preview? cameraPreview;
	ResolutionSelector? resolutionSelector;
	ResolutionFilter? resolutionFilter;
	ResolutionSelector? previewResolutionSelector;
	PreviewResolutionFilter? previewResolutionFilter;
	OrientationListener? orientationListener;
	ScreenRotationListener? screenRotationListener;
	ActivityResumedObserver? activityResumedObserver;
	Java.IO.File? videoRecordingFile;
	CameraConsumer? videoRecordingConsumer;
	VideoRecordingState? videoRecordingState;
	Stream? videoRecordingStream;
	// A rebuilt use case starts without the sensor rotation, and OrientationEventListener reports only changes
	int? targetRotation;
	int extensionMode = ExtensionMode.Auto;
	bool isExtensionModeExplicit;
	bool isDisposed;

	bool isPreviewViewOfTheApp;

	bool isCameraSwitchDeferred;

	// Android cannot tell a camera permission that the app has not asked for yet from a denied one, and an app often asks for it while the view
	// connects its camera: a start that failed only for the missing permission is retried once the activity resumes with it, as CameraX opened
	// the camera by itself before the start checked the permission
	bool isWaitingForCameraPermission;

	// Counts the starts that completed, so that a start which waited for another one can tell that the other one did its work
	int completedCameraPreviewStarts;

	CaptureSessionMode currentSessionMode = CaptureSessionMode.Photo;
	enum CaptureSessionMode { Photo, Video }

	bool IsCapturePhotoSession => currentSessionMode is CaptureSessionMode.Photo;

	public async Task SetExtensionMode(int mode, CancellationToken token)
	{
		extensionMode = mode;
		isExtensionModeExplicit = true;
		if (cameraView.SelectedCamera is null
			|| processCameraProvider is null
			|| cameraPreview is null)
		{
			return;
		}

		// Binding the use cases again would make CameraX finalize the running recording: the new extension mode applies when the
		// session is bound next (StopVideoRecording binds the photo session)
		if (IsRecordingBound())
		{
			return;
		}

		await RebindCurrentSessionAsync(token);
	}

	public void Dispose()
	{
		// Work that still waits for CameraX (connecting, binding the camera, finalizing a recording) ends with ObjectDisposedException
		// instead of using what is released here
		isDisposed = true;

		CleanupVideoRecordingResources();

		// The ProcessCameraProvider is process-wide, and CameraX hands the same camera and CameraControl to every manager bound to the same
		// LifecycleOwner, so their managed peers are shared: release them, never dispose them.
		UnbindUseCases();
		processCameraProvider = null;

		camera = null;
		cameraControl = null;

		cameraPreview?.Dispose();
		cameraPreview = null;

		// Unbinding the ImageCapture aborted the captures that were still pending, and CameraX queued their onError on the
		// camera executor: the callback is disposed after them, on the same executor
		if (imageCallback is not null)
		{
			if (cameraExecutor is null)
			{
				imageCallback.Dispose();
			}
			else
			{
				cameraExecutor.Execute(new Runnable(imageCallback.Dispose));
			}

			imageCallback = null;
		}

		// The executor runs what was queued before (the callbacks above), then its thread ends
		cameraExecutor?.Shutdown();
		cameraExecutor?.Dispose();
		cameraExecutor = null;

		frameAnalysisExecutor?.Shutdown();
		frameAnalysisExecutor?.Dispose();
		frameAnalysisExecutor = null;

		// The interrupt frees a thread that waits for the camera in StartFocusAndMetering
		focusAndMeteringExecutor?.ShutdownNow();
		focusAndMeteringExecutor?.Dispose();
		focusAndMeteringExecutor = null;

		imageCapture?.Dispose();
		imageCapture = null;

		videoCapture?.Dispose();
		videoCapture = null;

		videoRecorder?.Dispose();
		videoRecorder = null;

		// The PreviewView of an app's CameraViewHandler.PlatformViewFactory stays the app's (see AdoptPlatformView)
		if (!isPreviewViewOfTheApp)
		{
			previewView?.Dispose();
		}

		previewView = null;

		resolutionSelector?.Dispose();
		resolutionSelector = null;

		resolutionFilter?.Dispose();
		resolutionFilter = null;

		previewResolutionSelector?.Dispose();
		previewResolutionSelector = null;

		previewResolutionFilter?.Dispose();
		previewResolutionFilter = null;

		orientationListener?.Disable();
		orientationListener?.Dispose();
		orientationListener = null;

		if (screenRotationListener is not null)
		{
			GetDisplayManager()?.UnregisterDisplayListener(screenRotationListener);
			screenRotationListener.Dispose();
			screenRotationListener = null;
		}

		if (activityResumedObserver is not null && context is ILifecycleOwner lifecycleOwner)
		{
			lifecycleOwner.Lifecycle.RemoveObserver(activityResumedObserver);
			activityResumedObserver.Dispose();
			activityResumedObserver = null;
		}

		videoRecordingStream?.Dispose();
		videoRecordingStream = null;
	}

	static bool DoesRemovingASurfaceViewPreviewCrash => OperatingSystem.IsAndroidVersionAtLeast(26) && !OperatingSystem.IsAndroidVersionAtLeast(32);

	// IN the future change the return type to be an alias
	public NativePlatformCameraPreviewView CreatePlatformView()
	{
		var platformView = new NativePlatformCameraPreviewView(context);
		if (NativePlatformCameraPreviewView.ScaleType.FitCenter is not null)
		{
			platformView.SetScaleType(NativePlatformCameraPreviewView.ScaleType.FitCenter);
		}

		// A cropped picture is larger than the view, and MAUI's layouts let their children draw outside of their bounds
		platformView.OutlineProvider = ViewOutlineProvider.Bounds;
		platformView.ClipToOutline = true;

		// Android 8.0 through 12 can crash natively when a SurfaceView is removed while its position updates run on a render thread; AOSP 2cafd8b44d0b fixed it in Android 12L
		if (DoesRemovingASurfaceViewPreviewCrash)
		{
			platformView.SetImplementationMode(NativePlatformCameraPreviewView.ImplementationMode.Compatible);
		}

		UsePreviewView(platformView);

		return platformView;
	}

	// The PreviewView of an app's CameraViewHandler.PlatformViewFactory keeps the scale type that the app gave it until the app sets PreviewAspect, and stays the
	// app's: Dispose leaves its managed peer alone, through which the app may still use the view
	public void AdoptPlatformView(NativePlatformCameraPreviewView platformView)
	{
		isPreviewViewOfTheApp = true;
		UsePreviewView(platformView);
	}

	public partial void UpdateFlashMode(CameraFlashMode flashMode)
	{
		if (imageCapture is null)
		{
			return;
		}

		imageCapture.FlashMode = flashMode.ToPlatform();
	}

	public partial void UpdateIsTorchOn(bool isTorchOn)
	{
		if (cameraControl is null)
		{
			return;
		}

		cameraControl.EnableTorch(isTorchOn);
	}

	public partial void UpdateZoom(float zoomLevel)
	{
		cameraControl?.SetZoomRatio(zoomLevel);
	}

	public partial void UpdatePreviewAspect()
	{
		if (previewView is null || (isPreviewViewOfTheApp && !IsPreviewAspectSet))
		{
			return;
		}

		var scaleType = IsPreviewCropped
			? NativePlatformCameraPreviewView.ScaleType.FillCenter
			: NativePlatformCameraPreviewView.ScaleType.FitCenter;
		if (scaleType is not null)
		{
			previewView.SetScaleType(scaleType);
		}
	}

	public async partial ValueTask UpdateCaptureResolution(Size resolution, CancellationToken token)
	{
		if (resolutionFilter is not null)
		{
			if (Math.Abs(resolutionFilter.TargetSize.Width - resolution.Width) < double.Epsilon &&
				Math.Abs(resolutionFilter.TargetSize.Height - resolution.Height) < double.Epsilon)
			{
				return;
			}
		}

		var targetSize = new Android.Util.Size((int)resolution.Width, (int)resolution.Height);

		if (resolutionFilter is null)
		{
			resolutionFilter = new ResolutionFilter(targetSize);
		}
		else
		{
			resolutionFilter.TargetSize = targetSize;
		}

		previewResolutionFilter ??= new PreviewResolutionFilter(resolutionFilter, cameraView);

		resolutionSelector?.Dispose();
		resolutionSelector = CreateResolutionSelector(resolutionFilter);

		previewResolutionSelector?.Dispose();
		previewResolutionSelector = CreateResolutionSelector(previewResolutionFilter);

		if (isInitialized && IsCapturePhotoSession)
		{
			RebuildCameraPreview();
			RebuildImageCapture();
			await RestartCameraPreview(token);
		}
	}

	// `.SetResolutionFilter()` should never return null
	// According to the Android docs, `ResolutionSelector.Builder.setResolutionFilter(ResolutionFilter)` returns a `NonNull` object
	// `ResolutionSelector.Builder.SetResolutionFilter(ResolutionFilter)` returning a nullable object in .NET for Android is likely a C# Binding mistake
	static ResolutionSelector CreateResolutionSelector(IResolutionFilter filter) =>
		new ResolutionSelector.Builder()
			.SetAllowedResolutionMode(ResolutionSelector.PreferHigherResolutionOverCaptureRate)?
			.SetResolutionFilter(filter)
			?.Build() ?? throw new InvalidOperationException("Unable to Set Resolution Filter");

	static int GetSurfaceRotation(int orientationDegrees) => orientationDegrees switch
	{
		>= 45 and < 135 => (int)SurfaceOrientation.Rotation270,
		>= 135 and < 225 => (int)SurfaceOrientation.Rotation180,
		>= 225 and < 315 => (int)SurfaceOrientation.Rotation90,
		_ => (int)SurfaceOrientation.Rotation0
	};

	void UsePreviewView(NativePlatformCameraPreviewView platformView)
	{
		imageCallback = new ImageCallBack(cameraView);
		previewView = platformView;

		cameraExecutor = Executors.NewSingleThreadExecutor() ?? throw new CameraException($"Unable to retrieve {nameof(IExecutorService)}");
		focusAndMeteringExecutor = Executors.NewSingleThreadExecutor() ?? throw new CameraException($"Unable to retrieve {nameof(IExecutorService)}");
		orientationListener = new OrientationListener(OnOrientationChanged, context);
		orientationListener.Enable();

		screenRotationListener = new ScreenRotationListener(OnScreenChanged);
		GetDisplayManager()?.RegisterDisplayListener(screenRotationListener, new Android.OS.Handler(Android.OS.Looper.MainLooper ?? throw new InvalidOperationException("Android has no main looper.")));

		// Observed for the lifetime of the manager rather than only while a start waits for the camera permission: a lifecycle accepts
		// observers only on the main thread, on which the platform view is created and disposed, while a start can fail on any thread
		if (activityResumedObserver is null && context is ILifecycleOwner lifecycleOwner)
		{
			activityResumedObserver = new ActivityResumedObserver(OnActivityResumed);
			lifecycleOwner.Lifecycle.AddObserver(activityResumedObserver);
		}
	}

	private async partial Task PlatformConnectCamera(CancellationToken token)
	{
		var cameraProviderFuture = ProcessCameraProvider.GetInstance(context);
		if (previewView is null)
		{
			return;
		}

		var cameraProviderTCS = new TaskCompletionSource();

		// The listener runs later on the UI thread, outside of this method: its outcome completes ConnectCamera, nothing escapes from it
		cameraProviderFuture.AddListenerOnMainThread(context, async () =>
		{
			try
			{
				// Dispose released what the use cases need before CameraX answered: connect nothing. The released camera ends the connection like
				// a cancellation, which ConnectCamera ends quietly, instead of an error that the view would report although it is gone
				if (isDisposed)
				{
					cameraProviderTCS.TrySetCanceled();
					return;
				}

				processCameraProvider = (ProcessCameraProvider)(cameraProviderFuture.Get() ?? throw new CameraException($"Unable to retrieve {nameof(ProcessCameraProvider)}"));

				InitializeUseCases();
				await PlatformStartCameraPreview(token);

				cameraProviderTCS.SetResult();
			}
			catch (OperationCanceledException ex)
			{
				cameraProviderTCS.TrySetCanceled(ex.CancellationToken);
			}
			catch (System.Exception ex)
			{
				cameraProviderTCS.TrySetException(ex);
			}
		});

		// Not cancelled by the token, which only cancels the start of the preview: a StartCameraPreview while the view connects waits for this
		// connection, which must have prepared the use cases by then
		await cameraProviderTCS.Task;
	}

	void InitializeUseCases()
	{
		RebuildCameraPreview();
		RebuildImageCapture();
		RebuildVideoCapture();
	}

	void RebuildCameraPreview()
	{
		ArgumentNullException.ThrowIfNull(cameraExecutor);
		ArgumentNullException.ThrowIfNull(previewResolutionSelector);

		if (cameraPreview is not null)
		{
			processCameraProvider?.Unbind(cameraPreview);
			cameraPreview.Dispose();
		}
		var previewBuilder = new Preview.Builder();
		previewBuilder.SetResolutionSelector(previewResolutionSelector);
		cameraPreview = previewBuilder.Build() ?? throw new InvalidOperationException("CameraX did not build the Preview.");
		cameraPreview.SetSurfaceProvider(cameraExecutor, previewView?.SurfaceProvider);

		if (targetRotation is int rotation)
		{
			cameraPreview.TargetRotation = GetPreviewTargetRotation(rotation);
		}
	}

	void RebuildImageCapture() => ReplaceImageCapture(CreateImageCapture(currentSessionMode));

	ImageCapture CreateImageCapture(CaptureSessionMode sessionMode)
	{
		ArgumentNullException.ThrowIfNull(resolutionSelector);

		var imageCaptureMode = sessionMode switch
		{
			CaptureSessionMode.Video => ImageCapture.CaptureModeMinimizeLatency,
			_ => ImageCapture.CaptureModeMaximizeQuality
		};

		// A new ImageCapture starts with CameraX's default flash mode, not the one of the view
		var imageCaptureBuilder = new ImageCapture.Builder();
		imageCaptureBuilder.SetCaptureMode(imageCaptureMode);
		imageCaptureBuilder.SetFlashMode(cameraView.CameraFlashMode.ToPlatform());
		imageCaptureBuilder.SetResolutionSelector(resolutionSelector);
		var newImageCapture = imageCaptureBuilder.Build() ?? throw new InvalidOperationException("CameraX did not build the ImageCapture.");

		if (targetRotation is int rotation)
		{
			newImageCapture.TargetRotation = rotation;
		}

		return newImageCapture;
	}

	// The current ImageCapture is released once its replacement exists, so that a failure while creating the replacement (an undefined
	// CameraFlashMode) never leaves a disposed ImageCapture behind
	void ReplaceImageCapture(ImageCapture replacement)
	{
		if (imageCapture is not null)
		{
			processCameraProvider?.Unbind(imageCapture);
			imageCapture.Dispose();
		}

		imageCapture = replacement;
	}

	void RebuildVideoCapture()
	{
		if (videoCapture is not null)
		{
			processCameraProvider?.Unbind(videoCapture);
			videoCapture.Dispose();
		}
		videoRecorder?.Dispose();
		hasVideoRecorderRecorded = false;

		// The Recorder runs on the I/O executor of CameraX (its default), not on the camera executor: it still finalizes recordings
		// and releases its encoders after its VideoCapture is unbound, which the camera executor that Dispose shuts down would reject
		var videoRecorderBuilder = new Recorder.Builder();

		if (Quality.Highest is not null)
		{
			videoRecorderBuilder.SetQualitySelector(QualitySelector.From(Quality.Highest));
		}
		videoRecorder = videoRecorderBuilder.Build();
		videoCapture = VideoCapture.WithOutput(videoRecorder);

		if (targetRotation is int rotation)
		{
			videoCapture?.TargetRotation = rotation;
		}
	}

	Task BindPhotoSessionAsync(CancellationToken token) => BindSessionAsync(CaptureSessionMode.Photo, token);

	Task BindVideoSessionAsync(CancellationToken token) => BindSessionAsync(CaptureSessionMode.Video, token);

	// CameraX resolves the camera selector first, and the session and its use cases are read once it answered: a session switch or a new
	// capture resolution can have replaced (and disposed) the use cases meanwhile, and a recording can have started.
	async Task BindSessionAsync(CaptureSessionMode? sessionMode, CancellationToken token)
	{
		if (processCameraProvider is null || cameraView.SelectedCamera is not CameraInfo selectedCamera)
		{
			return;
		}

		var cameraSelector = await EnableModes(selectedCamera, (sessionMode ?? currentSessionMode) is CaptureSessionMode.Photo && IsBindingScenario(), token);

		ObjectDisposedException.ThrowIf(isDisposed, this);

		// Binding the use cases again would make CameraX finalize the recording that started meanwhile, whose session is bound already
		if (IsRecordingBound())
		{
			return;
		}

		try
		{
			BindSession(sessionMode ?? currentSessionMode, cameraSelector, selectedCamera);
		}
		catch
		{
			// A failed bind must not leave the viewfinder in the effect's TextureView mode until the next unbind
			DetachPreviewEffect();
			RestoreViewfinderMode();
			DetachScenario();
			throw;
		}
	}

	void BindSession(CaptureSessionMode sessionMode, CameraSelector cameraSelector, CameraInfo selectedCamera)
	{
		if (processCameraProvider is null || cameraPreview is null || imageCapture is null)
		{
			return;
		}

		previewResolutionFilter?.IsPhotoSession = sessionMode is CaptureSessionMode.Photo;

		if (sessionMode is CaptureSessionMode.Video)
		{
			if (videoCapture is not null)
			{
				UnbindUseCases();
				AttachPreviewEffect();
				OnCameraBound(BindCamera(processCameraProvider, cameraSelector, cameraPreview, imageCapture, videoCapture));
				ReportPendingPreviewEffectFailure();
			}
			return;
		}

		UnbindUseCases();
		AttachPreviewEffect();
		var scenario = cameraView.Scenario;
		CameraScenarioFailureReporter? attachFailureReporter = null;
		System.Exception? attachFailure = null;

		// CameraX cannot guarantee a session with preview, still capture, video and analysis together.
		if (scenario is FrameAnalysisCameraScenario or PlatformCameraScenario)
		{
			var failureReporter = new CameraScenarioFailureReporter(scenario, cameraView.ReportScenarioFailure);
			scenarioFailureReporter = failureReporter;
			try
			{
				scenario.ClaimFor(this);
				claimedScenario = scenario;
				frameAnalysisExecutor ??= Executors.NewSingleThreadExecutor()
					?? throw new CameraException("Unable to create the frame analysis executor.");
				var scenarioToAttach = scenario is FrameAnalysisCameraScenario processor
					? new FrameAnalysisAdapter(processor, failureReporter)
					: (PlatformCameraScenario)scenario;
				activeScenario = scenarioToAttach;
				scenarioUseCase = scenarioToAttach.CreateUseCaseForSession(new PlatformCameraSession(selectedCamera, frameAnalysisExecutor));
				if (scenarioUseCase is ImageAnalysis analysis && targetRotation is int rotation)
				{
					analysis.TargetRotation = rotation;
				}

				var boundCamera = BindCamera(processCameraProvider, cameraSelector, cameraPreview, imageCapture, scenarioUseCase);
				OnCameraBound(boundCamera);
				scenarioToAttach.AttachToSession();
				ReportPendingPreviewEffectFailure();
				return;
			}
			catch (System.Exception exception)
			{
				DetachScenario();
				Trace.TraceWarning($"Camera analysis is unavailable for this session: {exception}");
				attachFailureReporter = failureReporter;
				attachFailure = exception;
			}
		}

		OnCameraBound(BindCamera(processCameraProvider, cameraSelector, cameraPreview, imageCapture));

		// An ErrorOccurred handler can stop the preview, which must not be undone by the fallback bind that this report would precede
		if (attachFailureReporter is not null && attachFailure is not null)
		{
			attachFailureReporter.ReportAttachFailure(attachFailure);
		}

		ReportPendingPreviewEffectFailure();
	}

	// Runs on the main thread, before the bind, so that the bind's surface request already uses the viewfinder mode that the effect needs
	void AttachPreviewEffect()
	{
		pendingPreviewEffectFailure = null;
		if (cameraView.PreviewEffect is not CameraPreviewEffect previewEffect)
		{
			return;
		}

		var failureReporter = new CameraPreviewEffectFailureReporter(previewEffect, cameraView.ReportPreviewEffectFailure);
		previewEffectFailureReporter = failureReporter;
		try
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(31))
			{
				throw new PlatformNotSupportedException("Preview effects need Android 12 (API 31) or later.");
			}

			var viewfinder = previewView ?? throw new CameraException("The camera has no viewfinder.");
			UseCompatibleViewfinder(viewfinder);
			previewEffectAdapter = new PreviewEffectAdapter(viewfinder, previewEffect, failureReporter);
		}
		catch (System.Exception exception)
		{
			DetachPreviewEffect();
			pendingPreviewEffectFailure = (failureReporter, exception);
		}
	}

	// An ErrorOccurred handler can stop the preview, which must not be undone by the bind that this report follows
	void ReportPendingPreviewEffectFailure()
	{
		var pending = pendingPreviewEffectFailure;
		pendingPreviewEffectFailure = null;
		pending?.Reporter.ReportAttachFailure(pending.Value.Failure);
	}

	void DetachPreviewEffect()
	{
		previewEffectFailureReporter?.StopReporting();
		previewEffectFailureReporter = null;
		if (OperatingSystem.IsAndroidVersionAtLeast(31))
		{
			previewEffectAdapter?.Dispose();
		}

		previewEffectAdapter = null;
	}

	void UseCompatibleViewfinder(NativePlatformCameraPreviewView viewfinder)
	{
		if (viewfinderModeToRestore is not null)
		{
			return;
		}

		var currentMode = viewfinder.GetImplementationMode() ?? throw new CameraException("Unable to determine the camera preview mode.");
		if (currentMode == NativePlatformCameraPreviewView.ImplementationMode.Compatible)
		{
			return;
		}

		viewfinderModeToRestore = currentMode;
		// A SurfaceView composes outside the view's RenderNode, so a RenderEffect would not see the camera pixels
		viewfinder.SetImplementationMode(NativePlatformCameraPreviewView.ImplementationMode.Compatible);
		if (targetRotation is int deviceRotation)
		{
			cameraPreview?.TargetRotation = GetPreviewTargetRotation(deviceRotation);
		}
	}

	// A TextureView viewfinder turns the image by the Preview's target rotation, so it has to follow the screen:
	// following the device would draw it sideways on a page that doesn't rotate. A SurfaceView viewfinder uses the screen's rotation by itself
	int GetPreviewTargetRotation(int deviceRotation) =>
		previewView is NativePlatformCameraPreviewView viewfinder
		&& viewfinder.GetImplementationMode() == NativePlatformCameraPreviewView.ImplementationMode.Compatible
		&& viewfinder.Display is Android.Views.Display screen
			? (int)screen.Rotation
			: deviceRotation;

	void RestoreViewfinderMode()
	{
		if (viewfinderModeToRestore is NativePlatformCameraPreviewView.ImplementationMode modeToRestore)
		{
			viewfinderModeToRestore = null;
			previewView?.SetImplementationMode(modeToRestore);
		}
	}

	public partial void UpdatePreviewEffect()
	{
		if (cameraPreview is null || processCameraProvider?.IsBound(cameraPreview) is not true)
		{
			return;
		}

		// The mode stays Compatible when the effect is removed, so that turning an effect off and on again doesn't blink
		DetachPreviewEffect();
		var wasModeSwitched = viewfinderModeToRestore is not null;
		AttachPreviewEffect();
		if (!wasModeSwitched && viewfinderModeToRestore is not null)
		{
			cameraPreview.SetSurfaceProvider(cameraExecutor, previewView?.SurfaceProvider);
		}

		ReportPendingPreviewEffectFailure();
	}

	void DetachScenario()
	{
		var failureReporter = scenarioFailureReporter;
		scenarioFailureReporter = null;
		failureReporter?.StopReportingFrameFailures();

		if (scenarioUseCase is not null)
		{
			processCameraProvider?.Unbind(scenarioUseCase);
			scenarioUseCase = null;
		}

		var scenario = activeScenario;
		activeScenario = null;
		try
		{
			scenario?.DetachFromSession();
		}
		catch (System.Exception exception)
		{
			Trace.TraceWarning($"Unable to detach the camera scenario: {exception}");
			if (!isDisposed)
			{
				failureReporter?.ReportDetachFailure(exception);
			}
		}
		finally
		{
			claimedScenario?.ReleaseClaim(this);
			claimedScenario = null;
		}
	}

	// CameraX resolves the camera selector and the new ImageCapture is created before anything changes, so that a cancelled token (or an
	// ImageCapture that can not be created) leaves the current session as it was.
	async Task SwitchSessionAsync(CaptureSessionMode sessionMode, bool bindSession, CancellationToken token)
	{
		var selectedCamera = cameraView.SelectedCamera;
		var cameraSelector = bindSession && selectedCamera is not null
			? await EnableModes(selectedCamera, sessionMode is CaptureSessionMode.Photo && IsBindingScenario(), token)
			: null;

		ObjectDisposedException.ThrowIf(isDisposed, this);

		var sessionImageCapture = CreateImageCapture(sessionMode);
		currentSessionMode = sessionMode;
		ReplaceImageCapture(sessionImageCapture);

		if (!bindSession)
		{
			UnbindUseCases();
		}
		else if (cameraSelector is not null && selectedCamera is not null)
		{
			BindSession(sessionMode, cameraSelector, selectedCamera);
		}
	}

	// Called once no recording runs any more, also when the token of the call was cancelled meanwhile. A preview that the app stopped stays
	// stopped. A camera switch that waited for the recording to end completes now, the way UpdateCurrentCamera completes a switch.
	async Task ReturnToPhotoSessionAsync()
	{
		if (isDisposed)
		{
			return;
		}

		// A selection that came back to the camera of the recording (for example through null) needs no other camera: the photo session is
		// bound to that camera again, as after a recording without a switch, instead of closing the camera and opening it again
		var completeCameraSwitch = isCameraSwitchDeferred && isInitialized && !IsBoundTo(cameraView.SelectedCamera);
		isCameraSwitchDeferred = false;

		await SwitchSessionAsync(CaptureSessionMode.Photo, bindSession: isInitialized && !completeCameraSwitch, CancellationToken.None);

		if (!completeCameraSwitch)
		{
			return;
		}

		var stopCameraPreviewToken = stopCameraPreviewTokenSource.Token;
		try
		{
			await PlatformStartCameraPreview(stopCameraPreviewToken);
		}
		catch (OperationCanceledException) when (stopCameraPreviewToken.IsCancellationRequested)
		{
			// The app stopped the preview while the switch waited for CameraX: the preview stays stopped, and the recording that ended still
			// returns its video
		}
		catch (System.Exception ex) when (!isDisposed)
		{
			// Like a switch to a camera that can not be bound (CameraViewHandler.MapSelectedCamera reports it), which keeps the preview
			// started for the next selection: the recording that ended is not affected
			Trace.TraceError($"{nameof(CameraManager)}: unable to switch to the selected camera: {ex}");
		}
	}

	bool IsBoundTo(CameraInfo? cameraInfo) => camera is not null
		&& cameraInfo is not null
		&& string.Equals(Camera2CameraInfo.From(camera.CameraInfo)?.CameraId, cameraInfo.DeviceId, StringComparison.Ordinal);

	// CameraX finalizes a recording as soon as its VideoCapture is unbound, which binding the use cases again does
	bool IsRecordingBound() => videoRecording is not null
		&& videoCapture is not null
		&& processCameraProvider?.IsBound(videoCapture) is true;

	// The ProcessCameraProvider is process-wide, so only the use cases of this manager are unbound
	void UnbindUseCases()
	{
		UseCase[] useCases = [.. new UseCase?[] { cameraPreview, imageCapture, videoCapture }.OfType<UseCase>()];
		processCameraProvider?.Unbind(useCases);
		DetachPreviewEffect();
		RestoreViewfinderMode();
		DetachScenario();
	}

	void OnCameraBound(ICamera boundCamera)
	{
		camera = boundCamera;
		cameraControl = boundCamera.CameraControl;

		// CameraX starts a camera that is bound again with its defaults (zoom ratio 1, torch off)
		RequestZoomOfTheView();
		UpdateIsTorchOn(cameraView.IsTorchOn);
	}

	// CameraX's camera thread publishes zoom ratio 1 when it detaches the use cases, which can come after this zoom request was published (the
	// request itself still reaches the camera), so the zoom of the view is requested again once CameraX answered
	void RequestZoomOfTheView() =>
		cameraControl?.SetZoomRatio(cameraView.ZoomFactor)?.AddListenerOnMainThread(context, () => UpdateZoom(cameraView.ZoomFactor));

	Task RebindCurrentSessionAsync(CancellationToken token) => BindSessionAsync(null, token);

	bool IsPhotoSessionBound()
	{
		return IsSessionBound(CaptureSessionMode.Photo);
	}

	bool IsVideoSessionBound()
	{
		return IsSessionBound(CaptureSessionMode.Video);
	}

	bool IsSessionBound(CaptureSessionMode mode)
	{
		if (processCameraProvider is null || cameraPreview is null || imageCapture is null)
		{
			return false;
		}

		var arePreviewAndImageCaptureBound = processCameraProvider.IsBound(cameraPreview)
			&& processCameraProvider.IsBound(imageCapture);

		return mode switch
		{
			CaptureSessionMode.Video => arePreviewAndImageCaptureBound && videoCapture is not null && processCameraProvider.IsBound(videoCapture),
			_ => arePreviewAndImageCaptureBound
		};
	}

	private async partial Task PlatformStartCameraPreview(CancellationToken token)
	{
		try
		{
			await StartCameraPreviewAsync(token);
		}
		catch (System.Exception ex) when (isDisposed && ex is not OperationCanceledException)
		{
			// The page closed while the start waited for CameraX: the failure of the released manager (an ObjectDisposedException) has no
			// view left to show it in, so the start ends quietly like the connection
		}
	}

	async Task StartCameraPreviewAsync(CancellationToken token)
	{
		// The connection prepares the use cases (see pendingConnection): without this wait, a start while the view connects would do nothing,
		// although a StopCameraPreview can have cancelled the start of the connection
		if (processCameraProvider is null && !pendingConnection.IsCompleted)
		{
			await pendingConnection.WaitAsync(token);
		}

		if (previewView is null || processCameraProvider is null || cameraPreview is null || imageCapture is null)
		{
			return;
		}

		// Before the cancellation check: a later start that is cancelled still cancels the retry of an earlier start without the permission
		isWaitingForCameraPermission = false;

		// A start that StopCameraPreview cancelled while it waited (for the connection, or for CameraX to run the listener of the connection) must
		// not wait for the camera permission: the activity would start the stopped preview when it resumes with the permission
		token.ThrowIfCancellationRequested();

		// The retry of a start without the camera permission (OnActivityResumed) and the start of the app, which asks for the permission and starts
		// the preview once it has it, can overlap while CameraX binds the camera. The start that comes second waits for the first one and does
		// not bind and load the view again: only when the first one bound the camera that is selected now, so that a camera switch that waited
		// for it still opens its camera
		var startsCompletedBeforeWaiting = completedCameraPreviewStarts;
		await cameraPreviewSemaphoreSlim.WaitAsync(token);

		try
		{
			if (startsCompletedBeforeWaiting != completedCameraPreviewStarts && isInitialized && !isDisposed && IsPhotoSessionBound() && IsBoundTo(cameraView.SelectedCamera))
			{
				return;
			}

			cameraView.SelectedCamera ??= cameraProvider.AvailableCameras?.FirstOrDefault() ?? throw new CameraException("No camera available on device");

			// The recording keeps its camera until it ends (see PlatformStopCameraPreviewForCameraSwitch)
			if (isCameraSwitchDeferred && IsRecordingBound())
			{
				return;
			}

			// CameraX binds the use cases also without the camera permission, and then keeps trying to open the camera without reporting anything.
			// Like a denied permission on iOS, Mac Catalyst and Windows, a start without the permission fails and leaves the preview stopped, until
			// StartCameraPreview is called again or the activity resumes with the permission (OnActivityResumed)
			if (!IsCameraPermissionGranted())
			{
				isWaitingForCameraPermission = true;
				throw new CameraException(cameraPermissionNotGrantedMessage);
			}

			// The bound camera can be one that was selected before (bound by a start that this start waited for, or by SetExtensionMode while the
			// preview was stopped): only the selected camera is shown
			if (camera is null || !IsPhotoSessionBound() || !IsBoundTo(cameraView.SelectedCamera))
			{
				try
				{
					await BindPhotoSessionAsync(token);
					token.ThrowIfCancellationRequested();
				}
				catch (System.Exception ex) when (ex is not OperationCanceledException)
				{
					// The selected camera can not be bound (for example an unplugged USB camera): the preview stays started, so that
					// selecting another camera (UpdateCurrentCamera) opens it
					isInitialized = true;
					throw;
				}
			}

			var meteringPointFactory = previewView.MeteringPointFactory ?? throw new InvalidOperationException("The PreviewView has no MeteringPointFactory.");
			var point = meteringPointFactory.CreatePoint(previewView.Width / 2.0f, previewView.Height / 2.0f, 0.1f);
			var action = new FocusMeteringAction.Builder(point).Build();
			StartFocusAndMeteringOffTheUiThread(camera?.CameraControl, action);

			isInitialized = true;
			onLoaded.Invoke();
			completedCameraPreviewStarts++;
		}
		finally
		{
			cameraPreviewSemaphoreSlim.Release();
		}
	}

	// CameraX 1.5 blocks the caller until its camera thread answers (isRepeatingRequestAvailable), and that thread can hang in CameraDevice.close()
	void StartFocusAndMeteringOffTheUiThread(ICameraControl? control, FocusMeteringAction? action)
	{
		if (control is null || action is null || focusAndMeteringExecutor is null)
		{
			return;
		}

		focusAndMeteringExecutor.Execute(new Runnable(() =>
		{
			try
			{
				control.StartFocusAndMetering(action);
			}
			catch (System.Exception ex)
			{
				Trace.TraceWarning($"{nameof(CameraManager)}: unable to start focus and metering: {ex}");
			}
		}));
	}

	// Unbinding the use cases of a recording would make CameraX finalize it, so while a recording runs the switch is deferred until the
	// recording ends (StopVideoRecording, or a StartVideoRecording that replaces it or fails)
	private partial void PlatformStopCameraPreviewForCameraSwitch()
	{
		if (processCameraProvider is not null && isInitialized && IsRecordingBound())
		{
			isCameraSwitchDeferred = true;
			return;
		}

		PlatformStopCameraPreview();
	}

	// StopCameraPreview always stops the preview, also a running recording (CameraX finalizes it) and a camera switch that waits for it
	private partial void PlatformStopCameraPreview()
	{
		isWaitingForCameraPermission = false;

		if (processCameraProvider is null)
		{
			return;
		}

		isCameraSwitchDeferred = false;
		UnbindUseCases();
		isInitialized = false;
	}

	private static partial void PlatformDisconnect()
	{
	}

	bool IsCameraPermissionGranted() =>
		ContextCompat.CheckSelfPermission(context, Android.Manifest.Permission.Camera) is Android.Content.PM.Permission.Granted;

	void OnActivityResumed(bool wasStopped)
	{
		if (wasStopped)
		{
			RestoreZoomAndTorchOfTheReopenedCamera();
		}

		if (isWaitingForCameraPermission && IsCameraPermissionGranted())
		{
			StartCameraPreviewWithTheGrantedPermission();
		}
	}

	// CameraX closes the camera of a stopped activity, which resets its zoom ratio to 1 and turns its torch off (TorchControl.setActive(false)),
	// and opens it again when the activity starts, while ZoomFactor and IsTorchOn keep the state of the view. The activity resumes after CameraX
	// queued the restart on its camera thread, where these requests follow it. Only bound use cases are opened again: a preview that the app
	// stopped stays closed, and use cases that are being replaced get the zoom and the torch of the view when they are bound (OnCameraBound).
	void RestoreZoomAndTorchOfTheReopenedCamera()
	{
		if (cameraPreview is null || processCameraProvider?.IsBound(cameraPreview) is not true)
		{
			return;
		}

		if (cameraView.ZoomFactor is not 1.0f)
		{
			RequestZoomOfTheView();
		}

		if (cameraView.IsTorchOn)
		{
			UpdateIsTorchOn(true);
		}
	}

	// No caller awaits a start that the resume of the activity retries, so an exception that escaped would end the app: its failure is reported
	// like the failures of the work that CameraViewHandler starts on its own
	async void StartCameraPreviewWithTheGrantedPermission()
	{
		var stopCameraPreviewToken = stopCameraPreviewTokenSource.Token;

		try
		{
			await PlatformStartCameraPreview(stopCameraPreviewToken);
		}
		catch (System.Exception ex)
		{
			// Like a camera switch, a start that StopCameraPreview interrupted while it waited for CameraX ends quietly, and so does a start whose
			// view was released meanwhile
			if (!stopCameraPreviewToken.IsCancellationRequested && !isDisposed)
			{
				cameraView.OnErrorOccurred(ex);
			}
		}
	}

	private partial ValueTask PlatformTakePicture(CancellationToken token)
	{
		ArgumentNullException.ThrowIfNull(cameraExecutor);
		ArgumentNullException.ThrowIfNull(imageCallback);

		if (imageCapture is null)
		{
			// CameraView.CaptureImage waits for MediaCaptured or MediaCaptureFailed, so a capture that can not start (the camera never started,
			// for example without a camera) is reported: CaptureImage throws CameraException instead of waiting for its token, as on Windows
			cameraView.OnMediaCapturedFailed("Unable to capture an image because the camera is not initialized.");
			return ValueTask.CompletedTask;
		}

		token.ThrowIfCancellationRequested();
		var callback = imageCallback.CreateForCapture();
		try
		{
			imageCapture.TakePicture(cameraExecutor, callback);
		}
		catch
		{
			if (!ReferenceEquals(callback, imageCallback))
			{
				callback.Dispose();
			}

			throw;
		}
		return ValueTask.CompletedTask;
	}

	private async partial Task PlatformStartVideoRecording(Stream stream, CancellationToken token)
	{
		// A start that arrives while another one still waits for CameraX to start the recording waits for that start instead of starting a
		// second recording. It must not wait for the semaphore first: that is held until the recording started, and the start that then
		// got the semaphore would replace the recording that just started.
		if (videoRecordingState is { Started.IsCompleted: false } pendingRecordingState)
		{
			await pendingRecordingState.Started.WaitAsync(token);
			return;
		}

		await videoRecordingSemaphoreSlim.WaitAsync(token);

		try
		{
			await StartRecordingAsync(stream, token);
		}
		finally
		{
			videoRecordingSemaphoreSlim.Release();
		}
	}

	async Task StartRecordingAsync(Stream stream, CancellationToken token)
	{
		if (previewView is null
			|| processCameraProvider is null
			|| cameraPreview is null
			|| videoCapture is null
			|| videoRecorder is null)
		{
			return;
		}

		if (videoRecordingState is VideoRecordingState previousRecordingState)
		{
			// Like on iOS and Windows, the stream of the latest StartVideoRecording receives the video: the running recording ends and its
			// video is discarded. A start that is still pending never gets here, PlatformStartVideoRecording lets a concurrent start wait for it.
			token.ThrowIfCancellationRequested();
			if (!previousRecordingState.Finalized.IsCompleted)
			{
				videoRecording?.Stop();
			}

			await previousRecordingState.Finalized.WaitAsync(token);

			ObjectDisposedException.ThrowIf(isDisposed, this);

			CleanupVideoRecordingResources(previousRecordingState);

			// A camera switch that waited for the ended recording completes first: the new recording records with the selected camera
			if (isCameraSwitchDeferred)
			{
				await ReturnToPhotoSessionAsync();
			}
		}

		// The semaphore serializes the starts and the code above released the state of the earlier recording: a state that is still there
		// would be a bug of this class, which must not be mistaken for a start that joins another one
		var recordingState = VideoRecordingState.TryStart(ref videoRecordingState)
			?? throw new InvalidOperationException("The state of the previous video recording was not released.");

		var recordingRequested = false;

		try
		{
			token.ThrowIfCancellationRequested();
			cameraView.SelectedCamera ??= cameraProvider.AvailableCameras?.FirstOrDefault() ?? throw new CameraException("No camera available on device");

			var bindsTheVideoSession = IsCapturePhotoSession || camera is null || !IsVideoSessionBound();

			if (hasVideoRecorderRecorded && bindsTheVideoSession)
			{
				RebuildVideoCapture();
			}

			// The recording file and the recording (which checks RECORD_AUDIO) are prepared before the session changes, so that a
			// StartVideoRecording that fails for the permission leaves the photo session as it was
			videoRecordingFile = new Java.IO.File(context.CacheDir, $"{DateTime.UtcNow.Ticks}.mp4");
			videoRecordingFile.CreateNewFile();

			var outputOptions = new FileOutputOptions.Builder(videoRecordingFile).Build();

			var pendingRecording = videoRecorder
				.PrepareRecording(context, outputOptions)
				?.WithAudioEnabled() ?? throw new InvalidOperationException("Unable to prepare recording");

			// `.PrepareRecording()` should never return null
			// According to the Android docs, `Recorder.prepareRecording(Context, eMediaSoreOutputOptions)` returns a `NonNull` object
			// `Recorder.PrepareRecording(Context, eMediaSoreOutputOptions)` returning a nullable object in .NET for Android is likely a C# Binding mistake
			// https://developer.android.com/reference/androidx/camera/video/Recorder#prepareRecording(android.content.Context,androidx.camera.video.MediaStoreOutputOptions)

			if (IsCapturePhotoSession)
			{
				// Rebuild the ImageCapture use case with the CaptureModeMinimizeLatency capture mode
				// to optimize for latency during video recording sessions
				await SwitchSessionAsync(CaptureSessionMode.Video, bindSession: true, token);
			}
			else if (bindsTheVideoSession)
			{
				await BindVideoSessionAsync(token);
			}

			ObjectDisposedException.ThrowIf(!ReferenceEquals(recordingState, videoRecordingState), this);

			var executor = ContextCompat.GetMainExecutor(context) ?? throw new CameraException($"Unable to retrieve {nameof(IExecutorService)}");
			var consumer = new CameraConsumer(recordingState);

			videoRecordingStream = stream;
			videoRecordingConsumer = consumer;
			hasVideoRecorderRecorded = true;
			videoRecording = pendingRecording.Start(executor, consumer);
			recordingRequested = true;

			await recordingState.Started.WaitAsync(token);
		}
		catch
		{
			// Not cancellable by the token of the start: the cancelled start still has to end the recording and release its state
			await CancelVideoRecordingStart(recordingState, recordingRequested, CancellationToken.None);
			throw;
		}
	}

	private async partial Task<Stream> PlatformStopVideoRecording(CancellationToken token)
	{
		ArgumentNullException.ThrowIfNull(cameraExecutor);

		// The semaphore is free and there is no recording state: no recording runs and no start is pending, so a cancelled token has nothing
		// to stop and no video to wait for (a stop that waits for a pending start or for another stop still throws below)
		if (token.IsCancellationRequested && videoRecordingState is null && videoRecordingSemaphoreSlim.CurrentCount > 0)
		{
			return Stream.Null;
		}

		// Like on iOS, Mac Catalyst and Windows, the recording stops also when the token is cancelled already: the token cancels waiting
		// for CameraX to finalize the recording and copying it into the stream, and a stop whose token was cancelled while it waited can be
		// called again. A recording that did not start yet is not stopped here: the stop waits for its start below.
		if (videoRecordingState is { Started.IsCompletedSuccessfully: true, Finalized.IsCompleted: false })
		{
			videoRecording?.Stop();
		}

		await videoRecordingSemaphoreSlim.WaitAsync(token);

		try
		{
			return await StopRecordingAsync(token);
		}
		catch (System.Exception exception) when (isDisposed && exception is ObjectDisposedException or OperationCanceledException)
		{
			// Dispose released the recording and the stream while the stop waited (the page closed right after the user tapped stop):
			// there is no video to return, and nothing may escape from the async void StopVideoRecordingCommand
			return Stream.Null;
		}
		finally
		{
			videoRecordingSemaphoreSlim.Release();
		}
	}

	async Task<Stream> StopRecordingAsync(CancellationToken token)
	{
		if (videoRecordingState is not { } recordingState
			|| !await recordingState.TryWaitForStartAsync(token))
		{
			return Stream.Null;
		}

		await recordingState.StopSemaphore.WaitAsync(token);
		try
		{
			if (!ReferenceEquals(recordingState, videoRecordingState)
				|| videoRecording is not { } recording
				|| videoRecordingFile is not { } recordingFile
				|| videoRecordingStream is not { } recordingStream)
			{
				return Stream.Null;
			}

			if (!recordingState.Finalized.IsCompleted)
			{
				recording.Stop();
			}

			await recordingState.Finalized.WaitAsync(token);

			ObjectDisposedException.ThrowIf(isDisposed || !ReferenceEquals(recordingState, videoRecordingState), this);

			// A stop cancelled before the export keeps the finalized recording, so a later StopVideoRecording can still export it
			token.ThrowIfCancellationRequested();

			// Once export begins the recording cannot be retried without appending it twice, so any failure is terminal. The cleanup is the
			// first thing the finally block does, so that a session that can not be restored never leaves the recording state behind
			// (a later StopVideoRecording would export the recording into its stream a second time)
			try
			{
				// Without a video that can be played the caller gets the failure instead of its stream, which would look like a successful
				// recording; a video recorded until the failure (for example until StopCameraPreview closed the camera) is returned like the
				// video of a recording that was stopped
				if (videoRecordingConsumer?.FailureReason is string failureReason)
				{
					if (!HasPlayableVideo(videoRecordingConsumer.Error, recordingFile))
					{
						throw new CameraException($"Video recording failed: {failureReason}");
					}

					Trace.TraceWarning($"{nameof(CameraManager)}: StopVideoRecording returns the video recorded until the recording failed: {failureReason}");
				}

				await using var inputStream = new FileStream(recordingFile.AbsolutePath, FileMode.Open, FileAccess.Read, FileShare.Read);
				await inputStream.CopyToAsync(recordingStream, token);
				await recordingStream.FlushAsync(token);
				if (recordingStream.CanSeek)
				{
					recordingStream.Position = 0;
				}

				ObjectDisposedException.ThrowIf(isDisposed || !ReferenceEquals(recordingState, videoRecordingState), this);
			}
			finally
			{
				CleanupVideoRecordingResources(recordingState);

				// A session that can not be restored must neither take the exported video away from the caller nor replace the failure of an export
				await RestorePhotoSessionReportingItsFailureAsync();
			}

			return recordingStream;
		}
		finally
		{
			recordingState.StopSemaphore.Release();
		}
	}

	// The caller gets the video, or the failure of the export: a session that can not be restored afterwards is reported through the
	// ErrorOccurred event of the view instead
	async Task RestorePhotoSessionReportingItsFailureAsync()
	{
		try
		{
			await ReturnToPhotoSessionAsync();
		}
		catch (System.Exception ex) when (!isDisposed)
		{
			Trace.TraceWarning($"{nameof(CameraManager)}: unable to restore the photo session after the video recording: {ex}");
			cameraView.OnErrorOccurred(ex);
		}
	}

	async Task CancelVideoRecordingStart(VideoRecordingState recordingState, bool recordingRequested, CancellationToken token)
	{
		await recordingState.StopSemaphore.WaitAsync(token);
		try
		{
			if (!ReferenceEquals(recordingState, videoRecordingState))
			{
				return;
			}

			try
			{
				if (recordingRequested)
				{
					if (!recordingState.Finalized.IsCompleted)
					{
						videoRecording?.Stop();
					}

					await recordingState.Finalized.WaitAsync(token);
				}
			}
			finally
			{
				CleanupVideoRecordingResources(recordingState);

				// No recording runs any more: the session switched to video before the failure is switched back, and a start that failed
				// before it switched leaves the photo session as it was
				if (!IsCapturePhotoSession)
				{
					await ReturnToPhotoSessionAsync();
				}
			}
		}
		catch (System.Exception exception)
		{
			Trace.TraceWarning($"{nameof(CameraManager)}: unable to end the video recording after its start failed: {exception}");
		}
		finally
		{
			recordingState.StopSemaphore.Release();
		}
	}

	// The errors are classified according to the documentation of VideoRecordEvent.Finalize:
	// - ERROR_INVALID_OUTPUT_OPTIONS generates no output file, the output file of ERROR_ENCODING_FAILED and ERROR_RECORDER_ERROR "is not
	//   properly constructed", and ERROR_NO_VALID_DATA misses "the essential data for a recording to be played correctly": no video.
	// - ERROR_SOURCE_INACTIVE (the camera closed: StopCameraPreview, the app went to the background), ERROR_INSUFFICIENT_STORAGE (the storage
	//   became full while recording), ERROR_FILE_SIZE_LIMIT_REACHED, ERROR_DURATION_LIMIT_REACHED and ERROR_RECORDING_GARBAGE_COLLECTED keep
	//   the video recorded until then in the file, unless the recording ended before CameraX wrote anything, and ERROR_UNKNOWN "may or may
	//   not" generate the output file: for these errors (and any other one) the file decides, it must hold a video that Android can read.
	static bool HasPlayableVideo(int error, Java.IO.File file)
	{
		if (error is VideoRecordEvent.Finalize.ErrorInvalidOutputOptions
			or VideoRecordEvent.Finalize.ErrorEncodingFailed
			or VideoRecordEvent.Finalize.ErrorRecorderError
			or VideoRecordEvent.Finalize.ErrorNoValidData)
		{
			return false;
		}

		// The manager creates the file before the recording starts: it stays empty when CameraX wrote nothing
		if (!file.Exists() || file.Length() is 0)
		{
			return false;
		}

		using var retriever = new Android.Media.MediaMetadataRetriever();
		try
		{
			retriever.SetDataSource(file.AbsolutePath);
			return retriever.ExtractMetadata(Android.Media.MetadataKey.HasVideo) is "yes";
		}
		catch (Java.Lang.RuntimeException)
		{
			// MediaMetadataRetriever can not read the file, for example an MP4 file without the index that the recording writes last
			return false;
		}
		finally
		{
			retriever.Release();
		}
	}

	void CleanupVideoRecordingResources(VideoRecordingState? expectedState = null)
	{
		if (expectedState is not null && !ReferenceEquals(expectedState, videoRecordingState))
		{
			return;
		}

		videoRecordingState?.CancelPendingTasks();

		videoRecording?.Dispose();
		videoRecording = null;

		if (videoRecordingFile is not null)
		{
			if (videoRecordingFile.Exists())
			{
				videoRecordingFile.Delete();
			}

			videoRecordingFile.Dispose();
			videoRecordingFile = null;
		}

		videoRecordingConsumer = null;
		videoRecordingState = null;
	}

	bool IsBindingScenario() => cameraView.Scenario is FrameAnalysisCameraScenario or PlatformCameraScenario;

	async Task<CameraSelector> EnableModes(CameraInfo selectedCamera, bool willBindScenario, CancellationToken token)
	{
		var cameraFutureCts = new TaskCompletionSource();
		var cameraSelector = selectedCamera.CameraSelector ?? throw new CameraException($"Unable to retrieve {nameof(CameraSelector)}");
		var cameraProviderFuture = ProcessCameraProvider.GetInstance(context) ?? throw new CameraException($"Unable to retrieve {nameof(ProcessCameraProvider)}");
		// The listeners run later on the UI thread, outside of this method: an exception that escaped from them would terminate the app, so their
		// outcome completes the task instead. Get() throws when CameraX cannot initialize
		cameraProviderFuture.AddListenerOnMainThread(context, () =>
		{
			try
			{
				var cameraProviderInstance = cameraProviderFuture.Get().JavaCast<AndroidX.Camera.Core.ICameraProvider>()
											 ?? throw new CameraException($"Unable to retrieve {nameof(ProcessCameraProvider)}");

				var extensionsManagerFuture = ExtensionsManager.GetInstanceAsync(context, cameraProviderInstance)
										  ?? throw new InvalidOperationException("Unable to get listenable future for camera provider");

				extensionsManagerFuture.AddListenerOnMainThread(context, () =>
				{
					try
					{
						var extensionsManager = (ExtensionsManager?)extensionsManagerFuture.Get();
						if (extensionsManager is not null)
						{
							var isExtensionAvailable = extensionsManager.IsExtensionAvailable(cameraSelector, extensionMode);
							var canExtensionAnalyzeFrames = willBindScenario && extensionsManager.IsImageAnalysisSupported(cameraSelector, extensionMode);
							if (CameraExtensionDecision.ShouldEnableExtension(isExtensionAvailable, willBindScenario, isExtensionModeExplicit, canExtensionAnalyzeFrames))
							{
								cameraSelector = extensionsManager.GetExtensionEnabledCameraSelector(cameraSelector, extensionMode);
							}
							else if (isExtensionAvailable)
							{
								Trace.TraceInformation($"{nameof(CameraManager)}: the default extension mode can't run the scenario's analysis, so this session binds without it.");
							}
						}

						cameraFutureCts.SetResult();
					}
					catch (System.Exception ex)
					{
						cameraFutureCts.TrySetException(ex);
					}
				});
			}
			catch (System.Exception ex)
			{
				cameraFutureCts.TrySetException(ex);
			}
		});

		await cameraFutureCts.Task.WaitAsync(token);
		return cameraSelector;
	}

	ICamera BindCamera(ProcessCameraProvider provider, CameraSelector cameraSelector, params UseCase[] useCases)
	{
		provider.UnbindAll();
		return provider.BindToLifecycle((ILifecycleOwner)context, cameraSelector, useCases);
	}

	Android.Hardware.Display.DisplayManager? GetDisplayManager() => context.GetSystemService(Context.DisplayService) as Android.Hardware.Display.DisplayManager;

	// OrientationEventListener reports only turns of the device, and the screen often turns after its last report,
	// so a TextureView viewfinder on a device lying still would keep the old screen rotation
	void OnScreenChanged()
	{
		if (cameraPreview is Preview preview)
		{
			preview.TargetRotation = GetPreviewTargetRotation(targetRotation ?? preview.TargetRotation);
		}
	}

	void OnOrientationChanged(int orientationDegrees)
	{
		var rotation = GetSurfaceRotation(orientationDegrees);
		targetRotation = rotation;

		imageCapture?.TargetRotation = rotation;
		videoCapture?.TargetRotation = rotation;
		cameraPreview?.TargetRotation = GetPreviewTargetRotation(rotation);
		if (scenarioUseCase is ImageAnalysis analysis)
		{
			analysis.TargetRotation = rotation;
		}
	}

	sealed class ImageCallBack(ICameraView cameraView) : ImageCapture.OnImageCapturedCallback
	{
		Action<Stream>? completeCapture;
		Action<string>? failCapture;

		public ImageCallBack CreateForCapture()
		{
			if (cameraView is not CommunityToolkit.Maui.Views.CameraView view)
			{
				return this;
			}

			var callbacks = view.GetPictureCallbacks();
			return callbacks.HasValue
				? new ImageCallBack(cameraView) { completeCapture = callbacks.Value.Complete, failCapture = callbacks.Value.Fail }
				: this;
		}

		public override void OnCaptureSuccess(IImageProxy? image)
		{
			try
			{
				CompleteCapture(image);
			}
			finally
			{
				if (completeCapture is not null)
				{
					Dispose();
				}
			}
		}

		void CompleteCapture(IImageProxy? image)
		{
			base.OnCaptureSuccess(image);
			var img = image?.Image;

			if (img is null)
			{
				FailCapture("Unable to obtain Image data.");
				image?.Close();
				return;
			}

			var buffer = GetFirstPlane(img.GetPlanes())?.Buffer;

			if (buffer is null)
			{
				FailCapture("Unable to obtain a buffer for the image plane.");
				image?.Close();
				return;
			}

			var imgData = new byte[buffer.Remaining()];
			try
			{
				buffer.Get(imgData);
				var memStream = new MemoryStream(imgData);
				if (completeCapture is Action<Stream> complete)
				{
					complete(memStream);
				}
				else
				{
					cameraView.OnMediaCaptured(memStream);
				}
			}
			catch (System.Exception ex)
			{
				// Not rethrown: CameraX calls this on its executor thread, where an exception ends the app after the failure was reported
				FailCapture(ex.Message);
			}
			finally
			{
				image?.Close();
			}

			static Image.Plane? GetFirstPlane(Image.Plane[]? planes)
			{
				if (planes is null || planes.Length is 0)
				{
					return null;
				}

				return planes[0];
			}
		}

		public override void OnError(ImageCaptureException? exception)
		{
			try
			{
				base.OnError(exception);
				FailCapture(exception?.Message ?? "An unknown error occurred.");
			}
			finally
			{
				if (failCapture is not null)
				{
					Dispose();
				}
			}
		}

		void FailCapture(string reason)
		{
			if (failCapture is Action<string> fail)
			{
				fail(reason);
			}
			else
			{
				cameraView.OnMediaCapturedFailed(reason);
			}
		}
	}

	sealed class ResolutionFilter(Android.Util.Size size) : Object, IResolutionFilter
	{
		public Android.Util.Size TargetSize { get; set; } = size;

		public IList<Android.Util.Size> Filter(IList<Android.Util.Size>? supportedSizes, int rotationDegrees)
		{
			var filteredList = supportedSizes?
				.Where(size => size.Width <= TargetSize.Width && size.Height <= TargetSize.Height)
				.OrderByDescending(size => size.Width * size.Height).ToList();

			return filteredList is null || filteredList.Count is 0
				? supportedSizes ?? []
				: filteredList;
		}
	}

	// CameraX applies a resolution filter after its own aspect-ratio order: sorted by area alone, a 16:9 preview comes before a 4:3 one, and a 4:3 photo then
	// contains sides that the preview never showed. Recordings are usually 16:9, so the preview of a video session keeps the order by area
	sealed class PreviewResolutionFilter(ResolutionFilter photoResolutionFilter, ICameraView cameraView) : Object, IResolutionFilter
	{
		// Cameras round their sizes: 1920 x 1088 counts as 16:9, and 4208 x 3120 as 4:3
		const double aspectRatioTolerance = 0.02;

		public bool IsPhotoSession { get; set; } = true;

		public IList<Android.Util.Size> Filter(IList<Android.Util.Size>? supportedSizes, int rotationDegrees)
		{
			var previewSizes = photoResolutionFilter.Filter(supportedSizes, rotationDegrees);

			return IsPhotoSession && TryGetPhotoAspectRatio(out var photoAspectRatio)
				? [.. previewSizes.OrderByDescending(size => Math.Abs((double)size.Width / size.Height / photoAspectRatio - 1) <= aspectRatioTolerance)]
				: previewSizes;
		}

		bool TryGetPhotoAspectRatio(out double aspectRatio)
		{
			var target = photoResolutionFilter.TargetSize;
			var photoSize = (cameraView.SelectedCamera?.SupportedResolutions ?? [])
				.Where(size => size.Width <= target.Width && size.Height <= target.Height)
				.OrderByDescending(static size => size.Width * size.Height)
				.FirstOrDefault();

			aspectRatio = photoSize.IsZero ? 0 : photoSize.Width / photoSize.Height;
			return !photoSize.IsZero;
		}
	}

	sealed class ScreenRotationListener(Action handleScreenChange) : Object, Android.Hardware.Display.DisplayManager.IDisplayListener
	{
		public void OnDisplayAdded(int displayId)
		{
		}

		public void OnDisplayChanged(int displayId) => handleScreenChange();

		public void OnDisplayRemoved(int displayId)
		{
		}
	}

	sealed class OrientationListener(Action<int> callback, Context context) : OrientationEventListener(context)
	{
		public override void OnOrientationChanged(int orientation)
		{
			if (orientation == OrientationUnknown)
			{
				return;
			}

			callback.Invoke(orientation);
		}
	}

	// Tells whether the activity stopped since it last resumed: CameraX closed the camera then, and opened it again when the activity started
	sealed class ActivityResumedObserver(Action<bool> onResumed) : Object, ILifecycleEventObserver
	{
		bool wasStopped;

		public void OnStateChanged(ILifecycleOwner source, Lifecycle.Event e)
		{
			if (e.Equals(Lifecycle.Event.OnStop))
			{
				wasStopped = true;
			}
			else if (e.Equals(Lifecycle.Event.OnResume))
			{
				var resumedAfterStop = wasStopped;
				wasStopped = false;
				onResumed.Invoke(resumedAfterStop);
			}
		}
	}
}