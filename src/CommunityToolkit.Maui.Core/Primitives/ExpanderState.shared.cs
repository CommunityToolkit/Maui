namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Which way an Expander is about to change: whether it is about to expand or about to collapse.
/// </summary>
public enum ExpanderState
{
	/// <summary>
	/// The Expander is about to open. Its <see cref="IExpander.IsExpanded"/> is still false and is about to become true.
	/// </summary>
	Expanding,

	/// <summary>
	/// The Expander is about to close. Its <see cref="IExpander.IsExpanded"/> is still true and is about to become false.
	/// </summary>
	Collapsing
}