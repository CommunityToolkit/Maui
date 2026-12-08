using System.Diagnostics;

namespace CommunityToolkit.Maui.Core;

sealed class CameraScenarioFailureReporter(CameraScenario scenario, Action<CameraScenarioException> reportFailure)
{
	// A frame failure repeats on every frame, so only the first one of a session reaches ErrorOccurred
	int hasReportedFrameFailure;
	volatile bool hasStoppedReportingFrameFailures;
	// Frame callbacks of one session mostly never overlap (the analysis queue, and on Apple also the capture queue when a frame can't be handed over); a race only repeats a trace line
	bool isInFrameFailureStreak;

	public void ReportAttachFailure(Exception exception)
	{
		var message = $"The camera scenario {scenario.GetType().Name} could not be attached to the camera.";
		Trace.TraceError($"{message} {exception}");
		reportFailure(new CameraScenarioException(message, scenario, exception));
	}

	public void ReportDetachFailure(Exception exception)
	{
		var message = $"The camera scenario {scenario.GetType().Name} failed while it was detached from the camera.";
		Trace.TraceError($"{message} {exception}");
		reportFailure(new CameraScenarioException(message, scenario, exception));
	}

	public void ReportFrameFailure(Exception exception)
	{
		if (!isInFrameFailureStreak)
		{
			isInFrameFailureStreak = true;
			Trace.TraceError($"Camera frame processor {scenario.GetType().Name} failed: {exception}");
		}

		if (hasStoppedReportingFrameFailures || Interlocked.Exchange(ref hasReportedFrameFailure, 1) != 0)
		{
			return;
		}

		reportFailure(new CameraScenarioException($"The camera scenario {scenario.GetType().Name} failed to process a camera frame.", scenario, exception));
	}

	public void RecordFrameSuccess() => isInFrameFailureStreak = false;

	public void StopReportingFrameFailures() => hasStoppedReportingFrameFailures = true;
}