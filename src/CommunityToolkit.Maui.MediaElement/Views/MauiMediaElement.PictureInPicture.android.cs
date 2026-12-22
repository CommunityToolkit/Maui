using System.ComponentModel;
using Android.App;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.Media3.UI;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.Logging;
using ImageButton = Android.Widget.ImageButton;
using Rect = Android.Graphics.Rect;
using Resource = Microsoft.Maui.Controls.Resource;

namespace CommunityToolkit.Maui.Core.Views;

public partial class MauiMediaElement
{
	MediaElement? mediaElement;
	ILogger? pictureInPictureLogger;
	ImageButton? pictureInPictureButton;
	PictureInPictureCoordinator? pictureInPictureCoordinator;

	// The video's own frame, not the whole PlayerView, which has the letterbox around the video
	global::Android.Views.View? videoFrame;

	MediaElementScreenState screenStateBeforePictureInPicture = MediaElementScreenState.Default;

	// From the press of the button, or the user leaving the app, until Android reports that picture-in-picture started
	bool isPictureInPictureStarting;

	bool areControlsHiddenForPictureInPicture;
	bool wasControllerUsedBeforePictureInPicture;
	bool isPictureInPictureDisposed;

	// Set while the layout is over the window for a picture-in-picture that started on the page: the picture-in-picture window shows the whole
	// activity, so only the video may be in it. Full screen has the layout over the window already (fullScreenActivity).
	WindowRemovalWatcher? pictureInPictureWindowRemovalWatcher;

	/// <summary>
	/// Gives the view the media element whose picture-in-picture setting, video size and playback decide whether it offers picture-in-picture.
	/// </summary>
	internal void ConnectMediaElement(MediaElement element, ILogger logger)
	{
		DisconnectMediaElement();

		mediaElement = element;
		pictureInPictureLogger = logger;
		element.PropertyChanged += OnMediaElementPropertyChanged;
		RefreshPictureInPicture();
	}

	internal void DisconnectMediaElement()
	{
		if (mediaElement is not null)
		{
			mediaElement.PropertyChanged -= OnMediaElementPropertyChanged;
			mediaElement = null;
		}

		RefreshPictureInPicture();
	}

	/// <summary>
	/// Android reports that picture-in-picture started: after the button, after the user left the app, or after Android 12's automatic start.
	/// </summary>
	internal void OnPictureInPictureStarted()
	{
		if (isPictureInPictureDisposed || screenState is MediaElementScreenState.PictureInPicture)
		{
			return;
		}

		if (!isPictureInPictureStarting)
		{
			screenStateBeforePictureInPicture = screenState;
		}

		isPictureInPictureStarting = false;

		// The pause of the activity hid the controls already, but the player would show them again in the small window when it pauses or ends
		HideControlsForPictureInPicture();

		ReportScreenState(MediaElementScreenState.PictureInPicture);
		RefreshPictureInPicture();
	}

	/// <summary>
	/// Android reports that picture-in-picture ended: the user expanded it back to the app, or closed it.
	/// </summary>
	internal void OnPictureInPictureEnded(bool wasClosed)
	{
		// When the user comes back to the app before the start animation has ended, Android 8.1 to 10 report only the end, never the start
		var wasPictureInPictureStarting = isPictureInPictureStarting;
		isPictureInPictureStarting = false;

		if (isPictureInPictureDisposed || (screenState is not MediaElementScreenState.PictureInPicture && !wasPictureInPictureStarting))
		{
			return;
		}

		RestoreControlsAfterPictureInPicture();

		if (wasClosed)
		{
			// Android's guide pauses when the user closes the window; the video then waits on the page, also when it started from full screen
			playerView.Player?.Pause();

			if (fullScreenActivity is Activity activity)
			{
				LeaveFullScreen(activity);
				playerView.SetFullscreenButtonState(false);
			}
			else
			{
				MoveLayoutBackFromPictureInPicture();
				ReportScreenState(MediaElementScreenState.Default);
			}
		}
		else if (screenStateBeforePictureInPicture is MediaElementScreenState.FullScreen && fullScreenActivity is Activity activity)
		{
			// The picture-in-picture window can bring the system bars back: full screen hides them again, and still restores them when it's left
			SetSystemBarsVisibility(CurrentPlatformContext.GetWindow(activity), saveSystemBarsVisibility: false);
			RequestVideoFrameLayout();
			ReportScreenState(MediaElementScreenState.FullScreen);
		}
		else
		{
			MoveLayoutBackFromPictureInPicture();
			ReportScreenState(MediaElementScreenState.Default);
		}

		RefreshPictureInPicture();
	}

