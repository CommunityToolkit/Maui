using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using AVFoundation;
using CommunityToolkit.Maui.Extensions;
using CoreMedia;
using CoreMotion;
using Foundation;
using Metal;
using ObjCRuntime;
using UIKit;

namespace CommunityToolkit.Maui.Core;

partial class CameraManager
{
	const string cameraPermissionNotGrantedMessage = "Camera permission is not granted. Please enable it in the app settings.";
	const string sessionRejectsTheInputMessage = "Unable to add capture device input to capture session.";

	// TODO: Check if we really need this
	readonly NSDictionary<NSString, NSObject> codecSettings = new([AVVideo.CodecKey], [new NSString("jpeg")]);
	readonly Lock photoSubmissionLock = new();
	AVCaptureDeviceInput? audioInput;
	AVCaptureDevice? captureDevice;
	AVCaptureDeviceInput? captureInput;

	PlatformCameraScenario? activeScenario;
	AVCaptureOutput? scenarioOutput;
	CameraScenarioFailureReporter? scenarioFailureReporter;
	CameraScenario? claimedScenario;
	(CameraScenarioFailureReporter Reporter, Exception Failure)? pendingAttachFailure;

	PreviewEffectRenderer? previewEffectRenderer;
	PreviewFrameReceiver? previewFrameReceiver;

	// The effect's own output, which exists only when no frame analysis runs to share its output with the effect
	PreviewFrameOutput? previewFrameOutput;
	FrameAnalysisAdapter? previewFrameSourceAdapter;
	CameraPreviewEffectFailureReporter? previewEffectFailureReporter;
	(CameraPreviewEffectFailureReporter Reporter, Exception Failure)? pendingPreviewEffectFailure;
	bool isPreviewEffectPausedForRecording;

	AVCaptureSession? captureSession;

	AVCaptureFlashMode flashMode;

	IDisposable? orientationDidChangeObserver;
	AVCapturePhotoOutput? photoOutput;
	PreviewView? previewView;

	AVCaptureVideoOrientation videoOrientation;
	AVCaptureMovieFileOutput? videoOutput;
	bool isAnalysisPausedForRecording;
	AVCaptureDeviceRotationCoordinator? rotationCoordinator;
	AVCapturePhotoCaptureDelegateWrapper? currentPhotoCaptureDelegate;
	AVCaptureMovieFileOutputRecordingDelegate? videoRecordingDelegate;
	string? videoRecordingFileName;
	VideoRecordingState? videoRecordingState;
	Stream? videoRecordingStream;

	// A recording that turned on the camera of a preview that the app stopped turns it off again when it ends, as on Android
	bool isSessionStartedForTheRecording;

	// The restart of a camera switch keeps a camera that only a recording turned on: it is off again once the recording ends
	bool isCameraSwitchOfARecordingCamera;

	// A start must not release the recording that a stop still waits for AVFoundation to finish (and delete its movie), like on Android
	readonly SemaphoreSlim videoRecordingSemaphoreSlim = new(1, 1);
	CMMotionManager? motionManager;
	bool isDisposed;
	bool isPreviewViewInAViewOfTheApp;

	/// <inheritdoc />
	public void Dispose()
	{
		// A StopVideoRecording that still waits for AVFoundation to finish the recording completes with Stream.Null instead of using what is
		// released here (like on Android)
		AVCapturePhotoCaptureDelegateWrapper? pendingPhoto;
		lock (photoSubmissionLock)
		{
			isDisposed = true;
			pendingPhoto = Interlocked.Exchange(ref currentPhotoCaptureDelegate, null);
		}
		pendingPhoto?.CancelPendingCapture();
		CleanupVideoRecordingResources();

		captureSession?.StopRunning();
		DetachPreviewEffect();
		DetachScenario();
		captureSession?.Dispose();
		captureSession = null;

		captureInput?.Dispose();
		captureInput = null;

		captureDevice = null;

		orientationDidChangeObserver?.Dispose();
		orientationDidChangeObserver = null;

		photoOutput?.Dispose();
		photoOutput = null;

		// A view of an app's CameraViewHandler.PlatformViewFactory can outlive the manager, for example when the app reuses it, and must not keep
		// a released preview in front of the next one
		if (isPreviewViewInAViewOfTheApp)
		{
			previewView?.RemoveFromSuperview();
		}

		previewView?.Dispose();
		previewView = null;

		videoRecordingStream?.Dispose();
		videoRecordingStream = null;

		rotationCoordinator?.Dispose();
		rotationCoordinator = null;

		motionManager?.StopAccelerometerUpdates();
		motionManager?.Dispose();
		motionManager = null;
	}

	public NativePlatformCameraPreviewView CreatePlatformView()
	{
		captureSession = new AVCaptureSession
		{
			SessionPreset = AVCaptureSession.PresetPhoto
		};

		previewView = new PreviewView
		{
			Session = captureSession
		};

		// use CMMotionManager to get device orientation on iOS 16 or lower, since AVCaptureDeviceRotationCoordinator is unavailable
		if (!UIDevice.CurrentDevice.CheckSystemVersion(17, 0))
		{
			motionManager ??= new();
			motionManager.StartAccelerometerUpdates();
		}
		orientationDidChangeObserver = UIDevice.Notifications.ObserveOrientationDidChange((_, _) => UpdateVideoOrientation());
		UpdateVideoOrientation();

		return previewView;
	}

	// A UIView of an app's CameraViewHandler.PlatformViewFactory has no preview layer: the preview view of the manager shows the camera in it,
	// behind the subviews of the app and at its size
	public void AdoptPlatformView(NativePlatformCameraPreviewView platformView)
	{
		var preview = CreatePlatformView();
		preview.Frame = platformView.Bounds;
		preview.AutoresizingMask = UIViewAutoresizing.FlexibleDimensions;
		platformView.InsertSubview(preview, 0);
		isPreviewViewInAViewOfTheApp = true;
	}

	public partial void UpdateFlashMode(CameraFlashMode flashMode)
	{
		this.flashMode = flashMode.ToPlatform();
	}

	public partial void UpdateIsTorchOn(bool isTorchOn)
	{
		if (!isInitialized ||
			captureDevice is null ||
			!captureDevice.TorchAvailable)
		{
			return;
		}

		bool isCurrentlyOn = captureDevice.TorchActive;

		if (isCurrentlyOn != isTorchOn)
		{
			captureDevice.LockForConfiguration(out NSError? error);
			if (error is not null)
			{
				Trace.WriteLine(error);
				return;
			}

			captureDevice.TorchMode = isTorchOn ? AVCaptureTorchMode.On : AVCaptureTorchMode.Off;
			captureDevice.UnlockForConfiguration();
		}
	}

