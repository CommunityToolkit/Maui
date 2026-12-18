using CommunityToolkit.Maui.Core;
using System.Diagnostics;
using CoreGraphics;
using Microsoft.Maui.Platform;
using UIKit;

namespace CommunityToolkit.Maui.Views;

sealed class PopoverPresenter : IPopoverPresenter
{
	// UIKit never calls the completion of a transition that it drops, for example a dismissal requested while the presentation is still animating
	static readonly TimeSpan transitionTimeout = TimeSpan.FromSeconds(2);

	PopoverViewController? viewController;

	// UIKit holds the delegate of a presentation controller weakly
	PopoverPresentationDelegate? presentationDelegate;

	internal UIViewController? ViewController => viewController;

	public PopoverAnchorAvailability GetAnchorAvailability(View anchor) => PopoverAnchorAvailability.Available;

	public async Task ShowAsync(PopoverPresentationRequest request)
	{
		var (popover, anchor, options, isRightToLeft, handleNativePopoverClosed, _) = request;

		var mauiContext = anchor.Handler?.MauiContext ?? throw new InvalidOperationException("The anchor has no handler.");
		if (anchor.Handler?.PlatformView is not UIView anchorView || anchorView.Window is not UIWindow platformWindow)
		{
			throw new InvalidOperationException("The anchor is not in a window.");
		}

		var presentingViewController = GetTopmostViewController(platformWindow);

		var contentView = popover.ToPlatform(mauiContext);
		var maximumSize = platformWindow.SafeAreaLayoutGuide.LayoutFrame.Size;
		var contentSize = ((IView)popover).Measure(maximumSize.Width, maximumSize.Height);

		var popoverViewController = new PopoverViewController(popover, contentView)
		{
			ModalPresentationStyle = UIModalPresentationStyle.Popover,
			PreferredContentSize = new CGSize(Math.Min(contentSize.Width, maximumSize.Width), Math.Min(contentSize.Height, maximumSize.Height)),
			ModalInPresentation = !options.CanBeDismissedByTappingOutsideOfPopover
		};

		var popoverDelegate = new PopoverPresentationDelegate(() =>
		{
			ReleaseViewController();
			handleNativePopoverClosed(PopoverCloseReason.DismissedByUser);
		});

		if (popoverViewController.PopoverPresentationController is UIPopoverPresentationController presentationController)
		{
			presentationController.SourceView = anchorView;
			presentationController.SourceRect = anchorView.Bounds;
			presentationController.PermittedArrowDirections = GetArrowDirection(options.Placement, isRightToLeft);
			presentationController.Delegate = popoverDelegate;
		}

		viewController = popoverViewController;
		presentationDelegate = popoverDelegate;

		await WaitForTransitionAsync(completion => presentingViewController.PresentViewController(popoverViewController, true, completion), "presentation");
	}

	public async Task HideAsync()
	{
		if (viewController is not PopoverViewController popoverViewController)
		{
			return;
		}

		// A dismissal that the app starts does not call DidDismiss on the delegate, so handleDismissedByUser is not called
		if (popoverViewController.PresentingViewController is not null)
		{
			await WaitForTransitionAsync(completion => popoverViewController.DismissViewController(true, completion), "dismissal");
		}

		if (popoverViewController.PresentingViewController is not null)
		{
			popoverViewController.DismissViewController(false, null);
		}

		ReleaseViewController();
	}

	static UIViewController GetTopmostViewController(UIWindow platformWindow)
	{
		var topmostViewController = platformWindow.RootViewController ?? throw new InvalidOperationException("The window of the anchor has no root view controller.");
		while (topmostViewController.PresentedViewController is UIViewController presentedViewController && !presentedViewController.IsBeingDismissed)
		{
			topmostViewController = presentedViewController;
		}

		return topmostViewController;
	}

	static async Task WaitForTransitionAsync(Action<Action> startTransition, string transitionName)
	{
		var transitionCompletedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		startTransition(() => transitionCompletedSource.TrySetResult());

		try
		{
			await transitionCompletedSource.Task.WaitAsync(transitionTimeout);
		}
		catch (TimeoutException)
		{
			Trace.WriteLine($"UIKit did not complete the {transitionName} of the popover in {transitionTimeout.TotalSeconds} s.");
		}
	}

	// The arrow points from the popover to the anchor, so it is on the side of the popover that faces the anchor
	static UIPopoverArrowDirection GetArrowDirection(PopoverPlacement placement, bool isRightToLeft) => placement switch
	{
		PopoverPlacement.Top => UIPopoverArrowDirection.Down,
		PopoverPlacement.Bottom => UIPopoverArrowDirection.Up,
		PopoverPlacement.Leading => isRightToLeft ? UIPopoverArrowDirection.Left : UIPopoverArrowDirection.Right,
		PopoverPlacement.Trailing => isRightToLeft ? UIPopoverArrowDirection.Right : UIPopoverArrowDirection.Left,
		_ => UIPopoverArrowDirection.Any
	};

	void ReleaseViewController()
	{
		viewController?.RemoveContent();
		viewController = null;
		presentationDelegate = null;
	}

	sealed class PopoverViewController(Popover popover, UIView contentView) : UIViewController
	{
		// A weak reference, so the native view controller does not keep the popover, its content and its anchor alive
		readonly WeakReference<Popover> popoverReference = new(popover);

		UIView? content = contentView;

		public override void ViewDidLoad()
		{
			base.ViewDidLoad();

			if (content is UIView view)
			{
				View?.AddSubview(view);
			}
		}

		public override void ViewDidLayoutSubviews()
		{
			base.ViewDidLayoutSubviews();

			if (View is not UIView rootView || !popoverReference.TryGetTarget(out var popover))
			{
				return;
			}

			var contentFrame = rootView.SafeAreaLayoutGuide.LayoutFrame;
			((IView)popover).Measure(contentFrame.Width, contentFrame.Height);
			((IView)popover).Arrange(new Rect(contentFrame.X, contentFrame.Y, contentFrame.Width, contentFrame.Height));
		}

		public void RemoveContent()
		{
			content?.RemoveFromSuperview();
			content = null;
		}
	}

	sealed class PopoverPresentationDelegate(Action handleDismissedByUser) : UIPopoverPresentationControllerDelegate
	{
		// Without this, a compact width (iPhone) presents the popover as a full-screen sheet
		public override UIModalPresentationStyle GetAdaptivePresentationStyle(UIPresentationController forPresentationController) => UIModalPresentationStyle.None;

		public override UIModalPresentationStyle GetAdaptivePresentationStyle(UIPresentationController controller, UITraitCollection traitCollection) => UIModalPresentationStyle.None;

		// UIKit calls DidDismiss only when the user dismisses the popover
		public override void DidDismiss(UIPresentationController presentationController) => handleDismissedByUser();
	}
}
