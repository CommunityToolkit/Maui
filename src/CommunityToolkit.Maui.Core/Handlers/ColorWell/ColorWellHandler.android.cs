using CommunityToolkit.Maui.Core.Views;
using Microsoft.Maui.Handlers;

namespace CommunityToolkit.Maui.Core.Handlers;

public partial class ColorWellHandler : ViewHandler<IColorWell, MauiColorWell>
{
	/// <summary>Maps <see cref="IColorWell.SupportsAlpha"/>.</summary>
	public static void MapSupportsAlpha(ColorWellHandler handler, IColorWell colorWell)
	{
		handler.PlatformView.SupportsAlpha = colorWell.SupportsAlpha;
	}

	/// <summary>Maps <see cref="IColorWell.Title"/>.</summary>
	public static void MapTitle(ColorWellHandler handler, IColorWell colorWell)
	{
		handler.PlatformView.Title = colorWell.Title;
	}

	/// <summary>Maps <see cref="IColorWell.SelectedColor"/>.</summary>
	public static void MapSelectedColor(ColorWellHandler handler, IColorWell colorWell)
	{
		handler.PlatformView.SelectedColor = colorWell.SelectedColor;
	}

	/// <inheritdoc/>
	protected override MauiColorWell CreatePlatformView()
	{
		if (MauiContext?.Context is null)
		{
			throw new InvalidOperationException("Android Context is null, please ensure your MauiApplication is initialized.");
		}

		return new MauiColorWell(MauiContext.Context);
	}

	/// <inheritdoc/>
	protected override void ConnectHandler(MauiColorWell platformView)
	{
		base.ConnectHandler(platformView);
		platformView.ColorPicked += OnColorPicked;
	}

	/// <inheritdoc/>
	protected override void DisconnectHandler(MauiColorWell platformView)
	{
		platformView.ColorPicked -= OnColorPicked;

		// .NET MAUI doesn't dispose the platform view when it disconnects the handler, and an open dialog could no longer update the ColorWell
		platformView.DismissPickerDialog();

		base.DisconnectHandler(platformView);
	}

	partial void UpdateAccessibilityDefaults(IColorWell colorWell)
	{
		PlatformView.SemanticDescription = colorWell.Semantics?.Description;
		PlatformView.SemanticHint = colorWell.Semantics?.Hint;
	}

	void OnColorPicked(object? sender, Color pickedColor)
	{
		if (VirtualView is IColorWell colorWell)
		{
			var color = colorWell.SupportsAlpha ? pickedColor : pickedColor.WithAlpha(1f);
			UpdateVirtualViewColor(colorWell, color);
		}
	}
}