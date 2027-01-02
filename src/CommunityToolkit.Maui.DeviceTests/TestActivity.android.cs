using Android.OS;

namespace CommunityToolkit.Maui.DeviceTests;

// The runner's generated headless activity is not a MauiAppCompatActivity and its manifest theme is fixed, so it picks the Material 3 theme
// the way MauiAppCompatActivity does, or the Material 3 leg would run the Material 3 handlers in the default theme.
public partial class TestActivity
{
	internal static int? Material3ThemeWhenEnabled => AppContext.TryGetSwitch("Microsoft.Maui.RuntimeFeature.IsMaterial3Enabled", out var isMaterial3Enabled) && isMaterial3Enabled
		? Resource.Style.Maui_Material3_Theme_NoActionBar
		: null;

	protected override void OnCreate(Bundle? savedInstanceState)
	{
		if (Material3ThemeWhenEnabled is int material3Theme)
		{
			SetTheme(material3Theme);
		}

		base.OnCreate(savedInstanceState);
	}
}