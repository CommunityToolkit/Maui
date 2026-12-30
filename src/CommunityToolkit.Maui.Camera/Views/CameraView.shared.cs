using System.ComponentModel;
using System.Reflection;
using System.Windows.Input;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Handlers;

namespace CommunityToolkit.Maui.Views;

/// <summary>
/// A <see cref="View"/> that provides the ability to show a camera preview and capture images and record video.
/// </summary>
public partial class CameraView : View, ICameraView, IDisposable
{
	/// <summary>Backing <see cref="BindableProperty"/> for the <see cref="Scenario"/> property.</summary>
	public static readonly BindableProperty ScenarioProperty =
		BindableProperty.Create(nameof(Scenario), typeof(CameraScenario), typeof(CameraView), propertyChanged: OnScenarioPropertyChanged);

	/// <summary>Backing <see cref="BindableProperty"/> for the <see cref="PreviewEffect"/> property.</summary>
	public static readonly BindableProperty PreviewEffectProperty =
		BindableProperty.Create(nameof(PreviewEffect), typeof(CameraPreviewEffect), typeof(CameraView), propertyChanged: OnPreviewEffectPropertyChanged);

	/// <summary>Backing <see cref="BindableProperty"/> for the <see cref="PreviewAspect"/> property.</summary>
	public static readonly BindableProperty PreviewAspectProperty =
		BindableProperty.Create(nameof(PreviewAspect), typeof(Aspect), typeof(CameraView), CameraViewDefaults.PreviewAspect);

	/// <summary>Backing <see cref="BindableProperty"/> for the <see cref="PhotoEffect"/> property.</summary>
	public static readonly BindableProperty PhotoEffectProperty =
		BindableProperty.Create(nameof(PhotoEffect), typeof(CameraPhotoEffect), typeof(CameraView), propertyChanged: OnPhotoEffectPropertyChanged);

	/// <summary>
	/// Backing <see cref="BindableProperty"/> for the <see cref="CameraFlashMode"/> property.
	/// </summary>
	public static readonly BindableProperty CameraFlashModeProperty =
		BindableProperty.Create(nameof(CameraFlashMode), typeof(CameraFlashMode), typeof(CameraView), CameraViewDefaults.CameraFlashMode);

	/// <summary>
	/// Backing <see cref="BindableProperty"/> for the <see cref="IsTorchOn"/> property.
	/// </summary>
	public static readonly BindableProperty IsTorchOnProperty =
		BindableProperty.Create(nameof(IsTorchOn), typeof(bool), typeof(CameraView), CameraViewDefaults.IsTorchOn);

	static readonly BindablePropertyKey isAvailablePropertyKey =
		BindableProperty.CreateReadOnly(nameof(IsAvailable), typeof(bool), typeof(CameraView), CameraViewDefaults.IsAvailable);

	/// <summary>
	/// Backing <see cref="BindableProperty"/> for the <see cref="IsAvailable"/> property.
	/// </summary>
	public static readonly BindableProperty IsAvailableProperty = isAvailablePropertyKey.BindableProperty;

	static readonly BindablePropertyKey isBusyPropertyKey =
		BindableProperty.CreateReadOnly(nameof(IsBusy), typeof(bool), typeof(CameraView), CameraViewDefaults.IsCameraBusy);

	/// <summary>
	/// Backing <see cref="BindableProperty"/> for the <see cref="IsBusy"/> property.
	/// </summary>
	public static readonly BindableProperty IsBusyProperty = isBusyPropertyKey.BindableProperty;

	/// <summary>
	/// Backing <see cref="BindableProperty"/> for the <see cref="SelectedCamera"/> property.
	/// </summary>
	public static readonly BindableProperty SelectedCameraProperty = BindableProperty.Create(nameof(SelectedCamera),
		typeof(CameraInfo), typeof(CameraView), null, defaultBindingMode: BindingMode.TwoWay);

	/// <summary>
	/// Backing <see cref="BindableProperty"/> for the <see cref="ZoomFactor"/> property.
	/// </summary>
	public static readonly BindableProperty ZoomFactorProperty =
		BindableProperty.Create(nameof(ZoomFactor), typeof(float), typeof(CameraView), CameraViewDefaults.ZoomFactor, coerceValue: CoerceZoom, defaultBindingMode: BindingMode.TwoWay);

	/// <summary>
	/// Bindable property for the <see cref="ImageCaptureResolution"/> property.
	/// </summary>
	public static readonly BindableProperty ImageCaptureResolutionProperty = BindableProperty.Create(nameof(ImageCaptureResolution),
		typeof(Size), typeof(CameraView), CameraViewDefaults.ImageCaptureResolution, defaultBindingMode: BindingMode.TwoWay);

	/// <summary>
	/// Bindable property for the <see cref="CaptureImageCommand"/> property.
	/// </summary>
	public static readonly BindableProperty CaptureImageCommandProperty =
		BindableProperty.CreateReadOnly(nameof(CaptureImageCommand), typeof(Command<CancellationToken>), typeof(CameraView), null, BindingMode.OneWayToSource, defaultValueCreator: CreateCaptureImageCommand).BindableProperty;

	/// <summary>
	/// Bindable property for the <see cref="StartCameraPreviewCommand"/> property.
	/// </summary>
	public static readonly BindableProperty StartCameraPreviewCommandProperty =
		BindableProperty.CreateReadOnly(nameof(StartCameraPreviewCommand), typeof(Command<CancellationToken>), typeof(CameraView), null, BindingMode.OneWayToSource, defaultValueCreator: CreateStartCameraPreviewCommand).BindableProperty;

	/// <summary>
	/// Bindable property for the <see cref="StopCameraPreviewCommand"/> property.
	/// </summary>
	public static readonly BindableProperty StopCameraPreviewCommandProperty =
		BindableProperty.CreateReadOnly(nameof(StopCameraPreviewCommand), typeof(ICommand), typeof(CameraView), null, BindingMode.OneWayToSource, defaultValueCreator: CreateStopCameraPreviewCommand).BindableProperty;

