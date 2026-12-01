using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CommunityToolkit.Maui.Sample.ViewModels.Views;

public partial class ColorWellViewModel : BaseViewModel
{
	[ObservableProperty]
	public partial Color AccentColor { get; set; } = Color.FromArgb("#512BD4");

	[ObservableProperty]
	public partial Color BackgroundTint { get; set; } = Color.FromArgb("#80FFC107");

	[ObservableProperty]
	public partial int ColorChangedCommandCount { get; set; }

	[RelayCommand]
	void ChangeColor() => ColorChangedCommandCount++;

	[RelayCommand]
	void ResetColors()
	{
		AccentColor = Color.FromArgb("#512BD4");
		BackgroundTint = Color.FromArgb("#80FFC107");
	}
}