using System.Diagnostics;
using AVFoundation;
using CoreFoundation;
using CoreMedia;
using CoreVideo;
using Foundation;

namespace CommunityToolkit.Maui.Core;

sealed class FrameAnalysisAdapter : PlatformCameraScenario
{
	readonly AVCaptureVideoDataOutput output;
	readonly DispatchQueue queue = new("CommunityToolkit.Maui.Camera.FrameAnalysis");
	readonly VideoDataOutputDelegate outputDelegate;
	readonly FrameAnalysisCameraScenario processor;
	bool hasAttachedProcessor;

	public FrameAnalysisAdapter(FrameAnalysisCameraScenario processor)
	{
		this.processor = processor;
		var requested = processor.PreferredFormat;
		var pixelFormat = requested switch
		{
			CameraFrameFormat.Gray8 => CVPixelFormatType.CV420YpCbCr8BiPlanarVideoRange,
			CameraFrameFormat.Bgra8888 => CVPixelFormatType.CV32BGRA,
			_ => throw new NotSupportedException($"Camera analysis does not support {requested}.")
		};
		outputDelegate = new VideoDataOutputDelegate(processor, requested, pixelFormat);
		using var format = NSNumber.FromUInt32((uint)pixelFormat);
		using var settings = new NSDictionary(CVPixelBuffer.PixelFormatTypeKey, format);
		output = new AVCaptureVideoDataOutput
		{
			AlwaysDiscardsLateVideoFrames = true,
			WeakVideoSettings = settings
		};
	}

	public override AVCaptureOutput Output => output;

	public override void OnAttached()
	{
		hasAttachedProcessor = true;
		processor.OnAttached();
		output.SetSampleBufferDelegate(outputDelegate, queue);
	}

	public override void OnDetached()
	{
		outputDelegate.Stop();
		output.SetSampleBufferDelegate(null, null);
		output.Dispose();
		queue.Dispose();
		if (hasAttachedProcessor)
		{
			hasAttachedProcessor = false;
			processor.OnDetached();
		}
	}

	sealed class VideoDataOutputDelegate(FrameAnalysisCameraScenario processor, CameraFrameFormat format, CVPixelFormatType pixelFormat) : AVCaptureVideoDataOutputSampleBufferDelegate
	{
		bool reportedFormatMismatch;
		volatile bool stopped;

		public void Stop() => stopped = true;

		public override unsafe void DidOutputSampleBuffer(AVCaptureOutput captureOutput, CMSampleBuffer sampleBuffer, AVCaptureConnection connection)
		{
			using (sampleBuffer)
			{
				var timestamp = Stopwatch.GetTimestamp();
				if (stopped)
				{
					return;
				}

				try
				{
					using var image = sampleBuffer.GetImageBuffer() as CVPixelBuffer;
					if (image is null)
					{
						return;
					}

					var actualFormat = image.PixelFormatType;
					if (actualFormat != pixelFormat)
					{
						if (!reportedFormatMismatch)
						{
							reportedFormatMismatch = true;
							Trace.TraceWarning($"Camera delivered {actualFormat} instead of {pixelFormat}.");
						}

						return;
					}

					var width = (int)image.Width;
					var height = (int)image.Height;
					if (image.Lock(CVPixelBufferLock.ReadOnly) != CVReturn.Success)
					{
						return;
					}

					try
					{
						var planar = format is CameraFrameFormat.Gray8;
						var address = planar ? image.GetBaseAddress(0) : image.BaseAddress;
						var stride = (int)(planar ? image.GetBytesPerRowOfPlane(0) : image.BytesPerRow);
						var rowBytes = checked(width * CameraFrame.GetBytesPerPixel(format));
						if (!stopped && address != 0 && stride >= rowBytes)
						{
							var pixels = new ReadOnlySpan<byte>((void*)address, checked((height - 1) * stride + rowBytes));
							processor.ProcessFrame(new CameraFrame(pixels, width, height, null, timestamp, format, stride));
						}
					}
					finally
					{
						image.Unlock(CVPixelBufferLock.ReadOnly);
					}
				}
				catch (Exception exception)
				{
					Trace.TraceError($"Unable to read a camera frame: {exception}");
				}
			}
		}
	}
}
