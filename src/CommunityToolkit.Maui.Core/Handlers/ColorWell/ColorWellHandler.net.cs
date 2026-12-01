using Microsoft.Maui.Handlers;

namespace CommunityToolkit.Maui.Core.Handlers;

public partial class ColorWellHandler : ViewHandler<IColorWell, object>
{
	/// <summary>Maps <see cref="IColorWell.SupportsAlpha"/>.</summary>
	public static void MapSupportsAlpha(ColorWellHandler handler, IColorWell colorWell)
	{
	}

	/// <summary>Maps <see cref="IColorWell.Title"/>.</summary>
	public static void MapTitle(ColorWellHandler handler, IColorWell colorWell)
	{
	}

	/// <summary>Maps <see cref="IColorWell.SelectedColor"/>.</summary>
	public static void MapSelectedColor(ColorWellHandler handler, IColorWell colorWell)
	{
	}

	/// <inheritdoc/>
	protected override object CreatePlatformView() => throw new NotSupportedException();
}