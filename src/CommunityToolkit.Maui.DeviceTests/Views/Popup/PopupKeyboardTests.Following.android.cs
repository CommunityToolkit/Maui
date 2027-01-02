using Android.App;
using Android.Views.Animations;
using AndroidX.Core.View;
using CommunityToolkit.Maui.Views;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using AView = Android.Views.View;
using ScrollView = Microsoft.Maui.Controls.ScrollView;

namespace CommunityToolkit.Maui.DeviceTests;

// The popup stays in step with the keyboard when it switches to sliding, and when the keyboard does not animate as usual
public partial class PopupKeyboardTests
{
	const string androidXSimulatesTheKeyboardBelowAndroid11 = "AndroidX only simulates the keyboard's animation before Android 11 (API 30).";
	const string lateHeightsNeedAndroid11 = "Before Android 11 (API 30) AndroidX animates every keyboard height that changes.";
	const string restartingKeyboardsNeedAndroid11 = "The back gesture, and a keyboard that restarts from hidden, need Android 11 (API 30) or later.";

	// AndroidX's own curve is more than three quarters done by then, also when it is slowed down so far that no single step is large
	const double largestShareAfterAQuarterOfTheMove = 0.7;

	// A popup that slides takes at most a quarter of the way in one frame, and one that shrinks a little more, because it starts to move later
	const double largestStepShare = 0.35;

	// For the popup's own 250 ms animations, so that a slow frame cannot take it all the way down before the test reports the keyboard again
	const float popupAnimationSlowDown = 10;

	// Well within the popup's wait for a keyboard that is gone, which is 150 ms
	const int withinThePopupsWaitMilliseconds = 75;

	// Fast enough that a popup that is one frame behind the keyboard is further off than the position tolerance
	const float frameByFrameSlowDown = 5;

	// The frames that a display with 60 Hz draws of the 160 ms animation that AndroidX simulates
	static readonly float[] androidXAnimationFractions = [0.027f, 0.103f, 0.222f, 0.371f, 0.533f, 0.691f, 0.830f, 0.933f, 0.990f, 1];
	static readonly int[] restartingKeyboardPercentages = [0, 25, 50, 75, 100];

	public enum PopupKind
	{
		TallPopup,
		PopupWithAListAboveItsEntry,
		PopupWithAScrollViewAboveItsEntry,
		PopupThatShrinks
	}

