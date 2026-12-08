using AVFoundation;
using CoreFoundation;
using CoreMedia;
using CoreVideo;

namespace CommunityToolkit.Maui.Core;

// The video data output that a preview effect adds when no frame analysis runs, because frame analysis already has one that the effect shares
sealed class PreviewFrameOutput : AVCaptureVideoDataOutputSampleBufferDelegate
{
	readonly DispatchQueue captureQueue = new("CommunityToolkit.Maui.Camera.PreviewEffect");
	readonly PreviewFrameReceiver receiver;

	public PreviewFrameOutput(PreviewFrameReceiver receiver)
	{
		this.receiver = receiver;
		// No video settings: the camera's native format is the one that Core Image reads without a conversion
		Output = new AVCaptureVideoDataOutput { AlwaysDiscardsLateVideoFrames = true };
	}

	public AVCaptureVideoDataOutput Output { get; }

	public void Start() => Output.SetSampleBufferDelegate(this, captureQueue);

	public void Stop()
	{
		Output.SetSampleBufferDelegate(null, null);
		receiver.Stop();
		// Waits for a frame that is still being handed over, so that nothing uses the receiver after the detach
		captureQueue.DispatchSync(static () => { });
	}

	public override void DidOutputSampleBuffer(AVCaptureOutput captureOutput, CMSampleBuffer sampleBuffer, AVCaptureConnection connection)
	{
		using (sampleBuffer)
		using (var buffer = sampleBuffer.GetImageBuffer())
		{
			if (buffer is CVPixelBuffer pixels)
			{
				receiver.ReceiveFrame(pixels);
			}
		}
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			Output.Dispose();
			captureQueue.Dispose();
		}

		base.Dispose(disposing);
	}
}
