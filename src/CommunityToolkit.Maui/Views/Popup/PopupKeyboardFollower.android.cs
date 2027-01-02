using System.Diagnostics.CodeAnalysis;
using Android.Animation;
using Android.Views;
using Android.Views.Animations;
using AndroidX.Core.View;
using Microsoft.Maui.Platform;
using AndroidInsets = AndroidX.Core.Graphics.Insets;
using AndroidView = Android.Views.View;

namespace CommunityToolkit.Maui.Views;

// Android and .NET MAUI make room for the keyboard in one step, so the DecorView, which comes before both, hides it from them. Below API 30
// .NET MAUI still sees it in the root's visible insets, so popup content with its own SoftInput safe area can briefly pad itself
// Heights and positions are in pixels of the dialog window
sealed class PopupKeyboardFollower(AndroidView decorView, PopupPage.PopupPageLayout popupPageLayout, AndroidView popupPageLayoutView, AndroidView popupView, Func<bool> isInMultiWindowMode)
	: WindowInsetsAnimationCompat.Callback(DispatchModeStop), IOnApplyWindowInsetsListener, ViewTreeObserver.IOnGlobalLayoutListener, ViewTreeObserver.IOnPreDrawListener, ValueAnimator.IAnimatorUpdateListener
{
	// As long as Android takes to slide a window to its focused field
	const int ownAnimationMilliseconds = 250;
	const int loweringDelayMilliseconds = 150;

	// As long as Android's System UI takes to move the keyboard of an app in multi-window mode:
	// https://github.com/aosp-mirror/platform_frameworks_base/blob/android-16.0.0_r1/libs/WindowManager/Shell/src/com/android/wm/shell/common/DisplayImeController.java#L71-L73
	const int systemUIOpeningMilliseconds = 275;
	const int systemUIClosingMilliseconds = 340;

	// System UI tells the app only after it started to move the keyboard. Without a head start the popup would be 10 to 50 ms late,
	// enough for the keyboard to cover the focused field on the way:
	// https://github.com/aosp-mirror/platform_frameworks_base/blob/android-16.0.0_r1/libs/WindowManager/Shell/src/com/android/wm/shell/common/DisplayImeController.java#L749-L754
	const int openingHeadStartMilliseconds = 50;

	readonly PopupFocusedField focusedField = new(popupView);
	readonly Thickness paddingWithoutKeyboard = popupPageLayout.Padding;
	readonly int keyboardInsetsType = WindowInsetsCompat.Type.Ime();
	readonly int[] layoutLocation = new int[2];
	readonly DecelerateInterpolator simulatedOpeningInterpolator = new(1.5f);

	WindowInsetsAnimationCompat? keyboardAnimation;
	bool didKeyboardAnimationStart;
	bool didReceiveInsets;

	// The height that the popup is laid out for now, and the one that the keyboard has once it is still
	int keyboardHeight;
	int settledKeyboardHeight;
	int keyboardAnimationTargetHeight;
	int keyboardHeightAtAnimationStart;
	bool didKeyboardRiseWithoutAnimation;

	// The popup keeps this height until a keyboard that opens again reaches it
	int keyboardHeightToKeep;

	bool isRaisingKeyboardHeight;
	bool isLoweringKeyboardHeight;
	Java.Lang.Runnable? startLoweringRunnable;
	ValueAnimator? keyboardHeightAnimator;
	int animatedKeyboardHeightStart;

	int roomForKeyboard;
	bool isLaidOutForTheOpenKeyboard;
	bool wasPopupLaidOut;

	bool isSliding;
	bool isFieldMeasuredForSliding;
	int? fieldBottomBeforeSliding;
	int windowHeightOfLastMeasure;
	int slideDistance;

	// Where the field's bottom edge is without the slide, so that the popup follows the keyboard without being measured again
	int fieldBottom;
	int targetFieldBottom;
	ValueAnimator? fieldBottomAnimator;
	int animatedFieldBottomStart;
	int animatedFieldBottomEnd;

	// What is left of the way to the target when the popup starts to slide while the keyboard is on its way
	int fieldBottomGap;
	int keyboardHeightAtStartOfGap;

	bool IsKeyboardMoving => keyboardAnimation is not null || isRaisingKeyboardHeight;

	bool IsKeyboardAnimationRunning => keyboardAnimation is not null && didKeyboardAnimationStart;

	// In multi-window mode System UI animates the keyboard (on Android 11 only in split screen), and the app only gets its final height:
	// https://github.com/aosp-mirror/platform_frameworks_base/blob/android-16.0.0_r1/services/core/java/com/android/server/wm/WindowState.java#L5911
	bool IsKeyboardMovedBySystemUI => OperatingSystem.IsAndroidVersionAtLeast(30) && isInMultiWindowMode();

	int KeyboardTop => decorView.Height - keyboardHeight;

	// Up to Android 14 the system pads the dialog window for the status bar, so the layout starts below the window's top and has no padding for it
	int HeightAboveOpenKeyboard
	{
		get
		{
			popupPageLayoutView.GetLocationInWindow(layoutLocation);
			return decorView.Height - settledKeyboardHeight - layoutLocation[1] - popupPageLayoutView.PaddingTop;
		}
	}

	public void StartListening()
	{
		// Clipping to the padding for the system bars would cut off the shadow, and a popup that slides up
		(popupPageLayoutView as ViewGroup)?.SetClipToPadding(false);

		ViewCompat.SetOnApplyWindowInsetsListener(decorView, this);
		ViewCompat.SetWindowInsetsAnimationCallback(decorView, this);

		// Android replaces the ViewTreeObserver when it attaches the window, so it is never stored
		decorView.ViewTreeObserver?.AddOnGlobalLayoutListener(this);
		decorView.ViewTreeObserver?.AddOnPreDrawListener(this);

		ViewCompat.RequestApplyInsets(decorView);
	}

	public void StopListening()
	{
		decorView.ViewTreeObserver?.RemoveOnGlobalLayoutListener(this);
		decorView.ViewTreeObserver?.RemoveOnPreDrawListener(this);
		ViewCompat.SetOnApplyWindowInsetsListener(decorView, null);
		ViewCompat.SetWindowInsetsAnimationCallback(decorView, null);

		fieldBottomAnimator?.RemoveUpdateListener(this);
		fieldBottomAnimator?.Cancel();
		keyboardHeightAnimator?.RemoveUpdateListener(this);
		StopAnimatingKeyboardHeight();

		keyboardAnimation = null;
		popupPageLayout.ClearValue(PopupPage.PopupPageLayout.PaddingProperty);
		popupPageLayout.PopupBorder.ClearValue(VisualElement.TranslationYProperty);

		// The views in this window have not heard of the open keyboard yet
		ViewCompat.RequestApplyInsets(decorView);
	}

	public WindowInsetsCompat? OnApplyWindowInsets(AndroidView? view, WindowInsetsCompat? insets)
	{
		if (view is null || insets is null)
		{
			return insets;
		}

		var reportedKeyboardHeight = GetKeyboardHeight(insets);

		// The keyboard's window can be hidden for a moment while its animation runs, which is not a new target
		settledKeyboardHeight = reportedKeyboardHeight is 0 && IsKeyboardAnimationRunning ? keyboardAnimationTargetHeight : reportedKeyboardHeight;

		if (keyboardAnimation is null)
		{
			FollowKeyboardWithoutAnimation(settledKeyboardHeight);
		}
		else if (!didKeyboardAnimationStart)
		{
			HandOverToKeyboardAnimation();
			TryLayOutForTheOpenKeyboard();

			// Android 11 does not report the end of an animation that was canceled before it started:
			// https://github.com/aosp-mirror/platform_frameworks_base/blob/android-11.0.0_r1/core/java/android/view/InsetsController.java#L1147
			if (OperatingSystem.IsAndroidVersionAtLeast(30) && !OperatingSystem.IsAndroidVersionAtLeast(31))
			{
				view.Post(FollowTheSettledKeyboardIfItsAnimationNeverStarted);
			}
		}

		didReceiveInsets = true;

		return ViewCompat.OnApplyWindowInsets(view, settledKeyboardHeight is 0 ? insets : RemoveKeyboard(insets));
	}

	public override void OnPrepare(WindowInsetsAnimationCompat? animation)
	{
		base.OnPrepare(animation);

		if (animation is not null && (animation.TypeMask & keyboardInsetsType) is not 0)
		{
			keyboardAnimation = animation;
			didKeyboardAnimationStart = false;
		}
	}

	public override WindowInsetsAnimationCompat.BoundsCompat? OnStart(WindowInsetsAnimationCompat? animation, WindowInsetsAnimationCompat.BoundsCompat? bounds)
	{
		if (keyboardAnimation is not null && keyboardAnimation.Equals(animation))
		{
			// Again, for an animation that reported no insets before its start
			HandOverToKeyboardAnimation();
			didKeyboardAnimationStart = true;
			keyboardAnimationTargetHeight = settledKeyboardHeight;
			keyboardHeightAtAnimationStart = keyboardHeight;

			if (isFieldMeasuredForSliding && keyboardHeight < settledKeyboardHeight && !OperatingSystem.IsAndroidVersionAtLeast(30))
			{
				SpreadSlideOverTheKeyboardsWay();
			}
		}

		return bounds;
	}

	public override WindowInsetsCompat? OnProgress(WindowInsetsCompat? insets, IList<WindowInsetsAnimationCompat>? runningAnimations)
	{
		// Below API 30 an animation goes on after the next one has started, and reports heights of its own
		if (insets is not null && runningAnimations is not null && IsKeyboardAnimationAmong(runningAnimations))
		{
			var animatedKeyboardHeight = OperatingSystem.IsAndroidVersionAtLeast(30) ? GetKeyboardHeight(insets) : GetSimulatedKeyboardHeight(keyboardAnimation);
			if (animatedKeyboardHeight >= keyboardHeightToKeep)
			{
				keyboardHeightToKeep = 0;
			}

			FollowKeyboard(Math.Max(animatedKeyboardHeight, keyboardHeightToKeep));
		}

		return insets;
	}

	public override void OnEnd(WindowInsetsAnimationCompat? animation)
	{
		base.OnEnd(animation);

		if (keyboardAnimation is not null && keyboardAnimation.Equals(animation))
		{
			keyboardAnimation = null;
			keyboardHeightToKeep = 0;

			// Not the height of the last insets: after a canceled back gesture, or a canceled animation, they can be out of date
			ViewCompat.RequestApplyInsets(decorView);
		}
	}

	public void OnGlobalLayout() => wasPopupLaidOut = true;

	// PreDraw comes after the layout pass and before the drawing, so a frame that would show a cut-off field can be skipped
	public bool OnPreDraw()
	{
		// The sizes are not final yet: Android raises PreDraw again after the next layout pass
		if (popupPageLayoutView.IsLayoutRequested)
		{
			return !isLaidOutForTheOpenKeyboard;
		}

		if (isLaidOutForTheOpenKeyboard)
		{
			FinishLayoutForTheOpenKeyboard();
			return false;
		}

		if (isSliding)
		{
			MeasureFieldForSlidingIfItChanged();
			SlideAboveKeyboard();
			return true;
		}

		return TryFitAboveKeyboard();
	}

	public void OnAnimationUpdate(ValueAnimator animation)
	{
		var fraction = animation.AnimatedFraction;
		if (animation.Equals(keyboardHeightAnimator))
		{
			isRaisingKeyboardHeight &= fraction < 1;
			isLoweringKeyboardHeight &= fraction < 1;
			FollowKeyboard(fraction < 1 ? GetAnimatedKeyboardHeight(fraction) : settledKeyboardHeight);
			return;
		}

		fieldBottom = fraction < 1
			? animatedFieldBottomStart + (int)((animatedFieldBottomEnd - animatedFieldBottomStart) * fraction)
			: targetFieldBottom;
		SlideAboveKeyboard();
	}

	static WindowInsetsCompat RemoveKeyboard(WindowInsetsCompat insets)
	{
		var builder = new WindowInsetsCompat.Builder(insets);
		builder.SetInsets(WindowInsetsCompat.Type.Ime(), AndroidInsets.None);
		builder.SetVisible(WindowInsetsCompat.Type.Ime(), false);

		// Android 11 to 14 pad the window for the display cutout too, but only for the system bars when the insets were built by an app:
		// https://github.com/aosp-mirror/platform_frameworks_base/blob/android-14.0.0_r1/core/java/android/view/WindowInsets.java#L1453-L1458
		if (OperatingSystem.IsAndroidVersionAtLeast(30) && !OperatingSystem.IsAndroidVersionAtLeast(35)
			&& insets.GetInsets(WindowInsetsCompat.Type.StatusBars()) is AndroidInsets statusBars
			&& insets.GetInsets(WindowInsetsCompat.Type.DisplayCutout()) is AndroidInsets displayCutout)
		{
			builder.SetInsets(WindowInsetsCompat.Type.StatusBars(), AndroidInsets.Max(statusBars, displayCutout));
		}

		return builder.Build() ?? insets;
	}

	int GetKeyboardHeight(WindowInsetsCompat insets) => insets.GetInsets(keyboardInsetsType)?.Bottom ?? 0;

	// AndroidX moves the keyboard that it simulates almost all the way in the first two frames
	int GetSimulatedKeyboardHeight(WindowInsetsAnimationCompat animation)
	{
		var isOpening = settledKeyboardHeight >= keyboardHeightAtAnimationStart;
		var share = isOpening ? simulatedOpeningInterpolator.GetInterpolation(animation.Fraction) : animation.InterpolatedFraction;

		return keyboardHeightAtAnimationStart + (int)Math.Round((settledKeyboardHeight - keyboardHeightAtAnimationStart) * share);
	}

	// System UI brings the keyboard in from below the window, so a popup that is still partly up waits there until the keyboard reaches it
	int GetAnimatedKeyboardHeight(float fraction) => isRaisingKeyboardHeight
		? Math.Max(animatedKeyboardHeightStart, (int)(settledKeyboardHeight * fraction))
		: animatedKeyboardHeightStart + (int)((settledKeyboardHeight - animatedKeyboardHeightStart) * fraction);

	[MemberNotNullWhen(true, nameof(keyboardAnimation))]
	bool IsKeyboardAnimationAmong(IList<WindowInsetsAnimationCompat> runningAnimations)
	{
		if (keyboardAnimation is null)
		{
			return false;
		}

		for (var index = 0; index < runningAnimations.Count; index++)
		{
			if (keyboardAnimation.Equals(runningAnimations[index]))
			{
				return true;
			}
		}

		return false;
	}

	void FollowTheSettledKeyboardIfItsAnimationNeverStarted()
	{
		if (keyboardAnimation is not null && !didKeyboardAnimationStart)
		{
			keyboardAnimation = null;
			keyboardHeightToKeep = 0;
			FollowKeyboardWithoutAnimation(settledKeyboardHeight);
		}
	}

	// Right after it opened, the keyboard's window can be gone for a moment and come back without an animation, so a drawn popup then waits
	void FollowKeyboardWithoutAnimation(int height)
	{
		if (height > 0 && (isRaisingKeyboardHeight || CanRaiseKeyboardHeight()))
		{
			RaiseKeyboardHeight();
		}
		else if (height > 0 || keyboardHeight is 0 || !popupPageLayoutView.IsLaidOut)
		{
			StopAnimatingKeyboardHeight();
			didKeyboardRiseWithoutAnimation |= height > keyboardHeight;
			FollowKeyboard(height);
		}
		else if (!isLoweringKeyboardHeight)
		{
			StopAnimatingKeyboardHeight();
			isLoweringKeyboardHeight = true;

			// Only an animation that opened the keyboard leaves a target height behind
			if (keyboardAnimationTargetHeight is 0 || IsKeyboardMovedBySystemUI)
			{
				StartLoweringKeyboardHeight();
			}
			else
			{
				startLoweringRunnable ??= new Java.Lang.Runnable(StartLoweringKeyboardHeight);
				decorView.PostDelayed(startLoweringRunnable, loweringDelayMilliseconds);
			}
		}
	}

	// The first insets tell of a keyboard that was there before the popup, and an open keyboard changes its height in one step
	bool CanRaiseKeyboardHeight() => IsKeyboardMovedBySystemUI
		&& didReceiveInsets
		&& popupPageLayoutView.IsLaidOut
		&& (keyboardHeight is 0 || isLoweringKeyboardHeight);

	void RaiseKeyboardHeight()
	{
		// The animator heads for the latest height, also when that changes on the way
		if (isRaisingKeyboardHeight && !isLaidOutForTheOpenKeyboard)
		{
			return;
		}

		StopAnimatingKeyboardHeight();
		isRaisingKeyboardHeight = true;

		if (!TryLayOutForTheOpenKeyboard())
		{
			StartKeyboardHeightAnimator();
		}
	}

	void StartLoweringKeyboardHeight()
	{
		// A detached view keeps its posted message, so canceling cannot always remove it
		if (isLoweringKeyboardHeight)
		{
			StartKeyboardHeightAnimator();
		}
	}

	void StartKeyboardHeightAnimator()
	{
		// The message that a detached view kept can start the lowering twice
		keyboardHeightAnimator?.Cancel();

		animatedKeyboardHeightStart = keyboardHeight;
		keyboardHeightAnimator = IsKeyboardMovedBySystemUI
			? CreateAnimator(isRaisingKeyboardHeight ? systemUIOpeningMilliseconds : systemUIClosingMilliseconds, new PathInterpolator(0.4f, 0, 0.2f, 1))
			: CreateAnimator(ownAnimationMilliseconds, new DecelerateInterpolator());

		if (isRaisingKeyboardHeight)
		{
			// System UI also opens a keyboard that is still closing from where it is:
			// https://github.com/aosp-mirror/platform_frameworks_base/blob/android-16.0.0_r1/libs/WindowManager/Shell/src/com/android/wm/shell/common/DisplayImeController.java#L602-L603
			keyboardHeightAnimator?.SetCurrentFraction(keyboardHeight / (float)settledKeyboardHeight + openingHeadStartMilliseconds / (float)systemUIOpeningMilliseconds);
		}

		keyboardHeightAnimator?.Start();
	}

	void StopAnimatingKeyboardHeight()
	{
		isRaisingKeyboardHeight = false;
		isLoweringKeyboardHeight = false;
		if (startLoweringRunnable is not null)
		{
			decorView.RemoveCallbacks(startLoweringRunnable);
		}

		keyboardHeightAnimator?.Cancel();
	}

	// A keyboard that opens again starts below the popup, which would first go down with it and then up again
	void HandOverToKeyboardAnimation()
	{
		if (settledKeyboardHeight is 0)
		{
			keyboardHeightToKeep = 0;
		}
		else if (isLoweringKeyboardHeight || keyboardHeight < settledKeyboardHeight)
		{
			// Not <=: a back gesture starts with both heights equal, and the popup would not follow it
			keyboardHeightToKeep = keyboardHeight;
		}

		StopAnimatingKeyboardHeight();
	}

	void FollowKeyboard(int height)
	{
		keyboardHeight = height;

		// When Android has not laid out the popup for the open keyboard before its animation starts, the popup decides on the way
		isLaidOutForTheOpenKeyboard = false;

		if (isSliding)
		{
			SlideAboveKeyboard();
		}
		else
		{
			MakeRoom(height);
		}
	}

	// A popup that first shrinks and then slides would show both moves, so it is laid out once for the open keyboard, without drawing that.
	// A scroll view or list around the field scrolls to it when it gets smaller and does not scroll back, so such a field decides on the way
	bool CanDecideToSlideBeforeTheKeyboardShows() => !isSliding
		&& keyboardHeight is 0
		&& settledKeyboardHeight > 0
		&& focusedField.IsTextFieldFocused()
		&& DoesPopupHaveToShrinkFor(settledKeyboardHeight)
		&& !focusedField.IsInsideScrollingContent();

	bool TryLayOutForTheOpenKeyboard()
	{
		if (!CanDecideToSlideBeforeTheKeyboardShows())
		{
			return false;
		}

		isLaidOutForTheOpenKeyboard = true;
		MakeRoom(settledKeyboardHeight);
		return true;
	}

	// Not whether the keyboard covers the field: a popup that shrinks also cuts off a field that ends a little above the keyboard
	bool DoesPopupHaveToShrinkFor(int height)
	{
		var availableHeight = popupPageLayoutView.Height - popupPageLayoutView.PaddingTop - popupPageLayoutView.PaddingBottom - GetHeightCoveredBy(height);
		var popupBorder = popupPageLayout.PopupBorder;

		return popupBorder.Height + popupBorder.Margin.VerticalThickness > popupPageLayoutView.Context.FromPixels(availableHeight);
	}

	void FinishLayoutForTheOpenKeyboard()
	{
		isLaidOutForTheOpenKeyboard = false;

		if (focusedField.CanOnlyBeShownBySliding(decorView.Height - settledKeyboardHeight))
		{
			StartSliding(null);
		}
		else
		{
			MakeRoom(keyboardHeight);
		}

		// Not before the decision, because following a height cancels it, and an animator reports its first one as soon as it starts:
		// https://github.com/aosp-mirror/platform_frameworks_base/blob/android-16.0.0_r1/core/java/android/animation/ValueAnimator.java#L1145-L1157
		if (isRaisingKeyboardHeight)
		{
			StartKeyboardHeightAnimator();
		}
	}

	// Returns false when the popup has to be laid out again before it is drawn
	bool TryFitAboveKeyboard()
	{
		if (wasPopupLaidOut)
		{
			var previousRoomForKeyboard = roomForKeyboard;
			MakeRoom(keyboardHeight);
			if (roomForKeyboard != previousRoomForKeyboard)
			{
				return false;
			}
		}

		var availableHeight = popupPageLayoutView.Height - popupPageLayoutView.PaddingTop - popupPageLayoutView.PaddingBottom - roomForKeyboard;
		var canFieldBeShown = focusedField.TryKeepVisible(KeyboardTop, availableHeight, wasPopupLaidOut, settledKeyboardHeight > 0, IsKeyboardMoving || isLoweringKeyboardHeight);
		wasPopupLaidOut = false;

		if (!canFieldBeShown)
		{
			// A keyboard that rose without an animation is already there, so the popup takes its place in one step
			StartSliding(!didKeyboardRiseWithoutAnimation && focusedField.TryGetBottomToShow(HeightAboveOpenKeyboard, out var bottom) ? bottom : null);
		}

		didKeyboardRiseWithoutAnimation = false;

		return canFieldBeShown;
	}

	void MakeRoom(int height)
	{
		var newRoomForKeyboard = height is 0 ? 0 : GetHeightCoveredBy(height);
		if (newRoomForKeyboard == roomForKeyboard)
		{
			return;
		}

		roomForKeyboard = newRoomForKeyboard;
		popupPageLayout.Padding = paddingWithoutKeyboard + new Thickness(0, 0, 0, popupPageLayoutView.Context.FromPixels(roomForKeyboard));
	}

	// .NET MAUI already keeps the popup clear of the navigation bar with the padding of the native view
	int GetHeightCoveredBy(int height)
	{
		popupPageLayoutView.GetLocationInWindow(layoutLocation);
		var contentBottom = layoutLocation[1] + popupPageLayoutView.Height - popupPageLayoutView.PaddingBottom;
		return Math.Max(0, contentBottom - (decorView.Height - height));
	}

	void StartSliding(int? currentFieldBottom)
	{
		isSliding = true;
		isFieldMeasuredForSliding = false;
		fieldBottomBeforeSliding = currentFieldBottom;
		MakeRoom(0);
	}

	void MeasureFieldForSlidingIfItChanged()
	{
		// The field can lose the focus before the keyboard closes: the popup then slides back from where it is
		if (settledKeyboardHeight is 0)
		{
			return;
		}

		var heightAboveKeyboard = HeightAboveOpenKeyboard;
		var didFieldChange = focusedField.DidFocusOrCursorMove(heightAboveKeyboard) || wasPopupLaidOut || !isFieldMeasuredForSliding;
		if (!didFieldChange || !focusedField.TryGetBottomToShow(heightAboveKeyboard, out var currentBottom))
		{
			return;
		}

		wasPopupLaidOut = false;
		MoveFieldBottomTo(currentBottom);
	}

	void MoveFieldBottomTo(int newFieldBottom)
	{
		var isFirstMeasure = !isFieldMeasuredForSliding;
		var didWindowChange = windowHeightOfLastMeasure != decorView.Height;
		if (!isFirstMeasure && !didWindowChange && newFieldBottom == targetFieldBottom)
		{
			return;
		}

		targetFieldBottom = newFieldBottom;
		isFieldMeasuredForSliding = true;
		windowHeightOfLastMeasure = decorView.Height;
		fieldBottomGap = 0;

		if (isFirstMeasure && fieldBottomBeforeSliding is int bottomBeforeSliding)
		{
			MoveFieldBottomFrom(KeyboardTop + newFieldBottom - bottomBeforeSliding);
		}
		else if (isFirstMeasure && IsKeyboardMoving && !OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			SpreadSlideOverTheKeyboardsWay();
		}
		else if (isFirstMeasure || didWindowChange || keyboardHeight is 0)
		{
			fieldBottomAnimator?.Cancel();
			fieldBottom = newFieldBottom;
		}
		else
		{
			MoveFieldBottomFrom(fieldBottom);
		}
	}

	// The simulated keyboard passes a low field late, so the slide is spread over the keyboard's whole way
	void SpreadSlideOverTheKeyboardsWay() => MoveFieldBottomFrom(KeyboardTop + slideDistance);

	// On the clock of its own animation, the popup would not arrive together with a keyboard that is on its way
	void MoveFieldBottomFrom(int start)
	{
		if (IsKeyboardMoving && keyboardHeight < settledKeyboardHeight)
		{
			fieldBottomAnimator?.Cancel();
			fieldBottom = Math.Max(start, KeyboardTop);
			fieldBottomGap = targetFieldBottom - fieldBottom;
			keyboardHeightAtStartOfGap = keyboardHeight;
		}
		else
		{
			AnimateFieldBottomFrom(start);
		}
	}

	// In step with the keyboard, so that nothing is left of the gap in the keyboard's last frame
	void CloseFieldBottomGap()
	{
		// A keyboard that closes again leaves the field where it is
		if (fieldBottomGap is 0 || settledKeyboardHeight <= keyboardHeightAtStartOfGap)
		{
			return;
		}

		var remainingShare = Math.Clamp((settledKeyboardHeight - keyboardHeight) / (float)(settledKeyboardHeight - keyboardHeightAtStartOfGap), 0, 1);
		fieldBottom = targetFieldBottom - (int)(fieldBottomGap * remainingShare);

		if (remainingShare is 0)
		{
			fieldBottomGap = 0;
		}
	}

	void AnimateFieldBottomFrom(int start)
	{
		// The popup does not move while the field is above the keyboard, so that part of the way would delay the animation or end it early.
		// The end stays exact while the keyboard moves, because its top can still pass the field
		animatedFieldBottomStart = Math.Max(start, KeyboardTop);
		animatedFieldBottomEnd = IsKeyboardMoving ? targetFieldBottom : Math.Max(targetFieldBottom, KeyboardTop);
		fieldBottom = animatedFieldBottomStart;

		fieldBottomAnimator ??= CreateAnimator(ownAnimationMilliseconds, new DecelerateInterpolator());
		fieldBottomAnimator?.Cancel();
		fieldBottomAnimator?.Start();
	}

	// Not an animation of .NET MAUI: with "Remove animations" on, those never end below API 26
	ValueAnimator? CreateAnimator(int milliseconds, ITimeInterpolator interpolator)
	{
		var animator = ValueAnimator.OfFloat(0, 1);
		animator?.SetDuration(milliseconds);
		animator?.SetInterpolator(interpolator);
		animator?.AddUpdateListener(this);
		return animator;
	}

	void SlideAboveKeyboard()
	{
		CloseFieldBottomGap();

		var newSlideDistance = keyboardHeight is 0 ? 0 : Math.Max(0, fieldBottom - KeyboardTop);
		if (newSlideDistance == slideDistance)
		{
			return;
		}

		slideDistance = newSlideDistance;
		popupPageLayout.PopupBorder.TranslationY = -popupPageLayoutView.Context.FromPixels(slideDistance);
	}
}