namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators.DeclaredFields;

public partial class DeclaredFieldRegularPage : ContentPage
{
	public DeclaredFieldRegularPage()
	{
		InitializeComponent();
		BindingContext = new DeclaredFieldViewModel();
	}
}
