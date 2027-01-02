using System.Diagnostics;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Views.InputMethods;
using CommunityToolkit.Maui.Core.Platform;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit.Sdk;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using AView = Android.Views.View;

namespace CommunityToolkit.Maui.DeviceTests;

// The popup moves and resizes together with the keyboard's animation, opening and closing
public partial class PopupKeyboardTests
{
	const string holdingTheKeyboardNeedsAndroid11 = "A test can only take control of the keyboard's animation on Android 11 (API 30) and later.";
	const string slowingTheKeyboardDownNeedsAndroid11 = "Before Android 11 (API 30) the system animates the keyboard's own window, which a test cannot slow down.";

	// Layout rounds each view to whole pixels, and Android's opening curve overshoots by a pixel or two
	const int positionTolerance = 3;

	// Less than the popup's bottom padding and margin, so a popup that shrinks for the keyboard would cut off an entry that ends this high above it
	const int entryDistanceAboveKeyboardInDips = 20;

	// So slow that a move with the keyboard cannot be mistaken for the 250 ms in which Android pans a window
	const float keyboardAnimationSlowDown = 20;

	static readonly TimeSpan longestKeyboardAnimation = GetLongestKeyboardAnimation(keyboardAnimationSlowDown);
	static readonly TimeSpan shortestMoveWithTheKeyboard = TimeSpan.FromMilliseconds(750);
	static readonly TimeSpan frameDelayAllowance = TimeSpan.FromSeconds(1);
	// A frame of a display with 60 Hz, slowed down like the keyboard
	static readonly TimeSpan longestFrameWithoutStall = TimeSpan.FromSeconds(keyboardAnimationSlowDown / 60);
	static readonly TimeSpan timeAtRestBeforeAMoveIsOver = TimeSpan.FromSeconds(1);
	static readonly TimeSpan transitionTimeout = TimeSpan.FromSeconds(30);

	static readonly int[] heldKeyboardPercentages = [75, 50, 25, 50, 75];
	static readonly int[] openingKeyboardPercentages = [25, 50, 75, 100];

