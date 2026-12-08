#if IOS || MACCATALYST
using CoreImage;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

sealed partial class GrayscalePreviewScenario
{
	public override CIImage? ApplyPreviewEffect(CIImage frame)
	{
		var currentIntensity = Intensity;
		return currentIntensity is 0 ? null : GrayscaleColorFilter.Apply(frame, currentIntensity);
	}
}
#endif
