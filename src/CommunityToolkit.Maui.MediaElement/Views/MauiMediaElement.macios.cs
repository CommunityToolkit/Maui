using System.Diagnostics.CodeAnalysis;
using AVKit;
using CommunityToolkit.Maui.Views;
using ObjCRuntime;
using UIKit;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// The user-interface element that represents the <see cref="MediaElement"/> on iOS and macOS.
/// </summary>
public class MauiMediaElement : UIView
{
	readonly AVPlayerViewController playerViewController;
	readonly UIView playerView;
	bool isPlayerAppearing;
	bool isPlayerTransparent;

	/// <summary>
	/// Initializes a new instance of the <see cref="MauiMediaElement"/> class.
	/// </summary>
	/// <param name="playerViewController">The <see cref="AVPlayerViewController"/> that acts as the platform media player.</param>
	/// <param name="virtualView">The <see cref="MediaElement"/> used as the VirtualView for this <see cref="MauiMediaElement"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="playerViewController"/> or <paramref name="virtualView"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when <paramref name="playerViewController"/><c>.View</c> is <see langword="null"/>.</exception>
	public MauiMediaElement(AVPlayerViewController playerViewController, MediaElement virtualView)
	{
		ArgumentNullException.ThrowIfNull(playerViewController);
		ArgumentNullException.ThrowIfNull(virtualView);

		this.playerViewController = playerViewController;
		playerView = playerViewController.View ?? throw new InvalidOperationException($"{nameof(playerViewController)}.{nameof(playerViewController.View)} cannot be null.");
		playerView.Frame = Bounds;
		AddSubview(playerView);
		TryAttachToParentViewController();
	}

	/// <inheritdoc/>
	public override void LayoutSubviews()
	{
		base.LayoutSubviews();
		playerView.Frame = Bounds;
		TryAttachToParentViewController();
	}

	/// <inheritdoc/>
	public override void MovedToSuperview()
	{
		base.MovedToSuperview();
		TryAttachToParentViewController();
	}

	/// <inheritdoc/>
	public override void WillMoveToWindow(UIWindow? window)
	{
		base.WillMoveToWindow(window);

		// While views move into a window, iOS 26.1 and later check that a view controller's view is inside the views of its parent view controller,
		// and throw UIViewControllerHierarchyInconsistency otherwise. That check runs after this method and before MovedToWindow, so a parent that
		// is not the view controller of these views anymore (Shell shows a page in a new view controller when the user comes back to it) goes here.
		DetachFromStaleParentViewController();

		if (window is not null && playerViewController.ParentViewController is null)
		{
			TryAttachToParentViewController();

			if (playerViewController.ParentViewController is not null)
			{
				// AVKit (before iOS 27) loads the playback controls in viewWillAppear. UIKit doesn't send it to a player that joins a page which is
				// already appearing, as in a navigation or tab bar controller.
				playerViewController.BeginAppearanceTransition(true, false);
				isPlayerAppearing = true;
			}
		}
	}

	/// <inheritdoc/>
	public override void MovedToWindow()
	{
		base.MovedToWindow();
		TryAttachToParentViewController();

		if (isPlayerAppearing)
		{
			isPlayerAppearing = false;
			playerViewController.EndAppearanceTransition();
		}
	}

	/// <summary>
	/// Forces AVKit to rebuild the player view hierarchy after playback controls are enabled.
	/// </summary>
	/// <param name="shouldShowPlaybackControls"><see langword="true"/> when playback controls should be visible.</param>
	public void RefreshPlaybackControlsVisibility(bool shouldShowPlaybackControls)
	{
		if (!shouldShowPlaybackControls)
		{
			return;
		}

		TryAttachToParentViewController(forceReattach: true);

		SetNeedsLayout();
		LayoutIfNeeded();
		playerView.SetNeedsLayout();
		playerView.LayoutIfNeeded();
		playerView.SetNeedsDisplay();
	}

	/// <summary>
	/// Removes the player view controller from its current parent.
	/// </summary>
	/// <remarks>
	/// The player view controller is added as a child controller in <see cref="TryAttachToParentViewController"/>.
	/// When the handler is disconnected the parent still retains the child controller, so it must be removed
	/// here to avoid leaving a stale/disposed child controller in the parent view controller.
	/// </remarks>
	public void DetachFromParentViewController()
	{
		if (playerViewController.ParentViewController is not null)
		{
			playerViewController.WillMoveToParentViewController(null);

			if (playerViewController.View is UIView attachedView)
			{
				attachedView.RemoveFromSuperview();
			}

			playerViewController.RemoveFromParentViewController();
		}
	}

