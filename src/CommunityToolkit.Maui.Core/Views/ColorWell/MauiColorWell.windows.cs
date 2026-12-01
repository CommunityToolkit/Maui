using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Button = Microsoft.UI.Xaml.Controls.Button;
using ColorPicker = Microsoft.UI.Xaml.Controls.ColorPicker;
using Flyout = Microsoft.UI.Xaml.Controls.Flyout;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// The Windows view of a ColorWell: a swatch button that opens the WinUI <see cref="ColorPicker"/> in a flyout.
/// </summary>
public partial class MauiColorWell : Button
{
	readonly Rectangle swatch = new()
	{
		Width = 24,
		Height = 24,
		RadiusX = 4,
		RadiusY = 4,
		StrokeThickness = 1,
		Stroke = new SolidColorBrush(Microsoft.UI.Colors.Gray),
	};

	/// <summary>
	/// Initializes a new instance of <see cref="MauiColorWell"/>.
	/// </summary>
	public MauiColorWell()
	{
		Content = swatch;
		Picker = new ColorPicker
		{
			IsHexInputVisible = true,
			IsColorChannelTextInputVisible = true,
		};
		Flyout = new Flyout { Content = Picker };
	}

	/// <summary>Gets the color picker that the flyout shows.</summary>
	public ColorPicker Picker { get; }

	/// <summary>Shows a color in the swatch and in the accessible description of the button.</summary>
	/// <param name="color">The color to show.</param>
	/// <param name="includeAlpha">Whether the description includes the opacity.</param>
	public void UpdateSwatch(Color color, bool includeAlpha)
	{
		swatch.Fill = new SolidColorBrush(color.ToWindowsColor());
		AutomationProperties.SetHelpText(this, ColorWellHex.Format(color, includeAlpha));
	}
}