	/// <summary>
	/// Bindable property for the <see cref="StartVideoRecordingCommand"/> property.
	/// </summary>
	public static readonly BindableProperty StartVideoRecordingCommandProperty =
		BindableProperty.CreateReadOnly(nameof(StartVideoRecordingCommand), typeof(Command<Stream>), typeof(CameraView), null, BindingMode.OneWayToSource, defaultValueCreator: CreateStartVideoRecordingCommand).BindableProperty;

	/// <summary>
	/// Bindable property for the <see cref="StopVideoRecordingCommand"/> property.
	/// </summary>
	public static readonly BindableProperty StopVideoRecordingCommandProperty =
		BindableProperty.CreateReadOnly(nameof(StopVideoRecordingCommand), typeof(Command<CancellationToken>), typeof(CameraView), null, BindingMode.OneWayToSource, defaultValueCreator: CreateStopVideoRecordingCommand).BindableProperty;

	readonly SemaphoreSlim captureImageSemaphoreSlim = new(1, 1);
	// A canceled capture releases the capture semaphore at once while its effect can still run, so the next effect has to wait on its own semaphore
	readonly SemaphoreSlim photoEffectSemaphoreSlim = new(1, 1);
	readonly WeakEventManager weakEventManager = new();

	bool isDisposed;

	// Only the platform's answer to the picture (ICameraView.OnMediaCaptured or OnMediaCapturedFailed) completes it: a failure that a command
	// reports through MediaCaptureFailed does not
	PendingPicture? pendingPicture;

	/// <summary>
	/// Event that is raised when the camera capture fails.
	/// </summary>
	/// <remarks>
	/// It also reports the failures of <see cref="CaptureImageCommand"/>, <see cref="StartVideoRecordingCommand"/> and
	/// <see cref="StopVideoRecordingCommand"/>, which let no exception escape, and an exception that a <see cref="MediaCaptured"/> handler
	/// throws, with its message; that capture still returns its image from <see cref="CaptureImage(CancellationToken)"/>.
	/// An exception that a handler of this event throws does not end the capture or the app: it is written to <see cref="System.Diagnostics.Trace"/> and
	/// reported through <see cref="ErrorOccurred"/>, and this event is not raised again for it. Handlers that subscribed after the one that threw are not
	/// called for that failure. <see cref="ErrorOccurred"/> is raised on the same thread, which on Android is CameraX's executor thread for the platform's
	/// answer to a capture, so an <see cref="ErrorOccurred"/> handler that updates the UI must dispatch to the main thread.
	/// </remarks>
	public event EventHandler<MediaCaptureFailedEventArgs> MediaCaptureFailed
	{
		add => weakEventManager.AddEventHandler(value);
		remove => weakEventManager.RemoveEventHandler(value);
	}

	/// <summary>
	/// Event that is raised when the camera captures an image.
	/// </summary>
	/// <remarks>
	/// The <see cref="MediaCapturedEventArgs"/> contains the captured image data.
	/// An exception that a handler throws does not end the capture: the view raises <see cref="MediaCaptureFailed"/> once, with the message of the
	/// exception, and <see cref="CaptureImage(CancellationToken)"/> still returns the image.
	/// Handlers that subscribed after the one that threw are not called for that image.
	/// Leave <see cref="MediaCapturedEventArgs.Media"/> open and copy what you need: if a handler disposes it while the app awaits
	/// <see cref="CaptureImage(CancellationToken)"/>, that call throws a <see cref="CameraException"/> and the view raises <see cref="MediaCaptureFailed"/>.
	/// </remarks>
	public event EventHandler<MediaCapturedEventArgs> MediaCaptured
	{
		add => weakEventManager.AddEventHandler(value);
		remove => weakEventManager.RemoveEventHandler(value);
	}

	/// <summary>
	/// Event that is raised when an error occurs.
	/// </summary>
	/// <remarks>
	/// It reports the failures of the work that the handler starts on its own, which no caller could catch: connecting the camera when the
	/// handler connects the view (for example when no camera is available, when the app does not have the camera permission, or on Android when
	/// CameraX cannot initialize), switching to the camera that <see cref="SelectedCamera"/> selects, applying <see cref="ImageCaptureResolution"/>,
	/// on Android the start of the preview that the activity retries once the app has the camera permission (see
	/// <see cref="StartCameraPreview(CancellationToken)"/>) and, on Windows, updating <see cref="IsAvailable"/>. Failures after the handler was
	/// disconnected are not reported. It also reports a camera that <see cref="StartCameraPreview(CancellationToken)"/> cannot start, instead of an
	/// exception, on every platform except for an Android start that waited for the connection of the view, which throws the failure that the
	/// connection reported, and the failures of <see cref="StartCameraPreviewCommand"/> and <see cref="StopCameraPreviewCommand"/>, which
	/// let no exception escape. A start that <see cref="StopCameraPreview"/> cancels before the preview started is not a failure and is not
	/// reported.
	/// On Android, it also reports a failure to switch the camera back to taking photos at the end of <see cref="StopVideoRecording(CancellationToken)"/>,
	/// whether or not the video could be saved.
	/// It also reports an exception that a <see cref="MediaCaptureFailed"/> handler throws, with the exception of the handler. An exception that an
	/// <see cref="ErrorOccurred"/> handler throws while it reports that is written to <see cref="System.Diagnostics.Trace"/> and ignored; handlers that
	/// subscribed after the one that threw are not called for that report.
	/// It also reports a <see cref="CameraScenarioException"/> when the <see cref="Scenario"/> fails: when it can't be attached to the camera
	/// (once per failed start), when its <c>OnAttached</c> or <c>OnDetached</c> method throws, and, once per preview session, when its frames can't be read or
	/// <see cref="FrameAnalysisCameraScenario.AnalyzeFrame"/> throws. Those reports are raised on the main thread.
	/// It reports a <see cref="CameraPreviewEffectException"/> when <see cref="PreviewEffect"/> can't be shown (each time a preview session starts with it,
	/// and when you set it while the preview runs), and once per preview session when one of the effect's methods throws. Those reports are raised on the main thread.
	/// </remarks>
	public event EventHandler<ErrorOccurredEventArgs> ErrorOccurred
	{
		add => weakEventManager.AddEventHandler(value);
		remove => weakEventManager.RemoveEventHandler(value);
	}

