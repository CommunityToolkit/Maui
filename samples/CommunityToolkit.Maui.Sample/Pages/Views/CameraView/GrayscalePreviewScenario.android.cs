#if ANDROID
using System.Runtime.Versioning;
using Android.Graphics;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

[SupportedOSPlatform("android31.0")]
sealed partial class GrayscalePreviewScenario
{
	protected override RenderEffect? CreatePreviewEffect()
	{
		var currentIntensity = Intensity;
		if (currentIntensity is 0)
		{
			return null;
		}

		using var filter = GrayscaleColorFilter.CreateNativeColorFilter(currentIntensity);
		return RenderEffect.CreateColorFilterEffect(filter);
	}
}
#endif
