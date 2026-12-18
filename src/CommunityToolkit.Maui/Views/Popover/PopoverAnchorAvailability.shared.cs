using System.Diagnostics;
using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Views;

enum PopoverAnchorAvailability
{
	Available,
	NotInWindow,
	NotLaidOut,
	Hidden,
	OutsideWindow
}

static class PopoverAnchorAvailabilityExtensions
{
	public static PopoverAnchorUnavailableException CreateException(this PopoverAnchorAvailability availability) => availability switch
	{
		PopoverAnchorAvailability.NotInWindow => new PopoverAnchorUnavailableException("The anchor is not in a window."),
		PopoverAnchorAvailability.NotLaidOut => new PopoverAnchorUnavailableException("The anchor has no size."),
		PopoverAnchorAvailability.Hidden => new PopoverAnchorUnavailableException("The anchor or one of its parents is hidden."),
		PopoverAnchorAvailability.OutsideWindow => new PopoverAnchorUnavailableException("The anchor is entirely outside its window, for example scrolled out of view."),
		_ => throw new UnreachableException($"{nameof(PopoverAnchorAvailability.Available)} is not a reason to throw.")
	};

	// MAUI facts only: the presenter adds what only the platform knows
	public static PopoverAnchorAvailability GetSharedAnchorAvailability(View anchor)
	{
		if (anchor.Window is null)
		{
			return PopoverAnchorAvailability.NotInWindow;
		}

		for (Element? element = anchor; element is not null; element = element.Parent)
		{
			if (element is VisualElement { IsVisible: false })
			{
				return PopoverAnchorAvailability.Hidden;
			}
		}

		if (anchor.Width <= 0 || anchor.Height <= 0)
		{
			return PopoverAnchorAvailability.NotLaidOut;
		}

		return PopoverAnchorAvailability.Available;
	}

	// MAUI reports -1 until the first arrange; a view arranged at zero size reports 0
	public static bool IsWaitingForFirstArrange(View anchor) => GetSharedAnchorAvailability(anchor) is PopoverAnchorAvailability.NotLaidOut && (anchor.Width < 0 || anchor.Height < 0);
}