	/// <inheritdoc cref="ICameraView.IsAvailable"/>
	public bool IsAvailable => (bool)GetValue(IsAvailableProperty);

	/// <inheritdoc cref="ICameraView.IsBusy"/>
	public bool IsBusy => (bool)GetValue(IsBusyProperty);

	/// <summary>
	/// Gets the <see cref="Command{CancellationToken}"/> that triggers an image capture.
	/// </summary>
	/// <remarks>
	/// <see cref="CaptureImageCommand"/> has a <see cref="Type"/> of Command&lt;CancellationToken&gt; which requires a <see cref="CancellationToken"/> as a CommandParameter. See <see cref="Command{CancellationToken}"/> and <see cref="System.Windows.Input.ICommand.Execute(object)"/> for more information on passing a <see cref="CancellationToken"/> into <see cref="Command{T}"/> as a CommandParameter
	/// <para>
	/// The command lets no exception escape: <see cref="System.Windows.Input.ICommand.Execute(object)"/> cannot return the task of the capture,
	/// so an exception would reach no caller and end the app. The image reaches the app through <see cref="MediaCaptured"/>, and a capture that
	/// fails through <see cref="MediaCaptureFailed"/>, once, also when it fails before the platform could take the picture (for example when the
	/// view has no handler). A capture that is cancelled through the token ends without an event.
	/// </para>
	/// </remarks>
	public Command<CancellationToken> CaptureImageCommand => (Command<CancellationToken>)GetValue(CaptureImageCommandProperty);

	/// <summary>
	/// Gets the <see cref="Command{CancellationToken}"/> that starts the camera preview.
	/// </summary>
	/// <remarks>
	/// <see cref="StartCameraPreviewCommand"/> has a <see cref="Type"/> of Command&lt;CancellationToken&gt; which requires a <see cref="CancellationToken"/> as a CommandParameter. See <see cref="Command{CancellationToken}"/> and <see cref="System.Windows.Input.ICommand.Execute(object)"/> for more information on passing a <see cref="CancellationToken"/> into <see cref="Command{T}"/> as a CommandParameter
	/// <para>
	/// The command lets no exception escape: a preview that cannot start, or a view without a handler, is reported through
	/// <see cref="ErrorOccurred"/>, once. A start that is cancelled through the token, or by <see cref="StopCameraPreview"/> or
	/// <see cref="StopCameraPreviewCommand"/> before the preview started, ends without an event.
	/// </para>
	/// </remarks>
	public Command<CancellationToken> StartCameraPreviewCommand => (Command<CancellationToken>)GetValue(StartCameraPreviewCommandProperty);

	/// <summary>
	/// Gets the <see cref="ICommand"/> that stops the camera preview.
	/// </summary>
	/// <remarks>
	/// The command lets no exception escape: a failure, for example of a view without a handler, is reported through
	/// <see cref="ErrorOccurred"/>.
	/// </remarks>
	public ICommand StopCameraPreviewCommand => (ICommand)GetValue(StopCameraPreviewCommandProperty);

	/// <summary>
	/// Gets the <see cref="Command{Stream}"/> that starts video recording.
	/// </summary>
	/// <remarks>
	/// <see cref="StartVideoRecordingCommand"/> has a <see cref="Type"/> of Command&lt;Stream&gt; which requires a <see cref="Stream"/> as a CommandParameter. See <see cref="Command{Stream}"/> and <see cref="System.Windows.Input.ICommand.Execute(object)"/> for more information on passing a <see cref="Stream"/> into <see cref="Command{T}"/> as a CommandParameter
	/// <para>
	/// The command lets no exception escape: <see cref="System.Windows.Input.ICommand.Execute(object)"/> cannot return the task of the recording,
	/// so an exception would reach no caller and end the app. A recording that cannot start (an exception of
	/// <see cref="StartVideoRecording(Stream, CancellationToken)"/>, such as its <see cref="CameraException"/>) is reported through
	/// <see cref="MediaCaptureFailed"/> with the message of the exception, once. A start that <see cref="StopCameraPreview"/> or
	/// <see cref="StopCameraPreviewCommand"/> cancels before the recording started ends without an event.
	/// </para>
	/// </remarks>
	public Command<Stream> StartVideoRecordingCommand => (Command<Stream>)GetValue(StartVideoRecordingCommandProperty);

	/// <summary>
	/// Gets or sets the scenario that processes the live preview, such as a barcode scanner: a <see cref="FrameAnalysisCameraScenario"/>
	/// or a <see cref="PlatformCameraScenario"/>. The default is <see langword="null"/>, no processing. This is a bindable property.
	/// </summary>
	/// <remarks>
	/// <para>The view attaches the scenario each time a preview session starts. A change made while the preview runs, including <see langword="null"/>,
	/// applies the next time a session starts: at the next preview start or camera switch; on Android, also when the capture resolution or
	/// the extension mode changes or a video recording starts or stops; on iOS 15, also when a recording that paused frame analysis stops. To apply it now, call <see cref="StopCameraPreview"/> and then
	/// <see cref="StartCameraPreview(CancellationToken)"/>.</para>
	/// <para>To change still photos, use <see cref="PhotoEffect"/>. To change what the viewfinder shows, use <see cref="PreviewEffect"/>. All three can be set at the same time.</para>
	/// <para>Some cameras or modes can't run a scenario. The preview then runs without it, and <see cref="ErrorOccurred"/> reports why.
	/// On Android, while the app hasn't called <c>SetExtensionMode</c>, a session that runs the scenario binds without the default Auto extension
	/// when that extension can't run the scenario. A mode that the app sets with <c>SetExtensionMode</c> is kept even when it can't run the scenario:
	/// the preview then runs without the scenario, and <see cref="ErrorOccurred"/> reports why. Frame analysis pauses while a video recording runs on Android and on iOS 15.</para>
	/// <para>The scenario inherits this view's <see cref="BindableObject.BindingContext"/>. Use one instance per view that runs at the same time.</para>
	/// </remarks>
	public CameraScenario? Scenario
	{
		get => (CameraScenario?)GetValue(ScenarioProperty);
		set => SetValue(ScenarioProperty, value);
	}

