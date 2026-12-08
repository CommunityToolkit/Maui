using System.Runtime.Versioning;

namespace CommunityToolkit.Maui.Core;

[SupportedOSPlatform("android31.0")]
sealed class PreviewEffectAdapter : IDisposable
{
	readonly NativePlatformCameraPreviewView view;
	readonly CameraPreviewEffect previewEffect;
	readonly CameraPreviewEffectFailureReporter failureReporter;

	public PreviewEffectAdapter(NativePlatformCameraPreviewView view, CameraPreviewEffect previewEffect, CameraPreviewEffectFailureReporter failureReporter)
	{
		this.view = view;
		this.previewEffect = previewEffect;
		this.failureReporter = failureReporter;
		previewEffect.PreviewEffectInvalidated += UpdateEffect;
		UpdateEffect();
	}

	public void Dispose()
	{
		previewEffect.PreviewEffectInvalidated -= UpdateEffect;
		view.SetRenderEffect(null);
	}

	// The adapter stays subscribed after a failure, so the next invalidation tries again
	void UpdateEffect()
	{
		try
		{
			using var effect = previewEffect.CreateRenderEffectForViewfinder();
			view.SetRenderEffect(effect);
		}
		catch (Exception exception)
		{
			view.SetRenderEffect(null);
			// Posted so that an ErrorOccurred handler that stops the preview doesn't dispose this adapter inside its own callback
			view.Post(() => failureReporter.ReportEffectFailure(exception));
		}
	}
}
