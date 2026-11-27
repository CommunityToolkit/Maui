using CommunityToolkit.Mvvm.ComponentModel;

namespace CommunityToolkit.Maui.Sample.ViewModels.Extensions;

public partial class BindablePropertySourceGeneratorsViewModel : BaseViewModel
{
	[ObservableProperty]
	public partial int Level { get; set; } = 5;

	[ObservableProperty]
	public partial int ChangeCount { get; set; }

	[ObservableProperty]
	public partial string Summary { get; set; } = string.Empty;

	[ObservableProperty]
	public partial int Emphasis { get; set; } = 2;

	[ObservableProperty]
	public partial double AppliedFontSize { get; set; }
}