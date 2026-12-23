using Android.Content;
using Microsoft.Maui.Platform;
using MaterialRangeSlider = Google.Android.Material.Slider.RangeSlider;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// The Android platform view of the RangeSlider: Material's RangeSlider.
/// </summary>
public partial class MauiRangeSlider : MaterialRangeSlider
{
	/// <summary>
	/// Initializes a new instance of <see cref="MauiRangeSlider"/>.
	/// </summary>
	/// <param name="context">The Android context of the view.</param>
	public MauiRangeSlider(Context context) : base(MauiMaterialContextThemeWrapper.Create(context))
	{
		// Material reads the first value when it gets a size, and throws without one
		SetValues(Java.Lang.Float.ValueOf(0), Java.Lang.Float.ValueOf(1));
	}
}