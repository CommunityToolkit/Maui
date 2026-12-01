using CommunityToolkit.Maui.Core;
using Microsoft.Maui.Handlers;

namespace CommunityToolkit.Maui.UnitTests.Mocks;

public class MockColorWellHandler : ViewHandler<IColorWell, object>
{
	public static readonly PropertyMapper<IColorWell, MockColorWellHandler> ColorWellPropertyMapper = new(ViewMapper)
	{
		[nameof(IColorWell.Color)] = MapColor,
		[nameof(IColorWell.SupportsAlpha)] = MapSupportsAlpha,
		[nameof(IColorWell.Title)] = MapTitle,
	};

	public MockColorWellHandler() : base(ColorWellPropertyMapper)
	{
	}

	public int MapColorCount { get; private set; }

	public int MapSupportsAlphaCount { get; private set; }

	public int MapTitleCount { get; private set; }

	public void SimulateUserPickingColor(Color pickedColor) => VirtualView.Color = pickedColor;

	protected override object CreatePlatformView() => new();

	static void MapColor(MockColorWellHandler handler, IColorWell colorWell) => handler.MapColorCount++;

	static void MapSupportsAlpha(MockColorWellHandler handler, IColorWell colorWell) => handler.MapSupportsAlphaCount++;

	static void MapTitle(MockColorWellHandler handler, IColorWell colorWell) => handler.MapTitleCount++;
}