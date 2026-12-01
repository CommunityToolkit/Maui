namespace CommunityToolkit.Maui.Core;

/// <summary>Event args containing all contextual information related to the color changed event.</summary>
/// <param name="oldColor">The previous color.</param>
/// <param name="newColor">The new color.</param>
public class ColorChangedEventArgs(Color oldColor, Color newColor) : EventArgs
{
	/// <summary>Gets the previous color.</summary>
	public Color OldColor { get; } = oldColor;

	/// <summary>Gets the new color.</summary>
	public Color NewColor { get; } = newColor;
}