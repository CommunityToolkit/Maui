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

	[Fact]
	public void ContentVisibility_IsBoundToIsExpandedLikeInVersion17()
	{
		var content = new Label();
		expander.Content = content;

		Assert.False(content.IsVisible);

		expander.IsExpanded = true;

		Assert.True(content.IsVisible);

		expander.IsExpanded = false;

		Assert.False(content.IsVisible);
	}

	[Fact]
	public void ContentVisibility_WithoutAControllerNeverGetsAValueOfItsOwn()
	{
		var content = new Label();
		expander.Content = content;

		for (var toggle = 0; toggle < 6; toggle++)
		{
			expander.IsExpanded = !expander.IsExpanded;
			Assert.Equal(expander.IsExpanded, content.IsVisible);
		}

		// A value set by the Expander would outrank the binding, and the binding's value would not come back
		content.ClearValue(VisualElement.IsVisibleProperty);
		Assert.Equal(expander.IsExpanded, content.IsVisible);
		expander.IsExpanded = !expander.IsExpanded;
		Assert.Equal(expander.IsExpanded, content.IsVisible);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void AppsOwnLocalVisibilityOfTheContent_OutranksIsExpandedUntilItIsCleared(bool isExpandedAtStart, bool localValue)
	{
		var content = new Label();
		expander.IsExpanded = isExpandedAtStart;
		expander.Content = content;

		content.IsVisible = localValue;

		for (var toggle = 0; toggle < 4; toggle++)
		{
			expander.IsExpanded = !expander.IsExpanded;
			Assert.Equal(localValue, content.IsVisible);
		}

		content.ClearValue(VisualElement.IsVisibleProperty);

		Assert.Equal(expander.IsExpanded, content.IsVisible);

		expander.IsExpanded = !expander.IsExpanded;

		Assert.Equal(expander.IsExpanded, content.IsVisible);
	}

	[Fact]
	public void AppsOwnBindingOfTheContentsVisibility_ReplacesTheOneOfTheExpander()
	{
		var content = new Label();
		expander.Content = content;
		var viewModel = new VisibilityViewModel();
		content.BindingContext = viewModel;
		content.SetBinding(VisualElement.IsVisibleProperty, static (VisibilityViewModel x) => x.IsShown);

		Assert.False(content.IsVisible);

		viewModel.IsShown = true;
		expander.IsExpanded = true;
		expander.IsExpanded = false;

		Assert.True(content.IsVisible);

		viewModel.IsShown = false;
		expander.IsExpanded = true;

		Assert.False(content.IsVisible);
	}

	internal sealed class VisibilityViewModel : System.ComponentModel.INotifyPropertyChanged
	{
		bool isShown;

		public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

		public bool IsShown
		{
			get => isShown;
			set
			{
				isShown = value;
				PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsShown)));
			}
		}
	}

	static Queue<Action> UseAMainThreadQueueingDispatcher()
	{
		var dispatchedActions = new Queue<Action>();
		DispatcherProvider.SetCurrent(new MainThreadQueueingDispatcherProvider(dispatchedActions));
		return dispatchedActions;
	}
}