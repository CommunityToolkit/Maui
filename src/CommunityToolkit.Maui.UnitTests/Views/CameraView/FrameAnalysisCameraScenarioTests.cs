using CommunityToolkit.Maui.Core;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class FrameAnalysisCameraScenarioTests
{
	[Fact]
	public void ProcessorCanReceiveMoreFramesAfterThrowing()
	{
		var processor = new ThrowingProcessor();
		var frame = new CameraFrame([42], 1, 1, 90, 123, CameraFrameFormat.Gray8, 1);

		processor.ProcessFrame(frame);
		processor.ProcessFrame(frame);

		Assert.Equal(2, processor.FrameCount);
		Assert.Equal(new byte[] { 42 }, processor.Pixels);
	}

	[Fact]
	public void DropsFramesWhileTheProcessorIsBusy()
	{
		var processor = new ReentrantProcessor();

		processor.ProcessFrame(new CameraFrame([1], 1, 1, null, 123, CameraFrameFormat.Gray8, 1));
		processor.ProcessFrame(new CameraFrame([2], 1, 1, null, 124, CameraFrameFormat.Gray8, 1));

		Assert.Equal(new byte[] { 1, 2 }, processor.ReceivedPixels);
	}

	sealed class ThrowingProcessor : FrameAnalysisCameraScenario
	{
		public int FrameCount { get; private set; }

		public byte[] Pixels { get; private set; } = [];

		public override void OnFrameReceived(CameraFrame frame)
		{
			if (++FrameCount == 1)
			{
				throw new InvalidOperationException("Test processor failure.");
			}

			Pixels = frame.Pixels.ToArray();
		}
	}

	sealed class ReentrantProcessor : FrameAnalysisCameraScenario
	{
		public List<byte> ReceivedPixels { get; } = [];

		public override void OnFrameReceived(CameraFrame frame)
		{
			ReceivedPixels.Add(frame.Pixels[0]);
			if (frame.Pixels[0] != 0)
			{
				ProcessFrame(new CameraFrame([0], 1, 1, null, frame.Timestamp, CameraFrameFormat.Gray8, 1));
			}
		}
	}
}
