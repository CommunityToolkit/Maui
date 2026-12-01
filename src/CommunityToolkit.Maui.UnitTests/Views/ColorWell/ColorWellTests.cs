using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.UnitTests.Mocks;
using CommunityToolkit.Maui.Views;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class ColorWellTests : BaseViewTest
{
	[Fact]
	public void DefaultValues()
	{
		var colorWell = new ColorWell();

		Assert.Equal(Colors.Black, colorWell.Color);
		Assert.True(colorWell.SupportsAlpha);
		Assert.Null(colorWell.Title);
		Assert.Null(colorWell.ColorChangedCommand);
	}

	[Fact]
	public void ColorBindsTwoWayByDefault()
	{
		Assert.Equal(BindingMode.TwoWay, ColorWell.ColorProperty.DefaultBindingMode);
	}

	[Fact]
	public void NullColorIsCoercedToTransparent()
	{
		var colorWell = new ColorWell
		{
			Color = null
		};

		Assert.Equal(Colors.Transparent, colorWell.Color);
	}

	[Fact]
	public void HandlerMapsEveryProperty()
	{
		var colorWell = new ColorWell();

		var handler = CreateViewHandler<MockColorWellHandler>(colorWell);

		Assert.Same(handler, colorWell.Handler);
		Assert.Equal(1, handler.MapColorCount);
		Assert.Equal(1, handler.MapSupportsAlphaCount);
		Assert.Equal(1, handler.MapTitleCount);

		colorWell.Color = Colors.Red;
		colorWell.SupportsAlpha = false;
		colorWell.Title = "Accent color";

		Assert.Equal(2, handler.MapColorCount);
		Assert.Equal(2, handler.MapSupportsAlphaCount);
		Assert.Equal(2, handler.MapTitleCount);
	}

	[Fact]
	public void ColorChangedIsRaisedWithTheOldAndNewColors()
	{
		var colorWell = new ColorWell { Color = Colors.Red };
		ColorChangedEventArgs? receivedArgs = null;
		object? receivedSender = null;
		colorWell.ColorChanged += (sender, args) =>
		{
			receivedSender = sender;
			receivedArgs = args;
		};

		colorWell.Color = Colors.Blue;

		Assert.Same(colorWell, receivedSender);
		Assert.NotNull(receivedArgs);
		Assert.Equal(Colors.Red, receivedArgs.OldColor);
		Assert.Equal(Colors.Blue, receivedArgs.NewColor);
	}

	[Fact]
	public void ColorChangedIsNotRaisedWhenTheColorDoesNotChange()
	{
		var colorWell = new ColorWell { Color = Colors.Red };
		var colorChangedCount = 0;
		colorWell.ColorChanged += (_, _) => colorChangedCount++;

		colorWell.Color = Colors.Red;

		Assert.Equal(0, colorChangedCount);
	}

	[Fact]
	public void ColorChangedCommandIsExecutedWithTheNewColor()
	{
		Color? executedColor = null;
		var colorWell = new ColorWell
		{
			ColorChangedCommand = new Command<Color>(color => executedColor = color)
		};

		colorWell.Color = Colors.Green;

		Assert.Equal(Colors.Green, executedColor);
	}

	[Fact]
	public void ColorChangedCommandIsNotExecutedWhenItCannotExecute()
	{
		var executionCount = 0;
		var colorWell = new ColorWell
		{
			ColorChangedCommand = new Command<Color>(_ => executionCount++, _ => false)
		};

		colorWell.Color = Colors.Green;

		Assert.Equal(0, executionCount);
	}

	[Fact]
	public void ColorPickedByTheUserUpdatesTheBoundSource()
	{
		var source = new ColorSource { Color = Colors.Red };
		var colorWell = new ColorWell { BindingContext = source };
		colorWell.SetBinding(ColorWell.ColorProperty, static (ColorSource source) => source.Color);
		var handler = CreateViewHandler<MockColorWellHandler>(colorWell);

		handler.SimulateUserPickingColor(Colors.Orange);

		Assert.Equal(Colors.Orange, source.Color);
	}

	internal sealed class ColorSource
	{
		public Color Color { get; set; } = Colors.Black;
	}
}