namespace CommunityToolkit.Maui.Views;

readonly record struct PopoverLayout(PopoverPlacement Placement, Rect Bounds);

// Platforms without a native anchored placement (Android) position the popover with this. All values are in the coordinates of the window.
static class PopoverPlacementCalculator
{
	public static PopoverLayout CalculateLayout(Rect anchorBounds, Size popoverSize, Rect windowBounds, PopoverPlacement requestedPlacement, bool isRightToLeft)
	{
		var placementsByPreference = GetPlacementsByPreference(requestedPlacement);

		var placement = placementsByPreference.FirstOrDefault(candidate => GetAvailableSpace(candidate, anchorBounds, windowBounds, isRightToLeft) >= GetRequiredSpace(candidate, popoverSize));
		if (placement is PopoverPlacement.Default)
		{
			placement = placementsByPreference.MaxBy(candidate => GetAvailableSpace(candidate, anchorBounds, windowBounds, isRightToLeft));
		}

		var availableSpace = Math.Max(0, GetAvailableSpace(placement, anchorBounds, windowBounds, isRightToLeft));
		var isVertical = placement is PopoverPlacement.Top or PopoverPlacement.Bottom;
		var width = Math.Min(popoverSize.Width, isVertical ? windowBounds.Width : availableSpace);
		var height = Math.Min(popoverSize.Height, isVertical ? availableSpace : windowBounds.Height);

		var x = placement switch
		{
			PopoverPlacement.Top or PopoverPlacement.Bottom => Clamp(anchorBounds.Center.X - (width / 2), windowBounds.Left, windowBounds.Right - width),
			_ when IsOnTheLeft(placement, isRightToLeft) => anchorBounds.Left - width,
			_ => anchorBounds.Right
		};

		var y = placement switch
		{
			PopoverPlacement.Top => anchorBounds.Top - height,
			PopoverPlacement.Bottom => anchorBounds.Bottom,
			_ => Clamp(anchorBounds.Center.Y - (height / 2), windowBounds.Top, windowBounds.Bottom - height)
		};

		return new PopoverLayout(placement, new Rect(x, y, width, height));
	}

	static PopoverPlacement[] GetPlacementsByPreference(PopoverPlacement requestedPlacement) => requestedPlacement switch
	{
		PopoverPlacement.Top => [PopoverPlacement.Top, PopoverPlacement.Bottom, PopoverPlacement.Trailing, PopoverPlacement.Leading],
		PopoverPlacement.Leading => [PopoverPlacement.Leading, PopoverPlacement.Trailing, PopoverPlacement.Bottom, PopoverPlacement.Top],
		PopoverPlacement.Trailing => [PopoverPlacement.Trailing, PopoverPlacement.Leading, PopoverPlacement.Bottom, PopoverPlacement.Top],
		_ => [PopoverPlacement.Bottom, PopoverPlacement.Top, PopoverPlacement.Trailing, PopoverPlacement.Leading]
	};

	static double GetAvailableSpace(PopoverPlacement placement, Rect anchorBounds, Rect windowBounds, bool isRightToLeft) => placement switch
	{
		PopoverPlacement.Top => anchorBounds.Top - windowBounds.Top,
		PopoverPlacement.Bottom => windowBounds.Bottom - anchorBounds.Bottom,
		_ when IsOnTheLeft(placement, isRightToLeft) => anchorBounds.Left - windowBounds.Left,
		_ => windowBounds.Right - anchorBounds.Right
	};

	static double GetRequiredSpace(PopoverPlacement placement, Size popoverSize) =>
		placement is PopoverPlacement.Top or PopoverPlacement.Bottom ? popoverSize.Height : popoverSize.Width;

	static bool IsOnTheLeft(PopoverPlacement placement, bool isRightToLeft) =>
		placement is PopoverPlacement.Leading ? !isRightToLeft : placement is PopoverPlacement.Trailing && isRightToLeft;

	// Math.Clamp throws when the popover is wider than the window, where minimum > maximum
	static double Clamp(double value, double minimum, double maximum) => Math.Max(minimum, Math.Min(value, maximum));
}
