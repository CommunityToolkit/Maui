using CommunityToolkit.Maui.UnitTests.Mocks;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class ExpanderContentVisibilityTests : BaseViewTest
{
	readonly Maui.Views.Expander expander = new();

	[Fact]
	public void ContentVisibility_FollowsIsExpanded()
	{
		var content = new Label();

		expander.Content = content;

		content.IsVisible.Should().BeFalse();

		expander.IsExpanded = true;

		content.IsVisible.Should().BeTrue();

		expander.IsExpanded = false;

		content.IsVisible.Should().BeFalse();
	}

	[Fact]
	public void ReplacedContentVisibility_FollowsIsExpanded()
	{
		expander.Content = new Label();
		expander.IsExpanded = true;

		var replacementContent = new Label();
		expander.Content = replacementContent;

		replacementContent.IsVisible.Should().BeTrue();

		expander.IsExpanded = false;

		replacementContent.IsVisible.Should().BeFalse();
	}

	[Fact]
	public void ContentVisibility_FollowsIsExpanded_WhenTheDispatcherQueuesItsActions()
	{
		var dispatchedActions = UseAMainThreadQueueingDispatcher();
		var queuedExpander = new Maui.Views.Expander();
		var content = new Label();
		queuedExpander.Content = content;

		queuedExpander.IsExpanded = true;

		content.IsVisible.Should().BeTrue();

		queuedExpander.IsExpanded = false;

		content.IsVisible.Should().BeFalse();
		dispatchedActions.Should().BeEmpty();
	}

	[Fact]
	public void ReplacedContentVisibility_FollowsIsExpanded_WhenTheDispatcherQueuesItsActions()
	{
		var dispatchedActions = UseAMainThreadQueueingDispatcher();
		var queuedExpander = new Maui.Views.Expander { Content = new Label() };
		queuedExpander.IsExpanded = true;

		var replacementContent = new Label();
		queuedExpander.Content = replacementContent;

		replacementContent.IsVisible.Should().BeTrue();

		queuedExpander.IsExpanded = false;

		replacementContent.IsVisible.Should().BeFalse();
		dispatchedActions.Should().BeEmpty();
	}

	static Queue<Action> UseAMainThreadQueueingDispatcher()
	{
		var dispatchedActions = new Queue<Action>();
		DispatcherProvider.SetCurrent(new MainThreadQueueingDispatcherProvider(dispatchedActions));
		return dispatchedActions;
	}
}
