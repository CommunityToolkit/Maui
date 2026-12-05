using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.MediaProperties;

namespace CommunityToolkit.Maui.Core;

sealed class FrameAnalysisAdapter(FrameAnalysisCameraScenario processor, MediaFrameReader reader, CameraFrameFormat format) : IDisposable
{
	// IMemoryBufferByteAccess is a native IUnknown interface on the bitmap memory reference.
	static readonly Guid memoryBufferByteAccess = new("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D");

	byte[] grayscale = [];
	bool reportedFormatMismatch;
	int processing;
	int stopped;

	public static async Task<FrameAnalysisAdapter> StartAsync(MediaCapture capture, MediaFrameSource source, FrameAnalysisCameraScenario processor, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		var format = processor.PreferredFormat;
		if (format is not (CameraFrameFormat.Gray8 or CameraFrameFormat.Bgra8888))
		{
			throw new NotSupportedException($"Camera analysis does not support {format}.");
		}

		// WinRT may complete creation even when the session has stopped. Take ownership before checking cancellation.
		var subtype = source.CurrentFormat?.Subtype;
		var matchesSource = subtype == MediaEncodingSubtypes.Bgra8
			|| (format is CameraFrameFormat.Gray8 && subtype == MediaEncodingSubtypes.Nv12);
		// Asking for an output subtype makes MediaFrameReader copy frames, including when the subtype matches.
		var reader = matchesSource
			? await capture.CreateFrameReaderAsync(source)
			: await capture.CreateFrameReaderAsync(source, MediaEncodingSubtypes.Bgra8);
		var analysis = new FrameAnalysisAdapter(processor, reader, format);
		try
		{
			token.ThrowIfCancellationRequested();
			reader.AcquisitionMode = MediaFrameReaderAcquisitionMode.Realtime;
			reader.FrameArrived += analysis.OnFrameArrived;
			var status = await reader.StartAsync();
			token.ThrowIfCancellationRequested();
			if (status is not MediaFrameReaderStartStatus.Success)
			{
				throw new CameraException($"The frame reader could not start ({status}).");
			}

			return analysis;
		}
		catch
		{
			analysis.Dispose();
			throw;
		}
	}

	public void Dispose()
	{
		if (Interlocked.Exchange(ref stopped, 1) == 0)
		{
			reader.FrameArrived -= OnFrameArrived;
			reader.Dispose();
		}
	}

	unsafe void OnFrameArrived(MediaFrameReader sender, MediaFrameArrivedEventArgs args)
	{
		var timestamp = Stopwatch.GetTimestamp();
		if (Volatile.Read(ref stopped) != 0 || Interlocked.Exchange(ref processing, 1) != 0)
		{
			return;
		}

		try
		{
			using var frame = sender.TryAcquireLatestFrame();
			using var bitmap = frame?.VideoMediaFrame?.SoftwareBitmap;
			if (bitmap is null)
			{
				return;
			}

			var pixelFormat = bitmap.BitmapPixelFormat;
			var sourceFormat = pixelFormat switch
			{
				BitmapPixelFormat.Bgra8 => CameraFrameFormat.Bgra8888,
				BitmapPixelFormat.Nv12 or BitmapPixelFormat.Gray8 when format is CameraFrameFormat.Gray8 => CameraFrameFormat.Gray8,
				_ => CameraFrameFormat.Unknown
			};
			if (sourceFormat is CameraFrameFormat.Unknown)
			{
				if (!reportedFormatMismatch)
				{
					reportedFormatMismatch = true;
					Trace.TraceWarning($"Camera delivered {pixelFormat}, which cannot be used for {format} analysis.");
				}

				return;
			}

			using var locked = bitmap.LockBuffer(BitmapBufferAccessMode.Read);
			using var reference = locked.CreateReference();
			var plane = locked.GetPlaneDescription(0);
			var width = bitmap.PixelWidth;
			var height = bitmap.PixelHeight;
			var rowBytes = checked(width * CameraFrame.GetBytesPerPixel(sourceFormat));
			if (width <= 0 || height <= 0 || plane.StartIndex < 0 || plane.Stride < rowBytes)
			{
				return;
			}

			var length = checked((height - 1) * plane.Stride + rowBytes);
			var iid = memoryBufferByteAccess;
			var native = ((WinRT.IWinRTObject)reference).NativeObject;
			Marshal.ThrowExceptionForHR(Marshal.QueryInterface(native.ThisPtr, ref iid, out var access));
			try
			{
				// The first three slots are IUnknown. Calling the ABI directly avoids runtime COM marshalling.
				var getBuffer = (delegate* unmanaged[Stdcall]<nint, byte**, uint*, int>)(*(nint**)access)[3];
				byte* address;
				uint capacity;
				Marshal.ThrowExceptionForHR(getBuffer(access, &address, &capacity));
				if (address == null || (long)plane.StartIndex + length > capacity || Volatile.Read(ref stopped) != 0)
				{
					return;
				}

				var pixels = new ReadOnlySpan<byte>(address + plane.StartIndex, length);
				var source = new CameraFrame(pixels, width, height, null, timestamp, sourceFormat, plane.Stride);
				if (format == sourceFormat)
				{
					processor.ProcessFrame(source);
					return;
				}

				var grayLength = checked(width * height);
				if (grayscale.Length < grayLength)
				{
					grayscale = new byte[grayLength];
				}

				var grayPixels = grayscale.AsSpan(0, grayLength);
				source.CopyPixelsTo(grayPixels, CameraFrameFormat.Gray8);
				processor.ProcessFrame(new CameraFrame(grayPixels, width, height, null, timestamp, CameraFrameFormat.Gray8, width));
			}
			finally
			{
				Marshal.Release(access);
			}
		}
		catch (Exception exception)
		{
			if (Volatile.Read(ref stopped) == 0)
			{
				Trace.TraceError($"Unable to read a camera frame: {exception}");
			}
		}
		finally
		{
			Volatile.Write(ref processing, 0);
		}
	}
}
