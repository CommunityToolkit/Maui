using Microsoft.UI.Xaml.Controls;
namespace CommunityToolkit.Maui.Primitives;

sealed partial class CustomTransportControls : MediaTransportControls
{
	public AppBarButton FullScreenButton = new();

	public CustomTransportControls()
	{
		this.DefaultStyleKey = typeof(CustomTransportControls);
	}

	public event EventHandler<EventArgs>? OnTemplateLoaded;

	// The icon follows the element, not the window: the app can also put its window in or out of full screen (a kiosk app, its own key),
	// and only MauiMediaElement knows whether the element is shown full screen.
	public void UpdateFullScreenButtonIcon(bool isElementShownFullScreen) =>
		FullScreenButton.Icon = isElementShownFullScreen
			? new SymbolIcon(Symbol.BackToWindow)
			: new FontIcon { Glyph = "\uE740" };

	protected override void OnApplyTemplate()
	{
		base.OnApplyTemplate();

		if (GetTemplateChild("FullWindowButton") is AppBarButton appBarButton)
		{
			FullScreenButton = appBarButton;
			FullScreenButton.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
			OnTemplateLoaded?.Invoke(this, EventArgs.Empty);
		}
	}
}