	public partial void UpdateZoom(float zoomLevel)
	{
		if (!isInitialized || captureDevice is null)
		{
			return;
		}

		if (zoomLevel < (float)captureDevice.MinAvailableVideoZoomFactor || zoomLevel > (float)captureDevice.MaxAvailableVideoZoomFactor)
		{
			return;
		}

		captureDevice.LockForConfiguration(out NSError? error);
		if (error is not null)
		{
			Trace.WriteLine(error);
			return;
		}

		captureDevice.VideoZoomFactor = zoomLevel;
		captureDevice.UnlockForConfiguration();
	}

	private partial void PlatformUpdatePreviewAspect()
	{
		previewView?.PreviewLayer.VideoGravity = IsPreviewCropped ? AVLayerVideoGravity.ResizeAspectFill : AVLayerVideoGravity.ResizeAspect;
	}

	public partial ValueTask UpdateCaptureResolution(Size resolution, CancellationToken token)
	{
		if (cameraView.SelectedCamera is null || captureDevice is null)
		{
			return ValueTask.CompletedTask;
		}

		// The formats of the SelectedCamera belong to its own capture device. While the preview is stopped, a new SelectedCamera does not replace
		// the capture device (UpdateCurrentCamera only restarts a running preview), and AVFoundation raises NSInvalidArgumentException for the
		// format of another device; the next StartCameraPreview applies the resolution to the new camera
		if (cameraView.SelectedCamera.CaptureDevice != captureDevice)
		{
			return ValueTask.CompletedTask;
		}

		captureDevice.LockForConfiguration(out NSError? error);
		if (error is not null)
		{
			Trace.WriteLine(error);
			return ValueTask.CompletedTask;
		}

		// Setting the active format can raise (NSInvalidArgumentException for an unsupported format): the device is unlocked in any case
		try
		{
			// When no format fits the requested resolution (as with the default, Size.Zero), the device keeps its current format: the one that the
			// session preset (AVCaptureSessionPresetPhoto) chose, until setting an active format switched the session to
			// AVCaptureSessionPresetInputPriority, which keeps the format that was set last. A format picked among all formats, such as the
			// largest one, can be one that the photo output cannot capture from: on the iPhone 17 Pro capturePhotoWithSettings:delegate: then
			// raised "No active and enabled video connection" (#2920) and the preview stayed grey (#3037)
			var selectedFormat = cameraView.SelectedCamera.SupportedFormats
				.Where(format => MatchesResolution(format, resolution))
				.OrderByDescending(format => format.ResolutionArea)
				.FirstOrDefault();

			if (selectedFormat is not null)
			{
				captureDevice.ActiveFormat = selectedFormat;
			}
		}
		finally
		{
			captureDevice.UnlockForConfiguration();
		}

		return ValueTask.CompletedTask;
	}

	static AVCaptureVideoOrientation GetVideoOrientationFromAccelerometer(double x, double y)
	{
		// Absolute values help determine which axis is dominant
		if (Math.Abs(y) >= Math.Abs(x))
		{
			return y > 0 ? AVCaptureVideoOrientation.PortraitUpsideDown : AVCaptureVideoOrientation.Portrait;
		}
		else
		{
			// x > 0 is LandscapeRight for device, which is LandscapeLeft for Video
			return x > 0 ? AVCaptureVideoOrientation.LandscapeLeft : AVCaptureVideoOrientation.LandscapeRight;
		}
	}

	static AVCaptureVideoOrientation GetVideoOrientation()
	{
		IEnumerable<UIScene> scenes = UIApplication.SharedApplication.ConnectedScenes;

		UIInterfaceOrientation interfaceOrientation;
		if (!(OperatingSystem.IsMacCatalystVersionAtLeast(26) || OperatingSystem.IsIOSVersionAtLeast(26)))
		{
			interfaceOrientation = scenes.FirstOrDefault() is UIWindowScene windowScene
				? windowScene.InterfaceOrientation
				: UIApplication.SharedApplication.StatusBarOrientation;
		}
		else
		{
			interfaceOrientation = scenes.FirstOrDefault() is UIWindowScene windowScene
				? windowScene.EffectiveGeometry.InterfaceOrientation
				: UIApplication.SharedApplication.StatusBarOrientation;
		}

		return interfaceOrientation switch
		{
			UIInterfaceOrientation.Portrait => AVCaptureVideoOrientation.Portrait,
			UIInterfaceOrientation.PortraitUpsideDown => AVCaptureVideoOrientation.PortraitUpsideDown,
			UIInterfaceOrientation.LandscapeRight => AVCaptureVideoOrientation.LandscapeRight,
			UIInterfaceOrientation.LandscapeLeft => AVCaptureVideoOrientation.LandscapeLeft,
			_ => AVCaptureVideoOrientation.Portrait
		};
	}

	static bool MatchesResolution(AVCaptureDeviceFormat format, Size resolution)
	{
		var dimensions = ((CMVideoFormatDescription)format.FormatDescription).Dimensions;
		return dimensions.Width <= resolution.Width
			   && dimensions.Height <= resolution.Height;
	}

	// AVFoundation refuses the device input of a camera that the app may not use (the camera permission was denied, or is restricted) with
	// AVErrorApplicationIsNotAuthorizedToUseDevice
	static bool IsCameraAccessDenied(NSError? error) =>
		error is not null
		&& error.Code == (nint)(long)AVError.ApplicationIsNotAuthorizedToUseDevice
		&& error.Domain == AVErrorKeys.ErrorDomain.ToString();

	private async partial Task PlatformConnectCamera(CancellationToken token)
	{
		// CameraViewHandler connects the camera in ConnectHandler, right before MAUI maps the properties of the view. Started at once, the camera
		// would be started a second time by the mapping of SelectedCamera (UpdateCurrentCamera), which also reported a camera that cannot start
		// a second time. Like on Android and Windows, whose connections complete asynchronously, the camera starts once the mapping is done
		await Task.Yield();

		await PlatformStartCameraPreview(token);
	}

