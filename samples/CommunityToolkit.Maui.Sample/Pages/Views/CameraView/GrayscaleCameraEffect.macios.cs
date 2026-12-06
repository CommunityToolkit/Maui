#if IOS || MACCATALYST
using CoreGraphics;
using CoreImage;
using Foundation;
using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

sealed partial class GrayscaleCameraEffect
{
	protected override CIImage? ApplyPreviewEffect(CIImage frame)
	{
		var intensity = Intensity;
		return intensity is 0 ? null : RenderImage(frame, intensity);
	}

	static CIImage RenderImage(CIImage image, float intensity)
	{
		var matrix = CreateColorMatrix(intensity);
		using var red = new CIVector(matrix[0], matrix[1], matrix[2], 0);
		using var green = new CIVector(matrix[5], matrix[6], matrix[7], 0);
		using var blue = new CIVector(matrix[10], matrix[11], matrix[12], 0);
		using var filter = new CIColorMatrix { InputImage = image, RVector = red, GVector = green, BVector = blue };
		return filter.OutputImage ?? throw new CameraException("Unable to apply the color filter.");
	}

	static Stream RenderPhoto(Stream photo, float intensity)
	{
		using var data = NSData.FromStream(photo)
			?? throw new CameraException("Unable to read the captured photo.");
		using var image = CIImage.FromData(data, new CIImageInitializationOptionsWithMetadata { ApplyOrientationProperty = true })
			?? throw new CameraException("Unable to decode the captured photo.");
		using var transformed = RenderImage(image, intensity);
		using var colorSpace = CGColorSpace.CreateSrgb();
		using var context = CIContext.FromOptions(new CIContextOptions { WorkingColorSpace = colorSpace });
		using var bitmap = context.CreateCGImage(transformed, transformed.Extent)
			?? throw new CameraException("Unable to render the filtered photo.");
		using var output = UIKit.UIImage.FromImage(bitmap);
		using var encoded = output.AsJPEG(0.95f)
			?? throw new CameraException("Unable to encode the filtered photo.");
		return new MemoryStream(encoded.ToArray(), writable: false);
	}
}
#endif