	// A transparent player view shows the background of this view
	internal void UpdatePlayerBackground(bool hasBackground)
	{
		// AVKit draws a black background until the color is set, but reports a transparent one: there is no default color to read and restore
		if (hasBackground || isPlayerTransparent)
		{
			playerView.BackgroundColor = hasBackground ? UIColor.Clear : UIColor.Black;
		}

		isPlayerTransparent = hasBackground;
	}

	static UIEdgeInsets CreateSafeAreaInsets(UIView parentView)
	{
		// The view of the AVPlayerViewController already gets the parent's safe area where the two overlap, so its additional safe area insets
		// must not add the parent's insets a second time: the negated insets add none. UIKit does not apply negative additional insets, so
		// this does not zero out the safe area of the AVPlayerViewController.
		UIEdgeInsets insets = parentView.SafeAreaInsets;
		return new UIEdgeInsets(insets.Top * -1, insets.Left * -1, insets.Bottom * -1, insets.Right * -1);
	}

	void TryAttachToParentViewController(bool forceReattach = false)
	{
		// MediaElementHandler disposes the AVPlayerViewController while this view can still be in the view hierarchy, where UIKit keeps
		// calling LayoutSubviews, MovedToSuperview and MovedToWindow: a disposed controller cannot be added to a view controller anymore
		if (playerViewController.Handle == NativeHandle.Zero)
		{
			return;
		}

		if (!TryGetParentViewController(out var viewController) || viewController.View is not UIView parentView)
		{
			return;
		}

		if (IsAdditionalSafeAreaInsetsStale(parentView))
		{
			ApplySafeAreaInsets(parentView);
		}

		if (!forceReattach && ReferenceEquals(playerViewController.ParentViewController, viewController))
		{
			return;
		}

		if (playerViewController.ParentViewController is not null)
		{
			// The player view enters the window again below, inside the views of the new parent: leave the previous parent first (see WillMoveToWindow)
			playerViewController.WillMoveToParentViewController(null);
			playerViewController.RemoveFromParentViewController();

			if (playerViewController.View is UIView attachedView)
			{
				attachedView.RemoveFromSuperview();
			}

			AddSubview(playerView);
			playerView.Frame = Bounds;
		}

		ApplySafeAreaInsets(parentView);
		viewController.AddChildViewController(playerViewController);
		playerViewController.DidMoveToParentViewController(viewController);
	}

	// Leaves only the view controllers: UIKit calls this while it moves these views into a window, so they must stay where they are
	void DetachFromStaleParentViewController()
	{
		if (playerViewController.Handle == NativeHandle.Zero)
		{
			return;
		}

		if (playerViewController.ParentViewController is not UIViewController parent
			|| (TryGetParentViewController(out var viewController) && ReferenceEquals(parent, viewController)))
		{
			return;
		}

		playerViewController.WillMoveToParentViewController(null);
		playerViewController.RemoveFromParentViewController();
	}

	bool IsAdditionalSafeAreaInsetsStale(UIView parentView)
	{
		UIEdgeInsets expected = CreateSafeAreaInsets(parentView);
		UIEdgeInsets actual = playerViewController.AdditionalSafeAreaInsets;

		return actual.Top != expected.Top
			   || actual.Left != expected.Left
			   || actual.Bottom != expected.Bottom
			   || actual.Right != expected.Right;
	}

	void ApplySafeAreaInsets(UIView parentView)
	{
		playerViewController.AdditionalSafeAreaInsets = CreateSafeAreaInsets(parentView);
	}

	bool TryGetParentViewController([NotNullWhen(true)] out UIViewController? viewController)
	{
		viewController = GetViewControllerFromResponderChain();
		return viewController is not null;
	}

	UIViewController? GetViewControllerFromResponderChain()
	{
		for (UIResponder? responder = NextResponder; responder is not null; responder = responder.NextResponder)
		{
			if (responder is UIViewController viewController)
			{
				return viewController;
			}
		}

		return null;
	}
}