	/// <summary>
	/// Gets or sets the effect that changes what the live preview (the viewfinder) shows, for example a grayscale filter.
	/// The default is <see langword="null"/>: the preview shows the camera unchanged. This is a bindable property.
	/// </summary>
	/// <remarks>
	/// <para>A change applies at once, also while the preview runs, without restarting the camera or the <see cref="Scenario"/>.
	/// On Android, setting the first effect while the preview runs switches the viewfinder to a <c>TextureView</c>, which makes the preview blink once. After you set
	/// <see langword="null"/>, it stays a <c>TextureView</c> until the session ends, so turning an effect off and on again doesn't blink.</para>
	/// <para>It works next to <see cref="Scenario"/> and <see cref="PhotoEffect"/>: a view can scan barcodes, show a filtered preview and change photos at the same time.
	/// The effect changes neither the frames that the scenario analyzes nor photos and videos.</para>
	/// <para>It needs Android 12 (API 31) or later, iOS or Mac Catalyst. Where it can't run, the preview runs without it and <see cref="ErrorOccurred"/>
	/// reports a <see cref="CameraPreviewEffectException"/>. It stays on while a video records, except on iOS 15, where it pauses until the recording ends.
	/// On iOS and Mac Catalyst, an effect that you turn on during a recording starts when the recording ends, unless <see cref="Scenario"/> is a <see cref="FrameAnalysisCameraScenario"/>. Turning it off or swapping it for another effect applies at once.</para>
	/// <para>It inherits this view's <see cref="BindableObject.BindingContext"/>. Set it on the main thread, like the other properties of a view.</para>
	/// </remarks>
	public CameraPreviewEffect? PreviewEffect
	{
		get => (CameraPreviewEffect?)GetValue(PreviewEffectProperty);
		set => SetValue(PreviewEffectProperty, value);
	}

	/// <summary>
	/// Gets or sets how the live preview (the viewfinder) fits this view when the camera picture has another shape: <see cref="Aspect.AspectFit"/> shows the
	/// whole picture with bars next to it, and <see cref="Aspect.AspectFill"/> fills the view and cuts off the edges that don't fit.
	/// The default is <see cref="Aspect.AspectFit"/>. This is a bindable property.
	/// </summary>
	/// <remarks>
	/// <para>It changes only the preview, not photos, videos or the frames that <see cref="Scenario"/> analyzes: with <see cref="Aspect.AspectFill"/>, a photo
	/// contains more than the preview shows. A change applies at once, also while the preview runs, without restarting the camera.</para>
	/// <para>The preview is never stretched out of shape, because Android can't do that: <see cref="Aspect.Fill"/> works like <see cref="Aspect.AspectFill"/>,
	/// and <see cref="Aspect.Center"/> works like <see cref="Aspect.AspectFit"/>.</para>
	/// <para>On Android, iOS and Mac Catalyst the bars are black, or have this view's <see cref="VisualElement.BackgroundColor"/> when you set it. While a
	/// <see cref="PreviewEffect"/> runs on iOS or Mac Catalyst, a transparent or gradient background shows as black bars.</para>
	/// <para>On Windows, some cameras use different shapes for the preview and for photos. A photo can then contain more than the preview shows, also with
	/// <see cref="Aspect.AspectFit"/>.</para>
	/// <para>Scaling that your app sets on the native preview itself, for example in its own <c>CameraViewHandler</c> or in <c>CameraViewHandler.PlatformViewFactory</c>,
	/// stays until you set this property.</para>
	/// </remarks>
	public Aspect PreviewAspect
	{
		get => (Aspect)GetValue(PreviewAspectProperty);
		set => SetValue(PreviewAspectProperty, value);
	}

	/// <summary>
	/// Gets or sets the effect that changes each captured still photo before the app receives it, for example to resize it or add a watermark.
	/// The default is <see langword="null"/>: photos are delivered as captured. This is a bindable property.
	/// </summary>
	/// <remarks>
	/// <para>The view reads it when each capture starts, so a change applies to the next photo without restarting the preview.
	/// It doesn't affect the preview or video recordings. It inherits this view's <see cref="BindableObject.BindingContext"/>.</para>
	/// <para>The effect runs on a background thread, but it doesn't change the thread that raises <see cref="MediaCaptured"/>: that is a background
	/// thread on Android, and on iOS, Mac Catalyst and Windows the thread that started the capture (the main thread when you capture from the UI).
	/// See <see cref="CameraPhotoEffect.ApplyPhotoEffect"/> for cancellation and failures.</para>
	/// </remarks>
	public CameraPhotoEffect? PhotoEffect
	{
		get => (CameraPhotoEffect?)GetValue(PhotoEffectProperty);
		set => SetValue(PhotoEffectProperty, value);
	}

	/// <summary>
	/// Gets the <see cref="Command{CancellationToken}"/> that stops video recording.
	/// </summary>
	/// <remarks>
	/// <see cref="StopVideoRecordingCommand"/> has a <see cref="Type"/> of Command&lt;CancellationToken&gt; which requires a <see cref="CancellationToken"/> as a CommandParameter. See <see cref="Command{CancellationToken}"/> and <see cref="System.Windows.Input.ICommand.Execute(object)"/> for more information on passing a <see cref="CancellationToken"/> into <see cref="Command{T}"/> as a CommandParameter
	/// <para>
	/// The command lets no exception escape: <see cref="System.Windows.Input.ICommand.Execute(object)"/> cannot return the task of the stop, so an
	/// exception would reach no caller and end the app. The video reaches the stream that was passed to
	/// <see cref="StartVideoRecordingCommand"/>; a stop that fails (an exception of <see cref="StopVideoRecording(CancellationToken)"/>, such as
	/// the <see cref="CameraException"/> of a recording that failed without a usable video) is reported through <see cref="MediaCaptureFailed"/>
	/// with the message of the exception, once. A stop that is cancelled through the token ends without an event.
	/// </para>
	/// </remarks>
	public Command<CancellationToken> StopVideoRecordingCommand => (Command<CancellationToken>)GetValue(StopVideoRecordingCommandProperty);

