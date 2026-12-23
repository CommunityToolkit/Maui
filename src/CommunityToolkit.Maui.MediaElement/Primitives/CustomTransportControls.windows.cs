using System.Runtime.InteropServices;
using Microsoft.UI.Xaml.Controls;
namespace CommunityToolkit.Maui.Primitives;

sealed partial class CustomTransportControls : MediaTransportControls
{
	// WinUI 3 compiles out the code that names this button (DISABLE_FULL_WINDOW in MediaTransportControls_partial.cpp), so the toolkit loads the strings that
	// code used (UIA_MEDIA_FULLSCREEN and UIA_MEDIA_EXIT_FULLSCREEN in WinUI's localizedResource.h), in the language WinUI speaks for the other buttons.
	const string winUIModuleName = "Microsoft.ui.xaml.dll";
	const uint enterFullScreenStringId = 5275;
	const uint exitFullScreenStringId = 5276;

	// WinUI 3 compiles out its compact overlay button too, but still ships the strings of that button (UIA_MEDIA_MINIVIEW and UIA_MEDIA_EXIT_MINIVIEW)
	const uint enterPictureInPictureStringId = 5526;
	const uint exitPictureInPictureStringId = 5527;

	public AppBarButton FullScreenButton = new();

	public AppBarButton PictureInPictureButton = new();

	public CustomTransportControls()
	{
		this.DefaultStyleKey = typeof(CustomTransportControls);
	}

	public event EventHandler<EventArgs>? OnTemplateLoaded;

	// The icon follows the element, not the window: the app can also put its window in or out of full screen (a kiosk app, its own key),
	// and only MauiMediaElement knows whether the element is shown full screen.
	// The name and tooltip change with the icon, so that they always say what the button offers.
	public void UpdateFullScreenButtonIcon(bool isElementShownFullScreen)
	{
		FullScreenButton.Icon = isElementShownFullScreen
			? new SymbolIcon(Symbol.BackToWindow)
			: new FontIcon { Glyph = "\uE740" };

		SetFullScreenButtonAutomationNameAndToolTip(isElementShownFullScreen);
	}

	// The glyph of WinUI's compiled-out compact overlay button, and Back to Window to leave picture-in-picture
	public void UpdatePictureInPictureButtonIcon(bool isElementShownInPictureInPicture)
	{
		PictureInPictureButton.Icon = isElementShownInPictureInPicture
			? new SymbolIcon(Symbol.BackToWindow)
			: new FontIcon { Glyph = "\uE8B9" };

		SetPictureInPictureButtonAutomationNameAndToolTip(isElementShownInPictureInPicture);
	}

	public void UpdatePictureInPictureButtonVisibility(bool isButtonVisible)
	{
		var visibility = isButtonVisible ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
		if (PictureInPictureButton.Visibility == visibility)
		{
			return;
		}

		PictureInPictureButton.Visibility = visibility;
		RemeasureCommandBar();
	}

	internal static string LoadEnterPictureInPictureText() => LoadStringOrDefault(winUIModuleName, enterPictureInPictureStringId, "Enter MiniView");

	internal static string LoadExitPictureInPictureText() => LoadStringOrDefault(winUIModuleName, exitPictureInPictureStringId, "Exit MiniView");

	internal static string LoadEnterFullScreenText() => LoadStringOrDefault(winUIModuleName, enterFullScreenStringId, "Full Screen");

	internal static string LoadExitFullScreenText() => LoadStringOrDefault(winUIModuleName, exitFullScreenStringId, "Exit Full Screen");

	internal static string LoadStringOrDefault(string moduleName, uint stringId, string defaultText)
	{
		var module = GetModuleHandle(moduleName);
		if (module == IntPtr.Zero)
		{
			return defaultText;
		}

		// A buffer size of 0 returns a read-only pointer into the string table of the module's MUI file for the preferred UI language
		var length = LoadString(module, stringId, out var text, 0);
		return length > 0 ? Marshal.PtrToStringUni(text, length) : defaultText;
	}

	protected override void OnApplyTemplate()
	{
		base.OnApplyTemplate();

		if (GetTemplateChild("PictureInPictureButton") is AppBarButton pictureInPictureButton)
		{
			PictureInPictureButton = pictureInPictureButton;
			SetPictureInPictureButtonAutomationNameAndToolTip(isElementShownInPictureInPicture: false);
		}

		if (GetTemplateChild("FullWindowButton") is AppBarButton appBarButton)
		{
			FullScreenButton = appBarButton;
			FullScreenButton.Visibility = Microsoft.UI.Xaml.Visibility.Visible;

			// Not UpdateFullScreenButtonIcon: the template's own icon stays until the element is first shown full screen
			SetFullScreenButtonAutomationNameAndToolTip(isElementShownFullScreen: false);
			OnTemplateLoaded?.Invoke(this, EventArgs.Empty);
		}
	}

	// WinUI spreads the buttons over the whole bar and measures it again only when its size, its tracks or IsCompact change: without this, a
	// button that appears once the video opens pushes the full-screen button out of the bar
	void RemeasureCommandBar()
	{
		IsCompact = !IsCompact;
		IsCompact = !IsCompact;
	}

	// An AppBarButton's automation name is AutomationProperties.Name, else its Label; a tooltip never becomes the name, so both are set.
	void SetFullScreenButtonAutomationNameAndToolTip(bool isElementShownFullScreen)
	{
		var text = isElementShownFullScreen ? LoadExitFullScreenText() : LoadEnterFullScreenText();

		Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(FullScreenButton, text);
		ToolTipService.SetToolTip(FullScreenButton, text);
	}

	void SetPictureInPictureButtonAutomationNameAndToolTip(bool isElementShownInPictureInPicture)
	{
		var text = isElementShownInPictureInPicture ? LoadExitPictureInPictureText() : LoadEnterPictureInPictureText();

		Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(PictureInPictureButton, text);
		ToolTipService.SetToolTip(PictureInPictureButton, text);
	}

	[LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
	private static partial IntPtr GetModuleHandle(string moduleName);

	[LibraryImport("user32.dll", EntryPoint = "LoadStringW")]
	private static partial int LoadString(IntPtr module, uint stringId, out IntPtr text, int bufferSize);
}