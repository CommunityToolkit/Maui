namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators.DeclaredFields;

public partial class DeclaredFieldAttachedPage : ContentPage
{
	public DeclaredFieldAttachedPage()
	{
		InitializeComponent();
		BindingContext = new DeclaredFieldViewModel();
	}
}