	private async partial Task PlatformStartCameraPreview(CancellationToken token)
	{
		isSessionStartedForTheRecording = isCameraSwitchOfARecordingCamera;
		isCameraSwitchOfARecordingCamera = false;

		if (captureSession is null)
		{
			return;
		}

		// The start does not wait for anything that observes the token: a start that was cancelled before it began (by its caller, or by a
		// StopCameraPreview during the yield of the connection) would start the preview all the same
		token.ThrowIfCancellationRequested();

		captureSession.BeginConfiguration();

		var isCameraAccessDenied = false;

		// The configuration is committed also when the start fails: AVCaptureSession raises NSGenericException when stopRunning
		// (which Dispose calls) or startRunning is called between beginConfiguration and commitConfiguration
		try
		{
			DetachPreviewEffect();
			DetachScenario();
			foreach (var input in captureSession.Inputs)
			{
				captureSession.RemoveInput(input);

				// A camera switch during a recording also removes the microphone input of the recording: it is forgotten before it is released,
				// so that stopping the recording or disposing the manager does not remove the released input again (ObjectDisposedException)
				if (ReferenceEquals(input, audioInput))
				{
					audioInput = null;
				}

				input.Dispose();
			}

			cameraView.SelectedCamera ??= cameraProvider.AvailableCameras?.FirstOrDefault() ?? throw new CameraException("No camera available on device");

			captureDevice = cameraView.SelectedCamera.CaptureDevice ?? throw new CameraException($"No Camera found");

			// FromDevice returns null and reports the reason through error when the device cannot be opened (for example while another app
			// uses it); the AVCaptureDeviceInput constructor throws a generic Exception instead (ObjCRuntime.Class.ThrowOnInitFailure)
			captureInput = AVCaptureDeviceInput.FromDevice(captureDevice, out NSError? error);

			if (captureInput is not null && error is null && captureSession.CanAddInput(captureInput))
			{
				try
				{
					captureSession.AddInput(captureInput);
				}
				catch (ObjCException exception) when (exception.Name == "NSInvalidArgumentException")
				{
					// addInput: keeps the input of a camera without a format for the session preset (the OBS Virtual Camera on Mac Catalyst) after it
					// raises "Unsupported format", and every later commit, also the one of Dispose, would raise it again
					captureSession.RemoveInput(captureInput);
					captureInput.Dispose();
					captureInput = null;
					throw new CameraException(sessionRejectsTheInputMessage, exception);
				}
			}
			else
			{
				isCameraAccessDenied = IsCameraAccessDenied(error);
				var errorMessage = isCameraAccessDenied
					? cameraPermissionNotGrantedMessage
					: error is not null
						? $"Error creating capture device input: {error.LocalizedDescription}"
						: sessionRejectsTheInputMessage;

				captureInput?.Dispose();
				captureInput = null;
				throw new CameraException(errorMessage);
			}

			// On iOS 17+, create a new instance of AVCaptureDeviceRotationCoordinator when switching to a new camera
			if (UIDevice.CurrentDevice.CheckSystemVersion(17, 0))
			{
				rotationCoordinator?.Dispose();
				rotationCoordinator = new(captureDevice, previewView?.Layer);
			}

			if (photoOutput is null)
			{
				photoOutput = new AVCapturePhotoOutput();
				captureSession.AddOutput(photoOutput);
			}

			await UpdateCaptureResolution(cameraView.ImageCaptureResolution, token);
			AttachScenario(captureSession);
			AttachPreviewEffect(captureSession);
		}
		catch (Exception ex) when (ex is not OperationCanceledException && cameraView.SelectedCamera is not null && !isCameraAccessDenied)
		{
			// The selected camera cannot be started (it has no capture device, it cannot be opened, for example while another app uses it, or the
			// session rejects it): the preview stays started, so that selecting another camera starts the preview with that camera
			// (UpdateCurrentCamera). Without a camera, without the camera permission or when the start was cancelled, it stays stopped until
			// StartCameraPreview is called again
			isInitialized = true;
			throw;
		}
		finally
		{
			captureSession.CommitConfiguration();
		}

		DropPreviewEffectOutputOverHardwareBudget();
		captureSession.StartRunning();
		isInitialized = true;
		onLoaded.Invoke();
		ReportPendingAttachFailure();
		ReportPendingPreviewEffectFailure();
	}

	// The signature is bound by the device tests through UnsafeAccessor
	void AttachScenario(AVCaptureSession session)
	{
		pendingAttachFailure = null;
		var scenario = cameraView.Scenario;
		if (scenario is not (FrameAnalysisCameraScenario or PlatformCameraScenario) || cameraView.SelectedCamera is not CameraInfo camera)
		{
			return;
		}

		var failureReporter = new CameraScenarioFailureReporter(scenario, cameraView.ReportScenarioFailure);
		scenarioFailureReporter = failureReporter;
		try
		{
			scenario.ClaimFor(this);
			claimedScenario = scenario;
			activeScenario = scenario is FrameAnalysisCameraScenario processor
				? new FrameAnalysisAdapter(processor, failureReporter, GetHorizonLevelRotationAngle)
				: (PlatformCameraScenario)scenario;
			var output = activeScenario.CreateCaptureOutputForSession(new PlatformCameraSession(camera));
			if (videoOutput is not null && IsAnalysisIncompatibleWithRecording(output))
			{
				isAnalysisPausedForRecording = true;
				DetachScenario();
				return;
			}

			if (!session.CanAddOutput(output))
			{
				throw new CameraException("The capture session does not support the requested analysis output.");
			}

			session.AddOutput(output);
			scenarioOutput = output;
			activeScenario.AttachToSession();
		}
		catch (Exception exception)
		{
			DetachScenario();
			pendingAttachFailure = (failureReporter, exception);
		}
	}

	// An ErrorOccurred handler can stop the preview. Raised inside the configuration block, its stop would be undone by the commit and the start that follows.
	void ReportPendingAttachFailure()
	{
		var pending = pendingAttachFailure;
		pendingAttachFailure = null;
		pending?.Reporter.ReportAttachFailure(pending.Value.Failure);
	}

	// Older iOS sessions cannot keep both the video-data and movie-file output connections active.
	static bool IsAnalysisIncompatibleWithRecording(AVCaptureOutput? output) =>
		OperatingSystem.IsIOS() && !OperatingSystem.IsIOSVersionAtLeast(16) && output is AVCaptureVideoDataOutput;

	// The effect's own video data output has the same limit as the scenario's
	static bool IsVideoDataIncompatibleWithRecording(AVCaptureMovieFileOutput? movieOutput) =>
		movieOutput is not null && OperatingSystem.IsIOS() && !OperatingSystem.IsIOSVersionAtLeast(16);

