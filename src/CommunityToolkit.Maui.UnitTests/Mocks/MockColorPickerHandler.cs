using CommunityToolkit.Maui.Core;
using Microsoft.Maui.Handlers;

namespace CommunityToolkit.Maui.UnitTests.Mocks;

public class MockColorPickerHandler : ViewHandler<IColorPicker, object>
{
	public static readonly PropertyMapper<IColorPicker, MockColorPickerHandler> ColorPickerPropertyMapper = new(ViewMapper)
	{
		[nameof(IColorPicker.SelectedColor)] = MapSelectedColor,
		[nameof(IColorPicker.SupportsAlpha)] = MapSupportsAlpha,
		[nameof(IColorPicker.Title)] = MapTitle,
	};

	public MockColorPickerHandler() : base(ColorPickerPropertyMapper)
	{
	}

	public int MapSelectedColorCount { get; private set; }

	public int MapSupportsAlphaCount { get; private set; }

	public int MapTitleCount { get; private set; }

	public void SimulateUserPickingColor(Color pickedColor) => VirtualView.SelectedColor = pickedColor;

	protected override object CreatePlatformView() => new();

	static void MapSelectedColor(MockColorPickerHandler handler, IColorPicker colorPicker) => handler.MapSelectedColorCount++;

	static void MapSupportsAlpha(MockColorPickerHandler handler, IColorPicker colorPicker) => handler.MapSupportsAlphaCount++;

	static void MapTitle(MockColorPickerHandler handler, IColorPicker colorPicker) => handler.MapTitleCount++;
}