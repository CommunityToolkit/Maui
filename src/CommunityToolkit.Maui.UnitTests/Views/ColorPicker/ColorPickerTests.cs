using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.UnitTests.Mocks;
using CommunityToolkit.Maui.Views;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class ColorPickerTests : BaseViewTest
{
	[Fact]
	public void DefaultValues()
	{
		var colorPicker = new ColorPicker();

		Assert.Equal(Colors.Black, colorPicker.SelectedColor);
		Assert.True(colorPicker.SupportsAlpha);
		Assert.Null(colorPicker.Title);
		Assert.Null(colorPicker.SelectedColorChangedCommand);
	}

	[Fact]
	public void ColorBindsTwoWayByDefault()
	{
		Assert.Equal(BindingMode.TwoWay, ColorPicker.SelectedColorProperty.DefaultBindingMode);
	}

	[Fact]
	public void NullColorIsCoercedToTransparent()
	{
		var colorPicker = new ColorPicker
		{
			SelectedColor = null
		};

		Assert.Equal(Colors.Transparent, colorPicker.SelectedColor);
	}

	[Fact]
	public void HandlerMapsEveryProperty()
	{
		var colorPicker = new ColorPicker();

		var handler = CreateViewHandler<MockColorPickerHandler>(colorPicker);

		Assert.Same(handler, colorPicker.Handler);
		Assert.Equal(1, handler.MapSelectedColorCount);
		Assert.Equal(1, handler.MapSupportsAlphaCount);
		Assert.Equal(1, handler.MapTitleCount);

		colorPicker.SelectedColor = Colors.Red;
		colorPicker.SupportsAlpha = false;
		colorPicker.Title = "Accent color";

		Assert.Equal(2, handler.MapSelectedColorCount);
		Assert.Equal(2, handler.MapSupportsAlphaCount);
		Assert.Equal(2, handler.MapTitleCount);
	}

	[Fact]
	public void PickedColorUpdatesATwoWaySourceAndKeepsFollowingIt()
	{
		var viewModel = new ColorViewModel { Color = Colors.Red };
		var colorPicker = new ColorPicker { BindingContext = viewModel };
		colorPicker.SetBinding(ColorPicker.SelectedColorProperty, static (ColorViewModel source) => source.Color);
		var handler = CreateViewHandler<MockColorPickerHandler>(colorPicker);

		handler.SimulateUserPickingColor(Colors.Blue);
		Assert.Equal(Colors.Blue, viewModel.Color);

		viewModel.Color = Colors.Green;
		Assert.Equal(Colors.Green, colorPicker.SelectedColor);
	}

	[Fact]
	public void PickedColorDoesNotStopOneWayBindingUpdates()
	{
		var viewModel = new ColorViewModel { Color = Colors.Red };
		var colorPicker = new ColorPicker { BindingContext = viewModel };
		colorPicker.SetBinding(ColorPicker.SelectedColorProperty, static (ColorViewModel source) => source.Color, BindingMode.OneWay);
		var handler = CreateViewHandler<MockColorPickerHandler>(colorPicker);

		handler.SimulateUserPickingColor(Colors.Blue);
		Assert.Equal(Colors.Blue, colorPicker.SelectedColor);

		viewModel.Color = Colors.Green;
		Assert.Equal(Colors.Green, colorPicker.SelectedColor);
	}

	[Fact]
	public void PickedColorDoesNotStopStyleUpdates()
	{
		var colorPicker = new ColorPicker
		{
			Style = CreateColorStyle(Colors.Red),
		};
		var handler = CreateViewHandler<MockColorPickerHandler>(colorPicker);

		handler.SimulateUserPickingColor(Colors.Blue);
		Assert.Equal(Colors.Blue, colorPicker.SelectedColor);

		colorPicker.Style = CreateColorStyle(Colors.Green);
		Assert.Equal(Colors.Green, colorPicker.SelectedColor);
	}

	[Fact]
	public void SelectedColorChangedIsRaisedWithTheOldAndNewColors()
	{
		var colorPicker = new ColorPicker { SelectedColor = Colors.Red };
		SelectedColorChangedEventArgs? receivedArgs = null;
		object? receivedSender = null;
		colorPicker.SelectedColorChanged += (sender, args) =>
		{
			receivedSender = sender;
			receivedArgs = args;
		};

		colorPicker.SelectedColor = Colors.Blue;

		Assert.Same(colorPicker, receivedSender);
		Assert.NotNull(receivedArgs);
		Assert.Equal(Colors.Red, receivedArgs.OldColor);
		Assert.Equal(Colors.Blue, receivedArgs.NewColor);
	}

	[Fact]
	public void SelectedColorChangedIsNotRaisedWhenTheColorDoesNotChange()
	{
		var colorPicker = new ColorPicker { SelectedColor = Colors.Red };
		var selectedColorChangedCount = 0;
		colorPicker.SelectedColorChanged += (_, _) => selectedColorChangedCount++;

		colorPicker.SelectedColor = Colors.Red;

		Assert.Equal(0, selectedColorChangedCount);
	}

	[Fact]
	public void SelectedColorChangedCommandIsExecutedWithTheNewColor()
	{
		Color? executedColor = null;
		var colorPicker = new ColorPicker
		{
			SelectedColorChangedCommand = new Command<Color>(color => executedColor = color)
		};

		colorPicker.SelectedColor = Colors.Green;

		Assert.Equal(Colors.Green, executedColor);
	}

	[Fact]
	public void SelectedColorChangedCommandIsNotExecutedWhenItCannotExecute()
	{
		var executionCount = 0;
		var colorPicker = new ColorPicker
		{
			SelectedColorChangedCommand = new Command<Color>(_ => executionCount++, _ => false)
		};

		colorPicker.SelectedColor = Colors.Green;

		Assert.Equal(0, executionCount);
	}

	[Fact]
	public void ColorPickedByTheUserUpdatesTheBoundSource()
	{
		var source = new ColorSource { Color = Colors.Red };
		var colorPicker = new ColorPicker { BindingContext = source };
		colorPicker.SetBinding(ColorPicker.SelectedColorProperty, static (ColorSource source) => source.Color);
		var handler = CreateViewHandler<MockColorPickerHandler>(colorPicker);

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

		Assert.True(ColorPickerHandler.AreEquivalent(colorShownAsByte63, Color.FromRgb(63, 0, 0)));
		Assert.False(ColorPickerHandler.AreEquivalent(colorShownAsByte63, Color.FromRgb(64, 0, 0)));
	}

	static Style CreateColorStyle(Color color) => new(typeof(ColorPicker))
	{
		Setters = { new Setter { Property = ColorPicker.SelectedColorProperty, Value = color } },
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