	[Theory]
	[InlineData(PopupKind.PopupWithAListAboveItsEntry)]
	[InlineData(PopupKind.PopupWithAScrollViewAboveItsEntry)]
	[InlineData(PopupKind.PopupThatShrinks)]
	public async Task PopupStaysRightAboveTheKeyboardInEveryFrameFromTheFirstOneThatReachesIt(PopupKind kind)
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), slowingTheKeyboardDownNeedsAndroid11);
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
			var restingBottom = GetBottomOnScreen(movingView);
			var windowBottom = GetBottomOnScreen(popupView.RootView ?? throw new InvalidOperationException("The popup is not in a window."));
			SoftKeyboardHelpers.KeepFocusFromShowingTheKeyboard(entry);
			var visibleFrame = await VisibleFrame.RecordWithoutKeyboardAsync(popupView);
			entry.Focus();

			// A follower of the test's own, because only the window's top view hears the keyboard's animation
			var follower = CreateKeyboardFollower(activity, popup);
			try
			{
				follower.StartListening();
				var keyboard = new KeyboardHeightListener(follower);
				var decorView = GetDialogWindow(activity, popupView).DecorView;
				ViewCompat.SetOnApplyWindowInsetsListener(decorView, keyboard);
				ViewCompat.SetWindowInsetsAnimationCallback(decorView, keyboard);
				await WaitForFramesAsync(popupView, 2);
				using var slowedAnimations = new SlowedAnimations(frameByFrameSlowDown);
				using var keyboardTops = new DrawnFrameRecorder(popupView, () => windowBottom - keyboard.KeyboardHeight);
				keyboardTops.StartRecording();

				int GetOpenPosition() => Math.Min(restingBottom, GetVisibleBottom(popupView) - distanceToKeyboard);

				// A slow keyboard can take longer to come than this fast move takes, and the popup must not count as at rest before that
				async Task ShowTheKeyboardAsync()
				{
					Assert.True(await SoftKeyboardHelpers.TryShowAsync(entry), "The keyboard could not be asked for.");
					Assert.True(await Wait(() => visibleFrame.ShowsKeyboard, timeout, pollInterval), $"The keyboard did not open: {visibleFrame}.");
				}

				// Act
				IReadOnlyList<DrawnFrame> bottoms;
				try
				{
					bottoms = await RecordMoveAsync(popupView, () => GetBottomOnScreen(movingView), GetOpenPosition, ShowTheKeyboardAsync, frameByFrameSlowDown);
				}
				finally
				{
					keyboardTops.StopRecording();
				}

				// Assert
				var frames = bottoms.Zip(keyboardTops.Frames, (bottom, keyboardTop) => (Bottom: bottom.Position, HighestBottomForTheKeyboard: keyboardTop.Position - distanceToKeyboard)).ToArray();
				var description = $"The bottom that should stay {distanceToKeyboard} px above the keyboard was drawn at {Describe(bottoms)}, and the keyboard's top at {Describe(keyboardTops.Frames)}";
				Assert.True(frames.Where(frame => frame.HighestBottomForTheKeyboard < restingBottom).Select(static frame => frame.HighestBottomForTheKeyboard).Distinct().Count() > 2, $"The keyboard did not pass the resting bottom at {restingBottom} px in several steps, so the test cannot fail. {description}.");
				Assert.True(frames.All(frame => Math.Abs(frame.Bottom - Math.Min(restingBottom, frame.HighestBottomForTheKeyboard)) <= positionTolerance), $"The popup did not stay right above the keyboard. {description}.");
			}
			finally
			{
				follower.StopListening();
			}
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task EntryBelowAContainerOfFixedHeightStaysAboveAHeldKeyboard(bool isContainerAList)
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), holdingTheKeyboardNeedsAndroid11);
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async _ =>
		{
			var popup = CreatePopupWithEntryBelowAContainerOfFixedHeight(page.Height, isContainerAList, out var entry);
			await ShowPopupAsync(page, popup);
			var editText = EditTextHelpers.GetEditText(entry);
			var restingBottom = GetBottomOnScreen(editText);
			var windowBottom = GetBottomOnScreen(editText.RootView ?? throw new InvalidOperationException("The entry is not in a window."));
			var keyboardTop = await ShowKeyboardAndGetTopOnScreenAsync(entry);
			Assert.True(restingBottom > keyboardTop, $"The keyboard at {keyboardTop} does not reach the entry, which ends at {restingBottom}, so the test cannot fail.");
			await AssertShowsWhollyAboveTheKeyboardAsync(entry, keyboardTop);
			using var keyboard = await HeldKeyboard.TakeAsync(GetPlatformView(popup), activityTimeout);

			foreach (var percent in openingKeyboardPercentages)
			{
				// Act
				var keyboardHeight = await keyboard.HoldAsync(percent);

				// Assert
				await AssertComesToRestAtAsync(() => GetBottomOnScreen(editText), Math.Min(restingBottom, windowBottom - keyboardHeight), $"With the keyboard held at {keyboardHeight} px the bottom of the focused entry");
			}
		});
	}

	// Its scroll view cannot scroll to it while the keyboard covers the scroll view too, so the popup switches to sliding on the way
	[Fact]
	public async Task EntryThatItsScrollViewCannotShowMovesOnlyWhileTheKeyboardMoves()
	{
		// Arrange
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async activity =>
		{
			var scrollViewHeight = page.Height * 0.7;
			var entry = new Entry { Text = "At the end of the scroll view", HeightRequest = 50 };
			var content = new VerticalStackLayout
			{
				new BoxView { HeightRequest = scrollViewHeight - entry.HeightRequest },
				entry,
				new BoxView { HeightRequest = 300 }
			};
			// A stack layout measures its children without a limit, so the scroll view keeps its height while the popup shrinks
			var popup = new Popup { Content = new VerticalStackLayout { WidthRequest = 200, Children = { new ScrollView { HeightRequest = scrollViewHeight, Content = content } } } };
			await ShowPopupAsync(page, popup);
			var popupView = GetPlatformView(popup);
			var editText = EditTextHelpers.GetEditText(entry);
			await FocusWithoutKeyboardAsync(entry);

			var restingBottom = GetBottomOnScreen(editText);
			var decorView = GetDialogWindow(activity, popupView).DecorView;
			var windowBottom = GetBottomOnScreen(decorView);
			var openKeyboardHeight = decorView.Height / 2;
			Assert.True(restingBottom > windowBottom - openKeyboardHeight, $"The keyboard does not reach the entry, which ends at {restingBottom}, so the test cannot fail.");

			var follower = CreateKeyboardFollower(activity, popup);
			try
			{
				AddLayoutListeners(decorView, follower);
				using var insetsReceiver = new AView(popupView.Context);
				var keyboard = new SimulatedKeyboard(follower, insetsReceiver);
				using var slowedAnimations = new SlowedAnimations(popupAnimationSlowDown);
				var animation = keyboard.Prepare(openKeyboardHeight);
				await WaitForFramesAsync(popupView, 5);
				keyboard.Start(animation);

				foreach (var percent in openingKeyboardPercentages)
				{
					// Act
					keyboard.MoveTo(animation, openKeyboardHeight * percent / 100);
					await WaitForFramesAsync(popupView, 5);
					var position = GetBottomOnScreen(editText);
					var didMove = await Wait(() => Math.Abs(GetBottomOnScreen(editText) - position) > positionTolerance, 500, pollInterval);

					// Assert
					Assert.False(didMove, $"With the keyboard still at {percent}% of its height the entry went on from {position} px to {GetBottomOnScreen(editText)} px.");
				}

				// Act
				keyboard.End(animation);

				// Assert
				await AssertComesToRestAtAsync(() => GetBottomOnScreen(editText), windowBottom - openKeyboardHeight, "With the keyboard open the bottom of the focused entry");
			}
			finally
			{
				follower.StopListening();
			}
		});
	}

	// Android 16 can report no keyboard while its opening animation still runs, and then show it without an animation or with a second one
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task PopupStaysUpWhenTheKeyboardIsGoneForAMomentWhileItOpens(bool doesTheKeyboardOpenWithASecondAnimation)
	{
		// Arrange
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
			var follower = CreateKeyboardFollower(activity, popup);
			try
			{
				using var insetsReceiver = new AView(popupView.Context);
				var keyboard = new SimulatedKeyboard(follower, insetsReceiver);
				using var slowedAnimations = new SlowedAnimations(popupAnimationSlowDown);
				var animation = keyboard.Prepare(openKeyboardHeight);
				await WaitForFramesAsync(popupView, 2);
				keyboard.Start(animation);
				keyboard.MoveTo(animation, openKeyboardHeight / 2);
				keyboard.ReportHeight(0);
				keyboard.MoveTo(animation, openKeyboardHeight);
				await popupBottom.AssertIsAboveAsync(openKeyboardHeight);
				var openPosition = popupBottom.CurrentPosition;
				Assert.True(popupBottom.RestingPosition - openPosition > 2 * positionTolerance, "The keyboard does not move the popup, so the test cannot fail.");
				using var recorder = new DrawnFrameRecorder(popupView, () => popupBottom.CurrentPosition);
				recorder.StartRecording();

				try
				{
					// Act
					keyboard.End(animation);
					keyboard.ReportHeight(0);
					if (doesTheKeyboardOpenWithASecondAnimation)
					{
						// Without a frame in between, so that the popup cannot have started to go down
						var secondAnimation = keyboard.Prepare(openKeyboardHeight);
						await WaitForFramesAsync(popupView, 2);
						keyboard.Start(secondAnimation);
						foreach (var percent in openingKeyboardPercentages)
						{
							keyboard.MoveTo(secondAnimation, openKeyboardHeight * percent / 100);
							await WaitForFramesAsync(popupView, 2);
						}

						keyboard.End(secondAnimation);
						keyboard.ReportHeight(openKeyboardHeight);
					}
					else
					{
						await WaitForFramesAsync(popupView, 2);
						keyboard.ReportHeight(openKeyboardHeight);
					}

					// Assert
					await AssertComesToRestAtAsync(() => popupBottom.CurrentPosition, openPosition, "With the keyboard back the popup's bottom");
				}
				finally
				{
					recorder.StopRecording();
				}

				// A second animation follows at once, so the popup does not move at all. Without one it may have started to go down
				var lowestAllowedPosition = doesTheKeyboardOpenWithASecondAnimation ? openPosition + positionTolerance : popupBottom.RestingPosition - positionTolerance - 1;
				Assert.True(recorder.Frames.All(frame => frame.Position <= lowestAllowedPosition), $"The popup went down while the keyboard was gone for a moment: from {openPosition} px the drawn positions were {Describe(recorder.Frames)}.");
			}
			finally
			{
				follower.StopListening();
			}
		});
	}

	[Fact]
	public async Task PopupGoesDownInSeveralStepsWhenTheKeyboardIsGoneWithoutAnAnimation()
	{
		// Arrange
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
			var follower = CreateKeyboardFollower(activity, popup);
			try
			{
				using var insetsReceiver = new AView(popupView.Context);
				var keyboard = new SimulatedKeyboard(follower, insetsReceiver);
				using var slowedAnimations = new SlowedAnimations(popupAnimationSlowDown);
				// Like a new popup whose first insets report a keyboard that is already open
				keyboard.ReportHeight(openKeyboardHeight);
				await popupBottom.AssertIsAboveAsync(openKeyboardHeight);
				var openPosition = popupBottom.CurrentPosition;
				Assert.True(popupBottom.RestingPosition - openPosition > 2 * positionTolerance, "The keyboard does not move the popup, so the test cannot fail.");
				using var recorder = new DrawnFrameRecorder(popupView, () => popupBottom.CurrentPosition);
				recorder.StartRecording();

				try
				{
					// Act
					keyboard.ReportHeight(0);

					// Assert
					await AssertComesToRestAtAsync(() => popupBottom.CurrentPosition, popupBottom.RestingPosition, "Without the keyboard the popup's bottom");
				}
				finally
				{
					recorder.StopRecording();
				}

				Assert.True(
					recorder.Frames.Any(frame => frame.Position > openPosition + positionTolerance && frame.Position < popupBottom.RestingPosition - positionTolerance),
					$"The popup jumped from {openPosition} px to {popupBottom.RestingPosition} px, the drawn positions were {Describe(recorder.Frames)}.");
			}
			finally
			{
				follower.StopListening();
			}
		});
	}

	[Fact]
	public async Task PopupFollowsAShorterKeyboardWithoutAnAnimationInOneStep()
	{
		// Arrange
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
			var shorterKeyboardHeight = openKeyboardHeight * 7 / 10;
			var follower = CreateKeyboardFollower(activity, popup);
			try
			{
				using var insetsReceiver = new AView(popupView.Context);
				var keyboard = new SimulatedKeyboard(follower, insetsReceiver);
				using var slowedAnimations = new SlowedAnimations(popupAnimationSlowDown);
				keyboard.ReportHeight(openKeyboardHeight);
				await popupBottom.AssertIsAboveAsync(openKeyboardHeight);
				var openPosition = popupBottom.CurrentPosition;
				using var recorder = new DrawnFrameRecorder(popupView, () => popupBottom.CurrentPosition);
				recorder.StartRecording();

				try
				{
					// Act
					keyboard.ReportHeight(shorterKeyboardHeight);

					// Assert
					await popupBottom.AssertIsAboveAsync(shorterKeyboardHeight);
				}
				finally
				{
					recorder.StopRecording();
				}

				var shorterPosition = popupBottom.CurrentPosition;
				Assert.True(shorterPosition - openPosition > 2 * positionTolerance && popupBottom.RestingPosition - shorterPosition > 2 * positionTolerance, $"The shorter keyboard does not move the popup between {openPosition} px and {popupBottom.RestingPosition} px, it is at {shorterPosition} px, so the test cannot fail.");
				Assert.True(
					recorder.Frames.All(frame => Math.Abs(frame.Position - openPosition) <= positionTolerance || Math.Abs(frame.Position - shorterPosition) <= positionTolerance),
					$"The popup did not go from {openPosition} px to {shorterPosition} px in one step, the drawn positions were {Describe(recorder.Frames)}.");
			}
			finally
			{
				follower.StopListening();
			}
		});
	}

	// The test's posted message and the popup's wait are handled in the order in which they are due, however slow the device is
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task PopupWaitsBeforeItGoesDownForAKeyboardThatIsGoneRightAfterItOpened(bool doesTheKeyboardComeBack)
	{
		// Arrange
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var popup = CreatePopupWithScrollableEntries(out _, out _);
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async activity =>
		{
			await ShowPopupAsync(page, popup);
			var popupView = GetPlatformView(popup);
			var popupPageLayout = GetPopupPageLayout(popup);
			var popupBottom = new ShrinkingPopupBottom(popup);
			var decorView = GetDialogWindow(activity, popupView).DecorView;
			var openKeyboardHeight = decorView.Height * 4 / 10;
			var follower = CreateKeyboardFollower(activity, popup);
			try
			{
				using var insetsReceiver = new AView(popupView.Context);
				var keyboard = new SimulatedKeyboard(follower, insetsReceiver);
				using var slowedAnimations = new SlowedAnimations(popupAnimationSlowDown);
				var animation = keyboard.Prepare(openKeyboardHeight);
				await WaitForFramesAsync(popupView, 2);
				keyboard.Start(animation);
				keyboard.MoveTo(animation, openKeyboardHeight);
				keyboard.End(animation);
				await popupBottom.AssertIsAboveAsync(openKeyboardHeight);
				var openPosition = popupBottom.CurrentPosition;
				var openPaddingBottom = popupPageLayout.Padding.Bottom;
				Assert.True(popupBottom.RestingPosition - openPosition > 2 * positionTolerance, "The keyboard does not move the popup, so the test cannot fail.");
				var paddingBottomWithinTheWaitSource = new TaskCompletionSource<double>(TaskCreationOptions.RunContinuationsAsynchronously);

				// Act
				keyboard.ReportHeight(0);
				decorView.PostDelayed(() =>
				{
					// Read before the keyboard is back, because that would undo a popup that had started to go down
					var paddingBottomWithinTheWait = popupPageLayout.Padding.Bottom;
					if (doesTheKeyboardComeBack)
					{
						keyboard.ReportHeight(openKeyboardHeight);
					}

					paddingBottomWithinTheWaitSource.TrySetResult(paddingBottomWithinTheWait);
				}, withinThePopupsWaitMilliseconds);

				// Assert
				AotSafeAssert.Equal(openPaddingBottom, await paddingBottomWithinTheWaitSource.Task.WaitAsync(activityTimeout));
				var expectedPosition = doesTheKeyboardComeBack ? openPosition : popupBottom.RestingPosition;
				await AssertComesToRestAtAsync(() => popupBottom.CurrentPosition, expectedPosition, "After the wait the popup's bottom");
			}
			finally
			{
				follower.StopListening();
			}
		});
	}

	[Theory]
	[InlineData(PopupKind.TallPopup)]
	[InlineData(PopupKind.PopupWithAListAboveItsEntry)]
	[InlineData(PopupKind.PopupThatShrinks)]
	public async Task PopupBeforeAndroid11RisesGraduallyWithTheKeyboard(PopupKind kind)
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		Skip.If(OperatingSystem.IsAndroidVersionAtLeast(30), androidXSimulatesTheKeyboardBelowAndroid11);
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async _ =>
		{
			var popup = CreatePopupOfKind(kind, page.Height, out var entry);
			await ShowPopupAsync(page, popup);
			var popupView = GetPlatformView(popup);
			var movingView = GetMovingView(kind, popup, entry);
			var distanceToKeyboard = kind is PopupKind.PopupThatShrinks ? GetBottomMarginInPixels(popup) : 0;
			var restingBottom = GetBottomOnScreen(movingView);
			SoftKeyboardHelpers.KeepFocusFromShowingTheKeyboard(entry);
			var visibleFrame = await VisibleFrame.RecordWithoutKeyboardAsync(popupView);
			using var slowedAnimations = new SlowedAnimations(keyboardAnimationSlowDown);

			int GetOpenPosition() => Math.Min(restingBottom, GetVisibleBottom(popupView) - distanceToKeyboard);

			// On some versions the focus opens the keyboard too, so it belongs to what is recorded
			async Task ShowTheKeyboardAsync()
			{
				entry.Focus();
				Assert.True(await SoftKeyboardHelpers.TryShowAsync(entry), "The keyboard could not be asked for.");
			}

			// Act
			var frames = await RecordMoveAsync(popupView, () => GetBottomOnScreen(movingView), GetOpenPosition, ShowTheKeyboardAsync, keyboardAnimationSlowDown);

			// Assert
			Assert.True(visibleFrame.ShowsKeyboard, $"The keyboard did not open: {visibleFrame}.");
			AssertRoseGradually(frames, restingBottom, GetBottomOnScreen(movingView));
		});
	}

	[Theory]
	[InlineData(PopupKind.TallPopup)]
	[InlineData(PopupKind.PopupThatShrinks)]
	public async Task PopupBeforeAndroid11OpensInStepsOfAboutAThirdOfTheWayAtMost(PopupKind kind)
	{
		// Arrange
		Skip.If(OperatingSystem.IsAndroidVersionAtLeast(30), androidXSimulatesTheKeyboardBelowAndroid11);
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
			var decorView = GetDialogWindow(activity, popupView).DecorView;
			var windowBottom = GetBottomOnScreen(decorView);
			// Twice as high as the entry is from the window's bottom, so that the tall popup slides half of the keyboard's way. With a
			// higher keyboard, a popup that only starts to move when the keyboard reaches its entry would make no large step either
			var openKeyboardHeight = kind is PopupKind.TallPopup ? (windowBottom - restingBottom) * 2 : decorView.Height / 2;
			var openPosition = Math.Min(restingBottom, windowBottom - openKeyboardHeight - distanceToKeyboard);
			Assert.True(restingBottom - openPosition > 2 * positionTolerance, "The keyboard does not move the popup, so the test cannot fail.");

			var follower = CreateKeyboardFollower(activity, popup);
			try
			{
				AddLayoutListeners(decorView, follower);
				using var insetsReceiver = new AView(popupView.Context);
				var keyboard = new SimulatedKeyboard(follower, insetsReceiver);
				// The curve that AndroidX puts into the insets
				using var androidXOpeningCurve = new PathInterpolator(0, 1.1f, 0, 1);

				// Act
				var positionsOfTheFirstOpening = await OpenInAndroidXFramesAsync();

				// Assert
				AssertRoseInSmallSteps(positionsOfTheFirstOpening, "the first time");

				// Arrange
				var closing = keyboard.Prepare(0);
				keyboard.Start(closing);
				keyboard.Step(closing, 1, 0);
				keyboard.End(closing);
				await AssertComesToRestAtAsync(() => GetBottomOnScreen(movingView), restingBottom, "With the keyboard closed the popup's bottom");

				// Act
				var positionsOfTheSecondOpening = await OpenInAndroidXFramesAsync();

				// Assert
				AssertRoseInSmallSteps(positionsOfTheSecondOpening, "again");

				async Task<List<int>> OpenInAndroidXFramesAsync()
				{
					var animation = keyboard.Prepare(openKeyboardHeight);
					await WaitForFramesAsync(popupView, 5);
					keyboard.Start(animation);
					var positions = new List<int> { GetBottomOnScreen(movingView) };
					foreach (var fraction in androidXAnimationFractions)
					{
						keyboard.Step(animation, fraction, (int)(openKeyboardHeight * androidXOpeningCurve.GetInterpolation(fraction)));
						await WaitForFramesAsync(popupView, 3);
						positions.Add(GetBottomOnScreen(movingView));
					}

					keyboard.End(animation);
					await AssertComesToRestAtAsync(() => GetBottomOnScreen(movingView), openPosition, "With the keyboard open the popup's bottom");

					return positions;
				}

				void AssertRoseInSmallSteps(List<int> positions, string opening)
				{
					var largestStep = (restingBottom - openPosition) * largestStepShare;
					Assert.True(
						positions.Zip(positions.Skip(1), static (previous, next) => previous - next).All(step => step >= -positionTolerance && step <= largestStep),
						$"Opening {opening}, the popup should go up from {restingBottom} px to {openPosition} px in steps of at most {largestStep:F0} px, the positions were {string.Join(", ", positions)}.");
				}
			}
			finally
			{
				follower.StopListening();
			}
		});
	}

	// Android 11 can report the height of a new keyboard's first layout, and its real height only after the animation
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task TallPopupTakesItsPlaceInOneStepWhenTheKeyboardRisesWithoutAnAnimation(bool doesAnAnimationToALowHeightComeFirst)
	{
		// Arrange
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), lateHeightsNeedAndroid11);
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async activity =>
		{
			var popup = CreateTallPopup(page.Height, out var entry);
			await ShowPopupAsync(page, popup);
			var popupView = GetPlatformView(popup);
			var editText = EditTextHelpers.GetEditText(entry);
			await FocusWithoutKeyboardAsync(entry);
			var restingBottom = GetBottomOnScreen(editText);
			var decorView = GetDialogWindow(activity, popupView).DecorView;
			var openKeyboardHeight = decorView.Height / 2;
			var openPosition = GetBottomOnScreen(decorView) - openKeyboardHeight;
			Assert.True(restingBottom - openPosition > 2 * positionTolerance, "The keyboard does not reach the entry, so the test cannot fail.");

			var follower = CreateKeyboardFollower(activity, popup);
			try
			{
				AddLayoutListeners(decorView, follower);
				using var insetsReceiver = new AView(popupView.Context);
				var keyboard = new SimulatedKeyboard(follower, insetsReceiver);
				using var slowedAnimations = new SlowedAnimations(popupAnimationSlowDown);
				if (doesAnAnimationToALowHeightComeFirst)
				{
					// Less than the navigation bar covers, so the popup does not move
					var lowKeyboardHeight = decorView.Height / 50;
					var animation = keyboard.Prepare(lowKeyboardHeight);
					await WaitForFramesAsync(popupView, 5);
					keyboard.Start(animation);
					keyboard.MoveTo(animation, lowKeyboardHeight);
					keyboard.End(animation);
					await WaitForFramesAsync(popupView, 5);
				}

				using var recorder = new DrawnFrameRecorder(popupView, () => GetBottomOnScreen(editText));
				recorder.StartRecording();

				try
				{
					// Act
					keyboard.ReportHeight(openKeyboardHeight);

					// Assert
					await AssertComesToRestAtAsync(() => GetBottomOnScreen(editText), openPosition, "With the keyboard open the bottom of the focused entry");
				}
				finally
				{
					recorder.StopRecording();
				}

				Assert.True(
					recorder.Frames.All(frame => Math.Abs(frame.Position - restingBottom) <= positionTolerance || Math.Abs(frame.Position - openPosition) <= positionTolerance),
					$"The entry did not go from {restingBottom} px to {openPosition} px in one step, the drawn positions were {Describe(recorder.Frames)}.");
			}
			finally
			{
				follower.StopListening();
			}
		});
	}

	[Fact]
	public async Task TallPopupGlidesToALowEntryThatGetsTheFocusAfterTheKeyboardRoseWithoutAnAnimation()
	{
		// Arrange
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), lateHeightsNeedAndroid11);
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var topEntry = new Entry { Text = "Top" };
		var lowEntry = new Entry { Text = "Low" };
		var layout = new VerticalStackLayout { WidthRequest = 200 };
		var popup = new Popup { Content = layout };
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async activity =>
		{
			layout.Add(topEntry);
			layout.Add(new BoxView { HeightRequest = page.Height * 0.6 });
			layout.Add(lowEntry);
			await ShowPopupAsync(page, popup);
			var popupView = GetPlatformView(popup);
			var lowEditText = EditTextHelpers.GetEditText(lowEntry);
			await FocusWithoutKeyboardAsync(topEntry);
			var decorView = GetDialogWindow(activity, popupView).DecorView;
			var openKeyboardHeight = decorView.Height / 2;
			var openPosition = GetBottomOnScreen(decorView) - openKeyboardHeight;

			var follower = CreateKeyboardFollower(activity, popup);
			try
			{
				AddLayoutListeners(decorView, follower);
				using var insetsReceiver = new AView(popupView.Context);
				var keyboard = new SimulatedKeyboard(follower, insetsReceiver);
				using var slowedAnimations = new SlowedAnimations(popupAnimationSlowDown);
				keyboard.ReportHeight(openKeyboardHeight);
				await WaitForFramesAsync(popupView, 5);
				var bottomBeforeTheFocusMoved = GetBottomOnScreen(lowEditText);
				Assert.True(bottomBeforeTheFocusMoved - openPosition > 2 * positionTolerance, "The keyboard does not reach the low entry, so the test cannot fail.");
				SoftKeyboardHelpers.KeepFocusFromShowingTheKeyboard(lowEntry);
				using var recorder = new DrawnFrameRecorder(popupView, () => GetBottomOnScreen(lowEditText));
				recorder.StartRecording();

				try
				{
					// Act
					lowEntry.Focus();

					// Assert
					await AssertComesToRestAtAsync(() => GetBottomOnScreen(lowEditText), openPosition, "With the focus in the low entry its bottom");
				}
				finally
				{
					recorder.StopRecording();
				}

				Assert.True(
					recorder.Frames.Any(frame => frame.Position > openPosition + positionTolerance && frame.Position < bottomBeforeTheFocusMoved - positionTolerance),
					$"The entry jumped from {bottomBeforeTheFocusMoved} px to {openPosition} px, the drawn positions were {Describe(recorder.Frames)}.");
			}
			finally
			{
				follower.StopListening();
			}
		});
	}

	// Android 16 restarts the opening from a hidden keyboard when it cancels a closing that has not ended
	[Fact]
	public async Task PopupStaysUpWhileAKeyboardThatRestartsFromHiddenComesBackToIt()
	{
		// Arrange
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), restartingKeyboardsNeedAndroid11);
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
			var follower = CreateKeyboardFollower(activity, popup);
			try
			{
				using var insetsReceiver = new AView(popupView.Context);
				var keyboard = new SimulatedKeyboard(follower, insetsReceiver);
				await OpenAsync(keyboard, popupView, openKeyboardHeight);
				await popupBottom.AssertIsAboveAsync(openKeyboardHeight);
				var closing = keyboard.Prepare(0);
				await WaitForFramesAsync(popupView, 2);
				keyboard.Start(closing);
				keyboard.MoveTo(closing, openKeyboardHeight / 2);
				await popupBottom.AssertIsAboveAsync(openKeyboardHeight / 2);
				var halfClosedPosition = popupBottom.CurrentPosition;
				Assert.True(popupBottom.RestingPosition - halfClosedPosition > 2 * positionTolerance, "Half of the keyboard does not move the popup, so the test cannot fail.");
				keyboard.End(closing);
				using var recorder = new DrawnFrameRecorder(popupView, () => popupBottom.CurrentPosition);
				recorder.StartRecording();

				try
				{
					// Act
					var reopening = keyboard.Prepare(openKeyboardHeight);
					await WaitForFramesAsync(popupView, 2);
					keyboard.Start(reopening);
					foreach (var percent in restartingKeyboardPercentages)
					{
						keyboard.MoveTo(reopening, openKeyboardHeight * percent / 100);
						await WaitForFramesAsync(popupView, 2);
					}

					// Assert
					await popupBottom.AssertIsAboveAsync(openKeyboardHeight);
				}
				finally
				{
					recorder.StopRecording();
				}

				Assert.True(
					recorder.Frames.All(frame => frame.Position <= halfClosedPosition + positionTolerance),
					$"The popup went down with the restarted keyboard: from {halfClosedPosition} px the drawn positions were {Describe(recorder.Frames)}.");
			}
			finally
			{
				follower.StopListening();
			}
		});
	}

	// The back gesture moves the keyboard down, and the insets only change when the user lets go
	[Fact]
	public async Task PopupGoesDownWithAKeyboardThatClosesBeforeItsInsetsChange()
	{
		// Arrange
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), restartingKeyboardsNeedAndroid11);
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
			var follower = CreateKeyboardFollower(activity, popup);
			try
			{
				using var insetsReceiver = new AView(popupView.Context);
				var keyboard = new SimulatedKeyboard(follower, insetsReceiver);
				await OpenAsync(keyboard, popupView, openKeyboardHeight);
				await popupBottom.AssertIsAboveAsync(openKeyboardHeight);
				var closing = keyboard.PrepareWithoutInsets();
				keyboard.Start(closing);

				foreach (var height in new[] { openKeyboardHeight * 3 / 4, openKeyboardHeight / 2 })
				{
					// Act
					keyboard.MoveTo(closing, height);

					// Assert
					await popupBottom.AssertIsAboveAsync(height);
				}
			}
			finally
			{
				follower.StopListening();
			}
		});
	}

	// Timed from the popup's first move to its last, because a real keyboard can take a second to come
	static void AssertRoseGradually(IReadOnlyList<DrawnFrame> frames, int restingBottom, int openPosition)
	{
		var way = (double)(restingBottom - openPosition);
		Assert.True(way > 2 * positionTolerance, $"The popup has nowhere to move from {restingBottom} px, so the test cannot fail.");
		var shares = frames.Select(frame => (frame.Time, Share: (restingBottom - frame.Position) / way)).ToArray();
		var shareTolerance = positionTolerance / way;
		var firstMove = Array.FindIndex(shares, frame => frame.Share > shareTolerance);
		var lastMove = Array.FindIndex(shares, frame => frame.Share >= 1 - shareTolerance);
		Assert.True(firstMove >= 0 && lastMove >= firstMove, $"The popup did not get from {restingBottom} px to {openPosition} px, the drawn positions were {Describe(frames)}.");

		var duration = shares[lastMove].Time - shares[firstMove].Time;
		var shareAfterAQuarter = shares.Last(frame => frame.Time <= shares[firstMove].Time + (duration / 4)).Share;
		var steps = shares.Zip(shares.Skip(1), static (previous, next) => next.Share - previous.Share).ToArray();
		var drawnShares = string.Join(", ", shares.Select(static frame => FormattableString.Invariant($"{frame.Share:F2}")).Distinct());
		var description = FormattableString.Invariant($"The popup moved for {duration.TotalMilliseconds:F0} ms, its largest step was {steps.Max():F2} of the way and {shareAfterAQuarter:F2} of the way was done after a quarter of that time. The shares of the way were {drawnShares}, and the drawn positions {Describe(frames)}.");

		Assert.True(duration >= shortestMoveWithTheKeyboard, description);
		Assert.True(shareAfterAQuarter <= largestShareAfterAQuarterOfTheMove, description);
		Assert.True(steps.All(step => step >= -shareTolerance && step <= largestStepShare), description);
	}

	static async Task OpenAsync(SimulatedKeyboard keyboard, AView popupView, int height)
	{
		var animation = keyboard.Prepare(height);
		await WaitForFramesAsync(popupView, 2);
		keyboard.Start(animation);
		keyboard.MoveTo(animation, height);
		keyboard.End(animation);
	}

	// For a test that reports the keyboard itself
	static async Task FocusWithoutKeyboardAsync(Entry entry)
	{
		var editText = EditTextHelpers.GetEditText(entry);
		var decorView = editText.RootView ?? throw new InvalidOperationException("The entry is not in a window.");

		// On API 25 and 27 the focus opens the keyboard although ShowSoftInputOnFocus is off, so nothing in the window gets to hear of it
		ViewCompat.SetWindowInsetsAnimationCallback(decorView, null);
		ViewCompat.SetOnApplyWindowInsetsListener(decorView, new KeyboardIgnoringInsetsListener());
		SoftKeyboardHelpers.KeepFocusFromShowingTheKeyboard(entry);
		entry.Focus();
		await AssertEventually(() => editText.IsFocused, timeout, message: "The entry never got the focus.");
		await WaitForFramesAsync(editText, 2);
	}

	// For a test that reports the insets itself, and so does not let the follower listen to the window
	static void AddLayoutListeners(AView decorView, PopupKeyboardFollower follower)
	{
		decorView.ViewTreeObserver?.AddOnGlobalLayoutListener(follower);
		decorView.ViewTreeObserver?.AddOnPreDrawListener(follower);
	}

	static Popup CreatePopupOfKind(PopupKind kind, double pageHeight, out Entry entry)
	{
		switch (kind)
		{
			case PopupKind.TallPopup:
				return CreateTallPopup(pageHeight, out entry);
			case PopupKind.PopupWithAListAboveItsEntry:
				return CreatePopupWithEntryBelowAContainerOfFixedHeight(pageHeight, true, out entry);
			case PopupKind.PopupWithAScrollViewAboveItsEntry:
				return CreatePopupWithEntryBelowAContainerOfFixedHeight(pageHeight, false, out entry);
			case PopupKind.PopupThatShrinks:
				var popup = CreatePopupWithScrollableEntries(out var entries, out _);
				entry = entries[0];
				return popup;
			default:
				throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
		}
	}

	// A popup that slides moves its focused entry with it; one that shrinks moves its bottom edge
	static AView GetMovingView(PopupKind kind, Popup popup, Entry entry) =>
		kind is PopupKind.PopupThatShrinks ? GetPlatformView(GetBorder(popup)) : EditTextHelpers.GetEditText(entry);

	static Popup CreatePopupWithEntryBelowAContainerOfFixedHeight(double pageHeight, bool isContainerAList, out Entry entry)
	{
		var items = Enumerable.Range(1, 50).Select(static number => $"Item {number}").ToArray();
		View container;
		if (isContainerAList)
		{
			container = new CollectionView { HeightRequest = pageHeight * 0.7, ItemsSource = items };
		}
		else
		{
			var rows = new VerticalStackLayout();
			foreach (var item in items)
			{
				rows.Add(new Label { Text = item });
			}

			container = new ScrollView { HeightRequest = pageHeight * 0.7, Content = rows };
		}

		entry = new Entry { Text = "Below the container" };

		return new Popup { Content = new VerticalStackLayout { WidthRequest = 200, Children = { container, entry } } };
	}

	static PopupKeyboardFollower CreateKeyboardFollower(Activity activity, Popup popup)
	{
		var popupView = GetPlatformView(popup);
		var popupPageLayout = GetPopupPageLayout(popup);

		return new PopupKeyboardFollower(GetDialogWindow(activity, popupView).DecorView, popupPageLayout, GetPlatformView(popupPageLayout), popupView);
	}

	// Hands everything on to the follower and notes the height that it reports
	sealed class KeyboardHeightListener(PopupKeyboardFollower follower) : WindowInsetsAnimationCompat.Callback(DispatchModeStop), IOnApplyWindowInsetsListener
	{
		bool isKeyboardAnimating;

		public int KeyboardHeight { get; private set; }

		// A keyboard can also change its height without an animation. During one the insets hold the height that it is on its way to,
		// and a keyboard that is gone for a moment is not where the popup has to follow it
		public WindowInsetsCompat? OnApplyWindowInsets(AView? view, WindowInsetsCompat? insets)
		{
			var reportedHeight = insets?.GetInsets(WindowInsetsCompat.Type.Ime())?.Bottom ?? 0;
			if (!isKeyboardAnimating && reportedHeight > 0)
			{
				KeyboardHeight = reportedHeight;
			}

			return follower.OnApplyWindowInsets(view, insets);
		}

		public override void OnPrepare(WindowInsetsAnimationCompat? animation)
		{
			isKeyboardAnimating |= IsKeyboardAnimation(animation);
			follower.OnPrepare(animation);
		}

		public override WindowInsetsAnimationCompat.BoundsCompat? OnStart(WindowInsetsAnimationCompat? animation, WindowInsetsAnimationCompat.BoundsCompat? bounds) => follower.OnStart(animation, bounds);

		public override WindowInsetsCompat? OnProgress(WindowInsetsCompat? insets, IList<WindowInsetsAnimationCompat>? runningAnimations)
		{
			KeyboardHeight = insets?.GetInsets(WindowInsetsCompat.Type.Ime())?.Bottom ?? KeyboardHeight;
			return follower.OnProgress(insets, runningAnimations);
		}

		public override void OnEnd(WindowInsetsAnimationCompat? animation)
		{
			isKeyboardAnimating &= !IsKeyboardAnimation(animation);
			follower.OnEnd(animation);
		}

		static bool IsKeyboardAnimation(WindowInsetsAnimationCompat? animation) => animation is not null && (animation.TypeMask & WindowInsetsCompat.Type.Ime()) is not 0;
	}

	// Takes the keyboard out of the insets, as the popup's follower does, and does nothing else with it
	sealed class KeyboardIgnoringInsetsListener : Java.Lang.Object, IOnApplyWindowInsetsListener
	{
		public WindowInsetsCompat? OnApplyWindowInsets(AView? view, WindowInsetsCompat? insets)
		{
			if (view is null || insets is null)
			{
				return insets;
			}

			var builder = new WindowInsetsCompat.Builder(insets);
			builder.SetInsets(WindowInsetsCompat.Type.Ime(), AndroidX.Core.Graphics.Insets.None);
			builder.SetVisible(WindowInsetsCompat.Type.Ime(), false);

			return ViewCompat.OnApplyWindowInsets(view, builder.Build() ?? insets);
		}
	}

	// The insets and callbacks that Android sends, built by the test, for what a real keyboard does not do on demand
	sealed class SimulatedKeyboard(PopupKeyboardFollower follower, AView insetsReceiver)
	{
		int preparedHeight;

		// What Android reports before an animation: that it is coming, and the height that the keyboard will have
		public WindowInsetsAnimationCompat Prepare(int finalHeight)
		{
			var animation = PrepareWithoutInsets();
			preparedHeight = finalHeight;
			ReportHeight(finalHeight);

			return animation;
		}

		public WindowInsetsAnimationCompat PrepareWithoutInsets()
		{
			var animation = new WindowInsetsAnimationCompat(WindowInsetsCompat.Type.Ime(), null, 285);
			follower.OnPrepare(animation);

			return animation;
		}

		public void Start(WindowInsetsAnimationCompat animation) => follower.OnStart(animation, null);

		public void MoveTo(WindowInsetsAnimationCompat animation, int height)
		{
			// Before API 30 the follower takes the height from the animation's progress, here that of an opening from no keyboard
			if (!OperatingSystem.IsAndroidVersionAtLeast(30))
			{
				animation.Fraction = 1 - MathF.Cbrt(1 - (height / (float)preparedHeight));
			}

			follower.OnProgress(CreateInsets(height), [animation]);
		}

		// One frame of the animation that AndroidX simulates: its progress, and the height of AndroidX's own curve in the insets
		public void Step(WindowInsetsAnimationCompat animation, float fraction, int heightInTheInsets)
		{
			animation.Fraction = fraction;
			follower.OnProgress(CreateInsets(heightInTheInsets), [animation]);
		}

		public void End(WindowInsetsAnimationCompat animation) => follower.OnEnd(animation);

		// A view of its own receives the built insets, so that they do not reach the views of the window
		public void ReportHeight(int height) => follower.OnApplyWindowInsets(insetsReceiver, CreateInsets(height));

		static WindowInsetsCompat CreateInsets(int keyboardHeight)
		{
			var builder = new WindowInsetsCompat.Builder();
			var keyboardInsets = AndroidX.Core.Graphics.Insets.Of(0, 0, 0, keyboardHeight) ?? throw new InvalidOperationException("Android returned no Insets.");
			builder.SetInsets(WindowInsetsCompat.Type.Ime(), keyboardInsets);

			return builder.Build() ?? throw new InvalidOperationException("Android returned no WindowInsets.");
		}
	}
}