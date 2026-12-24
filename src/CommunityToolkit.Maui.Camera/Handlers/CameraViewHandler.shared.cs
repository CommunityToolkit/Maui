using System.Diagnostics;
using CommunityToolkit.Maui.Extensions;
using Microsoft.Maui.Handlers;

namespace CommunityToolkit.Maui.Core.Handlers;

/// <summary>
/// Handler definition for the <see cref="ICameraView"/> implementation on each platform.
/// </summary>
/// <remarks>
/// <para>To show the camera in a platform view that your app creates, set <c>CameraViewHandler.PlatformViewFactory</c>. The view stays your app's:
/// when the handler disconnects, the toolkit releases the camera but doesn't dispose your view.</para>
/// <list type="bullet">
/// <item><description>Android: the <c>PreviewView</c> keeps what your app set on it, such as its implementation mode, and its scale type until you set
/// <see cref="Views.CameraView.PreviewAspect"/>. One exception: while <see cref="Views.CameraView.PreviewEffect"/> is set, the toolkit switches it to
/// <c>ImplementationMode.Compatible</c> and restores your mode when the preview session ends. The toolkit doesn't clip your <c>PreviewView</c>: when it fills the view
/// (the CameraX default, or <c>AspectFill</c>), set its <c>OutlineProvider</c> to <c>ViewOutlineProvider.Bounds</c> and <c>ClipToOutline</c> to <see langword="true"/>, so that the picture
/// doesn't draw over the views around it.</description></item>
/// <item><description>iOS and Mac Catalyst: the toolkit adds its preview to your <c>UIView</c>, behind your subviews and sized to follow your view, and removes it when the handler disconnects.
/// <see cref="Views.CameraView.PreviewAspect"/> scales that preview, and its bars are black.</description></item>
/// <item><description>Windows: only a <c>MediaPlayerElement</c> can show the preview. It keeps what your app set on it, and its <c>Stretch</c> until you set <see cref="Views.CameraView.PreviewAspect"/>.
/// With any other element the camera works without a visible preview, and a warning is written to the trace output.</description></item>
/// </list>
/// </remarks>
public partial class CameraViewHandler : ViewHandler<ICameraView, NativePlatformCameraPreviewView>, IDisposable
{
	/// <summary>
	/// The currently defined mappings between properties on the <see cref="ICameraView"/> and
	/// properties on the <see cref="NativePlatformCameraPreviewView"/>.
	/// </summary>
	public static IPropertyMapper<ICameraView, CameraViewHandler> PropertyMapper = new PropertyMapper<ICameraView, CameraViewHandler>(ViewMapper)
	{
		[nameof(ICameraView.CameraFlashMode)] = MapCameraFlashMode,
		[nameof(ICameraView.IsTorchOn)] = MapIsTorchOn,
		[nameof(ICameraView.IsAvailable)] = MapIsAvailable,
		[nameof(ICameraView.ZoomFactor)] = MapZoomFactor,
		[nameof(ICameraView.ImageCaptureResolution)] = MapImageCaptureResolution,
		[nameof(ICameraView.SelectedCamera)] = MapSelectedCamera,
		[nameof(ICameraView.PreviewEffect)] = MapPreviewEffect,
		[nameof(ICameraView.PreviewAspect)] = MapPreviewAspect
	};

	/// <summary>
	/// The currently defined mappings between commands on the <see cref="ICameraView"/> and
	/// commands on the <see cref="NativePlatformCameraPreviewView"/>.
	/// </summary>
	public static CommandMapper<ICameraView, CameraViewHandler> CommandMapper = new(ViewCommandMapper);

	readonly ICameraProvider cameraProvider = IPlatformApplication.Current?.Services.GetRequiredService<ICameraProvider>() ?? throw new CameraException($"{nameof(CameraProvider)} not found");

	CameraManager? cameraManager;
	CancellationTokenSource? handlerLifetimeSource;