	/// <inheritdoc cref="ICameraView.CameraFlashMode"/>
	public CameraFlashMode CameraFlashMode
	{
		get => (CameraFlashMode)GetValue(CameraFlashModeProperty);
		set => SetValue(CameraFlashModeProperty, value);
	}

	/// <inheritdoc cref="ICameraView.SelectedCamera"/>
	public CameraInfo? SelectedCamera
	{
		get => (CameraInfo?)GetValue(SelectedCameraProperty);
		set => SetValue(SelectedCameraProperty, value);
	}

	/// <inheritdoc cref="ICameraView.ZoomFactor"/>
	public float ZoomFactor
	{
		get => (float)GetValue(ZoomFactorProperty);
		set => SetValue(ZoomFactorProperty, value);
	}

	/// <inheritdoc cref="ICameraView.ImageCaptureResolution"/>
	public Size ImageCaptureResolution
	{
		get => (Size)GetValue(ImageCaptureResolutionProperty);
		set => SetValue(ImageCaptureResolutionProperty, value);
	}

	/// <inheritdoc cref="ICameraView.IsTorchOn"/>
	public bool IsTorchOn
	{
		get => (bool)GetValue(IsTorchOnProperty);
		set => SetValue(IsTorchOnProperty, value);
	}

	[EditorBrowsable(EditorBrowsableState.Never)]
	bool ICameraView.IsAvailable
	{
		get => IsAvailable;
		set => SetValue(isAvailablePropertyKey, value);
	}

	[EditorBrowsable(EditorBrowsableState.Never)]
	bool ICameraView.IsBusy
	{
		get => IsBusy;
		set => SetValue(isBusyPropertyKey, value);
	}

	static ICameraProvider CameraProvider => IPlatformApplication.Current?.Services.GetRequiredService<ICameraProvider>() ?? throw new CameraException("Unable to retrieve CameraProvider");

	new CameraViewHandler Handler => (CameraViewHandler)(base.Handler ?? throw new InvalidOperationException("Unable to retrieve Handler"));

	/// <inheritdoc/>
	public void Dispose()
	{
		Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}

	/// <inheritdoc cref="ICameraView.GetAvailableCameras"/>
	public async ValueTask<IReadOnlyList<CameraInfo>> GetAvailableCameras(CancellationToken token)
	{
		if (CameraProvider.AvailableCameras is null)
		{
			await CameraProvider.RefreshAvailableCameras(token);
		}

		return CameraProvider.AvailableCameras ?? throw new CameraException("No camera available on device");
	}

#if ANDROID
	/// <summary>
	/// Sets the CameraX extension mode for the selected camera.
	/// </summary>
	/// <remarks>
	/// While the preview is stopped, a new mode binds the camera again: the camera turns on.
	/// With a <see cref="Scenario"/> set, a mode that can't run the scenario leaves the preview running without it, and <see cref="ErrorOccurred"/> reports why.
	/// </remarks>
	/// <param name="mode">The CameraX extension mode to apply.</param>
	/// <param name="token">A token that cancels applying the extension mode.</param>
	/// <returns>A task that completes when the mode change has been handled.</returns>
	public Task SetExtensionMode(int mode, CancellationToken token = default)
	{
		return Handler.CameraManager.SetExtensionMode(mode, token);
	}
#endif

	/// <inheritdoc cref="ICameraView.CaptureImage"/>
	public Task<Stream> CaptureImage(CancellationToken token) => CaptureImage(TakePlatformPicture, token);

	/// <inheritdoc cref="ICameraView.StartCameraPreview"/>
	public Task StartCameraPreview(CancellationToken token) =>
		Handler.CameraManager.StartCameraPreview(token);

	/// <inheritdoc cref="ICameraView.StopCameraPreview"/>
	public void StopCameraPreview() =>
		Handler.CameraManager.StopCameraPreview();

	/// <inheritdoc cref="ICameraView.StartVideoRecording(CancellationToken)"/>
	public Task StartVideoRecording(CancellationToken token = default) =>
		StartVideoRecording(new MemoryStream(), token);

	/// <inheritdoc cref="ICameraView.StartVideoRecording(Stream,CancellationToken)"/>
	public Task StartVideoRecording(Stream stream, CancellationToken token = default)
	{
		// Before the Handler lookup, so that a null stream is reported as such and not as a missing handler
		ArgumentNullException.ThrowIfNull(stream);

		return Handler.CameraManager.StartVideoRecording(stream, token);
	}

	/// <summary>
	/// Stops the ongoing video recording operation and returns the stream that received the video as a <typeparamref name="TStream"/>.
	/// </summary>
	/// <remarks>
	/// Works like <see cref="StopVideoRecording(CancellationToken)"/> and casts its result to <typeparamref name="TStream"/>.
	/// </remarks>
	/// <typeparam name="TStream">The type of the stream that the recording was started with.</typeparam>
	/// <param name="token">A cancellation token that can be used to cancel the stop operation.</param>
	/// <returns>A task that represents the asynchronous stop operation. Its result is the stream that received the video.</returns>
	/// <exception cref="InvalidCastException">Thrown when the result of <see cref="StopVideoRecording(CancellationToken)"/> is not a
	/// <typeparamref name="TStream"/>: the recording was started with a stream of another type, or the result is <see cref="Stream.Null"/>
	/// because no recording runs (for example on a second call after the recording was stopped), or, on Android, iOS and Mac Catalyst, because
	/// the camera was released while the stop waited for the platform to finish the recording.</exception>
	/// <exception cref="CameraException">Thrown in the cases that <see cref="StopVideoRecording(CancellationToken)"/> describes.</exception>
	public async Task<TStream> StopVideoRecording<TStream>(CancellationToken token = default) where TStream : Stream
	{
		var stream = await Handler.CameraManager.StopVideoRecording(token);
		return (TStream)stream;
	}

	/// <inheritdoc cref="ICameraView.StopVideoRecording"/>
	public Task<Stream> StopVideoRecording(CancellationToken token = default) =>
		Handler.CameraManager.StopVideoRecording(token);

	void ICameraView.OnMediaCaptured(Stream imageData) => CompleteCapture(Volatile.Read(ref pendingPicture), imageData);

