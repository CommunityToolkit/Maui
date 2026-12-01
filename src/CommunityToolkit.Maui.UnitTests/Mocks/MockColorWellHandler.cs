using CommunityToolkit.Maui.Core;
using Microsoft.Maui.Handlers;

namespace CommunityToolkit.Maui.UnitTests.Mocks;

public class MockColorWellHandler : ViewHandler<IColorWell, object>
{
	public static readonly PropertyMapper<IColorWell, MockColorWellHandler> ColorWellPropertyMapper = new(ViewMapper)
	{
		[nameof(IColorWell.SelectedColor)] = MapSelectedColor,
		[nameof(IColorWell.SupportsAlpha)] = MapSupportsAlpha,
		[nameof(IColorWell.Title)] = MapTitle,
	};

	public MockColorWellHandler() : base(ColorWellPropertyMapper)
	{
	}

	public int MapSelectedColorCount { get; private set; }

	public int MapSupportsAlphaCount { get; private set; }

	public int MapTitleCount { get; private set; }

	public void SimulateUserPickingColor(Color pickedColor) => VirtualView.SelectedColor = pickedColor;

	protected override object CreatePlatformView() => new();

	static void MapSelectedColor(MockColorWellHandler handler, IColorWell colorWell) => handler.MapSelectedColorCount++;

	static void MapSupportsAlpha(MockColorWellHandler handler, IColorWell colorWell) => handler.MapSupportsAlphaCount++;

	static void MapTitle(MockColorWellHandler handler, IColorWell colorWell) => handler.MapTitleCount++;
}