	// The frames' Rotation is the coordinator's angle minus the connection's angle, which holds only while the connection doesn't mirror
	internal static int PinConnectionUnmirroredAndGetItsAngle(AVCaptureVideoDataOutput output)
	{
		if (AVMediaTypes.Video.GetConstant() is not NSString videoMediaType
			|| output.ConnectionFromMediaType(videoMediaType) is not AVCaptureConnection connection)
		{
			return 0;
		}

		if (connection.SupportsVideoMirroring)
		{
			connection.AutomaticallyAdjustsVideoMirroring = false;
			connection.VideoMirrored = false;
		}

		if (OperatingSystem.IsIOSVersionAtLeast(17) || OperatingSystem.IsMacCatalystVersionAtLeast(17))
		{
			return (int)Math.Round((double)connection.VideoRotationAngle);
		}

		return GetRotationAngle(connection.VideoOrientation);
	}

	void DetachScenario()
	{
		// An effect that shows the frames of the scenario's output would freeze on its last frame above the live preview
		if (previewFrameSourceAdapter is not null)
		{
			DetachPreviewEffect();
		}

		var failureReporter = scenarioFailureReporter;
		scenarioFailureReporter = null;
		failureReporter?.StopReportingFrameFailures();

		if (scenarioOutput is not null)
		{
			captureSession?.RemoveOutput(scenarioOutput);
			scenarioOutput = null;
		}

		var scenario = activeScenario;
		activeScenario = null;
		try
		{
			scenario?.DetachFromSession();
		}
		catch (Exception exception)
		{
			if (failureReporter is not null && !isDisposed)
			{
				failureReporter.ReportDetachFailure(exception);
			}
			else
			{
				Trace.TraceWarning($"Unable to detach the camera scenario: {exception}");
			}
		}
		finally
		{
			claimedScenario?.ReleaseClaim(this);
			claimedScenario = null;
		}
	}

	// The signature is bound by the device tests through UnsafeAccessor
	void AttachPreviewEffect(AVCaptureSession session)
	{
		pendingPreviewEffectFailure = null;
		if (cameraView.PreviewEffect is not CameraPreviewEffect previewEffect || previewView is null)
		{
			return;
		}

		var failureReporter = new CameraPreviewEffectFailureReporter(previewEffect, cameraView.ReportPreviewEffectFailure);
		previewEffectFailureReporter = failureReporter;
		try
		{
			if (IsVideoDataIncompatibleWithRecording(videoOutput))
			{
				isPreviewEffectPausedForRecording = true;
				return;
			}

			var device = MTLDevice.SystemDefault ?? throw new CameraException("Preview effects need Metal, which this device doesn't have.");
			var receiver = new PreviewFrameReceiver();
			previewFrameReceiver = receiver;
			int connectionAngle;
			if (CanPreviewEffectShareTheFrameAnalysisOutput() && activeScenario is FrameAnalysisAdapter analysis)
			{
				analysis.StartSendingPreviewFrames(receiver);
				previewFrameSourceAdapter = analysis;
				connectionAngle = analysis.ConnectionAngle;
			}
			else
			{
				var frameOutput = new PreviewFrameOutput(receiver);
				previewFrameOutput = frameOutput;
				if (!session.CanAddOutput(frameOutput.Output))
				{
					throw new CameraException("The capture session can't add a video data output for the preview effect. On iOS 15, a preview effect can't run next to a scenario that adds an AVCaptureVideoDataOutput.");
				}

				session.AddOutput(frameOutput.Output);
				connectionAngle = PinConnectionUnmirroredAndGetItsAngle(frameOutput.Output);
			}

			var renderer = new PreviewEffectRenderer(device, receiver, previewEffect, failureReporter, connectionAngle, () => previewView?.PreviewLayer);
			previewEffectRenderer = renderer;
			renderer.Attach(previewView);
			previewFrameOutput?.Start();
		}
		catch (Exception exception)
		{
			DetachPreviewEffect();
			pendingPreviewEffectFailure = (failureReporter, exception);
		}
	}

	// An ErrorOccurred handler can stop the preview. Raised inside the configuration block, its stop would be undone by the commit and the start that follows.
	void ReportPendingPreviewEffectFailure()
	{
		var pending = pendingPreviewEffectFailure;
		pendingPreviewEffectFailure = null;
		pending?.Reporter.ReportAttachFailure(pending.Value.Failure);
	}

	// The signature is bound by the device tests through UnsafeAccessor. Runs inside the caller's configuration block when it removes an own output
	void DetachPreviewEffect()
	{
		previewEffectFailureReporter?.StopReporting();
		previewEffectFailureReporter = null;

		previewFrameSourceAdapter?.StopSendingPreviewFrames();
		previewFrameSourceAdapter = null;

		if (previewFrameOutput is not null)
		{
			previewFrameOutput.Stop();
			var ownOutput = previewFrameOutput.Output;
			// An attach that the session refused never added the output
			if (captureSession?.Outputs.Any(output => output.Handle == ownOutput.Handle) is true)
			{
				captureSession.RemoveOutput(ownOutput);
			}

			previewFrameOutput.Dispose();
			previewFrameOutput = null;
		}

		previewFrameReceiver?.Stop();
		previewFrameReceiver = null;

		previewEffectRenderer?.Detach();
		previewEffectRenderer = null;
	}

	// A second video data output raises the session's hardwareCost, and above 1 the whole camera fails to start, not only the effect
	void DropPreviewEffectOutputOverHardwareBudget()
	{
		if (previewFrameOutput is null
			|| captureSession is null
			|| !(OperatingSystem.IsIOSVersionAtLeast(16) || OperatingSystem.IsMacCatalystVersionAtLeast(16))
			|| captureSession.HardwareCost <= 1)
		{
			return;
		}

		var failureReporter = previewEffectFailureReporter;
		captureSession.BeginConfiguration();
		try
		{
			DetachPreviewEffect();
		}
		finally
		{
			captureSession.CommitConfiguration();
		}

		if (failureReporter is not null)
		{
			pendingPreviewEffectFailure = (failureReporter, new CameraException("The camera can't run the preview effect next to the scenario: the capture session would exceed its hardware budget."));
		}
	}

	// Reconfiguring the session while it records ends the recording, so the output of an effect that is being removed stays until the recording ends
	void PausePreviewEffectUntilTheRecordingEnds()
	{
		isPreviewEffectPausedForRecording = true;

		previewEffectFailureReporter?.StopReporting();
		previewEffectFailureReporter = null;

		previewFrameOutput?.Stop();

		previewFrameReceiver?.Stop();
		previewFrameReceiver = null;

		previewEffectRenderer?.Detach();
		previewEffectRenderer = null;
	}

