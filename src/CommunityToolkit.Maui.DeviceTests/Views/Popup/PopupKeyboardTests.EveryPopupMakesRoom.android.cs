using Android.App;
using Android.Widget;
using AndroidX.Core.View;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Platform;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using AView = Android.Views.View;
using AWindow = Android.Views.Window;
using Button = Microsoft.Maui.Controls.Button;
using NavigationPage = Microsoft.Maui.Controls.NavigationPage;
using ScrollView = Microsoft.Maui.Controls.ScrollView;
using SoftInput = Android.Views.SoftInput;

namespace CommunityToolkit.Maui.DeviceTests;

// Every popup makes room for the keyboard, also one that has nothing to scroll or that cannot get smaller
public partial class PopupKeyboardTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task FocusedEntryBelowAScrollContainerThatCannotShrinkShowsAboveTheKeyboard(bool isContainerHorizontal)
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var layout = new VerticalStackLayout { WidthRequest = 200 };
		var entry = new Entry { Text = "Below the scroll container" };
		var popup = new Popup { Content = layout };
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async _ =>
		{
			var items = Enumerable.Range(1, 50).Select(static number => $"Item {number}").ToArray();
			if (isContainerHorizontal)
			{
				var row = new HorizontalStackLayout();
				foreach (var item in items)
				{
					row.Add(new Label { Text = item });
				}

				layout.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = row });
				layout.Add(new BoxView { HeightRequest = page.Height * 0.7 });
			}
			else
			{
				layout.Add(new CollectionView { HeightRequest = page.Height * 0.7, ItemsSource = items });
			}

			layout.Add(entry);
			await ShowPopupAsync(page, popup);
			var entryBottomWithoutKeyboard = GetBottomOnScreen(entry);

			// Act
			var keyboardTop = await ShowKeyboardAndGetTopOnScreenAsync(entry);

			// Assert
			Assert.True(entryBottomWithoutKeyboard > keyboardTop, $"The keyboard at {keyboardTop} does not reach the entry, which ends at {entryBottomWithoutKeyboard}, so the test cannot fail.");
			await AssertShowsWhollyAboveTheKeyboardAsync(entry, keyboardTop);
		});
	}

	// Moving the popup up only as far as its focused entry needs would leave the button behind the keyboard
	[Fact]
	public async Task ShortPopupWithoutScrollViewShowsTheButtonBelowItsEntryAboveTheKeyboard()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var entry = new Entry { Text = "Entry" };
		var button = new Button { Text = "Button below the entry" };
		var popup = new Popup
		{
			VerticalOptions = LayoutOptions.End,
			Content = new VerticalStackLayout { WidthRequest = 200, Children = { entry, button } }
		};
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async _ =>
		{
			await ShowPopupAsync(page, popup);
			var buttonBottomWithoutKeyboard = GetBottomOnScreen(button);

			// Act
			var keyboardTop = await ShowKeyboardAndGetTopOnScreenAsync(entry);

			// Assert
			Assert.True(buttonBottomWithoutKeyboard > keyboardTop, $"The keyboard at {keyboardTop} does not reach the popup's button, which ends at {buttonBottomWithoutKeyboard}, so the test cannot fail.");
			await AssertShowsWhollyAboveTheKeyboardAsync(entry, keyboardTop);
			await AssertShowsWhollyAboveTheKeyboardAsync(button, keyboardTop);
		});
	}

	[Fact]
	public async Task FocusedLowEntryOfAPopupShownAboveAnotherPopupShowsAboveTheKeyboard()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var lowerPopup = new Popup { Content = new Label { Text = "Lower popup" } };
		var layout = new VerticalStackLayout { WidthRequest = 200 };
		var entry = new Entry { Text = "Low" };
		var upperPopup = new Popup { Content = layout };
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async _ =>
		{
			layout.Add(new BoxView { HeightRequest = page.Height * 0.7 });
			layout.Add(entry);
			await ShowPopupAsync(page, lowerPopup);
			await ShowPopupAsync(page, upperPopup);
			var entryBottomWithoutKeyboard = GetBottomOnScreen(entry);

			// Act
			var keyboardTop = await ShowKeyboardAndGetTopOnScreenAsync(entry);

			// Assert
			Assert.True(entryBottomWithoutKeyboard > keyboardTop, $"The keyboard at {keyboardTop} does not reach the entry, which ends at {entryBottomWithoutKeyboard}, so the test cannot fail.");
			await AssertShowsWhollyAboveTheKeyboardAsync(entry, keyboardTop);
		});
	}

	// Growing changes neither the height of the popup nor the focus, so only a layout pass tells that the Editor reached the keyboard
	[Fact]
	public async Task EditorOfAPopupWithoutScrollViewStaysAboveTheKeyboardWhenItGrows()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var layout = new VerticalStackLayout { WidthRequest = 200 };
		var editor = new Editor { AutoSize = EditorAutoSizeOption.TextChanges, Text = "Line" };
		// At the start, so that each new line moves the bottom of the popup down by the whole height of the line
		var popup = new Popup { VerticalOptions = LayoutOptions.Start, Content = layout };
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async _ =>
		{
			layout.Add(new BoxView { HeightRequest = page.Height * 0.2 });
			layout.Add(editor);
			await ShowPopupAsync(page, popup);
			var editText = EditTextHelpers.GetEditText(editor);

			// Act
			var keyboardTop = await ShowKeyboardAndGetTopOnScreenAsync(editor);

			// Assert
			await AssertShowsWhollyAboveTheKeyboardAsync(GetPlatformView(editor), "Editor", keyboardTop);

			// Arrange
			var heightBeforeTyping = editText.Height;
			var distanceToKeyboard = keyboardTop - GetBottomOnScreen(editor);
			var newLines = string.Concat(Enumerable.Repeat("\nLine", distanceToKeyboard / editText.LineHeight + 3));

			// Act
			editText.Append(newLines);
			editText.SetSelection(editText.Length());

			// Assert
			await AssertEventually(() => editText.Height > heightBeforeTyping + distanceToKeyboard, timeout, message: $"The Editor did not grow by more than the {distanceToKeyboard} px between it and the keyboard, so the test cannot fail.");
			await AssertShowsWhollyAboveTheKeyboardAsync(GetPlatformView(editor), "Editor", keyboardTop);
		});
	}

	// The Editor as a whole cannot be shown, so the popup has to follow its cursor
	[Fact]
	public async Task PopupSlidesUpToTheCursorLineOfAnEditorThatIsTallerThanTheSpaceAboveTheKeyboard()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var editor = new Editor { WidthRequest = 200 };
		var popup = new Popup { Content = editor };
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async _ =>
		{
			editor.HeightRequest = page.Height * 0.8;
			await ShowPopupAsync(page, popup);
			var editText = EditTextHelpers.GetEditText(editor);
			// As many as the Editor shows without scrolling, so that the last one is near its bottom. Not TotalPaddingBottom, which includes the
			// empty space below the text
			var lineCount = (editText.Height - editText.CompoundPaddingTop - editText.CompoundPaddingBottom) / editText.LineHeight;
			editText.Text = string.Join('\n', Enumerable.Repeat("Line", lineCount));
			editText.SetSelection(0);
			await AssertEventually(() => editText.LineCount == lineCount, timeout, message: $"The Editor never showed its {lineCount} lines.");
			var restingTop = GetLocationOnScreen(editText)[1];

			// Act
			var keyboardTop = await ShowKeyboardAndGetTopOnScreenAsync(editor);

			// Assert
			var popupPageLayoutView = GetPlatformView(GetPopupPageLayout(popup));
			var heightAboveKeyboard = keyboardTop - GetLocationOnScreen(popupPageLayoutView)[1] - popupPageLayoutView.PaddingTop;
			Assert.True(editText.Height > heightAboveKeyboard, $"The Editor is {editText.Height} px high and fits in the {heightAboveKeyboard} px above the keyboard, so the test cannot fail.");
			AotSafeAssert.Equal(0, editText.SelectionStart);
			await AssertComesToRestAtAsync(() => GetLocationOnScreen(editText)[1], restingTop, "With the cursor in the first line the top of the Editor");

			// Arrange
			var textLayout = editText.Layout ?? throw new InvalidOperationException("The Editor has no text layout.");
			var lastLineBottom = GetLocationOnScreen(editText)[1] + editText.TotalPaddingTop + textLayout.GetLineBottom(lineCount - 1) - editText.ScrollY;
			Assert.True(lastLineBottom > keyboardTop, $"The last line ends at {lastLineBottom} px, above the keyboard at {keyboardTop}, so the test cannot fail.");

			// Act
			editText.SetSelection(editText.Length());

			// Assert
			var isCursorLineAboveTheKeyboard = await WaitUntilItStaysTrueAsync(() => GetCursorLineBottomOnScreen(editText) <= keyboardTop + positionTolerance);
			Assert.True(isCursorLineAboveTheKeyboard, $"The line of the cursor ends at {GetCursorLineBottomOnScreen(editText)} px, behind the keyboard, which starts at {keyboardTop} px.");
		});
	}

	// The entry stays in its place, so the keyboard hides nothing of it that moving the popup could show
	[Fact]
	public async Task PopupKeepsResizingWhenTheAppClipsTheAreaAroundTheFocusedEntry()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var entry = new Entry { Text = "Entry" };
		// An automatic row keeps the height of the entry when the Grid gets smaller than it
		var grid = new Grid { WidthRequest = 200, IsClippedToBounds = true, RowDefinitions = [new RowDefinition(GridLength.Auto)] };
		grid.Add(entry);
		var popup = new Popup { Content = grid };
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async _ =>
		{
			await ShowPopupAsync(page, popup);
			var popupPageLayout = GetPopupPageLayout(popup);
			var popupPageLayoutView = GetPlatformView(popupPageLayout);
			var topWithoutKeyboard = GetLocationOnScreen(popupPageLayoutView)[1];
			var entryView = GetPlatformView(entry);

			// Act
			var keyboardTop = await ShowKeyboardAndGetTopOnScreenAsync(entry);

			// Assert
			await AssertShowsWhollyAboveTheKeyboardAsync(entry, keyboardTop);

			// Act
			grid.HeightRequest = entry.Height / 2;

			// Assert
			await AssertEventually(() => GetVisibleHeight(entryView) < entryView.Height, timeout, message: "The Grid never clipped the entry, so the test cannot fail.");
			var isInPlaceWithRoomForTheKeyboard = await WaitUntilItStaysTrueAsync(() => popupPageLayout.PopupBorder.TranslationY is 0
				&& GetLocationOnScreen(popupPageLayoutView)[1] == topWithoutKeyboard
				&& Math.Abs(GetBottomPadding() - GetHeightBehindTheKeyboard()) <= positionTolerance);
			Assert.True(isInPlaceWithRoomForTheKeyboard, $"The popup moved, or does not keep clear of the keyboard: it is translated by {popupPageLayout.PopupBorder.TranslationY}, its layout starts at {GetLocationOnScreen(popupPageLayoutView)[1]} px ({topWithoutKeyboard} px without keyboard) and has {GetBottomPadding()} px of bottom padding for the {GetHeightBehindTheKeyboard()} px behind the keyboard.");

			// .NET MAUI pads the native view for the system bars, and the popup's room for the keyboard can be in either padding
			int GetBottomPadding() => popupPageLayoutView.PaddingBottom + ToPixels(popupPageLayoutView, popupPageLayout.Padding.Bottom);
			int GetHeightBehindTheKeyboard() => Math.Max(0, GetBottomOnScreen(popupPageLayoutView) - keyboardTop);
		});
	}

	[Fact]
	public async Task PopupOverAModalPageResizesItsWindowAndNotTheWindowOfTheModalPage()
	{
		// Arrange
		SetupBuilder();
		var popup = new Popup { Content = new Label { Text = "Popup" } };
		var page = CreatePage();
		var modalPage = CreatePage();

		await RunInMauiWindowAsync(page, page, async activity =>
		{
			await page.Navigation.PushModalAsync(modalPage, false);
			await modalPage.OnLoadedAsync(activityTimeout);
			var modalWindow = GetDialogWindow(activity, GetPlatformView(modalPage));
			var adjustModeOfTheModalPage = GetAdjustMode(modalWindow);
			Assert.True(adjustModeOfTheModalPage != SoftInput.AdjustResize, "The window of the modal page already resizes, so this test cannot fail.");
			var activitySoftInputModeBeforeThePopup = GetSoftInputMode(activity);

			// Act
			await ShowPopupAsync(modalPage, popup);

			// Assert
			await AssertEventually(() => GetAdjustMode(GetDialogWindow(activity, GetPlatformView(popup))) == SoftInput.AdjustResize, timeout, message: "The window of the popup does not resize for the keyboard.");
			AotSafeAssert.Equal(adjustModeOfTheModalPage, GetAdjustMode(modalWindow));
			AotSafeAssert.Equal(activitySoftInputModeBeforeThePopup, GetSoftInputMode(activity));

			// Act
			await popup.CloseAsync().WaitAsync(activityTimeout);

			// Assert
			AotSafeAssert.Equal(adjustModeOfTheModalPage, GetAdjustMode(modalWindow));
			AotSafeAssert.Equal(activitySoftInputModeBeforeThePopup, GetSoftInputMode(activity));
		});
	}

	// With a Shell, .NET MAUI shows a popup above a modal NavigationPage in the window of that page
	[Fact]
	public async Task PopupInAModalNavigationPageOfAShellGivesTheSharedWindowItsModeBack()
	{
		// Arrange
		SetupBuilder();
		var popup = new Popup { Content = new Label { Text = "Popup" } };
		var shell = PopupDismissedByNavigationScenarios.CreateShell(out var firstPage);
		var modalPage = CreatePage();

		await RunInMauiWindowAsync(shell, firstPage, async activity =>
		{
			await firstPage.Navigation.PushModalAsync(new NavigationPage(modalPage), false);
			await modalPage.OnLoadedAsync(activityTimeout);
			var sharedWindow = GetDialogWindow(activity, GetPlatformView(modalPage));
			var adjustModeBeforeThePopup = GetAdjustMode(sharedWindow);
			Assert.True(adjustModeBeforeThePopup != SoftInput.AdjustResize, "The window of the modal page already resizes, so this test cannot fail.");

			// Act
			await ShowPopupAsync(modalPage, popup);

			// Assert
			Assert.True(sharedWindow.Equals(GetDialogWindow(activity, GetPlatformView(popup))), "The popup has a window of its own, so this test cannot fail.");
			await AssertEventually(() => GetAdjustMode(sharedWindow) == SoftInput.AdjustResize, timeout, message: "The shared window does not resize for the keyboard while the popup is open.");

			// Act
			await popup.CloseAsync().WaitAsync(activityTimeout);

			// Assert
			AotSafeAssert.Equal(adjustModeBeforeThePopup, GetAdjustMode(sharedWindow));
		});
	}

	// A popup that closed must leave the window, which here stays open for the page and for the next popup
	[Fact]
	public async Task NextPopupInASharedWindowFollowsTheKeyboardAloneAfterTheFirstOneClosed()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), "Before Android 11 (API 30) insets that a test dispatches to a window carry no keyboard.");
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var firstPopup = CreatePopupWithScrollableEntries(out _, out _);
		var secondPopup = CreatePopupWithScrollableEntries(out var entries, out var button);
		var shell = PopupDismissedByNavigationScenarios.CreateShell(out var firstPage);
		var modalPage = CreatePage();

		await RunInMauiWindowAsync(shell, firstPage, async activity =>
		{
			await firstPage.Navigation.PushModalAsync(new NavigationPage(modalPage), false);
			await modalPage.OnLoadedAsync(activityTimeout);
			var sharedWindow = GetDialogWindow(activity, GetPlatformView(modalPage));
			await ShowPopupAsync(modalPage, firstPopup);
			Assert.True(sharedWindow.Equals(GetDialogWindow(activity, GetPlatformView(firstPopup))), "The popup has a window of its own, so this test cannot fail.");
			var firstPopupPageLayout = GetPopupPageLayout(firstPopup);
			var paddingWithoutKeyboard = firstPopupPageLayout.Padding;

			// Act
			DispatchKeyboardHeight(sharedWindow.DecorView, sharedWindow.DecorView.Height * 4 / 10);

			// Assert
			Assert.True(firstPopupPageLayout.Padding.Bottom > paddingWithoutKeyboard.Bottom, "The open popup did not make room for the dispatched keyboard, so the test cannot fail.");

			// Act
			await firstPopup.CloseAsync().WaitAsync(activityTimeout);
			// Another height than before, because a popup that still listens would leave its padding alone for the same one
			DispatchKeyboardHeight(sharedWindow.DecorView, sharedWindow.DecorView.Height / 2);

			// Assert
			AotSafeAssert.Equal(paddingWithoutKeyboard, firstPopupPageLayout.Padding);

			// Arrange
			// So that no view of the window keeps padding for a keyboard that is not there
			ViewCompat.RequestApplyInsets(sharedWindow.DecorView);
			await ShowPopupAsync(modalPage, secondPopup);
			var buttonBottomWithoutKeyboard = GetBottomOnScreen(button);

			// Act
			var keyboardTop = await ShowKeyboardAndGetTopOnScreenAsync(entries[0]);

			// Assert
			Assert.True(buttonBottomWithoutKeyboard > keyboardTop, $"The keyboard at {keyboardTop} does not reach the popup's button, which ends at {buttonBottomWithoutKeyboard}, so the test cannot fail.");
			await AssertShowsWhollyAboveTheKeyboardAsync(button, keyboardTop);
			await AssertShowsWhollyAboveTheKeyboardAsync(entries[0], keyboardTop);
		});
	}

	// To the window's top view, so that whatever still listens there hears of the keyboard
	static void DispatchKeyboardHeight(AView decorView, int height)
	{
		var windowInsets = ViewCompat.GetRootWindowInsets(decorView) ?? throw new InvalidOperationException("The window has no insets.");
		var builder = new WindowInsetsCompat.Builder(windowInsets);
		var keyboardInsets = AndroidX.Core.Graphics.Insets.Of(0, 0, 0, height) ?? throw new InvalidOperationException("Android returned no Insets.");
		builder.SetInsets(WindowInsetsCompat.Type.Ime(), keyboardInsets);

		ViewCompat.DispatchApplyWindowInsets(decorView, builder.Build() ?? throw new InvalidOperationException("Android returned no WindowInsets."));
	}

	static int GetCursorLineBottomOnScreen(EditText editText)
	{
		using var cursorLine = new Android.Graphics.Rect();
		editText.GetFocusedRect(cursorLine);

		return GetLocationOnScreen(editText)[1] + cursorLine.Bottom - editText.ScrollY;
	}

	static AWindow GetDialogWindow(Activity activity, AView view)
	{
		var dialogWindows = activity.GetFragmentManager()?.Fragments.OfType<AndroidX.Fragment.App.DialogFragment>().Select(static dialogFragment => dialogFragment.Dialog?.Window);

		return dialogWindows?.FirstOrDefault(window => window?.DecorView.Equals(view.RootView) is true) ?? throw new InvalidOperationException("The view is not in the window of a dialog.");
	}

	static SoftInput GetAdjustMode(AWindow window) =>
		(window.Attributes?.SoftInputMode ?? throw new InvalidOperationException("The window has no attributes.")) & SoftInput.MaskAdjust;
}