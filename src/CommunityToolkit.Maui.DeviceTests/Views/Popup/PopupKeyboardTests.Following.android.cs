using Android.App;
using AndroidX.Core.View;
using CommunityToolkit.Maui.Views;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using AView = Android.Views.View;
using ScrollView = Microsoft.Maui.Controls.ScrollView;

namespace CommunityToolkit.Maui.DeviceTests;

// The popup stays in step with the keyboard when it switches to sliding, and when the keyboard vanishes without an animation
public partial class PopupKeyboardTests
{
	const string builtInsetsNeedAndroid11 = "Before Android 11 (API 30) the insets that a test builds cannot carry the keyboard's height.";

	// For the popup's own 250 ms animations, so that a slow frame cannot take it all the way down before the test reports the keyboard again
	const float popupAnimationSlowDown = 10;

	// Well within the popup's wait for a keyboard that is gone, which is 150 ms
	const int withinThePopupsWaitMilliseconds = 75;

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task EntryBelowAContainerOfFixedHeightMovesWithTheKeyboardFromTheFirstFrameThatReachesIt(bool isContainerAList)
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), slowingTheKeyboardDownNeedsAndroid11);
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async activity =>
		{
			var popup = CreatePopupWithEntryBelowAContainerOfFixedHeight(page.Height, isContainerAList, out var entry);
			await ShowPopupAsync(page, popup);
			var popupView = GetPlatformView(popup);
			var editText = EditTextHelpers.GetEditText(entry);
			var restingBottom = GetBottomOnScreen(editText);
			var windowBottom = GetBottomOnScreen(editText.RootView ?? throw new InvalidOperationException("The entry is not in a window."));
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
				using var slowedAnimations = new SlowedAnimations(keyboardAnimationSlowDown);
				using var keyboardTops = new DrawnFrameRecorder(popupView, () => windowBottom - keyboard.KeyboardHeight);
				keyboardTops.StartRecording();

				int GetOpenPosition() => Math.Min(restingBottom, GetVisibleBottom(popupView));
				async Task ShowTheKeyboardAsync() => Assert.True(await SoftKeyboardHelpers.TryShowAsync(entry), "The keyboard could not be asked for.");

				// Act
				IReadOnlyList<DrawnFrame> entryBottoms;
				try
				{
					entryBottoms = await RecordMoveAsync(popupView, () => GetBottomOnScreen(editText), GetOpenPosition, ShowTheKeyboardAsync);
				}
				finally
				{
					keyboardTops.StopRecording();
				}

				// Assert
				Assert.True(visibleFrame.ShowsKeyboard, $"The keyboard did not open: {visibleFrame}.");
				var framesInReach = entryBottoms.Zip(keyboardTops.Frames, static (entryBottom, keyboardTop) => (EntryBottom: entryBottom.Position, KeyboardTop: keyboardTop.Position))
					.Where(frame => frame.KeyboardTop < restingBottom)
					.ToArray();
				var description = $"The entry was drawn at {Describe(entryBottoms)}, and the keyboard's top at {Describe(keyboardTops.Frames)}";
				Assert.True(framesInReach.Select(static frame => frame.KeyboardTop).Distinct().Count() > 2, $"The keyboard did not pass the entry, which rests at {restingBottom} px, in several steps, so the test cannot fail. {description}.");
				Assert.True(framesInReach.All(static frame => Math.Abs(frame.EntryBottom - frame.KeyboardTop) <= positionTolerance), $"The entry did not stay on top of the keyboard. {description}.");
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
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), builtInsetsNeedAndroid11);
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
			SoftKeyboardHelpers.KeepFocusFromShowingTheKeyboard(entry);
			entry.Focus();
			await AssertEventually(() => editText.IsFocused, timeout, message: "The entry never got the focus.");
			await WaitForFramesAsync(popupView, 2);

			var restingBottom = GetBottomOnScreen(editText);
			var decorView = GetDialogWindow(activity, popupView).DecorView;
			var windowBottom = GetBottomOnScreen(decorView);
			var openKeyboardHeight = decorView.Height / 2;
			Assert.True(restingBottom > windowBottom - openKeyboardHeight, $"The keyboard does not reach the entry, which ends at {restingBottom}, so the test cannot fail.");

			var follower = CreateKeyboardFollower(activity, popup);
			try
			{
				decorView.ViewTreeObserver?.AddOnGlobalLayoutListener(follower);
				decorView.ViewTreeObserver?.AddOnPreDrawListener(follower);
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
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), builtInsetsNeedAndroid11);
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
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), builtInsetsNeedAndroid11);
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
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), builtInsetsNeedAndroid11);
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
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), builtInsetsNeedAndroid11);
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

	// The insets and callbacks that Android sends, built by the test, for what a real keyboard does not do on demand
	sealed class SimulatedKeyboard(PopupKeyboardFollower follower, AView insetsReceiver)
	{
		// What Android reports before an animation: that it is coming, and the height that the keyboard will have
		public WindowInsetsAnimationCompat Prepare(int finalHeight)
		{
			var animation = new WindowInsetsAnimationCompat(WindowInsetsCompat.Type.Ime(), null, 285);
			follower.OnPrepare(animation);
			ReportHeight(finalHeight);

			return animation;
		}

		public void Start(WindowInsetsAnimationCompat animation) => follower.OnStart(animation, null);

		public void MoveTo(WindowInsetsAnimationCompat animation, int height) => follower.OnProgress(CreateInsets(height), [animation]);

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