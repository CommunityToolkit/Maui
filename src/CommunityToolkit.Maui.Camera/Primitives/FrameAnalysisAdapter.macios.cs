using System.Diagnostics;
using AVFoundation;
using CoreFoundation;
using CoreMedia;
using CoreVideo;
using Foundation;

namespace CommunityToolkit.Maui.Core;

sealed class FrameAnalysisAdapter : PlatformCameraScenario, IDisposable
{
	readonly AVCaptureVideoDataOutput output;
	readonly DispatchQueue captureQueue = new("CommunityToolkit.Maui.Camera.FrameCapture");
	readonly DispatchQueue analysisQueue = new("CommunityToolkit.Maui.Camera.FrameAnalysis");
	readonly VideoDataOutputDelegate outputDelegate;
	readonly FrameAnalysisCameraScenario processor;

	public FrameAnalysisAdapter(FrameAnalysisCameraScenario processor, CameraScenarioFailureReporter failureReporter, Func<int, int> getHorizonLevelAngle)
	{
		this.processor = processor;
		var requested = processor.FrameFormat;
		if (requested is not (CameraFrameFormat.Gray8 or CameraFrameFormat.Bgra8888))
		{
			throw new ArgumentOutOfRangeException(nameof(processor), requested, $"Camera analysis does not support {requested}.");
		}

		output = new AVCaptureVideoDataOutput
		{
			AlwaysDiscardsLateVideoFrames = true
		};
		var pixelFormat = requested switch
		{
			CameraFrameFormat.Gray8 => GetGrayscalePixelFormat(output),
			CameraFrameFormat.Bgra8888 => CVPixelFormatType.CV32BGRA,
			_ => throw new ArgumentOutOfRangeException(nameof(processor), requested, $"Camera analysis does not support {requested}.")
		};
		var isVideoRangeLuma = pixelFormat is CVPixelFormatType.CV420YpCbCr8BiPlanarVideoRange;
		outputDelegate = new VideoDataOutputDelegate(processor, failureReporter, getHorizonLevelAngle, requested, pixelFormat, isVideoRangeLuma, analysisQueue);
		using var format = NSNumber.FromUInt32((uint)pixelFormat);
		using var settings = new NSDictionary(CVPixelBuffer.PixelFormatTypeKey, format);
		output.WeakVideoSettings = settings;
	}

	// Full range gives 0-255 brightness without a copy. Without it, the delegate expands the video range (16-235) while copying
	static CVPixelFormatType GetGrayscalePixelFormat(AVCaptureVideoDataOutput output) =>
		output.AvailableVideoCVPixelFormatTypes?.Contains(CVPixelFormatType.CV420YpCbCr8BiPlanarFullRange) is true
			? CVPixelFormatType.CV420YpCbCr8BiPlanarFullRange
			: CVPixelFormatType.CV420YpCbCr8BiPlanarVideoRange;

	protected override AVCaptureOutput CreateCaptureOutput(PlatformCameraSession session) => output;

	protected override void OnAttached()
	{
		outputDelegate.ConnectionAngle = CameraManager.PinConnectionUnmirroredAndGetItsAngle(output);
		processor.AttachToSession();
		output.SetSampleBufferDelegate(outputDelegate, captureQueue);
	}

	protected override void OnDetached()
	{
		Dispose();
		processor.DetachFromSession();
	}

	public void Dispose()
	{
		outputDelegate.Stop();
		output.SetSampleBufferDelegate(null, null);
		output.Dispose();
		captureQueue.Dispose();
		analysisQueue.Dispose();
	}

	// The angle that the frames of this output are turned to, which a preview effect needs to turn them to the viewfinder
	public int ConnectionAngle => outputDelegate.ConnectionAngle;

	// Shares the frames of this output with the preview effect, so that the session needs no second video data output
	public void StartSendingPreviewFrames(PreviewFrameReceiver receiver) => outputDelegate.PreviewFrameReceiver = receiver;

	public void StopSendingPreviewFrames() => outputDelegate.PreviewFrameReceiver = null;