	bool CanPreviewEffectShareTheFrameAnalysisOutput() => activeScenario is FrameAnalysisAdapter && scenarioOutput is not null;

	public partial void UpdatePreviewEffect()
	{
		if (!isInitialized || captureSession?.Running is not true)
		{
			return;
		}

		var session = captureSession;
		if (previewEffectRenderer is not null && cameraView.PreviewEffect is CameraPreviewEffect newEffect)
		{
			var failureReporter = new CameraPreviewEffectFailureReporter(newEffect, cameraView.ReportPreviewEffectFailure);
			previewEffectFailureReporter?.StopReporting();
			previewEffectFailureReporter = failureReporter;
			previewEffectRenderer.SwapEffect(newEffect, failureReporter);
			return;
		}

		// A configuration block makes the running session reconfigure, so an effect that only taps the scenario's frames skips it
		var willSessionOutputsChange = previewFrameOutput is not null || (cameraView.PreviewEffect is not null && !CanPreviewEffectShareTheFrameAnalysisOutput());
		if (willSessionOutputsChange && videoOutput is not null)
		{
			PausePreviewEffectUntilTheRecordingEnds();
			return;
		}

		if (willSessionOutputsChange)
		{
			session.BeginConfiguration();
		}

		try
		{
			DetachPreviewEffect();
			AttachPreviewEffect(session);
		}
		finally
		{
			if (willSessionOutputsChange)
			{
				session.CommitConfiguration();
			}
		}

		DropPreviewEffectOutputOverHardwareBudget();
		ReportPendingPreviewEffectFailure();
	}

	// Runs on the analysis queue, while a camera switch or Dispose can release the coordinator or the motion manager on the main thread
	int GetHorizonLevelRotationAngle(int fallbackAngle)
	{
		try
		{
			if (OperatingSystem.IsIOSVersionAtLeast(17) || OperatingSystem.IsMacCatalystVersionAtLeast(17))
			{
				var coordinator = rotationCoordinator;
				return coordinator is null || coordinator.Handle == NativeHandle.Zero
					? fallbackAngle
					: (int)Math.Round((double)coordinator.VideoRotationAngleForHorizonLevelCapture);
			}

			return motionManager?.AccelerometerData is CMAccelerometerData data
				? GetRotationAngle(GetVideoOrientationFromAccelerometer(data.Acceleration.X, data.Acceleration.Y))
				: fallbackAngle;
		}
		catch (ObjectDisposedException)
		{
			return fallbackAngle;
		}
	}

	// Apple documents these orientations as equal to the rotation angles of iOS 17
	internal static int GetRotationAngle(AVCaptureVideoOrientation orientation) => orientation switch
	{
		AVCaptureVideoOrientation.LandscapeRight => 0,
		AVCaptureVideoOrientation.Portrait => 90,
		AVCaptureVideoOrientation.LandscapeLeft => 180,
		AVCaptureVideoOrientation.PortraitUpsideDown => 270,
		_ => 0
	};

	private partial void PlatformStopCameraPreviewForCameraSwitch()
	{
		var isStartedForTheRecording = isSessionStartedForTheRecording;
		PlatformStopCameraPreview();
		isCameraSwitchOfARecordingCamera = isStartedForTheRecording;
	}

	private partial void PlatformStopCameraPreview()
	{
		isSessionStartedForTheRecording = false;
		isCameraSwitchOfARecordingCamera = false;

		if (captureSession is null)
		{
			return;
		}

		if (captureSession.Running)
		{
			captureSession.StopRunning();
		}

		DetachPreviewEffect();
		DetachScenario();
		isInitialized = false;
	}

	private static partial void PlatformDisconnect()
	{
	}

