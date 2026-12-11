using System.Reflection;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Primitives;
using Windows.Media.Playback;
using MediaPlayerElement = Microsoft.UI.Xaml.Controls.MediaPlayerElement;
using WinStyle = Microsoft.UI.Xaml.Style;

namespace CommunityToolkit.Maui.DeviceTests;

// Templates apply during layout, so the tests poll for the effect.
[Category(TestCategory.CustomTransportControlsWindows)]
[Collection(TestCollections.DisableParallelization)]
public class CustomTransportControlsWindowsTests : WinMediaTestBase
{
	sealed record ControlsFixture(MediaPlayerElement Element, CustomTransportControls Controls, Microsoft.UI.Xaml.Controls.AppBarButton InitialButton);

	// Mirrors how MauiMediaElement loads it, so that the controls get exactly the template that ships with the toolkit.
	static WinStyle LoadToolkitStyle()
	{
		using var stream = typeof(MauiMediaElement).Assembly.GetManifestResourceStream("ResourceDictionary.windows.xaml")
			?? throw new InvalidOperationException("ResourceDictionary.windows.xaml is not embedded in the MediaElement assembly.");
		using var reader = new StreamReader(stream);
		var dictionary = (Microsoft.UI.Xaml.ResourceDictionary)Microsoft.UI.Xaml.Markup.XamlReader.Load(reader.ReadToEnd());

		return (WinStyle)dictionary["customTransportcontrols"];
	}

	static WinStyle StyleWithTemplate(string templateContent) =>
		(WinStyle)Microsoft.UI.Xaml.Markup.XamlReader.Load($$"""
			<Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="MediaTransportControls">
				<Setter Property="Template">
					<Setter.Value>
						<ControlTemplate TargetType="MediaTransportControls">
							<Grid x:Name="RootGrid">{{templateContent}}</Grid>
						</ControlTemplate>
					</Setter.Value>
				</Setter>
			</Style>
			""");

	Task<ControlsFixture> CreateControlsAsync(Func<WinStyle> createStyle) =>
		InvokeOnMainThreadAsync(() =>
		{
			var player = new MediaPlayer();
			var element = new MediaPlayerElement { AreTransportControlsEnabled = true, Width = 480, Height = 270 };
			element.SetMediaPlayer(player);
			RegisterCleanup(() => ReleasePlayer(player, element));

			var controls = new CustomTransportControls { Style = createStyle() };
			var initialButton = controls.FullScreenButton;
			element.TransportControls = controls;

			return new ControlsFixture(element, controls, initialButton);
		});

	static bool HasTemplate(CustomTransportControls controls) => Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(controls) > 0;

