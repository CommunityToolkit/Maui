using System.Reflection;
using Android.App;
using Android.Content;
using Android.Graphics.Drawables;
using Android.Runtime;
using Android.Util;
using Android.Views;
using AndroidX.CoordinatorLayout.Widget;
using AndroidX.Core.View;
using AndroidX.Media3.ExoPlayer;
using AndroidX.Media3.UI;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Views;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using AColor = Android.Graphics.Color;
using ARelativeLayout = Android.Widget.RelativeLayout;
using AView = Android.Views.View;
using AWindow = Android.Views.Window;
using MauiPlatform = Microsoft.Maui.ApplicationModel.Platform;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace CommunityToolkit.Maui.DeviceTests;

// The full-screen button is clicked with View.PerformClick: that is what a tap does, without needing a person.
[Category(TestCategory.MediaElementAndroid)]
[Collection(TestCollections.DisableParallelization)]
public class MauiMediaElementAndroidTests : MediaElementAndroidTestBase
{
	// The immersive flags are left out: WindowInsetsControllerCompat adds them itself for the behavior it is given.
	const SystemUiFlags legacyFullscreenFlags = SystemUiFlags.LayoutStable | SystemUiFlags.LayoutHideNavigation | SystemUiFlags.LayoutFullscreen | SystemUiFlags.HideNavigation | SystemUiFlags.Fullscreen;

	// How long a test watches the system bars to show that something did NOT change them; a change that does happen is seen well within it.
	const int systemBarsWatchTimeout = 2000;

	// Guards against a hang. Android 11 can freeze the UI thread for 4 s, twice in a row, while it waits for a graphics buffer, and an activity
	// is destroyed on that thread. Android itself waits up to 10 s for an activity to become idle before it destroys a finished one.
	const int activityDestroyTimeout = 30000;

	static readonly FieldInfo fullScreenWindowRemovalWatcherField = typeof(MauiMediaElement).GetField("fullScreenWindowRemovalWatcher", BindingFlags.Instance | BindingFlags.NonPublic)!;

	public enum FullscreenExit
	{
		Button,
		Detaching,
		Disposing
	}

	[Fact]
	public async Task ConstructorsWithAContextCreateAnEmptyView()
	{
		SetupProbeBuilder();
		var context = MauiContext.Context!;

		await InvokeOnMainThreadAsync(() =>
		{
			using var withContext = new MauiMediaElement(context);
			using var withAttributes = new MauiMediaElement(context, (IAttributeSet?)null);
			using var withDefaultStyle = new MauiMediaElement(context, (IAttributeSet?)null, 0);

			foreach (var view in new[] { withContext, withAttributes, withDefaultStyle })
			{
				Assert.NotEqual(IntPtr.Zero, view.Handle);
				Assert.Equal(0, view.ChildCount);
				Assert.Equal(context.Handle, view.Context!.Handle);
			}
		});
	}

	[Fact]
	public async Task JavaConstructorWrapsAnExistingNativeView()
	{
		SetupProbeBuilder();
		var context = MauiContext.Context!;

		await InvokeOnMainThreadAsync(() =>
		{
			var original = new MauiMediaElement(context);

			// The constructor the Android runtime calls to wrap a Java view that has no managed peer (issue 3114).
			var wrapper = new MauiMediaElement(original.Handle, JniHandleOwnership.DoNotTransfer);

			// The wrapper holds its own JNI reference: only the Java object is the same.
			Assert.NotEqual(IntPtr.Zero, wrapper.Handle);
			Assert.True(original.Equals(wrapper));
			Assert.Equal(original.GetHashCode(), wrapper.GetHashCode());
			Assert.Equal(0, wrapper.ChildCount);
		});
	}

	[Fact]
	public async Task DisposingAViewCreatedWithoutAPlayerViewDoesNotThrow()
	{
		SetupProbeBuilder();
		var context = MauiContext.Context!;

		await InvokeOnMainThreadAsync(() =>
		{
			var view = new MauiMediaElement(context);

			var exception = Record.Exception(view.Dispose);

			Assert.Null(exception);
			Assert.Equal(IntPtr.Zero, view.Handle);
		});
	}

	// The full-screen handler is only subscribed by the constructor that takes a PlayerView, so it cannot be reached through the button of a
	// view without one; its guard is reached by calling the private handler.
	[Fact]
	public async Task FullscreenClickOfAViewWithoutAPlayerViewThrowsInvalidOperation()
	{
		SetupProbeBuilder();
		var context = MauiContext.Context!;

		await InvokeOnMainThreadAsync(() =>
		{
			var view = new MauiMediaElement(context);
			var onFullscreenButtonClick = typeof(MauiMediaElement).GetMethod("OnFullscreenButtonClick", BindingFlags.Instance | BindingFlags.NonPublic)!;

			var invocation = Assert.Throws<TargetInvocationException>(() => onFullscreenButtonClick.Invoke(view, [view, new PlayerView.FullscreenButtonClickEventArgs(true)]));

			var exception = Assert.IsType<InvalidOperationException>(invocation.InnerException);
			Assert.Equal("UpdatedPlayerView cannot be null when the FullScreen button is tapped", exception.Message);
			Assert.Equal(0, view.ChildCount);
		});
	}

	[Fact]
	public async Task ConstructorAddsThePlayerViewToAWrapContentLayoutOnABlackBackground()
	{
		SetupProbeBuilder();
		var context = MauiContext.Context!;

		await InvokeOnMainThreadAsync(() =>
		{
			using var playerView = new PlayerView(context);
			using var view = new MauiMediaElement(context, playerView);

			Assert.Equal(1, view.ChildCount);
			var relativeLayout = Assert.IsType<ARelativeLayout>(view.GetChildAt(0));
			Assert.Equal(1, relativeLayout.ChildCount);
			Assert.Equal(playerView.Handle, relativeLayout.GetChildAt(0)!.Handle);
			Assert.Equal(AColor.Black, Assert.IsType<ColorDrawable>(playerView.Background).Color);

			// The view is a CoordinatorLayout: AddView replaces the RelativeLayout.LayoutParams that the constructor built (with center-in-parent
			// rules, which only a RelativeLayout parent applies) by its own LayoutParams. The rules have no visible effect: the match_parent
			// PlayerView makes the layout as large as the view.
			var layout = Assert.IsType<CoordinatorLayout.LayoutParams>(relativeLayout.LayoutParameters);
			AotSafeAssert.Equal((ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent), (layout.Width, layout.Height));
		});
	}

