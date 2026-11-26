using System.Collections.Specialized;
using System.Diagnostics;

using CommunityToolkit.Maui.Extensions;
using Microsoft.Maui.Handlers;

namespace CommunityToolkit.Maui.Core.Handlers;

/// <summary>
/// Handler definition for the <see cref="ICameraView"/> implementation on each platform.
/// </summary>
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
		[nameof(ICameraView.Scenarios)] = MapScenarios
	};

	/// <summary>
	/// The currently defined mappings between commands on the <see cref="ICameraView"/> and
	/// commands on the <see cref="NativePlatformCameraPreviewView"/>.
	/// </summary>
	public static CommandMapper<ICameraView, CameraViewHandler> CommandMapper = new(ViewCommandMapper);

	readonly ICameraProvider cameraProvider = IPlatformApplication.Current?.Services.GetRequiredService<ICameraProvider>() ?? throw new CameraException($"{nameof(CameraProvider)} not found");

	CameraManager? cameraManager;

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

	/// <inheritdoc/>
	public void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Creates a platform-specific view that will be rendered on that platform.
	/// </summary>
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

		if (VirtualView.Scenarios is INotifyCollectionChanged scenarios)
		{
			scenarios.CollectionChanged -= OnScenariosCollectionChanged;
		}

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

	static async void MapScenarios(CameraViewHandler handler, ICameraView view)
	{
		if (view.Scenarios is INotifyCollectionChanged scenarios)
		{
			scenarios.CollectionChanged -= handler.OnScenariosCollectionChanged;
			scenarios.CollectionChanged += handler.OnScenariosCollectionChanged;
		}

		foreach (var scenario in view.Scenarios)
		{
			await handler.CameraManager.AddScenario(scenario);
		}
	}

	async void OnScenariosCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
	{
		if (e.Action is NotifyCollectionChangedAction.Reset)
		{
			await CameraManager.ResetScenarios();
		}

		if (e.OldItems is not null)
		{
			foreach (CameraScenario scenario in e.OldItems)
			{
				await CameraManager.RemoveScenario(scenario);
			}
		}

		if (e.NewItems is not null)
		{
			foreach (CameraScenario scenario in e.NewItems)
			{
				await CameraManager.AddScenario(scenario);
			}
		}
	}

	// Work that the handler starts on its own runs in async void methods: no caller awaits them, and an exception that escaped from one would
	// terminate the app, so their failures are reported through the view's ErrorOccurred event instead. A failure after the handler was
	// disconnected (the view is gone, for example because its page closed while the camera connected) is only traced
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
		// ConnectCamera reports a camera that cannot be connected itself; what fails before it gets that far (for example the camera
		// discovery) is reported the same way
		try
		{
			await CameraManager.ConnectCamera(CancellationToken.None);
		}
		catch (Exception ex)
		{
			ReportError(cameraView, "connect the camera", ex);
		}
	}

	CameraManager CreateCameraManager()
	{
		ArgumentNullException.ThrowIfNull(MauiContext);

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