using System.Diagnostics;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class PopoverTests : BasePopoverTest
{
	[Fact]
	public void ShowAsync_NullAnchor_ThrowsArgumentNullExceptionAtTheCall()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => { _ = popover.ShowAsync(null!, token: TestContext.Current.CancellationToken); });
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_PopoverHasParent_FaultsWithInvalidPopoverOperationException()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		_ = new VerticalStackLayout { popover };

		// Act & Assert
		await Assert.ThrowsAsync<InvalidPopoverOperationException>(() => popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken));
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_AlreadyOpen_FaultsWithInvalidPopoverOperationException()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act & Assert
		await Assert.ThrowsAsync<InvalidPopoverOperationException>(() => popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken));

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_AnotherPopoverOpenInWindow_FaultsWithInvalidPopoverOperationException()
	{
		// Arrange
		var firstPopover = CreatePopover(new FakePopoverPresenter());
		var secondPresenter = new FakePopoverPresenter();
		var secondPopover = CreatePopover(secondPresenter);
		var showTask = firstPopover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act & Assert
		await Assert.ThrowsAsync<InvalidPopoverOperationException>(() => secondPopover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken));
		secondPresenter.ShowCount.Should().Be(0);

		await firstPopover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_CanceledToken_FaultsWithOperationCanceledExceptionWithoutShowing()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);

		using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		await cancellationTokenSource.CancelAsync();

		// Act & Assert
		await Assert.ThrowsAsync<OperationCanceledException>(() => popover.ShowAsync(Anchor, token: cancellationTokenSource.Token));
		presenter.ShowCount.Should().Be(0);
		popover.IsOpen.Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_OpensPopoverWithOptionsInTheLogicalTreeOfTheAnchor()
	{
		// Arrange
		var options = new PopoverOptions { Placement = PopoverPlacement.Top, CanBeDismissedByTappingOutsideOfPopover = false };
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var openedCount = 0;
		popover.Opened += (_, _) => openedCount++;
		Anchor.BindingContext = "Anchor context";

		// Act
		var showTask = popover.ShowAsync(Anchor, options, TestContext.Current.CancellationToken);

		// Assert
		popover.IsOpen.Should().BeTrue();
		openedCount.Should().Be(1);
		var request = presenter.Request ?? throw new InvalidOperationException("The popover was not shown.");
		request.Anchor.Should().Be(Anchor);
		request.Options.Should().Be(options);
		var logicalParent = popover.Parent ?? throw new InvalidOperationException("The popover has no parent while open.");
		logicalParent.Parent.Should().Be(Anchor);
		popover.BindingContext.Should().Be("Anchor context");

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_NullOptions_UsesDefaultOptions()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);

		// Act
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Assert
		(presenter.Request ?? throw new InvalidOperationException("The popover was not shown.")).Options.Should().Be(new PopoverOptions());

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_PresenterFails_ReleasesAnchorAndWindowAndRethrows()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter { ShowException = new InvalidOperationException("Show failed") });
		var closedCount = 0;
		popover.Closed += (_, _) => closedCount++;

		// Act
		var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken));

		// Assert
		exception.Message.Should().Be("Show failed");
		popover.IsOpen.Should().BeFalse();
		popover.Parent.Should().BeNull();
		closedCount.Should().Be(0);

		var secondPopover = CreatePopover(new FakePopoverPresenter());
		var showTask = secondPopover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		secondPopover.IsOpen.Should().BeTrue();

		await secondPopover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_ParentChangedHandlerThrows_ReleasesTheWindow()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		popover.ParentChanged += (_, _) => throw new InvalidOperationException("ParentChanged handler failed");

		// Act
		await Assert.ThrowsAsync<InvalidOperationException>(() => popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken));

		// Assert
		popover.IsOpen.Should().BeFalse();

		var secondPopover = CreatePopover(new FakePopoverPresenter());
		var showTask = secondPopover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		secondPopover.IsOpen.Should().BeTrue();

		await secondPopover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_AnchorAlreadyDisabled_PopoverStaysEnabled()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		Anchor.IsEnabled = false;

		// Act
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Assert
		popover.IsEnabled.Should().BeTrue();

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_AnchorDisabledWhileOpen_PopoverStaysEnabledAndLaterChangesStillApply()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		Anchor.IsEnabled = false;

		// Assert
		popover.IsEnabled.Should().BeTrue();

		// Act
		Anchor.IsEnabled = true;
		popover.IsEnabled = false;

		// Assert
		popover.IsEnabled.Should().BeFalse();

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_PopoverDisabledByAppBeforeShowing_StaysDisabledWhileTheAnchorIsDisabled()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		popover.IsEnabled = false;
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		Anchor.IsEnabled = false;

		// Assert
		popover.IsEnabled.Should().BeFalse();

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_AnchorDisabled_IsEnabledSetOnThePopoverWhileOpenApplies()
	{
		// Arrange
		var entry = new Entry();
		var popover = CreatePopover(new FakePopoverPresenter());
		popover.Content = entry;
		Anchor.IsEnabled = false;
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		popover.IsEnabled = false;

		// Assert
		popover.IsEnabled.Should().BeFalse();
		entry.IsEnabled.Should().BeFalse();

		// Act
		popover.IsEnabled = true;

		// Assert
		popover.IsEnabled.Should().BeTrue();
		entry.IsEnabled.Should().BeTrue();

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_PopoverDisabledByAppThenAnchorDisabled_EnablingThePopoverWhileOpenApplies()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		popover.IsEnabled = false;
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		Anchor.IsEnabled = false;

		// Act
		popover.IsEnabled = true;

		// Assert
		popover.IsEnabled.Should().BeTrue();

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_AnchorInAPageWithResources_PopoverUsesThePageResourcesStylesAndWindow()
	{
		// Arrange
		var page = new ContentPage { Content = Anchor };
		page.Resources["PopoverBackground"] = Colors.Red;
		page.Resources.Add(new Style(typeof(Popover)) { Setters = { new Setter { Property = Popover.PaddingProperty, Value = new Thickness(7) } } });
		Window.Page = page;
		Anchor.Arrange(new Rect(0, 0, 100, 40));
		var popover = CreatePopover(new FakePopoverPresenter());
		popover.SetDynamicResource(VisualElement.BackgroundColorProperty, "PopoverBackground");

		// Act
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Assert
		popover.BackgroundColor.Should().Be(Colors.Red);
		popover.Padding.Should().Be(new Thickness(7));
		popover.Window.Should().Be(Window);

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_AnchorIsAnInputTransparentLayout_PopoverAndItsContentStillReceiveInput()
	{
		// Arrange
		var entry = new Entry();
		var popover = CreatePopover(new FakePopoverPresenter());
		popover.Content = entry;
		var inputTransparentAnchor = new Grid { InputTransparent = true };
		Window.Page = new ContentPage { Content = inputTransparentAnchor };
		inputTransparentAnchor.Arrange(new Rect(0, 0, 100, 40));

		// Act
		var showTask = popover.ShowAsync(inputTransparentAnchor, token: TestContext.Current.CancellationToken);

		// Assert
		popover.InputTransparent.Should().BeFalse();
		entry.InputTransparent.Should().BeFalse();

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_AnchorLayoutMadeInputTransparentWhileOpen_PopoverStillReceivesInputAndKeepsItsOwnValue()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		var layoutAnchor = new Grid();
		Window.Page = new ContentPage { Content = layoutAnchor };
		layoutAnchor.Arrange(new Rect(0, 0, 100, 40));
		var showTask = popover.ShowAsync(layoutAnchor, token: TestContext.Current.CancellationToken);

		// Act
		layoutAnchor.InputTransparent = true;

		// Assert
		popover.InputTransparent.Should().BeFalse();

		// Act
		popover.InputTransparent = true;

		// Assert
		popover.InputTransparent.Should().BeTrue();

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task IsOpen_RaisesPropertyChangedWhenThePopoverOpensAndCloses()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var isOpenWhenRaised = new List<bool>();
		popover.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName is nameof(Popover.IsOpen))
			{
				isOpenWhenRaised.Add(popover.IsOpen);
			}
		};

		// Act
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		await presenter.ShownTask;
		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;

		// Assert
		isOpenWhenRaised.Should().Equal(true, false);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task IsOpenChangedHandler_ClosedPopover_CanShowAnotherPopoverInTheSameWindow()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		var secondPopover = CreatePopover(new FakePopoverPresenter());
		Task<IPopoverResult>? secondShowTask = null;
		popover.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName is nameof(Popover.IsOpen) && !popover.IsOpen)
			{
				secondShowTask = secondPopover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
			}
		};
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;

		// Assert
		secondShowTask.Should().NotBeNull();
		secondShowTask.IsFaulted.Should().BeFalse();
		secondPopover.IsOpen.Should().BeTrue();

		await secondPopover.CloseAsync(TestContext.Current.CancellationToken);
		await secondShowTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_IsOpenHandlerThrows_ReleasesTheWindow()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		popover.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName is nameof(Popover.IsOpen))
			{
				throw new InvalidOperationException("IsOpen handler failed");
			}
		};

		// Act
		await Assert.ThrowsAsync<InvalidOperationException>(() => popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken));

		// Assert
		popover.IsOpen.Should().BeFalse();

		var secondPopover = CreatePopover(new FakePopoverPresenter());
		var showTask = secondPopover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		secondPopover.IsOpen.Should().BeTrue();

		await secondPopover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CloseAsync_IsOpenHandlerThrows_CompletesShowAsyncAndReleasesTheWindow()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		popover.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName is nameof(Popover.IsOpen))
			{
				throw new InvalidOperationException("IsOpen handler failed");
			}
		};

		// Act
		await Assert.ThrowsAnyAsync<InvalidOperationException>(() => popover.CloseAsync(TestContext.Current.CancellationToken));

		// Assert
		(await showTask).CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
		popover.Parent.Should().BeNull();

		var secondPopover = CreatePopover(new FakePopoverPresenter());
		var secondShowTask = secondPopover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		secondPopover.IsOpen.Should().BeTrue();

		await secondPopover.CloseAsync(TestContext.Current.CancellationToken);
		await secondShowTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_TokenCanceledWhileOpen_StopsWaitingAndKeepsPopoverOpen()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

		// Act
		var showTask = popover.ShowAsync(Anchor, token: cancellationTokenSource.Token);
		await cancellationTokenSource.CancelAsync();

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => showTask);
		popover.IsOpen.Should().BeTrue();

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		popover.IsOpen.Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_TokenCanceledWhilePresenterShows_ShowsThenFaults()
	{
		// Arrange
		var presenter = new FakePopoverPresenter { ShowCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously) };
		var popover = CreatePopover(presenter);
		using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		var showTask = popover.ShowAsync(Anchor, token: cancellationTokenSource.Token);

		// Act
		await cancellationTokenSource.CancelAsync();
		presenter.ShowCompletionSource.SetResult();

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => showTask);
		popover.IsOpen.Should().BeTrue();

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		popover.IsOpen.Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_AfterClose_OpensAgain()
	{
		// Arrange
		var presenters = new List<FakePopoverPresenter>();
		var popover = new Popover
		{
			CreatePresenter = () =>
			{
				var presenter = new FakePopoverPresenter();
				presenters.Add(presenter);
				return presenter;
			}
		};

		var firstShowTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		presenters[0].DismissByUser();
		await firstShowTask;

		// Act
		var secondShowTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		popover.IsOpen.Should().BeTrue();
		await popover.CloseAsync(TestContext.Current.CancellationToken);
		var result = await secondShowTask;

		// Assert
		presenters.Should().HaveCount(2);
		result.CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_AnchorInARightToLeftPage_PassesIsRightToLeft()
	{
		// Arrange
		Window.Page = new ContentPage { FlowDirection = FlowDirection.RightToLeft, Content = Anchor };
		Anchor.Arrange(new Rect(0, 0, 100, 40));
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);

		// Act
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Assert
		(presenter.Request ?? throw new InvalidOperationException("The popover was not shown.")).IsRightToLeft.Should().BeTrue();

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_ExplicitLeftToRightAnchorInARightToLeftPage_PassesLeftToRight()
	{
		// Arrange
		Window.Page = new ContentPage { FlowDirection = FlowDirection.RightToLeft, Content = Anchor };
		Anchor.FlowDirection = FlowDirection.LeftToRight;
		Anchor.Arrange(new Rect(0, 0, 100, 40));
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);

		// Act
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Assert
		(presenter.Request ?? throw new InvalidOperationException("The popover was not shown.")).IsRightToLeft.Should().BeFalse();

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task Opened_IsRaisedOnlyAfterThePresenterFinishesShowing()
	{
		// Arrange
		var presenter = new FakePopoverPresenter { ShowCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously) };
		var popover = CreatePopover(presenter);
		var openedCount = 0;
		var openedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		popover.Opened += (_, _) =>
		{
			openedCount++;
			openedSource.TrySetResult();
		};

		// Act
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Assert
		popover.IsOpen.Should().BeTrue();
		openedCount.Should().Be(0);

		presenter.ShowCompletionSource.SetResult();
		await openedSource.Task;

		openedCount.Should().Be(1);

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task Closed_ReceivesTheSameResultThatShowAsyncReturns()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		IPopoverResult? closedResult = null;
		popover.Closed += (_, result) => closedResult = result;

		// Act
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		await popover.CloseAsync(TestContext.Current.CancellationToken);
		var result = await showTask;

		// Assert
		Assert.Same(result, closedResult);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task Closed_IsRaisedOnceBeforeShowAsyncCompletes()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		var closedCount = 0;
		var wasShowTaskCompletedWhenClosed = true;
		Task<IPopoverResult>? showTask = null;
		popover.Closed += (_, _) =>
		{
			closedCount++;
			wasShowTaskCompletedWhenClosed = showTask?.IsCompleted is true;
		};

		// Act
		showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;

		// Assert
		closedCount.Should().Be(1);
		wasShowTaskCompletedWhenClosed.Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CloseAsync_ClosesPopoverAndReleasesAnchor()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);

		// Act
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		await popover.CloseAsync(TestContext.Current.CancellationToken);
		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
		result.WasDismissedByTappingOutsideOfPopover.Should().BeFalse();
		presenter.HideCount.Should().Be(1);
		popover.IsOpen.Should().BeFalse();
		popover.Parent.Should().BeNull();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CloseAsync_NotOpen_FaultsWithInvalidPopoverOperationException()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());

		// Act & Assert
		await Assert.ThrowsAsync<InvalidPopoverOperationException>(() => popover.CloseAsync(TestContext.Current.CancellationToken));
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CloseAsync_WhileClosing_WaitsUntilThePopoverHasClosedAndHidesItOnce()
	{
		// Arrange
		var presenter = new FakePopoverPresenter { HideCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously) };
		var popover = CreatePopover(presenter);
		var closedCount = 0;
		popover.Closed += (_, _) => closedCount++;
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		var firstCloseTask = popover.CloseAsync(TestContext.Current.CancellationToken);

		// Act
		var secondCloseTask = popover.CloseAsync(TestContext.Current.CancellationToken);
		var didSecondCloseWait = !secondCloseTask.IsCompleted;
		presenter.HideCompletionSource.SetResult();
		await Task.WhenAll(firstCloseTask, secondCloseTask);

		// Assert
		didSecondCloseWait.Should().BeTrue();
		(await showTask).CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
		presenter.HideCount.Should().Be(1);
		closedCount.Should().Be(1);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CloseAsync_WhileClosingWithAnotherResult_KeepsTheResultOfTheFirstCall()
	{
		// Arrange
		var presenter = new FakePopoverPresenter { HideCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously) };
		var popover = CreatePopover<string>(presenter);
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		var firstCloseTask = popover.CloseAsync("First", TestContext.Current.CancellationToken);
		var secondCloseTask = popover.CloseAsync("Second", TestContext.Current.CancellationToken);
		presenter.HideCompletionSource.SetResult();
		await Task.WhenAll(firstCloseTask, secondCloseTask);

		// Assert
		(await showTask).Result.Should().Be("First");
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CloseAsync_DismissedByUserWhileClosing_KeepsTheResultOfTheCallAndClosesOnce()
	{
		// Arrange
		var presenter = new FakePopoverPresenter { HideCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously) };
		var popover = CreatePopover<string>(presenter);
		var closedCount = 0;
		popover.Closed += (_, _) => closedCount++;
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		var closeTask = popover.CloseAsync("Result", TestContext.Current.CancellationToken);

		// Act
		presenter.DismissByUser();
		presenter.HideCompletionSource.SetResult();
		await closeTask;
		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
		result.Result.Should().Be("Result");
		closedCount.Should().Be(1);
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CloseAsync_AlreadyClosed_DoesNothing(bool wasDismissedByUser)
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var closedCount = 0;
		popover.Closed += (_, _) => closedCount++;
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		if (wasDismissedByUser)
		{
			presenter.DismissByUser();
		}
		else
		{
			await popover.CloseAsync(TestContext.Current.CancellationToken);
		}

		var hideCount = presenter.HideCount;

		// Act
		await popover.CloseAsync(TestContext.Current.CancellationToken);

		// Assert
		(await showTask).CloseReason.Should().Be(wasDismissedByUser ? PopoverCloseReason.DismissedByUser : PopoverCloseReason.ClosedByApp);
		presenter.HideCount.Should().Be(hideCount);
		closedCount.Should().Be(1);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CloseAsync_InTheIsOpenAndClosedHandlersOfAClosingPopover_Completes()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		var closeTasks = new List<Task>();
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		popover.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == nameof(Popover.IsOpen))
			{
				closeTasks.Add(popover.CloseAsync(CancellationToken.None));
			}
		};
		popover.Closed += (_, _) => closeTasks.Add(popover.CloseAsync(CancellationToken.None));

		// Act
		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;

		// Assert
		closeTasks.Should().HaveCount(2);
		await Task.WhenAll(closeTasks);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CloseAsync_ShownAgainAfterItClosed_ClosesThePopoverAgain()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover<string>(presenter);
		var firstShowTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		await popover.CloseAsync("First", TestContext.Current.CancellationToken);
		await firstShowTask;
		var secondShowTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		await popover.CloseAsync("Second", TestContext.Current.CancellationToken);

		// Assert
		(await secondShowTask).Result.Should().Be("Second");
		presenter.HideCount.Should().Be(2);
		popover.IsOpen.Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CloseAsync_ShownAgainWithAHiddenAnchor_FaultsWithInvalidPopoverOperationException()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		var firstShowTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await firstShowTask;
		Anchor.IsVisible = false;
		await Assert.ThrowsAsync<PopoverAnchorUnavailableException>(() => popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken));

		// Act & Assert
		await Assert.ThrowsAsync<InvalidPopoverOperationException>(() => popover.CloseAsync(TestContext.Current.CancellationToken));
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CloseAsync_TokenCanceledWhileAnotherCallCloses_FaultsAndStillCloses()
	{
		// Arrange
		var presenter = new FakePopoverPresenter { HideCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously) };
		var popover = CreatePopover(presenter);
		using var cancellationTokenSource = new CancellationTokenSource();
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		var firstCloseTask = popover.CloseAsync(TestContext.Current.CancellationToken);
		var secondCloseTask = popover.CloseAsync(cancellationTokenSource.Token);

		// Act
		await cancellationTokenSource.CancelAsync();

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => secondCloseTask);

		// Act
		presenter.HideCompletionSource.SetResult();
		await firstCloseTask;

		// Assert
		(await showTask).CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
		popover.IsOpen.Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CloseAsync_CanceledToken_FaultsAndKeepsPopoverOpen()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act & Assert
		await Assert.ThrowsAsync<OperationCanceledException>(() => popover.CloseAsync(new CancellationToken(true)));
		popover.IsOpen.Should().BeTrue();
		presenter.HideCount.Should().Be(0);

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CloseAsync_TokenCanceledWhileHiding_StillCloses()
	{
		// Arrange
		var presenter = new FakePopoverPresenter { HideCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously) };
		var popover = CreatePopover(presenter);
		using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		var closeTask = popover.CloseAsync(cancellationTokenSource.Token);

		// Act
		await cancellationTokenSource.CancelAsync();
		presenter.HideCompletionSource.SetResult();

		// Assert
		await closeTask;
		var result = await showTask;
		result.CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
		popover.IsOpen.Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CloseAsync_HideFails_ClosesPopoverAndFaultsWithTheHideException()
	{
		// Arrange
		var hideException = new InvalidOperationException("Hide failed");
		var popover = CreatePopover(new FakePopoverPresenter { HideException = hideException });
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => popover.CloseAsync(TestContext.Current.CancellationToken));

		// Assert
		Assert.Same(hideException, exception);
		popover.IsOpen.Should().BeFalse();
		var result = await showTask;
		result.CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);

		var secondPopover = CreatePopover(new FakePopoverPresenter());
		var secondShowTask = secondPopover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		await secondPopover.CloseAsync(TestContext.Current.CancellationToken);
		await secondShowTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CloseAsync_WhileOpening_HidesAfterShowingAndSkipsOpened()
	{
		// Arrange
		var presenter = new FakePopoverPresenter { ShowCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously) };
		var popover = CreatePopover(presenter);
		var openedCount = 0;
		popover.Opened += (_, _) => openedCount++;
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		var closeTask = popover.CloseAsync(TestContext.Current.CancellationToken);

		// Assert
		presenter.HideCount.Should().Be(0);

		presenter.ShowCompletionSource.SetResult();
		await closeTask;
		var result = await showTask;

		presenter.HideCount.Should().Be(1);
		openedCount.Should().Be(0);
		result.CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CloseAsync_WhileOpeningAndShowFails_FaultsWithInvalidPopoverOperationException()
	{
		// Arrange
		var presenter = new FakePopoverPresenter { ShowCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously) };
		var popover = CreatePopover(presenter);
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		var closeTask = popover.CloseAsync(TestContext.Current.CancellationToken);

		// Act
		presenter.ShowCompletionSource.SetException(new InvalidOperationException("Show failed"));

		// Assert
		await Assert.ThrowsAsync<InvalidOperationException>(() => showTask);
		await Assert.ThrowsAsync<InvalidPopoverOperationException>(() => closeTask);
		presenter.HideCount.Should().Be(0);
		popover.IsOpen.Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CloseAsync_CalledTwiceWhileOpeningAndShowFails_FaultsBothCalls()
	{
		// Arrange
		var presenter = new FakePopoverPresenter { ShowCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously) };
		var popover = CreatePopover(presenter);
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		var firstCloseTask = popover.CloseAsync(TestContext.Current.CancellationToken);
		var secondCloseTask = popover.CloseAsync(TestContext.Current.CancellationToken);

		// Act
		presenter.ShowCompletionSource.SetException(new InvalidOperationException("Show failed"));

		// Assert
		await Assert.ThrowsAsync<InvalidOperationException>(() => showTask);
		await Assert.ThrowsAsync<InvalidPopoverOperationException>(() => firstCloseTask);
		await Assert.ThrowsAsync<InvalidPopoverOperationException>(() => secondCloseTask);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CloseAsync_ObjectPopoverWithOnlyAToken_UsesItAsTheToken()
	{
		// Arrange
		var popover = CreatePopover<object>(new FakePopoverPresenter());
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act & Assert
		await Assert.ThrowsAsync<OperationCanceledException>(() => popover.CloseAsync(new CancellationToken(true)));
		popover.IsOpen.Should().BeTrue();

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CloseAsync_ObjectPopoverWithAToken_ClosesWithNullResult()
	{
		// Arrange
		var popover = CreatePopover<object>(new FakePopoverPresenter());
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		await popover.CloseAsync(TestContext.Current.CancellationToken);
		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
		result.Result.Should().BeNull();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task DismissedByUser_CompletesWithDismissedByUser()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		presenter.DismissByUser();
		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.DismissedByUser);
		result.WasDismissedByTappingOutsideOfPopover.Should().BeTrue();
		presenter.HideCount.Should().Be(0);
		popover.IsOpen.Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task DismissedByUser_WhileOpening_CompletesAndSkipsOpened()
	{
		// Arrange
		var presenter = new FakePopoverPresenter { ShowCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously) };
		var popover = CreatePopover(presenter);
		var openedCount = 0;
		popover.Opened += (_, _) => openedCount++;
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		presenter.DismissByUser();
		presenter.ShowCompletionSource.SetResult();
		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.DismissedByUser);
		openedCount.Should().Be(0);
		popover.IsOpen.Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task DismissedByUser_FromAPreviousPresentation_IsIgnored()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var firstShowTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		var firstRequest = presenter.Request ?? throw new InvalidOperationException("The popover was not shown.");
		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await firstShowTask;
		var secondShowTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		firstRequest.HandleNativePopoverClosed(PopoverCloseReason.DismissedByUser);

		// Assert
		popover.IsOpen.Should().BeTrue();
		secondShowTask.IsCompleted.Should().BeFalse();

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await secondShowTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task NativeCloseWithAnchorUnloaded_CompletesWithAnchorUnloaded()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		presenter.CloseNatively(PopoverCloseReason.AnchorUnloaded);
		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.AnchorUnloaded);
		popover.IsOpen.Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task WindowDestroying_CompletesWithWindowDestroyed()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		((IWindow)Window).Destroying();
		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.WindowDestroyed);
		presenter.HideCount.Should().Be(1);
		popover.IsOpen.Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task WindowDestroying_WhileHidePending_CompletesAtOnce()
	{
		// Arrange
		var presenter = new FakePopoverPresenter { HideCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously) };
		var popover = CreatePopover(presenter);
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		((IWindow)Window).Destroying();
		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.WindowDestroyed);
		popover.IsOpen.Should().BeFalse();

		presenter.HideCompletionSource.SetResult();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task WindowDestroying_HideThrowsSynchronously_StillCompletesWithWindowDestroyed()
	{
		// Arrange
		var presenter = new FakePopoverPresenter { ThrowsSynchronouslyFromHide = true };
		var popover = CreatePopover(presenter);
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		((IWindow)Window).Destroying();
		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.WindowDestroyed);
		popover.IsOpen.Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task WindowDestroying_HideFails_TracesTheHideException()
	{
		// Arrange
		const string faultMessage = "The hide of WindowDestroying_HideFails_TracesTheHideException failed";
		using var faultTrace = new FaultTraceListener(faultMessage);
		var popover = CreatePopover(new FakePopoverPresenter { HideException = new InvalidOperationException(faultMessage) });
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		((IWindow)Window).Destroying();
		var result = await showTask;
		var tracedMessage = await faultTrace.FaultTracedTask.WaitAsync(TestContext.Current.CancellationToken);

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.WindowDestroyed);
		tracedMessage.Should().Contain(nameof(PopoverCloseReason.WindowDestroyed));
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task AnchorUnavailable_HideFails_ClosesPopoverAndTracesTheHideException()
	{
		// Arrange
		const string faultMessage = "The hide of AnchorUnavailable_HideFails_ClosesPopoverAndTracesTheHideException failed";
		using var faultTrace = new FaultTraceListener(faultMessage);
		var presenter = new FakePopoverPresenter { HideException = new InvalidOperationException(faultMessage) };
		var popover = CreatePopover(presenter);
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		presenter.ReportAnchorUnavailable();
		var result = await showTask;
		var tracedMessage = await faultTrace.FaultTracedTask.WaitAsync(TestContext.Current.CancellationToken);

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.AnchorUnavailable);
		popover.IsOpen.Should().BeFalse();
		tracedMessage.Should().Contain(nameof(PopoverCloseReason.AnchorUnavailable));
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task WindowDestroying_WhileOpening_CompletesAtOnceAndHidesAfterShowing()
	{
		// Arrange
		var presenter = new FakePopoverPresenter { ShowCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously) };
		var popover = CreatePopover(presenter);
		var openedCount = 0;
		popover.Opened += (_, _) => openedCount++;
		IPopoverResult? closedResult = null;
		popover.Closed += (_, result) => closedResult = result;
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		((IWindow)Window).Destroying();

		// Assert
		Assert.NotNull(closedResult);
		closedResult.CloseReason.Should().Be(PopoverCloseReason.WindowDestroyed);
		popover.IsOpen.Should().BeFalse();
		presenter.HideCount.Should().Be(0);

		presenter.ShowCompletionSource.SetResult();
		var result = await showTask;

		result.CloseReason.Should().Be(PopoverCloseReason.WindowDestroyed);
		openedCount.Should().Be(0);
		await presenter.HideStartedTask;
		presenter.HideCount.Should().Be(1);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task LateHide_AfterWindowDestroyed_DoesNotCloseTheNextPresentation()
	{
		// Arrange
		var presenterInWindowA = new FakePopoverPresenter { HideCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously) };
		var presenterInWindowB = new FakePopoverPresenter();
		var presenters = new Queue<FakePopoverPresenter>([presenterInWindowA, presenterInWindowB]);
		var popover = new Popover { CreatePresenter = presenters.Dequeue };
		var anchorInWindowB = CreateArrangedAnchorInNewWindow(out _);
		Task<IPopoverResult>? showTaskInWindowB = null;
		popover.Closed += (_, _) => showTaskInWindowB ??= popover.ShowAsync(anchorInWindowB, token: TestContext.Current.CancellationToken);

		var showTaskInWindowA = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		var closeTask = popover.CloseAsync(TestContext.Current.CancellationToken);

		// Act
		((IWindow)Window).Destroying();
		presenterInWindowA.HideCompletionSource.SetResult();
		await closeTask;
		var resultInWindowA = await showTaskInWindowA;

		// Assert
		resultInWindowA.CloseReason.Should().Be(PopoverCloseReason.WindowDestroyed);
		popover.IsOpen.Should().BeTrue();
		presenterInWindowB.HideCount.Should().Be(0);
		Assert.NotNull(showTaskInWindowB);
		showTaskInWindowB.IsCompleted.Should().BeFalse();

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTaskInWindowB;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task GenericPopover_CloseAsyncWithResult_ReturnsResult()
	{
		// Arrange
		var popover = CreatePopover<string>(new FakePopoverPresenter());
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		await popover.CloseAsync("Result", TestContext.Current.CancellationToken);
		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
		result.Result.Should().Be("Result");
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task GenericPopover_CloseAsyncWithoutResult_ReturnsDefault()
	{
		// Arrange
		var popover = CreatePopover<int>(new FakePopoverPresenter());
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		await popover.CloseAsync(TestContext.Current.CancellationToken);
		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
		result.Result.Should().Be(0);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task GenericPopover_DismissedByUser_ReferenceTypeResultIsNull()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover<string>(presenter);
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		presenter.DismissByUser();
		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.DismissedByUser);
		result.Result.Should().BeNull();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CloseAsyncT_WindowDestroyedDuringHide_ResultHasNoValue()
	{
		// Arrange
		var presenter = new FakePopoverPresenter { HideCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously) };
		var popover = CreatePopover<string>(presenter);
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		var closeTask = popover.TryCloseAsync("x", TestContext.Current.CancellationToken);

		// Act
		((IWindow)Window).Destroying();
		presenter.HideCompletionSource.SetResult();
		var showResult = await showTask;
		var closeResult = await closeTask;

		// Assert
		showResult.CloseReason.Should().Be(PopoverCloseReason.WindowDestroyed);
		showResult.Result.Should().BeNull();
		Assert.Same(showResult, closeResult.Value);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_AnchorDisabled_BindingOnThePopoverIsEnabledFollowsTheViewModel()
	{
		// Arrange
		var viewModel = new BusyViewModel { IsNotBusy = false };
		var popover = CreatePopover(new FakePopoverPresenter());
		popover.SetBinding(VisualElement.IsEnabledProperty, static (BusyViewModel busyViewModel) => busyViewModel.IsNotBusy);
		Anchor.BindingContext = viewModel;
		Anchor.IsEnabled = false;

		// Act
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Assert
		popover.IsEnabled.Should().BeFalse();

		// Act
		viewModel.IsNotBusy = true;

		// Assert
		popover.IsEnabled.Should().BeTrue();

		// Act
		viewModel.IsNotBusy = false;

		// Assert
		popover.IsEnabled.Should().BeFalse();

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_RightToLeftAnchor_PopoverAndItsContentAreRightToLeft()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		var label = new Label();
		popover.Content = label;
		Anchor.FlowDirection = FlowDirection.RightToLeft;

		// Act
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Assert
		((IVisualElementController)popover).EffectiveFlowDirection.HasFlag(EffectiveFlowDirection.RightToLeft).Should().BeTrue();
		((IVisualElementController)label).EffectiveFlowDirection.HasFlag(EffectiveFlowDirection.RightToLeft).Should().BeTrue();

		// Act
		Anchor.FlowDirection = FlowDirection.LeftToRight;

		// Assert
		((IVisualElementController)popover).EffectiveFlowDirection.HasFlag(EffectiveFlowDirection.RightToLeft).Should().BeFalse();

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	internal sealed class BusyViewModel : System.ComponentModel.INotifyPropertyChanged
	{
		bool isNotBusy;

		public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

		public bool IsNotBusy
		{
			get => isNotBusy;
			set
			{
				isNotBusy = value;
				PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsNotBusy)));
			}
		}
	}

	sealed class FaultTraceListener : TraceListener
	{
		readonly string faultMessage;
		readonly TaskCompletionSource<string> faultTracedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public FaultTraceListener(string faultMessage)
		{
			this.faultMessage = faultMessage;
			Trace.Listeners.Add(this);
		}

		public Task<string> FaultTracedTask => faultTracedSource.Task;

		public override void Write(string? message) => WriteLine(message);

		public override void WriteLine(string? message)
		{
			if (message?.Contains(faultMessage, StringComparison.Ordinal) is true)
			{
				faultTracedSource.TrySetResult(message);
			}
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				Trace.Listeners.Remove(this);
			}

			base.Dispose(disposing);
		}
	}
}