namespace CommunityToolkit.Maui.Sample.Pages.Views;

static partial class GrayscaleColorFilter
{
	// Rec. 709 luminance weights, blended with the identity matrix so that intensity 0 leaves the colors untouched
	public static float[] CreateColorMatrix(float intensity)
	{
		var identity = 1f - intensity;
		var red = 0.2126f * intensity;
		var green = 0.7152f * intensity;
		var blue = 0.0722f * intensity;

		return [
			identity + red, green, blue, 0, 0,
			red, identity + green, blue, 0, 0,
			red, green, identity + blue, 0, 0,
			0, 0, 0, 1, 0
		];
	}
}
