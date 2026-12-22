using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Views;

enum PopoverSide
{
	Top,
	Bottom,
	Left,
	Right
}

// MinimumOffset keeps the arrow clear of the rounded corner: corner radius plus half the arrow base
readonly record struct PopoverArrow(double Length, double MinimumOffset);

// ArrowOffset is measured from Bounds.Left (Top and Bottom) or Bounds.Top (Left and Right) to the centre line of the arrow
// When HasArrow is false the popover covers the anchor, and Side is only the preferred side
readonly record struct PopoverLayout(PopoverSide Side, Rect Bounds, double ArrowOffset, bool HasArrow = true);

// Callers pass DIPs in the coordinates of the window
static class PopoverPlacementCalculator
{
	// Covers the rounding of a measured size to whole pixels
	const double measureTolerance = 1;

	// The smallest touch target on iOS: a shorter body can't show one row that a user can tap
	const double minimumBodyLength = 44;

	static readonly PopoverSide[] sides = [PopoverSide.Top, PopoverSide.Bottom, PopoverSide.Left, PopoverSide.Right];

	// contentSize is measured at the usable width. measureAtWidth is called only when no side has room for that size, at most once for each side beside the anchor
	public static PopoverLayout CalculateLayout(Rect anchorBounds, Size contentSize, Rect usableBounds, PopoverPlacement requestedPlacement, bool isRightToLeft, PopoverArrow arrow, Func<double, Size> measureAtWidth)
	{
		var sidesByPreference = GetSidesByPreference(requestedPlacement, isRightToLeft);
		var visibleAnchor = GetVisibleAnchor(anchorBounds, usableBounds);

		// Android measures in whole pixels, so content that wraps at the usable width can come out a fraction wider than it
		contentSize = new Size(Math.Min(contentSize.Width, usableBounds.Width), Math.Min(contentSize.Height, usableBounds.Height));

		foreach (var side in sidesByPreference)
		{
			if (Fits(side, visibleAnchor, contentSize, usableBounds, arrow))
			{
				return CalculateLayoutForContentSize(side, visibleAnchor, contentSize, usableBounds, arrow);
			}
		}

		var shrunkLayoutsByPreference = Array.ConvertAll(sidesByPreference, side => CalculateLayoutForContentSize(
			side,
			visibleAnchor,
			GetContentSizeOnSide(side, visibleAnchor, contentSize, usableBounds, arrow, measureAtWidth),
			usableBounds,
			arrow));

		foreach (var layout in shrunkLayoutsByPreference)
		{
			if (HasMinimumBodyLength(layout, arrow) && ShowsAllOfTheWrappedContent(layout, contentSize, usableBounds))
			{
				return layout;
			}
		}

		var layoutsWithRoomForTheArrow = shrunkLayoutsByPreference.Where(layout => HasMinimumBodyLength(layout, arrow)).ToArray();
		if (layoutsWithRoomForTheArrow.Length == 0)
		{
			return CalculateLayoutOverTheAnchor(visibleAnchor, contentSize, usableBounds, sidesByPreference[0]);
		}

		// MaxBy keeps the first of equal areas, so ties keep the preference order
		return layoutsWithRoomForTheArrow.MaxBy(static layout => layout.Bounds.Width * layout.Bounds.Height);
	}

	// For an anchor that leaves no side with room for the arrow, such as one that fills the window
	public static PopoverLayout CalculateLayoutOverTheAnchor(Rect anchorBounds, Size contentSize, Rect usableBounds, PopoverSide preferredSide)
	{
		var visibleAnchor = GetVisibleAnchor(anchorBounds, usableBounds);
		var width = Math.Min(contentSize.Width, usableBounds.Width);
		var height = Math.Min(contentSize.Height, usableBounds.Height);

		var x = Clamp(visibleAnchor.Center.X - (width / 2), usableBounds.Left, usableBounds.Right - width);
		var y = Clamp(visibleAnchor.Center.Y - (height / 2), usableBounds.Top, usableBounds.Bottom - height);

		return new PopoverLayout(preferredSide, new Rect(x, y, width, height), 0, HasArrow: false);
	}