	/// <summary>
	/// Enters picture-in-picture while the user leaves the app, before Android 12. Android 12 and later start it on their own (auto-enter).
	/// </summary>
	internal void EnterPictureInPictureAutomatically()
	{
		if (isPictureInPictureDisposed
			|| isPictureInPictureStarting
			|| screenState is not MediaElementScreenState.FullScreen
			|| pictureInPictureCoordinator is not PictureInPictureCoordinator coordinator
			|| mediaElement is not MediaElement element)
		{
			return;
		}

		screenStateBeforePictureInPicture = MediaElementScreenState.FullScreen;
		isPictureInPictureStarting = true;
		HideControlsForPictureInPicture();

		if (!coordinator.TryEnterPictureInPicture(this, element.MediaWidth, element.MediaHeight, GetSourceRectHint()))
		{
			isPictureInPictureStarting = false;
			RestoreControlsAfterPictureInPicture();
		}
	}

	void AddPictureInPictureButton()
	{
		if (Context is null
			|| playerView.FindViewById<ViewGroup>(Resource.Id.exo_basic_controls) is not ViewGroup basicControls
			|| playerView.FindViewById<ImageButton>(Resource.Id.exo_fullscreen) is not ImageButton fullScreenButton)
		{
			return;
		}

		var pictureInPictureButtonDescription = Context.GetString(Resource.String.ctk_mediaelement_picture_in_picture);

		// Media3's layout manager moves any child of the bar into the overflow row when the controls get narrow, and back when they widen
		pictureInPictureButton = new ImageButton(Context)
		{
			ContentDescription = pictureInPictureButtonDescription,
			LayoutParameters = fullScreenButton.LayoutParameters is ViewGroup.MarginLayoutParams fullScreenButtonLayoutParameters
				? new LinearLayout.LayoutParams(fullScreenButtonLayoutParameters)
				: new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent),
			Background = fullScreenButton.Background?.GetConstantState()?.NewDrawable(),
			Visibility = ViewStates.Gone,
		};
		pictureInPictureButton.SetScaleType(fullScreenButton.GetScaleType() ?? ImageView.ScaleType.FitXy);
		pictureInPictureButton.SetPadding(fullScreenButton.PaddingLeft, fullScreenButton.PaddingTop, fullScreenButton.PaddingRight, fullScreenButton.PaddingBottom);
		pictureInPictureButton.SetImageResource(Resource.Drawable.ctk_mediaelement_picture_in_picture);
		pictureInPictureButton.TooltipText = pictureInPictureButtonDescription;
		pictureInPictureButton.Click += OnPictureInPictureButtonClick;

