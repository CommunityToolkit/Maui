using Android.Animation;
using Android.App;
using Android.Views.Animations;
using CommunityToolkit.Maui.Views;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using AView = Android.Views.View;
using Button = Microsoft.Maui.Controls.Button;
using ScrollView = Microsoft.Maui.Controls.ScrollView;

namespace CommunityToolkit.Maui.DeviceTests;

// What the popup measures while the app animates it in, and which keyboard heights it follows step by step in multi-window mode
public partial class PopupKeyboardTests
{
	const string multiWindowKeyboardsNeedAndroid11 = "Before Android 11 (API 30) AndroidX animates the keyboard in multi-window mode too.";

	// More than the height of everything below the entry of a short popup, so that it draws the entry behind the keyboard
	const double entranceTranslation = 150;

	[Fact]
	public async Task TallPopupThatTheAppMovesWhileTheKeyboardOpensEndsWithItsEntryOnTheKeyboard()
	{
		// Arrange
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async activity =>
		{
			var popup = CreateTallPopup(page.Height, out var entry);
			await ShowPopupAsync(page, popup);
			var popupView = GetPlatformView(popup);
			var editText = EditTextHelpers.GetEditText(entry);
			var content = popup.Content ?? throw new InvalidOperationException("The popup has no content.");
			await FocusWithoutKeyboardAsync(entry);
			var restingBottom = GetBottomOnScreen(editText);
			var decorView = GetDialogWindow(activity, popupView).DecorView;
			var openKeyboardHeight = decorView.Height / 2;
			var openPosition = GetBottomOnScreen(decorView) - openKeyboardHeight;
			Assert.True(restingBottom - openPosition > 2 * positionTolerance, "The keyboard does not reach the entry, so the test cannot fail.");

			await RunWithSimulatedKeyboardAsync(activity, popup, static () => false, async keyboard =>
			{
				content.TranslationY = entranceTranslation;
				await OpenAsync(keyboard, popupView, openKeyboardHeight);
				await WaitForFramesAsync(popupView, 5);

				// Act
				content.TranslationY = 0;
				await WaitForFramesAsync(popupView, 2);

				// Assert
				await AssertComesToRestAtAsync(() => GetBottomOnScreen(editText), openPosition, "After the app's own animation the bottom of the focused entry");
			});
		});
	}

	[Theory]
	[InlineData(entranceTranslation, 1d)]
	[InlineData(0d, 0.8)]
	public async Task ShortPopupThatTheAppAnimatesWhileTheKeyboardOpensEndsWithItsButtonAboveTheKeyboard(double translationY, double scale)
	{
		// Arrange
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var entry = new Entry { Text = "Entry" };
		var button = new Button { Text = "Button below the entry" };
		var content = new VerticalStackLayout { WidthRequest = 200, Children = { entry, button } };
		var popup = new Popup { VerticalOptions = LayoutOptions.End, Content = content };
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async activity =>
		{
			await ShowPopupAsync(page, popup);
			var popupView = GetPlatformView(popup);
			await FocusWithoutKeyboardAsync(entry);
			var restingButtonBottom = GetBottomOnScreen(button);
			var decorView = GetDialogWindow(activity, popupView).DecorView;
			var openKeyboardHeight = decorView.Height / 2;
			var keyboardTop = GetBottomOnScreen(decorView) - openKeyboardHeight;
			Assert.True(restingButtonBottom > keyboardTop, $"The keyboard at {keyboardTop} does not reach the popup's button, which ends at {restingButtonBottom}, so the test cannot fail.");

			await RunWithSimulatedKeyboardAsync(activity, popup, static () => false, async keyboard =>
			{
				content.TranslationY = translationY;
				content.Scale = scale;
				await OpenAsync(keyboard, popupView, openKeyboardHeight);
				await WaitForFramesAsync(popupView, 5);

				// Act
				content.TranslationY = 0;
				content.Scale = 1;
				await WaitForFramesAsync(popupView, 2);

				// Assert
				await AssertShowsWhollyAboveTheKeyboardAsync(button, keyboardTop);
				AotSafeAssert.Equal(0d, GetBorder(popup).TranslationY);
			});
		});
	}

	[Theory]
	[InlineData(PopupKind.PopupThatShrinks)]
	[InlineData(PopupKind.TallPopup)]
	public async Task PopupInMultiWindowModeMovesStepByStepWithAKeyboardThatHasNoAnimation(PopupKind kind)
	{
		// Arrange
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), multiWindowKeyboardsNeedAndroid11);
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async activity =>
		{
			var popup = CreatePopupOfKind(kind, page.Height, out var entry);
			await ShowPopupAsync(page, popup);
			var popupView = GetPlatformView(popup);
			var movingView = GetMovingView(kind, popup, entry);
			var distanceToKeyboard = kind is PopupKind.PopupThatShrinks ? GetBottomMarginInPixels(popup) : 0;
			await FocusWithoutKeyboardAsync(entry);
			var restingBottom = GetBottomOnScreen(movingView);
			var border = GetPlatformView(GetBorder(popup));
			var restingHeight = border.Height;
			var decorView = GetDialogWindow(activity, popupView).DecorView;
			var openKeyboardHeight = decorView.Height / 2;
			var openPosition = GetBottomOnScreen(decorView) - openKeyboardHeight - distanceToKeyboard;

			await RunWithSimulatedKeyboardAsync(activity, popup, static () => true, async keyboard =>
			{
				using var slowedAnimations = new SlowedAnimations(popupAnimationSlowDown);
				using var heights = new DrawnFrameRecorder(popupView, () => border.Height);
				ReportNoKeyboardAtFirst(keyboard);
				heights.StartRecording();

				try
				{
					// Act
					using var systemUIKeyboard = new SystemUIKeyboard(popupView, openPosition, openKeyboardHeight, 0);
					var opening = await RecordUntilAtRestAsync(
						popupView,
						() => GetBottomOnScreen(movingView),
						() =>
						{
							systemUIKeyboard.Open();
							keyboard.ReportHeight(openKeyboardHeight);
						},
						() => AssertComesToRestAtAsync(() => GetBottomOnScreen(movingView), openPosition, "With the keyboard open the popup"));

					// Assert
					AssertStayedJustAheadOfTheKeyboard(opening, systemUIKeyboard.Frames, openPosition, openKeyboardHeight);

					// Act
					var closing = await RecordUntilAtRestAsync(popupView, () => GetBottomOnScreen(movingView), () => keyboard.ReportHeight(0), () => AssertComesToRestAtAsync(() => GetBottomOnScreen(movingView), restingBottom, "Without the keyboard the popup"));

					// Assert
					AssertMovedStepByStep(closing, openPosition, restingBottom, "closing");
				}
				finally
				{
					heights.StopRecording();
				}

				if (kind is PopupKind.TallPopup)
				{
					// A popup that decides too late to slide shrinks first
					AssertKeptItsHeight(heights.Frames, restingHeight);
				}
			});
		});
	}

	// Its scroll view cannot scroll to it while the keyboard covers the scroll view too, so the popup switches to sliding on the way
	[Fact]
	public async Task EntryThatItsScrollViewCannotShowMovesStepByStepInMultiWindowMode()
	{
		// Arrange
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), multiWindowKeyboardsNeedAndroid11);
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async activity =>
		{
			var scrollViewHeight = page.Height * 0.7;
			var entry = new Entry { Text = "At the end of the scroll view", HeightRequest = 50 };
			var rows = new VerticalStackLayout
			{
				new BoxView { HeightRequest = scrollViewHeight - entry.HeightRequest },
				entry,
				new BoxView { HeightRequest = 300 }
			};
			// A stack layout measures its children without a limit, so the scroll view keeps its height while the popup shrinks
			var popup = new Popup { Content = new VerticalStackLayout { WidthRequest = 200, Children = { new ScrollView { HeightRequest = scrollViewHeight, Content = rows } } } };
			await ShowPopupAsync(page, popup);
			var popupView = GetPlatformView(popup);
			var editText = EditTextHelpers.GetEditText(entry);
			await FocusWithoutKeyboardAsync(entry);
			var restingBottom = GetBottomOnScreen(editText);
			var decorView = GetDialogWindow(activity, popupView).DecorView;
			var openKeyboardHeight = decorView.Height / 2;
			var openPosition = GetBottomOnScreen(decorView) - openKeyboardHeight;

			await RunWithSimulatedKeyboardAsync(activity, popup, static () => true, async keyboard =>
			{
				using var slowedAnimations = new SlowedAnimations(popupAnimationSlowDown);
				ReportNoKeyboardAtFirst(keyboard);

				// Act
				var opening = await RecordUntilAtRestAsync(popupView, () => GetBottomOnScreen(editText), () => keyboard.ReportHeight(openKeyboardHeight), () => AssertComesToRestAtAsync(() => GetBottomOnScreen(editText), openPosition, "With the keyboard open the bottom of the focused entry"));

				// Assert
				AssertMovedStepByStep(opening, restingBottom, openPosition, "opening");
			});
		});
	}

	[Fact]
	public async Task PopupInMultiWindowModeGoesUpAgainAheadOfAKeyboardThatReopensWhileItCloses()
	{
		// Arrange
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), multiWindowKeyboardsNeedAndroid11);

		await RunWithShrinkingPopupAsync(static () => true, async (keyboard, popupView, popupBottom, openKeyboardHeight) =>
		{
			using var slowedAnimations = new SlowedAnimations(popupAnimationSlowDown);
			keyboard.ReportHeight(openKeyboardHeight);
			await popupBottom.AssertIsAboveAsync(openKeyboardHeight);
			var openPosition = popupBottom.CurrentPosition;
			var twoThirdsOfTheWayDown = openPosition + (popupBottom.RestingPosition - openPosition) * 2 / 3;
			keyboard.ReportHeight(0);
			await AssertEventually(() => popupBottom.CurrentPosition > twoThirdsOfTheWayDown, timeout, message: "The popup never went down with the keyboard.");
			var reopeningPosition = popupBottom.CurrentPosition;
			Assert.True(reopeningPosition < popupBottom.RestingPosition - positionTolerance, "The popup is already at rest, so the keyboard cannot reopen while it closes.");
			using var systemUIKeyboard = new SystemUIKeyboard(popupView, openPosition, openKeyboardHeight, 1 - (reopeningPosition - openPosition) / (float)openKeyboardHeight);

			// Act
			var reopening = await RecordUntilAtRestAsync(
				popupView,
				() => popupBottom.CurrentPosition,
				() =>
				{
					systemUIKeyboard.Open();
					keyboard.ReportHeight(openKeyboardHeight);
				},
				() => popupBottom.AssertIsAboveAsync(openKeyboardHeight));

			// Assert
			AssertStayedJustAheadOfTheKeyboard(reopening, systemUIKeyboard.Frames, openPosition, openKeyboardHeight);
		});
	}

	[Fact]
	public async Task PopupInMultiWindowModeGoesDownFromWhereItIsWhenTheKeyboardClosesWhileItOpens()
	{
		// Arrange
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), multiWindowKeyboardsNeedAndroid11);

		await RunWithShrinkingPopupAsync(static () => true, async (keyboard, popupView, popupBottom, openKeyboardHeight) =>
		{
			using var slowedAnimations = new SlowedAnimations(popupAnimationSlowDown);
			ReportNoKeyboardAtFirst(keyboard);
			var halfwayUp = popupBottom.RestingPosition - openKeyboardHeight / 2;
			keyboard.ReportHeight(openKeyboardHeight);
			await AssertEventually(() => popupBottom.CurrentPosition < halfwayUp, timeout, message: "The popup never went up with the keyboard.");
			var closingPosition = popupBottom.CurrentPosition;

			// Act
			var closing = await RecordUntilAtRestAsync(popupView, () => popupBottom.CurrentPosition, () => keyboard.ReportHeight(0), () => popupBottom.AssertIsAboveAsync(0));

			// Assert
			AssertMovedStepByStep(closing, closingPosition, popupBottom.RestingPosition, "closing");
		});
	}

	[Fact]
	public async Task PopupOutsideOfMultiWindowModeTakesItsPlaceInOneStepWhenTheKeyboardHasNoAnimation()
	{
		// Arrange
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), lateHeightsNeedAndroid11);

		await RunWithShrinkingPopupAsync(static () => false, async (keyboard, popupView, popupBottom, openKeyboardHeight) =>
		{
			using var slowedAnimations = new SlowedAnimations(popupAnimationSlowDown);
			ReportNoKeyboardAtFirst(keyboard);

			// Act
			var opening = await RecordUntilAtRestAsync(popupView, () => popupBottom.CurrentPosition, () => keyboard.ReportHeight(openKeyboardHeight), () => popupBottom.AssertIsAboveAsync(openKeyboardHeight));

			// Assert
			AssertMovedInOneStep(opening, popupBottom.RestingPosition, popupBottom.CurrentPosition);
		});
	}

	[Fact]
	public async Task PopupInMultiWindowModeFollowsAKeyboardThatIsAlreadyOpenInOneStep()
	{
		// Arrange
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), multiWindowKeyboardsNeedAndroid11);

		await RunWithShrinkingPopupAsync(static () => true, async (keyboard, popupView, popupBottom, openKeyboardHeight) =>
		{
			using var slowedAnimations = new SlowedAnimations(popupAnimationSlowDown);
			var shorterKeyboardHeight = openKeyboardHeight * 7 / 10;

			// Act
			// The first insets of a popup that is shown above the open keyboard
			var showing = await RecordUntilAtRestAsync(popupView, () => popupBottom.CurrentPosition, () => keyboard.ReportHeight(openKeyboardHeight), () => popupBottom.AssertIsAboveAsync(openKeyboardHeight));

			// Assert
			AssertMovedInOneStep(showing, popupBottom.RestingPosition, popupBottom.CurrentPosition);

			// Arrange
			var openPosition = popupBottom.CurrentPosition;

			// Act
			var shortening = await RecordUntilAtRestAsync(popupView, () => popupBottom.CurrentPosition, () => keyboard.ReportHeight(shorterKeyboardHeight), () => popupBottom.AssertIsAboveAsync(shorterKeyboardHeight));

			// Assert
			AssertMovedInOneStep(shortening, openPosition, popupBottom.CurrentPosition);
		});
	}

	async Task RunWithShrinkingPopupAsync(Func<bool> isInMultiWindowMode, Func<SimulatedKeyboard, AView, ShrinkingPopupBottom, int, Task> runTest)
	{
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var popup = CreatePopupWithScrollableEntries(out _, out _);
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async activity =>
		{
			await ShowPopupAsync(page, popup);
			var popupView = GetPlatformView(popup);
			var popupBottom = new ShrinkingPopupBottom(popup);
			var openKeyboardHeight = GetDialogWindow(activity, popupView).DecorView.Height * 4 / 10;

			await RunWithSimulatedKeyboardAsync(activity, popup, isInMultiWindowMode, keyboard => runTest(keyboard, popupView, popupBottom, openKeyboardHeight));
		});
	}

	static async Task RunWithSimulatedKeyboardAsync(Activity activity, Popup popup, Func<bool> isInMultiWindowMode, Func<SimulatedKeyboard, Task> runTest)
	{
		var popupView = GetPlatformView(popup);
		var popupPageLayout = GetPopupPageLayout(popup);
		var decorView = GetDialogWindow(activity, popupView).DecorView;
		var follower = new PopupKeyboardFollower(decorView, popupPageLayout, GetPlatformView(popupPageLayout), popupView, isInMultiWindowMode);
		try
		{
			AddLayoutListeners(decorView, follower);
			using var insetsReceiver = new AView(popupView.Context);
			await runTest(new SimulatedKeyboard(follower, insetsReceiver));
		}
		finally
		{
			follower.StopListening();
		}
	}

	// Android reports the insets once when the popup opens, and the popup does not animate to a keyboard that is open by then
	static void ReportNoKeyboardAtFirst(SimulatedKeyboard keyboard) => keyboard.ReportHeight(0);

	static async Task<IReadOnlyList<DrawnFrame>> RecordUntilAtRestAsync(AView popupView, Func<int> getPosition, Action moveKeyboard, Func<Task> assertIsAtRest)
	{
		using var recorder = new DrawnFrameRecorder(popupView, getPosition);
		recorder.StartRecording();
		try
		{
			moveKeyboard();
			await assertIsAtRest();
		}
		finally
		{
			recorder.StopRecording();
		}

		return recorder.Frames;
	}

	// Compares positions from the same frame, because a slow emulator can skip any number of frames
	static void AssertStayedJustAheadOfTheKeyboard(IReadOnlyList<DrawnFrame> popupFrames, IReadOnlyList<DrawnFrame> keyboardFrames, int openPosition, int openKeyboardHeight)
	{
		// Where the animation is fastest, the head start of the popup is 29% of the way
		var largestLead = openKeyboardHeight / 3;
		var description = $"The drawn positions were {Describe(popupFrames)}, those of the keyboard {Describe(keyboardFrames)}";
		var startPosition = popupFrames[0].Position;
		var highestPosition = startPosition;

		// The first positions are from before the keyboard moved
		foreach (var (popupFrame, keyboardFrame) in popupFrames.Zip(keyboardFrames).Skip(1))
		{
			Assert.True(popupFrame.Position <= keyboardFrame.Position + positionTolerance, $"The popup was still at {popupFrame.Position} px when the keyboard had reached {keyboardFrame.Position} px. {description}.");
			Assert.True(popupFrame.Position >= Math.Min(startPosition, keyboardFrame.Position - largestLead) - positionTolerance, $"The popup was already at {popupFrame.Position} px when the keyboard had only reached {keyboardFrame.Position} px. {description}.");
			Assert.True(popupFrame.Position <= highestPosition + positionTolerance, $"The popup went back from {highestPosition} px to {popupFrame.Position} px. {description}.");
			highestPosition = Math.Min(highestPosition, popupFrame.Position);
		}

		Assert.True(
			popupFrames.Any(frame => frame.Position < startPosition - positionTolerance && frame.Position > openPosition + positionTolerance),
			$"The popup went from {startPosition} px to {openPosition} px in one step. {description}.");
	}

	static void AssertMovedInOneStep(IReadOnlyList<DrawnFrame> frames, int startPosition, int endPosition)
	{
		Assert.True(Math.Abs(endPosition - startPosition) > 2 * positionTolerance, $"The popup has nowhere to move from {startPosition} px, so the test cannot fail.");
		Assert.True(
			frames.All(frame => Math.Abs(frame.Position - startPosition) <= positionTolerance || Math.Abs(frame.Position - endPosition) <= positionTolerance),
			$"The popup did not go from {startPosition} px to {endPosition} px in one step, the drawn positions were {Describe(frames)}.");
	}

	// The animation with which System UI moves the keyboard in multi-window mode, see PopupKeyboardFollower. It is already running when the app hears of it
	sealed class SystemUIKeyboard : IDisposable
	{
		const int openingMilliseconds = 275;
		const int millisecondsUntilTheAppHears = 20;

		readonly ValueAnimator animator = ValueAnimator.OfFloat(0, 1) ?? throw new InvalidOperationException("Android created no animator.");
		readonly DrawnFrameRecorder recorder;

		public SystemUIKeyboard(AView popupView, int openPosition, int openKeyboardHeight, float openShare)
		{
			animator.SetDuration(openingMilliseconds);
			animator.SetInterpolator(new PathInterpolator(0.4f, 0, 0.2f, 1));
			animator.SetCurrentFraction(openShare + millisecondsUntilTheAppHears / (float)openingMilliseconds);
			recorder = new DrawnFrameRecorder(popupView, () => openPosition + (int)(openKeyboardHeight * (1 - animator.AnimatedFraction)));
		}

		public IReadOnlyList<DrawnFrame> Frames => recorder.Frames;

		public void Open()
		{
			recorder.StartRecording();
			animator.Start();
		}

		public void Dispose()
		{
			recorder.StopRecording();
			recorder.Dispose();
			animator.Cancel();
			animator.Dispose();
		}
	}
}