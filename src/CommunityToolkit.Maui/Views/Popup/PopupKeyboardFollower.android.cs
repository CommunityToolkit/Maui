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
sealed class PopupKeyboardFollower(AndroidView decorView, PopupPage.PopupPageLayout popupPageLayout, AndroidView popupPageLayoutView, AndroidView popupView)
	: WindowInsetsAnimationCompat.Callback(DispatchModeStop), IOnApplyWindowInsetsListener, ViewTreeObserver.IOnGlobalLayoutListener, ViewTreeObserver.IOnPreDrawListener, ValueAnimator.IAnimatorUpdateListener
{
	// As long as Android takes to slide a window to its focused field
	const int fieldAnimationMilliseconds = 250;

	readonly PopupFocusedField focusedField = new(popupView);
	readonly Thickness paddingWithoutKeyboard = popupPageLayout.Padding;
	readonly int keyboardType = WindowInsetsCompat.Type.Ime();
	readonly int[] layoutLocation = new int[2];

	WindowInsetsAnimationCompat? keyboardAnimation;
	bool didKeyboardAnimationStart;

	// The height that the popup is laid out for now, and the one that the keyboard has once it is still
	int keyboardHeight;
	int settledKeyboardHeight;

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

	bool IsKeyboardMoving => keyboardAnimation is not null;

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

		keyboardAnimation = null;
		isLaidOutForTheOpenKeyboard = false;
		isSliding = false;
		keyboardHeight = settledKeyboardHeight = 0;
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

		settledKeyboardHeight = GetKeyboardHeight(insets);

		if (!IsKeyboardMoving)
		{
			FollowKeyboard(settledKeyboardHeight);
		}
		else if (!didKeyboardAnimationStart)
		{
			if (CanDecideToSlideBeforeTheKeyboardShows())
			{
				isLaidOutForTheOpenKeyboard = true;
				MakeRoom(settledKeyboardHeight);
			}

			// Android 11 does not report the end of an animation that was canceled before it started:
			// https://github.com/aosp-mirror/platform_frameworks_base/blob/android-11.0.0_r1/core/java/android/view/InsetsController.java#L1147
			if (OperatingSystem.IsAndroidVersionAtLeast(30) && !OperatingSystem.IsAndroidVersionAtLeast(31))
			{
				view.Post(FollowTheSettledKeyboardIfItsAnimationNeverStarted);
			}
		}

		return ViewCompat.OnApplyWindowInsets(view, settledKeyboardHeight is 0 ? insets : RemoveKeyboard(insets));
	}

	public override void OnPrepare(WindowInsetsAnimationCompat? animation)
	{
		base.OnPrepare(animation);

		if (animation is not null && (animation.TypeMask & keyboardType) is not 0)
		{
			keyboardAnimation = animation;
			didKeyboardAnimationStart = false;
		}
	}

	public override WindowInsetsAnimationCompat.BoundsCompat? OnStart(WindowInsetsAnimationCompat? animation, WindowInsetsAnimationCompat.BoundsCompat? bounds)
	{
		if (keyboardAnimation is not null && keyboardAnimation.Equals(animation))
		{
			didKeyboardAnimationStart = true;
		}

		return bounds;
	}

	public override WindowInsetsCompat? OnProgress(WindowInsetsCompat? insets, IList<WindowInsetsAnimationCompat>? runningAnimations)
	{
		// Below API 30 an animation goes on after the next one has started, and reports heights of its own
		if (insets is not null && runningAnimations is not null && IsKeyboardAnimationAmong(runningAnimations))
		{
			FollowKeyboard(GetKeyboardHeight(insets));
		}

		return insets;
	}

	public override void OnEnd(WindowInsetsAnimationCompat? animation)
	{
		base.OnEnd(animation);

		if (keyboardAnimation is not null && keyboardAnimation.Equals(animation))
		{
			keyboardAnimation = null;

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

	int GetKeyboardHeight(WindowInsetsCompat insets) => insets.GetInsets(keyboardType)?.Bottom ?? 0;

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
		if (IsKeyboardMoving && !didKeyboardAnimationStart)
		{
			keyboardAnimation = null;
			FollowKeyboard(settledKeyboardHeight);
		}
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
	// Scroll views and lists scroll when they get smaller and do not scroll back, so a popup with one decides on the way
	bool CanDecideToSlideBeforeTheKeyboardShows() => !isSliding
		&& keyboardHeight is 0
		&& settledKeyboardHeight > 0
		&& focusedField.IsTextFieldFocused()
		&& DoesPopupHaveToShrinkFor(settledKeyboardHeight)
		&& !focusedField.HasScrollingContent();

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
		var canFieldBeShown = focusedField.TryKeepVisible(KeyboardTop, availableHeight, wasPopupLaidOut, settledKeyboardHeight > 0, IsKeyboardMoving);
		wasPopupLaidOut = false;

		if (!canFieldBeShown)
		{
			StartSliding(focusedField.TryGetBottomToShow(HeightAboveOpenKeyboard, out var bottom) ? bottom : null);
		}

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
		MoveFieldBottomTo(currentBottom + slideDistance);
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

		if (isFirstMeasure && fieldBottomBeforeSliding is int bottomBeforeSliding)
		{
			AnimateFieldBottomFrom(KeyboardTop + newFieldBottom - bottomBeforeSliding);
		}
		else if (isFirstMeasure || didWindowChange || keyboardHeight is 0)
		{
			fieldBottomAnimator?.Cancel();
			fieldBottom = newFieldBottom;
		}
		else
		{
			AnimateFieldBottomFrom(fieldBottom);
		}
	}

	void AnimateFieldBottomFrom(int start)
	{
		// The popup does not move while the field is above the keyboard, so that part of the way would delay the animation or end it early.
		// The end stays exact while the keyboard moves, because its top can still pass the field
		animatedFieldBottomStart = Math.Max(start, KeyboardTop);
		animatedFieldBottomEnd = IsKeyboardMoving ? targetFieldBottom : Math.Max(targetFieldBottom, KeyboardTop);
		fieldBottom = animatedFieldBottomStart;

		fieldBottomAnimator ??= CreateFieldBottomAnimator();
		fieldBottomAnimator?.Cancel();
		fieldBottomAnimator?.Start();
	}

	// Not an animation of .NET MAUI: with "Remove animations" on, those never end below API 26
	ValueAnimator? CreateFieldBottomAnimator()
	{
		var animator = ValueAnimator.OfFloat(0, 1);
		animator?.SetDuration(fieldAnimationMilliseconds);
		animator?.SetInterpolator(new DecelerateInterpolator());
		animator?.AddUpdateListener(this);
		return animator;
	}

	void SlideAboveKeyboard()
	{
		var newSlideDistance = keyboardHeight is 0 ? 0 : Math.Max(0, fieldBottom - KeyboardTop);
		if (newSlideDistance == slideDistance)
		{
			return;
		}

		slideDistance = newSlideDistance;
		popupPageLayout.PopupBorder.TranslationY = -popupPageLayoutView.Context.FromPixels(slideDistance);
	}
}