	/// <summary>
	/// Initializes a new instance of the <see cref="CameraViewHandler	"/> class.
	/// </summary>
	public CameraViewHandler() : base(PropertyMapper, CommandMapper)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CameraViewHandler"/> class
	/// with custom property and command mappers.
	/// </summary>
	/// <param name="mapper">The custom property mapper to use.</param>
	/// <param name="commandMapper">The custom command mapper to use.</param>
	public CameraViewHandler(IPropertyMapper? mapper, CommandMapper? commandMapper)
		: base(mapper ?? PropertyMapper, commandMapper ?? CommandMapper)
	{

	}

	internal CameraManager CameraManager => cameraManager
		?? throw new InvalidOperationException($"{nameof(CameraManager)} cannot be used until the native view has been created");

	internal CancellationToken HandlerLifetimeToken { get; private set; }

	/// <inheritdoc/>
	public void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Creates a platform-specific view that will be rendered on that platform.
	/// </summary>
	/// <remarks>
	/// On Android 8.0 through 12 (API 26 through 31), the <c>PreviewView</c> that this method creates draws through a <c>TextureView</c>
	/// (<c>ImplementationMode.Compatible</c>), because removing a <c>SurfaceView</c> preview there can crash the app (Android 12L and later fixed this). To use a <c>SurfaceView</c> there anyway,
	/// return your own <c>PreviewView</c> from <c>CameraViewHandler.PlatformViewFactory</c>, which the handler then uses instead of this method.
	/// </remarks>
	protected override NativePlatformCameraPreviewView CreatePlatformView()
	{
		cameraManager = CreateCameraManager();

		return CameraManager.CreatePlatformView();
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="platformView"/> is <see langword="null"/>.</exception>
	protected override void ConnectHandler(NativePlatformCameraPreviewView platformView)
	{
		// Not async: the exception of an async void method never reaches the caller, it is raised on the synchronization context
		ArgumentNullException.ThrowIfNull(platformView);

		// An app's CameraViewHandler.PlatformViewFactory creates the platform view in place of CreatePlatformView, which then created no
		// CameraManager: the mappers that MAUI runs after ConnectHandler need one, and it must use the view of the app
		if (cameraManager is null)
		{
			cameraManager = CreateCameraManager();
			cameraManager.AdoptPlatformView(platformView);
		}

		base.ConnectHandler(platformView);

		ConnectCameraAndReportErrors(VirtualView);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="platformView"/> is <see langword="null"/>.</exception>
	protected override void DisconnectHandler(NativePlatformCameraPreviewView platformView)
	{
		ArgumentNullException.ThrowIfNull(platformView);

		base.DisconnectHandler(platformView);

		// The CameraManager is already released when the handler was disposed before it was disconnected
		cameraManager?.Disconnect();

		Dispose();
	}

	/// <summary>
	/// Releases the unmanaged resources used by the <see cref="CameraViewHandler"/> and optionally releases the managed resources.
	/// </summary>
	/// <param name="disposing"><c>true</c> to release both managed and unmanaged resources; <c>false</c> to release only unmanaged resources.</param>
	protected virtual void Dispose(bool disposing)
	{
		if (disposing)
		{
			CancelConnectionAndPhotoCaptures();
			cameraManager?.Dispose();
			cameraManager = null;
		}
	}

#if WINDOWS
	static async void MapIsAvailable(CameraViewHandler handler, ICameraView view)
#else
	static void MapIsAvailable(CameraViewHandler handler, ICameraView view)
#endif
	{
		var cameraView = (ICameraView)handler.VirtualView;

#if ANDROID
		cameraView.UpdateAvailability(handler.Context);
#elif WINDOWS
		try
		{
			await cameraView.UpdateAvailability(CancellationToken.None);
		}
		catch (Exception ex)
		{
			handler.ReportError(cameraView, "update the camera availability", ex);
		}
#elif IOS || MACCATALYST
		cameraView.UpdateAvailability();
#elif NET
		throw new NotSupportedException("A specific platform is required, eg net-ios, net-android, net-maccatalyst, net-windows");
#endif
	}

	static async void MapImageCaptureResolution(CameraViewHandler handler, ICameraView view)
	{
		try
		{
			await handler.CameraManager.UpdateCaptureResolution(view.ImageCaptureResolution, CancellationToken.None);
		}
		catch (Exception ex)
		{
			handler.ReportError(view, "update the capture resolution", ex);
		}
	}

	static async void MapSelectedCamera(CameraViewHandler handler, ICameraView view)
	{
		try
		{
			await handler.CameraManager.UpdateCurrentCamera(view.SelectedCamera, CancellationToken.None);
		}
		catch (Exception ex)
		{
			handler.ReportError(view, "switch to the selected camera", ex);
		}
	}

	static void MapCameraFlashMode(CameraViewHandler handler, ICameraView view)
	{
		handler.CameraManager.UpdateFlashMode(view.CameraFlashMode);
	}

	static void MapIsTorchOn(CameraViewHandler handler, ICameraView view)
	{
		handler.CameraManager.UpdateIsTorchOn(view.IsTorchOn);
	}

	static void MapZoomFactor(CameraViewHandler handler, ICameraView view)
	{
		handler.CameraManager.UpdateZoom(view.ZoomFactor);
	}

	static void MapPreviewEffect(CameraViewHandler handler, ICameraView view)
	{
		handler.CameraManager.UpdatePreviewEffect();
	}

	static void MapPreviewAspect(CameraViewHandler handler, ICameraView view)
	{
		handler.CameraManager.UpdatePreviewAspect();
	}

	void CancelConnectionAndPhotoCaptures()
	{
		using var source = Interlocked.Exchange(ref handlerLifetimeSource, null);
		try
		{
			source?.Cancel();
		}
		catch (AggregateException ex)
		{
			// A cancellation callback supplied by an effect must not prevent native camera teardown.
			Trace.TraceError($"{nameof(CameraViewHandler)}: cancelling the connection and the photo captures failed: {ex}");
		}
	}

	// Work that the handler starts on its own runs in async void methods: no caller awaits them, and an exception that escaped from one would
	// terminate the app, so their failures are reported through the view's ErrorOccurred event instead. A failure after the handler was
	// disconnected (the view is gone) is only traced
	void ReportError(ICameraView view, string work, Exception exception)
	{
		Trace.TraceError($"{nameof(CameraViewHandler)}: unable to {work}: {exception}");

		if (cameraManager is not null)
		{
			view.OnErrorOccurred(exception);
		}
	}

	async void ConnectCameraAndReportErrors(ICameraView cameraView)
	{
		// A handler that is connected again gets a new token, which must not decide how this connection ends
		var handlerLifetimeToken = HandlerLifetimeToken;

		// ConnectCamera reports a camera that cannot be connected itself; what fails before it gets that far (for example the camera
		// discovery) is reported the same way
		try
		{
			await CameraManager.ConnectCamera(handlerLifetimeToken);
		}
		catch (OperationCanceledException) when (handlerLifetimeToken.IsCancellationRequested)
		{
			// The page closed before the camera connected. ReportError would still raise this on the closing page: the cancellation can resume this
			// method inline, before Dispose has released the CameraManager
		}
		catch (Exception ex)
		{
			ReportError(cameraView, "connect the camera", ex);
		}
	}

	CameraManager CreateCameraManager()
	{
		ArgumentNullException.ThrowIfNull(MauiContext);

		handlerLifetimeSource = new();
		HandlerLifetimeToken = handlerLifetimeSource.Token;
		return new(MauiContext, VirtualView, cameraProvider, () => Init(VirtualView));

		// When camera is loaded(switched), map the current flash mode to the platform view,
		// reset the zoom factor to 1
		void Init(ICameraView view)
		{
			MapCameraFlashMode(this, view);
			MapIsTorchOn(this, view);
			view.ZoomFactor = 1.0f;
		}
	}
}