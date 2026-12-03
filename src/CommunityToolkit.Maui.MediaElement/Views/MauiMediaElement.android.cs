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
public class MauiMediaElement : CoordinatorLayout
{
	readonly RelativeLayout relativeLayout;
	readonly PlayerView playerView;
	readonly FullScreenWindowListener fullScreenWindowListener;

	int defaultSystemUiVisibility;
	int defaultSystemBarsBehavior = WindowInsetsControllerCompat.BehaviorDefault;
	bool isStatusBarVisible;
	bool isNavigationBarVisible;

	// The window whose decor view holds the player layout while in full screen, or null outside full screen. Leaving full screen undoes it
	// in that window: an activity that is closed is destroyed after the activity below it has resumed and become the current activity.
	global::Android.Views.Window? fullScreenWindow;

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
		this.playerView.SetBackgroundColor(global::Android.Graphics.Color.Black);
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
		fullScreenWindowListener = new FullScreenWindowListener(this);
	}

	public override void OnDetachedFromWindow()
	{
		LeaveFullScreenWithoutTheButton(isDetachingFromWindow: true);
		base.OnDetachedFromWindow();
	}

	/// <summary>
	/// Checks the visibility of the view
	/// </summary>
	/// <param name="changedView"></param>
	/// <param name="visibility"></param>
	protected override void OnVisibilityChanged(global::Android.Views.View changedView, [GeneratedEnum] ViewStates visibility)
	{
		base.OnVisibilityChanged(changedView, visibility);
		if (fullScreenWindow is not null && visibility is ViewStates.Visible)
		{
			// Full screen is applied again: leaving it must still restore the system bars of before it was entered
			SetSystemBarsVisibility(fullScreenWindow, saveSystemBarsVisibility: false);
		}
	}

	/// <summary>
	/// Releases the unmanaged resources used by the <see cref="MediaElement"/> and optionally releases the managed resources.
	/// </summary>
	/// <param name="disposing"><see langword="true"/> to release both managed and unmanaged resources; <see langword="false"/> to release only unmanaged resources.</param>
	protected override void Dispose(bool disposing)
	{
		// Only the constructor that takes a PlayerView sets playerView: a view that Android created or wrapped has no player to release
		if (disposing && playerView is not null)
		{
			try
			{
				// The handler disposes the view without detaching it first: full screen is left here, or the player layout would stay over the
				// window, and the window would call back into this disposed view when it goes.
				LeaveFullScreenWithoutTheButton(isDetachingFromWindow: false);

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

	void OnFullscreenButtonClick(object? sender, PlayerView.FullscreenButtonClickEventArgs e)
	{
		// Ensure there is a player view
		if (playerView is null)
		{
			throw new InvalidOperationException("UpdatedPlayerView cannot be null when the FullScreen button is tapped");
		}

		// `p0` is the boolean value of isFullScreen being passed into the method. 
		// This is a binding issue that will not be fixed as it is now part of shipped API.
		if (e.P0)
		{
			EnterFullScreen();
		}
		else
		{
			LeaveFullScreen(isDetachingFromWindow: false);
		}
	}

	void EnterFullScreen()
	{
		// The view is in full screen already: PlayerView.SetFullscreenButtonState reports the state that it is given
		if (fullScreenWindow is not null)
		{
			return;
		}

		var window = CurrentPlatformContext.CurrentWindow;
		fullScreenWindow = window;
		RemoveView(relativeLayout);
		(window.DecorView as ViewGroup)?.AddView(relativeLayout);
		window.DecorView.ViewTreeObserver?.AddOnWindowAttachListener(fullScreenWindowListener);
		SetSystemBarsVisibility(window, saveSystemBarsVisibility: true);
	}

	void LeaveFullScreen(bool isDetachingFromWindow)
	{
		// The view is out of full screen already: PlayerView.SetFullscreenButtonState reports the state that it is given
		if (fullScreenWindow is not { } window)
		{
			return;
		}

		fullScreenWindow = null;
		window.DecorView.ViewTreeObserver?.RemoveOnWindowAttachListener(fullScreenWindowListener);
		(relativeLayout.Parent as ViewGroup)?.RemoveView(relativeLayout);
		if (isDetachingFromWindow)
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

		SetSystemBarsVisibility(window, saveSystemBarsVisibility: false);
	}

	// Full screen is left without the full-screen button: the button must leave its full-screen state too, or its next tap asks to
	// leave a full screen that the view is no longer in. Media3 reports the new state to the click listener, which ignores it.
	void LeaveFullScreenWithoutTheButton(bool isDetachingFromWindow)
	{
		if (fullScreenWindow is null)
		{
			return;
		}

		LeaveFullScreen(isDetachingFromWindow);
		playerView.SetFullscreenButtonState(false);
	}

	void SetSystemBarsVisibility(global::Android.Views.Window window, bool saveSystemBarsVisibility)
	{
		var windowInsetsControllerCompat = WindowCompat.GetInsetsController(window, window.DecorView);

		var barTypes = WindowInsetsCompat.Type.StatusBars()
			| WindowInsetsCompat.Type.SystemBars()
			| WindowInsetsCompat.Type.NavigationBars();

		if (fullScreenWindow is not null)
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

		public static global::Android.Views.Window CurrentWindow
		{
			get
			{
				if (CurrentActivity.Window is null)
				{
					throw new InvalidOperationException("Window cannot be null");
				}

				return CurrentActivity.Window;
			}
		}
	}

	// The window tells its view tree observer that it is going before it detaches its view tree, so full screen is left while the decor view
	// can still give up the player layout. Once the decor view walks its children to detach them, removing one of them breaks that walk.
	sealed class FullScreenWindowListener(MauiMediaElement mediaElement) : Java.Lang.Object, ViewTreeObserver.IOnWindowAttachListener
	{
		public void OnWindowAttached()
		{
		}

		public void OnWindowDetached() => mediaElement.LeaveFullScreenWithoutTheButton(isDetachingFromWindow: false);
	}
}