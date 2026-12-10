using System.Diagnostics;
using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

sealed partial class CameraDetectionScenario(CameraDetectionScenario.ProcessCameraFrame handleFrame) : FrameAnalysisCameraScenario
{
	readonly TaskCompletionSource processingEndedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
	readonly TaskCompletionSource firstFrameReceivedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
	object? attachment;
	int processing;
	int stopped;

	public delegate void ProcessCameraFrame(CameraFrame frame);

	public override void AnalyzeFrame(CameraFrame frame)
	{
		if (Interlocked.CompareExchange(ref processing, 1, 0) != 0)
		{
			return;
		}

		try
		{
			if (Volatile.Read(ref stopped) != 0 || Volatile.Read(ref attachment) is null)
			{
				return;
			}

			if (firstFrameReceivedSource.TrySetResult())
			{
				Trace.WriteLine($"Camera detection received its first frame: {frame.Width}x{frame.Height}, {frame.Format}, row stride {frame.RowStride}.");
			}
			handleFrame(frame);
		}
		finally
		{
			Volatile.Write(ref processing, 0);
			if (Volatile.Read(ref stopped) != 0)
			{
				processingEndedSource.TrySetResult();
			}
		}
	}

	public object? GetAttachment() => Volatile.Read(ref attachment);

	public Task WaitForFirstFrameAsync(TimeSpan timeout, CancellationToken token = default)
	{
		if (Volatile.Read(ref attachment) is null)
		{
			throw new CameraException("Frame analysis did not attach. Check the camera analysis warnings in the diagnostic output.");
		}

		return firstFrameReceivedSource.Task.WaitAsync(timeout, token);
	}

	public Task StopAsync(CancellationToken token = default)
	{
		// Stopping preview can leave a borrowed-frame callback in progress. Drain it before disposing the detector.
		Volatile.Write(ref stopped, 1);
		Volatile.Write(ref attachment, null);
		if (Volatile.Read(ref processing) == 0)
		{
			processingEndedSource.TrySetResult();
		}

		return processingEndedSource.Task.WaitAsync(token);
	}

	protected override void OnAttached()
	{
		Volatile.Write(ref attachment, new object());
		Trace.WriteLine($"Camera detection scenario attached; requested format: {FrameFormat}.");
	}

	protected override void OnDetached()
	{
		Volatile.Write(ref attachment, null);
		Trace.WriteLine("Camera detection scenario detached.");
	}
}