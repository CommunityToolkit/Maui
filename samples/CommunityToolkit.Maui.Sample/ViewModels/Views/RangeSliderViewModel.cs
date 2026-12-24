using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CommunityToolkit.Maui.Sample.ViewModels.Views;

public partial class RangeSliderViewModel : BaseViewModel
{
	[ObservableProperty]
	public partial bool AreSlidersEnabled { get; set; } = true;

	[ObservableProperty]
	public partial double LowerValueWithStep { get; set; } = 125;

	[ObservableProperty]
	public partial double UpperValueWithStep { get; set; } = 375;

	[ObservableProperty]
	public partial string LastPriceSearch { get; set; } = "Release a price thumb or press the button to search";

	[ObservableProperty]
	public partial double SimpleLowerValue { get; set; } = 125;

	[ObservableProperty]
	public partial double SimpleUpperValue { get; set; } = 175;

	[ObservableProperty]
	public partial double LowerValueWithCustomStyle { get; set; } = 125;

	[ObservableProperty]
	public partial double UpperValueWithCustomStyle { get; set; } = 175;

	[ObservableProperty]
	public partial double LowerValueDescending { get; set; } = 125;

	[ObservableProperty]
	public partial double UpperValueDescending { get; set; } = 175;

	[RelayCommand]
	void SearchPrices() =>
		LastPriceSearch = string.Format(CultureInfo.CurrentCulture, "Last search: {0:C0} to {1:C0}", LowerValueWithStep, UpperValueWithStep);
}