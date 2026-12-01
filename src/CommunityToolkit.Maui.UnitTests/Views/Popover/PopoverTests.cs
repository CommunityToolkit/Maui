using CommunityToolkit.Maui.Views;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class PopoverTests : BaseViewTest
{
	readonly Button anchor = new();
	readonly Window window;

	public PopoverTests()
	{
		window = Application.Current?.Windows[0] ?? throw new InvalidOperationException("Unable to locate Window");
		window.Page = new ContentPage { Content = anchor };
	}

	[Fact]
	public async Task ShowAsync_NullAnchor_ThrowsArgumentNullException()
	{
		var popover = CreatePopover(out _);

		await Assert.ThrowsAsync<ArgumentNullException>(() => popover.ShowAsync(null!, token: TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task ShowAsync_AnchorNotInWindow_ThrowsInvalidOperationException()
	{
		var popover = CreatePopover(out var presenter);

		await Assert.ThrowsAsync<InvalidOperationException>(() => popover.ShowAsync(new Button(), token: TestContext.Current.CancellationToken));
		presenter.ShowCount.Should().Be(0);
	}

	[Fact]
	public async Task ShowAsync_PopoverHasParent_ThrowsInvalidOperationException()
	{
		var popover = CreatePopover(out _);
		_ = new VerticalStackLayout { popover };

		await Assert.ThrowsAsync<InvalidOperationException>(() => popover.ShowAsync(anchor, token: TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task ShowAsync_CanceledToken_ThrowsOperationCanceledException()
	{
		var popover = CreatePopover(out var presenter);

		await Assert.ThrowsAsync<OperationCanceledException>(() => popover.ShowAsync(anchor, token: new CancellationToken(true)));
		presenter.ShowCount.Should().Be(0);
		popover.IsOpen.Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_AlreadyOpen_ThrowsInvalidOperationException()
	{
		var popover = CreatePopover(out _);
		var showTask = popover.ShowAsync(anchor, token: TestContext.Current.CancellationToken);

		await Assert.ThrowsAsync<InvalidOperationException>(() => popover.ShowAsync(anchor, token: TestContext.Current.CancellationToken));

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_AnotherPopoverOpenInWindow_ThrowsInvalidOperationException()
	{
		var firstPopover = CreatePopover(out _);
		var secondPopover = CreatePopover(out var secondPresenter);
		var showTask = firstPopover.ShowAsync(anchor, token: TestContext.Current.CancellationToken);

		await Assert.ThrowsAsync<InvalidOperationException>(() => secondPopover.ShowAsync(anchor, token: TestContext.Current.CancellationToken));
		secondPresenter.ShowCount.Should().Be(0);

		await firstPopover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_OpensPopoverWithOptionsAndAnchorAsParent()
	{
		var options = new PopoverOptions { Placement = PopoverPlacement.Top, CanBeDismissedByTappingOutsideOfPopover = false };
		var popover = CreatePopover(out var presenter);
		var openedCount = 0;
		popover.Opened += (_, _) => openedCount++;
		anchor.BindingContext = "Anchor context";

		var showTask = popover.ShowAsync(anchor, options, TestContext.Current.CancellationToken);

		popover.IsOpen.Should().BeTrue();
		openedCount.Should().Be(1);
		presenter.Anchor.Should().Be(anchor);
		presenter.Options.Should().Be(options);
		popover.Parent.Should().Be(anchor);
		popover.BindingContext.Should().Be("Anchor context");

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_NullOptions_UsesDefaultOptions()
	{
		var popover = CreatePopover(out var presenter);

		var showTask = popover.ShowAsync(anchor, token: TestContext.Current.CancellationToken);

		presenter.Options.Should().Be(new PopoverOptions());

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CloseAsync_ClosesPopoverAndReleasesAnchor()
	{
		var popover = CreatePopover(out var presenter);
		PopoverResult? closedResult = null;
		popover.Closed += (_, result) => closedResult = result;

		var showTask = popover.ShowAsync(anchor, token: TestContext.Current.CancellationToken);
		await popover.CloseAsync(TestContext.Current.CancellationToken);
		var result = await showTask;

		result.CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
		closedResult.Should().Be(result);
		presenter.HideCount.Should().Be(1);
		popover.IsOpen.Should().BeFalse();
		popover.Parent.Should().BeNull();
	}

	[Fact]
	public async Task CloseAsync_NotOpen_ThrowsInvalidOperationException()
	{
		var popover = CreatePopover(out _);

		await Assert.ThrowsAsync<InvalidOperationException>(() => popover.CloseAsync(TestContext.Current.CancellationToken));
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CloseAsync_HideFails_KeepsPopoverOpen()
	{
		var popover = CreatePopover(out _, new FakePopoverPresenter { HideException = new InvalidOperationException("Hide failed") });
		var showTask = popover.ShowAsync(anchor, token: TestContext.Current.CancellationToken);

		await Assert.ThrowsAsync<InvalidOperationException>(() => popover.CloseAsync(TestContext.Current.CancellationToken));

		popover.IsOpen.Should().BeTrue();
		showTask.IsCompleted.Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_PresenterFails_ReleasesAnchorAndRethrows()
	{
		var popover = CreatePopover(out _, new FakePopoverPresenter { ShowException = new InvalidOperationException("Show failed") });

		await Assert.ThrowsAsync<InvalidOperationException>(() => popover.ShowAsync(anchor, token: TestContext.Current.CancellationToken));

		popover.IsOpen.Should().BeFalse();
		popover.Parent.Should().BeNull();

		var secondPopover = CreatePopover(out _);
		var showTask = secondPopover.ShowAsync(anchor, token: TestContext.Current.CancellationToken);
		secondPopover.IsOpen.Should().BeTrue();

		await secondPopover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task DismissedByUser_CompletesWithDismissedByUser()
	{
		var popover = CreatePopover(out var presenter);

		var showTask = popover.ShowAsync(anchor, token: TestContext.Current.CancellationToken);
		presenter.DismissByUser();
		var result = await showTask;

		result.CloseReason.Should().Be(PopoverCloseReason.DismissedByUser);
		presenter.HideCount.Should().Be(0);
		popover.IsOpen.Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_AfterClose_OpensAgain()
	{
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

		var firstShowTask = popover.ShowAsync(anchor, token: TestContext.Current.CancellationToken);
		presenters[0].DismissByUser();
		await firstShowTask;

		var secondShowTask = popover.ShowAsync(anchor, token: TestContext.Current.CancellationToken);
		popover.IsOpen.Should().BeTrue();
		await popover.CloseAsync(TestContext.Current.CancellationToken);
		var result = await secondShowTask;

		presenters.Should().HaveCount(2);
		result.CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_TokenCanceledWhileOpen_StopsWaitingAndKeepsPopoverOpen()
	{
		var popover = CreatePopover(out _);
		using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

		var showTask = popover.ShowAsync(anchor, token: cancellationTokenSource.Token);
		await cancellationTokenSource.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => showTask);
		popover.IsOpen.Should().BeTrue();

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		popover.IsOpen.Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task WindowDestroying_CompletesWithWindowDestroyed()
	{
		var popover = CreatePopover(out var presenter);

		var showTask = popover.ShowAsync(anchor, token: TestContext.Current.CancellationToken);
		((IWindow)window).Destroying();
		var result = await showTask;

		result.CloseReason.Should().Be(PopoverCloseReason.WindowDestroyed);
		presenter.HideCount.Should().Be(1);
		popover.IsOpen.Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task GenericPopover_CloseAsyncWithResult_ReturnsResult()
	{
		var popover = new Popover<string> { CreatePresenter = () => new FakePopoverPresenter() };

		var showTask = popover.ShowAsync(anchor, token: TestContext.Current.CancellationToken);
		await popover.CloseAsync("Result", TestContext.Current.CancellationToken);
		var result = await showTask;

		result.CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
		result.Result.Should().Be("Result");
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task GenericPopover_DismissedByUser_ReturnsDefaultResult()
	{
		var presenter = new FakePopoverPresenter();
		var popover = new Popover<string> { CreatePresenter = () => presenter };

		var showTask = popover.ShowAsync(anchor, token: TestContext.Current.CancellationToken);
		presenter.DismissByUser();
		var result = await showTask;

		result.CloseReason.Should().Be(PopoverCloseReason.DismissedByUser);
		result.Result.Should().BeNull();
	}

	static Popover CreatePopover(out FakePopoverPresenter presenter, FakePopoverPresenter? fakePresenter = null)
	{
		var popoverPresenter = fakePresenter ?? new FakePopoverPresenter();
		presenter = popoverPresenter;
		return new Popover { CreatePresenter = () => popoverPresenter };
	}
}
