using System.Diagnostics;

namespace CommunityToolkit.Maui.Core;

/// <summary>Processes camera frames from the camera on a background thread.</summary>
/// <remarks>Keep processing time short. Frames may be dropped while the processor is busy.
/// Use a separate instance for each camera view and dispatch UI work to the main thread.</remarks>
public abstract class FrameAnalysisCameraScenario : CameraScenario
{
	int processing;

	/// <summary>Gets or sets the analysis format to request when configuring the camera session.</summary>
	/// <remarks>Defaults to <see cref="CameraFrameFormat.Gray8"/>. An unsupported request disables frame delivery
	/// for that session and is logged. Set this before starting preview.</remarks>
	public CameraFrameFormat PreferredFormat { get; set; } = CameraFrameFormat.Gray8;

	/// <summary>Processes a frame synchronously. The pixels are borrowed for this call. An in-progress callback can finish after preview stops.</summary>
	/// <param name="frame">The camera frame.</param>
	public abstract void OnFrameReceived(CameraFrame frame);

	internal void ProcessFrame(CameraFrame frame)
	{
		if (Interlocked.Exchange(ref processing, 1) != 0)
		{
			return;
		}

		try
		{
			OnFrameReceived(frame);
		}
		catch (Exception exception)
		{
			Trace.TraceError($"Camera frame processor failed: {exception}");
		}
		finally
		{
			Volatile.Write(ref processing, 0);
		}
	}
}
