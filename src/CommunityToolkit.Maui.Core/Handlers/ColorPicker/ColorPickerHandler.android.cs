using CommunityToolkit.Maui.Core.Views;
using Microsoft.Maui.Handlers;

namespace CommunityToolkit.Maui.Core.Handlers;

public partial class ColorPickerHandler : ViewHandler<IColorPicker, MauiColorPicker>
{
	/// <summary>Maps <see cref="IColorPicker.SupportsAlpha"/>.</summary>
	public static void MapSupportsAlpha(ColorPickerHandler handler, IColorPicker colorPicker)
	{
		handler.PlatformView.SupportsAlpha = colorPicker.SupportsAlpha;
	}

	/// <summary>Maps <see cref="IColorPicker.Title"/>.</summary>
	public static void MapTitle(ColorPickerHandler handler, IColorPicker colorPicker)
	{
		handler.PlatformView.Title = colorPicker.Title;
	}

	/// <summary>Maps <see cref="IColorPicker.SelectedColor"/>.</summary>
	public static void MapSelectedColor(ColorPickerHandler handler, IColorPicker colorPicker)
	{
		handler.PlatformView.SelectedColor = colorPicker.SelectedColor;
	}

	/// <inheritdoc/>
	protected override MauiColorPicker CreatePlatformView()
	{
		if (MauiContext?.Context is null)
		{
			throw new InvalidOperationException("Android Context is null, please ensure your MauiApplication is initialized.");
		}

		return new MauiColorPicker(MauiContext.Context);
	}

	/// <inheritdoc/>
	protected override void ConnectHandler(MauiColorPicker platformView)
	{
		base.ConnectHandler(platformView);
		platformView.ColorPicked += OnColorPicked;
	}

	/// <inheritdoc/>
	protected override void DisconnectHandler(MauiColorPicker platformView)
	{
		platformView.ColorPicked -= OnColorPicked;

		// .NET MAUI doesn't dispose the platform view when it disconnects the handler, and an open dialog could no longer update the ColorPicker
		platformView.DismissPickerDialog();

		base.DisconnectHandler(platformView);
	}

	partial void UpdateAccessibilityDefaults(IColorPicker colorPicker)
	{
		PlatformView.SemanticDescription = colorPicker.Semantics?.Description;
		PlatformView.SemanticHint = colorPicker.Semantics?.Hint;
	}

	void OnColorPicked(object? sender, Color pickedColor)
	{
		if (VirtualView is IColorPicker colorPicker)
		{
			var color = colorPicker.SupportsAlpha ? pickedColor : pickedColor.WithAlpha(1f);
			UpdateVirtualViewColor(colorPicker, color);
		}
	}
}