	void ICameraView.OnMediaCapturedFailed(string failureReason) => FailCapture(Volatile.Read(ref pendingPicture), failureReason);

	void ICameraView.OnErrorOccurred(Exception ex)
	{
		weakEventManager.HandleEvent(this, new ErrorOccurredEventArgs(ex), nameof(ErrorOccurred));
	}

	// Frame failures arrive on the analysis thread, attach and detach failures on the main thread
	void ICameraView.ReportScenarioFailure(CameraScenarioException exception) => ReportFailureOnMainThread(exception, "a scenario failure");

	void ICameraView.ReportPreviewEffectFailure(CameraPreviewEffectException exception) => ReportFailureOnMainThread(exception, "a preview effect failure");

	internal (Action<Stream> Complete, Action<string> Fail)? GetPictureCallbacks()
	{
		return Volatile.Read(ref pendingPicture) is PendingPicture picture
			? (image => CompleteCapture(picture, image), reason => FailCapture(picture, reason))
			: null;
	}

	// The platform's capture is a parameter so that unit tests can answer a capture the way each platform does
	internal async Task<Stream> CaptureImage(Func<CancellationToken, ValueTask> takePlatformPicture, CancellationToken token)
	{
		var picture = await TakePicture(takePlatformPicture, returnsImage: true, token);

		return picture.Image ?? throw new CameraException(picture.FailureReason, picture.Failure);
	}

	/// <inheritdoc/>
	protected override void OnBindingContextChanged()
	{
		if (Scenario is CameraScenario scenario)
		{
			SetInheritedBindingContext(scenario, BindingContext);
		}

		if (PreviewEffect is CameraPreviewEffect previewEffect)
		{
			SetInheritedBindingContext(previewEffect, BindingContext);
		}

		if (PhotoEffect is CameraPhotoEffect photoEffect)
		{
			SetInheritedBindingContext(photoEffect, BindingContext);
		}

		base.OnBindingContextChanged();
	}

	/// <inheritdoc/>
	protected virtual void Dispose(bool disposing)
	{
		if (!isDisposed)
		{
			if (disposing)
			{
				captureImageSemaphoreSlim.Dispose();
				photoEffectSemaphoreSlim.Dispose();
			}

			isDisposed = true;
		}
	}

	static void OnScenarioPropertyChanged(BindableObject bindable, object oldValue, object newValue)
	{
		if (oldValue is CameraScenario previous)
		{
			SetInheritedBindingContext(previous, null);
		}

		if (newValue is CameraScenario scenario)
		{
			SetInheritedBindingContext(scenario, bindable.BindingContext);
		}
	}

	static void OnPreviewEffectPropertyChanged(BindableObject bindable, object oldValue, object newValue)
	{
		if (oldValue is CameraPreviewEffect previous)
		{
			SetInheritedBindingContext(previous, null);
		}

		if (newValue is CameraPreviewEffect previewEffect)
		{
			SetInheritedBindingContext(previewEffect, bindable.BindingContext);
		}
	}

	static void OnPhotoEffectPropertyChanged(BindableObject bindable, object oldValue, object newValue)
	{
		if (oldValue is CameraPhotoEffect previous)
		{
			SetInheritedBindingContext(previous, null);
		}

		if (newValue is CameraPhotoEffect photoEffect)
		{
			SetInheritedBindingContext(photoEffect, bindable.BindingContext);
		}
	}

	static Command<CancellationToken> CreateCaptureImageCommand(BindableObject bindable)
	{
		var cameraView = (CameraView)bindable;

		// MediaCaptured and MediaCaptureFailed report what the platform answered: the command reports only what failed before
		return new(async token => await ExecuteCommand(() => cameraView.TakePicture(cameraView.TakePlatformPicture, returnsImage: false, token), cameraView.ReportMediaCaptureFailure, token));
	}

	static Command<CancellationToken> CreateStartCameraPreviewCommand(BindableObject bindable)
	{
		var cameraView = (CameraView)bindable;

		// StartCameraPreview reports a preview that cannot start through ErrorOccurred itself, except for a failure that the connection reported
		// already, which it throws instead
		return new(async token => await ExecuteCommand(() => cameraView.StartCameraPreview(token), ex =>
		{
			if (!ex.Data.Contains(CameraManager.ReportedByTheConnectionKey))
			{
				cameraView.ReportError(ex);
			}
		}, token));
	}

	static ICommand CreateStopCameraPreviewCommand(BindableObject bindable)
	{
		var cameraView = (CameraView)bindable;
		return new Command(() =>
		{
			// An exception would escape to the caller of ICommand.Execute, which is MAUI when the command is bound in XAML
			try
			{
				cameraView.StopCameraPreview();
			}
			catch (Exception ex)
			{
				cameraView.ReportError(ex);
			}
		});
	}

	static Command<Stream> CreateStartVideoRecordingCommand(BindableObject bindable)
	{
		var cameraView = (CameraView)bindable;
		return new(async stream => await ExecuteCommand(() => cameraView.StartVideoRecording(stream), cameraView.ReportMediaCaptureFailure));
	}

	static Command<CancellationToken> CreateStopVideoRecordingCommand(BindableObject bindable)
	{
		var cameraView = (CameraView)bindable;
		return new(async token => await ExecuteCommand(() => cameraView.StopVideoRecording(token), cameraView.ReportMediaCaptureFailure, token));
	}

	static object CoerceZoom(BindableObject bindable, object value)
	{
		var cameraView = (CameraView)bindable;
		var input = (float)value;

		if (cameraView.SelectedCamera is null)
		{
			return input;
		}

		if (input < cameraView.SelectedCamera.MinimumZoomFactor)
		{
			input = cameraView.SelectedCamera.MinimumZoomFactor;
		}
		else if (input > cameraView.SelectedCamera.MaximumZoomFactor)
		{
			input = cameraView.SelectedCamera.MaximumZoomFactor;
		}

		return input;
	}

