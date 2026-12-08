using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

sealed partial class GrayscalePreviewScenario : PreviewEffectCameraScenario
{
	float intensity;

	public float Intensity
	{
		get => Volatile.Read(ref intensity);
		set
		{
			Volatile.Write(ref intensity, value);
			InvalidatePreviewEffect();
		}
	}
}
