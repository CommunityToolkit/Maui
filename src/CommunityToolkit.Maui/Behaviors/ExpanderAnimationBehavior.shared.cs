using CommunityToolkit.Maui.Animations.Engine;
using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Behaviors;

/// <summary>
/// A behavior that makes an <see cref="Views.Expander"/> open and close smoothly instead of at once. Add it to the
/// <see cref="VisualElement.Behaviors"/> of the <see cref="Views.Expander"/>; it needs no other setup.
/// </summary>
/// <remarks>
/// <para>
/// The <see cref="Views.Expander.Content"/> keeps its full size while it is revealed or hidden: the <see cref="Views.Expander"/> grows or
/// shrinks around it and cuts off what sticks out. Detaching it restores the previous <see cref="Views.Expander.ExpansionController"/>, which is <see langword="null"/> by default, so changes are instant again.
/// </para>
/// <para>
/// Tapping again during an animation reverses it from the height it has reached. When the operating system turns animations off
/// (for example the "Remove animations" setting on Android or "Reduce Motion" on iOS), the <see cref="Views.Expander"/> changes at once.
/// Setting a length to 0 does the same for that direction.
/// </para>
/// <para>
/// In a <see cref="ListView"/> on iOS and Mac Catalyst, the row changes its height only when the animation ends, so it jumps at the end.
/// Use a <see cref="CollectionView"/> for rows that animate along with the <see cref="Views.Expander"/>.
/// On Windows, in an app that sets <c>UseWindowsCollectionView2Handler</c> to <see langword="false"/>, a <see cref="CollectionView"/> with a <see cref="GridItemsLayout"/> or a horizontal <see cref="LinearItemsLayout"/> also changes the
/// height of those items only when the animation ends.
/// </para>
/// </remarks>
public partial class ExpanderAnimationBehavior : BaseBehavior<Views.Expander>, IExpansionController
{
	// .NET MAUI has no animation of this property whose name to share. One name per Expander lets the next change take over the running animation
	const string shownContentFractionAnimationHandle = nameof(Views.Expander.ExpanderLayout.ShownContentFraction);

	/// <summary>
	/// Gets or sets how the speed of the collapse animation changes over time. The default is <see cref="Easing.Linear"/>, a steady speed.
	/// </summary>
	[BindableProperty]
	public partial Easing CollapsingEasing { get; set; } = ExpanderAnimationBehaviorDefaults.CollapsingEasing;

	/// <summary>
	/// Gets or sets how long the collapse animation takes, in milliseconds. The default is 250. With 0, the <see cref="Views.Expander"/> collapses at once.
	/// </summary>
	[BindableProperty]
	public partial uint CollapsingLength { get; set; } = ExpanderAnimationBehaviorDefaults.CollapsingLength;

	/// <summary>
	/// Gets or sets how the speed of the expand animation changes over time. The default is <see cref="Easing.Linear"/>, a steady speed.
	/// </summary>
	[BindableProperty]
	public partial Easing ExpandingEasing { get; set; } = ExpanderAnimationBehaviorDefaults.ExpandingEasing;

	/// <summary>
	/// Gets or sets how long the expand animation takes, in milliseconds. The default is 250. With 0, the <see cref="Views.Expander"/> expands at once.
	/// </summary>
	[BindableProperty]
	public partial uint ExpandingLength { get; set; } = ExpanderAnimationBehaviorDefaults.ExpandingLength;

	IExpansionController? previousController;

	/// <summary>
	/// Attaches the behavior to the specified expander and assigns it as the controller responsible for handling expansion animations.
	/// </summary>
	/// <param name="bindable">The Expander control to which the behavior is being attached.</param>
	protected override void OnAttachedTo(Views.Expander bindable)
	{
		base.OnAttachedTo(bindable);
		previousController = bindable.ExpansionController;
		bindable.ExpansionController = this;
	}

	/// <summary>
	/// Detaches the behavior from the specified Expander control and restores its previous expansion controller.
	/// </summary>
	/// <param name="bindable">The Expander control from which the behavior is being detached.</param>
	protected override void OnDetachingFrom(Views.Expander bindable)
	{
		base.OnDetachingFrom(bindable);
		if (bindable.ExpansionController == this)
		{
			bindable.ExpansionController = previousController;
		}

		// Behaviors.Clear() removes the first behavior first, and the last one removed must not restore a behavior that is already gone
		foreach (var behavior in bindable.Behaviors)
		{
			if (behavior is ExpanderAnimationBehavior laterBehavior && laterBehavior.previousController == this)
			{
				laterBehavior.previousController = previousController;
			}
		}
	}

	Task IExpansionController.ExpandContentAsync(Views.Expander expander, CancellationToken token)
	{
		ArgumentNullException.ThrowIfNull(expander);
		return AnimateShownContentFractionAsync(expander.ContentGrid, 1, ExpandingLength, ExpandingEasing, token);
	}

	Task IExpansionController.CollapseContentAsync(Views.Expander expander, CancellationToken token)
	{
		ArgumentNullException.ThrowIfNull(expander);
		return AnimateShownContentFractionAsync(expander.ContentGrid, 0, CollapsingLength, CollapsingEasing, token);
	}

	// With a length of 0 the Expander shows the end state itself, inside the IsExpanded setter
	static Task AnimateShownContentFractionAsync(Views.Expander.ExpanderLayout layout, double targetFraction, uint length, Easing easing, CancellationToken token)
	{
		if (length is 0)
		{
			return Task.CompletedTask;
		}

		// Unset, the layout shows the whole Content, so a change from rest starts from the state it leaves. A change that replaces a running one goes on from the fraction that one reached
		if (!layout.IsSet(Views.Expander.ExpanderLayout.ShownContentFractionProperty))
		{
			layout.ShownContentFraction = 1 - targetFraction;
		}

		return ValueAnimation.AnimateToAsync(layout, Views.Expander.ExpanderLayout.ShownContentFractionProperty, shownContentFractionAnimationHandle, targetFraction, length, easing, ValueAnimationEndpointMode.Exact, token);
	}
}