using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;

namespace CommunityToolkit.Maui.Core.Handlers;

public partial class ColorPickerHandler : ViewHandler<IColorPicker, UIColorWell>
{
	readonly ColorPickerProxy proxy = new();

	/// <summary>Maps <see cref="IColorPicker.SupportsAlpha"/>.</summary>
	public static void MapSupportsAlpha(ColorPickerHandler handler, IColorPicker colorPicker)
	{
		handler.PlatformView.SupportsAlpha = colorPicker.SupportsAlpha;
	}

	/// <summary>Maps <see cref="IColorPicker.Title"/>.</summary>
	public static void MapTitle(ColorPickerHandler handler, IColorPicker colorPicker)
	{
		handler.PlatformView.Title = colorPicker.Title;
		handler.UpdateAccessibilityDefaults(colorPicker);
	}

	/// <summary>Maps <see cref="IColorPicker.SelectedColor"/>.</summary>
	public static void MapSelectedColor(ColorPickerHandler handler, IColorPicker colorPicker)
	{
		if (handler.PlatformView.SelectedColor is UIColor selectedColor && AreEquivalent(ToColor(selectedColor, true), colorPicker.SelectedColor))
		{
			return;
		}

		handler.PlatformView.SelectedColor = colorPicker.SelectedColor.ToPlatform();
	}

	/// <inheritdoc/>
	protected override UIColorWell CreatePlatformView() => new();

	/// <inheritdoc/>
	protected override void ConnectHandler(UIColorWell platformView)
	{
		base.ConnectHandler(platformView);
		proxy.Connect(this, platformView);
	}

	/// <inheritdoc/>
	protected override void DisconnectHandler(UIColorWell platformView)
	{
		proxy.Disconnect(platformView);
		base.DisconnectHandler(platformView);
	}

	static Color ToColor(UIColor platformColor, bool supportsAlpha)
	{
		// UIColorPickerViewController can return extended sRGB components outside of 0 to 1 for wide gamut (Display P3) colors
		platformColor.GetRGBA(out var red, out var green, out var blue, out var alpha);
		return ClampToStandardRange((float)red, (float)green, (float)blue, (float)alpha, supportsAlpha);
	}

	partial void UpdateAccessibilityDefaults(IColorPicker colorPicker)
	{
		PlatformView.AccessibilityLabel = GetAccessibleName(colorPicker);
	}

	// Subscribing a handler method to UIColorWell.ValueChanged would make the UIColorWell keep the handler, and the view, alive. The proxy reads
	// the handler's current VirtualView on each event, because .NET MAUI can give the handler another view without connecting it again.
	sealed class ColorPickerProxy
	{
		WeakReference<ColorPickerHandler>? handlerReference;

		public void Connect(ColorPickerHandler handler, UIColorWell platformView)
		{
			handlerReference = new(handler);
			platformView.ValueChanged += OnValueChanged;
		}

		public void Disconnect(UIColorWell platformView)
		{
			platformView.ValueChanged -= OnValueChanged;
			handlerReference = null;
		}

		void OnValueChanged(object? sender, EventArgs e)
		{
			if (sender is UIColorWell { SelectedColor: UIColor selectedColor }
				&& handlerReference?.TryGetTarget(out var handler) is true
				&& ((IElementHandler)handler).VirtualView is IColorPicker virtualView)
			{
				UpdateVirtualViewColor(virtualView, ToColor(selectedColor, virtualView.SupportsAlpha));
			}
		}
	}
}