	private async partial Task PlatformStartVideoRecording(Stream stream, CancellationToken token)
	{
		// The permission is requested before the check for a pending start: a double tap makes two starts wait for the permission prompt, and
		// the one that continues second must find the state that the first one claimed. Asked after that check, the second start would wait
		// for the semaphore and then replace the recording that just started, where Android lets it join the first start.
		var isPermissionGranted = await AVCaptureDevice.RequestAccessForMediaTypeAsync(AVAuthorizationMediaType.Video).WaitAsync(token);

		// AVFoundation answers on a queue of its own and this continuation runs later on the thread of the start: a StopCameraPreview in between
		// finds the answer already there, which WaitAsync returns
		token.ThrowIfCancellationRequested();

		if (!isPermissionGranted)
		{
			throw new CameraException(cameraPermissionNotGrantedMessage);
		}

		// A start that arrives while another one still waits for AVFoundation to start the recording waits for that start instead of starting
		// a second recording. It must not wait for the semaphore first: that is held until the recording started, and the start that then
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
		if (captureSession is null)
		{
			throw new CameraException("Capture session is not initialized. Call ConnectCamera first.");
		}

		// AVFoundation reports the start of a recording only for a session that runs, so a start on a stopped session (before
		// StartCameraPreview or after StopCameraPreview) would wait for an answer that never comes. Like on Android, recording turns the camera on.
		if (!captureSession.Running)
		{
			// Like on Android, only a preview that the app stopped (or never started) is off again once the recording ends: a preview that the
			// app started stays started, also while its session does not run
			var isPreviewStopped = !isInitialized;

			try
			{
				await PlatformStartCameraPreview(token);
				ObjectDisposedException.ThrowIf(isDisposed, this);

				// AVFoundation can leave the session stopped (an interruption, a camera that another app holds) and then reports no recording either
				if (!captureSession.Running)
				{
					throw new CameraException("Unable to start video recording because the camera could not be started.");
				}
			}
			catch when (isPreviewStopped && !isDisposed)
			{
				// The preview that the app stopped stays stopped: AVFoundation would resume an interrupted session by itself once the interruption
				// ends, and a started preview follows a camera switch
				captureSession.StopRunning();
				isInitialized = false;
				throw;
			}

			isSessionStartedForTheRecording = isPreviewStopped;
		}

		// Like on Android and Windows, the stream of the latest StartVideoRecording receives the video: the running recording is released
		CleanupVideoRecordingResources();

		// The semaphore serializes the starts and the cleanup above released the state of the earlier recording: a state that is still there
		// would be a bug of this class, which must not be mistaken for a start that joins another one
		var recordingState = VideoRecordingState.TryStart(ref videoRecordingState)
			?? throw new InvalidOperationException("The state of the previous video recording was not released.");

		var recordingRequested = false;

		try
		{
			token.ThrowIfCancellationRequested();
			ObjectDisposedException.ThrowIf(isDisposed || !ReferenceEquals(recordingState, videoRecordingState), this);

			captureSession.BeginConfiguration();

			try
			{
				var audioDevice = AVCaptureDevice.GetDefaultDevice(AVMediaTypes.Audio);
				if (audioDevice is not null)
				{
					audioInput = new AVCaptureDeviceInput(audioDevice, out NSError? audioError);
					if (audioError is null && captureSession.CanAddInput(audioInput))
					{
						captureSession.AddInput(audioInput);
					}
					else
					{
						audioInput?.Dispose();
						audioInput = null;
					}
				}
			}
			catch
			{
				// Ignore audio configuration issues; proceed with video-only recording
			}

			try
			{
				if (OperatingSystem.IsIOS() && !OperatingSystem.IsIOSVersionAtLeast(16) && previewEffectRenderer is not null)
				{
					isPreviewEffectPausedForRecording = true;
					DetachPreviewEffect();
				}

				if (IsAnalysisIncompatibleWithRecording(scenarioOutput))
				{
					isAnalysisPausedForRecording = true;
					DetachScenario();
				}

				videoOutput = new AVCaptureMovieFileOutput();

				if (!captureSession.CanAddOutput(videoOutput))
				{
					if (audioInput is not null)
					{
						captureSession.RemoveInput(audioInput);
						audioInput.Dispose();
						audioInput = null;
					}

					videoOutput.Dispose();
					videoOutput = null;
					throw new CameraException("Unable to add video output to capture session.");
				}

				captureSession.AddOutput(videoOutput);
			}
			finally
			{
				captureSession.CommitConfiguration();
			}

			if (!TryConfigureAVCaptureConnection(videoOutput, out var error))
			{
				// Without a usable video connection (for example without a camera input) the movie output can only record the microphone
				Trace.TraceWarning(error);
			}

			// startRecordingToOutputFileURL:recordingDelegate: raises NSInvalidArgumentException ("No active/enabled connections") when the movie
			// output has no connection that is active and enabled, for example without a camera input and without a microphone input
			if (!videoOutput.Connections.Any(static connection => connection.Active && connection.Enabled))
			{
				throw new CameraException("Unable to start video recording: no camera or microphone connection is active and enabled.");
			}

			videoRecordingStream = stream;
			videoRecordingFileName = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.mov");

			var outputUrl = NSUrl.FromFilename(videoRecordingFileName);
			videoRecordingDelegate = new AVCaptureMovieFileOutputRecordingDelegate(recordingState);
			videoOutput.StartRecordingToOutputFile(outputUrl, videoRecordingDelegate);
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
		if (token.IsCancellationRequested)
		{
			// The semaphore is free and there is no recording state: no recording runs and no start is pending, so there is nothing to stop
			// and no video to wait for (a stop that waits for a pending start or for another stop still throws below)
			if (videoRecordingState is null && videoRecordingSemaphoreSlim.CurrentCount > 0)
			{
				return Stream.Null;
			}

			// The token cancels waiting for the finished movie and copying it into the stream, not the stop itself: a recording that is stopped
			// does not keep recording after the app asked for the stop, and the stop can be called again for the movie. A recording that did not
			// start yet is not stopped here: the stop waits for its start below.
			if (videoRecordingState is { Started.IsCompletedSuccessfully: true, Finalized.IsCompleted: false })
			{
				videoOutput?.StopRecording();
			}
		}

		await videoRecordingSemaphoreSlim.WaitAsync(token);

		try
		{
			return await StopRecordingAsync(token);
		}
		catch (Exception exception) when (isDisposed && exception is ObjectDisposedException or OperationCanceledException)
		{
			// Dispose released the recording and the stream while the stop waited (the page closed right after the user tapped stop):
			// there is no video to return, and nothing may escape from the async void StopVideoRecordingCommand (like on Android)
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
				|| captureSession is null
				|| videoRecordingFileName is not { } recordingFileName
				|| videoOutput is not { } recordingOutput
				|| videoRecordingStream is not { } recordingStream)
			{
				return Stream.Null;
			}

			// The delegate of the recording that this stop ends: Dispose can release it while AVFoundation finishes it
			var recordingDelegate = videoRecordingDelegate;

			if (!recordingState.Finalized.IsCompleted)
			{
				recordingOutput.StopRecording();
			}

			await recordingState.Finalized.WaitAsync(token);

			ObjectDisposedException.ThrowIf(isDisposed || !ReferenceEquals(recordingState, videoRecordingState), this);

			// A stop cancelled before the export keeps the finalized recording, so a later StopVideoRecording can still export it
			token.ThrowIfCancellationRequested();

			// Once export begins the recording cannot be retried without appending it twice, so any failure is terminal
			try
			{
				var hasMovie = File.Exists(recordingFileName);

				// When AVFoundation still reports the movie as successfully recorded (it stopped early, for example after an interruption or when
				// the disk filled up), the movie recorded until then is returned. Otherwise there is no usable movie: the caller gets the failure
				// instead of its stream, which would look like a successful recording
				if (recordingDelegate?.FailureReason is string failureReason)
				{
					if (!recordingDelegate.IsRecordingSuccessfullyFinished || !hasMovie)
					{
						throw new CameraException($"Video recording failed: {failureReason}");
					}

					Trace.TraceWarning($"The video recording stopped early, the movie recorded until then is returned: {failureReason}");
				}

				if (hasMovie)
				{
					await using var inputStream = new FileStream(recordingFileName, FileMode.Open, FileAccess.Read, FileShare.Read);
					await inputStream.CopyToAsync(recordingStream, token);
					await recordingStream.FlushAsync(token);
					if (recordingStream.CanSeek)
					{
						recordingStream.Position = 0;
					}
				}

				ObjectDisposedException.ThrowIf(isDisposed || !ReferenceEquals(recordingState, videoRecordingState), this);
			}
			finally
			{
				CleanupVideoRecordingResources(recordingState);
				StopTheSessionThatTheRecordingStarted();
			}

			return recordingStream;
		}
		finally
		{
			recordingState.StopSemaphore.Release();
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

			if (recordingRequested)
			{
				if (!recordingState.Finalized.IsCompleted)
				{
					videoOutput?.StopRecording();
				}

				// AVFoundation reports the end of a recording that never started (a session that does not run any more) to nobody, so waiting
				// for it would hold the semaphore of the recording until Dispose
				if (recordingState.Started.IsCompletedSuccessfully)
				{
					await recordingState.Finalized.WaitAsync(token);
				}
			}

			CleanupVideoRecordingResources(recordingState);
			StopTheSessionThatTheRecordingStarted();
		}
		catch (Exception exception)
		{
			Trace.TraceWarning($"{nameof(CameraManager)}: unable to end the video recording after its start failed: {exception}");
		}
		finally
		{
			recordingState.StopSemaphore.Release();
		}
	}

