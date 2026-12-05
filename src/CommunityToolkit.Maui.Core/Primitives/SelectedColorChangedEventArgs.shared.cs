namespace CommunityToolkit.Maui.Core;

/// <summary>Event args containing all contextual information related to the selected color changed event.</summary>
/// <param name="oldColor">The previous selected color.</param>
/// <param name="newColor">The new selected color.</param>
public class SelectedColorChangedEventArgs(Color oldColor, Color newColor) : EventArgs
{
	/// <summary>Gets the previous selected color.</summary>
	public Color OldColor { get; } = oldColor;

	/// <summary>Gets the new selected color.</summary>
	public Color NewColor { get; } = newColor;
}