	// A guide no taller than the bottom safe area is a hidden keyboard, or a guide without a frame yet (seen on iOS 15.5)
	public static Rect CalculateUsableBoundsAboveTheKeyboard(Rect usableBounds, Rect keyboardBounds, double bottomSafeAreaInset, double bottomMargin)
	{
		if (keyboardBounds.Height <= bottomSafeAreaInset + 1)
		{
			return usableBounds;
		}

		var bottom = Math.Min(usableBounds.Bottom, keyboardBounds.Top - bottomMargin);
		return new Rect(usableBounds.X, usableBounds.Y, usableBounds.Width, Math.Max(0, bottom - usableBounds.Y));
	}

	// Used while open when the side must not change
	public static PopoverLayout CalculateLayoutOnSide(PopoverSide side, Rect anchorBounds, Size contentSize, Rect usableBounds, PopoverArrow arrow, Func<double, Size> measureAtWidth)
	{
		var visibleAnchor = GetVisibleAnchor(anchorBounds, usableBounds);
		var contentSizeOnSide = GetContentSizeOnSide(side, visibleAnchor, contentSize, usableBounds, arrow, measureAtWidth);
		var layout = CalculateLayoutForContentSize(side, visibleAnchor, contentSizeOnSide, usableBounds, arrow);

		return HasMinimumBodyLength(layout, arrow) ? layout : CalculateLayoutOverTheAnchor(visibleAnchor, contentSize, usableBounds, side);
	}

	// For a popover that the platform placed. False when no side of it faces the anchor with room for the arrow, for example when it covers the anchor
	public static bool TryCalculateLayoutOfPlacedPopover(Rect popoverBounds, Rect anchorBounds, Rect usableBounds, PopoverArrow arrow, out PopoverLayout layout)
	{
		var visibleAnchor = GetVisibleAnchor(anchorBounds, usableBounds);

		foreach (var side in sides)
		{
			if (GetDistanceToAnchor(side, popoverBounds, visibleAnchor) >= arrow.Length - measureTolerance)
			{
				layout = new PopoverLayout(side, popoverBounds, GetArrowOffset(side, visibleAnchor, popoverBounds, arrow));
				return true;
			}
		}

		layout = default;
		return false;
	}

	// A side beside the anchor can narrow the content, and text that wraps at the narrower width is taller than it was measured at the usable width
	static Size GetContentSizeOnSide(PopoverSide side, Rect visibleAnchor, Size contentSize, Rect usableBounds, PopoverArrow arrow, Func<double, Size> measureAtWidth)
	{
		var room = GetRoom(side, visibleAnchor, usableBounds, arrow);
		return IsVertical(side) || room <= 0 || room >= contentSize.Width ? contentSize : measureAtWidth(room);
	}

	// .NET MAUI limits a measured size to the space it was measured in. Content that got no taller was squeezed, not wrapped, and content as tall as the usable area can be cut
	static bool ShowsAllOfTheWrappedContent(PopoverLayout layout, Size contentSize, Rect usableBounds) =>
		layout.Bounds.Height > contentSize.Height + measureTolerance && layout.Bounds.Height < usableBounds.Height - measureTolerance;

	// A body shorter than two arrow offsets also can't draw its rounded corners beside the arrow
	static bool HasMinimumBodyLength(PopoverLayout layout, PopoverArrow arrow)
	{
		var bodyLength = IsVertical(layout.Side) ? layout.Bounds.Height : layout.Bounds.Width;
		return bodyLength >= Math.Max(minimumBodyLength, 2 * arrow.MinimumOffset);
	}

	static PopoverLayout CalculateLayoutForContentSize(PopoverSide side, Rect visibleAnchor, Size contentSize, Rect usableBounds, PopoverArrow arrow)
	{
		var isVertical = IsVertical(side);
		var room = Math.Max(0, GetRoom(side, visibleAnchor, usableBounds, arrow));

		var width = isVertical ? Math.Min(contentSize.Width, usableBounds.Width) : Math.Min(contentSize.Width, room);
		var height = isVertical ? Math.Min(contentSize.Height, room) : Math.Min(contentSize.Height, usableBounds.Height);

		var x = side switch
		{
			PopoverSide.Left => visibleAnchor.Left - arrow.Length - width,
			PopoverSide.Right => visibleAnchor.Right + arrow.Length,
			_ => visibleAnchor.Center.X - (width / 2)
		};

		var y = side switch
		{
			PopoverSide.Top => visibleAnchor.Top - arrow.Length - height,
			PopoverSide.Bottom => visibleAnchor.Bottom + arrow.Length,
			_ => visibleAnchor.Center.Y - (height / 2)
		};

		x = Clamp(x, usableBounds.Left, usableBounds.Right - width);
		y = Clamp(y, usableBounds.Top, usableBounds.Bottom - height);

		var bounds = new Rect(x, y, width, height);
		return new PopoverLayout(side, bounds, GetArrowOffset(side, visibleAnchor, bounds, arrow));
	}

