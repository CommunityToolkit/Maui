using Microsoft.Maui.Handlers;

namespace CommunityToolkit.Maui.Core.Handlers;

public partial class ColorPickerHandler : ViewHandler<IColorPicker, object>
{
	/// <summary>Maps <see cref="IColorPicker.SupportsAlpha"/>.</summary>
	public static void MapSupportsAlpha(ColorPickerHandler handler, IColorPicker colorPicker)
	{
	}

	/// <summary>Maps <see cref="IColorPicker.Title"/>.</summary>
	public static void MapTitle(ColorPickerHandler handler, IColorPicker colorPicker)
	{
	}

	/// <summary>Maps <see cref="IColorPicker.SelectedColor"/>.</summary>
	public static void MapSelectedColor(ColorPickerHandler handler, IColorPicker colorPicker)
	{
	}

	/// <inheritdoc/>
	protected override object CreatePlatformView() => throw new NotSupportedException();
}