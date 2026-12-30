using System.Diagnostics.CodeAnalysis;
using Android.App;
using Android.Content;
using Android.Runtime;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.CoordinatorLayout.Widget;
using AndroidX.Core.View;
using AndroidX.Media3.UI;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// The user-interface element that represents the <see cref="MediaElement"/> on Android.
/// </summary>
public partial class MauiMediaElement : CoordinatorLayout
{
	readonly RelativeLayout relativeLayout;
	readonly PlayerView playerView;
	readonly WeakEventManager fullScreenEventManager = new();

	int defaultSystemUiVisibility;
	int defaultSystemBarsBehavior = WindowInsetsControllerCompat.BehaviorDefault;
	bool isStatusBarVisible;
	bool isNavigationBarVisible;
	bool hasBackground;
	bool isDetachingFromWindow;
	bool shouldHideSystemBarsOnWindowFocus;
	MediaElementScreenState screenState = MediaElementScreenState.Default;

	// Full screen is left in the window of the activity it was entered in, never in Platform.CurrentActivity's: when that activity finishes,
	// Android resumes the activity below it, which becomes the current activity, before it destroys the finishing one and detaches this view.
	// https://github.com/CommunityToolkit/Maui/issues/3471
	Activity? fullScreenActivity;

	// Watches the window of fullScreenActivity while the view is in full screen, to tell its removal from the other ways the view detaches
	WindowRemovalWatcher? fullScreenWindowRemovalWatcher;

#pragma warning disable CS8618 // Non-nullable field is uninitialized. Consider declaring as nullable.
#pragma warning disable IDE0060 // Remove unused parameter
	public MauiMediaElement(nint javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
	{
		// Fixes no constructor found exception: https://github.com/CommunityToolkit/Maui/issues/3114
	}

	public MauiMediaElement(Context? context) : base(context)
	{
		// Fixes no constructor found exception: https://github.com/CommunityToolkit/Maui/issues/3114
	}

	public MauiMediaElement(Context? context, IAttributeSet? attrs) : base(context, attrs)
	{
		// Fixes no constructor found exception: https://github.com/CommunityToolkit/Maui/issues/3114
	}

	public MauiMediaElement(Context? context, IAttributeSet? attrs, int defStyleAttr) : base(context, attrs, defStyleAttr)
	{
		// Fixes no constructor found exception: https://github.com/CommunityToolkit/Maui/pull/1692#issuecomment-1955099758
	}
#pragma warning restore CS8618 // Non-nullable field is uninitialized. Consider declaring as nullable.
#pragma warning restore IDE0060 // Remove unused parameter

	/// <summary>
	/// Initializes a new instance of the <see cref="MauiMediaElement"/> class.
	/// </summary>
	/// <param name="context">The application's <see cref="Context"/>.</param>
	/// <param name="playerView">The <see cref="PlayerView"/> that acts as the platform media player.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> or <paramref name="playerView"/> is <see langword="null"/>.</exception>
	// Keeps MediaElement's constructor when an app inflates it from XAML loaded at run time, where no code names it: https://github.com/CommunityToolkit/Maui/issues/3114
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(MediaElement))]
	public MauiMediaElement(Context context, PlayerView playerView) : base(context ?? throw new ArgumentNullException(nameof(context)))
	{
		ArgumentNullException.ThrowIfNull(playerView);

		this.playerView = playerView;
		SetPlayerBackground(isTransparent: false);
		playerView.FullscreenButtonClick += OnFullscreenButtonClick;
		var layout = new RelativeLayout.LayoutParams(LayoutParams.WrapContent, LayoutParams.WrapContent);
		layout.AddRule(LayoutRules.CenterInParent);
		layout.AddRule(LayoutRules.CenterVertical);
		layout.AddRule(LayoutRules.CenterHorizontal);
		relativeLayout = new RelativeLayout(Platform.AppContext)
		{
			LayoutParameters = layout,
		};
		relativeLayout.AddView(playerView);

		AddView(relativeLayout);

		AddPictureInPictureButton();
		WatchVideoFrameLayout();
	}

	/// <summary>
	/// Occurs when the view entered or left full screen or picture-in-picture.
	/// </summary>
	internal event EventHandler<FullScreenStateChangedEventArgs> FullScreenStateChanged
	{
		add => fullScreenEventManager.AddEventHandler(value);
		remove => fullScreenEventManager.RemoveEventHandler(value);
	}

	public override void OnDetachedFromWindow()
	{
		if (ShouldStayInPictureInPictureWhenDetached())
		{
			base.OnDetachedFromWindow();
			return;
		}

		if (fullScreenActivity is not null)
		{
			isDetachingFromWindow = true;
			try
			{
				OnFullscreenButtonClick(this, new PlayerView.FullscreenButtonClickEventArgs(false));
			}
			finally
			{
				isDetachingFromWindow = false;
			}

			// Full screen was left without the full-screen button: the button must leave its full-screen state too, or its next tap asks to
			// leave a full screen that the view is no longer in. Media3 reports the new state to the click listener, which ignores it.
			playerView.SetFullscreenButtonState(false);
		}

		LeavePictureInPictureOnDetach();
		base.OnDetachedFromWindow();
	}

	/// <inheritdoc/>
	public override void OnAttachedToWindow()
	{
		base.OnAttachedToWindow();
		RefreshPictureInPicture();
	}

	/// <inheritdoc/>
	public override void OnWindowFocusChanged(bool hasWindowFocus)
	{
		base.OnWindowFocusChanged(hasWindowFocus);

		if (hasWindowFocus)
		{
			// Posted, because it can take the video out of the decor view: Android crashes while it still tells the decor view's children about the focus
			Post(() =>
			{
				pictureInPictureCoordinator?.ConfirmExpansion();
				HideSystemBarsAfterPictureInPicture();
			});
		}
	}

	/// <summary>
	/// Checks the visibility of the view
	/// </summary>
	/// <param name="changedView"></param>
	/// <param name="visibility"></param>
	protected override void OnVisibilityChanged(global::Android.Views.View changedView, [GeneratedEnum] ViewStates visibility)
	{
		base.OnVisibilityChanged(changedView, visibility);
		if (fullScreenActivity is not null && visibility is ViewStates.Visible)
		{
			// Full screen is applied again: leaving it must still restore the system bars of before it was entered
			SetSystemBarsVisibility(CurrentPlatformContext.GetWindow(fullScreenActivity), saveSystemBarsVisibility: false);
		}
	}

	/// <summary>
	/// Releases the unmanaged resources used by the <see cref="MediaElement"/> and optionally releases the managed resources.
	/// </summary>
	/// <param name="disposing"><see langword="true"/> to release both managed and unmanaged resources; <see langword="false"/> to release only unmanaged resources.</param>
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			// A view that is disposed in full screen (its handler disconnected) leaves it now: a later detach of the view never reaches this
			// disposed instance, and the player layout would stay in front of the activity, with the system bars hidden.
			if (fullScreenActivity is not null)
			{
				LeaveFullScreen(fullScreenActivity);
			}

			fullScreenWindowRemovalWatcher?.Stop();
			fullScreenWindowRemovalWatcher = null;

			DisposePictureInPicture();
		}

		// Only the constructor that takes a PlayerView sets playerView: a view that Android created or wrapped has no player to release
		if (disposing && playerView is not null)
		{
			try
			{
				if (playerView.Player is not null)
				{
					playerView.Player.PlayWhenReady = false;
				}
				// https://github.com/google/ExoPlayer/issues/1855#issuecomment-251041500
				playerView.Player?.Release();
				playerView.Player?.Dispose();
				playerView.Dispose();
			}
			catch (ObjectDisposedException)
			{
				// playerView already disposed
			}
		}

		base.Dispose(disposing);
	}

	// Only after picture-in-picture: at any other return of the focus, bars that the app or the user has shown in full screen stay
	void HideSystemBarsAfterPictureInPicture()
	{
		if (shouldHideSystemBarsOnWindowFocus && fullScreenActivity is Activity activity)
		{
			shouldHideSystemBarsOnWindowFocus = false;
			SetSystemBarsVisibility(CurrentPlatformContext.GetWindow(activity), saveSystemBarsVisibility: false);
		}
	}

	internal void UpdatePlayerBackground(bool hasBackground)
	{
		this.hasBackground = hasBackground;

		if (relativeLayout.Parent == this)
		{
			SetPlayerBackground(hasBackground);
		}
	}

	void OnFullscreenButtonClick(object? sender, PlayerView.FullscreenButtonClickEventArgs e)
	{
		// Ensure there is a player view
		if (playerView is null)
		{
			throw new InvalidOperationException("UpdatedPlayerView cannot be null when the FullScreen button is tapped");
		}

		// `p0` is the boolean value of isFullScreen being passed into the method.
		// This is a binding issue that will not be fixed as it is now part of shipped API.
		// When the view is in the asked state already, nothing happens: PlayerView.SetFullscreenButtonState reports the state that
		// OnDetachedFromWindow gives the button.
		switch (e.P0, fullScreenActivity)
		{
			case (true, null):
				EnterFullScreen(CurrentPlatformContext.CurrentActivity);
				break;

			case (false, Activity activity):
				LeaveFullScreen(activity);
				break;
		}
	}

	void EnterFullScreen(Activity activity)
	{
		var window = CurrentPlatformContext.GetWindow(activity);

		fullScreenActivity = activity;
		fullScreenWindowRemovalWatcher = new WindowRemovalWatcher(window.DecorView, LeaveFullScreenOfTheRemovedWindow);
		MoveLayoutOverWindow(window);
		RequestVideoFrameLayout();

		SetSystemBarsVisibility(window, saveSystemBarsVisibility: true);

		ReportScreenState(MediaElementScreenState.FullScreen);
		RefreshPictureInPicture();
	}

	void LeaveFullScreen(Activity activity)
	{
		var window = CurrentPlatformContext.GetWindow(activity);

		fullScreenActivity = null;
		fullScreenWindowRemovalWatcher?.Stop();
		fullScreenWindowRemovalWatcher = null;

		MoveLayoutBackIntoThisView();

		SetSystemBarsVisibility(window, saveSystemBarsVisibility: false);

		ReportScreenState(MediaElementScreenState.Default);
		RefreshPictureInPicture();
	}

	void MoveLayoutOverWindow(global::Android.Views.Window window)
	{
		SetPlayerBackground(isTransparent: false);
		RemoveView(relativeLayout);
		(window.DecorView as ViewGroup)?.AddView(relativeLayout);
	}

	// A transparent player view shows the background of this view. Over the window it would show the page, so it is black there.
	void SetPlayerBackground(bool isTransparent) =>
		playerView.SetBackgroundColor(isTransparent ? global::Android.Graphics.Color.Transparent : global::Android.Graphics.Color.Black);

	void MoveLayoutBackIntoThisView()
	{
		SetPlayerBackground(hasBackground);

		// The layout always leaves the decor view. The view can detach while its activity is destroyed and the decor view lives on: in OnDestroy,
		// or when Android relaunches the activity with its window preserved (a resize) and hands the decor view to the new activity. Left there,
		// the layout would be measured with the layout parameters of this view, which throws ClassCastException. A window that is removed has
		// left full screen before it detaches any view (LeaveFullScreenOfTheRemovedWindow), so the decor view is not detaching its children here.
		(relativeLayout.Parent as ViewGroup)?.RemoveView(relativeLayout);

		if (isDetachingFromWindow || !IsAttachedToWindow)
		{
			// AddView would attach the layout to the window that this view is leaving, orphaning its SurfaceView there.
			// AttachViewToParent skips the layout-params conversion and the layout request that AddView does.
			AttachViewToParent(relativeLayout, 0, GenerateLayoutParams(relativeLayout.LayoutParameters));
			RequestLayout();
		}
		else
		{
			AddView(relativeLayout);
		}
	}

	// Every way into and out of full screen (the button, a detach, a window that is removed, the view's disposal) goes through EnterFullScreen and
	// LeaveFullScreen, and every way into and out of picture-in-picture through the coordinator's listener, the window focus, a window that is
	// removed, an activity that goes away and the view's disposal
	void ReportScreenState(MediaElementScreenState newState)
	{
		if (newState == screenState)
		{
			return;
		}

		var previousState = screenState;
		screenState = newState;
		fullScreenEventManager.HandleEvent(this, new FullScreenStateChangedEventArgs(previousState, newState), nameof(FullScreenStateChanged));
	}

	// While the window is torn down, the decor view detaches its children in a loop over the count it read before: a child removed during that
	// loop leaves a null that the loop then dereferences, and a child also attached to this view is detached twice. Android tells the window
	// listeners before that loop, and the view leaves full screen then, when the decor view can still give up the layout. A later window
	// listener that disconnects the handler, which disposes this view, then finds the view out of full screen.
	void LeaveFullScreenOfTheRemovedWindow()
	{
		if (fullScreenActivity is Activity activity)
		{
			LeaveFullScreen(activity);

			// Full screen was left without the full-screen button, as in OnDetachedFromWindow
			playerView.SetFullscreenButtonState(false);
		}
	}

	void SetSystemBarsVisibility(global::Android.Views.Window window, bool saveSystemBarsVisibility)
	{
		var windowInsetsControllerCompat = WindowCompat.GetInsetsController(window, window.DecorView);

		var barTypes = WindowInsetsCompat.Type.StatusBars()
			| WindowInsetsCompat.Type.SystemBars()
			| WindowInsetsCompat.Type.NavigationBars();

		if (fullScreenActivity is not null)
		{
			WindowCompat.SetDecorFitsSystemWindows(window, false);
			if (OperatingSystem.IsAndroidVersionAtLeast(30))
			{
				var windowInsets = window.DecorView.RootWindowInsets;
				if (windowInsets is not null)
				{
					// Each bar is saved on its own: an app can hide one of them alone
					var isStatusBarVisibleNow = windowInsets.IsVisible(WindowInsetsCompat.Type.StatusBars());
					var isNavigationBarVisibleNow = windowInsets.IsVisible(WindowInsetsCompat.Type.NavigationBars());
					if (saveSystemBarsVisibility)
					{
						isStatusBarVisible = isStatusBarVisibleNow;
						isNavigationBarVisible = isNavigationBarVisibleNow;
					}

					if (isStatusBarVisibleNow || isNavigationBarVisibleNow)
					{
						window.InsetsController?.Hide(WindowInsets.Type.SystemBars());
					}
				}
			}
			else
			{
				if (saveSystemBarsVisibility)
				{
					defaultSystemUiVisibility = (int)window.DecorView.SystemUiFlags;
				}

				window.DecorView.SystemUiFlags = window.DecorView.SystemUiFlags
					| SystemUiFlags.LayoutStable
					| SystemUiFlags.LayoutHideNavigation
					| SystemUiFlags.LayoutFullscreen
					| SystemUiFlags.HideNavigation
					| SystemUiFlags.Fullscreen
					| SystemUiFlags.Immersive;
			}

			if (windowInsetsControllerCompat is not null)
			{
				if (saveSystemBarsVisibility)
				{
					defaultSystemBarsBehavior = windowInsetsControllerCompat.SystemBarsBehavior;
				}

				windowInsetsControllerCompat.Hide(barTypes);
				windowInsetsControllerCompat.SystemBarsBehavior = WindowInsetsControllerCompat.BehaviorShowTransientBarsBySwipe;
			}

		}
		else
		{
			// The behavior is restored first: before Android 11 it is applied through the system UI flags, which are then restored exactly.
			if (windowInsetsControllerCompat is not null)
			{
				windowInsetsControllerCompat.SystemBarsBehavior = defaultSystemBarsBehavior;
			}

			if (OperatingSystem.IsAndroidVersionAtLeast(30))
			{
				if (isStatusBarVisible || isNavigationBarVisible)
				{
					var hiddenBars = (isStatusBarVisible ? 0 : WindowInsets.Type.StatusBars()) | (isNavigationBarVisible ? 0 : WindowInsets.Type.NavigationBars());
					window.InsetsController?.Show(WindowInsets.Type.SystemBars() & ~hiddenBars);
				}
			}
			else
			{
				window.DecorView.SystemUiFlags = (SystemUiFlags)defaultSystemUiVisibility;
			}

			WindowCompat.SetDecorFitsSystemWindows(window, true);
		}
	}

	readonly record struct CurrentPlatformContext
	{
		public static Activity CurrentActivity
		{
			get
			{
				if (Platform.CurrentActivity is null)
				{
					throw new InvalidOperationException("CurrentActivity cannot be null");
				}

				return Platform.CurrentActivity;
			}
		}

		public static global::Android.Views.Window GetWindow(Activity activity) =>
			activity.Window ?? throw new InvalidOperationException("Window cannot be null");
	}

	// Android tears a window down (ViewRootImpl.dispatchDetachedFromWindow) by telling its OnWindowAttachListeners that the window detaches, and
	// only then detaching the views of the window. A view that is merely removed from the window, or a decor view that Android preserves for the
	// relaunched activity, raises no such notification.
	sealed class WindowRemovalWatcher : Java.Lang.Object, ViewTreeObserver.IOnWindowAttachListener
	{
		readonly global::Android.Views.View decorView;
		readonly Action handleWindowRemoval;
		readonly ViewTreeObserver? viewTreeObserver;
		bool isStopped;

		public WindowRemovalWatcher(global::Android.Views.View decorView, Action handleWindowRemoval)
		{
			this.decorView = decorView;
			this.handleWindowRemoval = handleWindowRemoval;
			viewTreeObserver = decorView.ViewTreeObserver;
			if (viewTreeObserver?.IsAlive is true)
			{
				viewTreeObserver.AddOnWindowAttachListener(this);
			}
		}

		public void OnWindowAttached()
		{
		}

		public void OnWindowDetached()
		{
			if (!isStopped)
			{
				handleWindowRemoval();
			}
		}

		// A decor view that is not attached to its window yet (full screen entered in OnCreate) hands out a floating observer: when the decor view
		// attaches, Android moves the listeners to the observer of the window and kills the floating one. The listener is removed from both.
		// Android still calls it when the window is being removed and an earlier window listener stopped it (it disposed the view, which leaves
		// full screen): Android tells the listeners of a snapshot taken before. The stopped watcher then does nothing. It is not disposed, which
		// would end the app: a disposed instance cannot be created again from Java. It is collected once Java no longer references it.
		public void Stop()
		{
			isStopped = true;
			RemoveListener(viewTreeObserver);
			RemoveListener(decorView.ViewTreeObserver);
		}

		void RemoveListener(ViewTreeObserver? observer)
		{
			if (observer?.IsAlive is true)
			{
				observer.RemoveOnWindowAttachListener(this);
			}
		}
	}
}