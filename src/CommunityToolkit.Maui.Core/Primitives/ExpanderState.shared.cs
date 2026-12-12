namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Which way an Expander is about to change: whether it is about to expand or about to collapse.
/// </summary>
public enum ExpanderState
{
	/// <summary>
	/// The Expander is about to expand. Its <see cref="IExpander.IsExpanded"/> is still false and is about to become true.
	/// </summary>
	Expanding = 0,

	/// <summary>
	/// The Expander is about to collapse. Its <see cref="IExpander.IsExpanded"/> is still true and is about to become false.
	/// </summary>
	Collapsing = 1
}