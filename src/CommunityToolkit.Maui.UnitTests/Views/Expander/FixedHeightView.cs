namespace CommunityToolkit.Maui.UnitTests.Views;

// Without a handler a view measures Size.Zero, so this one reports the height it was given, plus its margin as .NET MAUI's own measure does
sealed class FixedHeightView(double height) : View
{
	const double defaultWidth = 300;

	protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
	{
		var width = double.IsFinite(widthConstraint) ? widthConstraint : defaultWidth;
		DesiredSize = new Size(width, height + Margin.VerticalThickness);

		return DesiredSize;
	}
}
