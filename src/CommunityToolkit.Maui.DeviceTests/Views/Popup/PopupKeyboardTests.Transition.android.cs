using System.Diagnostics;
using Android.OS;
using Android.Views;
using CommunityToolkit.Maui.Core.Platform;
using CommunityToolkit.Maui.Views;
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

	// So slow that a move with the keyboard cannot be mistaken for the 250 ms in which Android pans a window
	const float keyboardAnimationSlowDown = 20;

	// The longest animation of the keyboard, Android's 340 ms for hiding it, slowed down
	static readonly TimeSpan longestKeyboardAnimation = TimeSpan.FromMilliseconds(340 * keyboardAnimationSlowDown);
	static readonly TimeSpan shortestMoveWithTheKeyboard = TimeSpan.FromMilliseconds(750);
	static readonly TimeSpan frameDelayAllowance = TimeSpan.FromSeconds(1);
	static readonly TimeSpan timeAtRestBeforeAMoveIsOver = TimeSpan.FromSeconds(1);
	static readonly TimeSpan transitionTimeout = TimeSpan.FromSeconds(30);

	static readonly int[] heldKeyboardPercentages = [75, 50, 25, 50, 75];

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
			await SoftKeyboardHelpers.EnsureHiddenAsync();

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
			entry.Focus();
			using var slowedAnimations = new SlowedAnimations(keyboardAnimationSlowDown);

			int GetPosition() => GetBottomOnScreen(movingView);
			int GetOpenPosition() => Math.Min(restingBottom, GetVisibleBottom(popupView) - distanceToKeyboard);
			async Task ShowTheKeyboardAsync() => Assert.True(await SoftKeyboardHelpers.TryShowAsync(entry), "The keyboard could not be asked for.");
			async Task HideTheKeyboardAsync() => await entry.HideKeyboardAsync();

			// Act
			var opening = await RecordMoveAsync(popupView, GetPosition, GetOpenPosition, ShowTheKeyboardAsync);

			// Assert
			Assert.True(visibleFrame.ShowsKeyboard, $"The keyboard did not open: {visibleFrame}.");
			AssertMovedStepByStep(opening, restingBottom, GetOpenPosition(), "opening");

			// Arrange
			var openBottom = GetPosition();

			// Act
			var closing = await RecordMoveAsync(popupView, GetPosition, () => restingBottom, HideTheKeyboardAsync);

			// Assert
			AssertMovedStepByStep(closing, openBottom, restingBottom, "closing");

			// Act
			var reopening = await RecordMoveAsync(popupView, GetPosition, GetOpenPosition, ShowTheKeyboardAsync);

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

	// Nothing under the library's decor view hears the keyboard's animation, so its end is only known by the time that it takes
	static async Task<IReadOnlyList<DrawnFrame>> RecordMoveAsync(AView popupView, Func<int> getPosition, Func<int> getExpectedEndPosition, Func<Task> moveKeyboard)
	{
		using var recorder = new DrawnFrameRecorder(popupView, getPosition);
		recorder.StartRecording();
		try
		{
			await moveKeyboard();

			var isAtRest = await Wait(
				() => recorder.Elapsed >= longestKeyboardAnimation + frameDelayAllowance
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
			Assert.True(Math.Abs(step) <= Math.Abs(distance) / 2, $"One frame moved the popup by {step} px, more than half of the whole way. {description}.");

			var progress = (frames[index].Position - startPosition) * direction;
			Assert.True(progress >= furthestProgress - positionTolerance, $"The popup moved back by {furthestProgress - progress} px. {description}.");
			furthestProgress = Math.Max(furthestProgress, progress);
		}

		Assert.True(firstMoveTime is not null, $"The popup did not move. {description}.");
		var moveDuration = lastMoveTime - (firstMoveTime ?? lastMoveTime);
		Assert.True(moveDuration >= shortestMoveWithTheKeyboard, $"The popup moved within {moveDuration.TotalMilliseconds:F0} ms, so not together with the keyboard, which takes {longestKeyboardAnimation.TotalMilliseconds:F0} ms here. {description}.");
		Assert.True(moveDuration <= longestKeyboardAnimation + frameDelayAllowance, $"The popup still moved {moveDuration.TotalMilliseconds:F0} ms after it started, so after the keyboard's animation ended. {description}.");
	}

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

		// The keyboard must be open for a view of this window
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

	readonly record struct DrawnFrame(TimeSpan Time, int Position);

	// OnDraw and not PreDraw: Android also raises PreDraw for a frame that a listener then keeps from being drawn
	sealed class DrawnFrameRecorder : Java.Lang.Object, ViewTreeObserver.IOnDrawListener
	{
		readonly Stopwatch stopwatch = Stopwatch.StartNew();
		readonly List<DrawnFrame> frames;
		readonly Func<int> getPosition;
		readonly AView view;

		public DrawnFrameRecorder(AView view, Func<int> getPosition)
		{
			this.view = view;
			this.getPosition = getPosition;
			frames = [new DrawnFrame(TimeSpan.Zero, getPosition())];
		}

		public IReadOnlyList<DrawnFrame> Frames => frames;

		public TimeSpan Elapsed => stopwatch.Elapsed;

		public TimeSpan LastMoveTime { get; private set; }

		public void StartRecording() => view.ViewTreeObserver?.AddOnDrawListener(this);

		public void StopRecording() => view.ViewTreeObserver?.RemoveOnDrawListener(this);

		public void OnDraw()
		{
			var frame = new DrawnFrame(stopwatch.Elapsed, getPosition());
			if (frame.Position != frames[^1].Position)
			{
				LastMoveTime = frame.Time;
			}

			frames.Add(frame);
		}
	}
}