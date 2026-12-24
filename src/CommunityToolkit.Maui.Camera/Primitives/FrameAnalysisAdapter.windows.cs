using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.MediaProperties;

namespace CommunityToolkit.Maui.Core;

sealed partial class FrameAnalysisAdapter(FrameAnalysisCameraScenario processor, CameraScenarioFailureReporter failureReporter, MediaFrameReader reader, CameraFrameFormat format) : IDisposable
{
	// MF_MT_VIDEO_NOMINAL_RANGE: 1 is 0-255, 2 is 16-235
	static readonly Guid nominalRangeKey = new("C21B8EE5-B956-4071-8DAF-325EDF5CAB11");
	const uint fullNominalRange = 1;

	// IMemoryBufferByteAccess is a native IUnknown interface on the bitmap memory reference.
	static readonly Guid memoryBufferByteAccess = new("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D");

	byte[] grayscale = [];
	// Decided at the first frame and kept for the session, so timestamps never decrease
	bool? hasCaptureTime;
	TimeSpan lastTimestamp;
	int processing;
	int stopped;
	FrameReceiver? receiveFrame;
	Func<bool>? hasStopped;

	public static async Task<FrameAnalysisAdapter> StartAsync(MediaCapture capture, MediaFrameSource source, FrameAnalysisCameraScenario processor, CameraScenarioFailureReporter failureReporter, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		var format = processor.FrameFormat;
		if (format is not (CameraFrameFormat.Gray8 or CameraFrameFormat.Bgra8888))
		{
			throw new NotSupportedException($"Camera analysis does not support {format}.");
		}

		var subtype = source.CurrentFormat?.Subtype;
		var matchesSource = subtype == MediaEncodingSubtypes.Bgra8
			|| (format is CameraFrameFormat.Gray8 && subtype == MediaEncodingSubtypes.Nv12);
		// Asking for an output subtype makes MediaFrameReader copy frames, including when the subtype matches.
		var creationTask = (matchesSource
			? capture.CreateFrameReaderAsync(source)
			: capture.CreateFrameReaderAsync(source, MediaEncodingSubtypes.Bgra8)).AsTask();
		MediaFrameReader reader;
		try
		{
			reader = await creationTask.WaitAsync(token);
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
			// Native creation can still return a reader after a canceled wait.
			DisposeLateReaderAsync(creationTask).SafeFireAndForget(ReportUnreleasedReader);
			throw;
		}

		var analysis = new FrameAnalysisAdapter(processor, failureReporter, reader, format);
		Task<MediaFrameReaderStartStatus>? startTask = null;
		try
		{
			token.ThrowIfCancellationRequested();
			reader.AcquisitionMode = MediaFrameReaderAcquisitionMode.Realtime;
			reader.FrameArrived += analysis.OnFrameArrived;
			startTask = reader.StartAsync().AsTask();
			var status = await startTask.WaitAsync(token);
			token.ThrowIfCancellationRequested();
			if (status is not MediaFrameReaderStartStatus.Success)
			{
				throw new CameraException($"The frame reader could not start ({status}).");
			}

			return analysis;
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested && startTask is not null)
		{
			// Closing the reader can wait for native startup. Leave that cleanup to a continuation.
			analysis.DisposeAfterStartupAsync(startTask).SafeFireAndForget(ReportUnreleasedReader);
			throw;
		}
		catch
		{
			analysis.Dispose();
			throw;
		}
	}

	static void ReportUnreleasedReader(Exception exception) => Trace.TraceWarning($"Unable to release a canceled camera frame reader: {exception}");

	static async Task DisposeLateReaderAsync(Task<MediaFrameReader> creationTask)
	{
		using var reader = await creationTask.ConfigureAwait(false);
	}

	public void Dispose()
	{
		if (TryStopFrameDelivery())
		{
			reader.Dispose();
		}
	}

	async Task DisposeAfterStartupAsync(Task<MediaFrameReaderStartStatus> startTask)
	{
		if (TryStopFrameDelivery())
		{
			using (reader)
			{
				await startTask.ConfigureAwait(false);
			}
		}
	}

