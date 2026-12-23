using System.Diagnostics.CodeAnalysis;
using System.Windows.Input;
using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Views;

/// <summary>
/// A compact control that shows a color and lets the user pick another one with the color picker of the platform.
/// </summary>
/// <remarks>
/// On iOS and Mac Catalyst it is a <c>UIColorWell</c>, on Windows a button that opens the WinUI <c>ColorPicker</c> in a flyout, and on Android a
/// button that opens a dialog with labeled sliders and a hexadecimal value.
/// <para>
/// The system color picker of iOS and Mac Catalyst can return wide color gamut (Display P3) colors, whose components can fall outside the 0 to 1
/// range of <see cref="Color"/>: the control clamps them to that range. On Android, the dialog labels its sliders and its hexadecimal field in English.
/// </para>
/// <para>
/// WinUI also has a <c>ColorPicker</c>, in <c>Microsoft.UI.Xaml.Controls</c>: in a Windows-specific file that imports both namespaces, qualify
/// the name or add a <c>using</c> alias.
/// </para>
/// </remarks>
public partial class ColorPicker : View, IColorPicker
{
	readonly WeakEventManager weakEventManager = new();

	/// <summary>Occurs when <see cref="SelectedColor"/> changes, whether the user picked a color or the app set it.</summary>
	/// <remarks>
	/// While the user drags in the color picker of iOS, Mac Catalyst or Windows, it occurs for every intermediate color. On Android, the color
	/// that the user picks reaches <see cref="SelectedColor"/> only when they tap OK in the dialog.
	/// </remarks>
	public event EventHandler<SelectedColorChangedEventArgs> SelectedColorChanged
	{
		add => weakEventManager.AddEventHandler(value);
		remove => weakEventManager.RemoveEventHandler(value);
	}

	/// <summary>
	/// Gets or sets the selected color. It binds two-way by default, and the default is <see cref="Colors.Black"/>.
	/// </summary>
	/// <remarks>
	/// This uses a non-nullable <see cref="Color"/>. A <see langword="null"/> value will be converted to <see cref="Colors.Transparent"/>.
	/// A color that the user picks doesn't replace the binding or the <see cref="Microsoft.Maui.Controls.Style"/> that set <see cref="SelectedColor"/>: later
	/// changes of the source or of the style still update the control.
	/// </remarks>
	[AllowNull]
	[BindableProperty(DefaultBindingMode = BindingMode.TwoWay, PropertyChangedMethodName = nameof(OnSelectedColorPropertyChanged), CoerceValueMethodName = nameof(CoerceColorToTransparent))]
	public partial Color SelectedColor { get; set; } = ColorPickerDefaults.SelectedColor;

	/// <summary>
	/// Gets or sets whether the user can choose the opacity of the color. The default is <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// When it is <see langword="false"/>, the color that the user picks is opaque, while a translucent color that the app sets stays translucent
	/// until the user picks another color. The hexadecimal field of the Android dialog takes <c>#AARRGGBB</c> when it is <see langword="true"/>,
	/// and <c>#RRGGBB</c> when it is <see langword="false"/>.
	/// </remarks>
	[BindableProperty]
	public partial bool SupportsAlpha { get; set; } = ColorPickerDefaults.SupportsAlpha;

	/// <summary>
	/// Gets or sets the title of the color picker, also used as the accessible name of the control.
	/// </summary>
	/// <remarks>
	/// <see cref="SemanticProperties.DescriptionProperty"/> takes precedence as the accessible name when it is set. On Windows, the title is also the
	/// tooltip when <see cref="ToolTipProperties.TextProperty"/> isn't set.
	/// </remarks>
	[BindableProperty]
	public partial string? Title { get; set; }

	/// <summary>
	/// Gets or sets the command to execute when <see cref="SelectedColor"/> changes. Its parameter is the new selected color.
	/// </summary>
	/// <remarks>
	/// The command isn't executed when its <see cref="ICommand.CanExecute(object?)"/> returns <see langword="false"/>.
	/// </remarks>
	[BindableProperty]
	public partial ICommand? SelectedColorChangedCommand { get; set; }

	// SetValueFromRenderer instead of a local value: a local value would take precedence over the Binding or Style that set SelectedColor, so later updates
	// of the source or the Style would no longer reach the control, while a value from the handler only stays until another value replaces it
	Color IColorPicker.SelectedColor
	{
		get => SelectedColor;
		set => SetValueFromRenderer(SelectedColorProperty, value);
	}

	static object CoerceColorToTransparent(BindableObject bindable, object value) => (Color?)value ?? Colors.Transparent;

	static void OnSelectedColorPropertyChanged(BindableObject bindable, object oldValue, object newValue)
	{
		var colorPicker = (ColorPicker)bindable;
		var newColor = (Color)newValue;

		colorPicker.weakEventManager.HandleEvent(colorPicker, new SelectedColorChangedEventArgs((Color)oldValue, newColor), nameof(SelectedColorChanged));

		if (colorPicker.SelectedColorChangedCommand?.CanExecute(newColor) is true)
		{
			colorPicker.SelectedColorChangedCommand.Execute(newColor);
		}
	}
}