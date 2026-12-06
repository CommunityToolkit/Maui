using System.Runtime.Versioning;

namespace CommunityToolkit.Maui.Core;

[SupportedOSPlatform("android31.0")]
sealed class LiveEffectPreview : IDisposable
{
	readonly NativePlatformCameraPreviewView view;
	readonly LiveCameraEffectScenario scenario;
	readonly Action<Exception> reportError;
	readonly NativePlatformCameraPreviewView.ImplementationMode originalMode;

	public LiveEffectPreview(NativePlatformCameraPreviewView view, LiveCameraEffectScenario scenario, Action<Exception> reportError)
	{
		this.view = view;
		this.scenario = scenario;
		this.reportError = reportError;
		originalMode = view.GetImplementationMode() ?? throw new CameraException("Unable to determine the camera preview mode.");
		// A SurfaceView composes outside the view's RenderNode. Use a TextureView so RenderEffect sees the camera pixels.
		view.SetImplementationMode(NativePlatformCameraPreviewView.ImplementationMode.Compatible);
		try
		{
			UpdateEffect();
			scenario.PreviewEffectInvalidated += OnPreviewEffectInvalidated;
		}
		catch
		{
			view.SetRenderEffect(null);
			view.SetImplementationMode(originalMode);
			throw;
		}
	}

	public void Dispose()
	{
		scenario.PreviewEffectInvalidated -= OnPreviewEffectInvalidated;
		view.SetRenderEffect(null);
		view.SetImplementationMode(originalMode);
	}

	void OnPreviewEffectInvalidated()
	{
		try
		{
			UpdateEffect();
		}
		catch (Exception exception)
		{
			view.SetRenderEffect(null);
			reportError(exception);
		}
	}

	void UpdateEffect()
	{
		using var effect = scenario.CreatePreviewEffect();
		view.SetRenderEffect(effect);
	}
}
