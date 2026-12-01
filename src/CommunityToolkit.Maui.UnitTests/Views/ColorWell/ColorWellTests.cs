using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Handlers;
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
	public void PickedColorUpdatesATwoWaySourceAndKeepsFollowingIt()
	{
		var viewModel = new ColorViewModel { Color = Colors.Red };
		var colorWell = new ColorWell { BindingContext = viewModel };
		colorWell.SetBinding(ColorWell.ColorProperty, static (ColorViewModel source) => source.Color);
		var handler = CreateViewHandler<MockColorWellHandler>(colorWell);

		handler.SimulateUserPickingColor(Colors.Blue);
		Assert.Equal(Colors.Blue, viewModel.Color);

		viewModel.Color = Colors.Green;
		Assert.Equal(Colors.Green, colorWell.Color);
	}

	[Fact]
	public void PickedColorDoesNotStopOneWayBindingUpdates()
	{
		var viewModel = new ColorViewModel { Color = Colors.Red };
		var colorWell = new ColorWell { BindingContext = viewModel };
		colorWell.SetBinding(ColorWell.ColorProperty, static (ColorViewModel source) => source.Color, BindingMode.OneWay);
		var handler = CreateViewHandler<MockColorWellHandler>(colorWell);

		handler.SimulateUserPickingColor(Colors.Blue);
		Assert.Equal(Colors.Blue, colorWell.Color);

		viewModel.Color = Colors.Green;
		Assert.Equal(Colors.Green, colorWell.Color);
	}

	[Fact]
	public void PickedColorDoesNotStopStyleUpdates()
	{
		var colorWell = new ColorWell
		{
			Style = CreateColorStyle(Colors.Red),
		};
		var handler = CreateViewHandler<MockColorWellHandler>(colorWell);

		handler.SimulateUserPickingColor(Colors.Blue);
		Assert.Equal(Colors.Blue, colorWell.Color);

		colorWell.Style = CreateColorStyle(Colors.Green);
		Assert.Equal(Colors.Green, colorWell.Color);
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

	[Fact]
	public void ColorsAreEquivalentOnAndroidAndWindowsOnlyWhenTheirTruncatedBytesAreEqual()
	{
		var colorShownAsByte63 = new Color(0.25f, 0f, 0f);

		Assert.True(ColorWellHandler.AreEquivalent(colorShownAsByte63, Color.FromRgb(63, 0, 0)));
		Assert.False(ColorWellHandler.AreEquivalent(colorShownAsByte63, Color.FromRgb(64, 0, 0)));
	}

	static Style CreateColorStyle(Color color) => new(typeof(ColorWell))
	{
		Setters = { new Setter { Property = ColorWell.ColorProperty, Value = color } },
	};

	internal sealed class ColorViewModel : BindableObject
	{
		public static readonly BindableProperty ColorProperty = BindableProperty.Create(nameof(Color), typeof(Color), typeof(ColorViewModel), Colors.Black);

		public Color Color
		{
			get => (Color)GetValue(ColorProperty);
			set => SetValue(ColorProperty, value);
		}
	}
}