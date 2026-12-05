using AndroidX.Camera.Core;
using AndroidX.Lifecycle;
using Object = Java.Lang.Object;

namespace CommunityToolkit.Maui.Core;

partial class CameraManager
{
	ImageAnalysis? bitmapAnalysis;
	BitmapAnalyzer? bitmapAnalyzer;

	private async partial ValueTask PlatformTakeBitmap(CancellationToken token)
	{
		if (!await bitmapCaptureSemaphoreSlim.WaitAsync(0, token))
		{
			throw new InvalidOperationException("BMP capture cannot start while another BMP capture or video recording startup is in progress.");
		}

		try
		{
			await CaptureBitmap(token);
		}
		finally
		{
			bitmapCaptureSemaphoreSlim.Release();
		}
	}

	async ValueTask CaptureBitmap(CancellationToken token)
	{
		using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token, stopCameraPreviewTokenSource.Token);
		var captureToken = lifetime.Token;
		await cameraPreviewSemaphoreSlim.WaitAsync(captureToken);
		BitmapAnalyzer analyzer;
		try
		{
			ObjectDisposedException.ThrowIf(isDisposed, this);
			var dispatcher = mauiContext.Services.GetRequiredService<IDispatcher>();
			await dispatcher.DispatchAsync(() =>
			{
				captureToken.ThrowIfCancellationRequested();
				ObjectDisposedException.ThrowIf(isDisposed, this);
				if (IsRecordingBound())
				{
					throw new InvalidOperationException("BMP capture cannot start while video recording is active on Android. Stop the recording before capturing BMP.");
				}
			});

			if (!isInitialized || cameraView.SelectedCamera is null || processCameraProvider is null || cameraExecutor is null)
			{
				cameraView.OnMediaCapturedFailed("Unable to capture an image because the camera is not initialized. Start the camera preview first.");
				return;
			}

			var selector = await EnableModes(cameraView.SelectedCamera, captureToken);
			await dispatcher.DispatchAsync(() =>
			{
				captureToken.ThrowIfCancellationRequested();
				ObjectDisposedException.ThrowIf(isDisposed, this);

				if (bitmapAnalysis is null)
				{
					using var builder = new ImageAnalysis.Builder();
					builder.SetOutputImageFormat(ImageAnalysis.OutputImageFormatRgba8888);
					builder.SetOutputImageRotationEnabled(true);
					builder.SetBackpressureStrategy(ImageAnalysis.StrategyKeepOnlyLatest);
					builder.SetResolutionSelector(resolutionSelector);
					bitmapAnalysis = builder.Build() ?? throw new CameraException("CameraX did not build the BMP analysis output.");
					bitmapAnalyzer = new BitmapAnalyzer();
					if (targetRotation is int rotation)
					{
						bitmapAnalysis.TargetRotation = rotation;
					}
				}

				if (!processCameraProvider.IsBound(bitmapAnalysis))
				{
					try
					{
						processCameraProvider.BindToLifecycle((ILifecycleOwner)context, selector, bitmapAnalysis);
					}
					catch
					{
						processCameraProvider.Unbind(bitmapAnalysis);
						ReleaseBitmapAnalysis();
						throw;
					}
				}

				bitmapAnalysis.SetAnalyzer(cameraExecutor, bitmapAnalyzer);
			});

			analyzer = bitmapAnalyzer ?? throw new InvalidOperationException("The BMP analyzer was not initialized.");
		}
		finally
		{
			cameraPreviewSemaphoreSlim.Release();
		}

		try
		{
			var image = await analyzer.CaptureAsync(captureToken);
			cameraView.OnMediaCaptured(image);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			cameraView.OnMediaCapturedFailed(exception.Message);
		}
		finally
		{
			bitmapAnalysis?.ClearAnalyzer();
		}
	}

	void ReleaseBitmapAnalysis()
	{
		bitmapAnalysis?.ClearAnalyzer();
		bitmapAnalysis?.Dispose();
		bitmapAnalysis = null;
		if (bitmapAnalyzer is BitmapAnalyzer analyzer)
		{
			analyzer.Cancel();
			if (cameraExecutor is null)
			{
				analyzer.Dispose();
			}
			else
			{
				cameraExecutor.Execute(new Java.Lang.Runnable(analyzer.Dispose));
			}
		}

		bitmapAnalyzer = null;
	}

	sealed class BitmapAnalyzer : Object, ImageAnalysis.IAnalyzer
	{
		TaskCompletionSource<Stream>? pendingCapture;

		public async Task<Stream> CaptureAsync(CancellationToken token)
		{
			token.ThrowIfCancellationRequested();
			var source = new TaskCompletionSource<Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
			if (Interlocked.CompareExchange(ref pendingCapture, source, null) is not null)
			{
				throw new InvalidOperationException("A BMP capture is already in progress.");
			}

			using var registration = token.Register(() => source.TrySetCanceled(token));
			try
			{
				return await source.Task;
			}
			finally
			{
				Interlocked.CompareExchange(ref pendingCapture, null, source);
			}
		}

		public void Cancel() =>
			Interlocked.Exchange(ref pendingCapture, null)?.TrySetException(new CameraException("The BMP capture output was released."));

		public void Analyze(IImageProxy? image)
		{
			if (image is null)
			{
				Interlocked.Exchange(ref pendingCapture, null)?.TrySetException(new CameraException("CameraX returned no analysis image."));
				return;
			}

			try
			{
				var source = Interlocked.Exchange(ref pendingCapture, null);
				if (source is null)
				{
					return;
				}

				try
				{
					var planes = image.GetPlanes();
					if (planes is null || planes.Length == 0 || planes[0].Buffer is not Java.Nio.ByteBuffer buffer || planes[0].PixelStride != 4)
					{
						throw new CameraException("CameraX returned no packed RGBA pixels.");
					}

					var bytes = new byte[buffer.Remaining()];
					buffer.Get(bytes);
					var bitmap = BitmapStream.Create(bytes, image.Width, image.Height, planes[0].RowStride, isRgba: true);
					if (!source.TrySetResult(bitmap))
					{
						bitmap.Dispose();
					}
				}
				catch (Exception exception)
				{
					source.TrySetException(exception);
				}
			}
			finally
			{
				image.Close();
			}
		}
	}
}