	[Fact]
	public async Task ConstructorStartsWithAnUnattachedFullScreenButtonAndTheOwnDefaultStyleKey()
	{
		SetupWindowsBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var controls = new CustomTransportControls();

			Assert.NotNull(controls.FullScreenButton);
			Assert.Null(controls.FullScreenButton.Parent);

			var defaultStyleKey = typeof(Microsoft.UI.Xaml.Controls.Control)
				.GetProperty("DefaultStyleKey", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
				.GetValue(controls);
			Assert.Contains(nameof(CustomTransportControls), defaultStyleKey is Type type ? type.FullName : defaultStyleKey?.ToString(), StringComparison.Ordinal);
		});
	}

	[Fact]
	public async Task ToolkitTemplateProvidesTheFullWindowButtonAndRaisesOnTemplateLoaded()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateControlsAsync(LoadToolkitStyle);
		var loadedWith = new List<(object? Sender, string ButtonName)>();
		fixture.Controls.OnTemplateLoaded += (sender, _) => loadedWith.Add((sender, fixture.Controls.FullScreenButton.Name));

		await HostAsync(fixture.Element, async _ =>
		{
			await AssertionExtensions.AssertEventually(() => fixture.Controls.FullScreenButton.Name == "FullWindowButton", 5000, 50, "The FullWindowButton of the template was never picked up.");

			// Visibility is not asserted here: inside the toolkit's template, MediaTransportControls collapses and expands its buttons by width while it
			// lays out, so the value would race with that. TemplateButtonThatStartsCollapsedIsShown asserts it with a template without a CommandBar.
			Assert.NotSame(fixture.InitialButton, fixture.Controls.FullScreenButton);
			Assert.NotEmpty(loadedWith);
			Assert.All(loadedWith, entry =>
			{
				Assert.Same(fixture.Controls, entry.Sender);
				Assert.Equal("FullWindowButton", entry.ButtonName);
			});
		});
	}

	[Fact]
	public async Task TemplateWithoutTheFullWindowButtonLeavesThePlaceholderAndRaisesNothing()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateControlsAsync(() => StyleWithTemplate(string.Empty));
		var templateLoaded = 0;
		fixture.Controls.OnTemplateLoaded += (_, _) => Interlocked.Increment(ref templateLoaded);

		await HostAsync(fixture.Element, async _ =>
		{
			await AssertionExtensions.AssertEventually(() => HasTemplate(fixture.Controls), 5000, 50, "The template without FullWindowButton was never applied.");

			Assert.Same(fixture.InitialButton, fixture.Controls.FullScreenButton);
			Assert.Equal(0, templateLoaded);
		});
	}

	[Fact]
	public async Task TemplatePartThatIsNotAnAppBarButtonIsIgnored()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateControlsAsync(() => StyleWithTemplate("""<Button x:Name="FullWindowButton" />"""));
		var templateLoaded = 0;
		fixture.Controls.OnTemplateLoaded += (_, _) => Interlocked.Increment(ref templateLoaded);

		await HostAsync(fixture.Element, async _ =>
		{
			await AssertionExtensions.AssertEventually(() => HasTemplate(fixture.Controls), 5000, 50, "The template with a plain Button was never applied.");

			Assert.Same(fixture.InitialButton, fixture.Controls.FullScreenButton);
			Assert.Equal(0, templateLoaded);
		});
	}

	// The base MediaTransportControls collapses its FullWindowButton (full-window mode is disabled in WinUI 3); OnApplyTemplate shows it again.
	[Fact]
	public async Task TemplateButtonThatStartsCollapsedIsShown()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateControlsAsync(() => StyleWithTemplate("""<AppBarButton x:Name="FullWindowButton" Visibility="Collapsed" />"""));
		var templateLoaded = 0;
		fixture.Controls.OnTemplateLoaded += (_, _) => Interlocked.Increment(ref templateLoaded);

		await HostAsync(fixture.Element, async _ =>
		{
			await AssertionExtensions.AssertEventually(() => fixture.Controls.FullScreenButton.Name == "FullWindowButton", 5000, 50, "The FullWindowButton of the template was never picked up.");

			Assert.NotSame(fixture.InitialButton, fixture.Controls.FullScreenButton);
			Assert.Equal(Microsoft.UI.Xaml.Visibility.Visible, fixture.Controls.FullScreenButton.Visibility);
			Assert.NotEqual(0, templateLoaded);
		});
	}

	[Fact]
	public async Task UpdateFullScreenButtonIconShowsBackToWindowOnlyWhileTheElementIsShownFullScreen()
	{
		SetupWindowsBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var controls = new CustomTransportControls();

			controls.UpdateFullScreenButtonIcon(isElementShownFullScreen: true);
			var backToWindow = Assert.IsType<Microsoft.UI.Xaml.Controls.SymbolIcon>(controls.FullScreenButton.Icon);
			Assert.Equal(Microsoft.UI.Xaml.Controls.Symbol.BackToWindow, backToWindow.Symbol);

			// The icon follows the state it is given: the same state twice keeps it
			controls.UpdateFullScreenButtonIcon(isElementShownFullScreen: true);
			Assert.IsType<Microsoft.UI.Xaml.Controls.SymbolIcon>(controls.FullScreenButton.Icon);

			controls.UpdateFullScreenButtonIcon(isElementShownFullScreen: false);
			var fullWindow = Assert.IsType<Microsoft.UI.Xaml.Controls.FontIcon>(controls.FullScreenButton.Icon);
			Assert.Equal("\uE740", fullWindow.Glyph);
		});
	}

	// Nothing subscribes to OnTemplateLoaded here, so nothing knows whether an element is shown full screen: a click leaves the template's icon.
	// MauiMediaElement sets the icon where the element enters or leaves full screen.
	// Catches: the controls flipping the icon on every click themselves, which can contradict what the click did.
	[Fact]
	public async Task ClickingTheTemplateButtonLeavesItsIconToTheMediaElement()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateControlsAsync(LoadToolkitStyle);

		await HostAsync(fixture.Element, async _ =>
		{
			await AssertionExtensions.AssertEventually(() => fixture.Controls.FullScreenButton.Name == "FullWindowButton", 5000, 50, "The FullWindowButton of the template was never picked up.");
			var templateIcon = fixture.Controls.FullScreenButton.Icon;
			Assert.True(templateIcon is Microsoft.UI.Xaml.Controls.FontIcon { Glyph: "\uE740" }, "The template's FullWindowButton does not show the full-window glyph.");
			var clickCount = 0;
			fixture.Controls.FullScreenButton.Click += (_, _) => clickCount++;

			WinMediaAutomation.Invoke(fixture.Controls.FullScreenButton);
			await AssertionExtensions.AssertEventually(() => clickCount == 1, 5000, 50, "Invoking the FullWindowButton did not click it.");

			Assert.Same(templateIcon, fixture.Controls.FullScreenButton.Icon);
		});
	}

	// WinUI 3 compiles out its own naming of this button (DISABLE_FULL_WINDOW), so without the toolkit's name Narrator reads only "app bar button"
	// and hovering shows no tooltip (#3499).
	// Catches also: OnApplyTemplate calling UpdateFullScreenButtonIcon, which would replace the template's own icon.
	[Fact]
	public async Task ToolkitTemplateNamesTheFullWindowButtonForEnteringFullScreenAndKeepsItsIcon()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateControlsAsync(LoadToolkitStyle);

		await HostAsync(fixture.Element, async _ =>
		{
			await AssertionExtensions.AssertEventually(() => fixture.Controls.FullScreenButton.Name == "FullWindowButton", 5000, 50, "The FullWindowButton of the template was never picked up.");
			var button = fixture.Controls.FullScreenButton;
			var enterFullScreenText = CustomTransportControls.LoadEnterFullScreenText();

			Assert.True(button.Icon is Microsoft.UI.Xaml.Controls.FontIcon { Name: "FullWindowSymbol", Glyph: "\uE740" }, "The template's own icon was replaced.");
			Assert.Equal(enterFullScreenText, WinMediaAutomation.GetName(button));
			Assert.Equal(enterFullScreenText, Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(button));
			Assert.Equal(enterFullScreenText, WinMediaAutomation.GetToolTipText(button));
		});
	}

	[Fact]
	public async Task UpdateFullScreenButtonIconNamesTheButtonForWhatItOffers()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateControlsAsync(LoadToolkitStyle);

		await HostAsync(fixture.Element, async _ =>
		{
			await AssertionExtensions.AssertEventually(() => fixture.Controls.FullScreenButton.Name == "FullWindowButton", 5000, 50, "The FullWindowButton of the template was never picked up.");
			var button = fixture.Controls.FullScreenButton;
			var enterFullScreenText = CustomTransportControls.LoadEnterFullScreenText();
			var exitFullScreenText = CustomTransportControls.LoadExitFullScreenText();
			Assert.NotEqual(enterFullScreenText, exitFullScreenText);

			fixture.Controls.UpdateFullScreenButtonIcon(isElementShownFullScreen: true);
			AssertTheButtonIsDescribedAs(exitFullScreenText);

			// The name follows the state it is given: the same state twice keeps it
			fixture.Controls.UpdateFullScreenButtonIcon(isElementShownFullScreen: true);
			AssertTheButtonIsDescribedAs(exitFullScreenText);

			fixture.Controls.UpdateFullScreenButtonIcon(isElementShownFullScreen: false);
			AssertTheButtonIsDescribedAs(enterFullScreenText);

			void AssertTheButtonIsDescribedAs(string description)
			{
				Assert.Equal(description, WinMediaAutomation.GetName(button));
				Assert.Equal(description, Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(button));
				Assert.Equal(description, WinMediaAutomation.GetToolTipText(button));
			}
		});
	}

	// WinUI's own translations, from the Microsoft.ui.xaml.dll.mui files of the Windows App SDK. Running in both the packaged and the unpackaged app
	// shows that both ship the files, and a Windows App SDK update that renumbers the strings fails here.
	[Theory]
	[InlineData("en-US", "Full Screen", "Exit Full Screen")]
	[InlineData("tr-TR", "Tam Ekran", "Tam Ekrandan Çık")]
	[InlineData("de-DE", "Vollbild", "Vollbildmodus beenden")]
	public void FullScreenButtonTextsAreWinUIsTranslations(string languageName, string expectedEnterFullScreenText, string expectedExitFullScreenText)
	{
		Assert.Equal(expectedEnterFullScreenText, WinMediaUILanguages.LoadInLanguage(languageName, CustomTransportControls.LoadEnterFullScreenText));
		Assert.Equal(expectedExitFullScreenText, WinMediaUILanguages.LoadInLanguage(languageName, CustomTransportControls.LoadExitFullScreenText));
	}

	[Fact]
	public void LoadStringOrDefaultReturnsTheDefaultTextWhenTheModuleOrTheStringIsMissing()
	{
		Assert.Equal("Default", CustomTransportControls.LoadStringOrDefault("CommunityToolkit.Maui.NotLoaded.dll", 5275, "Default"));

		// WinUI's string table has no string with this id
		Assert.Equal("Default", CustomTransportControls.LoadStringOrDefault("Microsoft.ui.xaml.dll", ushort.MaxValue, "Default"));
	}
}