	bool TryStopFrameDelivery()
	{
		if (Interlocked.Exchange(ref stopped, 1) != 0)
		{
			return false;
		}

		reader.FrameArrived -= OnFrameArrived;
		return true;
	}

	void OnFrameArrived(MediaFrameReader sender, MediaFrameArrivedEventArgs args)
	{
		var receivedTimestamp = Stopwatch.GetTimestamp();
		if (Volatile.Read(ref stopped) != 0 || Interlocked.Exchange(ref processing, 1) != 0)
		{
			return;
		}

		try
		{
			using var frame = sender.TryAcquireLatestFrame();
			using var receivedBitmap = frame?.VideoMediaFrame?.SoftwareBitmap;
			if (frame is null || receivedBitmap is null)
			{
				return;
			}

			var frameTimestamp = GetFrameTimestamp(frame.SystemRelativeTime, receivedTimestamp);

			// A recording switches the shared source to its largest format, and a reader created without an output subtype passes that format through.
			using var convertedBitmap = ConvertToBgra8IfUnreadable(receivedBitmap, format);
			var bitmap = convertedBitmap ?? receivedBitmap;

			var pixelFormat = bitmap.BitmapPixelFormat;
			var sourceFormat = GetSourceFormat(pixelFormat, format);
			if (sourceFormat is CameraFrameFormat.Unknown)
			{
				ReportFrameFailure(new CameraException($"Camera delivered {pixelFormat}, which cannot be used for {format} analysis."));
				return;
			}

			// Only NV12 can be video range, so BGRA frames skip the per-frame WinRT property reads
			var isVideoRange = pixelFormat is BitmapPixelFormat.Nv12 && IsVideoRangeLuma(pixelFormat, GetNominalRange(frame));
			TryDeliverFrame(bitmap, sourceFormat, format, frameTimestamp, isVideoRange, ref grayscale, receiveFrame ??= ReceiveFrame, hasStopped ??= HasStopped);
		}
		catch (Exception exception)
		{
			ReportFrameFailure(exception);
		}
		finally
		{
			Volatile.Write(ref processing, 0);
		}
	}

	void ReceiveFrame(CameraFrame frame) => processor.ProcessFrame(frame, failureReporter);

	bool HasStopped() => Volatile.Read(ref stopped) != 0;

	internal delegate void FrameReceiver(CameraFrame frame);

	internal static unsafe bool TryDeliverFrame(SoftwareBitmap bitmap, CameraFrameFormat sourceFormat, CameraFrameFormat analysisFormat, TimeSpan timestamp, bool isVideoRange, ref byte[] grayscale, FrameReceiver receiveFrame, Func<bool> hasStopped)
	{
		using var locked = bitmap.LockBuffer(BitmapBufferAccessMode.Read);
		using var reference = locked.CreateReference();
		var plane = locked.GetPlaneDescription(0);
		var width = bitmap.PixelWidth;
		var height = bitmap.PixelHeight;
		var rowBytes = checked(width * CameraFrame.GetBytesPerPixel(sourceFormat));
		if (width <= 0 || height <= 0 || plane.StartIndex < 0 || plane.Stride < rowBytes)
		{
			return false;
		}

		var length = checked((height - 1) * plane.Stride + rowBytes);
		var native = ((WinRT.IWinRTObject)reference).NativeObject;
		Marshal.ThrowExceptionForHR(Marshal.QueryInterface(native.ThisPtr, in memoryBufferByteAccess, out var access));
		try
		{
			// The first three slots are IUnknown. Calling the ABI directly avoids runtime COM marshalling.
			var getBuffer = (delegate* unmanaged[Stdcall]<nint, byte**, uint*, int>)(*(nint**)access)[3];
			byte* address;
			uint capacity;
			Marshal.ThrowExceptionForHR(getBuffer(access, &address, &capacity));
			if (address == null || (long)plane.StartIndex + length > capacity || hasStopped())
			{
				return false;
			}

			var pixels = new ReadOnlySpan<byte>(address + plane.StartIndex, length);
			var source = new CameraFrame(pixels, width, height, sourceFormat, plane.Stride) { Rotation = CameraFrameRotation.None, Timestamp = timestamp };
			if (isVideoRange && sourceFormat is CameraFrameFormat.Gray8)
			{
				var lumaLength = checked(width * height);
				if (grayscale.Length < lumaLength)
				{
					grayscale = new byte[lumaLength];
				}

				var lumaPixels = grayscale.AsSpan(0, lumaLength);
				source.CopyPixelsTo(lumaPixels, CameraFrameFormat.Gray8);
				VideoRangeLuma.ExpandToFullRange(lumaPixels);
				receiveFrame(new CameraFrame(lumaPixels, width, height, CameraFrameFormat.Gray8, width) { Rotation = CameraFrameRotation.None, Timestamp = timestamp });
				return true;
			}

			if (analysisFormat == sourceFormat)
			{
				receiveFrame(source);
				return true;
			}

			var grayLength = checked(width * height);
			if (grayscale.Length < grayLength)
			{
				grayscale = new byte[grayLength];
			}

			var grayPixels = grayscale.AsSpan(0, grayLength);
			source.CopyPixelsTo(grayPixels, CameraFrameFormat.Gray8);
			receiveFrame(new CameraFrame(grayPixels, width, height, CameraFrameFormat.Gray8, width) { Rotation = CameraFrameRotation.None, Timestamp = timestamp });
			return true;
		}
		finally
		{
			Marshal.Release(access);
		}
	}