	// ICommand.Execute cannot return the task of the work that a command starts: an exception that escaped the command would reach no caller
	// and end the app, and an app that binds the command in XAML cannot catch it
	static async Task ExecuteCommand(Func<Task> work, Action<Exception> reportFailure, CancellationToken token = default)
	{
		try
		{
			await work();
		}
		catch (OperationCanceledException exception) when (token.IsCancellationRequested || exception.CancellationToken.IsCancellationRequested)
		{
			// StopCameraPreview cancels a start through a token of its own, which the command does not know
		}
		catch (Exception ex)
		{
			reportFailure(ex);
		}
	}

	// MAUI's WeakEventManager invokes handlers by reflection: a handler's own exception arrives wrapped in a TargetInvocationException
	static Exception GetHandlerException(Exception exception) =>
		exception is TargetInvocationException { InnerException: Exception handlerException } ? handlerException : exception;

	void CompleteCapture(PendingPicture? picture, Stream imageData)
	{
		if (picture?.IsCompletionClaimed is true)
		{
			imageData.Dispose();
			return;
		}

		if (picture?.Effect is CameraPhotoEffect effect)
		{
			ApplyPhotoEffectAndDeliverPhoto(picture, effect, imageData, picture.Token)
				.SafeFireAndForget(exception => FailPhotoDelivery(picture, exception), continueOnCapturedContext: true);
			return;
		}

		DeliverPhoto(picture, imageData);
	}

	// No ConfigureAwait(false) here: DeliverPhoto has to resume on the context that CompleteCapture ran on, which is the main thread on iOS, Mac Catalyst and Windows
	async Task ApplyPhotoEffectAndDeliverPhoto(PendingPicture picture, CameraPhotoEffect effect, Stream imageData, CancellationToken token)
	{
		Stream processedImage;
		try
		{
			await photoEffectSemaphoreSlim.WaitAsync(token);
			try
			{
				var photo = new CameraPhoto(imageData, "image/jpeg");
				processedImage = await Task.Run(() => effect.ApplyPhotoEffect(photo, token).AsTask(), token)
					?? throw new CameraException("The photo effect returned no stream.");
			}
			finally
			{
				photoEffectSemaphoreSlim.Release();
			}
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
			// The token runs the effect's cancel callback before the capture's own picture.Cancel (newest first), so a canceled effect can end here first
			imageData.Dispose();
			picture.Cancel();
			return;
		}
		catch (Exception exception)
		{
			imageData.Dispose();
			FailCapture(picture, exception.Message, exception);
			return;
		}

		if (!ReferenceEquals(imageData, processedImage))
		{
			imageData.Dispose();
		}

		if (processedImage.CanSeek)
		{
			processedImage.Position = 0;
		}

		DeliverPhoto(picture, processedImage);
	}

	void DeliverPhoto(PendingPicture? picture, Stream imageData)
	{
		if (picture?.ReturnsImage is true && !imageData.CanSeek)
		{
			if (picture.TryBeginBuffering())
			{
				DeliverNonSeekablePhotoAsync(picture, imageData)
					.SafeFireAndForget(exception => FailPhotoDelivery(picture, exception), continueOnCapturedContext: true);
			}
			else
			{
				imageData.Dispose();
			}
			return;
		}

		if (picture is not null && !picture.TryClaimCompletion())
		{
			imageData.Dispose();
			return;
		}

		try
		{
			var position = picture?.ReturnsImage is true ? imageData.Position : (long?)null;
			RaiseMediaCaptured(imageData);
			if (position is long originalPosition && imageData.Position != originalPosition)
			{
				imageData.Position = originalPosition;
			}
			picture?.Completion.TrySetResult(new(imageData, string.Empty, null));
		}
		catch (Exception exception)
		{
			imageData.Dispose();
			RaiseMediaCaptureFailed(exception.Message);
			picture?.Completion.TrySetResult(new(null, exception.Message, exception));
		}
	}

	async Task DeliverNonSeekablePhotoAsync(PendingPicture picture, Stream imageData)
	{
		using var buffer = new MemoryStream();
		try
		{
			using (imageData)
			{
				await imageData.CopyToAsync(buffer, picture.Token);
			}
		}
		catch (OperationCanceledException) when (picture.Token.IsCancellationRequested)
		{
			picture.Cancel();
			return;
		}
		catch (Exception exception)
		{
			if (picture.TryFinishBuffering())
			{
				RaiseMediaCaptureFailed(exception.Message);
				picture.Completion.TrySetResult(new(null, exception.Message, exception));
			}
			return;
		}

		if (picture.TryFinishBuffering())
		{
			var bytes = buffer.GetBuffer();
			var length = checked((int)buffer.Length);
			RaiseMediaCaptured(new MemoryStream(bytes, 0, length, writable: false));
			picture.Completion.TrySetResult(new(new MemoryStream(bytes, 0, length, writable: false), string.Empty, null));
		}
	}

	void RaiseMediaCaptured(Stream imageData)
	{
		try
		{
			weakEventManager.HandleEvent(this, new MediaCapturedEventArgs(imageData), nameof(MediaCaptured));
		}
		catch (Exception exception)
		{
			RaiseMediaCaptureFailed(GetHandlerException(exception).Message);
		}
	}

	// Backstop for an exception that escaped the delivery: the capture must end whatever state it is in, or CaptureImage waits forever
	void FailPhotoDelivery(PendingPicture picture, Exception exception)
	{
		if (picture.TryClaimCompletion() || picture.TryFinishBuffering())
		{
			RaiseMediaCaptureFailed(exception.Message);
		}

		picture.Completion.TrySetResult(new(null, exception.Message, exception));
	}

	void FailCapture(PendingPicture? picture, string failureReason, Exception? failure = null)
	{
		if (picture is null || picture.TryClaimCompletion())
		{
			RaiseMediaCaptureFailed(failureReason);
			picture?.Completion.TrySetResult(new(null, failureReason, failure));
		}
	}

	void ReportFailureOnMainThread(CameraException exception, string failureDescription)
	{
		if (!Dispatcher.IsDispatchRequired)
		{
			RaiseFailure(exception, failureDescription);
			return;
		}

		Dispatcher.Dispatch(() =>
		{
			// The ErrorOccurred docs promise no reports after the handler disconnected
			if (base.Handler is not null)
			{
				RaiseFailure(exception, failureDescription);
			}
		});
	}

