using System.Diagnostics;

namespace CommunityToolkit.Maui.Core;

// A failing effect fails on every frame or update, so only the first failure of an attachment reaches ErrorOccurred
// The detach that follows a failed attach stops the reporter before the deferred attach report is raised, so that report ignores the stop
sealed class CameraPreviewEffectFailureReporter(CameraPreviewEffect previewEffect, Action<CameraPreviewEffectException> reportFailure)
{
	int hasReportedEffectFailure;
	volatile bool hasStoppedReporting;

	public void ReportAttachFailure(Exception exception)
	{
		var message = $"The camera preview effect {previewEffect.GetType().Name} could not be shown in the viewfinder.";
		Trace.TraceError($"{message} {exception}");
		reportFailure(new CameraPreviewEffectException(message, previewEffect, exception));
	}

	public void ReportEffectFailure(Exception exception)
	{
		var message = $"The camera preview effect {previewEffect.GetType().Name} failed while the viewfinder showed it.";
		Trace.TraceError($"{message} {exception}");
		if (hasStoppedReporting || Interlocked.Exchange(ref hasReportedEffectFailure, 1) is not 0)
		{
			return;
		}

		reportFailure(new CameraPreviewEffectException(message, previewEffect, exception));
	}

	public void StopReporting() => hasStoppedReporting = true;
}
