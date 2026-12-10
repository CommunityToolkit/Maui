using System.Diagnostics;
using AndroidX.Camera.Core;

namespace CommunityToolkit.Maui.Core;

sealed class FrameAnalysisAdapter(FrameAnalysisCameraScenario processor, CameraScenarioFailureReporter failureReporter) : PlatformCameraScenario
{
	ImageAnalysis? analysis;
	// A delegate instead of the analyzer itself: the adapter would own a disposable field (CA1001), and the analyzer is released by the garbage collector as before
	Action? stopAnalyzer;

	protected override UseCase CreateUseCase(PlatformCameraSession session)
	{
		var builder = new ImageAnalysis.Builder();
		builder.SetBackpressureStrategy(ImageAnalysis.StrategyKeepOnlyLatest);
		var format = processor.FrameFormat;
		builder.SetOutputImageFormat(format switch
		{
			CameraFrameFormat.Gray8 => ImageAnalysis.OutputImageFormatYuv420888,
			CameraFrameFormat.Bgra8888 => ImageAnalysis.OutputImageFormatRgba8888,
			_ => throw new NotSupportedException($"Camera analysis does not support {format}.")
		});

		analysis = builder.Build() ?? throw new CameraException("CameraX could not create image analysis.");
		var frameAnalyzer = new FrameAnalyzer(processor, format, failureReporter);
		stopAnalyzer = frameAnalyzer.Stop;
		analysis.SetAnalyzer(session.AnalysisExecutor, frameAnalyzer);
		return analysis;
	}

	protected override void OnAttached() => processor.AttachToSession();

	protected override void OnDetached()
	{
		stopAnalyzer?.Invoke();
		stopAnalyzer = null;
		analysis?.ClearAnalyzer();
		analysis?.Dispose();
		analysis = null;
		processor.DetachFromSession();
	}

	sealed class FrameAnalyzer(FrameAnalysisCameraScenario processor, CameraFrameFormat format, CameraScenarioFailureReporter failureReporter) : Java.Lang.Object, ImageAnalysis.IAnalyzer
	{
		byte[] bufferCopy = [];
		byte[] bgra = [];
		volatile bool stopped;
		// Decided at the first frame and kept for the session, so that timestamps never decrease
		bool? hasCaptureTime;

		public void Stop() => stopped = true;

		public unsafe void Analyze(IImageProxy? image)
		{
			if (image is null)
			{
				return;
			}

			IImageProxyPlaneProxy[]? planes = null;
			try
			{
				var receivedTimestamp = Stopwatch.GetTimestamp();
				if (stopped || (planes = image.GetPlanes()) is not { Length: > 0 })
				{
					return;
				}

				using var buffer = planes[0].Buffer;
				if (buffer is null)
				{
					return;
				}

				var width = image.Width;
				var height = image.Height;
				var rowBytes = checked(width * CameraFrame.GetBytesPerPixel(format));
				var stride = planes[0].RowStride;
				if (width <= 0 || height <= 0 || stride < rowBytes)
				{
					return;
				}

				var length = checked((height - 1) * stride + rowBytes);
				if (buffer.Remaining() < length)
				{
					return;
				}

				var address = buffer.GetDirectBufferAddress();
				ReadOnlySpan<byte> pixels;
				if (address != 0)
				{
					pixels = new ReadOnlySpan<byte>((void*)(address + buffer.Position()), length);
				}
				else
				{
					if (bufferCopy.Length < length)
					{
						bufferCopy = new byte[length];
					}

					buffer.Get(bufferCopy, 0, length);
					pixels = bufferCopy.AsSpan(0, length);
				}

				if (format is CameraFrameFormat.Bgra8888)
				{
					var packedLength = checked(rowBytes * height);
					if (bgra.Length < packedLength)
					{
						bgra = new byte[packedLength];
					}

					// CameraX delivers RGBA in increasing byte order. Write BGRA directly to the reusable output.
					for (var row = 0; row < height; row++)
					{
						var source = pixels.Slice(row * stride, rowBytes);
						var destination = bgra.AsSpan(row * rowBytes, rowBytes);
						for (var offset = 0; offset < rowBytes; offset += 4)
						{
							destination[offset] = source[offset + 2];
							destination[offset + 1] = source[offset + 1];
							destination[offset + 2] = source[offset];
							destination[offset + 3] = source[offset + 3];
						}
					}

					pixels = bgra.AsSpan(0, packedLength);
					stride = rowBytes;
				}

				if (!stopped)
				{
					using var imageInfo = image.ImageInfo;
					hasCaptureTime ??= imageInfo?.Timestamp > 0;
					var timestamp = hasCaptureTime is true && imageInfo is not null
						? CameraFrame.ConvertNanosecondsToTimestamp(imageInfo.Timestamp)
						: Stopwatch.GetElapsedTime(0, receivedTimestamp);
					var rotation = imageInfo is not null
						? CameraFrame.ToFrameRotation(imageInfo.RotationDegrees)
						: CameraFrameRotation.None;
					processor.ProcessFrame(new CameraFrame(pixels, width, height, format, stride) { Rotation = rotation, Timestamp = timestamp }, failureReporter);
				}
			}
			catch (System.Exception exception)
			{
				if (stopped)
				{
					Trace.TraceWarning($"Unable to read a camera frame after the scenario detached: {exception}");
				}
				else
				{
					failureReporter.ReportFrameFailure(exception);
				}
			}
			finally
			{
				try
				{
					if (planes is not null)
					{
						foreach (var plane in planes)
						{
							plane.Dispose();
						}
					}
				}
				finally
				{
					// Close returns the frame to CameraX; Dispose releases this frame's JNI reference now instead of at the next GC
					try
					{
						image.Close();
					}
					finally
					{
						image.Dispose();
					}
				}
			}
		}
	}
}