	sealed class VideoDataOutputDelegate(
		FrameAnalysisCameraScenario processor,
		CameraScenarioFailureReporter failureReporter,
		Func<int, int> getHorizonLevelAngle,
		CameraFrameFormat format,
		CVPixelFormatType pixelFormat,
		bool isVideoRangeLuma,
		DispatchQueue analysisQueue) : AVCaptureVideoDataOutputSampleBufferDelegate
	{
		// Grown to the largest luma plane, then reused. Analysis queue only
		byte[] expandedLuma = [];

		volatile bool stopped;
		volatile PreviewFrameReceiver? previewFrameReceiver;

		// Set while a frame waits for the analysis queue or is analyzed: frames that arrive meanwhile are skipped
		int isAnalysisQueued;

		// Decided at the first frame and kept, so that timestamps of one session never mix two clocks. Analysis queue only
		bool? isCaptureTimeAvailable;

		public PreviewFrameReceiver? PreviewFrameReceiver
		{
			set => previewFrameReceiver = value;
		}

		// Written on the main thread before the delegate is set, so the analysis queue sees it
		public int ConnectionAngle { get; set; }

		public void Stop() => stopped = true;

		// Capture queue. A slow analysis must not block it: AVFoundation would drop frames and a preview effect would stutter at the analysis rate
		public override void DidOutputSampleBuffer(AVCaptureOutput captureOutput, CMSampleBuffer sampleBuffer, AVCaptureConnection connection)
		{
			using (sampleBuffer)
			{
				var receivedTimestamp = Stopwatch.GetTimestamp();
				if (stopped)
				{
					return;
				}

				CVPixelBuffer? image = null;
				try
				{
					image = sampleBuffer.GetImageBuffer() as CVPixelBuffer;
					if (image is null)
					{
						return;
					}

					// Before the format check, so that the preview works also when analysis can't read the format
					previewFrameReceiver?.ReceiveFrame(image);

					if (Interlocked.Exchange(ref isAnalysisQueued, 1) is not 0)
					{
						image.Dispose();
						return;
					}

					var presentationTime = sampleBuffer.PresentationTimeStamp;
					var queuedImage = image;
					image = null;
					analysisQueue.DispatchAsync(() => AnalyzeFrame(queuedImage, presentationTime, receivedTimestamp));
				}
				catch (Exception exception)
				{
					image?.Dispose();
					ReportFailure(exception);
				}
			}
		}

		// Analysis queue
		unsafe void AnalyzeFrame(CVPixelBuffer image, CMTime presentationTime, long receivedTimestamp)
		{
			try
			{
				if (stopped)
				{
					return;
				}

				var actualFormat = image.PixelFormatType;
				if (actualFormat != pixelFormat)
				{
					ReportFailure(new CameraException($"Camera delivered {actualFormat} instead of {pixelFormat}."));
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
						if (isVideoRangeLuma)
						{
							pixels = ExpandLumaToFullRange(pixels, height, stride, rowBytes);
							stride = rowBytes;
						}

						var frame = new CameraFrame(pixels, width, height, format, stride)
						{
							Rotation = CameraFrame.GetFrameRotation(getHorizonLevelAngle(ConnectionAngle), ConnectionAngle),
							Timestamp = GetTimestamp(presentationTime, receivedTimestamp)
						};
						processor.ProcessFrame(frame, failureReporter);
					}
				}
				finally
				{
					image.Unlock(CVPixelBufferLock.ReadOnly);
				}
			}
			catch (Exception exception)
			{
				ReportFailure(exception);
			}
			finally
			{
				image.Dispose();
				Volatile.Write(ref isAnalysisQueued, 0);
			}
		}

		// The camera's buffer is read-only and shared, so the expanded luma goes into the toolkit's own buffer
		ReadOnlySpan<byte> ExpandLumaToFullRange(ReadOnlySpan<byte> source, int height, int stride, int rowBytes)
		{
			var length = checked(height * rowBytes);
			if (expandedLuma.Length < length)
			{
				expandedLuma = new byte[length];
			}

			var destination = expandedLuma.AsSpan(0, length);
			for (var row = 0; row < height; row++)
			{
				source.Slice(row * stride, rowBytes).CopyTo(destination.Slice(row * rowBytes, rowBytes));
			}

			VideoRangeLuma.ExpandToFullRange(destination);
			return destination;
		}

		TimeSpan GetTimestamp(CMTime presentationTime, long receivedTimestamp)
		{
			isCaptureTimeAvailable ??= !presentationTime.IsInvalid && !presentationTime.IsIndefinite && presentationTime.TimeScale > 0;
			return isCaptureTimeAvailable is true
				? CameraFrame.ConvertMediaTimeToTimestamp(presentationTime.Value, presentationTime.TimeScale)
				: Stopwatch.GetElapsedTime(0, receivedTimestamp);
		}

		// A frame that was still being read when the session ended can fail on released objects: that is no failure of the scenario
		void ReportFailure(Exception exception)
		{
			if (stopped)
			{
				Trace.TraceWarning($"A camera frame failed after the camera session ended: {exception}");
				return;
			}

			failureReporter.ReportFrameFailure(exception);
		}
	}
}