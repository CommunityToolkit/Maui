using System.ComponentModel;
using Android.App;
using Android.Views;
using Android.Widget;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.Logging;
using ImageButton = Android.Widget.ImageButton;
using Rect = Android.Graphics.Rect;
using Resource = Microsoft.Maui.Controls.Resource;

namespace CommunityToolkit.Maui.Core.Views;

public partial class MauiMediaElement
{
	const string pictureInPictureButtonDescription = "Picture-in-picture";

	MediaElement? mediaElement;
	ILogger? pictureInPictureLogger;
	ImageButton? pictureInPictureButton;
	PictureInPictureCoordinator? pictureInPictureCoordinator;

	MediaElementScreenState screenStateBeforePictureInPicture = MediaElementScreenState.Default;

	// From the press of the button, or the user leaving the app, until Android reports that picture-in-picture started
	bool isPictureInPictureStarting;

	bool areControlsHiddenForPictureInPicture;
	bool wasControllerUsedBeforePictureInPicture;
	bool isPictureInPictureDisposed;

	// Set while the layout is over the window for a picture-in-picture that started on the page: the picture-in-picture window shows the whole
	// activity, so only the video may be in it. Full screen has the layout over the window already (fullScreenActivity).
	Activity? pictureInPictureActivity;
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

		// Android 12's automatic start gives the app no call before it begins (before Android 15), so controls that showed when the user pressed
		// Home would stay in the picture-in-picture window until they time out
		HideControlsForPictureInPicture();

		ReportScreenState(MediaElementScreenState.PictureInPicture);
		RefreshPictureInPicture();
	}

	/// <summary>
	/// Android reports that picture-in-picture ended: the user expanded it back to the app, or closed it.
	/// </summary>
	internal void OnPictureInPictureEnded(bool wasClosed)
	{
		isPictureInPictureStarting = false;

		if (isPictureInPictureDisposed || screenState is not MediaElementScreenState.PictureInPicture)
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

	void OnMediaElementPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName is nameof(MediaElement.ShouldAllowPictureInPicture)
			or nameof(MediaElement.MediaWidth)
			or nameof(MediaElement.MediaHeight)
			or nameof(MediaElement.CurrentState))
		{
			// The button and the activity's parameters are main-thread objects, and a property can be set from another thread
			if (Android.OS.Looper.MainLooper?.IsCurrentThread is true)
			{
				RefreshPictureInPicture();
			}
			else
			{
				Post(RefreshPictureInPicture);
			}
		}
	}

	// Shows the button and updates the automatic start: both need the setting, a video, a device and an activity that support picture-in-picture
	void RefreshPictureInPicture()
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

		var canAutoEnter = isPictureInPictureAvailable
			&& screenState is MediaElementScreenState.FullScreen
			&& element?.CurrentState is MediaElementState.Playing;

		// No source rect hint for the automatic start: the layout has only just moved over the window, so its bounds aren't laid out yet, and a
		// stale hint would make Android's animation start from the wrong part of the window. Without one, Android uses its own animation.
		pictureInPictureCoordinator?.UpdateAutoEnter(this, canAutoEnter, element?.MediaWidth ?? 0, element?.MediaHeight ?? 0, null);
		pictureInPictureCoordinator?.UpdatePictureInPictureAspectRatio(this, element?.MediaWidth ?? 0, element?.MediaHeight ?? 0);
	}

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
			MoveLayoutOverWindowForPictureInPicture(coordinator.Activity);
		}

		HideControlsForPictureInPicture();

		// After the move has been laid out, so that the source rect hint is where the video is when the animation starts
		playerView.Post(() => StartPictureInPictureFromTheButton(coordinator, element));
	}

	void StartPictureInPictureFromTheButton(PictureInPictureCoordinator coordinator, MediaElement element)
	{
		// The view was detached or disposed, which already put the video back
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

	void MoveLayoutOverWindowForPictureInPicture(Activity activity)
	{
		var window = CurrentPlatformContext.GetWindow(activity);

		pictureInPictureActivity = activity;
		pictureInPictureWindowRemovalWatcher = new WindowRemovalWatcher(window.DecorView, LeavePictureInPictureOfTheRemovedWindow);
		MoveLayoutOverWindow(window);
	}

	void MoveLayoutBackFromPictureInPicture()
	{
		if (pictureInPictureActivity is null)
		{
			return;
		}

		pictureInPictureActivity = null;
		pictureInPictureWindowRemovalWatcher?.Stop();
		pictureInPictureWindowRemovalWatcher = null;

		MoveLayoutBackIntoThisView();
	}

	// See LeaveFullScreenOfTheRemovedWindow: the layout must leave the decor view before the window detaches its children
	void LeavePictureInPictureOfTheRemovedWindow() => LeavePictureInPictureWithoutAndroid();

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

	// The view leaves picture-in-picture without Android telling it: its window is removed, the view detaches, or it is disposed. The window may
	// stay in picture-in-picture, but it no longer shows this video.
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
	}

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

	// The video's own frame, not the whole PlayerView: Android ignores a hint whose aspect ratio differs from the picture-in-picture window's,
	// and the PlayerView has the letterbox around the video
	Rect? GetSourceRectHint()
	{
		var videoFrame = playerView.FindViewById(Resource.Id.exo_content_frame) ?? playerView;
		var bounds = new Rect();
		return videoFrame.GetGlobalVisibleRect(bounds) ? bounds : null;
	}
}
