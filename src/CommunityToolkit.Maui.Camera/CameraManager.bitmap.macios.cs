using System.Runtime.InteropServices;
using AVFoundation;
using CoreImage;
using CoreVideo;
using Foundation;
using ImageIO;

namespace CommunityToolkit.Maui.Core;

partial class CameraManager
{
	static Stream CreateBitmapStream(CVPixelBuffer pixels)
	{
		if (pixels.Lock(CVPixelBufferLock.ReadOnly) is not CVReturn.Success)
		{
			throw new CameraException("Unable to lock the uncompressed photo pixels.");
		}

		try
		{
			var width = checked((int)pixels.Width);
			var height = checked((int)pixels.Height);
			var stride = checked((int)pixels.BytesPerRow);
			var bytes = new byte[checked(stride * height)];
			Marshal.Copy(pixels.BaseAddress, bytes, 0, bytes.Length);
			return BitmapStream.Create(bytes, width, height, stride, isRgba: false);
		}
		finally
		{
			pixels.Unlock(CVPixelBufferLock.ReadOnly);
		}
	}

	private async partial ValueTask PlatformTakeBitmap(CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		if (photoOutput is null)
		{
			cameraView.OnMediaCapturedFailed("Unable to capture an image because the camera is not initialized. Start the camera preview first.");
			return;
		}

		if (!photoOutput.AvailablePhotoPixelFormatTypes.Contains((uint)CVPixelFormatType.CV32BGRA))
		{
			throw new NotSupportedException("The camera does not support uncompressed BGRA photo capture.");
		}

		using var pixelFormat = NSNumber.FromUInt32((uint)CVPixelFormatType.CV32BGRA);
		using var format = new NSDictionary<NSString, NSObject>([CVPixelBuffer.PixelFormatTypeKey], [pixelFormat]);
		using var settings = AVCapturePhotoSettings.FromFormat(format);
		settings.FlashMode = photoOutput.SupportedFlashModes.Contains(flashMode) ? flashMode : photoOutput.SupportedFlashModes.First();
		if (!TryConfigureAVCaptureConnection(photoOutput, out var errorMessage))
		{
			cameraView.OnMediaCapturedFailed(errorMessage);
			return;
		}

		var completion = new AVCapturePhotoCaptureDelegateWrapper();
		photoOutput.CapturePhoto(settings, completion);
		var result = await completion.Task.WaitAsync(token);
		if (result.Error is NSError error)
		{
			cameraView.OnMediaCapturedFailed(error.LocalizedDescription);
			return;
		}

		using var pixels = result.Photo.PixelBuffer;
		if (pixels is null)
		{
			cameraView.OnMediaCapturedFailed("The camera returned no uncompressed photo pixels.");
			return;
		}

		Stream image;
		try
		{
			// Photo connections describe rotation in metadata; BMP needs the orientation applied to its pixels.
			if (result.Photo.Properties.Orientation is CIImageOrientation orientation
				&& orientation is not CIImageOrientation.TopLeft)
			{
				using var source = CIImage.FromImageBuffer(pixels);
				using var orientedImage = source.CreateByApplyingOrientation((CGImagePropertyOrientation)orientation);
				using var orientedPixels = new CVPixelBuffer(checked((int)orientedImage.Extent.Width), checked((int)orientedImage.Extent.Height), CVPixelFormatType.CV32BGRA);
				using var imageContext = CIContext.FromOptions(null);
				imageContext.Render(orientedImage, orientedPixels);
				image = CreateBitmapStream(orientedPixels);
			}
			else
			{
				image = CreateBitmapStream(pixels);
			}
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			cameraView.OnMediaCapturedFailed(exception.Message);
			return;
		}

		cameraView.OnMediaCaptured(image);
	}
}