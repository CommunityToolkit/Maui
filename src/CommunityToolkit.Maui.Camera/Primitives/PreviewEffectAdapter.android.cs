using System.Runtime.Versioning;

namespace CommunityToolkit.Maui.Core;

[SupportedOSPlatform("android31.0")]
sealed class PreviewEffectAdapter : IDisposable
{
	readonly NativePlatformCameraPreviewView view;
	readonly PreviewEffectCameraScenario scenario;
	readonly CameraScenarioFailureReporter failureReporter;
	readonly NativePlatformCameraPreviewView.ImplementationMode originalMode;

	public PreviewEffectAdapter(NativePlatformCameraPreviewView view, PreviewEffectCameraScenario scenario, CameraScenarioFailureReporter failureReporter)
	{
		this.view = view;
		this.scenario = scenario;
		this.failureReporter = failureReporter;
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
			// Posted so that an ErrorOccurred handler that stops the preview doesn't dispose this adapter inside its own callback
			view.Post(() => failureReporter.ReportPreviewEffectFailure(exception));
		}
	}

	void UpdateEffect()
	{
		using var effect = scenario.CreatePreviewEffectForSession();
		view.SetRenderEffect(effect);
	}
}