	// Nothing awaits a dispatched report, so an exception that escaped a handler would end the app
	void RaiseFailure(CameraException exception, string failureDescription)
	{
		try
		{
			ReportError(exception);
		}
		catch (Exception handlerException)
		{
			System.Diagnostics.Trace.TraceError($"{nameof(CameraView)}: an {nameof(ErrorOccurred)} handler threw while reporting {failureDescription}: {GetHandlerException(handlerException)}");
		}
	}

	// What fails before the platform answered, for example a view without a handler, throws
	async Task<PictureOutcome> TakePicture(Func<CancellationToken, ValueTask> takePlatformPicture, bool returnsImage, CancellationToken token)
	{
		// Capture the lifetime before queuing: an old request must not run on a newly attached handler.
		var handlerToken = (base.Handler as CameraViewHandler)?.HandlerLifetimeToken ?? default;
		using var linkedSource = handlerToken.CanBeCanceled && token.CanBeCanceled
			? CancellationTokenSource.CreateLinkedTokenSource(token, handlerToken)
			: null;
		var captureToken = linkedSource?.Token ?? (handlerToken.CanBeCanceled ? handlerToken : token);
		try
		{
			await captureImageSemaphoreSlim.WaitAsync(captureToken);
			try
			{
				handlerToken.ThrowIfCancellationRequested();
				var picture = new PendingPicture(PhotoEffect, returnsImage, captureToken);
				using var registration = captureToken.Register(picture.Cancel);
				Volatile.Write(ref pendingPicture, picture);
				UpdateIsBusy();
				ValueTask platformCaptureTask;
				try
				{
					platformCaptureTask = takePlatformPicture(captureToken);
				}
				catch (InvalidOperationException ex) when (handlerToken.IsCancellationRequested)
				{
					throw new OperationCanceledException("The camera handler disconnected before photo capture could start.", ex, captureToken);
				}
				await platformCaptureTask;

				return await picture.Completion.Task;
			}
			finally
			{
				Volatile.Write(ref pendingPicture, null);
				try
				{
					UpdateIsBusy();
				}
				finally
				{
					// Also when the app's PropertyChanged handler throws, or every later capture would wait forever
					captureImageSemaphoreSlim.Release();
				}
			}
		}
		catch (OperationCanceledException ex) when (token.IsCancellationRequested && ex.CancellationToken != token)
		{
			throw ex is TaskCanceledException
				? new TaskCanceledException(ex.Message, ex, token)
				: new OperationCanceledException(ex.Message, ex, token);
		}
	}

	// A capture can start and end on any thread, but bindings and PropertyChanged handlers of a view expect the main thread.
	// A dispatched update can run after the next capture started, so it reads the state when it runs instead of carrying a value
	void UpdateIsBusy()
	{
		if (Dispatcher.IsDispatchRequired)
		{
			Dispatcher.Dispatch(SetIsBusy);
		}
		else
		{
			SetIsBusy();
		}

		void SetIsBusy() => ((ICameraView)this).IsBusy = IsCapturePending;
	}

	internal bool IsCapturePending => Volatile.Read(ref pendingPicture) is not null;

	// Virtual so that unit tests can answer the capture command's picture the way each platform does
	internal virtual ValueTask TakePlatformPicture(CancellationToken token) => Handler.CameraManager.TakePicture(token);

	// A failure of a command is reported to the app only: it is not the platform's answer to a capture that is pending
	void ReportMediaCaptureFailure(Exception exception) => RaiseMediaCaptureFailed(exception.Message);

	// Callers include CameraX's executor thread and async commands, where an escaping exception ends the app
	void RaiseMediaCaptureFailed(string failureReason)
	{
		try
		{
			weakEventManager.HandleEvent(this, new MediaCaptureFailedEventArgs(failureReason), nameof(MediaCaptureFailed));
		}
		catch (Exception exception)
		{
			ReportMediaCaptureFailedHandlerException(GetHandlerException(exception));
		}
	}

	// Traced as well: without an ErrorOccurred subscriber the app would never see its own handler's exception
	void ReportMediaCaptureFailedHandlerException(Exception handlerException)
	{
		System.Diagnostics.Trace.TraceError($"{nameof(CameraView)}: a {nameof(MediaCaptureFailed)} handler threw: {handlerException}");

		try
		{
			ReportError(handlerException);
		}
		catch (Exception errorOccurredHandlerException)
		{
			System.Diagnostics.Trace.TraceError($"{nameof(CameraView)}: an {nameof(ErrorOccurred)} handler threw while reporting the exception of a {nameof(MediaCaptureFailed)} handler: {GetHandlerException(errorOccurredHandlerException)}");
		}
	}

	void ReportError(Exception exception) => ((ICameraView)this).OnErrorOccurred(exception);

	readonly record struct PictureOutcome(Stream? Image, string FailureReason, Exception? Failure);

	sealed class PendingPicture(CameraPhotoEffect? effect, bool returnsImage, CancellationToken token)
	{
		CompletionState state;
		enum CompletionState { Unclaimed, Buffering, Completed }

		public CameraPhotoEffect? Effect { get; } = effect;
		public bool ReturnsImage { get; } = returnsImage;
		public CancellationToken Token { get; } = token;
		public TaskCompletionSource<PictureOutcome> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public bool IsCompletionClaimed => Interlocked.CompareExchange(ref state, CompletionState.Unclaimed, CompletionState.Unclaimed) != CompletionState.Unclaimed;

		public bool TryClaimCompletion() => Interlocked.CompareExchange(ref state, CompletionState.Completed, CompletionState.Unclaimed) == CompletionState.Unclaimed;

		public bool TryBeginBuffering() => Interlocked.CompareExchange(ref state, CompletionState.Buffering, CompletionState.Unclaimed) == CompletionState.Unclaimed;
		public bool TryFinishBuffering() => Interlocked.CompareExchange(ref state, CompletionState.Completed, CompletionState.Buffering) == CompletionState.Buffering;

		public void Cancel()
		{
			if (Interlocked.Exchange(ref state, CompletionState.Completed) != CompletionState.Completed)
			{
				Completion.TrySetCanceled(Token);
			}
		}
	}
}