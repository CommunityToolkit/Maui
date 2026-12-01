using CommunityToolkit.Maui.Sample.ViewModels.Views;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

public partial class ColorWellPage : BasePage<ColorWellViewModel>
{
	public ColorWellPage(ColorWellViewModel colorWellViewModel) : base(colorWellViewModel)
	{
		InitializeComponent();
	}
}