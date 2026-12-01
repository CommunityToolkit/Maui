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

		Assert.Equal(Colors.Black, colorWell.SelectedColor);
		Assert.True(colorWell.SupportsAlpha);
		Assert.Null(colorWell.Title);
		Assert.Null(colorWell.SelectedColorChangedCommand);
	}

	[Fact]
	public void ColorBindsTwoWayByDefault()
	{
		Assert.Equal(BindingMode.TwoWay, ColorWell.SelectedColorProperty.DefaultBindingMode);
	}

	[Fact]
	public void NullColorIsCoercedToTransparent()
	{
		var colorWell = new ColorWell
		{
			SelectedColor = null
		};

		Assert.Equal(Colors.Transparent, colorWell.SelectedColor);
	}

	[Fact]
	public void HandlerMapsEveryProperty()
	{
		var colorWell = new ColorWell();

		var handler = CreateViewHandler<MockColorWellHandler>(colorWell);

		Assert.Same(handler, colorWell.Handler);
		Assert.Equal(1, handler.MapSelectedColorCount);
		Assert.Equal(1, handler.MapSupportsAlphaCount);
		Assert.Equal(1, handler.MapTitleCount);

		colorWell.SelectedColor = Colors.Red;
		colorWell.SupportsAlpha = false;
		colorWell.Title = "Accent color";

		Assert.Equal(2, handler.MapSelectedColorCount);
		Assert.Equal(2, handler.MapSupportsAlphaCount);
		Assert.Equal(2, handler.MapTitleCount);
	}

	[Fact]
	public void PickedColorUpdatesATwoWaySourceAndKeepsFollowingIt()
	{
		var viewModel = new ColorViewModel { Color = Colors.Red };
		var colorWell = new ColorWell { BindingContext = viewModel };
		colorWell.SetBinding(ColorWell.SelectedColorProperty, static (ColorViewModel source) => source.Color);
		var handler = CreateViewHandler<MockColorWellHandler>(colorWell);

		handler.SimulateUserPickingColor(Colors.Blue);
		Assert.Equal(Colors.Blue, viewModel.Color);

		viewModel.Color = Colors.Green;
		Assert.Equal(Colors.Green, colorWell.SelectedColor);
	}

	[Fact]
	public void PickedColorDoesNotStopOneWayBindingUpdates()
	{
		var viewModel = new ColorViewModel { Color = Colors.Red };
		var colorWell = new ColorWell { BindingContext = viewModel };
		colorWell.SetBinding(ColorWell.SelectedColorProperty, static (ColorViewModel source) => source.Color, BindingMode.OneWay);
		var handler = CreateViewHandler<MockColorWellHandler>(colorWell);

		handler.SimulateUserPickingColor(Colors.Blue);
		Assert.Equal(Colors.Blue, colorWell.SelectedColor);

		viewModel.Color = Colors.Green;
		Assert.Equal(Colors.Green, colorWell.SelectedColor);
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
		Assert.Equal(Colors.Blue, colorWell.SelectedColor);

		colorWell.Style = CreateColorStyle(Colors.Green);
		Assert.Equal(Colors.Green, colorWell.SelectedColor);
	}

	[Fact]
	public void SelectedColorChangedIsRaisedWithTheOldAndNewColors()
	{
		var colorWell = new ColorWell { SelectedColor = Colors.Red };
		SelectedColorChangedEventArgs? receivedArgs = null;
		object? receivedSender = null;
		colorWell.SelectedColorChanged += (sender, args) =>
		{
			receivedSender = sender;
			receivedArgs = args;
		};

		colorWell.SelectedColor = Colors.Blue;

		Assert.Same(colorWell, receivedSender);
		Assert.NotNull(receivedArgs);
		Assert.Equal(Colors.Red, receivedArgs.OldColor);
		Assert.Equal(Colors.Blue, receivedArgs.NewColor);
	}

	[Fact]
	public void SelectedColorChangedIsNotRaisedWhenTheColorDoesNotChange()
	{
		var colorWell = new ColorWell { SelectedColor = Colors.Red };
		var selectedColorChangedCount = 0;
		colorWell.SelectedColorChanged += (_, _) => selectedColorChangedCount++;

		colorWell.SelectedColor = Colors.Red;

		Assert.Equal(0, selectedColorChangedCount);
	}

	[Fact]
	public void SelectedColorChangedCommandIsExecutedWithTheNewColor()
	{
		Color? executedColor = null;
		var colorWell = new ColorWell
		{
			SelectedColorChangedCommand = new Command<Color>(color => executedColor = color)
		};

		colorWell.SelectedColor = Colors.Green;

		Assert.Equal(Colors.Green, executedColor);
	}

	[Fact]
	public void SelectedColorChangedCommandIsNotExecutedWhenItCannotExecute()
	{
		var executionCount = 0;
		var colorWell = new ColorWell
		{
			SelectedColorChangedCommand = new Command<Color>(_ => executionCount++, _ => false)
		};

		colorWell.SelectedColor = Colors.Green;

		Assert.Equal(0, executionCount);
	}

	[Fact]
	public void ColorPickedByTheUserUpdatesTheBoundSource()
	{
		var source = new ColorSource { Color = Colors.Red };
		var colorWell = new ColorWell { BindingContext = source };
		colorWell.SetBinding(ColorWell.SelectedColorProperty, static (ColorSource source) => source.Color);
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
		Setters = { new Setter { Property = ColorWell.SelectedColorProperty, Value = color } },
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