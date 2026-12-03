using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Button = Microsoft.UI.Xaml.Controls.Button;
using Flyout = Microsoft.UI.Xaml.Controls.Flyout;
using WinUIColorPicker = Microsoft.UI.Xaml.Controls.ColorPicker;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// The Windows view of a ColorPicker: a swatch button that opens the WinUI <see cref="WinUIColorPicker"/> in a flyout.
/// </summary>
public partial class MauiColorPicker : Button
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
	/// Initializes a new instance of <see cref="MauiColorPicker"/>.
	/// </summary>
	public MauiColorPicker()
	{
		Content = swatch;
		Picker = new WinUIColorPicker
		{
			IsHexInputVisible = true,
			IsColorChannelTextInputVisible = true,
		};
		Flyout = new Flyout { Content = Picker };
	}

	/// <summary>Gets the color picker that the flyout shows.</summary>
	public WinUIColorPicker Picker { get; }

	/// <summary>Shows a color in the swatch.</summary>
	/// <param name="color">The color to show.</param>
	public void UpdateSwatch(Color color)
	{
		swatch.Fill = new SolidColorBrush(color.ToWindowsColor());
	}
}