	void StopTheSessionThatTheRecordingStarted()
	{
		if (isSessionStartedForTheRecording)
		{
			PlatformStopCameraPreview();
		}
	}

	void CleanupVideoRecordingResources(VideoRecordingState? expectedState = null)
	{
		if (expectedState is not null && !ReferenceEquals(expectedState, videoRecordingState))
		{
			return;
		}

		videoRecordingState?.CancelPendingTasks();

		// A configuration block makes the running session reconfigure, which a release of a recording that never added anything (a start
		// that failed before the movie output was added) must not cause
		if (captureSession is not null && (expectedState is null || audioInput is not null || videoOutput is not null || isAnalysisPausedForRecording || isPreviewEffectPausedForRecording))
		{
			captureSession.BeginConfiguration();

			try
			{
				if (audioInput is not null)
				{
					captureSession.RemoveInput(audioInput);
					audioInput.Dispose();
				}

				if (videoOutput is not null)
				{
					captureSession.RemoveOutput(videoOutput);
					videoOutput.Dispose();
					videoOutput = null;
				}

				if (isAnalysisPausedForRecording)
				{
					isAnalysisPausedForRecording = false;
					if (!isDisposed && isInitialized && captureSession.Running && !isSessionStartedForTheRecording)
					{
						AttachScenario(captureSession);
					}
				}

				if (isPreviewEffectPausedForRecording)
				{
					isPreviewEffectPausedForRecording = false;
					DetachPreviewEffect();
					if (!isDisposed && isInitialized && captureSession.Running && !isSessionStartedForTheRecording)
					{
						AttachPreviewEffect(captureSession);
					}
				}
			}
			finally
			{
				captureSession.CommitConfiguration();
			}

			DropPreviewEffectOutputOverHardwareBudget();
			ReportPendingAttachFailure();
			ReportPendingPreviewEffectFailure();
		}

		videoOutput = null;
		audioInput = null;

		// AVFoundation reports the end of every recording to its delegate, also after the movie output was removed (Dispose, a new
		// StartVideoRecording), and releases the delegate after that. A delegate whose recording has not finished is not disposed: AVFoundation
		// would call a managed object that no longer exists (the delegate type cannot be created again from its native object)
		if (videoRecordingDelegate?.HasFinished is true)
		{
			videoRecordingDelegate.Dispose();
		}

		videoRecordingDelegate = null;

		// Clean up temporary file
		if (videoRecordingFileName is not null)
		{
			if (File.Exists(videoRecordingFileName))
			{
				File.Delete(videoRecordingFileName);
			}

			videoRecordingFileName = null;
		}

		videoRecordingState = null;
	}

	private async partial ValueTask PlatformTakePicture(CancellationToken token)
	{
		var wrapper = SubmitPhotoIfAvailable(token, out var connectionError);
		if (wrapper is null)
		{
			if (connectionError is not null)
			{
				Trace.TraceWarning(connectionError);
			}
			cameraView.OnMediaCapturedFailed(connectionError ?? "Unable to capture an image because the camera is not initialized. Start the camera preview first.");
			return;
		}

		CapturePhotoResult result;
		try
		{
			result = await wrapper.Task.WaitAsync(token);
		}
		finally
		{
			// Release the current photo capture delegate if it's the one captured by this wrapper.
			Interlocked.CompareExchange(ref currentPhotoCaptureDelegate, null, wrapper);
		}

		if (isDisposed)
		{
			// The native result may already be queued on the UI thread when the handler disconnects.
			throw new OperationCanceledException(new CancellationToken(canceled: true));
		}

		if (result.Error is not null)
		{
			var failureReason = result.Error.LocalizedDescription;
			if (!string.IsNullOrEmpty(result.Error.LocalizedFailureReason))
			{
				failureReason = $"{failureReason} - {result.Error.LocalizedFailureReason}";
			}

			cameraView.OnMediaCapturedFailed(failureReason);
			return;
		}

		Stream? imageData;
		try
		{
			imageData = result.Photo?.FileDataRepresentation?.AsStream();
		}
		catch (Exception e)
		{
			// possible exception: ObjCException NSInvalidArgumentException NSAllocateMemoryPages(...) failed in AVCapturePhoto.get_FileDataRepresentation()
			cameraView.OnMediaCapturedFailed($"Unable to retrieve the file data representation from the captured result: {e.Message}");
			return;
		}

		if (imageData is null)
		{
			cameraView.OnMediaCapturedFailed("Unable to retrieve the file data representation from the captured result.");
		}
		else
		{
			cameraView.OnMediaCaptured(imageData);
		}
	}

	AVCapturePhotoCaptureDelegateWrapper? SubmitPhotoIfAvailable(CancellationToken token, out string? connectionError)
	{
		// Dispose must not release the photo output between configuring it, submitting the request and registering its waiter.
		lock (photoSubmissionLock)
		{
			if (isDisposed)
			{
				throw new OperationCanceledException(new CancellationToken(canceled: true));
			}

			connectionError = null;
			if (photoOutput is null)
			{
				return null;
			}

			var settings = AVCapturePhotoSettings.FromFormat(codecSettings);
			settings.FlashMode = photoOutput.SupportedFlashModes.Contains(flashMode) ? flashMode : photoOutput.SupportedFlashModes.First();
			if (!TryConfigureAVCaptureConnection(photoOutput, out connectionError))
			{
				return null;
			}

			token.ThrowIfCancellationRequested();
			var wrapper = new AVCapturePhotoCaptureDelegateWrapper();
			wrapper.TryCapturePhoto(photoOutput, settings);
			currentPhotoCaptureDelegate = wrapper;
			return wrapper;
		}
	}

