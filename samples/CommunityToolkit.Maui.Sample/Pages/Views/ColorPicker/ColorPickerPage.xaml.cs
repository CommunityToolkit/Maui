using CommunityToolkit.Maui.Sample.ViewModels.Views;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

public partial class ColorPickerPage : BasePage<ColorPickerViewModel>
{
	public ColorPickerPage(ColorPickerViewModel colorPickerViewModel) : base(colorPickerViewModel)
	{
		InitializeComponent();
	}
}