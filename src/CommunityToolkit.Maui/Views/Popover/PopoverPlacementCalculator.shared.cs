using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Views;

// The physical side of the anchor where the popover body sits
enum PopoverSide
{
	Top,
	Bottom,
	Left,
	Right
}

// Length: how far the arrow sticks out toward the anchor. MinimumOffset: corner radius plus half the arrow base
readonly record struct PopoverArrow(double Length, double MinimumOffset);

// Bounds: the body without the arrow. ArrowOffset: from Bounds.Left (Top and Bottom) or Bounds.Top (Left and Right) to the centre line of the arrow
readonly record struct PopoverLayout(PopoverSide Side, Rect Bounds, double ArrowOffset);

// Platforms without a native anchored placement (Android) and the arrow-aware Apple presentation position the popover with this. All values are in DIPs, in the coordinates of the window
static class PopoverPlacementCalculator
{
	public static PopoverLayout CalculateLayout(Rect anchorBounds, Size contentSize, Rect usableBounds, PopoverPlacement requestedPlacement, bool isRightToLeft, PopoverArrow arrow)
	{
		var sidesByPreference = GetSidesByPreference(requestedPlacement, isRightToLeft);
		var visibleAnchor = GetVisibleAnchor(anchorBounds, usableBounds);

		foreach (var side in sidesByPreference)
		{
			if (Fits(side, visibleAnchor, contentSize, usableBounds, arrow))
			{
				return CalculateLayoutOnSide(side, anchorBounds, contentSize, usableBounds, arrow);
			}
		}

		var sideThatShowsTheMost = GetSideThatShowsTheMost(sidesByPreference, visibleAnchor, contentSize, usableBounds, arrow);
		return CalculateLayoutOnSide(sideThatShowsTheMost, anchorBounds, contentSize, usableBounds, arrow);
	}

	// Used while open when the side must not change
	public static PopoverLayout CalculateLayoutOnSide(PopoverSide side, Rect anchorBounds, Size contentSize, Rect usableBounds, PopoverArrow arrow)
	{
		var visibleAnchor = GetVisibleAnchor(anchorBounds, usableBounds);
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

		var edge = isVertical ? width : height;
		var offset = isVertical ? visibleAnchor.Center.X - x : visibleAnchor.Center.Y - y;
		offset = edge < 2 * arrow.MinimumOffset ? edge / 2 : Clamp(offset, arrow.MinimumOffset, edge - arrow.MinimumOffset);

		return new PopoverLayout(side, new Rect(x, y, width, height), offset);
	}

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

	// The part of the anchor inside the usable area, or an edge segment of it when the anchor is outside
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

	static PopoverSide GetSideThatShowsTheMost(PopoverSide[] sidesByPreference, Rect visibleAnchor, Size contentSize, Rect usableBounds, PopoverArrow arrow)
	{
		var bestSide = sidesByPreference[0];
		var largestArea = double.NegativeInfinity;

		foreach (var side in sidesByPreference)
		{
			var isVertical = IsVertical(side);
			var main = isVertical ? contentSize.Height : contentSize.Width;
			var cross = isVertical ? contentSize.Width : contentSize.Height;
			var usableCross = isVertical ? usableBounds.Width : usableBounds.Height;
			var shrunkArea = Math.Min(main, Math.Max(0, GetRoom(side, visibleAnchor, usableBounds, arrow))) * Math.Min(cross, usableCross);

			// A later side must show more, so ties keep the preference order
			if (shrunkArea > largestArea)
			{
				largestArea = shrunkArea;
				bestSide = side;
			}
		}

		return bestSide;
	}

	static bool IsVertical(PopoverSide side) => side is PopoverSide.Top or PopoverSide.Bottom;

	// Math.Clamp throws when the popover is wider than the usable area, where minimum > maximum
	static double Clamp(double value, double minimum, double maximum) => Math.Max(minimum, Math.Min(value, maximum));
}