	[Fact]
	public async Task DisposeStopsAndReleasesThePlayerOfThePlayerView()
	{
		SetupProbeBuilder();
		var context = MauiContext.Context!;
		JavaObjectReference? playerReference = null;

		try
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var player = new ExoPlayerBuilder(context).Build()!;
				playerReference = new JavaObjectReference((Java.Lang.Object)player);
				var playerView = new PlayerView(context) { Player = player };
				var view = new MauiMediaElement(context, playerView);
				player.PlayWhenReady = true;
				Assert.False(player.IsReleased);

				view.Dispose();

				Assert.Equal(IntPtr.Zero, view.Handle);
				Assert.Equal(IntPtr.Zero, playerView.Handle);
			});

			// The managed peers of the view, the PlayerView and the player were disposed: read the player through a new peer.
			await InvokeOnMainThreadAsync(() =>
			{
				var player = playerReference!.GetPeer<IExoPlayer>();
				Assert.True(player.IsReleased);
				Assert.False(player.PlayWhenReady);
			});
		}
		finally
		{
			playerReference?.Dispose();
		}
	}

	[Fact]
	public async Task DisposeOfAViewWhoseDisposingParameterIsFalseReleasesNothing()
	{
		SetupProbeBuilder();
		var context = MauiContext.Context!;

		await InvokeOnMainThreadAsync(() =>
		{
			var player = new ExoPlayerBuilder(context).Build()!;
			var playerView = new PlayerView(context) { Player = player };
			var view = new DisposeProbeMediaElement(context, playerView);

			// What the finalizer runs: it must leave the Java objects (and the managed ones, which may be finalized already) alone.
			view.InvokeDispose(false);

			Assert.False(player.IsReleased);
			Assert.NotEqual(IntPtr.Zero, playerView.Handle);

			view.Dispose();
			Assert.Equal(IntPtr.Zero, view.Handle);
		});
	}

	[Fact]
	public async Task DisposingAViewWhosePlayerViewHasNoPlayerDoesNotThrow()
	{
		SetupProbeBuilder();
		var context = MauiContext.Context!;

		await InvokeOnMainThreadAsync(() =>
		{
			var playerView = new PlayerView(context);
			var view = new MauiMediaElement(context, playerView);
			Assert.Null(playerView.Player);

			var exception = Record.Exception(view.Dispose);

			Assert.Null(exception);
			Assert.Equal(IntPtr.Zero, playerView.Handle);
		});
	}

	// Dispose reads playerView.Player first: when the PlayerView was disposed already (its managed peer is invalid), that throws
	// ObjectDisposedException, which Dispose catches so that the view itself is still disposed.
	[Fact]
	public async Task DisposeOfAViewWhosePlayerViewWasDisposedFirstSwallowsObjectDisposed()
	{
		SetupProbeBuilder();
		var context = MauiContext.Context!;

		await InvokeOnMainThreadAsync(() =>
		{
			var player = new ExoPlayerBuilder(context).Build()!;
			try
			{
				var playerView = new PlayerView(context) { Player = player };
				var view = new MauiMediaElement(context, playerView);
				playerView.Dispose();
				Assert.Throws<ObjectDisposedException>(() => playerView.Player);

				var exception = Record.Exception(view.Dispose);

				Assert.Null(exception);
				Assert.Equal(IntPtr.Zero, view.Handle);
			}
			finally
			{
				// Dispose could not reach the player through the disposed PlayerView.
				player.Release();
			}
		});
	}

	[Fact]
	public async Task FullscreenButtonMovesThePlayerLayoutToTheDecorViewAndBack()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);

		await HostAsync(mediaElement, async _ =>
		{
			var platformView = GetMauiMediaElement(mediaElement);
			var relativeLayout = platformView.GetChildAt(0)!;
			var window = GetActivityWindow();
			var button = GetFullscreenButton(mediaElement);
			await ShowSystemBarsAsync(window);
			var flagsBefore = window.DecorView.SystemUiFlags;
			Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));

			button.PerformClick();

			Assert.Equal(window.DecorView.Handle, ParentHandle(relativeLayout));
			Assert.Equal(0, platformView.ChildCount);
			await WaitUntilSystemBarsSettleAsync(window, visible: false);
			AssertFullscreenSystemUi(window, flagsBefore);
			Assert.Equal(WindowInsetsControllerCompat.BehaviorShowTransientBarsBySwipe, WindowCompat.GetInsetsController(window, window.DecorView)!.SystemBarsBehavior);

			button.PerformClick();

			Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));
			Assert.Equal(1, platformView.ChildCount);
			await WaitUntilSystemBarsAsync(window, visible: true);
			Assert.Equal(flagsBefore & legacyFullscreenFlags, window.DecorView.SystemUiFlags & legacyFullscreenFlags);
			Assert.Equal(WindowInsetsControllerCompat.BehaviorDefault, WindowCompat.GetInsetsController(window, window.DecorView)!.SystemBarsBehavior);
		});
	}

	// Catches: the page showing through the transparent player view in full screen.
	[Fact]
	public async Task PlayerViewOfAMediaElementWithABackgroundIsBlackInFullscreen()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldShowPlaybackControls = true;
			element.BackgroundColor = Colors.Red;
		});

		await HostAsync(mediaElement, _ =>
		{
			var playerView = GetPlayerView(mediaElement);
			var button = GetFullscreenButton(mediaElement);

			// Act
			button.PerformClick();

			// Assert
			AotSafeAssert.Equal(AColor.Black, GetPlayerBackgroundColor(playerView));

			// Act
			mediaElement.BackgroundColor = Colors.Blue;

			// Assert
			AotSafeAssert.Equal(AColor.Black, GetPlayerBackgroundColor(playerView));

			// Act
			button.PerformClick();

			// Assert
			AotSafeAssert.Equal(AColor.Transparent, GetPlayerBackgroundColor(playerView));
		});
	}

	[Fact]
	public async Task FullscreenWithTheSystemBarsAlreadyHiddenStillMovesThePlayerLayout()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);

		await HostAsync(mediaElement, async _ =>
		{
			var platformView = GetMauiMediaElement(mediaElement);
			var relativeLayout = platformView.GetChildAt(0)!;
			var window = GetActivityWindow();
			var button = GetFullscreenButton(mediaElement);
			await HideSystemBarsAsync(window);
			try
			{
				button.PerformClick();

				Assert.Equal(window.DecorView.Handle, ParentHandle(relativeLayout));
				await WaitUntilSystemBarsAsync(window, visible: false);

				button.PerformClick();

				Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));
				Assert.Equal(1, platformView.ChildCount);
			}
			finally
			{
				// Later tests start with visible bars, whatever leaving full screen did with them.
				await ShowSystemBarsAsync(window);
			}
		});
	}

	[Fact]
	public async Task SystemBarsHiddenBeforeFullscreenStayHiddenAfterLeavingIt()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);

		await HostAsync(mediaElement, async _ =>
		{
			var window = GetActivityWindow();
			var button = GetFullscreenButton(mediaElement);
			await HideSystemBarsAsync(window);
			try
			{
				button.PerformClick();
				await WaitUntilSystemBarsAsync(window, visible: false);

				button.PerformClick();

				// The bars must not come back: give a wrong Show the time to take effect, then look.
				Assert.False(await Wait(() => AreSystemBarsVisible(window), timeout: 2000), "Leaving full screen showed the system bars that were hidden before.");
			}
			finally
			{
				await ShowSystemBarsAsync(window);
			}
		});
	}

	// Full screen is applied again whenever the view becomes visible (OnVisibilityChanged), also while full screen itself hides the bars.
	[Fact]
	public async Task SystemBarsVisibleBeforeFullscreenComeBackWhenFullscreenWasAppliedAgain()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);

		await HostAsync(mediaElement, async _ =>
		{
			var platformView = GetMauiMediaElement(mediaElement);
			var window = GetActivityWindow();
			var button = GetFullscreenButton(mediaElement);
			await ShowSystemBarsAsync(window);
			button.PerformClick();
			await WaitUntilSystemBarsSettleAsync(window, visible: false);

			platformView.Visibility = ViewStates.Invisible;
			platformView.Visibility = ViewStates.Visible;
			Assert.False(AreSystemBarsVisible(window));

			button.PerformClick();

			await WaitUntilSystemBarsAsync(window, visible: true);
		});
	}

	[Fact]
	public async Task SystemBarsShownAgainAfterPictureInPictureHideWhenTheWindowGetsTheFocus()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);

		await HostAsync(mediaElement, async _ =>
		{
			var platformView = GetMauiMediaElement(mediaElement);
			var window = GetActivityWindow();
			var button = GetFullscreenButton(mediaElement);
			await ShowSystemBarsAsync(window);
			button.PerformClick();
			await WaitUntilSystemBarsSettleAsync(window, visible: false);

			using var dialog = new Dialog(window.Context!);
			dialog.Show();
			try
			{
				await WaitUntilAsync(() => !platformView.HasWindowFocus, "The dialog never took the window focus.");

				// Act
				platformView.OnPictureInPictureStarted();
				platformView.OnPictureInPictureEnded(wasClosed: false);

				// What Android 8.1 does after an early return: it shows the bars again while the window has no focus yet
				if (OperatingSystem.IsAndroidVersionAtLeast(30))
				{
					WindowCompat.GetInsetsController(window, window.DecorView)!.Show(WindowInsetsCompat.Type.SystemBars());
				}
				else
				{
					window.DecorView.SystemUiFlags = SystemUiFlags.Visible;
				}
			}
			finally
			{
				dialog.Dismiss();
			}

			// Assert
			await WaitUntilAsync(() => platformView.HasWindowFocus, "The window never got the focus back.");
			await WaitUntilSystemBarsSettleAsync(window, visible: false);

			// Act
			button.PerformClick();

			// Assert
			await WaitUntilSystemBarsAsync(window, visible: true);
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SystemBarHiddenAloneBeforeFullscreenStaysHiddenAfterLeavingIt(bool isStatusBarHidden)
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);

		await HostAsync(mediaElement, async _ =>
		{
			var window = GetActivityWindow();
			var button = GetFullscreenButton(mediaElement);
			await ShowBothSystemBarsAsync(window);
			try
			{
				HideSystemBar(window, isStatusBarHidden);
				await WaitUntilAsync(() => IsStatusBarVisible(window) != isStatusBarHidden && IsNavigationBarVisible(window) == isStatusBarHidden, "The app could not hide one bar alone.", 3000);

				button.PerformClick();
				await WaitUntilSystemBarsAsync(window, visible: false);

				button.PerformClick();

				await WaitUntilAsync(() => isStatusBarHidden ? IsNavigationBarVisible(window) : IsStatusBarVisible(window), "Leaving full screen did not bring back the bar that was visible before.", 3000);
				// The hidden bar must not come back: give a wrong Show the time to take effect, then look.
				Assert.False(await Wait(() => isStatusBarHidden ? IsStatusBarVisible(window) : IsNavigationBarVisible(window), timeout: systemBarsWatchTimeout),
					$"Leaving full screen showed the {(isStatusBarHidden ? "status" : "navigation")} bar that the app had hidden before entering it.");
			}
			finally
			{
				// Later tests start with both bars visible.
				await ShowBothSystemBarsAsync(window);
			}
		});
	}

	// Before Android 11 the behavior of the system bars is part of the system UI flags (IMMERSIVE_STICKY), which leaving full screen restores exactly.
	[Fact]
	public async Task SystemBarsBehaviorOfTheAppIsRestoredAfterLeavingFullscreen()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);

		await HostAsync(mediaElement, async _ =>
		{
			var window = GetActivityWindow();
			var controller = WindowCompat.GetInsetsController(window, window.DecorView)!;
			var button = GetFullscreenButton(mediaElement);
			await ShowSystemBarsAsync(window);
			try
			{
				if (OperatingSystem.IsAndroidVersionAtLeast(30))
				{
					controller.SystemBarsBehavior = WindowInsetsControllerCompat.BehaviorShowTransientBarsBySwipe;
					controller.Hide(WindowInsetsCompat.Type.SystemBars());
				}
				else
				{
					window.DecorView.SystemUiFlags = SystemUiFlags.Fullscreen | SystemUiFlags.HideNavigation | SystemUiFlags.ImmersiveSticky;
				}

				await WaitUntilSystemBarsAsync(window, visible: false);
				SystemUiFlags? flagsBefore = OperatingSystem.IsAndroidVersionAtLeast(30) ? null : window.DecorView.SystemUiFlags;

				button.PerformClick();
				button.PerformClick();

				if (OperatingSystem.IsAndroidVersionAtLeast(30))
				{
					Assert.Equal(WindowInsetsControllerCompat.BehaviorShowTransientBarsBySwipe, controller.SystemBarsBehavior);
				}
				else
				{
					AotSafeAssert.Equal(flagsBefore, window.DecorView.SystemUiFlags);
				}
			}
			finally
			{
				// Later tests start with the default behavior and visible bars.
				controller.SystemBarsBehavior = WindowInsetsControllerCompat.BehaviorDefault;
				await ShowSystemBarsAsync(window);
			}
		});
	}

	[Fact]
	public async Task DetachingTheViewWhileInFullscreenLeavesFullscreen()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);

		await HostAsync(mediaElement, async _ =>
		{
			var platformView = GetMauiMediaElement(mediaElement);
			var relativeLayout = platformView.GetChildAt(0)!;
			var window = GetActivityWindow();
			await ShowSystemBarsAsync(window);
			var flagsBefore = window.DecorView.SystemUiFlags;
			GetFullscreenButton(mediaElement).PerformClick();
			Assert.Equal(window.DecorView.Handle, ParentHandle(relativeLayout));
			await WaitUntilSystemBarsSettleAsync(window, visible: false);

			((ViewGroup)platformView.Parent!).RemoveView(platformView);

			Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));
			await WaitUntilSystemBarsAsync(window, visible: true);
			Assert.Equal(flagsBefore & legacyFullscreenFlags, window.DecorView.SystemUiFlags & legacyFullscreenFlags);
		});
	}

	[Fact]
	public async Task DetachingTheViewWhileInFullscreenDoesNotLeaveThePlayerAttachedToTheWindow()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);

		await HostAsync(mediaElement, async _ =>
		{
			var platformView = GetMauiMediaElement(mediaElement);
			var relativeLayout = platformView.GetChildAt(0)!;
			var window = GetActivityWindow();
			await ShowSystemBarsAsync(window);
			GetFullscreenButton(mediaElement).PerformClick();
			Assert.Equal(window.DecorView.Handle, ParentHandle(relativeLayout));

			((ViewGroup)platformView.Parent!).RemoveView(platformView);

			Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));
			Assert.False(relativeLayout.IsAttachedToWindow);
		});
	}

	// Leaving full screen because the view was detached does not go through the full-screen button, so OnDetachedFromWindow also resets the
	// button's own full-screen state (PlayerView.SetFullscreenButtonState). Otherwise the next tap would report "leave full screen" to a view
	// that is not in full screen, and adding the player layout to the view that already holds it throws Java IllegalStateException ("The
	// specified child already has a parent"), which a real tap turns into a crash of the app.
	[Fact]
	public async Task FullscreenButtonEntersFullscreenAgainAfterTheViewLeftItByDetaching()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);

		await HostAsync(mediaElement, async _ =>
		{
			var platformView = GetMauiMediaElement(mediaElement);
			var relativeLayout = platformView.GetChildAt(0)!;
			var parent = (ViewGroup)platformView.Parent!;
			var window = GetActivityWindow();
			var button = GetFullscreenButton(mediaElement);
			await ShowSystemBarsAsync(window);
			button.PerformClick();
			Assert.Equal(window.DecorView.Handle, ParentHandle(relativeLayout));
			parent.RemoveView(platformView);
			parent.AddView(platformView);
			await WaitUntilAsync(() => platformView.IsAttachedToWindow, "The view never attached to the window again.");
			Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));

			var exception = Record.Exception(() => button.PerformClick());

			Assert.Null(exception);
			Assert.Equal(window.DecorView.Handle, ParentHandle(relativeLayout));
			button.PerformClick();
			Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));
		});
	}

	// Re-attaching an ancestor requests a layout only for the ancestor, so without the view's own layout request the player layout
	// would keep the frame of the full-screen layout pass.
	[Fact]
	public async Task PlayerLayoutFitsTheViewAgainAfterTheViewLeftFullscreenByDetaching()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);

		await HostAsync(mediaElement, async _ =>
		{
			var platformView = GetMauiMediaElement(mediaElement);
			var relativeLayout = platformView.GetChildAt(0)!;
			// In full screen the player layout lives in the decor view, where GetController cannot find it.
			var controller = GetController(mediaElement);
			var host = (ViewGroup)platformView.Parent!;
			var root = (ViewGroup)host.Parent!;
			var window = GetActivityWindow();
			await ShowSystemBarsAsync(window);
			GetFullscreenButton(mediaElement).PerformClick();
			await WaitUntilAsync(() => relativeLayout.Width > platformView.Width, "The player layout never got a full-screen layout pass.", 3000);
			await WaitUntilSystemBarsSettleAsync(window, visible: false);

			// A visible controller requests a layout up the chain when it attaches, which would mask the missing request.
			mediaElement.ShouldShowPlaybackControls = false;
			await WaitUntilAsync(() => controller.Visibility != ViewStates.Visible, "The controller never hid.");

			var index = root.IndexOfChild(host);
			root.RemoveView(host);
			root.AddView(host, index);
			await WaitUntilAsync(() => platformView.IsAttachedToWindow, "The view never attached to the window again.");

			await WaitUntilAsync(() => platformView.Width > 0 && relativeLayout.Width <= platformView.Width && relativeLayout.Height <= platformView.Height, "The player layout kept its full-screen frame after the view attached again.", 3000);
			await WaitUntilSystemBarsAsync(window, visible: true);
		});
	}

	[Fact]
	public async Task DetachingTheViewOutsideFullscreenLeavesTheLayoutAlone()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);

		await HostAsync(mediaElement, async _ =>
		{
			var platformView = GetMauiMediaElement(mediaElement);
			var relativeLayout = platformView.GetChildAt(0)!;
			var window = GetActivityWindow();
			await ShowSystemBarsAsync(window);

			((ViewGroup)platformView.Parent!).RemoveView(platformView);

			Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));
			Assert.Equal(1, platformView.ChildCount);
			Assert.True(AreSystemBarsVisible(window));
		});
	}

	[Fact]
	public async Task ViewCanBeDetachedAndAttachedAgainWithoutReleasingThePlayer()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);

		await HostAsync(mediaElement, async _ =>
		{
			var platformView = GetMauiMediaElement(mediaElement);
			var parent = (ViewGroup)platformView.Parent!;
			var player = GetPlayer(mediaElement);

			parent.RemoveView(platformView);
			Assert.False(platformView.IsAttachedToWindow);
			parent.AddView(platformView);
			await WaitUntilAsync(() => platformView.IsAttachedToWindow, "The view never attached to the window again.");

			Assert.False(player.IsReleased);
			Assert.Equal(1, platformView.ChildCount);
			Assert.True(GetPlayerView(mediaElement).IsAttachedToWindow);
		});
	}

	// The button reports through Java, so the handler is called directly to see the exception that entering full screen throws.
	[Fact]
	public async Task EnteringFullscreenNeedsTheCurrentActivityAndItsWindow()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);

		await HostAsync(mediaElement, async _ =>
		{
			var platformView = GetMauiMediaElement(mediaElement);
			var relativeLayout = platformView.GetChildAt(0)!;
			var window = GetActivityWindow();
			var button = GetFullscreenButton(mediaElement);
			await ShowSystemBarsAsync(window);
			var onFullscreenButtonClick = typeof(MauiMediaElement).GetMethod("OnFullscreenButtonClick", BindingFlags.Instance | BindingFlags.NonPublic)!;
			void EnterFullscreen() => onFullscreenButtonClick.Invoke(platformView, [platformView, new PlayerView.FullscreenButtonClickEventArgs(true)]);

			using (new ActivityStateOverride(null))
			{
				var invocation = Assert.Throws<TargetInvocationException>(EnterFullscreen);

				Assert.Equal("CurrentActivity cannot be null", Assert.IsType<InvalidOperationException>(invocation.InnerException).Message);
			}

			using (var activityWithoutWindow = new Activity())
			using (new ActivityStateOverride(activityWithoutWindow))
			{
				var invocation = Assert.Throws<TargetInvocationException>(EnterFullscreen);

				Assert.Equal("Window cannot be null", Assert.IsType<InvalidOperationException>(invocation.InnerException).Message);
			}

			// Nothing moved, and the view is not in full screen: the button still enters it.
			Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));
			Assert.True(AreSystemBarsVisible(window));
			button.PerformClick();
			Assert.Equal(window.DecorView.Handle, ParentHandle(relativeLayout));
			button.PerformClick();
			Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));
		});
	}

	// Full screen is left in the window it was entered in, which does not depend on what Platform.CurrentActivity is by then (issue 3471).
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task LeavingFullscreenDoesNotNeedTheCurrentActivity(bool isDetaching)
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);

		await HostAsync(mediaElement, async _ =>
		{
			var platformView = GetMauiMediaElement(mediaElement);
			var relativeLayout = platformView.GetChildAt(0)!;
			var window = GetActivityWindow();
			var button = GetFullscreenButton(mediaElement);
			await ShowSystemBarsAsync(window);
			button.PerformClick();
			Assert.Equal(window.DecorView.Handle, ParentHandle(relativeLayout));
			await WaitUntilSystemBarsSettleAsync(window, visible: false);

			using (new ActivityStateOverride(null))
			{
				var exception = Record.Exception(() =>
				{
					if (isDetaching)
					{
						((ViewGroup)platformView.Parent!).RemoveView(platformView);
					}
					else
					{
						button.PerformClick();
					}
				});

				Assert.Null(exception);
			}

			Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));
			Assert.Equal(-1, ((ViewGroup)window.DecorView).IndexOfChild(relativeLayout));
			await WaitUntilSystemBarsAsync(window, visible: true);
		});
	}

	// The issue 3471 scenario: Back finishes the activity that holds the view while it is in full screen. Android resumes the runner's activity,
	// which becomes Platform.CurrentActivity, before it destroys the finishing one, whose window then detaches the view. When the finishing
	// activity is still the current one (it was the only activity of the app), leaving full screen must not change the decor view of its
	// window while that decor view is detaching its children. A regression crashes the test app as it would crash the user's app.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task FinishingTheActivityOfAViewInFullscreenLeavesFullscreen(bool isTheFinishingActivityStillCurrent)
	{
		SetupProbeBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var runnerActivity = GetRunnerActivity();
			var hostActivity = await MediaElementHostActivity.StartAsync(runnerActivity, waitTimeout);
			using var platformView = CreateMauiMediaElementWithAPlayer(hostActivity, out var playerView);
			try
			{
				var relativeLayout = platformView.GetChildAt(0)!;
				var hostWindow = hostActivity.Window!;
				await ShowInActivityAsync(hostActivity, platformView);

				GetFullscreenButton(playerView).PerformClick();
				Assert.Equal(hostWindow.DecorView.Handle, ParentHandle(relativeLayout));

				if (isTheFinishingActivityStillCurrent)
				{
					using var currentActivity = new ActivityStateOverride(hostActivity);
					await FinishAsync(hostActivity);
				}
				else
				{
					await FinishAsync(hostActivity);
					Assert.Equal(runnerActivity, hostActivity.CurrentActivityWhenDestroyed);
				}

				await WaitUntilAsync(() => !platformView.IsAttachedToWindow && !relativeLayout.IsAttachedToWindow, "The view never detached from the window of the finished activity.");
				Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));
				Assert.Equal(1, platformView.ChildCount);
			}
			finally
			{
				await FinishAsync(hostActivity);
			}
		});
	}

	// The view can detach while its activity is destroyed and the decor view of its window lives on: in OnDestroy (here), or when Android
	// relaunches the activity with its window preserved, on a resize, and hands the decor view to the new activity. The player layout must then
	// leave the decor view: left there with the layout parameters of the view, it made the next measure of the decor view throw Java
	// ClassCastException.
	[Fact]
	public async Task DetachingWhileTheActivityIsDestroyedAndItsWindowLivesOnTakesTheLayoutOutOfTheDecorView()
	{
		SetupProbeBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var runnerActivity = GetRunnerActivity();
			var hostActivity = await MediaElementHostActivity.StartAsync(runnerActivity, waitTimeout);
			using var platformView = CreateMauiMediaElementWithAPlayer(hostActivity, out var playerView);
			try
			{
				var relativeLayout = platformView.GetChildAt(0)!;
				var decorView = (ViewGroup)hostActivity.Window!.DecorView;
				await ShowInActivityAsync(hostActivity, platformView);

				GetFullscreenButton(playerView).PerformClick();
				Assert.Equal(decorView.Handle, ParentHandle(relativeLayout));

				(bool IsDestroyed, int IndexInDecorView, Exception? MeasureException)? atDestroy = null;
				hostActivity.HandleDestroy = () =>
				{
					((ViewGroup)platformView.Parent!).RemoveView(platformView);
					var measureException = Record.Exception(() => decorView.Measure(
						AView.MeasureSpec.MakeMeasureSpec(decorView.Width, MeasureSpecMode.Exactly),
						AView.MeasureSpec.MakeMeasureSpec(decorView.Height, MeasureSpecMode.Exactly)));
					atDestroy = (hostActivity.IsDestroyed, decorView.IndexOfChild(relativeLayout), measureException);
				};

				await FinishAsync(hostActivity);

				Assert.NotNull(atDestroy);
				Assert.True(atDestroy.Value.IsDestroyed);
				Assert.Equal(-1, atDestroy.Value.IndexInDecorView);
				Assert.Null(atDestroy.Value.MeasureException);
				Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));
				Assert.Equal(1, platformView.ChildCount);
			}
			finally
			{
				await FinishAsync(hostActivity);
			}
		});
	}

	// The handler disconnects, and disposes the view, while the view is in full screen; its activity finishes later. A later detach of the view
	// never reaches the disposed instance, so the view leaves full screen when it is disposed: kept in the decor view, the player layout covered
	// the activity, with the system bars hidden, until the activity finished.
	[Fact]
	public async Task DisposingAViewInFullscreenLeavesFullscreenBeforeItsActivityFinishes()
	{
		SetupProbeBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var runnerActivity = GetRunnerActivity();
			var hostActivity = await MediaElementHostActivity.StartAsync(runnerActivity, waitTimeout);
			var platformView = CreateMauiMediaElementWithAPlayer(hostActivity, out var playerView);
			try
			{
				var relativeLayout = platformView.GetChildAt(0)!;
				var hostWindow = hostActivity.Window!;
				var decorView = (ViewGroup)hostWindow.DecorView;
				await ShowInActivityAsync(hostActivity, platformView);
				await ShowSystemBarsAsync(hostWindow);

				GetFullscreenButton(playerView).PerformClick();
				Assert.Equal(decorView.Handle, ParentHandle(relativeLayout));
				await WaitUntilSystemBarsSettleAsync(hostWindow, visible: false);

				platformView.Dispose();

				Assert.Equal(-1, decorView.IndexOfChild(relativeLayout));
				await WaitUntilSystemBarsAsync(hostWindow, visible: true);

				await FinishAsync(hostActivity);
				Assert.Equal(-1, decorView.IndexOfChild(relativeLayout));
			}
			finally
			{
				platformView.Dispose();
				await FinishAsync(hostActivity);
			}
		});
	}

	// Android tells every window listener that the window is being removed before it detaches any view. A listener of the app that Android tells
	// after the listener of the view can disconnect the handler, which disposes the view while it is in full screen. The player layout must then
	// have one parent: kept in the decor view while it was attached to the view again, it was detached by both when the window detached its views.
	[Fact]
	public async Task DisposingAViewInFullscreenWhileItsWindowIsRemovedDetachesThePlayerLayoutOnce()
	{
		SetupProbeBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var runnerActivity = GetRunnerActivity();
			var hostActivity = await MediaElementHostActivity.StartAsync(runnerActivity, waitTimeout);
			var platformView = CreateMauiMediaElementWithAPlayer(hostActivity, out var playerView);
			var relativeLayout = platformView.GetChildAt(0)!;
			var decorView = (ViewGroup)hostActivity.Window!.DecorView;
			using var attachStateCounter = new AttachStateCounter();
			using var windowRemovalListener = new WindowRemovalListener(platformView.Dispose);
			ViewTreeObserver? observer = null;
			try
			{
				await ShowInActivityAsync(hostActivity, platformView);

				GetFullscreenButton(playerView).PerformClick();
				Assert.Equal(decorView.Handle, ParentHandle(relativeLayout));

				// Added after the listener of the view, so Android tells it after the view
				observer = decorView.ViewTreeObserver!;
				observer.AddOnWindowAttachListener(windowRemovalListener);
				relativeLayout.AddOnAttachStateChangeListener(attachStateCounter);

				await FinishAsync(hostActivity);

				Assert.True(windowRemovalListener.WasTold, "The window of the finished activity was never removed.");
				Assert.False(relativeLayout.IsAttachedToWindow);
				Assert.Equal(-1, decorView.IndexOfChild(relativeLayout));

				// The layout was attached when the counting started: each attach is followed by one detach, and the last detach by none
				Assert.Equal(attachStateCounter.AttachedCount + 1, attachStateCounter.DetachedCount);
			}
			finally
			{
				if (observer?.IsAlive is true)
				{
					observer.RemoveOnWindowAttachListener(windowRemovalListener);
				}

				relativeLayout.RemoveOnAttachStateChangeListener(attachStateCounter);
				platformView.Dispose();
				await FinishAsync(hostActivity);
			}
		});
	}

	// A listener of the app that Android tells before the listener of the view (it was added before the view entered full screen) disposes the
	// view while its window is removed. The view leaves full screen and stops its listener, which Android still calls: Android tells the
	// listeners of a snapshot taken before the removal started. That call must reach a live instance that does nothing.
	// Catches: the stopped listener being disposed, whose call from Java cannot create it again and ends the app.
	[Fact]
	public async Task DisposingAViewInFullscreenFromAnEarlierWindowListenerLetsItsWindowBeRemoved()
	{
		SetupProbeBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var runnerActivity = GetRunnerActivity();
			var hostActivity = await MediaElementHostActivity.StartAsync(runnerActivity, waitTimeout);
			var platformView = CreateMauiMediaElementWithAPlayer(hostActivity, out var playerView);
			var relativeLayout = platformView.GetChildAt(0)!;
			var decorView = (ViewGroup)hostActivity.Window!.DecorView;
			using var windowRemovalListener = new WindowRemovalListener(platformView.Dispose);
			ViewTreeObserver? observer = null;
			try
			{
				await ShowInActivityAsync(hostActivity, platformView);

				// Added before the view enters full screen, so Android tells it before the listener of the view
				observer = decorView.ViewTreeObserver!;
				observer.AddOnWindowAttachListener(windowRemovalListener);

				GetFullscreenButton(playerView).PerformClick();
				Assert.Equal(decorView.Handle, ParentHandle(relativeLayout));

				await FinishAsync(hostActivity);

				Assert.True(windowRemovalListener.WasTold, "The window of the finished activity was never removed.");
				Assert.True(hostActivity.IsDestroyed);
				Assert.Equal(-1, decorView.IndexOfChild(relativeLayout));
				Assert.False(relativeLayout.IsAttachedToWindow);
			}
			finally
			{
				if (observer?.IsAlive is true)
				{
					observer.RemoveOnWindowAttachListener(windowRemovalListener);
				}

				platformView.Dispose();
				await FinishAsync(hostActivity);
			}
		});
	}

	// The view is in full screen in a window that is not an activity's: a dialog's, which is what a popup shows. Dismissing the dialog removes
	// its window at once, so an exception of the removal reaches the test. The view gets its player layout back, and once it is shown in the
	// activity's window again it enters and leaves full screen there: the removal left the full-screen button and the view out of full screen.
	// Adapted from the dialog-window tests of #3476.
	[Fact]
	public async Task ClosingADialogInFullscreenGivesThePlayerLayoutBackToTheViewWhichCanEnterFullscreenAgain()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);

		await HostAsync(mediaElement, async _ =>
		{
			var platformView = GetMauiMediaElement(mediaElement);
			var relativeLayout = platformView.GetChildAt(0)!;
			var host = (ViewGroup)platformView.Parent!;
			var index = host.IndexOfChild(platformView);
			var window = GetActivityWindow();
			await ShowSystemBarsAsync(window);

			using var dialog = new Dialog(window.Context!);
			using var dialogActivity = new WindowActivity(dialog.Window!);
			host.RemoveView(platformView);
			dialog.SetContentView(platformView);
			dialog.Show();
			Exception? dismissException;
			try
			{
				await WaitUntilAsync(() => platformView.IsAttachedToWindow, "The view never attached to the dialog's window.");

				// Full screen goes into the window of Platform.CurrentActivity
				using (new ActivityStateOverride(dialogActivity))
				{
					GetFullscreenButton(mediaElement).PerformClick();
				}

				Assert.Equal(dialog.Window!.DecorView.Handle, ParentHandle(relativeLayout));

				dismissException = Record.Exception(dialog.Dismiss);
			}
			finally
			{
				// A dialog left open keeps the focus, which the system-bar checks of later tests depend on
				if (dialog.IsShowing)
				{
					dialog.Dismiss();
				}
			}

			Assert.Null(dismissException);
			Assert.False(platformView.IsAttachedToWindow);
			Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));
			Assert.Equal(1, platformView.ChildCount);

			((ViewGroup)platformView.Parent!).RemoveView(platformView);
			host.AddView(platformView, index);
			await WaitUntilAsync(() => relativeLayout.IsAttachedToWindow, "The player layout never attached to the activity's window again.");

			var button = GetFullscreenButton(mediaElement);
			button.PerformClick();
			Assert.Equal(window.DecorView.Handle, ParentHandle(relativeLayout));

			button.PerformClick();
			Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));
			await WaitUntilSystemBarsAsync(window, visible: true);
		});
	}

	// The handler disconnects, and disposes the view, while the view is in full screen in a dialog, as when a popup that shows a MediaElement
	// closes. The player layout leaves the dialog's window, and dismissing the dialog afterwards must not call back into the disposed view.
	// Adapted from the dialog-window tests of #3476.
	[Fact]
	public async Task DisposingAViewInFullscreenInADialogLetsTheDialogClose()
	{
		SetupProbeBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var runnerActivity = GetRunnerActivity();
			var platformView = CreateMauiMediaElementWithAPlayer(runnerActivity, out var playerView);
			var relativeLayout = platformView.GetChildAt(0)!;
			using var dialog = new Dialog(runnerActivity);
			using var dialogActivity = new WindowActivity(dialog.Window!);
			dialog.SetContentView(platformView);
			dialog.Show();
			try
			{
				await WaitUntilAsync(() => platformView.IsAttachedToWindow, "The view never attached to the dialog's window.");
				var dialogDecorView = (ViewGroup)dialog.Window!.DecorView;

				using (new ActivityStateOverride(dialogActivity))
				{
					GetFullscreenButton(playerView).PerformClick();
				}

				Assert.Equal(dialogDecorView.Handle, ParentHandle(relativeLayout));

				platformView.Dispose();

				Assert.Equal(-1, dialogDecorView.IndexOfChild(relativeLayout));
				Assert.Null(Record.Exception(dialog.Dismiss));
			}
			finally
			{
				if (dialog.IsShowing)
				{
					dialog.Dismiss();
				}

				platformView.Dispose();
			}
		});
	}

	// Full screen entered in OnCreate, before the window of the activity is attached: the decor view hands out a floating ViewTreeObserver, which
	// Android merges into the observer of the window when the decor view attaches, and then kills. Leaving full screen must take the window
	// listener of the view out of the observer of the window too: left there, its disposed instance was called when the window was removed,
	// which crashes the test app as it would crash the user's app.
	[Fact]
	public async Task FullscreenEnteredBeforeTheWindowAttachedLetsTheActivityFinishAfterLeavingIt()
	{
		SetupProbeBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var runnerActivity = GetRunnerActivity();
			MauiMediaElement? platformView = null;
			PlayerView? playerView = null;
			AView? relativeLayout = null;
			(bool IsDecorViewAttached, bool IsCurrentActivity, ViewTreeObserver? Observer)? atCreate = null;

			var hostActivity = await MediaElementHostActivity.StartAsync(runnerActivity, waitTimeout, activity =>
			{
				platformView = CreateMauiMediaElementWithAPlayer(activity, out var createdPlayerView);
				playerView = createdPlayerView;
				relativeLayout = platformView.GetChildAt(0);
				activity.SetContentView(platformView);

				var createdDecorView = activity.Window!.DecorView;
				atCreate = (createdDecorView.IsAttachedToWindow, MauiPlatform.CurrentActivity == activity, createdDecorView.ViewTreeObserver);
				GetFullscreenButton(createdPlayerView).PerformClick();
			});

			try
			{
				Assert.NotNull(platformView);
				Assert.NotNull(playerView);
				Assert.NotNull(relativeLayout);
				Assert.NotNull(atCreate);
				Assert.False(atCreate.Value.IsDecorViewAttached);
				Assert.True(atCreate.Value.IsCurrentActivity);

				var decorView = (ViewGroup)hostActivity.Window!.DecorView;
				Assert.Equal(decorView.Handle, ParentHandle(relativeLayout));
				await WaitUntilAsync(() => decorView.IsAttachedToWindow, "The window of the second activity never attached.");
				Assert.False(atCreate.Value.Observer!.IsAlive);

				GetFullscreenButton(playerView).PerformClick();
				Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));

				await FinishAsync(hostActivity);
				Assert.True(hostActivity.IsDestroyed);
			}
			finally
			{
				platformView?.Dispose();
				await FinishAsync(hostActivity);
			}
		});
	}

	// Leaving full screen stops the window listener of the view, which the window must then no longer reference. A stopped listener does
	// nothing, so only its collection shows that it was taken out of the window. The window stays alive here (its activity does not finish), as
	// the window of a page that removes the view does. Full screen is entered before the window attaches (the decor view's floating observer
	// hands its listeners to the window's observer) and after; it is left with the button, by detaching the view or by disposing it.
	// Catches: a window listener left registered, which keeps the view, its player view and the listener alive as long as the window lives.
	[Theory]
	[InlineData(false, FullscreenExit.Button)]
	[InlineData(false, FullscreenExit.Detaching)]
	[InlineData(false, FullscreenExit.Disposing)]
	[InlineData(true, FullscreenExit.Button)]
	[InlineData(true, FullscreenExit.Detaching)]
	[InlineData(true, FullscreenExit.Disposing)]
	public async Task ViewThatWasInFullscreenIsCollectedWhileItsWindowLivesOn(bool isEnteredBeforeTheWindowAttaches, FullscreenExit fullscreenExit)
	{
		SetupProbeBuilder();
		MediaElementHostActivity? hostActivity = null;
		WeakReference platformViewReference = null!, playerViewReference = null!, watcherReference = null!;

		try
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				// The activity keeps its creation callback, and with it what the callback captures: both are cleared before the collection
				MauiMediaElement? platformView = null;
				PlayerView? playerView = null;

				hostActivity = await MediaElementHostActivity.StartAsync(GetRunnerActivity(), waitTimeout, activity =>
				{
					platformView = CreateMauiMediaElementWithAPlayer(activity, out var createdPlayerView);
					playerView = createdPlayerView;
					activity.SetContentView(platformView);
					if (isEnteredBeforeTheWindowAttaches)
					{
						GetFullscreenButton(createdPlayerView).PerformClick();
					}
				});

				Assert.NotNull(platformView);
				Assert.NotNull(playerView);
				var decorView = (ViewGroup)hostActivity.Window!.DecorView;
				var contentView = (ViewGroup)platformView.Parent!;
				await WaitUntilAsync(() => decorView.IsAttachedToWindow, "The window of the second activity never attached.");
				await WaitUntilAsync(() => MauiPlatform.CurrentActivity == hostActivity, "The second activity never became the current activity.");
				if (!isEnteredBeforeTheWindowAttaches)
				{
					GetFullscreenButton(playerView).PerformClick();
				}

				var relativeLayout = playerView.Parent!;
				Assert.Equal(decorView.Handle, ((Java.Lang.Object)relativeLayout.Parent!).Handle);
				var watcher = fullScreenWindowRemovalWatcherField.GetValue(platformView);
				Assert.NotNull(watcher);

				platformViewReference = new(platformView);
				playerViewReference = new(playerView);
				watcherReference = new(watcher);

				switch (fullscreenExit)
				{
					case FullscreenExit.Button:
						GetFullscreenButton(playerView).PerformClick();
						Assert.Null(fullScreenWindowRemovalWatcherField.GetValue(platformView));
						contentView.RemoveAllViews();
						platformView.Dispose();
						break;

					case FullscreenExit.Detaching:
						contentView.RemoveAllViews();
						Assert.Null(fullScreenWindowRemovalWatcherField.GetValue(platformView));
						platformView.Dispose();
						break;

					case FullscreenExit.Disposing:
						platformView.Dispose();
						Assert.Null(fullScreenWindowRemovalWatcherField.GetValue(platformView));
						contentView.RemoveAllViews();
						break;
				}

				Assert.Equal(0, contentView.ChildCount);
				platformView = null;
				playerView = null;
			});

			await AssertCollectedWithinAsync(TimeSpan.FromSeconds(10), ("MauiMediaElement", platformViewReference), ("PlayerView", playerViewReference), ("WindowRemovalWatcher", watcherReference));
			Assert.False(hostActivity!.IsFinishing);
		}
		finally
		{
			if (hostActivity is not null)
			{
				await InvokeOnMainThreadAsync(() => FinishAsync(hostActivity));
			}
		}
	}

	// Android can recreate the second activity after its launch has ended (Recreate does here, a configuration change that the activity does not
	// handle does too). Nothing waits for the recreated activity, so it finishes at once, and it must leave the runner's activity the context
	// that later tests build and host their views with.
	[Fact]
	public async Task SecondActivityRecreatedAfterItsLaunchLeavesTheRunnerTheDefaultContext()
	{
		SetupProbeBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var runnerActivity = GetRunnerActivity();
			var hostActivity = await MediaElementHostActivity.StartAsync(runnerActivity, waitTimeout);
			try
			{
				Assert.Equal(runnerActivity, MauiProgramDefaults.DefaultContext);

				hostActivity.Recreate();
				await hostActivity.Destroyed.WaitAsync(TimeSpan.FromMilliseconds(activityDestroyTimeout));
				await WaitUntilAsync(() => MauiPlatform.CurrentActivity == runnerActivity, "The recreated activity never finished.");

				Assert.Equal(runnerActivity, MauiProgramDefaults.DefaultContext);
			}
			finally
			{
				await FinishAsync(hostActivity);
			}
		});
	}

	// Platform.CurrentActivity is another activity of the app while the view leaves full screen, as in split-screen mode: the view must leave
	// it in its own activity's window. Leaving it in the current activity's window instead added the player layout to the view while the decor
	// view of its own window still held it, which threw Java IllegalStateException ("The specified child already has a parent").
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task LeavingFullscreenWhileAnotherActivityIsCurrentLeavesItInTheWindowItWasEnteredIn(bool isDetaching)
	{
		SetupProbeBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var runnerActivity = GetRunnerActivity();
			var hostActivity = await MediaElementHostActivity.StartAsync(runnerActivity, waitTimeout);
			using var platformView = CreateMauiMediaElementWithAPlayer(hostActivity, out var playerView);
			try
			{
				var relativeLayout = platformView.GetChildAt(0)!;
				var hostWindow = hostActivity.Window!;
				var runnerDecorView = (ViewGroup)runnerActivity.Window!.DecorView;
				var runnerDecorViewChildCount = runnerDecorView.ChildCount;
				var button = GetFullscreenButton(playerView);
				await ShowInActivityAsync(hostActivity, platformView);
				await ShowSystemBarsAsync(hostWindow);

				button.PerformClick();
				Assert.Equal(hostWindow.DecorView.Handle, ParentHandle(relativeLayout));
				await WaitUntilSystemBarsSettleAsync(hostWindow, visible: false);

				using (new ActivityStateOverride(runnerActivity))
				{
					var exception = Record.Exception(() =>
					{
						if (isDetaching)
						{
							((ViewGroup)platformView.Parent!).RemoveView(platformView);
						}
						else
						{
							button.PerformClick();
						}
					});

					Assert.Null(exception);
				}

				Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));
				Assert.Equal(-1, ((ViewGroup)hostWindow.DecorView).IndexOfChild(relativeLayout));
				Assert.Equal(!isDetaching, relativeLayout.IsAttachedToWindow);
				Assert.Equal(runnerDecorViewChildCount, runnerDecorView.ChildCount);
				await WaitUntilSystemBarsAsync(hostWindow, visible: true);
			}
			finally
			{
				await FinishAsync(hostActivity);
			}
		});
	}

	// Platform.CurrentActivity is another activity of the app while the view in full screen becomes visible again: full screen must be applied
	// again in the window it was entered in, and leave the other activity's window alone. Applying it in the current activity's window instead
	// left the bars that the user had swiped back in the view's own window, and changed the system bars behavior of the other window.
	[Fact]
	public async Task BecomingVisibleWhileAnotherActivityIsCurrentAppliesFullscreenAgainOnlyInTheWindowItWasEnteredIn()
	{
		SetupProbeBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var runnerActivity = GetRunnerActivity();
			var hostActivity = await MediaElementHostActivity.StartAsync(runnerActivity, waitTimeout);
			using var platformView = CreateMauiMediaElementWithAPlayer(hostActivity, out var playerView);
			try
			{
				var hostWindow = hostActivity.Window!;
				var runnerWindow = runnerActivity.Window!;
				var runnerController = WindowCompat.GetInsetsController(runnerWindow, runnerWindow.DecorView)!;
				var button = GetFullscreenButton(playerView);
				await ShowInActivityAsync(hostActivity, platformView);
				await ShowSystemBarsAsync(hostWindow);

				button.PerformClick();
				await WaitUntilSystemBarsSettleAsync(hostWindow, visible: false);

				// As if the user swiped the bars back.
				await ShowSystemBarsAsync(hostWindow);
				var runnerSystemBarsBehavior = runnerController.SystemBarsBehavior;
				var runnerFullscreenFlags = runnerWindow.DecorView.SystemUiFlags & legacyFullscreenFlags;

				using (new ActivityStateOverride(runnerActivity))
				{
					platformView.Visibility = ViewStates.Invisible;
					platformView.Visibility = ViewStates.Visible;
				}

				await WaitUntilSystemBarsAsync(hostWindow, visible: false);
				Assert.Equal(runnerSystemBarsBehavior, runnerController.SystemBarsBehavior);
				Assert.Equal(runnerFullscreenFlags, runnerWindow.DecorView.SystemUiFlags & legacyFullscreenFlags);

				// Applying full screen again must not save the bars it finds, here hidden: leaving it brings back the bars of before it was entered.
				await WaitUntilSystemBarsSettleAsync(hostWindow, visible: false);
				using (new ActivityStateOverride(runnerActivity))
				{
					platformView.Visibility = ViewStates.Invisible;
					platformView.Visibility = ViewStates.Visible;
				}

				Assert.False(AreSystemBarsVisible(hostWindow));
				button.PerformClick();

				await WaitUntilSystemBarsAsync(hostWindow, visible: true);
			}
			finally
			{
				await FinishAsync(hostActivity);
			}
		});
	}

	[Fact]
	public async Task BecomingVisibleWhileInFullscreenHidesTheSystemBarsAgain()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);

		await HostAsync(mediaElement, async _ =>
		{
			var platformView = GetMauiMediaElement(mediaElement);
			var window = GetActivityWindow();
			await ShowSystemBarsAsync(window);
			GetFullscreenButton(mediaElement).PerformClick();
			await WaitUntilSystemBarsSettleAsync(window, visible: false);

			// Stands in for the user swiping the bars back in (they are transient in full screen).
			await ShowSystemBarsAsync(window);
			Assert.True(AreSystemBarsVisible(window));

			platformView.Visibility = ViewStates.Invisible;
			platformView.Visibility = ViewStates.Visible;

			await WaitUntilSystemBarsAsync(window, visible: false);
		});
	}

	// From Android 11 a hide through the insets controller reaches the window insets only on a later layout pass, so the bars are watched for a
	// while instead of looked at once; making the view visible again hides them within that time, which shows that the watch would have seen a hide.
	[Theory]
	[InlineData(ViewStates.Invisible)]
	[InlineData(ViewStates.Gone)]
	public async Task HidingTheViewWhileInFullscreenDoesNotChangeTheSystemBars(ViewStates visibility)
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);

		await HostAsync(mediaElement, async _ =>
		{
			var platformView = GetMauiMediaElement(mediaElement);
			var window = GetActivityWindow();
			await ShowSystemBarsAsync(window);
			GetFullscreenButton(mediaElement).PerformClick();
			await WaitUntilSystemBarsSettleAsync(window, visible: false);
			await ShowSystemBarsAsync(window);
			await WaitUntilSystemBarsSettleAsync(window, visible: true);

			platformView.Visibility = visibility;

			Assert.False(await Wait(() => !AreSystemBarsVisible(window), timeout: systemBarsWatchTimeout), $"Making the view {visibility} in full screen hid the system bars.");

			platformView.Visibility = ViewStates.Visible;
			await WaitUntilSystemBarsAsync(window, visible: false, systemBarsWatchTimeout);
		});
	}

	// Attaching the view to the window again is part of this test because it reports the view's visibility through OnVisibilityChanged too. A stray
	// show would come from the exit path of full screen (WindowInsetsControllerCompat.Show, and the saved flags before Android 11), which takes
	// effect on a later layout pass: the bars are watched for a while, and the same show is then seen within that time.
	[Fact]
	public async Task SystemBarsHiddenByTheAppStayHiddenWhenTheViewIsShownOrAttachedOutsideFullscreen()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);

		await HostAsync(mediaElement, async _ =>
		{
			var platformView = GetMauiMediaElement(mediaElement);
			var parent = (ViewGroup)platformView.Parent!;
			var window = GetActivityWindow();
			await HideSystemBarsAsync(window);
			try
			{
				platformView.Visibility = ViewStates.Invisible;
				platformView.Visibility = ViewStates.Visible;
				parent.RemoveView(platformView);
				parent.AddView(platformView);
				await WaitUntilAsync(() => platformView.IsAttachedToWindow, "The view never attached to the window again.");

				Assert.False(await Wait(() => AreSystemBarsVisible(window), timeout: systemBarsWatchTimeout), "Showing or attaching the view outside full screen showed the system bars that the app had hidden.");

				await ShowSystemBarsAsync(window, systemBarsWatchTimeout);
			}
			finally
			{
				// Later tests start with visible bars.
				await ShowSystemBarsAsync(window);
			}
		});
	}

	[Fact]
	public async Task VisibilityChangesOutsideFullscreenDoNotTouchTheSystemBars()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);

		await HostAsync(mediaElement, async _ =>
		{
			var platformView = GetMauiMediaElement(mediaElement);
			var window = GetActivityWindow();
			await ShowSystemBarsAsync(window);
			var flagsBefore = window.DecorView.SystemUiFlags;

			platformView.Visibility = ViewStates.Invisible;
			platformView.Visibility = ViewStates.Visible;

			Assert.True(AreSystemBarsVisible(window));
			Assert.Equal(flagsBefore & legacyFullscreenFlags, window.DecorView.SystemUiFlags & legacyFullscreenFlags);
		});
	}

	[Fact]
	public async Task FullscreenButtonChangesTheFullScreenStateOfTheMediaElementAndRaisesFullScreenStateChanged()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);
		List<FullScreenStateChangedEventArgs> fullScreenStateChanges = [];
		List<bool> wereChangesOnTheMainThread = [];
		mediaElement.FullScreenStateChanged += (_, e) =>
		{
			fullScreenStateChanges.Add(e);
			wereChangesOnTheMainThread.Add(Microsoft.Maui.ApplicationModel.MainThread.IsMainThread);
		};

		await HostAsync(mediaElement, async _ =>
		{
			var window = GetActivityWindow();
			var button = GetFullscreenButton(mediaElement);
			await ShowSystemBarsAsync(window);
			Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);

			button.PerformClick();

			Assert.Equal(MediaElementScreenState.FullScreen, mediaElement.FullScreenState);
			var entered = Assert.Single(fullScreenStateChanges);
			Assert.Equal(MediaElementScreenState.Default, entered.PreviousState);
			Assert.Equal(MediaElementScreenState.FullScreen, entered.NewState);
			await WaitUntilSystemBarsAsync(window, visible: false);

			button.PerformClick();

			Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
			Assert.Equal(2, fullScreenStateChanges.Count);
			Assert.Equal(MediaElementScreenState.FullScreen, fullScreenStateChanges[1].PreviousState);
			Assert.Equal(MediaElementScreenState.Default, fullScreenStateChanges[1].NewState);
			Assert.Equal(2, wereChangesOnTheMainThread.Count);
			Assert.True(wereChangesOnTheMainThread[0]);
			Assert.True(wereChangesOnTheMainThread[1]);
			await WaitUntilSystemBarsAsync(window, visible: true);
		});
	}

	// The view leaves full screen without its button when it is detached, which the MediaElement must also be told
	[Fact]
	public async Task DetachingTheViewWhileInFullscreenSetsTheFullScreenStateOfTheMediaElementToDefault()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);
		List<FullScreenStateChangedEventArgs> fullScreenStateChanges = [];
		mediaElement.FullScreenStateChanged += (_, e) => fullScreenStateChanges.Add(e);

		await HostAsync(mediaElement, async _ =>
		{
			var platformView = GetMauiMediaElement(mediaElement);
			var window = GetActivityWindow();
			await ShowSystemBarsAsync(window);
			GetFullscreenButton(mediaElement).PerformClick();
			Assert.Equal(MediaElementScreenState.FullScreen, mediaElement.FullScreenState);
			await WaitUntilSystemBarsAsync(window, visible: false);

			((ViewGroup)platformView.Parent!).RemoveView(platformView);

			Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
			Assert.Equal(2, fullScreenStateChanges.Count);
			Assert.Equal(MediaElementScreenState.Default, fullScreenStateChanges[1].NewState);
			await WaitUntilSystemBarsAsync(window, visible: true);
		});

		// The disconnect that HostAsync ends with must not report the same leave a second time
		Assert.Equal(2, fullScreenStateChanges.Count);
	}

	// Full screen on Android 11 and later goes through the window insets controller; before that it sets (and later restores) the
	// decor view's system UI flags.
	static void AssertFullscreenSystemUi(AWindow window, SystemUiFlags flagsBefore)
	{
		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			Assert.False(AreSystemBarsVisible(window));
		}
		else
		{
			Assert.Equal(legacyFullscreenFlags, window.DecorView.SystemUiFlags & legacyFullscreenFlags);
			Assert.NotEqual(flagsBefore & legacyFullscreenFlags, window.DecorView.SystemUiFlags & legacyFullscreenFlags);
		}
	}

	static AWindow GetActivityWindow() =>
		MauiPlatform.CurrentActivity?.Window ?? throw new InvalidOperationException("The runner has no activity window.");

	static Activity GetRunnerActivity() =>
		MauiPlatform.CurrentActivity ?? throw new InvalidOperationException("The runner has no activity.");

	static async Task ShowInActivityAsync(Activity activity, MauiMediaElement platformView)
	{
		activity.SetContentView(platformView);
		await WaitUntilAsync(() => platformView.IsAttachedToWindow, "The second activity never showed the view.");
		await WaitUntilAsync(() => MauiPlatform.CurrentActivity == activity, "The second activity never became the current activity.");
	}

	static async Task FinishAsync(MediaElementHostActivity activity)
	{
		if (!activity.IsFinishing)
		{
			activity.Finish();
		}

		await activity.Destroyed.WaitAsync(TimeSpan.FromMilliseconds(activityDestroyTimeout));
	}

	static AColor GetPlayerBackgroundColor(PlayerView playerView) => Assert.IsType<ColorDrawable>(playerView.Background, exactMatch: false).Color;

	static AView GetFullscreenButton(MediaElement mediaElement) => GetFullscreenButton(GetPlayerView(mediaElement));

	static AView GetFullscreenButton(PlayerView playerView)
	{
		var id = playerView.Context!.Resources!.GetIdentifier("exo_fullscreen", "id", playerView.Context.PackageName);
		return playerView.FindViewById(id) ?? throw new InvalidOperationException("The PlayerView has no full-screen button.");
	}

	static AView GetController(MediaElement mediaElement)
	{
		var playerView = GetPlayerView(mediaElement);
		var id = playerView.Context!.Resources!.GetIdentifier("exo_controller", "id", playerView.Context.PackageName);
		return playerView.FindViewById(id) ?? throw new InvalidOperationException("The PlayerView has no controller.");
	}

	static IntPtr ParentHandle(AView view) => ((Java.Lang.Object)view.Parent!).Handle;

	// IsVisible(statusBars | navigationBars) is false on a phone while the status bar is visible but the caption bar (part of
	// SystemBars) is not, so the two bars are asked separately, as the view's own code does.
	static bool AreSystemBarsVisible(AWindow window)
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			// Before Android 11 there are no insets to ask: the flags tell whether the bars were asked to go away.
			return !window.DecorView.SystemUiFlags.HasFlag(SystemUiFlags.Fullscreen) && !window.DecorView.SystemUiFlags.HasFlag(SystemUiFlags.HideNavigation);
		}

		var insets = window.DecorView.RootWindowInsets;
		return insets is not null && (insets.IsVisible(WindowInsets.Type.StatusBars()) || insets.IsVisible(WindowInsets.Type.NavigationBars()));
	}

	static Task WaitUntilSystemBarsAsync(AWindow window, bool visible, int timeout = 3000) =>
		WaitUntilAsync(() => AreSystemBarsVisible(window) == visible, $"The system bars never became {(visible ? "visible" : "hidden")}.", timeout);

	// A hide reads as hidden when its animation starts; a show issued before it ends can be undone by the hide's late finish.
	static async Task WaitUntilSystemBarsSettleAsync(AWindow window, bool visible, int settle = 500, int timeout = 5000)
	{
		var waited = Stopwatch.StartNew();
		var heldInTheWantedState = Stopwatch.StartNew();
		while (heldInTheWantedState.ElapsedMilliseconds < settle)
		{
			if (waited.ElapsedMilliseconds > timeout)
			{
				Assert.Fail($"The system bars never stayed {(visible ? "visible" : "hidden")} ({DescribeSystemBarsState(window)}).");
			}

			if (AreSystemBarsVisible(window) != visible)
			{
				heldInTheWantedState.Restart();
			}

			await Task.Delay(25);
		}
	}

	static string DescribeSystemBarsState(AWindow window)
	{
		var windowFocus = $"window focused: {window.DecorView.HasWindowFocus}";
		return OperatingSystem.IsAndroidVersionAtLeast(30)
			? windowFocus
			: string.Create(System.Globalization.CultureInfo.InvariantCulture, $"system UI visibility 0x{(int)window.DecorView.SystemUiFlags:X}, {windowFocus}");
	}

	// Before Android 11 the system reports every change of the bars back to the window in order, and a late report of an earlier show
	// clears a hide made after it. Nothing else sets the low-profile bit, so once its report arrives every earlier report has arrived too.
	static async Task WaitUntilTheSystemUiHasCaughtUpAsync(AWindow window)
	{
		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			return;
		}

		const int reportTimeout = 5000;
		var decorView = window.DecorView;
		var isLowProfileWanted = true;
		var lowProfileReported = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		void OnSystemUiVisibilityChange(object? sender, AView.SystemUiVisibilityChangeEventArgs e)
		{
			if (((SystemUiFlags)(int)e.Visibility).HasFlag(SystemUiFlags.LowProfile) == isLowProfileWanted)
			{
				lowProfileReported.TrySetResult();
			}
		}

		async Task SetLowProfileAndWaitForItsReportAsync(bool isLowProfile)
		{
			isLowProfileWanted = isLowProfile;
			lowProfileReported = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			decorView.SystemUiFlags = isLowProfile
				? decorView.SystemUiFlags | SystemUiFlags.LowProfile
				: decorView.SystemUiFlags & ~SystemUiFlags.LowProfile;

			var completed = await Task.WhenAny(lowProfileReported.Task, Task.Delay(reportTimeout));
			if (completed != lowProfileReported.Task)
			{
				Assert.Fail($"The system UI never reported the low-profile change ({DescribeSystemBarsState(window)}).");
			}
		}

		// One listener for both changes: the system only reports to a window with a listener or whose own bits it changed.
		decorView.SystemUiVisibilityChange += OnSystemUiVisibilityChange;
		try
		{
			await SetLowProfileAndWaitForItsReportAsync(true);
			await SetLowProfileAndWaitForItsReportAsync(false);
		}
		finally
		{
			decorView.SystemUiVisibilityChange -= OnSystemUiVisibilityChange;

			// A low-profile bit left by a timed-out report would make the next test's first change a no-op that is never reported.
			if (decorView.SystemUiFlags.HasFlag(SystemUiFlags.LowProfile))
			{
				decorView.SystemUiFlags &= ~SystemUiFlags.LowProfile;
			}
		}
	}

	static bool IsStatusBarVisible(AWindow window) => OperatingSystem.IsAndroidVersionAtLeast(30)
		? window.DecorView.RootWindowInsets?.IsVisible(WindowInsets.Type.StatusBars()) == true
		: !window.DecorView.SystemUiFlags.HasFlag(SystemUiFlags.Fullscreen);

	static bool IsNavigationBarVisible(AWindow window) => OperatingSystem.IsAndroidVersionAtLeast(30)
		? window.DecorView.RootWindowInsets?.IsVisible(WindowInsets.Type.NavigationBars()) == true
		: !window.DecorView.SystemUiFlags.HasFlag(SystemUiFlags.HideNavigation);

	static void HideSystemBar(AWindow window, bool isStatusBar)
	{
		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			WindowCompat.GetInsetsController(window, window.DecorView)!.Hide(isStatusBar ? WindowInsetsCompat.Type.StatusBars() : WindowInsetsCompat.Type.NavigationBars());
		}
		else
		{
			window.DecorView.SystemUiFlags = isStatusBar ? SystemUiFlags.Fullscreen : SystemUiFlags.HideNavigation;
		}
	}

	// ShowSystemBarsAsync waits for either bar: a test that hides one bar alone also waits for the other one.
	static async Task ShowBothSystemBarsAsync(AWindow window)
	{
		await ShowSystemBarsAsync(window);
		await WaitUntilAsync(() => IsStatusBarVisible(window) && IsNavigationBarVisible(window), "The status bar and the navigation bar never became visible both.", 3000);
	}

	static async Task ShowSystemBarsAsync(AWindow window, int timeout = 3000)
	{
		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			WindowCompat.GetInsetsController(window, window.DecorView)!.Show(WindowInsetsCompat.Type.SystemBars());
		}
		else
		{
			window.DecorView.SystemUiFlags = SystemUiFlags.Visible;
			await WaitUntilTheSystemUiHasCaughtUpAsync(window);
		}

		await WaitUntilSystemBarsAsync(window, visible: true, timeout);
	}

	static async Task HideSystemBarsAsync(AWindow window)
	{
		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			WindowCompat.GetInsetsController(window, window.DecorView)!.Hide(WindowInsetsCompat.Type.SystemBars());
			await WaitUntilSystemBarsAsync(window, visible: false);
		}
		else
		{
			await WaitUntilTheSystemUiHasCaughtUpAsync(window);
			window.DecorView.SystemUiFlags = SystemUiFlags.Fullscreen | SystemUiFlags.HideNavigation;
			await WaitUntilSystemBarsAsync(window, visible: false);
		}
	}

	sealed class DisposeProbeMediaElement(Context context, PlayerView playerView) : MauiMediaElement(context, playerView)
	{
		public void InvokeDispose(bool disposing) => Dispose(disposing);
	}

	// Full screen goes into the window of Platform.CurrentActivity, which a test can make any window this way (from #3476)
	sealed class WindowActivity(AWindow window) : Activity
	{
		public override AWindow? Window => window;
	}

	sealed class WindowRemovalListener(Action handleWindowRemoval) : Java.Lang.Object, ViewTreeObserver.IOnWindowAttachListener
	{
		public bool WasTold { get; private set; }

		public void OnWindowAttached()
		{
		}

		public void OnWindowDetached()
		{
			WasTold = true;
			handleWindowRemoval();
		}
	}

	sealed class AttachStateCounter : Java.Lang.Object, AView.IOnAttachStateChangeListener
	{
		public int AttachedCount { get; private set; }

		public int DetachedCount { get; private set; }

		public void OnViewAttachedToWindow(AView attachedView) => AttachedCount++;

		public void OnViewDetachedFromWindow(AView detachedView) => DetachedCount++;
	}
}