		basicControls.AddView(pictureInPictureButton, basicControls.IndexOfChild(fullScreenButton));
	}

	void WatchVideoFrameLayout()
	{
		videoFrame = playerView.FindViewById(Resource.Id.exo_content_frame) ?? playerView;
		videoFrame.LayoutChange += OnVideoFrameLayoutChange;
	}

	// Full screen and the end of picture-in-picture change the window before Android lays it out again. The request makes GetSourceRectHint wait
	// for that layout, and makes it reach OnVideoFrameLayoutChange even when the frame ends up with the bounds it had.
	void RequestVideoFrameLayout() => videoFrame?.RequestLayout();

	void OnVideoFrameLayoutChange(object? sender, global::Android.Views.View.LayoutChangeEventArgs e)
	{
		if (screenState is MediaElementScreenState.FullScreen)
		{
			// Posted, because the frame still counts as waiting for its layout while its listeners run
			playerView.Post(RefreshPictureInPicture);
		}
	}

	void OnMediaElementPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName is nameof(MediaElement.ShouldAllowPictureInPicture)
			or nameof(MediaElement.MediaWidth)
			or nameof(MediaElement.MediaHeight)
			or nameof(MediaElement.CurrentState))
		{
			// MediaWidth and MediaHeight change one after the other: a refresh between them would resize the picture-in-picture window to a shape
			// that the video doesn't have. A property can also be set from another thread, and the button and the params need the main thread.
			// Posted on playerView: during picture-in-picture it stays in the window, while this view can be detached, which would hold the post back.
			if (e.PropertyName is not (nameof(MediaElement.MediaWidth) or nameof(MediaElement.MediaHeight))
				&& Android.OS.Looper.MainLooper?.IsCurrentThread is true)
			{
				RefreshPictureInPicture();
			}
			else
			{
				playerView.Post(RefreshPictureInPicture);
			}
		}
	}

	internal void RefreshPictureInPicture()
	{
		if (isPictureInPictureDisposed)
		{
			return;
		}

		var element = mediaElement;
		var isPictureInPictureAvailable = element is not null
			&& element.ShouldAllowPictureInPicture
			&& element.MediaWidth > 0
			&& element.MediaHeight > 0
			&& IsAttachedToWindow
			&& TryGetPictureInPictureCoordinator(out var coordinator)
			&& coordinator.IsPictureInPictureAvailable()
			&& coordinator.IsAllowedByUser();

		pictureInPictureButton?.Visibility = isPictureInPictureAvailable ? ViewStates.Visible : ViewStates.Gone;

		var canStartFromFullScreen = isPictureInPictureAvailable
			&& screenState is MediaElementScreenState.FullScreen
			&& IsLayoutInTheWindowOfThisView();
		var isPlaying = element?.CurrentState is MediaElementState.Playing
			|| (element?.CurrentState is MediaElementState.Buffering && playerView.Player?.PlayWhenReady is true);

		// Without a source rect hint, Android covers the start of the automatic picture-in-picture with a card, from Android 14 with the app's icon
		var sourceRectHint = canStartFromFullScreen && isPlaying ? GetSourceRectHint() : null;
		pictureInPictureCoordinator?.UpdateAutoEnter(this, canStartFromFullScreen, isPlaying, element?.MediaWidth ?? 0, element?.MediaHeight ?? 0, sourceRectHint);
		pictureInPictureCoordinator?.UpdatePictureInPictureAspectRatio(this, element?.MediaWidth ?? 0, element?.MediaHeight ?? 0);
	}

	// Full screen covers the activity's window. From a modal page or a Popup, which have a window in front of it, the picture-in-picture window
	// would show that page instead of the video: https://github.com/CommunityToolkit/Maui/issues/3178
	bool IsLayoutInTheWindowOfThisView() => relativeLayout.RootView?.Equals(RootView) is true;

	bool TryGetPictureInPictureCoordinator([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out PictureInPictureCoordinator? coordinator)
	{
		if (pictureInPictureCoordinator is null && pictureInPictureLogger is ILogger logger
			&& PictureInPictureCoordinator.TryGetOrCreate(Context, logger, out var createdCoordinator))
		{
			pictureInPictureCoordinator = createdCoordinator;
		}

		coordinator = pictureInPictureCoordinator;
		return coordinator is not null;
	}

	void OnPictureInPictureButtonClick(object? sender, EventArgs e)
	{
		if (isPictureInPictureStarting
			|| screenState is MediaElementScreenState.PictureInPicture
			|| mediaElement is not MediaElement element
			|| pictureInPictureCoordinator is not PictureInPictureCoordinator coordinator)
		{
			return;
		}

		// The user may have turned picture-in-picture off in Settings since the button showed: Android would refuse it after the video had
		// already moved over the window
		if (!coordinator.IsAllowedByUser())
		{
			RefreshPictureInPicture();
			return;
		}

		screenStateBeforePictureInPicture = screenState;
		isPictureInPictureStarting = true;

		// Picture-in-picture shrinks the whole activity into its window, so the video first covers the window, as in full screen
		if (fullScreenActivity is null)
		{
			MoveLayoutOverWindowForPictureInPicture();
		}

		HideControlsForPictureInPicture();

		// After the move has been laid out, so that the source rect hint is where the video is when the animation starts
		playerView.Post(() => StartPictureInPictureFromTheButton(coordinator, element));
	}

	void StartPictureInPictureFromTheButton(PictureInPictureCoordinator coordinator, MediaElement element)
	{
		// The view was disposed, or its activity went away, which already put the video back
		if (!isPictureInPictureStarting || isPictureInPictureDisposed)
		{
			return;
		}

		if (!coordinator.TryEnterPictureInPicture(this, element.MediaWidth, element.MediaHeight, GetSourceRectHint()))
		{
			isPictureInPictureStarting = false;
			MoveLayoutBackFromPictureInPicture();
			RestoreControlsAfterPictureInPicture();
		}
	}

	// Over the window that shows this view, not always the activity's: a modal page or a Popup has its own window in front of the activity's,
	// which would cover the video
	void MoveLayoutOverWindowForPictureInPicture()
	{
		var windowRootView = RootView as ViewGroup ?? throw new InvalidOperationException("The view must be attached to a window to enter picture-in-picture");

		pictureInPictureWindowRemovalWatcher = new WindowRemovalWatcher(windowRootView, LeavePictureInPictureOfTheRemovedWindow);
		RemoveView(relativeLayout);
		windowRootView.AddView(relativeLayout);
	}

	void MoveLayoutBackFromPictureInPicture()
	{
		if (pictureInPictureWindowRemovalWatcher is null)
		{
			return;
		}

		pictureInPictureWindowRemovalWatcher.Stop();
		pictureInPictureWindowRemovalWatcher = null;

		MoveLayoutBackIntoThisView();
	}

	// See LeaveFullScreenOfTheRemovedWindow: the layout must leave the decor view before the window detaches its children
	void LeavePictureInPictureOfTheRemovedWindow() => LeavePictureInPictureWithoutAndroid();

	// The picture-in-picture window shows the video over the window of this view, not in it. Android lays the whole activity out at the size of
	// that small window, so a CollectionView drops the rows that no longer fit: such a detach runs inside the decor view's own layout loop, and
	// taking the video out of the decor view there crashes the app. An activity that goes away can hand its decor view to the next one, so the
	// video still leaves it then.
	bool ShouldStayInPictureInPictureWhenDetached() =>
		(isPictureInPictureStarting || screenState is MediaElementScreenState.PictureInPicture)
		&& pictureInPictureCoordinator?.Activity is Activity { IsFinishing: false, IsDestroyed: false, IsChangingConfigurations: false };

	void LeavePictureInPictureOnDetach()
	{
		isDetachingFromWindow = true;
		try
		{
			LeavePictureInPictureWithoutAndroid();
		}
		finally
		{
			isDetachingFromWindow = false;
		}

		pictureInPictureCoordinator?.Remove(this);
	}

	// The view leaves picture-in-picture without Android telling it: its window is removed, its activity goes away, or it is disposed. The window
	// may stay in picture-in-picture, but it no longer shows this video.
	void LeavePictureInPictureWithoutAndroid()
	{
		isPictureInPictureStarting = false;
		MoveLayoutBackFromPictureInPicture();
		RestoreControlsAfterPictureInPicture();

		if (screenState is MediaElementScreenState.PictureInPicture)
		{
			ReportScreenState(MediaElementScreenState.Default);
		}
	}

	void DisposePictureInPicture()
	{
		DisconnectMediaElement();
		LeavePictureInPictureWithoutAndroid();

		pictureInPictureCoordinator?.Remove(this);
		pictureInPictureCoordinator = null;
		isPictureInPictureDisposed = true;

		if (pictureInPictureButton is not null)
		{
			pictureInPictureButton.Click -= OnPictureInPictureButtonClick;
		}

		videoFrame?.LayoutChange -= OnVideoFrameLayoutChange;
	}

	// PlayerView.HideController fades the controls out, which takes longer than Android 12L needs to shrink the window: they would show in it
	internal void HideControlsImmediately() => playerView.FindViewById<PlayerControlView>(Resource.Id.exo_controller)?.HideImmediately();

	void HideControlsForPictureInPicture()
	{
		if (areControlsHiddenForPictureInPicture)
		{
			return;
		}

		areControlsHiddenForPictureInPicture = true;
		wasControllerUsedBeforePictureInPicture = playerView.UseController;
		playerView.HideController();
		playerView.UseController = false;
	}

	void RestoreControlsAfterPictureInPicture()
	{
		if (!areControlsHiddenForPictureInPicture)
		{
			return;
		}

		areControlsHiddenForPictureInPicture = false;

		// The app can change ShouldShowPlaybackControls during picture-in-picture: its value wins over the one saved before
		playerView.UseController = mediaElement?.ShouldShowPlaybackControls ?? wasControllerUsedBeforePictureInPicture;
	}

	// None while the frame waits for its layout: it still has the bounds of the page or of the small window, and Android's animation would start
	// from a place where the video isn't
	Rect? GetSourceRectHint()
	{
		var bounds = new Rect();
		if (videoFrame is not { IsLayoutRequested: false }
			|| !videoFrame.GetGlobalVisibleRect(bounds)
			|| mediaElement is not MediaElement element
			|| PictureInPictureCoordinator.CreateAspectRatio(element.MediaWidth, element.MediaHeight) is not Rational aspectRatio)
		{
			return null;
		}

		// Android ignores a hint that doesn't have the shape of the small window, and Aspect AspectFill and Fill stretch the frame over the whole
		// window: the middle of the frame is then where the video starts from
		var width = Math.Min(bounds.Width(), (int)Math.Round(bounds.Height() * aspectRatio.DoubleValue()));
		var height = Math.Min(bounds.Height(), (int)Math.Round(bounds.Width() / aspectRatio.DoubleValue()));
		bounds.Inset((bounds.Width() - width) / 2, (bounds.Height() - height) / 2);
		return bounds;
	}
}