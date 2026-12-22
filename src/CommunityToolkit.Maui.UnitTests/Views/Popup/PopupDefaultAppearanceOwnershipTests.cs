using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Controls.Shapes;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class PopupDefaultAppearanceOwnershipTests : BaseViewTest
{
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void PopupPage_DefaultShapeAndShadow_ArePerHost(int mode)
	{
		IPopupOptions? CreateOptions() => mode switch
		{
			0 => new PopupOptions(),
			1 => PopupOptions.Empty,
			_ => null
		};

		var first = new PopupPage(new Popup(), CreateOptions()).Content.PopupBorder;
		var second = new PopupPage(new Popup(), CreateOptions()).Content.PopupBorder;

		var firstShape = Assert.IsType<RoundRectangle>(first.StrokeShape);
		var secondShape = Assert.IsType<RoundRectangle>(second.StrokeShape);

		Assert.NotSame(firstShape, secondShape);
		Assert.NotSame(first.Shadow, second.Shadow);
		Assert.Same(first, firstShape.Parent);
		Assert.Same(first, first.Shadow.Parent);
		Assert.Same(second, secondShape.Parent);
		Assert.Same(second, second.Shadow.Parent);

		Assert.Equal(new CornerRadius(20), firstShape.CornerRadius);
		Assert.Equal(2, first.StrokeThickness);
		Assert.Equal(Colors.LightGray, ((SolidColorBrush?)first.Stroke)?.Color);
		Assert.Equal(Colors.Black, ((SolidColorBrush)first.Shadow.Brush).Color);
		Assert.Equal(new Point(20, 20), first.Shadow.Offset);
		Assert.Equal(40, first.Shadow.Radius);
		Assert.Equal(0.8f, first.Shadow.Opacity);
	}

	[Fact]
	public void PopupPage_CustomShapeAndShadow_AreUsedAsProvided()
	{
		var options = new PopupOptions
		{
			Shape = new Ellipse(),
			Shadow = new Shadow()
		};

		var border = new PopupPage(new Popup(), options).Content.PopupBorder;

		Assert.Same(options.Shape, border.StrokeShape);
		Assert.Same(options.Shadow, border.Shadow);
	}
}
