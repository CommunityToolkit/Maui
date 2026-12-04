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

	// The icon offers what the button does next: to leave full screen while the element is shown full screen, and to enter it otherwise. Only
	// MauiMediaElement knows which, because the window can also enter or leave full screen without the button (F11, the app), and a click
	// then changes the window without moving the element.
	public void UpdateFullScreenButtonIcon(bool isElementShownFullScreen) =>
		FullScreenButton.Icon = isElementShownFullScreen
			? new SymbolIcon(Symbol.BackToWindow)
			: new FontIcon { Glyph = "" };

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