	static double GetArrowOffset(PopoverSide side, Rect visibleAnchor, Rect popoverBounds, PopoverArrow arrow)
	{
		var isVertical = IsVertical(side);
		var edge = isVertical ? popoverBounds.Width : popoverBounds.Height;
		var offset = isVertical ? visibleAnchor.Center.X - popoverBounds.X : visibleAnchor.Center.Y - popoverBounds.Y;

		return edge < 2 * arrow.MinimumOffset ? edge / 2 : Clamp(offset, arrow.MinimumOffset, edge - arrow.MinimumOffset);
	}

	static double GetDistanceToAnchor(PopoverSide side, Rect popoverBounds, Rect visibleAnchor) => side switch
	{
		PopoverSide.Top => visibleAnchor.Top - popoverBounds.Bottom,
		PopoverSide.Bottom => popoverBounds.Top - visibleAnchor.Bottom,
		PopoverSide.Left => visibleAnchor.Left - popoverBounds.Right,
		_ => popoverBounds.Left - visibleAnchor.Right
	};

	static PopoverSide[] GetSidesByPreference(PopoverPlacement requestedPlacement, bool isRightToLeft)
	{
		var leading = isRightToLeft ? PopoverSide.Right : PopoverSide.Left;
		var trailing = isRightToLeft ? PopoverSide.Left : PopoverSide.Right;

		return requestedPlacement switch
		{
			PopoverPlacement.Top => [PopoverSide.Top, PopoverSide.Bottom, leading, trailing],
			PopoverPlacement.Leading => [leading, trailing, PopoverSide.Top, PopoverSide.Bottom],
			PopoverPlacement.Trailing => [trailing, leading, PopoverSide.Top, PopoverSide.Bottom],
			_ => [PopoverSide.Bottom, PopoverSide.Top, leading, trailing]
		};
	}

	static Rect GetVisibleAnchor(Rect anchorBounds, Rect usableBounds) => Rect.FromLTRB(
		Clamp(anchorBounds.Left, usableBounds.Left, usableBounds.Right),
		Clamp(anchorBounds.Top, usableBounds.Top, usableBounds.Bottom),
		Clamp(anchorBounds.Right, usableBounds.Left, usableBounds.Right),
		Clamp(anchorBounds.Bottom, usableBounds.Top, usableBounds.Bottom));

	static double GetRoom(PopoverSide side, Rect visibleAnchor, Rect usableBounds, PopoverArrow arrow) => side switch
	{
		PopoverSide.Top => visibleAnchor.Top - usableBounds.Top - arrow.Length,
		PopoverSide.Bottom => usableBounds.Bottom - visibleAnchor.Bottom - arrow.Length,
		PopoverSide.Left => visibleAnchor.Left - usableBounds.Left - arrow.Length,
		_ => usableBounds.Right - visibleAnchor.Right - arrow.Length
	};

	static bool Fits(PopoverSide side, Rect visibleAnchor, Size contentSize, Rect usableBounds, PopoverArrow arrow)
	{
		var isVertical = IsVertical(side);
		var main = isVertical ? contentSize.Height : contentSize.Width;
		var cross = isVertical ? contentSize.Width : contentSize.Height;
		var usableCross = isVertical ? usableBounds.Width : usableBounds.Height;

		return GetRoom(side, visibleAnchor, usableBounds, arrow) >= main && usableCross >= cross;
	}

	static bool IsVertical(PopoverSide side) => side is PopoverSide.Top or PopoverSide.Bottom;

	// Math.Clamp throws when the popover is wider than the usable area, where minimum > maximum
	static double Clamp(double value, double minimum, double maximum) => Math.Max(minimum, Math.Min(value, maximum));
}