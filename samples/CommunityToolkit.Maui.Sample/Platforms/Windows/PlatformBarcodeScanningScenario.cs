using System.Windows.Input;
using System.Diagnostics;
using CommunityToolkit.Maui.Core;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.MediaProperties;
using Windows.Storage.Streams;
using WindowsBuffer = global::Windows.Storage.Streams.Buffer;
using ZXing;

namespace CommunityToolkit.Maui.Sample;

public partial class PlatformBarcodeScanningScenario
{
	/// <inheritdoc/>
	protected override MediaCaptureMemoryPreference MemoryPreference => MediaCaptureMemoryPreference.Cpu;

	/// <inheritdoc/>
	protected override async Task<IDisposable?> AttachToMediaCapture(PlatformCameraSession session, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		var mediaCapture = session.MediaCapture;
		var source = session.PreviewFrameSource ?? mediaCapture.FrameSources.Values.FirstOrDefault(s => s.Info.SourceKind is MediaFrameSourceKind.Color);
		if (source is null)
		{
			return null;
		}

		var startTask = CreateAndStartReaderAsync(mediaCapture, source, token);
		MediaFrameReader reader;
		try
		{
			reader = await startTask.WaitAsync(token);
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
			// The sample can't reach the library's internal SafeFireAndForget. This continuation handles every fault, so the task it returns can't fault.
			_ = DisposeLateReaderAsync(startTask).ContinueWith(
				static task => Trace.TraceWarning($"Unable to release a canceled barcode reader: {task.Exception}"),
				CancellationToken.None,
				TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
				TaskScheduler.Default);
			throw;
		}

		try
		{
			token.ThrowIfCancellationRequested();
			var scanner = new BarcodeFrameReader(reader, this);
			scanner.Subscribe();
			return scanner;
		}
		catch
		{
			reader.Dispose();
			throw;
		}
	}

	static async Task<MediaFrameReader> CreateAndStartReaderAsync(MediaCapture capture, MediaFrameSource source, CancellationToken token)
	{
		var reader = await capture.CreateFrameReaderAsync(source, MediaEncodingSubtypes.Bgra8);
		try
		{
			token.ThrowIfCancellationRequested();
			reader.AcquisitionMode = MediaFrameReaderAcquisitionMode.Realtime;
			var status = await reader.StartAsync();
			if (status is not MediaFrameReaderStartStatus.Success)
			{
				throw new InvalidOperationException($"Unable to start the barcode reader ({status}).");
			}

			return reader;
		}
		catch
		{
			reader.Dispose();
			throw;
		}
	}

	static async Task DisposeLateReaderAsync(Task<MediaFrameReader> startTask)
	{
		try
		{
			using var reader = await startTask.ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// Cancellation between creation and startup already disposed the reader.
		}
		catch (Exception exception)
		{
			Trace.TraceWarning($"Barcode reader startup ended after cancellation: {exception}");
		}
	}

	sealed partial class BarcodeFrameReader(MediaFrameReader reader, PlatformBarcodeScanningScenario scenario) : IDisposable
	{
		readonly BarcodeReaderGeneric barcodeReader = new()
		{
			Options = new ZXing.Common.DecodingOptions
			{
				PossibleFormats = [BarcodeFormat.QR_CODE, BarcodeFormat.CODE_128, BarcodeFormat.EAN_13, BarcodeFormat.EAN_8],
				TryHarder = true
			}
		};

		byte[] pixels = [];
		WindowsBuffer? buffer;

		int processing;
		int stopped;

		public void Subscribe() => reader.FrameArrived += OnFrameArrived;

		public void Dispose()
		{
			if (Interlocked.Exchange(ref stopped, 1) == 0)
			{
				reader.FrameArrived -= OnFrameArrived;
				reader.Dispose();
			}
		}

		void OnFrameArrived(MediaFrameReader sender, MediaFrameArrivedEventArgs args)
		{
			if (Volatile.Read(ref stopped) != 0 || Interlocked.Exchange(ref processing, 1) != 0)
			{
				return;
			}

			try
			{
				using var frame = sender.TryAcquireLatestFrame();
				using var bitmap = frame?.VideoMediaFrame?.SoftwareBitmap;
				if (bitmap is null || bitmap.BitmapPixelFormat is not BitmapPixelFormat.Bgra8)
				{
					return;
				}

				var pixelLength = checked(bitmap.PixelWidth * bitmap.PixelHeight * 4);
				if (buffer is null || pixels.Length != pixelLength)
				{
					pixels = new byte[pixelLength];
					buffer = new WindowsBuffer((uint)pixelLength) { Length = (uint)pixelLength };
				}

				bitmap.CopyToBuffer(buffer);
				using var dataReader = DataReader.FromBuffer(buffer);
				dataReader.ReadBytes(pixels);
				var luminance = new RGBLuminanceSource(pixels, bitmap.PixelWidth, bitmap.PixelHeight, RGBLuminanceSource.BitmapFormat.BGRA32);
				var code = barcodeReader.Decode(luminance)?.Text;
				if (code is not null)
				{
					MainThread.BeginInvokeOnMainThread(() =>
					{
						if (Volatile.Read(ref stopped) == 0 && scenario.Command is ICommand command && command.CanExecute(code))
						{
							command.Execute(code);
						}
					});
				}
			}
			catch (Exception exception)
			{
				Trace.TraceError($"Barcode processing failed: {exception}");
			}
			finally
			{
				Volatile.Write(ref processing, 0);
			}
		}
	}
}