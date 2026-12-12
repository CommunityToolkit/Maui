using CommunityToolkit.Maui.UnitTests.Animations;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

// The Content's IsVisible follows IsExpanded through a binding. Only an animated collapse holds the Content visible, with a value that the end of the latest transition clears
public class ExpanderCollapseVisibilityTests : BaseViewTest
{
	[Fact]
	public void AnimatedCollapse_KeepsTheContentVisibleUntilItEndsAndLeavesNoValueOfItsOwn()
	{
		// Arrange
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, isExpanded: true);

		// Act
		rig.Tap();

		// Assert
		Assert.False(rig.Expander.IsExpanded);
		Assert.True(rig.ContentGrid.IsInTransition);
		Assert.True(rig.Content.IsVisible);

		// Act
		rig.PumpFrames(3);

		// Assert
		Assert.True(rig.Content.IsVisible);

		// Act
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		// Assert
		Assert.False(rig.Content.IsVisible);
		AssertTheBindingDecidesTheVisibility(rig);
	}

	[Fact]
	public void AnimatedCollapse_ReplacedByAnExpandMidRun_EndsExpandedWithNoValueOfItsOwn()
	{
		// Arrange
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, isExpanded: true);

		rig.Tap();
		rig.PumpFrames(3);

		// Act
		rig.Tap();

		// Assert
		Assert.True(rig.Expander.IsExpanded);
		Assert.True(rig.Content.IsVisible);

		// Act
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		// Assert
		Assert.True(rig.Content.IsVisible);
		AssertTheBindingDecidesTheVisibility(rig);
	}

	[Fact]
	public void AnimatedCollapse_ReplacedByAnotherCollapseAfterAnExpand_EndsCollapsedWithNoValueOfItsOwn()
	{
		// Arrange
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, isExpanded: true);

		rig.Tap();
		rig.PumpFrames(3);
		rig.Tap();
		rig.PumpFrames(3);

		// Act
		rig.Tap();

		// Assert
		Assert.True(rig.Content.IsVisible);

		// Act
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		// Assert
		Assert.False(rig.Content.IsVisible);
		AssertTheBindingDecidesTheVisibility(rig);
	}

	[Fact]
	public void AnimatedCollapse_CancelledByTheNextChange_LeavesNoValueOfItsOwn()
	{
		// Arrange
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, isExpanded: true, shouldAttachTheBehavior: false);
		var controller = new WaitingCollapseController();
		rig.Expander.ExpansionController = controller;

		// Act
		rig.Tap();

		// Assert
		Assert.True(rig.Content.IsVisible);
		Assert.False(controller.CollapseToken?.IsCancellationRequested);

		// Act
		rig.Expander.ExpansionController = null;
		rig.Expander.IsExpanded = true;

		// Assert
		Assert.True(controller.CollapseToken?.IsCancellationRequested);
		Assert.True(rig.Content.IsVisible);
		AssertTheBindingDecidesTheVisibility(rig);
	}

	[Fact]
	public void AnimatedCollapse_WhoseControllerThrows_EndsCollapsedWithNoValueOfItsOwn()
	{
		// Arrange
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, isExpanded: true, shouldAttachTheBehavior: false);
		rig.Expander.ExpansionController = new ThrowingCollapseController();

		// Act
		rig.Tap();

		// Assert
		Assert.True(rig.Content.IsVisible);

		// Act
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		// Assert
		Assert.False(rig.Content.IsVisible);
		AssertTheBindingDecidesTheVisibility(rig);
	}

	[Fact]
	public void AnimatedCollapse_ReplacedByARebind_LeavesNoValueOfItsOwn()
	{
		// Arrange
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, isExpanded: true);

		rig.Tap();
		rig.PumpFrames(3);

		// Act
		rig.Expander.BindingContext = new object();

		// Assert
		Assert.False(rig.ContentGrid.IsInTransition);
		Assert.False(rig.Content.IsVisible);
		AssertTheBindingDecidesTheVisibility(rig);
	}

	[Fact]
	public void AnimatedCollapse_WhenTheContentIsReplacedMidRun_LeavesNoValueOnTheOldContent()
	{
		// Arrange
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, isExpanded: true);

		rig.Tap();
		rig.PumpFrames(3);
		var replacementContent = new FixedHeightView(ExpanderFrameRig.ContentHeight);

		// Act
		rig.Expander.Content = replacementContent;

		// Assert
		Assert.False(rig.Content.IsVisible);

		// Act
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		// Assert
		Assert.False(replacementContent.IsVisible);
		Assert.False(rig.Content.IsVisible);

		// Act
		rig.Expander.ExpansionController = null;
		rig.Expander.IsExpanded = true;

		// Assert
		// As on main, the old Content stays bound to the Expander. The held value would have kept it visible after the next collapse
		Assert.True(replacementContent.IsVisible);
		Assert.True(rig.Content.IsVisible);

		// Act
		rig.Expander.IsExpanded = false;

		// Assert
		Assert.False(replacementContent.IsVisible);
		Assert.False(rig.Content.IsVisible);
	}

	[Theory]
	[InlineData(false, ExpanderFrameRig.AnimationLength)]
	[InlineData(true, ExpanderFrameRig.AnimationLength)]
	[InlineData(false, 0u)]
	[InlineData(true, 0u)]
	public void AnimatedCollapse_OfContentWithTheAppsOwnVisibility_KeepsTheAppsValue(bool localIsVisible, uint length)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, isExpanded: true);
		rig.Behavior!.CollapsingLength = length;
		rig.Behavior.ExpandingLength = length;

		rig.Content.IsVisible = localIsVisible;

		// Act & Assert
		for (var toggle = 0; toggle < 4; toggle++)
		{
			rig.Tap();
			rig.PumpUntilTheTransitionEnds();
			rig.PumpQuietFrames();

			Assert.Equal(localIsVisible, rig.Content.IsVisible);
		}


		// Assert
		Assert.All(rig.Frames, frame => Assert.Equal(localIsVisible, frame.IsContentVisible));

		// Act
		rig.Content.ClearValue(VisualElement.IsVisibleProperty);

		// Assert
		Assert.Equal(rig.Expander.IsExpanded, rig.Content.IsVisible);
	}

	[Fact]
	public void AnimatedCollapse_OfContentHiddenByTheAppsOwnBinding_KeepsItHidden()
	{
		// Arrange
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, isExpanded: true);
		var viewModel = new ExpanderContentVisibilityTests.VisibilityViewModel();
		rig.Content.BindingContext = viewModel;

		rig.Content.SetBinding(VisualElement.IsVisibleProperty, static (ExpanderContentVisibilityTests.VisibilityViewModel x) => x.IsShown);

		// Act
		rig.Tap();
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		// Assert
		Assert.NotEmpty(rig.Frames);
		Assert.All(rig.Frames, static frame => Assert.False(frame.IsContentVisible));

		// Act
		viewModel.IsShown = true;

		// Assert
		Assert.True(rig.Content.IsVisible);
	}

	// A value of the Expander's own would outrank the binding, so that IsExpanded changes without a controller would not reach the Content
	static void AssertTheBindingDecidesTheVisibility(ExpanderFrameRig rig)
	{
		rig.Expander.ExpansionController = null;
		var isExpanded = rig.Expander.IsExpanded;

		for (var toggle = 0; toggle < 4; toggle++)
		{
			isExpanded = !isExpanded;
			rig.Expander.IsExpanded = isExpanded;
			Assert.Equal(isExpanded, rig.Content.IsVisible);
		}

		// Without the binding, nothing would give the Content the value of IsExpanded back once a value of its own is cleared
		rig.Content.ClearValue(VisualElement.IsVisibleProperty);
		Assert.Equal(isExpanded, rig.Content.IsVisible);
	}

	sealed class WaitingCollapseController : IExpansionController
	{
		public CancellationToken? CollapseToken { get; private set; }

		public Task ExpandContentAsync(Maui.Views.Expander expander, CancellationToken token = default) => Task.CompletedTask;

		public Task CollapseContentAsync(Maui.Views.Expander expander, CancellationToken token = default)
		{
			CollapseToken = token;
			return Task.Delay(Timeout.Infinite, token);
		}
	}

	sealed class ThrowingCollapseController : IExpansionController
	{
		public Task ExpandContentAsync(Maui.Views.Expander expander, CancellationToken token = default) => Task.CompletedTask;

		public async Task CollapseContentAsync(Maui.Views.Expander expander, CancellationToken token = default)
		{
			await Task.Yield();
			throw new InvalidOperationException("The collapse failed");
		}
	}
}