	bool TryConfigureAVCaptureConnection(in AVCaptureOutput captureOutput, [NotNullWhen(false)] out string? errorMessage)
	{
		errorMessage = null;

		if (AVMediaTypes.Video.GetConstant() is not NSString avMediaTypeVideo)
		{
			errorMessage = "Unable to determine video format.";
			return false;
		}

		if (captureOutput.ConnectionFromMediaType(avMediaTypeVideo) is not AVCaptureConnection captureConnection)
		{
			errorMessage = "Unable to determine video connection from media type.";
			return false;
		}

		// AVFoundation captures only through an active and enabled video connection (capturePhotoWithSettings:delegate: raises
		// NSInvalidArgumentException "No active and enabled video connection" otherwise); the session's configuration can make a connection inactive
		if (!captureConnection.Active || !captureConnection.Enabled)
		{
			errorMessage = "The video connection is not active and enabled.";
			return false;
		}

		// use AVCaptureDeviceRotationCoordinator to set captured photo and video orientation on iOS 17+
		if (UIDevice.CurrentDevice.CheckSystemVersion(17, 0))
		{
			if (rotationCoordinator is not null)
			{
				captureConnection.VideoRotationAngle = rotationCoordinator.VideoRotationAngleForHorizonLevelCapture;
			}
		}
		// use CMMotionManager to set captured photo and video orientation on iOS 16 and lower
		else
		{
			var data = motionManager?.AccelerometerData;
			if (data is not null)
			{
				var orientation = GetVideoOrientationFromAccelerometer(data.Acceleration.X, data.Acceleration.Y);
				captureConnection.VideoOrientation = orientation;
			}
		}

		if (captureConnection.SupportsVideoMirroring)
		{
			captureConnection.AutomaticallyAdjustsVideoMirroring = false;
			captureConnection.VideoMirrored = cameraView.SelectedCamera?.Position is CameraPosition.Front;
		}

		return true;
	}

	void UpdateVideoOrientation()
	{
		videoOrientation = GetVideoOrientation();
		previewView?.UpdatePreviewVideoOrientation(videoOrientation);
	}

	sealed class AVCapturePhotoCaptureDelegateWrapper : AVCapturePhotoCaptureDelegate
	{
		static readonly ConcurrentDictionary<long, AVCapturePhotoCaptureDelegateWrapper> inFlightCaptures = new();
		readonly TaskCompletionSource<CapturePhotoResult> taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task<CapturePhotoResult> Task => taskCompletionSource.Task;

		public void CancelPendingCapture() => taskCompletionSource.TrySetCanceled(new CancellationToken(canceled: true));

		public void TryCapturePhoto(AVCapturePhotoOutput output, AVCapturePhotoSettings settings)
		{
			var id = settings.UniqueID;
			if (!inFlightCaptures.TryAdd(id, this))
			{
				throw new InvalidOperationException($"Photo capture {id} has already been submitted.");
			}

			try
			{
				output.CapturePhoto(settings, this);
			}
			catch
			{
				inFlightCaptures.TryRemove(id, out _);
				throw;
			}
		}

		public override void DidFinishCapture(AVCapturePhotoOutput output, AVCaptureResolvedPhotoSettings resolvedSettings, NSError? error)
		{
			inFlightCaptures.TryRemove(resolvedSettings.UniqueID, out _);
			if (!taskCompletionSource.Task.IsCompleted)
			{
				// Set the result with an error and no photo if the capture failed before processing a photo.
				taskCompletionSource.TrySetResult(new()
				{
					Output = output,
					Photo = null,
					Error = error
				});
			}
		}

		public override void DidFinishProcessingPhoto(AVCapturePhotoOutput output, AVCapturePhoto photo, NSError? error)
		{
			taskCompletionSource.TrySetResult(new()
			{
				Output = output,
				Photo = photo,
				Error = error
			});
		}
	}

	sealed record CapturePhotoResult
	{
		public required AVCapturePhotoOutput Output { get; init; }

		public required AVCapturePhoto? Photo { get; init; }

		public NSError? Error { get; init; }
	}

	sealed class PreviewView : NativePlatformCameraPreviewView
	{
		public PreviewView()
		{
			// Without a color, the page behind the view would show through the bars. CameraX's PreviewView is black by default too
			BackgroundColor = UIColor.Black;
		}

		public AVCaptureVideoPreviewLayer PreviewLayer => (AVCaptureVideoPreviewLayer)Layer;

		public AVCaptureSession? Session
		{
			get => PreviewLayer.Session;
			set => PreviewLayer.Session = value;
		}

		[Export("layerClass")]
		public static Class GetLayerClass()
		{
			return new Class(typeof(AVCaptureVideoPreviewLayer));
		}

		public override void LayoutSubviews()
		{
			base.LayoutSubviews();
			UpdatePreviewVideoOrientation(GetVideoOrientation());
		}

		public void UpdatePreviewVideoOrientation(AVCaptureVideoOrientation videoOrientation)
		{
			if (PreviewLayer.Connection is not null)
			{
				PreviewLayer.Connection.VideoOrientation = videoOrientation;
			}
		}
	}
}

class AVCaptureMovieFileOutputRecordingDelegate(VideoRecordingState recordingState) : AVCaptureFileOutputRecordingDelegate
{
	// Written on the queue on which AVFoundation calls the delegate, read on the thread that releases the recording
	volatile bool hasFinished;

	public bool HasFinished => hasFinished;

	public string? FailureReason { get; private set; }

	public bool IsRecordingSuccessfullyFinished { get; private set; }

	public override void DidStartRecording(AVCaptureFileOutput captureOutput, NSUrl outputFileUrl, NSObject[] connections)
	{
		recordingState.OnStarted();
	}

	public override void FinishedRecording(AVCaptureFileOutput captureOutput, NSUrl outputFileUrl, NSObject[] connections, NSError? error)
	{
		// AVFoundation finishes a recording that failed with an error (the disk is full, the session was interrupted, ...), and says in the error
		// whether the movie was written all the same
		if (error is null)
		{
			IsRecordingSuccessfullyFinished = true;
		}
		else
		{
			FailureReason = string.IsNullOrEmpty(error.LocalizedFailureReason)
				? error.LocalizedDescription
				: $"{error.LocalizedDescription} - {error.LocalizedFailureReason}";
			IsRecordingSuccessfullyFinished = error.UserInfo?[AVErrorKeys.RecordingSuccessfullyFinished] is NSNumber { BoolValue: true };
		}

		hasFinished = true;

		recordingState.OnFinalized(new CameraException(error is null
			? "Video recording finished before it started."
			: $"Video recording failed to start: {error.LocalizedDescription}"));
	}
}