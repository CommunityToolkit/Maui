namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Provides data for an event that occurs just before an Expander changes its IsExpanded value.
/// </summary>
/// <param name="state">Whether the Expander is about to expand or to collapse.</param>
public class ExpandedChangingEventArgs(ExpanderState state) : EventArgs
{
	/// <summary>
	/// Whether the Expander is about to expand or to collapse. IsExpanded still has its old value while the event runs.
	/// </summary>
	public ExpanderState State { get; } = state;
}