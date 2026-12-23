using CommunityToolkit.Maui.Core.Handlers;

namespace CommunityToolkit.Maui.Views;

public partial class RangeSlider
{
	AppThemeChangedSubscription? appThemeChangedSubscription;

	partial void UpdateAppThemeSubscription()
	{
		appThemeChangedSubscription?.Dispose();
		appThemeChangedSubscription = Handler is RangeSliderHandler
			? new AppThemeChangedSubscription(this, static handler => (handler as RangeSliderHandler)?.OnAppThemeChanged())
			: null;
	}
}
