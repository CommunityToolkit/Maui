using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.CoordinatorLayout.Widget;
using AndroidX.Core.View;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Platform;
using Google.Android.Material.Shape;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Platform;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using Button = Microsoft.Maui.Controls.Button;
using Color = Microsoft.Maui.Graphics.Color;
using Font = Microsoft.Maui.Font;
using MaterialSnackbar = Google.Android.Material.Snackbar.Snackbar;
using View = Android.Views.View;
using Window = Microsoft.Maui.Controls.Window;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class SnackbarTests
{
	static string? ActionCannotBeClickedReason => null;

	[Fact]
	public async Task SnackbarViewIsAddedToTheActivityContent()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("In the content", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			var layout = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			Assert.Equal(Android.Resource.Id.Content, ((View)layout.Parent!).Id);
		});
	}

	[Fact]
	public async Task DurationIsPassedToTheMaterialSnackbarInMilliseconds()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("Duration", duration: TimeSpan.FromMilliseconds(12345)).Show();

			Assert.Equal(12345, AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar()).Duration);
		});
	}

	// The default duration (3 s) comes from the constructor for an initializer and from Make for Make.
	[Fact]
	public async Task DefaultDurationOfThreeSecondsReachesTheMaterialSnackbar()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			await new Snackbar { Text = "Constructor default" }.Show();
			Assert.Equal(3000, AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar()).Duration);

			await Snackbar.Make("Make default").Show();
			Assert.Equal(3000, AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar()).Duration);
		});
	}

	[Fact]
	public async Task DefaultVisualOptionsUseTheAlertDefaults()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("Defaults", () => { }, "Act", longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			var layout = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			var message = AlertsAndroid.GetMessageView(layout);
			var action = AlertsAndroid.GetActionView(layout);
			Assert.Equal(Colors.Black.ToPlatform().ToArgb(), message.CurrentTextColor);
			Assert.Equal(Colors.Black.ToPlatform().ToArgb(), action.CurrentTextColor);
			Assert.Equal(14 * AlertsAndroid.Density, message.TextSize, 0.5);
			Assert.Equal(14 * AlertsAndroid.Density, action.TextSize, 0.5);
			Assert.Equal(0, message.LetterSpacing);
			AotSafeAssert.All(GetCornerRadii(), radius => Assert.Equal(4 * AlertsAndroid.Density, radius, 0.01));
			await AssertEventually(() => layout.Width > 0 && layout.Height > 0, timeout: 10000, message: "The snackbar was never laid out.");
			using var bitmap = AlertsAndroid.RenderBackground(layout);
			Assert.Equal(Colors.LightGray.ToPlatform().ToArgb(), bitmap.GetPixel(bitmap.Width / 2, 6));
		});
	}

	[Fact]
	public async Task VisualOptionsAreAppliedToTheSnackbarViews()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var options = new SnackbarOptions
			{
				TextColor = Color.FromRgb(10, 20, 200),
				Font = Font.OfSize("sans-serif", 20, FontWeight.Bold),
				CharacterSpacing = 2,
				ActionButtonTextColor = Color.FromRgb(30, 200, 40),
				ActionButtonFont = Font.OfSize("serif", 18, FontWeight.Regular, FontSlant.Italic)
			};

			await Snackbar.Make("Styled", () => { }, "Act", longDuration, options).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			var layout = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			var message = AlertsAndroid.GetMessageView(layout);
			var action = AlertsAndroid.GetActionView(layout);
			Assert.Equal(Color.FromRgb(10, 20, 200).ToPlatform().ToArgb(), message.CurrentTextColor);
			Assert.Equal(20 * AlertsAndroid.Density, message.TextSize, 0.5);
			Assert.True(message.Typeface!.IsBold);

			// The amount of spacing is pinned by CharacterSpacingIsTheLetterSpacingOfTheMessageInEm.
			Assert.True(message.LetterSpacing > 0, $"The message is not spaced: LetterSpacing is {message.LetterSpacing}.");
			Assert.Equal(Color.FromRgb(30, 200, 40).ToPlatform().ToArgb(), action.CurrentTextColor);
			Assert.Equal(18 * AlertsAndroid.Density, action.TextSize, 0.5);
			Assert.True(action.Typeface!.IsItalic);
			Assert.False(action.Typeface.IsBold);
		});
	}

	// https://github.com/CommunityToolkit/Maui/issues/2286: a translucent text view blends the text color with the background color.
	[Fact]
	public async Task MessageAndActionTextAreOpaque()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var options = new SnackbarOptions
			{
				BackgroundColor = Color.FromArgb("#D5092E"),
				TextColor = Colors.White,
				ActionButtonTextColor = Colors.White
			};

			// Act
			await Snackbar.Make("White text", () => { }, "Act", longDuration, options).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			// Assert
			var layout = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			var message = AlertsAndroid.GetMessageView(layout);
			var action = AlertsAndroid.GetActionView(layout);
			Assert.Equal(Colors.White.ToPlatform().ToArgb(), message.CurrentTextColor);
			Assert.Equal(1f, message.Alpha);
			Assert.Equal(Colors.White.ToPlatform().ToArgb(), action.CurrentTextColor);
			Assert.Equal(1f, action.Alpha);
		});
	}

	// The expected values follow the unit documented on SnackbarOptions.CharacterSpacing; a MAUI Label with the same CharacterSpacing is
	// spaced by CharacterSpacing * 0.0624 em instead.
	[Theory]
	[InlineData(2.0, 20.0)]
	[InlineData(2.0, 10.0)]
	[InlineData(0.125, 14.0)]
	public async Task CharacterSpacingIsTheLetterSpacingOfTheMessageInEm(double characterSpacing, double fontSize)
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("Spaced", () => { }, "Act", longDuration, new SnackbarOptions { Font = Font.OfSize("sans-serif", fontSize), CharacterSpacing = characterSpacing }).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			var message = AlertsAndroid.GetMessageView(Assert.Single(AlertsAndroid.GetSnackbarLayouts()));
			Assert.Equal(fontSize * AlertsAndroid.Density, message.TextSize, 0.5);
			Assert.Equal(characterSpacing, message.LetterSpacing, EmCoefficientPrecision);
		});
	}

	[Fact]
	public async Task TypefaceComesFromTheFontManagerOfTheApplicationHandler()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var font = Font.OfSize("serif", 16, FontWeight.Bold, FontSlant.Italic);
			var fontManager = MauiContext.Services.GetRequiredService<IFontManager>();

			await Snackbar.Make("Typeface", () => { }, "Act", longDuration, new SnackbarOptions { Font = font, ActionButtonFont = font }).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			var layout = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			Assert.Equal(fontManager.GetTypeface(font)!.Handle, AlertsAndroid.GetMessageView(layout).Typeface!.Handle);
			Assert.Equal(fontManager.GetTypeface(font)!.Handle, AlertsAndroid.GetActionView(layout).Typeface!.Handle);
		});
	}

	[Fact]
	public async Task FontSizeOfZeroKeepsTheDefaultTextSizes()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var nativeDefault = MaterialSnackbar.Make(AlertsAndroid.Content, "Native", MaterialSnackbar.LengthIndefinite)!.View;
			var defaultMessageSize = AlertsAndroid.GetMessageView(nativeDefault).TextSize;
			var defaultActionSize = AlertsAndroid.GetActionView(nativeDefault).TextSize;
			var options = new SnackbarOptions { Font = Font.OfSize("sans-serif", 0), ActionButtonFont = Font.OfSize("sans-serif", 0) };

			await Snackbar.Make("Default sizes", () => { }, "Act", longDuration, options).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			var layout = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			Assert.Equal(defaultMessageSize, AlertsAndroid.GetMessageView(layout).TextSize, 0.01);
			Assert.Equal(defaultActionSize, AlertsAndroid.GetActionView(layout).TextSize, 0.01);
		});
	}

	// https://github.com/CommunityToolkit/Maui/issues/2645
	[Fact]
	public async Task MessageThatFitsTheFreeHeightIsShownInFull()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Act
			await Snackbar.Make(CreateMessage(12), duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			// Assert
			var message = AlertsAndroid.GetMessageView(Assert.Single(AlertsAndroid.GetSnackbarLayouts()));
			Assert.Equal(12, message.LineCount);
			Assert.False(IsEllipsized(message), "A message that fits was cut off.");
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task MessageThatIsTooLongUsesTheFreeHeightAndEndsWithAnEllipsis(bool isActionTooWideToStayNextToTheMessage)
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var actionButtonText = isActionTooWideToStayNextToTheMessage ? "Open the settings page" : "OK";

			// Act
			await Snackbar.Make(CreateMessage(200), () => { }, actionButtonText, longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			// Assert
			var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			await AssertFillsTheFreeHeightAsync(snackbarView);
			var action = AlertsAndroid.GetActionView(snackbarView);
			Assert.True(action.Height > 0 && action.Layout is Android.Text.Layout actionLayout && actionLayout.Height <= action.Height, $"The action button is cut off: its height is {action.Height} px.");
			Assert.True(GetBottomOnScreen(action) <= GetBottomOnScreen(snackbarView), "The action button leaves the snackbar.");
		});
	}

	// .NET MAUI puts a modal page in a CoordinatorLayout.
	[Fact]
	public async Task MessageOnAModalPageThatIsTooLongUsesTheFreeHeightAndEndsWithAnEllipsis()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var mainPage = (Page)Application.Current!.Windows[0].Page!;
			var modalPage = new ContentPage { Content = new Label { Text = "Modal" } };
			modalPage.ToHandler(MauiContext);
			var modalView = (View)modalPage.Handler!.PlatformView!;
			var coordinator = new CoordinatorLayout(AlertsAndroid.Activity);
			AlertsAndroid.Content.AddView(coordinator);
			coordinator.AddView(modalView);
			try
			{
				await mainPage.Navigation.PushModalAsync(modalPage, false);

				// Act
				await Snackbar.Make(CreateMessage(200), duration: longDuration).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The modal snackbar was never shown.");

				// Assert
				await AssertFillsTheFreeHeightAsync(Assert.Single(AlertsAndroid.GetSnackbarLayouts()));
			}
			finally
			{
				coordinator.RemoveAllViews();
				AlertsAndroid.Content.RemoveView(coordinator);
				modalPage.Handler?.DisconnectHandler();
			}
		});
	}

	// The insets of the window can change without a layout pass of the snackbar. In portrait, a display cutout can be as high as the status bar
	// and keep the top inset when the status bar is hidden: in landscape, it is at the side.
	[Fact]
	public async Task MessageThatIsTooLongMakesRoomForTheStatusBarThatAppears()
	{
		// Arrange
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), "Before Android 11, a window that is laid out edge to edge keeps the inset of a hidden status bar, so the free height does not change.");
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var activity = AlertsAndroid.Activity;
			var window = activity.Window!;
			var requestedOrientation = activity.RequestedOrientation;
			var wasPortrait = IsPortrait(window.DecorView);
			var insetsController = WindowCompat.GetInsetsController(window, window.DecorView)!;
			WindowCompat.SetDecorFitsSystemWindows(window, false);
			activity.RequestedOrientation = ScreenOrientation.Landscape;
			try
			{
				await AssertEventually(() => !IsPortrait(window.DecorView) && GetTopInset(window.DecorView) > 0, timeout: 10000, message: "The window did not turn to landscape with a status bar.");
				var topInsetWithStatusBar = GetTopInset(window.DecorView);
				insetsController.Hide(WindowInsetsCompat.Type.StatusBars());
				await AssertEventually(() => GetTopInset(window.DecorView) < topInsetWithStatusBar, timeout: 10000, message: "Hiding the status bar did not make the top inset smaller, so the free height did not change.");
				var topInsetWithoutStatusBar = GetTopInset(window.DecorView);
				await Snackbar.Make(CreateMessage(200), duration: longDuration).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
				var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
				await AssertFillsTheFreeHeightAsync(snackbarView);

				// Act
				insetsController.Show(WindowInsetsCompat.Type.StatusBars());
				await AssertEventually(() => GetTopInset(window.DecorView) > topInsetWithoutStatusBar, timeout: 10000, message: "The status bar never appeared.");

				// Assert
				await AssertFillsTheFreeHeightAsync(snackbarView);
			}
			finally
			{
				insetsController.Show(WindowInsetsCompat.Type.StatusBars());
				WindowCompat.SetDecorFitsSystemWindows(window, true);

				// The tests after this one expect the window in the orientation it had
				activity.RequestedOrientation = requestedOrientation;
				await Wait(() => IsPortrait(window.DecorView) == wasPortrait, timeout: 10000);
			}
		});
	}

	// The room above the anchor changes while the snackbar is shown, as after a rotation.
	[Theory]
	[InlineData(250.0, 450.0)]
	[InlineData(450.0, 250.0)]
	public async Task MessageThatIsTooLongFollowsTheFreeHeightAboveItsAnchor(double spacerHeightWhenShown, double spacerHeightAfterwards)
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();
		var spacer = new BoxView { WidthRequest = 120, HeightRequest = spacerHeightWhenShown };
		var anchor = new Button { Text = "Anchor", WidthRequest = 120, HeightRequest = 44 };

		await AttachAndRun(new VerticalStackLayout { Children = { spacer, anchor } }, async _ =>
		{
			// Act
			await Snackbar.Make(CreateMessage(200), anchor: anchor, duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			// Assert
			var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			var anchorView = (View)anchor.Handler!.PlatformView!;
			var message = AlertsAndroid.GetMessageView(snackbarView);
			await AssertFillsTheFreeHeightAsync(snackbarView);
			Assert.True(GetBottomOnScreen(snackbarView) <= GetTopOnScreen(anchorView), "The snackbar covers its anchor.");
			var lineCountWhenShown = message.LineCount;

			// Act
			spacer.HeightRequest = spacerHeightAfterwards;
			await AssertEventually(() => message.LineCount != lineCountWhenShown, timeout: 10000, message: "The message did not follow the free height.");

			// Assert
			await AssertFillsTheFreeHeightAsync(snackbarView);
			Assert.True(GetBottomOnScreen(snackbarView) <= GetTopOnScreen(anchorView), "The snackbar covers its anchor.");
			Assert.Equal(spacerHeightAfterwards > spacerHeightWhenShown, message.LineCount > lineCountWhenShown);
		});
	}

	[Fact]
	public async Task BackgroundColorIsRenderedByTheSnackbar()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var options = new SnackbarOptions { BackgroundColor = Color.FromRgb(200, 10, 20) };

			await Snackbar.Make("Background", () => { }, "Act", longDuration, options).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			var layout = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			await AssertEventually(() => layout.Width > 0 && layout.Height > 0, timeout: 10000, message: "The snackbar was never laid out.");
			using var bitmap = AlertsAndroid.RenderBackground(layout);
			Assert.Equal(new Android.Graphics.Color(200, 10, 20).ToArgb(), bitmap.GetPixel(bitmap.Width / 2, 6));
		});
	}

	[Fact]
	public async Task UniformCornerRadiusIsScaledByTheScreenDensityOnEveryCorner()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var options = new SnackbarOptions { CornerRadius = new CornerRadius(8) };

			await Snackbar.Make("Corners", () => { }, "Act", longDuration, options).Show();

			var radii = GetCornerRadii();
			Assert.Equal(8, radii.Length);
			AotSafeAssert.All(radii, radius => Assert.Equal(8 * AlertsAndroid.Density, radius, 0.01));
		});
	}

	[Fact]
	public async Task CornerRadiiAreAppliedToTheMatchingCorners()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var options = new SnackbarOptions { CornerRadius = new CornerRadius(1, 2, 3, 4) };

			await Snackbar.Make("Corners", () => { }, "Act", longDuration, options).Show();

			var density = AlertsAndroid.Density;
			AotSafeAssert.SequenceEqual(
				new[] { 1, 1, 2, 2, 4, 4, 3, 3 }.Select(radius => radius * density).ToArray(),
				GetCornerRadii());
		});
	}

	[Fact]
	public async Task NullAnchorLeavesTheMaterialAnchorViewUnset()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("No anchor", duration: longDuration).Show();

			Assert.Null(AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar()).AnchorView);
		});
	}

	[Fact]
	public async Task AnchorWithoutAPlatformViewLeavesTheMaterialAnchorViewUnset()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("Detached anchor", anchor: new Button(), duration: longDuration).Show();

			Assert.Null(AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar()).AnchorView);
		});
	}

	[Fact]
	public async Task AnchorWithAPlatformViewBecomesTheMaterialAnchorView()
	{
		SetupBuilder();
		await PreparePlatformAsync();
		var anchor = new Button { Text = "Anchor", WidthRequest = 120, HeightRequest = 44 };

		await AttachAndRun(anchor, async handler =>
		{
			await Snackbar.Make("Anchored", anchor: anchor, duration: longDuration).Show();

			var anchorView = AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar()).AnchorView;
			Assert.NotNull(anchorView);
			Assert.Equal(((View)handler.PlatformView!).Handle, anchorView.Handle);
		});
	}

	[Fact]
	public async Task DisplaySnackbarExtensionUsesTheElementAsTheMaterialAnchorView()
	{
		SetupBuilder();
		await PreparePlatformAsync();
		var anchor = new Button { Text = "Anchor", WidthRequest = 120, HeightRequest = 44 };

		await AttachAndRun(anchor, async handler =>
		{
			await anchor.DisplaySnackbar("From the extension", duration: longDuration);

			var anchorView = AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar()).AnchorView;
			Assert.NotNull(anchorView);
			Assert.Equal(((View)handler.PlatformView!).Handle, anchorView.Handle);
		});
	}

	// Material sets the bottom margin of an anchored snackbar, the distance from the bottom of its parent to the top of the anchor, when it
	// shows the snackbar, and sets it again after a layout pass only when its anchor layout listener is enabled. Without the listener the
	// snackbar stayed where it was shown: after a rotation to landscape the portrait margin was taller than the parent, so the snackbar was
	// laid out above the screen with no height while it was still shown.
	[Theory]
	[InlineData(120.0, 320.0)]
	[InlineData(320.0, 120.0)]
	public async Task AnchoredSnackbarStaysAboveItsAnchorWhenTheAnchorMoves(double spacerHeightWhenShown, double spacerHeightAfterwards)
	{
		SetupBuilder();
		await PreparePlatformAsync();
		var spacer = new BoxView { WidthRequest = 120, HeightRequest = spacerHeightWhenShown };
		var anchor = new Button { Text = "Anchor", WidthRequest = 120, HeightRequest = 44 };

		await AttachAndRun(new VerticalStackLayout { Children = { spacer, anchor } }, async _ =>
		{
			await Snackbar.Make("Follows its anchor", anchor: anchor, duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
			var anchorView = (View)anchor.Handler!.PlatformView!;
			var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			var anchorTopWhenShown = GetTopOnScreen(anchorView);
			var gapWhenShown = anchorTopWhenShown - GetBottomOnScreen(snackbarView);
			Assert.True(gapWhenShown >= 0, $"The snackbar was shown over its anchor: its bottom is {-gapWhenShown} px below the top of the anchor.");

			spacer.HeightRequest = spacerHeightAfterwards;
			await AssertEventually(() => GetTopOnScreen(anchorView) != anchorTopWhenShown, timeout: 10000, message: "The anchor did not move.");

			var isAboveTheAnchor = await Wait(() => snackbarView.Height > 0 && GetTopOnScreen(anchorView) - GetBottomOnScreen(snackbarView) == gapWhenShown, timeout: 10000);
			Assert.True(isAboveTheAnchor, $"The snackbar did not follow its anchor, whose top moved from {anchorTopWhenShown} to {GetTopOnScreen(anchorView)} px on screen: the snackbar's bottom is at {GetBottomOnScreen(snackbarView)} px and its height is {snackbarView.Height} px, where it should end {gapWhenShown} px above the anchor, as when it was shown.");
		});
	}

	// Material places an anchored snackbar above its anchor only, where an anchor that fills the page leaves no room.
	[Fact]
	public async Task AnchorThatFillsThePageLeavesTheSnackbarWhereItGoesWithoutAnAnchor()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();
		var anchor = new BoxView { WidthRequest = 300, HeightRequest = 5000 };

		await AttachAndRun(anchor, async _ =>
		{
			await Snackbar.Make("Baseline", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The baseline snackbar was never shown.");
			var baselineView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			var (expectedTop, expectedBottom) = (GetTopOnScreen(baselineView), GetBottomOnScreen(baselineView));
			await Snackbar.Make("Done").Dismiss();
			await AssertEventually(() => AlertsAndroid.GetSnackbarLayouts().Count == 0, timeout: 10000, message: "The baseline snackbar did not go away.");

			// Act
			await Snackbar.Make("Baseline", anchor: anchor, duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The anchored snackbar was never shown.");

			// Assert
			var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			Assert.Equal((expectedTop, expectedBottom), (GetTopOnScreen(snackbarView), GetBottomOnScreen(snackbarView)));
		});
	}

	// A form that shows an error at its first field while the keyboard is open: the message fits neither above the field nor behind the keyboard.
	// .NET MAUI pans the window for the keyboard by default, and then Android does not tell Material about the keyboard.
	[Theory]
	[InlineData(false, SoftInput.AdjustPan)]
	[InlineData(false, SoftInput.AdjustResize)]
	[InlineData(true, SoftInput.AdjustPan)]
	[InlineData(true, SoftInput.AdjustResize)]
	public async Task SnackbarIsShownInFullAboveTheKeyboard(bool isAnchoredToAFieldAtTheTop, SoftInput softInputMode)
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();

		await RunWithFieldsAsync(softInputMode, async (field, _, decorView) =>
		{
			await ShowKeyboardAsync(field, decorView);

			// Act
			await Snackbar.Make(CreateMessage(4), anchor: isAnchoredToAFieldAtTheTop ? field : null, duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			// Assert
			var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			await AssertEndsAboveTheKeyboardAsync(snackbarView, decorView);
			var message = AlertsAndroid.GetMessageView(snackbarView);
			Assert.Equal(4, message.LineCount);
			Assert.False(IsEllipsized(message), "The message was cut off.");
			Assert.True(GetTopOnScreen(snackbarView) >= GetTopOnScreen(decorView) + GetTopInset(decorView), "The snackbar covers the status bar.");
		});
	}

	[Fact]
	public async Task SnackbarFollowsTheKeyboardThatOpensAndCloses()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();

		await RunWithFieldsAsync(SoftInput.AdjustPan, async (field, _, decorView) =>
		{
			await Snackbar.Make(CreateMessage(200), duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
			var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			await AssertFillsTheFreeHeightAsync(snackbarView);
			var bottomWithoutKeyboard = GetBottomOnScreen(snackbarView);

			// Act
			await ShowKeyboardAsync(field, decorView);

			// Assert
			await AssertEndsAboveTheKeyboardAsync(snackbarView, decorView);
			await AssertFillsTheFreeHeightAsync(snackbarView);

			// Act
			Assert.True(await SoftKeyboardHelpers.HideAsync(), "The keyboard did not close.");

			// Assert
			await AssertEventually(() => GetBottomOnScreen(snackbarView) == bottomWithoutKeyboard, timeout: 10000, message: "The snackbar did not go back to the bottom of the window.");
			await AssertFillsTheFreeHeightAsync(snackbarView);
		});
	}

	// The window is panned for a field that the keyboard would cover, and back for a field at the top.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SnackbarStaysJustAboveTheKeyboardWhenTheFocusMovesToAnotherField(bool isFieldAtTheTopFocusedFirst)
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();

		await RunWithFieldsAsync(SoftInput.AdjustPan, async (fieldAtTheTop, fieldAtTheBottom, decorView) =>
		{
			await ShowKeyboardAsync(isFieldAtTheTopFocusedFirst ? fieldAtTheTop : fieldAtTheBottom, decorView);
			await AssertPanEndsAsync(decorView, isPanned: !isFieldAtTheTopFocusedFirst);
			await Snackbar.Make("Stays above the keyboard", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
			var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			await AssertEndsAboveTheKeyboardAsync(snackbarView, decorView);

			// Act
			EditTextHelpers.GetEditText(isFieldAtTheTopFocusedFirst ? fieldAtTheBottom : fieldAtTheTop).RequestFocus();
			await AssertPanEndsAsync(decorView, isPanned: isFieldAtTheTopFocusedFirst);

			// Assert
			await AssertEndsAboveTheKeyboardAsync(snackbarView, decorView);
		});
	}

	// The error of a form at its first field while the user types in the last one: the window is panned up, and the first field with it.
	[Fact]
	public async Task ShortMessageOfAFieldThatIsPannedOffTheScreenIsShownAboveTheKeyboard()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();

		await RunWithFieldsAsync(SoftInput.AdjustPan, async (fieldAtTheTop, fieldAtTheBottom, decorView) =>
		{
			await ShowKeyboardAsync(fieldAtTheBottom, decorView);
			await AssertPanEndsAsync(decorView, isPanned: true);
			Assert.True(GetTopOnScreen((View)fieldAtTheTop.Handler!.PlatformView!) < 0, "The field at the top is still on the screen.");

			// Act
			await Snackbar.Make("Enter a name.", anchor: fieldAtTheTop, duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			// Assert
			await AssertEndsAboveTheKeyboardAsync(Assert.Single(AlertsAndroid.GetSnackbarLayouts()), decorView);
		}, spaceAboveTheFieldAtTheTop: 160);
	}

	// https://github.com/CommunityToolkit/Maui/issues/3673: the message that a note is saved. When the user presses Done on the keyboard,
	// the Completed event of the field shows it right before the keyboard closes. When the user presses Back, it can already be on the screen.
	// .NET MAUI pans the window for the field at the bottom, and Android moves it back while the keyboard closes.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SnackbarStaysAboveTheNavigationBarWhenTheKeyboardOfAFieldAtTheBottomCloses(bool isOnTheScreenWhenTheKeyboardCloses)
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();

		await RunWithFieldsAsync(SoftInput.AdjustPan, async (_, fieldAtTheBottom, decorView) =>
		{
			Skip.IfNot(GetSystemBarsBottomInset(decorView) > 0, "The device has no navigation bar at the bottom of the window.");

			// The root view of .NET MAUI consumes the window insets, so before Android 11 the snackbar gets them from the toolkit only
			var insetsConsumer = new FrameLayout(AlertsAndroid.Activity);
			ViewCompat.SetOnApplyWindowInsetsListener(insetsConsumer, new ConsumingInsetsListener());
			AlertsAndroid.Content.AddView(insetsConsumer, 0);
			try
			{
				await ShowKeyboardAsync(fieldAtTheBottom, decorView);
				await AssertPanEndsAsync(decorView, isPanned: true);
				await Snackbar.Make("Your note is saved.", duration: longDuration).Show();
				await AssertEventually(() => AlertsAndroid.GetSnackbarLayouts().Count == 1, timeout: 10000, message: "The snackbar was never added to the window.");
				var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
				if (isOnTheScreenWhenTheKeyboardCloses)
				{
					await AssertEndsAboveTheKeyboardAsync(snackbarView, decorView);
				}

				// Act
				Assert.True(await fieldAtTheBottom.HideKeyboardAsync(), "The keyboard was not asked to close.");

				// Assert
				await AssertEventually(() => GetKeyboardHeight(decorView) == 0, timeout: 10000, message: "The keyboard did not close.");
				await AssertPanEndsAsync(decorView, isPanned: false);
				await AssertIsAboveTheSystemBarsAsync(snackbarView, decorView);
			}
			finally
			{
				AlertsAndroid.Content.RemoveView(insetsConsumer);
			}
		});
	}

	[Fact]
	public async Task DisplaySnackbarExtensionForwardsTheVisualOptionsAndTheDurationToThePlatform()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			VisualElement? anchor = null;
			var options = new SnackbarOptions
			{
				TextColor = Color.FromRgb(10, 20, 200),
				ActionButtonTextColor = Color.FromRgb(30, 200, 40)
			};

			await anchor.DisplaySnackbar("Styled by the extension", () => { }, "Act", TimeSpan.FromMilliseconds(12345), options);
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			var layout = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			Assert.Equal(Color.FromRgb(10, 20, 200).ToPlatform().ToArgb(), AlertsAndroid.GetMessageView(layout).CurrentTextColor);
			Assert.Equal(Color.FromRgb(30, 200, 40).ToPlatform().ToArgb(), AlertsAndroid.GetActionView(layout).CurrentTextColor);
			Assert.Equal("Act", AlertsAndroid.GetActionView(layout).Text);
			Assert.Equal(12345, AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar()).Duration);
		});
	}

	[Fact]
	public async Task PageAnchorIsIgnored()
	{
		SetupBuilder();
		await PreparePlatformAsync();
		var page = new ContentPage { Content = new Label { Text = "Page anchor" } };

		await AttachAndRun(page, async handler =>
		{
			Assert.NotNull(handler.PlatformView);

			await Snackbar.Make("Page anchor", anchor: page, duration: longDuration).Show();

			Assert.Null(AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar()).AnchorView);
		});
	}

	// https://github.com/CommunityToolkit/Maui/issues/2994
	[Fact]
	public async Task SnackbarOnAModalPageHasTheBottomMarginOfASnackbarOnAPage()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			Skip.IfNot(GetNavigationBarHeight() > 0, "The device reports a navigation bar height of 0, so a margin that adds it cannot be told apart.");
			var mainPage = (Page)Application.Current!.Windows[0].Page!;

			await Snackbar.Make("Baseline", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The baseline snackbar was never shown.");
			var baselineMargin = GetBottomMargin(Assert.Single(AlertsAndroid.GetSnackbarLayouts()));
			await Snackbar.Make("Done", duration: TimeSpan.FromMilliseconds(100)).Dismiss();
			await AssertEventually(() => AlertsAndroid.GetSnackbarLayouts().Count == 0, timeout: 10000, message: "The baseline snackbar did not go away.");

			var modalPage = new ContentPage { Content = new Label { Text = "Modal" } };
			modalPage.ToHandler(MauiContext);
			var modalView = (View)modalPage.Handler!.PlatformView!;
			var host = new FrameLayout(AlertsAndroid.Activity);
			AlertsAndroid.Content.AddView(host);
			host.AddView(modalView);
			try
			{
				await mainPage.Navigation.PushModalAsync(modalPage, false);

				// Act
				await Snackbar.Make("Over the modal", duration: longDuration).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The modal snackbar was never shown.");

				// Assert
				Assert.Single(mainPage.Navigation.ModalStack);
				Assert.Equal(baselineMargin, GetBottomMargin(Assert.Single(AlertsAndroid.GetSnackbarLayouts())));
			}
			finally
			{
				host.RemoveAllViews();
				AlertsAndroid.Content.RemoveView(host);
				modalPage.Handler?.DisconnectHandler();
			}
		});
	}

	// https://github.com/CommunityToolkit/Maui/issues/3009: before Android 11, a view that consumes the window insets hides them from the
	// views after it in the same parent, and the root view of .NET MAUI consumes them.
	[Fact]
	public async Task SnackbarStaysAboveTheNavigationBarWhenTheContentConsumesTheWindowInsets()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var window = AlertsAndroid.Activity.Window!;
			var content = new FrameLayout(AlertsAndroid.Activity);
			ViewCompat.SetOnApplyWindowInsetsListener(content, new ConsumingInsetsListener());
			AlertsAndroid.Content.AddView(content, 0);
			WindowCompat.SetDecorFitsSystemWindows(window, false);
			try
			{
				await AssertEventually(() => GetBottomOnScreen(AlertsAndroid.Content) == GetBottomOnScreen(window.DecorView), timeout: 10000, message: "The content was not laid out edge to edge.");
				Skip.IfNot(GetSystemBarsBottomInset(window.DecorView) > 0, "The device has no navigation bar at the bottom of the window.");

				// Act
				await Snackbar.Make("Above the navigation bar", duration: longDuration).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

				// Assert
				await AssertIsAboveTheSystemBarsAsync(Assert.Single(AlertsAndroid.GetSnackbarLayouts()), window.DecorView);
			}
			finally
			{
				(GetPlatformSnackbar() as MaterialSnackbar)?.Dismiss();
				AlertsAndroid.Content.RemoveView(content);
				WindowCompat.SetDecorFitsSystemWindows(window, true);
			}
		});
	}

	// In landscape, the navigation bar of a phone can be at its side.
	[Fact]
	public async Task SnackbarStaysBesideAndAboveTheNavigationBarWhenTheDeviceRotates()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var activity = AlertsAndroid.Activity;
			var window = activity.Window!;
			var requestedOrientation = activity.RequestedOrientation;
			var wasPortrait = IsPortrait(window.DecorView);
			var content = new FrameLayout(activity);
			ViewCompat.SetOnApplyWindowInsetsListener(content, new ConsumingInsetsListener());
			AlertsAndroid.Content.AddView(content, 0);
			WindowCompat.SetDecorFitsSystemWindows(window, false);
			activity.RequestedOrientation = ScreenOrientation.Portrait;
			try
			{
				await AssertEventually(() => IsPortrait(window.DecorView) && GetBottomOnScreen(AlertsAndroid.Content) == GetBottomOnScreen(window.DecorView), timeout: 10000, message: "The content was not laid out edge to edge in portrait.");
				await Snackbar.Make("Rotates", duration: longDuration).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
				var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
				await AssertKeepsClearOfTheSystemBarsAsync(snackbarView, window.DecorView);

				// Act
				activity.RequestedOrientation = ScreenOrientation.Landscape;
				await AssertEventually(() => !IsPortrait(window.DecorView), timeout: 10000, message: "The window did not turn to landscape.");

				// Assert
				await AssertKeepsClearOfTheSystemBarsAsync(snackbarView, window.DecorView);
			}
			finally
			{
				(GetPlatformSnackbar() as MaterialSnackbar)?.Dismiss();
				AlertsAndroid.Content.RemoveView(content);
				WindowCompat.SetDecorFitsSystemWindows(window, true);

				// The tests after this one expect the window in the orientation it had
				activity.RequestedOrientation = requestedOrientation;
				await Wait(() => IsPortrait(window.DecorView) == wasPortrait, timeout: 10000);
			}
		});
	}

	// .NET MAUI shows a modal page in the window of a dialog, which it lays out edge to edge from Android 11 on only.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SnackbarOnAModalPageInADialogStaysAboveTheNavigationBar(bool decorFitsSystemWindows)
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var mainPage = (Page)Application.Current!.Windows[0].Page!;
			var modalPage = new ContentPage { Content = new Label { Text = "Modal in a dialog" } };
			modalPage.ToHandler(MauiContext);
			var modalView = (View)modalPage.Handler!.PlatformView!;
			ViewCompat.SetOnApplyWindowInsetsListener(modalView, new ConsumingInsetsListener());
			using var dialog = ShowFullScreenDialog(modalView, decorFitsSystemWindows);
			var decorView = dialog.Window!.DecorView;
			try
			{
				await AssertEventually(() => modalView.Height > 0, timeout: 10000, message: "The dialog was never laid out.");
				await mainPage.Navigation.PushModalAsync(modalPage, false);

				// Act
				await Snackbar.Make("Over the dialog", duration: longDuration).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The modal snackbar was never shown.");

				// Assert
				await AssertIsAboveTheSystemBarsAsync(Assert.Single(AlertsAndroid.GetSnackbarLayouts(decorView)), decorView);
			}
			finally
			{
				await DismissTheSnackbarAndTheDialogAsync(dialog);
				modalPage.Handler?.DisconnectHandler();
			}
		});
	}

	[Fact]
	public async Task ModalPageWithoutAPlatformViewIsTreatedLikeNoModalPage()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var mainPage = (Page)Application.Current!.Windows[0].Page!;
			await Snackbar.Make("Baseline", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The baseline snackbar was never shown.");
			var baselineMargin = GetBottomMargin(Assert.Single(AlertsAndroid.GetSnackbarLayouts()));
			await Snackbar.Make("Done").Dismiss();
			await AssertEventually(() => AlertsAndroid.GetSnackbarLayouts().Count == 0, timeout: 10000, message: "The baseline snackbar did not go away.");

			await mainPage.Navigation.PushModalAsync(new ContentPage(), false);
			Assert.Single(mainPage.Navigation.ModalStack);
			Assert.Null(mainPage.Navigation.ModalStack[^1].Handler);

			await Snackbar.Make("Modal without a view", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			Assert.Equal(baselineMargin, GetBottomMargin(Assert.Single(AlertsAndroid.GetSnackbarLayouts())));
		});
	}

	[Fact]
	public async Task WindowWithoutAPageDisplaysTheSnackbarInTheActivityContent()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			InstallTestApplication(null);

			await Snackbar.Make("No page", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			Assert.Equal(new[] { "No page" }, await GetVisibleMessagesAsync());
		});
	}

	[Fact]
	public async Task ShowWithoutAnApplicationThrowsBecauseTheFontManagerIsMissing()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			RememberApplicationToRestore();
			Application.Current = null;

			var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Snackbar.Make("No application", duration: longDuration).Show());

			Assert.Equal("IFontManager Required", exception.Message);
			Assert.Empty(AlertsAndroid.GetSnackbarLayouts());
		});
	}

	[Fact]
	public async Task ShowWithAnApplicationWithoutAHandlerThrowsBecauseTheFontManagerIsMissing()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			InstallTestApplication(new ContentPage(), installHandler: false);

			var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Snackbar.Make("No handler", duration: longDuration).Show());

			Assert.Equal("IFontManager Required", exception.Message);
		});
	}

	[Fact]
	public async Task ShowWithoutAnyMauiWindowFallsBackToTheActivityContent()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			InstallTestApplication(null, createWindow: false);

			await Snackbar.Make("No window", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			Assert.Equal(new[] { "No window" }, await GetVisibleMessagesAsync());
		});
	}

	[Fact]
	public async Task DisposeReleasesThePlatformSnackbarPeer()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var snackbar = new Snackbar { Text = "Dispose", Duration = longDuration };
			await snackbar.Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
			var platformSnackbar = AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar());
			Assert.NotEqual(IntPtr.Zero, platformSnackbar.Handle);
			await TakeTheSnackbarOffScreenBeforeItIsDisposedAsync();

			snackbar.Dispose();

			Assert.Equal(IntPtr.Zero, platformSnackbar.Handle);
		});
	}

	[Fact]
	public async Task DisposeWithoutDisposingManagedStateKeepsThePlatformSnackbarPeer()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var snackbar = new DisposableSnackbar { Text = "Finalizer path", Duration = longDuration };
			await snackbar.Show();
			var platformSnackbar = AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar());

			snackbar.CallDispose(false);

			Assert.NotEqual(IntPtr.Zero, platformSnackbar.Handle);
		});
	}

	[Fact]
	public async Task SecondDisposeOfTheSameSnackbarDoesNotDisposeALaterPlatformSnackbar()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var first = new Snackbar { Text = "First", Duration = longDuration };
			await first.Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The first snackbar was never shown.");
			await TakeTheSnackbarOffScreenBeforeItIsDisposedAsync();
			first.Dispose();
			await new Snackbar { Text = "Second", Duration = longDuration }.Show();
			var secondPlatformSnackbar = AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar());

			first.Dispose();

			Assert.NotEqual(IntPtr.Zero, secondPlatformSnackbar.Handle);
		});
	}

	[Fact]
	public async Task DismissAfterTheNativePeerWasDisposedCompletesOnceTheSnackbarTimesOut()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			using var recorder = new SnackbarEventRecorder();
			var snackbar = new Snackbar { Text = "Disposed peer", Duration = TimeSpan.FromMilliseconds(800) };
			await snackbar.Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
			snackbar.Dispose();

			await snackbar.Dismiss().WaitAsync(TimeSpan.FromSeconds(10));

			// The awaiting code may run before the callback has updated IsShown and raised Dismissed, so wait for them.
			await AssertEventually(() => recorder.DismissedCount == 1 && !Snackbar.IsShown, timeout: 10000, message: "Dismissed was not raised once the snackbar timed out.");
		});
	}

	[Fact]
	public async Task SnackbarDoesNotLeakOnceAnotherSnackbarHasReplacedIt()
	{
		SetupBuilder();
		await PreparePlatformAsync();
		WeakReference snackbarReference = null!, platformReference = null!;

		await InvokeOnMainThreadAsync(async () =>
		{
			var snackbar = new Snackbar { Text = "Leak", Action = () => { }, Duration = longDuration };
			await snackbar.Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
			snackbarReference = new WeakReference(snackbar);
			platformReference = new WeakReference(GetPlatformSnackbar());
			await snackbar.Dismiss().WaitAsync(dismissTimeout);

			// The last snackbar stays referenced by the static platform snackbar, so show another one.
			await Snackbar.Make("Replacement", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The replacement was never shown.");
		});

		await AssertionExtensions.WaitForGC(snackbarReference, platformReference);
	}

	[Fact]
	public async Task ShowWithAHandlerWithoutAMauiContextThrowsBecauseTheFontManagerIsMissing()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			InstallTestApplication(new ContentPage(), installHandler: false).Handler = new StubApplicationHandler(null);

			var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Snackbar.Make("No context", duration: longDuration).Show());

			Assert.Equal("IFontManager Required", exception.Message);
			Assert.Empty(AlertsAndroid.GetSnackbarLayouts());
		});
	}

	[Fact]
	public async Task ShowWithoutAFontManagerServiceThrowsFromTheServiceProvider()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			using var services = new ServiceCollection().BuildServiceProvider();
			InstallTestApplication(new ContentPage(), installHandler: false).Handler = new StubApplicationHandler(new DeviceTestMauiContext(services));

			var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Snackbar.Make("No service", duration: longDuration).Show());

			Assert.NotEqual("IFontManager Required", exception.Message);
			Assert.Contains(nameof(IFontManager), exception.Message);
			Assert.Empty(AlertsAndroid.GetSnackbarLayouts());
		});
	}

	[Fact]
	public async Task AnchorWhosePlatformViewIsNotAViewLeavesTheMaterialAnchorViewUnset()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var anchor = new StubView { Handler = new StubViewHandler(MauiContext) };
			Assert.NotNull(anchor.Handler.PlatformView);
			Assert.False(anchor.Handler.PlatformView is View);

			await Snackbar.Make("Odd anchor", anchor: anchor, duration: longDuration).Show();

			Assert.Null(AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar()).AnchorView);
		});
	}

	[Fact]
	public async Task ModalPageWhosePlatformViewIsNotAViewIsTreatedLikeNoModalPage()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var mainPage = (Page)Application.Current!.Windows[0].Page!;
			await Snackbar.Make("Baseline", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The baseline snackbar was never shown.");
			var baselineMargin = GetBottomMargin(Assert.Single(AlertsAndroid.GetSnackbarLayouts()));
			await Snackbar.Make("Done").Dismiss();
			await AssertEventually(() => AlertsAndroid.GetSnackbarLayouts().Count == 0, timeout: 10000, message: "The baseline snackbar did not go away.");

			var modalPage = new ContentPage { Handler = new StubViewHandler(MauiContext) };
			await mainPage.Navigation.PushModalAsync(modalPage, false);
			Assert.Single(mainPage.Navigation.ModalStack);
			Assert.False(mainPage.Navigation.ModalStack[^1].Handler!.PlatformView is View);

			await Snackbar.Make("Modal with a foreign handler", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			Assert.Equal(baselineMargin, GetBottomMargin(Assert.Single(AlertsAndroid.GetSnackbarLayouts())));
		});
	}

	// https://github.com/CommunityToolkit/Maui/issues/2994. .NET MAUI puts a modal page in a CoordinatorLayout, where a snackbar can be swiped
	// away, and Material lifts such a snackbar above the area of the system gestures, which is higher than a gesture navigation bar.
	[Fact]
	public async Task SnackbarOnAModalPageInACoordinatorLayoutEndsWhereASnackbarOnAPageEnds()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var mainPage = (Page)Application.Current!.Windows[0].Page!;
			await Snackbar.Make("Baseline", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The baseline snackbar was never shown.");
			var expectedBottom = GetBottomOnScreen(Assert.Single(AlertsAndroid.GetSnackbarLayouts()));
			await Snackbar.Make("Done").Dismiss();
			await AssertEventually(() => AlertsAndroid.GetSnackbarLayouts().Count == 0, timeout: 10000, message: "The baseline snackbar did not go away.");

			var modalPage = new ContentPage { Content = new Label { Text = "Modal in a coordinator" } };
			modalPage.ToHandler(MauiContext);
			var modalView = (View)modalPage.Handler!.PlatformView!;
			var coordinator = new CoordinatorLayout(AlertsAndroid.Activity);
			AlertsAndroid.Content.AddView(coordinator);
			coordinator.AddView(modalView);
			try
			{
				await mainPage.Navigation.PushModalAsync(modalPage, false);

				// Act
				await Snackbar.Make("Over the modal", duration: longDuration).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The modal snackbar was never shown.");

				// Assert
				var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
				Assert.IsType<CoordinatorLayout.LayoutParams>(snackbarView.LayoutParameters);
				Assert.True(AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar()).IsGestureInsetBottomIgnored);
				Assert.Equal(expectedBottom, GetBottomOnScreen(snackbarView));
			}
			finally
			{
				coordinator.RemoveAllViews();
				AlertsAndroid.Content.RemoveView(coordinator);
				modalPage.Handler?.DisconnectHandler();
			}
		});
	}

	// https://github.com/CommunityToolkit/Maui/issues/2638. A dialog stands in for the activity of another .NET MAUI window: its views have
	// another root view than those of the current activity.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SnackbarIsShownInTheWindowOfItsAnchor(bool isAnchoredToThePage)
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var button = new Button { Text = "Anchor", WidthRequest = 120, HeightRequest = 44, HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.End };
			var page = new ContentPage { Content = new Grid { Children = { button } } };
			page.ToHandler(MauiContext);
			var pageView = (View)page.Handler!.PlatformView!;
			using var dialog = ShowFullScreenDialog(pageView, decorFitsSystemWindows: true);
			try
			{
				await AssertEventually(() => pageView.Height > 0, timeout: 10000, message: "The dialog was never laid out.");

				// Act
				await Snackbar.Make("In the window of the anchor", duration: longDuration, anchor: isAnchoredToThePage ? page : button).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

				// Assert
				Assert.Single(AlertsAndroid.GetSnackbarLayouts(dialog.Window!.DecorView));
				Assert.Empty(AlertsAndroid.GetSnackbarLayouts());
			}
			finally
			{
				await DismissTheSnackbarAndTheDialogAsync(dialog);
				page.Handler?.DisconnectHandler();
			}
		});
	}

	[Fact]
	public async Task ModalPageOfAnotherWindowDoesNotGetTheSnackbarOfAnAnchor()
	{
		// Arrange
		SetupBuilder();
		RememberApplicationToRestore();

		await InvokeOnMainThreadAsync(async () =>
		{
			var anchor = new Button { Text = "Anchor", WidthRequest = 120, HeightRequest = 44, HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.End };
			var firstPage = new ContentPage();
			var secondPage = new ContentPage { Content = new Grid { Children = { anchor } } };
			var application = new MultiWindowApplication(firstPage, secondPage);
			((IApplication)application).CreateWindow(null);
			((IApplication)application).CreateWindow(null);
			application.Handler = new StubApplicationHandler(MauiContext);
			secondPage.ToHandler(MauiContext);
			var secondPageView = (View)secondPage.Handler!.PlatformView!;
			AlertsAndroid.Content.AddView(secondPageView);
			var modalPage = new ContentPage { Content = new Label { Text = "Modal of the first window" } };
			modalPage.ToHandler(MauiContext);
			using var dialog = ShowFullScreenDialog((View)modalPage.Handler!.PlatformView!, decorFitsSystemWindows: true);
			try
			{
				await firstPage.Navigation.PushModalAsync(modalPage, false);

				// Act
				await Snackbar.Make("In the second window", duration: longDuration, anchor: anchor).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

				// Assert
				Assert.Single(AlertsAndroid.GetSnackbarLayouts());
				Assert.Empty(AlertsAndroid.GetSnackbarLayouts(dialog.Window!.DecorView));
			}
			finally
			{
				await DismissTheSnackbarAndTheDialogAsync(dialog);
				AlertsAndroid.Content.RemoveView(secondPageView);
				modalPage.Handler?.DisconnectHandler();
				secondPage.Handler?.DisconnectHandler();
			}
		});
	}

	[Fact]
	public async Task ShowWithoutACurrentActivityThrowsBecauseThereIsNoParentView()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			using (AlertsAndroid.WithoutCurrentActivity())
			{
				var exception = await Assert.ThrowsAsync<NotSupportedException>(() => Snackbar.Make("No activity", duration: longDuration).Show());

				Assert.Equal("Unable to retrieve Snackbar parent", exception.Message);
			}

			Assert.Empty(AlertsAndroid.GetSnackbarLayouts());
			Assert.False(Snackbar.IsShown);
		});
	}

	[Fact]
	public async Task CancellingTheTokenWhileDismissWaitsForTheAnimationThrowsOperationCanceled()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var snackbar = Snackbar.Make("Waiting", duration: longDuration);
			await snackbar.Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
			using var cancellationTokenSource = new CancellationTokenSource();

			var dismissTask = snackbar.Dismiss(cancellationTokenSource.Token);
			Assert.False(dismissTask.IsCompleted, "Dismiss completed before Material reported the dismissal.");

			// Cancel, not CancelAsync: CancelAsync runs the token's callbacks on the thread pool, and while it awaits them the UI thread can
			// finish Material's dismissal first (a loaded emulator did), so that Dismiss completes before it sees the cancellation.
			cancellationTokenSource.Cancel();

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => dismissTask);
		});
	}

	[Fact]
	public async Task DismissFromAnotherInstanceReturnsAtOnceAndDismissesTheShownSnackbar()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			using var recorder = new SnackbarEventRecorder();
			await Snackbar.Make("Shown", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			var dismissTask = Snackbar.Make("Other instance").Dismiss();

			Assert.True(dismissTask.IsCompleted, "An instance that did not show the platform snackbar has nothing to wait for.");
			await dismissTask;
			await AssertEventually(() => AlertsAndroid.GetSnackbarLayouts().Count == 0 && recorder.DismissedCount == 1 && !Snackbar.IsShown, timeout: 10000, message: "The shown snackbar was not dismissed.");
		});
	}

	[Fact]
	public async Task DisposeAfterTheSnackbarWasDismissedDoesNotThrow()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var snackbar = Snackbar.Make("Dismissed, then disposed", duration: longDuration);
			await snackbar.Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
			await snackbar.Dismiss().WaitAsync(dismissTimeout);
			await AssertEventually(() => !Snackbar.IsShown, timeout: 10000, message: "The snackbar was never dismissed.");

			var exception = Record.Exception(snackbar.Dispose);

			Assert.Null(exception);
		});
	}

	// An app whose theme is Material 3 (Theme.Material3.*) gets snackbars whose background Material builds as a MaterialShapeDrawable,
	// not as the GradientDrawable of the Material Components themes. Here the snackbar's parent is a CoordinatorLayout themed with
	// Theme.Material3.DayNight that hosts a modal page; under a Material 3 activity theme every snackbar's parent is themed so.
	[Fact]
	public async Task BackgroundColorIsRenderedUnderAMaterial3Theme()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var mainPage = (Page)Application.Current!.Windows[0].Page!;
			var modalPage = new ContentPage { Content = new Label { Text = "Material 3" } };
			modalPage.ToHandler(MauiContext);
			var modalView = (View)modalPage.Handler!.PlatformView!;
			var coordinator = new CoordinatorLayout(new ContextThemeWrapper(AlertsAndroid.Activity, Resource.Style.Theme_Material3_DayNight));
			AlertsAndroid.Content.AddView(coordinator);
			coordinator.AddView(modalView);
			try
			{
				await mainPage.Navigation.PushModalAsync(modalPage, false);
				var options = new SnackbarOptions { BackgroundColor = Color.FromRgb(200, 10, 20), CornerRadius = new CornerRadius(8) };

				await Snackbar.Make("Material 3 parent", () => { }, "Act", longDuration, options).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

				var layout = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
				await AssertEventually(() => layout.Width > 0 && layout.Height > 0, timeout: 10000, message: "The snackbar was never laid out.");
				using var bitmap = AlertsAndroid.RenderBackground(layout);
				var expected = new Android.Graphics.Color(200, 10, 20).ToArgb();
				var actual = bitmap.GetPixel(bitmap.Width / 2, 6);
				Assert.True(expected == actual, $"The snackbar is drawn in #{actual:X8} instead of #{expected:X8}; its background is a {layout.Background?.Class.Name}.");
			}
			finally
			{
				coordinator.RemoveAllViews();
				AlertsAndroid.Content.RemoveView(coordinator);
				modalPage.Handler?.DisconnectHandler();
			}
		});
	}

	// The setup is the one of BackgroundColorIsRenderedUnderAMaterial3Theme.
	[Fact]
	public async Task CornerRadiiAreAppliedToTheMatchingCornersUnderAMaterial3Theme()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var mainPage = (Page)Application.Current!.Windows[0].Page!;
			var modalPage = new ContentPage { Content = new Label { Text = "Material 3" } };
			modalPage.ToHandler(MauiContext);
			var modalView = (View)modalPage.Handler!.PlatformView!;
			var coordinator = new CoordinatorLayout(new ContextThemeWrapper(AlertsAndroid.Activity, Resource.Style.Theme_Material3_DayNight));
			AlertsAndroid.Content.AddView(coordinator);
			coordinator.AddView(modalView);
			try
			{
				await mainPage.Navigation.PushModalAsync(modalPage, false);
				var options = new SnackbarOptions { CornerRadius = new CornerRadius(1, 2, 3, 4) };

				await Snackbar.Make("Material 3 corners", () => { }, "Act", longDuration, options).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

				var layout = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
				var shapeAppearance = Assert.IsType<MaterialShapeDrawable>(layout.Background, exactMatch: false).ShapeAppearanceModel;

				// The sizes are absolute: the bounds that GetCornerSize takes do not change them.
				using var bounds = new Android.Graphics.RectF(0, 0, 1000, 1000);
				var density = AlertsAndroid.Density;
				AotSafeAssert.SequenceEqual(
					new[] { 1, 2, 4, 3 }.Select(radius => radius * density).ToArray(),
					new[] { shapeAppearance.TopLeftCornerSize, shapeAppearance.TopRightCornerSize, shapeAppearance.BottomRightCornerSize, shapeAppearance.BottomLeftCornerSize }.Select(cornerSize => cornerSize.GetCornerSize(bounds)).ToArray());
			}
			finally
			{
				coordinator.RemoveAllViews();
				AlertsAndroid.Content.RemoveView(coordinator);
				modalPage.Handler?.DisconnectHandler();
			}
		});
	}

	// Unlike Toast (and unlike iOS and Mac Catalyst), Snackbar can be shown from a background thread on Android: Material inflates and
	// styles views that are not attached yet, and its SnackbarManager attaches them on the main thread.
	[Fact]
	public async Task ShowOffTheUiThreadDisplaysTheSnackbar()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await Task.Run(() => Snackbar.Make("Off the UI thread", duration: longDuration).Show());

		await InvokeOnMainThreadAsync(async () =>
		{
			await AssertEventually(() => Snackbar.IsShown && AlertsAndroid.GetSnackbarLayouts().Count == 1, timeout: 10000, message: "The snackbar shown from a background thread was never displayed.");
			Assert.Equal(new[] { "Off the UI thread" }, await GetVisibleMessagesAsync());
		});
	}

	// Material's SnackbarManager posts the dismissal to the main thread, and Dismiss waits for the callback that reports it.
	[Fact]
	public async Task DismissOffTheUiThreadDismissesTheSnackbar()
	{
		SetupBuilder();
		await PreparePlatformAsync();
		using var recorder = new SnackbarEventRecorder();
		var snackbar = Snackbar.Make("Dismissed off the UI thread", duration: longDuration);
		await InvokeOnMainThreadAsync(async () =>
		{
			await snackbar.Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
		});

		await Task.Run(() => snackbar.Dismiss()).WaitAsync(dismissTimeout);

		await InvokeOnMainThreadAsync(async () =>
		{
			await AssertEventually(() => AlertsAndroid.GetSnackbarLayouts().Count == 0 && !Snackbar.IsShown, timeout: 10000, message: "The snackbar dismissed from a background thread stayed on screen.");
			Assert.Equal(new[] { nameof(Snackbar.Shown), nameof(Snackbar.Dismissed) }, recorder.Sequence);
		});
	}

	// iOS and Mac Catalyst keep an empty, padded action button for this input (SnackbarTests.EmptyActionButtonTextKeepsAnEmptyActionButton):
	// the platforms differ.
	[Fact]
	public async Task EmptyActionButtonTextHidesTheActionButton()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("No action text", () => { }, string.Empty, longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			var layout = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			Assert.Equal(ViewStates.Gone, AlertsAndroid.GetActionView(layout).Visibility);
			Assert.Equal("No action text", AlertsAndroid.GetMessageView(layout).Text);
		});
	}

	static Task<IReadOnlyList<string>> GetVisibleMessagesAsync() =>
		Task.FromResult<IReadOnlyList<string>>([.. AlertsAndroid.GetSnackbarLayouts().Select(layout => AlertsAndroid.GetMessageView(layout).Text ?? string.Empty)]);

	static Task<IReadOnlyList<string>> GetVisibleActionTextsAsync() =>
		Task.FromResult<IReadOnlyList<string>>([.. AlertsAndroid.GetSnackbarLayouts().Select(layout => AlertsAndroid.GetActionView(layout).Text ?? string.Empty)]);

	static Task<bool> ClickVisibleActionAsync()
	{
		var layout = AlertsAndroid.GetSnackbarLayouts().LastOrDefault();
		var clicked = layout is not null && AlertsAndroid.GetActionView(layout).PerformClick();
		return Task.FromResult(clicked);
	}

	// Disposing the Java peer of a snackbar that is still shown would leave it on screen for good, and in Material's SnackbarManager, which
	// would dismiss it into the next test (see AlertsAndroid.RemoveSnackbarsThatCannotBeDismissedAsync). The dismissed Material snackbar
	// stays the toolkit's platform snackbar, which Dispose then disposes.
	static async Task TakeTheSnackbarOffScreenBeforeItIsDisposedAsync()
	{
		AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar()).Dismiss();
		await AssertEventually(() => AlertsAndroid.GetSnackbarLayouts().Count == 0 && !Snackbar.IsShown, timeout: 10000, message: "The snackbar did not go away before it was disposed.");
	}

	// Material builds the snackbar's background as a GradientDrawable under a Material Components theme and as a MaterialShapeDrawable
	// under a Material 3 theme, which the Material 3 device-test leg gives every test.
	static float[] GetCornerRadii()
	{
		var background = AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar()).View.Background;

		return background switch
		{
			GradientDrawable gradientDrawable => gradientDrawable.GetCornerRadii() ?? throw new InvalidOperationException("The snackbar background has no corner radii."),
			MaterialShapeDrawable materialShapeDrawable => GetCornerRadii(materialShapeDrawable.ShapeAppearanceModel),
			_ => throw new InvalidOperationException($"The snackbar background is a {background?.Class.Name}, which has no corner radii.")
		};
	}

	// In the order of GradientDrawable.GetCornerRadii: an x and a y radius for the top left, top right, bottom right and bottom left corners.
	static float[] GetCornerRadii(ShapeAppearanceModel shapeAppearance)
	{
		// The sizes are absolute: the bounds that GetCornerSize takes do not change them.
		using var bounds = new Android.Graphics.RectF(0, 0, 1000, 1000);
		var topLeft = shapeAppearance.TopLeftCornerSize.GetCornerSize(bounds);
		var topRight = shapeAppearance.TopRightCornerSize.GetCornerSize(bounds);
		var bottomRight = shapeAppearance.BottomRightCornerSize.GetCornerSize(bounds);
		var bottomLeft = shapeAppearance.BottomLeftCornerSize.GetCornerSize(bounds);

		return [topLeft, topLeft, topRight, topRight, bottomRight, bottomRight, bottomLeft, bottomLeft];
	}

	static int GetBottomMargin(View snackbarView) => Assert.IsType<FrameLayout.LayoutParams>(snackbarView.LayoutParameters).BottomMargin;

	static int GetTopOnScreen(View view)
	{
		var location = new int[2];
		view.GetLocationOnScreen(location);
		return location[1];
	}

	static int GetBottomOnScreen(View view) => GetTopOnScreen(view) + view.Height;

	static int GetSystemBarsBottomInset(View decorView) => ViewCompat.GetRootWindowInsets(decorView)?.GetInsets(WindowInsetsCompat.Type.SystemBars())?.Bottom ?? 0;

	// The toolkit changes no margin of the snackbar, and Material gives it the same margin on every side before it adds the window insets.
	static async Task AssertIsAboveTheSystemBarsAsync(View snackbarView, View decorView)
	{
		var materialMargin = Assert.IsType<FrameLayout.LayoutParams>(snackbarView.LayoutParameters).TopMargin;
		var expectedGap = GetSystemBarsBottomInset(decorView) + materialMargin;

		var isAboveTheSystemBars = await Wait(() => GetBottomOnScreen(decorView) - GetBottomOnScreen(snackbarView) == expectedGap, timeout: 5000);

		Assert.True(isAboveTheSystemBars, $"The snackbar ends {GetBottomOnScreen(decorView) - GetBottomOnScreen(snackbarView)} px above the bottom of the window instead of {expectedGap} px (system bars {GetSystemBarsBottomInset(decorView)} px, margin {materialMargin} px).");
	}

	static Android.App.Dialog ShowFullScreenDialog(View view, bool decorFitsSystemWindows)
	{
		var dialog = new Android.App.Dialog(AlertsAndroid.Activity, Resource.Style.Maui_MainTheme_NoActionBar);
		dialog.SetContentView(view);
		dialog.Show();
		dialog.Window!.SetLayout(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent);
		WindowCompat.SetDecorFitsSystemWindows(dialog.Window, decorFitsSystemWindows);

		return dialog;
	}

	// The clean-up of the base class only looks for snackbars in the window of the activity.
	static async Task DismissTheSnackbarAndTheDialogAsync(Android.App.Dialog dialog)
	{
		(GetPlatformSnackbar() as MaterialSnackbar)?.Dismiss();
		await Wait(() => AlertsAndroid.GetSnackbarLayouts(dialog.Window!.DecorView).Count == 0, timeout: 10000);
		dialog.Dismiss();
	}

	static string CreateMessage(int lineCount) => string.Join('\n', Enumerable.Range(1, lineCount).Select(line => $"Line {line}"));

	static bool IsEllipsized(TextView textView) => textView.Layout is Android.Text.Layout layout && layout.GetEllipsisCount(layout.LineCount - 1) > 0;

	// The free height ends below the system bars and the display cutout at the top of the screen, with Material's margin in between. Less than
	// one line of it stays free, because the message has whole lines only.
	static async Task AssertFillsTheFreeHeightAsync(View snackbarView)
	{
		var message = AlertsAndroid.GetMessageView(snackbarView);
		var decorView = AlertsAndroid.Activity.Window!.DecorView;
		var highestTop = GetTopOnScreen(decorView) + GetTopInset(decorView) + Assert.IsType<ViewGroup.MarginLayoutParams>(snackbarView.LayoutParameters, exactMatch: false).TopMargin;

		var fillsTheFreeHeight = await Wait(() => IsEllipsized(message) && GetTopOnScreen(snackbarView) >= highestTop && GetTopOnScreen(snackbarView) < highestTop + (1.5 * message.LineHeight), timeout: 10000);

		Assert.True(fillsTheFreeHeight, $"The snackbar starts at {GetTopOnScreen(snackbarView)} px, where {highestTop} px is the highest place, its message has {message.LineCount} lines of {message.LineHeight} px and is {(IsEllipsized(message) ? string.Empty : "not ")}ellipsized.");
		Assert.True(message.Layout is Android.Text.Layout layout && layout.Height <= message.Height - message.CompoundPaddingTop - message.CompoundPaddingBottom, "The last line of the message is cut off.");
	}

	static int GetTopInset(View decorView) => ViewCompat.GetRootWindowInsets(decorView)?.GetInsets(WindowInsetsCompat.Type.SystemBars() | WindowInsetsCompat.Type.DisplayCutout())?.Top ?? 0;

	// Android 11 and 12 can lose the request for a keyboard that comes right after another test hid it, although they answer that they show it.
	static async Task ShowKeyboardAsync(Entry field, View decorView)
	{
		const int maximumRequests = 5;

		await SoftKeyboardHelpers.EnsureWindowHasFocusAsync(decorView);

		for (var request = 1; request <= maximumRequests; request++)
		{
			Assert.True(await SoftKeyboardHelpers.TryShowAsync(field), "The keyboard could not be shown.");

			if (await Wait(() => GetKeyboardHeight(decorView) > 0, timeout: 2000))
			{
				return;
			}
		}

		Assert.Fail($"The keyboard did not open after {maximumRequests} requests: {SoftKeyboardHelpers.Describe()}.");
	}

	// Android pans the window frame by frame. The location of the window's root view includes the pan.
	static async Task AssertPanEndsAsync(View decorView, bool isPanned)
	{
		const int steadyPollsBeforeThePanHasEnded = 5;
		var steadyPolls = 0;
		var previousPan = GetPan();

		var hasEnded = await Wait(() =>
		{
			var pan = GetPan();
			steadyPolls = pan == previousPan && pan > 0 == isPanned ? steadyPolls + 1 : 0;
			previousPan = pan;

			return steadyPolls >= steadyPollsBeforeThePanHasEnded;
		}, timeout: 10000);

		Assert.True(hasEnded, $"The window is panned by {GetPan()} px, but it should {(isPanned ? string.Empty : "not ")}be panned: {SoftKeyboardHelpers.Describe()}.");

		int GetPan()
		{
			var location = new int[2];
			decorView.GetLocationInWindow(location);

			return -location[1];
		}
	}

	static int GetKeyboardHeight(View decorView) => ViewCompat.GetRootWindowInsets(decorView)?.GetInsets(WindowInsetsCompat.Type.Ime())?.Bottom ?? 0;

	// The visible display frame comes from the window manager, not from the window insets that the toolkit reads.
	static async Task AssertEndsAboveTheKeyboardAsync(View snackbarView, View decorView)
	{
		var endsAboveTheKeyboard = await Wait(() => GetGap() is >= 0 and var gap && gap < 2 * GetMaterialMargin(), timeout: 10000);

		Assert.True(endsAboveTheKeyboard, $"The snackbar ends {GetGap()} px above the keyboard: {SoftKeyboardHelpers.Describe()}.");

		int GetGap()
		{
			using var visibleFrame = new Android.Graphics.Rect();
			decorView.GetWindowVisibleDisplayFrame(visibleFrame);

			return visibleFrame.Bottom - GetBottomOnScreen(snackbarView);
		}

		int GetMaterialMargin() => Assert.IsType<FrameLayout.LayoutParams>(snackbarView.LayoutParameters).TopMargin;
	}

	static bool IsPortrait(View decorView) => decorView.Height > decorView.Width;

	// Material gives the snackbar the same margin on every side before it adds the window insets, a display cutout at the side included.
	static async Task AssertKeepsClearOfTheSystemBarsAsync(View snackbarView, View decorView)
	{
		var materialMargin = Assert.IsType<FrameLayout.LayoutParams>(snackbarView.LayoutParameters).TopMargin;

		var keepsClear = await Wait(() => GetGaps() == GetExpectedGaps(), timeout: 10000);

		Assert.True(keepsClear, $"The gaps between the snackbar and the window (left, right, bottom) are {GetGaps()} px instead of {GetExpectedGaps()} px.");

		(int Left, int Right, int Bottom) GetGaps()
		{
			var location = new int[2];
			snackbarView.GetLocationInWindow(location);

			return (location[0], decorView.Width - location[0] - snackbarView.Width, decorView.Height - location[1] - snackbarView.Height);
		}

		(int Left, int Right, int Bottom) GetExpectedGaps()
		{
			var insets = ViewCompat.GetRootWindowInsets(decorView)?.GetInsets(WindowInsetsCompat.Type.SystemBars() | WindowInsetsCompat.Type.DisplayCutout());

			return ((insets?.Left ?? 0) + materialMargin, (insets?.Right ?? 0) + materialMargin, (insets?.Bottom ?? 0) + materialMargin);
		}
	}

	static int GetNavigationBarHeight()
	{
		var resources = AlertsAndroid.Activity.Resources!;
		var identifier = resources.GetIdentifier("navigation_bar_height", "dimen", "android");
		return identifier > 0 ? resources.GetDimensionPixelSize(identifier) : 0;
	}

	// A page at the size of the window, laid out edge to edge as .NET MAUI does, with a field near its top and one at its bottom.
	async Task RunWithFieldsAsync(SoftInput softInputMode, Func<Entry, Entry, View, Task> runTest, double spaceAboveTheFieldAtTheTop = 60)
	{
		await InvokeOnMainThreadAsync(async () =>
		{
			var window = AlertsAndroid.Activity.Window!;
			var previousSoftInputMode = window.Attributes!.SoftInputMode;
			var fieldAtTheTop = new Entry { Text = "Top", HeightRequest = 44, HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.Start };
			var fieldAtTheBottom = new Entry { Text = "Bottom", HeightRequest = 44, HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.End };
			var page = new ContentPage { Content = new Grid { Padding = new Thickness(0, spaceAboveTheFieldAtTheTop, 0, 60), Children = { fieldAtTheTop, fieldAtTheBottom } } };
			page.ToHandler(MauiContext);
			SoftKeyboardHelpers.KeepFocusFromShowingTheKeyboard(fieldAtTheTop);
			SoftKeyboardHelpers.KeepFocusFromShowingTheKeyboard(fieldAtTheBottom);
			var pageView = (View)page.Handler!.PlatformView!;
			WindowCompat.SetDecorFitsSystemWindows(window, false);
			window.SetSoftInputMode(softInputMode);
			AlertsAndroid.Content.AddView(pageView, 0);
			try
			{
				await AssertEventually(() => pageView.Height > 0, timeout: 10000, message: "The page was never laid out.");
				await runTest(fieldAtTheTop, fieldAtTheBottom, window.DecorView);
			}
			finally
			{
				(GetPlatformSnackbar() as MaterialSnackbar)?.Dismiss();
				await SoftKeyboardHelpers.HideAsync();
				AlertsAndroid.Content.RemoveView(pageView);
				page.Handler?.DisconnectHandler();
				window.SetSoftInputMode(previousSoftInputMode);
				WindowCompat.SetDecorFitsSystemWindows(window, true);
			}
		});
	}

	sealed class MultiWindowApplication(params IReadOnlyList<Page> pages) : Application
	{
		protected override Window CreateWindow(IActivationState? activationState) => new(pages[Windows.Count]);
	}

	sealed class ConsumingInsetsListener : Java.Lang.Object, IOnApplyWindowInsetsListener
	{
		public WindowInsetsCompat? OnApplyWindowInsets(View? view, WindowInsetsCompat? insets) => WindowInsetsCompat.Consumed;
	}

	// A subclass can reach the protected Dispose(bool): a Snackbar has no finalizer, so the false overload is otherwise unreachable.
	sealed class DisposableSnackbar : Snackbar
	{
		public void CallDispose(bool isDisposing) => Dispose(isDisposing);
	}
}