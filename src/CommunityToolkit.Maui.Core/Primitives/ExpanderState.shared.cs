namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Which way an Expander is about to change: whether it is about to open or about to close.
/// </summary>
public enum ExpanderState
{
	/// <summary>
	/// The Expander is about to open. Its IsExpanded is still false and is about to become true.
	/// </summary>
	Expanding,

	/// <summary>
	/// The Expander is about to close. Its IsExpanded is still true and is about to become false.
	/// </summary>
	Collapsing
}