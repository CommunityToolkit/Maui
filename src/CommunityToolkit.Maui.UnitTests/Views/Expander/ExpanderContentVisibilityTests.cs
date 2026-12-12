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
		// Arrange
		var dispatchedActions = UseAMainThreadQueueingDispatcherAndGetItsQueue();
		var expanderWithAQueueingDispatcher = new Maui.Views.Expander();
		var content = new Label();
		expanderWithAQueueingDispatcher.Content = content;

		// Act
		expanderWithAQueueingDispatcher.IsExpanded = true;

		// Assert
		content.IsVisible.Should().BeTrue();

		// Act
		expanderWithAQueueingDispatcher.IsExpanded = false;

		// Assert
		content.IsVisible.Should().BeFalse();
		dispatchedActions.Should().BeEmpty();
	}

	[Fact]
	public void ReplacedContentVisibility_FollowsIsExpanded_WhenTheDispatcherQueuesItsActions()
	{
		// Arrange
		var dispatchedActions = UseAMainThreadQueueingDispatcherAndGetItsQueue();
		var expanderWithAQueueingDispatcher = new Maui.Views.Expander { Content = new Label() };
		expanderWithAQueueingDispatcher.IsExpanded = true;
		var replacementContent = new Label();

		// Act
		expanderWithAQueueingDispatcher.Content = replacementContent;

		// Assert
		replacementContent.IsVisible.Should().BeTrue();

		// Act
		expanderWithAQueueingDispatcher.IsExpanded = false;

		// Assert
		replacementContent.IsVisible.Should().BeFalse();
		dispatchedActions.Should().BeEmpty();
	}

	[Fact]
	public void ContentVisibility_WithoutAControllerNeverGetsAValueOfItsOwn()
	{
		// Arrange
		var content = new Label();
		expander.Content = content;

		// Act & Assert
		for (var toggle = 0; toggle < 6; toggle++)
		{
			expander.IsExpanded = !expander.IsExpanded;
			Assert.Equal(expander.IsExpanded, content.IsVisible);
		}

		// Act
		// A value set by the Expander would outrank the binding, and the binding's value would not come back
		content.ClearValue(VisualElement.IsVisibleProperty);

		// Assert
		Assert.Equal(expander.IsExpanded, content.IsVisible);

		// Act
		expander.IsExpanded = !expander.IsExpanded;

		// Assert
		Assert.Equal(expander.IsExpanded, content.IsVisible);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void AppsOwnLocalVisibilityOfTheContent_OutranksIsExpandedUntilItIsCleared(bool isExpandedAtStart, bool localIsVisible)
	{
		// Arrange
		var content = new Label();
		expander.IsExpanded = isExpandedAtStart;
		expander.Content = content;
		content.IsVisible = localIsVisible;

		// Act & Assert
		for (var toggle = 0; toggle < 4; toggle++)
		{
			expander.IsExpanded = !expander.IsExpanded;
			Assert.Equal(localIsVisible, content.IsVisible);
		}

		// Act
		content.ClearValue(VisualElement.IsVisibleProperty);

		// Assert
		Assert.Equal(expander.IsExpanded, content.IsVisible);

		// Act
		expander.IsExpanded = !expander.IsExpanded;

		// Assert
		Assert.Equal(expander.IsExpanded, content.IsVisible);
	}

	[Fact]
	public void AppsOwnBindingOfTheContentsVisibility_ReplacesTheOneOfTheExpander()
	{
		// Arrange
		var content = new Label();
		expander.Content = content;
		var viewModel = new VisibilityViewModel();
		content.BindingContext = viewModel;

		// Act
		content.SetBinding(VisualElement.IsVisibleProperty, static (VisibilityViewModel x) => x.IsShown);

		// Assert
		Assert.False(content.IsVisible);

		// Act
		viewModel.IsShown = true;
		expander.IsExpanded = true;
		expander.IsExpanded = false;

		// Assert
		Assert.True(content.IsVisible);

		// Act
		viewModel.IsShown = false;
		expander.IsExpanded = true;

		// Assert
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

	static Queue<Action> UseAMainThreadQueueingDispatcherAndGetItsQueue()
	{
		var dispatchedActions = new Queue<Action>();
		DispatcherProvider.SetCurrent(new MainThreadQueueingDispatcherProvider(dispatchedActions));
		return dispatchedActions;
	}
}