	internal static SoftwareBitmap? ConvertToBgra8IfUnreadable(SoftwareBitmap bitmap, CameraFrameFormat analysisFormat)
		=> IsReadable(bitmap.BitmapPixelFormat, analysisFormat)
			? null
			: SoftwareBitmap.Convert(bitmap, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);

	// Media Foundation treats YUV without a reported range as 16-235. Only NV12 luma is expanded: Gray8 bitmaps and frames converted from color are already 0-255
	internal static bool IsVideoRangeLuma(BitmapPixelFormat pixelFormat, uint? nominalRange) =>
		pixelFormat is BitmapPixelFormat.Nv12 && nominalRange is not fullNominalRange;

	static uint? GetNominalRange(MediaFrameReference frame)
	{
		var properties = frame.VideoMediaFrame?.VideoFormat?.MediaFrameFormat?.Properties;
		return properties is not null && properties.TryGetValue(nominalRangeKey, out var value) && value is uint range ? range : null;
	}

	internal static CameraFrameFormat GetSourceFormat(BitmapPixelFormat pixelFormat, CameraFrameFormat analysisFormat) => pixelFormat switch
	{
		BitmapPixelFormat.Bgra8 => CameraFrameFormat.Bgra8888,
		BitmapPixelFormat.Nv12 or BitmapPixelFormat.Gray8 when analysisFormat is CameraFrameFormat.Gray8 => CameraFrameFormat.Gray8,
		_ => CameraFrameFormat.Unknown
	};

	static bool IsReadable(BitmapPixelFormat pixelFormat, CameraFrameFormat analysisFormat) => pixelFormat switch
	{
		BitmapPixelFormat.Bgra8 => true,
		BitmapPixelFormat.Nv12 or BitmapPixelFormat.Gray8 => analysisFormat is CameraFrameFormat.Gray8,
		_ => false
	};

	// A frame that was still being read when the session ended must not reach ErrorOccurred
	void ReportFrameFailure(Exception exception)
	{
		if (Volatile.Read(ref stopped) == 0)
		{
			failureReporter.ReportFrameFailure(exception);
			return;
		}

		Trace.TraceWarning($"Unable to read a camera frame after the session ended: {exception}");
	}

	TimeSpan GetFrameTimestamp(TimeSpan? captureTime, long receivedTimestamp)
	{
		hasCaptureTime ??= captureTime is not null;
		lastTimestamp = hasCaptureTime is true
			? captureTime ?? lastTimestamp
			: Stopwatch.GetElapsedTime(0, receivedTimestamp);
		return lastTimestamp;
	}
}