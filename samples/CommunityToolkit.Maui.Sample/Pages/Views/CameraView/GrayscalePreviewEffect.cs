using System.Runtime.Versioning;
using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

[UnsupportedOSPlatform("windows")]
sealed partial class GrayscalePreviewEffect : CameraPreviewEffect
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