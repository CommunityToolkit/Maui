namespace CommunityToolkit.Maui.Core;

/// <summary>
/// A compact control that shows a color and lets the user pick another one with the color picker of the platform.
/// </summary>
public interface IColorPicker : IView
{
	/// <summary>
	/// Gets or sets the selected color. The handler sets it when the user picks a color.
	/// </summary>
	Color SelectedColor { get; set; }

	/// <summary>
	/// Gets whether the user can choose the opacity of the color.
	/// </summary>
	bool SupportsAlpha { get; }

	/// <summary>
	/// Gets the title of the color picker, also used as the accessible name of the control.
	/// </summary>
	string? Title { get; }
}