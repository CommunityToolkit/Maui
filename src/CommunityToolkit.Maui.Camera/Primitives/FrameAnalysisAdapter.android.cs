using System.Diagnostics;
using AndroidX.Camera.Core;
using AndroidX.Camera.Core.ResolutionSelector;
using Java.Util.Concurrent;

namespace CommunityToolkit.Maui.Core;

sealed class FrameAnalysisAdapter(FrameAnalysisCameraScenario processor) : PlatformCameraScenario
{
	ImageAnalysis? analysis;
	FrameAnalyzer? analyzer;
	bool hasAttachedProcessor;

	public override UseCase UseCase => analysis ?? throw new InvalidOperationException("Analysis is not attached.");

	public override void OnAttached(IExecutorService executor, ResolutionSelector? resolutionSelector)
	{
		var builder = new ImageAnalysis.Builder();
		builder.SetBackpressureStrategy(ImageAnalysis.StrategyKeepOnlyLatest);
		var format = processor.PreferredFormat;
		builder.SetOutputImageFormat(format switch
		{
			CameraFrameFormat.Gray8 => ImageAnalysis.OutputImageFormatYuv420888,
			CameraFrameFormat.Bgra8888 => ImageAnalysis.OutputImageFormatRgba8888,
			_ => throw new NotSupportedException($"Camera analysis does not support {format}.")
		});

		analysis = builder.Build() ?? throw new CameraException("CameraX could not create image analysis.");
		analyzer = new FrameAnalyzer(processor, format);
		hasAttachedProcessor = true;
		processor.OnAttached();
		analysis.SetAnalyzer(executor, analyzer);
	}

	public override void OnDetached()
	{
		analyzer?.Stop();
		analyzer = null;
		analysis?.ClearAnalyzer();
		analysis?.Dispose();
		analysis = null;
		if (hasAttachedProcessor)
		{
			hasAttachedProcessor = false;
			processor.OnDetached();
		}
	}

	sealed class FrameAnalyzer(FrameAnalysisCameraScenario processor, CameraFrameFormat format) : Java.Lang.Object, ImageAnalysis.IAnalyzer
	{
		byte[] bufferCopy = [];
		byte[] bgra = [];
		volatile bool stopped;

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
				var timestamp = Stopwatch.GetTimestamp();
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
					processor.ProcessFrame(new CameraFrame(pixels, width, height, imageInfo?.RotationDegrees, timestamp, format, stride));
				}
			}
			catch (System.Exception exception)
			{
				Trace.TraceError($"Unable to read a camera frame: {exception}");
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
					image.Close();
				}
			}
		}
	}
}
