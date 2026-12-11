namespace CommunityToolkit.Maui.Views;

public partial class Expander
{
	partial void UpdateHeaderAccessibility()
	{
		(ContentGrid.Handler?.PlatformView as ExpanderLayoutPanel)?.UpdateHeaderAccessibility();
	}
}