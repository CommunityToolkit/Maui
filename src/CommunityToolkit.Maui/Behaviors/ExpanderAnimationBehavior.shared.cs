using CommunityToolkit.Maui.Animations.Engine;
using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Behaviors;

/// <summary>
/// A behavior that adds smooth expand and collapse animations to an <see cref="Views.Expander"/>.
/// </summary>
public partial class ExpanderAnimationBehavior : BaseBehavior<Views.Expander>, IExpansionController
{
	// .NET MAUI has no animation of this property whose name to share. One name per Expander lets the next change take over the running animation
	const string shownContentFractionAnimationHandle = nameof(Views.Expander.ExpanderLayout.ShownContentFraction);

	/// <summary>
	/// Gets or sets the easing function used when the expander collapses.
	/// </summary>
	[BindableProperty]
	public partial Easing CollapsingEasing { get; set; } = ExpanderAnimationBehaviorDefaults.CollapsingEasing;

	/// <summary>
	/// Gets or sets the duration, in milliseconds, of the collapse animation.
	/// </summary>
	[BindableProperty]
	public partial uint CollapsingLength { get; set; } = ExpanderAnimationBehaviorDefaults.CollapsingLength;

	/// <summary>
	/// Gets or sets the easing function used when the expander expands.
	/// </summary>
	[BindableProperty]
	public partial Easing ExpandingEasing { get; set; } = ExpanderAnimationBehaviorDefaults.ExpandingEasing;

	/// <summary>
	/// Gets or sets the duration, in milliseconds, of the expansion animation.
	/// </summary>
	[BindableProperty]
	public partial uint ExpandingLength { get; set; } = ExpanderAnimationBehaviorDefaults.ExpandingLength;

	IExpansionController? previousController;

	/// <summary>
	/// Attaches the behavior to the specified expander and assigns it as the controller responsible for handling expansion animations.
	/// </summary>
	/// <param name="bindable">The Expander control to which the behavior is being attached to.</param>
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
	}

	/// <summary>
	/// Performs the animation that runs when the expander transitions from a collapsed to an expanded state.
	/// </summary>
	/// <param name="expander">The Expander control that is expanding.</param>
	public Task OnExpandingAsync(Views.Expander expander)
	{
		ArgumentNullException.ThrowIfNull(expander);
		return AnimateShownContentFractionAsync(expander.ContentGrid, 1, ExpandingLength, ExpandingEasing, CancellationToken.None);
	}

	/// <summary>
	/// Performs the animation that runs when the expander transitions from an expanded to a collapsed state.
	/// </summary>
	/// <param name="expander">The Expander control that is collapsing.</param>
	public Task OnCollapsingAsync(Views.Expander expander)
	{
		ArgumentNullException.ThrowIfNull(expander);
		return AnimateShownContentFractionAsync(expander.ContentGrid, 0, CollapsingLength, CollapsingEasing, CancellationToken.None);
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

		return ValueAnimation.AnimateToAsync(layout, Views.Expander.ExpanderLayout.ShownContentFractionProperty, shownContentFractionAnimationHandle, targetFraction, length, easing, ValueAnimationCurve.ExactEnds, token);
	}
}
