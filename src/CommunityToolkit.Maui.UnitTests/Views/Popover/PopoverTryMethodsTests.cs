using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class PopoverTryMethodsTests : BasePopoverTest
{
	[Fact]
	public void TryShowAsync_NullAnchor_ThrowsArgumentNullExceptionAtTheCall()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => { _ = popover.TryShowAsync(null!, token: TestContext.Current.CancellationToken); });
	}

	[Fact]
	public void TryShowAsyncT_NullAnchor_ThrowsArgumentNullExceptionAtTheCall()
	{
		// Arrange
		var popover = CreatePopover<string>(new FakePopoverPresenter());

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => { _ = popover.TryShowAsync(null!, token: TestContext.Current.CancellationToken); });
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task TryShowAsync_ClosedByApp_ReturnsIPopoverResult()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		var showTask = popover.TryShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		await popover.CloseAsync(TestContext.Current.CancellationToken);
		var result = await showTask;

		// Assert
		var popoverResult = Assert.IsType<IPopoverResult>(result.Value, exactMatch: false);
		popoverResult.CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
		popoverResult.WasDismissedByTappingOutsideOfPopover.Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task TryShowAsync_AnchorUnavailable_ReturnsPopoverAnchorUnavailableException()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter { AnchorAvailability = PopoverAnchorAvailability.Hidden });

		// Act
		var result = await popover.TryShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Assert
		Assert.IsType<PopoverAnchorUnavailableException>(result.Value);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task TryShowAsync_AlreadyOpen_ReturnsInvalidPopoverOperationException()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		var result = await popover.TryShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Assert
		Assert.IsType<InvalidPopoverOperationException>(result.Value);

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task TryShowAsync_CanceledToken_ReturnsOperationCanceledException()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		await cancellationTokenSource.CancelAsync();

		// Act
		var result = await popover.TryShowAsync(Anchor, token: cancellationTokenSource.Token);

		// Assert
		Assert.IsType<OperationCanceledException>(result.Value, exactMatch: false);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task TryShowAsync_TokenCanceledWhileOpen_ReturnsOperationCanceledExceptionAndTryCloseAsyncStillCloses()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		var showTask = popover.TryShowAsync(Anchor, token: cancellationTokenSource.Token);

		// Act
		await cancellationTokenSource.CancelAsync();
		var showResult = await showTask;
		var closeResult = await popover.TryCloseAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.IsType<OperationCanceledException>(showResult.Value, exactMatch: false);
		Assert.IsType<IPopoverResult>(closeResult.Value, exactMatch: false);
		popover.IsOpen.Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task TryShowAsync_PresenterThrows_ReturnsTheSameException()
	{
		// Arrange
		var showException = new InvalidOperationException("Show failed");
		var popover = CreatePopover(new FakePopoverPresenter { ShowException = showException });

		// Act
		var result = await popover.TryShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Assert
		Assert.Same(showException, result.Value);
		popover.IsOpen.Should().BeFalse();

		var secondPopover = CreatePopover(new FakePopoverPresenter());
		var secondShowTask = secondPopover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		secondPopover.IsOpen.Should().BeTrue();

		await secondPopover.CloseAsync(TestContext.Current.CancellationToken);
		await secondShowTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task TryCloseAsync_Open_ReturnsTheClosedByAppResult()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		var closeResult = await popover.TryCloseAsync(TestContext.Current.CancellationToken);
		var showResult = await showTask;

		// Assert
		Assert.Same(showResult, closeResult.Value);
		showResult.CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task TryCloseAsync_NotOpen_ReturnsInvalidPopoverOperationException()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());

		// Act
		var result = await popover.TryCloseAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.IsType<InvalidPopoverOperationException>(result.Value);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task TryCloseAsync_AlreadyClosing_ReturnsInvalidPopoverOperationException()
	{
		// Arrange
		var presenter = new FakePopoverPresenter { HideCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously) };
		var popover = CreatePopover(presenter);
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		var firstCloseTask = popover.TryCloseAsync(TestContext.Current.CancellationToken);

		// Act
		var secondCloseResult = await popover.TryCloseAsync(TestContext.Current.CancellationToken);

		// Assert
		var exception = Assert.IsType<InvalidPopoverOperationException>(secondCloseResult.Value);
		exception.Message.Should().Be("The popover is already closing.");

		presenter.HideCompletionSource.SetResult();
		await firstCloseTask;
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task TryCloseAsync_CanceledToken_ReturnsOperationCanceledExceptionAndKeepsPopoverOpen()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		var result = await popover.TryCloseAsync(new CancellationToken(true));

		// Assert
		Assert.IsType<OperationCanceledException>(result.Value, exactMatch: false);
		popover.IsOpen.Should().BeTrue();

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task TryCloseAsync_HideFails_ReturnsTheExceptionAndClosesPopover()
	{
		// Arrange
		var hideException = new InvalidOperationException("Hide failed");
		var popover = CreatePopover(new FakePopoverPresenter { HideException = hideException });
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		var result = await popover.TryCloseAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Same(hideException, result.Value);
		popover.IsOpen.Should().BeFalse();
		(await showTask).CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task TryShowAsyncT_ClosedWithResult_ReturnsIPopoverResultT()
	{
		// Arrange
		var popover = CreatePopover<string>(new FakePopoverPresenter());
		var showTask = popover.TryShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		await popover.CloseAsync("Result", TestContext.Current.CancellationToken);
		var result = await showTask;

		// Assert
		var popoverResult = Assert.IsType<IPopoverResult<string>>(result.Value, exactMatch: false);
		popoverResult.Result.Should().Be("Result");
		popoverResult.CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task TryShowAsyncT_DismissedByUser_ReturnsDismissedResult()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover<bool>(presenter);
		var showTask = popover.TryShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		presenter.DismissByUser();
		var result = await showTask;

		// Assert
		var popoverResult = Assert.IsType<IPopoverResult<bool>>(result.Value, exactMatch: false);
		popoverResult.WasDismissedByTappingOutsideOfPopover.Should().BeTrue();
		popoverResult.CloseReason.Should().Be(PopoverCloseReason.DismissedByUser);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task TryCloseAsyncT_WithResult_ReturnsTheResultValue()
	{
		// Arrange
		var popover = CreatePopover<string>(new FakePopoverPresenter());
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		var closeResult = await popover.TryCloseAsync("Result", TestContext.Current.CancellationToken);
		await showTask;

		// Assert
		var popoverResult = Assert.IsType<IPopoverResult<string>>(closeResult.Value, exactMatch: false);
		popoverResult.Result.Should().Be("Result");
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task TryCloseAsyncT_ObjectPopoverWithOnlyAToken_UsesItAsTheToken()
	{
		// Arrange
		var popover = CreatePopover<object>(new FakePopoverPresenter());
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		var canceledCloseResult = await popover.TryCloseAsync(new CancellationToken(true));

		// Assert
		Assert.IsType<OperationCanceledException>(canceledCloseResult.Value, exactMatch: false);
		popover.IsOpen.Should().BeTrue();

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task TryShowAsync_SwitchWithoutDiscard_Compiles()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var showTask = popover.TryShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		presenter.DismissByUser();
		var message = await showTask switch
		{
			IPopoverResult { WasDismissedByTappingOutsideOfPopover: true } popoverResult => $"Closed: {popoverResult.CloseReason}",
			IPopoverResult => "Closed by the app",
			OperationCanceledException => "Canceled",
			Exception exception => $"Failed: {exception.Message}"
		};

		// Assert
		message.Should().Be("Closed: DismissedByUser");
	}
}