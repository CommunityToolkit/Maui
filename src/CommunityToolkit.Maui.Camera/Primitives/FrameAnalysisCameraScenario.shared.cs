using System.Diagnostics;

namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Analyzes the camera's live preview frames in shared .NET code, for example to scan barcodes, check the lighting or run a machine-learning model.
/// Override <see cref="AnalyzeFrame"/>.
/// </summary>
/// <remarks>
/// <para>The toolkit calls <see cref="AnalyzeFrame"/> on a background thread with each new preview frame, one call at a time.
/// Frames that arrive while a call runs are skipped, so slow analysis lowers the analysis rate but never slows the preview.</para>
/// <para>Choose the pixel layout with <see cref="FrameFormat"/> before the preview starts.</para>
/// <para>To show a result, dispatch to the main thread (for example with <c>MainThread.BeginInvokeOnMainThread</c>).
/// Never wait for the main thread inside <see cref="AnalyzeFrame"/>, and call <see cref="Views.CameraView"/> methods such as
/// <see cref="Views.CameraView.StopCameraPreview"/> from the main thread: dispatch first.</para>
/// <para><see cref="AnalyzeFrame"/> doesn't run during or after <see cref="CameraScenario.OnDetached"/>, unless a call is still running
/// 1 second after the session ended (see <see cref="CameraScenario.OnDetached"/>).</para>
/// <para>Analysis pauses while a video recording runs on Android and on iOS 15. Other platforms keep analyzing.</para>
/// </remarks>
public abstract class FrameAnalysisCameraScenario : CameraScenario
{
	// AnalyzeFrame can wait for the main thread, which is the thread that waits here: the wait is bounded so that a detach can't deadlock
	internal static readonly TimeSpan DetachWaitTimeout = TimeSpan.FromSeconds(1);

	readonly object analysisGate = new();

	CameraFrameFormat frameFormat = CameraFrameFormat.Gray8;
	bool isAnalysisOpen;
	bool isAnalyzingFrame;

	/// <summary>
	/// Gets or sets the pixel layout of the frames passed to <see cref="AnalyzeFrame"/>. The default is <see cref="CameraFrameFormat.Gray8"/> (brightness only).
	/// </summary>
	/// <remarks>
	/// <para>Use <see cref="CameraFrameFormat.Gray8"/> for barcodes, text and brightness. It is the cheapest, because cameras produce brightness natively.
	/// Use <see cref="CameraFrameFormat.Bgra8888"/> when the analysis needs color.</para>
	/// <para>The toolkit reads this value each time it attaches the scenario to a preview session, so a change applies at the next attach
	/// (see <see cref="Views.CameraView.Scenario"/>). To apply it now, call <see cref="Views.CameraView.StopCameraPreview"/> and then
	/// <see cref="Views.CameraView.StartCameraPreview(CancellationToken)"/>.</para>
	/// </remarks>
	/// <exception cref="ArgumentOutOfRangeException">The value is not <see cref="CameraFrameFormat.Gray8"/> or <see cref="CameraFrameFormat.Bgra8888"/>.</exception>
	public CameraFrameFormat FrameFormat
	{
		get => frameFormat;
		set => frameFormat = value is CameraFrameFormat.Gray8 or CameraFrameFormat.Bgra8888
			? value
			: throw new ArgumentOutOfRangeException(nameof(value), value, "Frame analysis supports CameraFrameFormat.Gray8 and CameraFrameFormat.Bgra8888.");
	}

	/// <summary>
	/// Analyzes one preview frame. The toolkit calls this method on a background thread for each new frame while the preview runs.
	/// </summary>
	/// <param name="frame">The frame's pixels and metadata. The pixels are borrowed from the camera and are valid only until this method returns.
	/// Copy what you need to keep, for example with <see cref="CameraFrame.CopyPixelsTo"/>.</param>
	/// <remarks>
	/// <para>Calls never overlap, and frames that arrive during a call are skipped. The thread belongs to the toolkit or the platform:
	/// a toolkit executor on Android, a serial dispatch queue on iOS and Mac Catalyst, and the frame reader's thread on Windows.</para>
	/// <para>It is not called before <see cref="CameraScenario.OnAttached"/> returns, or during or after <see cref="CameraScenario.OnDetached"/>.
	/// One exception: when the session ends, the toolkit waits up to 1 second for a running call. If the call is still running then,
	/// <see cref="CameraScenario.OnDetached"/> runs while it finishes, so don't release what a slow call still uses without checking.</para>
	/// <para>Call <see cref="Views.CameraView"/> methods, such as <see cref="Views.CameraView.StopCameraPreview"/>, from the main thread:
	/// dispatch first, for example with <c>MainThread.BeginInvokeOnMainThread</c>.</para>
	/// <para>If it throws, frames keep coming. The view raises <see cref="Views.CameraView.ErrorOccurred"/> with a <see cref="CameraScenarioException"/>
	/// for the first exception of each preview session only.</para>
	/// <para>Don't start background work that reads <paramref name="frame"/> after this method returns. To run slower analysis asynchronously,
	/// copy the pixels into your own buffer first and keep at most one analysis running.</para>
	/// <para>This method is public so that unit tests can call it with a <see cref="CameraFrame"/> they create, and so that a scenario can forward
	/// frames to analyzer objects it owns. A scenario that receives frames this way gets no <see cref="CameraScenario.OnAttached"/> or
	/// <see cref="CameraScenario.OnDetached"/> calls.</para>
	/// </remarks>
	public abstract void AnalyzeFrame(CameraFrame frame);

	internal override void AttachToSession()
	{
		base.AttachToSession();
		OpenAnalysisGate();
	}

	internal override void DetachFromSession()
	{
		if (!TryCloseAnalysisGate(DetachWaitTimeout))
		{
			Trace.TraceWarning($"{GetType().Name}.{nameof(AnalyzeFrame)} was still running when the camera session ended and OnDetached ran anyway.");
		}

		base.DetachFromSession();
	}

	internal void ProcessFrame(CameraFrame frame, CameraScenarioFailureReporter failureReporter)
	{
		lock (analysisGate)
		{
			if (!isAnalysisOpen || isAnalyzingFrame)
			{
				return;
			}

			isAnalyzingFrame = true;
		}

		try
		{
			AnalyzeFrame(frame);
			failureReporter.RecordFrameSuccess();
		}
		catch (Exception exception)
		{
			failureReporter.ReportFrameFailure(exception);
		}
		finally
		{
			lock (analysisGate)
			{
				isAnalyzingFrame = false;
				Monitor.PulseAll(analysisGate);
			}
		}
	}

	internal bool TryCloseAnalysisGate(TimeSpan timeout)
	{
		lock (analysisGate)
		{
			isAnalysisOpen = false;
			var deadline = Stopwatch.GetTimestamp() + (long)(timeout.TotalSeconds * Stopwatch.Frequency);
			while (isAnalyzingFrame)
			{
				var remaining = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), deadline);
				if (remaining <= TimeSpan.Zero || !Monitor.Wait(analysisGate, remaining))
				{
					return !isAnalyzingFrame;
				}
			}

			return true;
		}
	}

	void OpenAnalysisGate()
	{
		lock (analysisGate)
		{
			isAnalysisOpen = true;
		}
	}
}
