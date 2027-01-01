using Android.App;
using Android.OS;

namespace CommunityToolkit.Maui.DeviceTests;

// The runner's generated headless activity is not a MauiAppCompatActivity and its manifest theme is fixed, so it picks the Material 3 theme
// the way MauiAppCompatActivity does, or the Material 3 leg would run the Material 3 handlers in the default theme.
public partial class TestActivity
{
	internal static void UseMaterial3ThemeWhenEnabled(Activity activity)
	{
		if (AppContext.TryGetSwitch("Microsoft.Maui.RuntimeFeature.IsMaterial3Enabled", out var isMaterial3Enabled) && isMaterial3Enabled)
		{
			activity.SetTheme(Resource.Style.Maui_Material3_Theme_NoActionBar);
		}
	}

	protected override void OnCreate(Bundle? savedInstanceState)
	{
		UseMaterial3ThemeWhenEnabled(this);
		base.OnCreate(savedInstanceState);
	}
}