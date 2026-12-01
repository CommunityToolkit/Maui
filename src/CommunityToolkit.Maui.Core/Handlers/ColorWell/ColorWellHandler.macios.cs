using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;

namespace CommunityToolkit.Maui.Core.Handlers;

public partial class ColorWellHandler : ViewHandler<IColorWell, UIColorWell>
{
	readonly ColorWellProxy proxy = new();

	/// <summary>Maps <see cref="IColorWell.SupportsAlpha"/>.</summary>
	public static void MapSupportsAlpha(ColorWellHandler handler, IColorWell colorWell)
	{
		handler.PlatformView.SupportsAlpha = colorWell.SupportsAlpha;
	}

	/// <summary>Maps <see cref="IColorWell.Title"/>.</summary>
	public static void MapTitle(ColorWellHandler handler, IColorWell colorWell)
	{
		handler.PlatformView.Title = colorWell.Title;
		handler.UpdateAccessibilityDefaults(colorWell);
	}

	/// <summary>Maps <see cref="IColorWell.SelectedColor"/>.</summary>
	public static void MapSelectedColor(ColorWellHandler handler, IColorWell colorWell)
	{
		if (handler.PlatformView.SelectedColor is UIColor selectedColor && AreEquivalent(ToColor(selectedColor, true), colorWell.SelectedColor))
		{
			return;
		}

		handler.PlatformView.SelectedColor = colorWell.SelectedColor.ToPlatform();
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

	partial void UpdateAccessibilityDefaults(IColorWell colorWell)
	{
		PlatformView.AccessibilityLabel = GetAccessibleName(colorWell);
	}

	// Subscribing a handler method to UIColorWell.ValueChanged would make the UIColorWell keep the handler, and the view, alive. The proxy reads
	// the handler's current VirtualView on each event, because .NET MAUI can give the handler another view without connecting it again.
	sealed class ColorWellProxy
	{
		WeakReference<ColorWellHandler>? handlerReference;

		public void Connect(ColorWellHandler handler, UIColorWell platformView)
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
				&& ((IElementHandler)handler).VirtualView is IColorWell virtualView)
			{
				UpdateVirtualViewColor(virtualView, ToColor(selectedColor, virtualView.SupportsAlpha));
			}
		}
	}
}