	[Fact]
	public async Task PopupWithScrollableEntriesEndsAboveTheKeyboardAtEveryHeightThatItIsHeldAt()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), holdingTheKeyboardNeedsAndroid11);
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var popup = CreatePopupWithScrollableEntries(out var entries, out _);
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async _ =>
		{
			await ShowPopupAsync(page, popup);
			var popupBottom = new ShrinkingPopupBottom(popup);
			var keyboardTop = await ShowKeyboardAndGetTopOnScreenAsync(entries[0]);
			Assert.True(popupBottom.RestingPosition > keyboardTop, $"The keyboard at {keyboardTop} does not reach the popup, which ends at {popupBottom.RestingPosition}, so the test cannot fail.");
			using var keyboard = await HeldKeyboard.TakeAsync(GetPlatformView(popup), activityTimeout);

			foreach (var percent in heldKeyboardPercentages)
			{
				// Act
				var keyboardHeight = await keyboard.HoldAsync(percent);

				// Assert
				await popupBottom.AssertIsAboveAsync(keyboardHeight);
			}
		});
	}

	[Fact]
	public async Task TallPopupSlidesWithAHeldKeyboardWhileTheDimmedPageKeepsItsHeight()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), holdingTheKeyboardNeedsAndroid11);
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async _ =>
		{
			var popup = CreateTallPopup(page.Height, out var entry);
			await ShowPopupAsync(page, popup);
			var editText = EditTextHelpers.GetEditText(entry);
			var dimmedPage = GetPlatformView(GetPopupPage(popup));
			var dimmedPageHeight = dimmedPage.Height;
			var restingFieldBottom = GetBottomOnScreen(editText);
			var windowBottom = GetBottomOnScreen(editText.RootView ?? throw new InvalidOperationException("The entry is not in a window."));
			var keyboardTop = await ShowKeyboardAndGetTopOnScreenAsync(entry);
			Assert.True(restingFieldBottom > keyboardTop, $"The keyboard at {keyboardTop} does not reach the entry, which ends at {restingFieldBottom}, so the test cannot fail.");
			await AssertShowsWhollyAboveTheKeyboardAsync(entry, keyboardTop);
			using var keyboard = await HeldKeyboard.TakeAsync(GetPlatformView(popup), activityTimeout);

			foreach (var percent in heldKeyboardPercentages)
			{
				// Act
				var keyboardHeight = await keyboard.HoldAsync(percent);

				// Assert
				await AssertComesToRestAtAsync(() => GetBottomOnScreen(editText), Math.Min(restingFieldBottom, windowBottom - keyboardHeight), $"With the keyboard held at {keyboardHeight} px the bottom of the focused entry");
				AotSafeAssert.Equal(dimmedPageHeight, dimmedPage.Height);
			}
		});
	}

	// The back gesture of Android 16 that the user cancels ends like this
	[Fact]
	public async Task PopupGoesBackToItsOpenPlaceWhenAHeldKeyboardIsShownAgain()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), holdingTheKeyboardNeedsAndroid11);
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var popup = CreatePopupWithScrollableEntries(out var entries, out _);
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async _ =>
		{
			await ShowPopupAsync(page, popup);
			var popupBottom = new ShrinkingPopupBottom(popup);
			await ShowKeyboardAndGetTopOnScreenAsync(entries[0]);
			await AssertEventually(() => popupBottom.CurrentPosition < popupBottom.RestingPosition, timeout, message: "The popup never made room for the keyboard.");
			await WaitUntilSteadyAsync(popup);
			var openPosition = popupBottom.CurrentPosition;
			using var keyboard = await HeldKeyboard.TakeAsync(GetPlatformView(popup), activityTimeout);

			// Act
			var keyboardHeight = await keyboard.HoldAsync(50);

			// Assert
			await popupBottom.AssertIsAboveAsync(keyboardHeight);

			// Act
			await keyboard.FinishAsync(isShown: true);

			// Assert
			await AssertComesToRestAtAsync(() => popupBottom.CurrentPosition, openPosition, "With the keyboard shown again the popup's bottom");
		});
	}

	[Fact]
	public async Task PopupIsAtRestAndStaysThereWhenAHeldKeyboardIsHidden()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), holdingTheKeyboardNeedsAndroid11);
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var popup = CreatePopupWithScrollableEntries(out var entries, out _);
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async _ =>
		{
			await ShowPopupAsync(page, popup);
			var popupBottom = new ShrinkingPopupBottom(popup);
			await ShowKeyboardAndGetTopOnScreenAsync(entries[0]);
			using var keyboard = await HeldKeyboard.TakeAsync(GetPlatformView(popup), activityTimeout);

			// Act
			var keyboardHeight = await keyboard.HoldAsync(50);

			// Assert
			await popupBottom.AssertIsAboveAsync(keyboardHeight);
			Assert.True(popupBottom.CurrentPosition < popupBottom.RestingPosition, "The keyboard held at half its height does not move the popup, so the test cannot fail.");

			// Act
			await keyboard.FinishAsync(isShown: false);

			// Assert
			await AssertComesToRestAtAsync(() => popupBottom.CurrentPosition, popupBottom.RestingPosition, "With the keyboard hidden the popup's bottom");

			// Act
			await WaitForFramesAsync(GetPlatformView(popup), 10);

			// Assert
			AotSafeAssert.Equal(popupBottom.RestingPosition, popupBottom.CurrentPosition);
		});
	}

	[Fact]
	public async Task PopupShownAfterOneThatClosedWhileTheKeyboardWasHeldIsInItsPlace()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), holdingTheKeyboardNeedsAndroid11);
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var firstPopup = CreatePopupWithScrollableEntries(out var entries, out _);
		var secondPopup = CreatePopupWithScrollableEntries(out _, out _);
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async activity =>
		{
			var activityAdjustMode = GetSoftInputMode(activity) & SoftInput.MaskAdjust;
			Assert.True(activityAdjustMode != SoftInput.AdjustResize, "The activity already resizes, so this test cannot tell whether the popup's window got its mode back.");
			await ShowPopupAsync(page, firstPopup);
			var firstPopupBottom = new ShrinkingPopupBottom(firstPopup);
			var firstPopupWindow = GetDialogWindow(activity, GetPlatformView(firstPopup));
			await ShowKeyboardAndGetTopOnScreenAsync(entries[0]);
			using var keyboard = await HeldKeyboard.TakeAsync(GetPlatformView(firstPopup), activityTimeout);

			// Act
			var keyboardHeight = await keyboard.HoldAsync(50);

			// Assert
			await firstPopupBottom.AssertIsAboveAsync(keyboardHeight);
			Assert.True(firstPopupBottom.CurrentPosition < firstPopupBottom.RestingPosition, "The keyboard held at half its height does not move the popup, so the test cannot fail.");

			// Act
			await firstPopup.CloseAsync().WaitAsync(activityTimeout);

			// Assert
			AotSafeAssert.Equal(activityAdjustMode, GetAdjustMode(firstPopupWindow));

			// Arrange
			var pageView = GetPlatformView(page);
			Assert.True(await SoftKeyboardHelpers.WaitUntilHiddenInAsync(pageView), $"The soft keyboard did not hide after the first popup closed: {SoftKeyboardHelpers.DescribeWindowOf(pageView)}.");

			// Act
			await ShowPopupAsync(page, secondPopup);

			// Assert
			var secondPopupBottom = new ShrinkingPopupBottom(secondPopup);
			await AssertComesToRestAtAsync(() => secondPopupBottom.CurrentPosition, firstPopupBottom.RestingPosition, "The second popup's bottom");
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task PopupMovesStepByStepWithTheKeyboardWhenItOpensClosesAndOpensAgain(bool isTooTallToShrink)
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), slowingTheKeyboardDownNeedsAndroid11);
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async _ =>
		{
			Popup popup;
			Entry entry;
			if (isTooTallToShrink)
			{
				popup = CreateTallPopup(page.Height, out entry);
			}
			else
			{
				popup = CreatePopupWithScrollableEntries(out var entries, out var _);
				entry = entries[0];
			}

			await ShowPopupAsync(page, popup);
			var popupView = GetPlatformView(popup);
			// A popup that slides moves its focused entry with it; one that shrinks moves its bottom edge
			var movingView = isTooTallToShrink ? EditTextHelpers.GetEditText(entry) : GetPlatformView(GetBorder(popup));
			var distanceToKeyboard = isTooTallToShrink ? 0 : GetBottomMarginInPixels(popup);
			var restingBottom = GetBottomOnScreen(movingView);
			SoftKeyboardHelpers.KeepFocusFromShowingTheKeyboard(entry);
			var visibleFrame = await VisibleFrame.RecordWithoutKeyboardAsync(popupView);
			SoftKeyboardHelpers.EnsureFocused(entry);
			using var slowedAnimations = new SlowedAnimations(keyboardAnimationSlowDown);

			int GetPosition() => GetBottomOnScreen(movingView);
			int GetOpenPosition() => Math.Min(restingBottom, GetVisibleBottom(popupView) - distanceToKeyboard);
			async Task ShowTheKeyboardAsync() => Assert.True(await SoftKeyboardHelpers.TryShowAsync(entry), "The keyboard could not be asked for.");
			async Task HideTheKeyboardAsync() => await entry.HideKeyboardAsync();

			// Act
			var opening = await RecordMoveAsync(popupView, GetPosition, GetOpenPosition, ShowTheKeyboardAsync, keyboardAnimationSlowDown);

			// Assert
			Assert.True(visibleFrame.ShowsKeyboard, $"The keyboard did not open: {visibleFrame}.");
			AssertMovedStepByStep(opening, restingBottom, GetOpenPosition(), "opening");

			// Arrange
			var openBottom = GetPosition();

			// Act
			var closing = await RecordMoveAsync(popupView, GetPosition, () => restingBottom, HideTheKeyboardAsync, keyboardAnimationSlowDown);

			// Assert
			AssertMovedStepByStep(closing, openBottom, restingBottom, "closing");

			// Act
			var reopening = await RecordMoveAsync(popupView, GetPosition, GetOpenPosition, ShowTheKeyboardAsync, keyboardAnimationSlowDown);

			// Assert
			AssertMovedStepByStep(reopening, restingBottom, GetOpenPosition(), "opening again");
		});
	}

	// A popup that slides is drawn away from where its layout has it, and a tap counts for where the user sees it
	[Fact]
	public async Task TapOnAPopupThatSlidUpKeepsItOpenAndATapBesideItClosesIt()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var tapsOutsideOfPopup = 0;
		var options = new PopupOptions { OnTappingOutsideOfPopup = () => tapsOutsideOfPopup++ };
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async _ =>
		{
			var layout = new VerticalStackLayout { WidthRequest = 200 };
			var entry = new Entry { Text = "Low" };
			// Too tall to fit above the keyboard, and short enough for its top to stay on or near the screen when it slides up
			layout.Add(new BoxView { HeightRequest = page.Height * 0.6 });
			layout.Add(entry);
			var popup = new Popup { Content = layout };
			var closedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			popup.Closed += (_, _) => closedSource.TrySetResult();
			await ShowPopupAsync(page, popup, options);
			var border = GetPlatformView(GetBorder(popup));
			var overlay = GetPlatformView(GetPopupPageLayout(popup).TapGestureGestureOverlay);
			var restingTop = GetLocationOnScreen(border)[1];
			var keyboardTop = await ShowKeyboardAndGetTopOnScreenAsync(entry);
			await AssertShowsWhollyAboveTheKeyboardAsync(entry, keyboardTop);
			var slidTop = GetLocationOnScreen(border)[1];
			var highestTappableTop = Math.Max(slidTop, GetLocationOnScreen(overlay)[1]);
			Assert.True(restingTop - highestTappableTop > 2 * positionTolerance, $"The popup did not slide up far enough: its top was at {restingTop} px and is at {slidTop} px, so the test cannot fail.");
			// Where the popup is drawn now, and was not before it slid
			var tapY = (highestTappableTop + restingTop) / 2;
			var popupLeft = GetLocationOnScreen(border)[0];

			// Act
			Tap(border.RootView, popupLeft + border.Width / 2, tapY);

			// Assert
			Assert.False(await Wait(() => tapsOutsideOfPopup > 0, 1000, pollInterval), $"A tap on the popup at {tapY} px, above the {restingTop} px where its top was before it slid up, counted as a tap outside of it.");

			// Act
			Tap(border.RootView, (GetLocationOnScreen(overlay)[0] + popupLeft) / 2, tapY);

			// Assert
			await closedSource.Task.WaitAsync(activityTimeout);
			AotSafeAssert.Equal(1, tapsOutsideOfPopup);
		});
	}

	[Fact]
	public async Task TallPopupWhoseEntryEndsJustAboveTheKeyboardKeepsItsHeightAtEveryHeightThatTheKeyboardIsHeldAt()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), holdingTheKeyboardNeedsAndroid11);
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async _ =>
		{
			var (popup, entry) = await ShowPopupWithEntryJustAboveTheKeyboardAsync(page);
			var popupView = GetPlatformView(popup);
			var border = GetPlatformView(GetBorder(popup));
			var restingHeight = border.Height;
			var editText = EditTextHelpers.GetEditText(entry);
			SoftKeyboardHelpers.KeepFocusFromShowingTheKeyboard(entry);
			var visibleFrame = await VisibleFrame.RecordWithoutKeyboardAsync(popupView);
			SoftKeyboardHelpers.EnsureFocused(entry);
			await AssertEventually(() => editText.IsFocused, timeout, message: "The entry never got the focus.");
			await WaitForFramesAsync(popupView, 2);
			using var recorder = new DrawnFrameRecorder(popupView, () => border.Height);
			recorder.StartRecording();

			try
			{
				// Act
				// Taken while the keyboard is hidden, so that the popup hears of it as of a keyboard that is about to open
				using var keyboard = await HeldKeyboard.TakeAsync(popupView, activityTimeout);
				foreach (var percent in openingKeyboardPercentages)
				{
					await keyboard.HoldAsync(percent);
				}

				await keyboard.FinishAsync(isShown: true);

				// Assert
				Assert.True(await visibleFrame.WaitUntilTheKeyboardShowsSteadilyAsync(timeout), $"The keyboard did not open: {visibleFrame}.");
				await AssertShowsWhollyAboveTheKeyboardAsync(entry, GetVisibleBottom(popupView));
			}
			finally
			{
				recorder.StopRecording();
			}

			AssertKeptItsHeight(recorder.Frames, restingHeight);
		});
	}

	[Fact]
	public async Task TallPopupWhoseEntryEndsJustAboveTheKeyboardKeepsItsHeightWhileTheKeyboardOpens()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async _ =>
		{
			var (popup, entry) = await ShowPopupWithEntryJustAboveTheKeyboardAsync(page);
			var popupView = GetPlatformView(popup);
			var border = GetPlatformView(GetBorder(popup));
			var restingHeight = border.Height;
			SoftKeyboardHelpers.KeepFocusFromShowingTheKeyboard(entry);
			var visibleFrame = await VisibleFrame.RecordWithoutKeyboardAsync(popupView);
			SoftKeyboardHelpers.EnsureFocused(entry);
			using var slowedAnimations = new SlowedAnimations(keyboardAnimationSlowDown);

			async Task ShowTheKeyboardAsync() => Assert.True(await SoftKeyboardHelpers.TryShowAsync(entry), "The keyboard could not be asked for.");

			// Act
			var opening = await RecordMoveAsync(popupView, () => border.Height, () => restingHeight, ShowTheKeyboardAsync, keyboardAnimationSlowDown);

			// Assert
			Assert.True(visibleFrame.ShowsKeyboard, $"The keyboard did not open: {visibleFrame}.");
			AssertKeptItsHeight(opening, restingHeight);
			await AssertShowsWhollyAboveTheKeyboardAsync(entry, GetVisibleBottom(popupView));
		});
	}

	// AdjustPan does not move such a view either, and what the user edits in it can be near its top
	[Fact]
	public async Task PopupStaysInPlaceWhenATallTextEditorWithoutACursorLineGetsTheKeyboard()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder(static builder => builder.ConfigureMauiHandlers(static handlers => handlers.AddHandler<TallTextEditor, TallTextEditorHandler>()));
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async _ =>
		{
			var (measuredKeyboardTop, _) = await MeasureKeyboardAsync(page);
			var pageContext = GetPlatformView(page).Context ?? throw new InvalidOperationException("The page's view has no context.");
			// As high as the keyboard's top is from the top of the screen, which is more than the popup has free above the keyboard
			var textEditor = new TallTextEditor { WidthRequest = 200, HeightRequest = pageContext.FromPixels(measuredKeyboardTop) };
			var popup = new Popup { Content = textEditor };
			await ShowPopupAsync(page, popup);
			var editorView = GetPlatformView(textEditor);
			Assert.True(editorView.Height >= measuredKeyboardTop - positionTolerance, $"The text editor is {editorView.Height} px high instead of {measuredKeyboardTop} px.");
			var restingTop = GetLocationOnScreen(editorView)[1];
			var visibleFrame = await VisibleFrame.RecordWithoutKeyboardAsync(editorView);

			// Act
			Assert.True(editorView.RequestFocus(), "The text editor did not take the focus.");
			var inputMethodManager = editorView.Context?.GetSystemService(Context.InputMethodService) as InputMethodManager ?? throw new InvalidOperationException("There is no input method manager.");
			await AssertEventually(() => inputMethodManager.ShowSoftInput(editorView, ShowFlags.Implicit), timeout, message: "The keyboard could not be asked for.");

			// Assert
			Assert.True(await visibleFrame.WaitUntilTheKeyboardShowsSteadilyAsync(timeout), $"The keyboard did not open: {visibleFrame}.");
			var keyboardTop = GetVisibleBottom(editorView);
			Assert.True(restingTop + editorView.Height > keyboardTop, $"The keyboard at {keyboardTop} does not reach the text editor, which ends at {restingTop + editorView.Height}, so the test cannot fail.");
			await AssertComesToRestAtAsync(() => GetLocationOnScreen(editorView)[1], restingTop, "With the keyboard open the top of the text editor");
		});
	}

	// The keyboard's height is only known while it is open
	static async Task<(int KeyboardTop, int EntryBottom)> MeasureKeyboardAsync(Page page)
	{
		var popup = CreateFormPopup(0, out var entry);
		await ShowPopupAsync(page, popup);
		var entryBottom = GetBottomOnScreen(EditTextHelpers.GetEditText(entry));
		var keyboardTop = await ShowKeyboardAndGetTopOnScreenAsync(entry);

		// Hidden while this window is still there to watch: a slow input method can otherwise keep the keyboard up into the next popup
		await entry.HideKeyboardAsync();
		var popupView = GetPlatformView(popup);
		Assert.True(await SoftKeyboardHelpers.WaitUntilHiddenInAsync(popupView), $"The soft keyboard did not hide after it was measured: {SoftKeyboardHelpers.DescribeWindowOf(popupView)}.");
		await popup.CloseAsync().WaitAsync(activityTimeout);

		return (keyboardTop, entryBottom);
	}

	static async Task<(Popup Popup, Entry Entry)> ShowPopupWithEntryJustAboveTheKeyboardAsync(Page page)
	{
		var (keyboardTop, entryBottomWithoutSpaceAbove) = await MeasureKeyboardAsync(page);
		var pageView = GetPlatformView(page);
		var gap = ToPixels(pageView, entryDistanceAboveKeyboardInDips);
		var spaceAbove = (pageView.Context ?? throw new InvalidOperationException("The view has no context.")).FromPixels(keyboardTop - gap - entryBottomWithoutSpaceAbove);
		var popup = CreateFormPopup(spaceAbove, out var entry);
		await ShowPopupAsync(page, popup);

		var entryBottom = GetBottomOnScreen(EditTextHelpers.GetEditText(entry));
		Assert.True(Math.Abs(keyboardTop - gap - entryBottom) <= positionTolerance, $"The entry should end {gap} px above the keyboard, which starts at {keyboardTop}, and it ends at {entryBottom}.");
		var popupBottom = GetBottomOnScreen(GetPlatformView(GetBorder(popup)));
		Assert.True(popupBottom > keyboardTop, $"The popup ends at {popupBottom}, above the keyboard at {keyboardTop}, so it does not have to shrink and the test cannot fail.");

		return (popup, entry);
	}

	// A form with more below its entry, so that the popup has to shrink well before that would cut off the entry
	static Popup CreateFormPopup(double spaceAboveEntry, out Entry entry)
	{
		entry = new Entry { Text = "Above the keyboard" };
		var layout = new VerticalStackLayout { WidthRequest = 200 };
		layout.Add(new BoxView { HeightRequest = spaceAboveEntry });
		layout.Add(entry);
		layout.Add(new BoxView { HeightRequest = 100 });

		// At the start, so that the space above the entry alone decides where the entry is
		return new Popup { VerticalOptions = LayoutOptions.Start, Content = layout };
	}

	static void AssertKeptItsHeight(IReadOnlyList<DrawnFrame> frames, int restingHeight) => Assert.True(
		frames.All(frame => frame.Position == restingHeight),
		$"The popup was {restingHeight} px high before the keyboard opened, and the heights that it was drawn with are {Describe(frames)}.");

	static Popup CreateTallPopup(double pageHeight, out Entry entry)
	{
		entry = new Entry { Text = "Low" };
		// The entry ends far below the keyboard's top, so the popup slides for most of the keyboard's way, and nothing in it can shrink or scroll
		var layout = new VerticalStackLayout { WidthRequest = 200 };
		layout.Add(new BoxView { HeightRequest = pageHeight * 0.75 });
		layout.Add(entry);

		return new Popup { Content = layout };
	}

	static Border GetBorder(Popup popup) => popup.Parent as Border ?? throw new InvalidOperationException("The popup has no Border.");

	static PopupPage.PopupPageLayout GetPopupPageLayout(Popup popup) => GetBorder(popup).Parent as PopupPage.PopupPageLayout ?? throw new InvalidOperationException("The popup has no PopupPageLayout.");

	static PopupPage GetPopupPage(Popup popup) => GetPopupPageLayout(popup).Parent as PopupPage ?? throw new InvalidOperationException("The popup has no PopupPage.");

	static int ToPixels(AView view, double value) => (int)Math.Round((view.Context ?? throw new InvalidOperationException("The view has no context.")).ToPixels(value));

	static int GetBottomMarginInPixels(Popup popup) => ToPixels(GetPlatformView(popup), GetBorder(popup).Margin.Bottom);

	static async Task AssertComesToRestAtAsync(Func<int> getPosition, int expectedPosition, string description)
	{
		var isAtPosition = await WaitUntilItStaysTrueAsync(() => Math.Abs(getPosition() - expectedPosition) <= positionTolerance);

		Assert.True(isAtPosition, $"{description} should be at {expectedPosition} px (within {positionTolerance} px), it is at {getPosition()} px.");
	}

	static async Task WaitForFramesAsync(AView view, int frameCount)
	{
		for (var frame = 0; frame < frameCount; frame++)
		{
			var frameSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			view.PostOnAnimation(new Java.Lang.Runnable(() => frameSource.TrySetResult()));
			await frameSource.Task.WaitAsync(activityTimeout);
		}
	}

	// Through the window's top view, so that the hit test sees each view where it is drawn
	static void Tap(AView? decorView, int xOnScreen, int yOnScreen)
	{
		ArgumentNullException.ThrowIfNull(decorView);
		var decorViewLocation = GetLocationOnScreen(decorView);
		var x = xOnScreen - decorViewLocation[0];
		var y = yOnScreen - decorViewLocation[1];
		var downTime = SystemClock.UptimeMillis();

		using var down = MotionEvent.Obtain(downTime, downTime, MotionEventActions.Down, x, y, 0) ?? throw new InvalidOperationException("Android returned no MotionEvent.");
		using var up = MotionEvent.Obtain(downTime, downTime + 50, MotionEventActions.Up, x, y, 0) ?? throw new InvalidOperationException("Android returned no MotionEvent.");
		decorView.DispatchTouchEvent(down);
		decorView.DispatchTouchEvent(up);
	}

	// The longest animation of the keyboard is the 340 ms in which Android hides it
	static TimeSpan GetLongestKeyboardAnimation(float slowDown) => TimeSpan.FromMilliseconds(340 * slowDown);

	// Nothing under the library's decor view hears the keyboard's animation, so its end is only known by the time that it takes
	static async Task<IReadOnlyList<DrawnFrame>> RecordMoveAsync(AView popupView, Func<int> getPosition, Func<int> getExpectedEndPosition, Func<Task> moveKeyboard, float slowDown)
	{
		using var recorder = new DrawnFrameRecorder(popupView, getPosition);
		recorder.StartRecording();
		try
		{
			await moveKeyboard();

			var isAtRest = await Wait(
				() => recorder.Elapsed >= GetLongestKeyboardAnimation(slowDown) + frameDelayAllowance
					&& recorder.Elapsed - recorder.LastMoveTime >= timeAtRestBeforeAMoveIsOver
					&& Math.Abs(getPosition() - getExpectedEndPosition()) <= positionTolerance,
				(int)transitionTimeout.TotalMilliseconds,
				pollInterval);

			Assert.True(isAtRest, $"The popup never came to rest at {getExpectedEndPosition()} px, it is at {getPosition()} px. Drawn positions: {Describe(recorder.Frames)}.");
		}
		finally
		{
			recorder.StopRecording();
		}

		return recorder.Frames;
	}

	static void AssertMovedStepByStep(IReadOnlyList<DrawnFrame> frames, int startPosition, int endPosition, string transition)
	{
		var distance = endPosition - startPosition;
		var description = $"While {transition}, from {startPosition} px to {endPosition} px, the drawn positions were {Describe(frames)}";
		Assert.True(Math.Abs(distance) > 2 * positionTolerance, $"The popup has nowhere to move, so the test cannot fail. {description}.");

		var direction = Math.Sign(distance);
		var furthestProgress = 0;
		TimeSpan? firstMoveTime = null;
		var lastMoveTime = TimeSpan.Zero;
		for (var index = 1; index < frames.Count; index++)
		{
			var step = frames[index].Position - frames[index - 1].Position;
			if (step is 0)
			{
				continue;
			}

			firstMoveTime ??= frames[index].Time;
			lastMoveTime = frames[index].Time;
			Assert.True(Math.Abs(step) <= GetLargestAllowedStep(Math.Abs(distance) / 2, frames[index]), $"One frame moved the popup by {step} px, more than half of the whole way, and the longest stall before it took {frames[index].LongestStall.TotalMilliseconds:F0} ms. {description}.");

			var progress = (frames[index].Position - startPosition) * direction;
			Assert.True(progress >= furthestProgress - positionTolerance, $"The popup moved back by {furthestProgress - progress} px. {description}.");
			furthestProgress = Math.Max(furthestProgress, progress);
		}

		Assert.True(firstMoveTime is not null, $"The popup did not move. {description}.");
		var moveDuration = lastMoveTime - (firstMoveTime ?? lastMoveTime);
		Assert.True(moveDuration >= shortestMoveWithTheKeyboard, $"The popup moved within {moveDuration.TotalMilliseconds:F0} ms, so not together with the keyboard, which takes {longestKeyboardAnimation.TotalMilliseconds:F0} ms here. {description}.");
		Assert.True(moveDuration <= longestKeyboardAnimation + frameDelayAllowance, $"The popup still moved {moveDuration.TotalMilliseconds:F0} ms after it started, so after the keyboard's animation ended. {description}.");
	}

	// An animation goes on while a slow emulator draws nothing, so the first frame after a stall rightly shows the popup further on its way
	static double GetLargestAllowedStep(double largestStepWithoutStall, DrawnFrame frame) => largestStepWithoutStall * Math.Max(1, frame.LongestStall / longestFrameWithoutStall);

	static string Describe(IReadOnlyList<DrawnFrame> frames) => string.Join(", ", frames
		.Where((frame, index) => index is 0 || frame.Position != frames[index - 1].Position)
		.Select(static frame => FormattableString.Invariant($"{frame.Position} px at {frame.Time.TotalMilliseconds:F0} ms")));

	// The bottom edge of a popup that gets smaller for the keyboard. Created while no keyboard shows.
	sealed class ShrinkingPopupBottom
	{
		readonly AView border;
		readonly int bottomMargin;
		readonly int windowBottom;

		public ShrinkingPopupBottom(Popup popup)
		{
			border = GetPlatformView(GetBorder(popup));
			bottomMargin = GetBottomMarginInPixels(popup);
			windowBottom = GetBottomOnScreen(border.RootView ?? throw new InvalidOperationException("The popup is not in a window."));
			RestingPosition = GetBottomOnScreen(border);
		}

		public int RestingPosition { get; }

		public int CurrentPosition => GetBottomOnScreen(border);

		public Task AssertIsAboveAsync(int keyboardHeight) =>
			AssertComesToRestAtAsync(() => CurrentPosition, Math.Min(RestingPosition, windowBottom - keyboardHeight - bottomMargin), $"With the keyboard held at {keyboardHeight} px the popup's bottom");
	}

	// The keyboard under the test's control: the window gets the same callbacks and insets as while Android or the back gesture animates it
	sealed class HeldKeyboard : Java.Lang.Object, IWindowInsetsAnimationControlListener
	{
		readonly TaskCompletionSource<IWindowInsetsAnimationController> readySource = new(TaskCreationOptions.RunContinuationsAsynchronously);
		readonly TaskCompletionSource finishedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
		readonly CancellationSignal cancellationSignal = new();
		readonly AView view;

		IWindowInsetsAnimationController? controller;

		HeldKeyboard(AView view) => this.view = view;

		IWindowInsetsAnimationController Controller => controller ?? throw new InvalidOperationException("The keyboard is not under control.");

		// The keyboard must be open, or a text editor of this window must have the focus
		public static async Task<HeldKeyboard> TakeAsync(AView view, TimeSpan timeout)
		{
			// The platform analyzer does not see the skip of the calling test
			if (!OperatingSystem.IsAndroidVersionAtLeast(30))
			{
				throw new SkipException(holdingTheKeyboardNeedsAndroid11);
			}

			var windowInsetsController = view.WindowInsetsController ?? throw new InvalidOperationException("The view has no WindowInsetsController.");
			var keyboard = new HeldKeyboard(view);
			try
			{
				// A duration of -1: the animation lasts until it is finished
				windowInsetsController.ControlWindowInsetsAnimation(Android.Views.WindowInsets.Type.Ime(), -1, null, keyboard.cancellationSignal, keyboard);
				keyboard.controller = await keyboard.readySource.Task.WaitAsync(timeout);
			}
			catch
			{
				keyboard.Dispose();
				throw;
			}

			return keyboard;
		}

		public async Task<int> HoldAsync(int percent)
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(30))
			{
				throw new SkipException(holdingTheKeyboardNeedsAndroid11);
			}

			var hiddenHeight = Controller.HiddenStateInsets.Bottom;
			var height = hiddenHeight + (Controller.ShownStateInsets.Bottom - hiddenHeight) * percent / 100;
			using var insets = Android.Graphics.Insets.Of(0, 0, 0, height);
			Controller.SetInsetsAndAlpha(insets, 1, percent / 100f);

			await AssertEventually(IsAtTheHeight, timeout, message: $"The keyboard never got to {height} px.");
			await WaitForFramesAsync(view, 2);

			return height;

			bool IsAtTheHeight() => OperatingSystem.IsAndroidVersionAtLeast(30) && Controller.CurrentInsets.Bottom == height;
		}

		public async Task FinishAsync(bool isShown)
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(30))
			{
				throw new SkipException(holdingTheKeyboardNeedsAndroid11);
			}

			Controller.Finish(isShown);
			await finishedSource.Task.WaitAsync(activityTimeout);
		}

		public void OnReady(IWindowInsetsAnimationController controller, int types) => readySource.TrySetResult(controller);

		public void OnFinished(IWindowInsetsAnimationController controller) => finishedSource.TrySetResult();

		public void OnCancelled(IWindowInsetsAnimationController? controller) =>
			readySource.TrySetException(new InvalidOperationException("Android did not hand over the keyboard's animation."));

		// Also cancels an animation that a failed test did not finish
		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				cancellationSignal.Cancel();
				cancellationSignal.Dispose();
			}

			base.Dispose(disposing);
		}
	}

	sealed class TallTextEditor : Microsoft.Maui.Controls.View;

	sealed class TallTextEditorHandler() : ViewHandler<TallTextEditor, AView>(ViewMapper)
	{
		protected override AView CreatePlatformView() => new TextEditorWithoutCursorView(Context)
		{
			Focusable = true,
			FocusableInTouchMode = true
		};
	}

	// Like a WebView while one of its inputs has the focus: Android takes it for a text editor, and its focused rectangle is all of it
	sealed class TextEditorWithoutCursorView(Context context) : AView(context)
	{
		public override bool OnCheckIsTextEditor() => true;

		public override IInputConnection OnCreateInputConnection(EditorInfo? outAttrs)
		{
			if (outAttrs is not null)
			{
				outAttrs.InputType = Android.Text.InputTypes.ClassText;
			}

			return new BaseInputConnection(this, false);
		}
	}

	// For this process only, so a crash cannot leave a shared emulator with slow animations
	sealed class SlowedAnimations : IDisposable
	{
		readonly float previousScale = AnimatorDurationScale.Get();

		public SlowedAnimations(float scale)
		{
			var error = AnimatorDurationScale.TrySet(scale);
			Assert.True(error is null, $"The animator duration scale could not be changed for this process ({error}).");
		}

		public void Dispose() => AnimatorDurationScale.TrySet(previousScale);
	}

	readonly record struct DrawnFrame(TimeSpan Time, int Position, TimeSpan LongestStall);

	// OnDraw and not PreDraw: Android also raises PreDraw for a frame that a listener then keeps from being drawn
	// A popup that stands still isn't drawn either, and only the frame callback, which Android calls for every frame, tells that from a stall
	sealed class DrawnFrameRecorder : Java.Lang.Object, ViewTreeObserver.IOnDrawListener, Choreographer.IFrameCallback
	{
		readonly Stopwatch stopwatch = Stopwatch.StartNew();
		readonly List<DrawnFrame> frames;
		readonly Func<int> getPosition;
		readonly AView view;

		TimeSpan? previousFrameTime;
		TimeSpan longestStall;

		public DrawnFrameRecorder(AView view, Func<int> getPosition)
		{
			this.view = view;
			this.getPosition = getPosition;
			frames = [new DrawnFrame(TimeSpan.Zero, getPosition(), TimeSpan.Zero)];
		}

		public IReadOnlyList<DrawnFrame> Frames => frames;

		public TimeSpan Elapsed => stopwatch.Elapsed;

		public TimeSpan LastMoveTime { get; private set; }

		public void StartRecording()
		{
			view.ViewTreeObserver?.AddOnDrawListener(this);
			Choreographer.Instance?.PostFrameCallback(this);
		}

		public void StopRecording()
		{
			view.ViewTreeObserver?.RemoveOnDrawListener(this);
			Choreographer.Instance?.RemoveFrameCallback(this);
		}

		public void DoFrame(long frameTimeNanos)
		{
			// Android's animations go by this time too. By the clock, a stall in the middle of a frame would count for the frame before the one that shows the move
			var frameTime = TimeSpan.FromMicroseconds(frameTimeNanos / 1000);
			var timeSincePreviousFrame = frameTime - (previousFrameTime ?? frameTime);
			if (timeSincePreviousFrame > longestStall)
			{
				longestStall = timeSincePreviousFrame;
			}

			previousFrameTime = frameTime;
			Choreographer.Instance?.PostFrameCallback(this);
		}

		public void OnDraw()
		{
			var frame = new DrawnFrame(stopwatch.Elapsed, getPosition(), longestStall);
			longestStall = TimeSpan.Zero;
			if (frame.Position != frames[^1].Position)
			{
				LastMoveTime = frame.Time;
			}

			frames.Add(frame);
		}
	}
}