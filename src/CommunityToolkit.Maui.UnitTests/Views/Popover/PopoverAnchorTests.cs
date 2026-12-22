using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class PopoverAnchorTests : BasePopoverTest
{
	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_AnchorNotInWindow_FaultsWithPopoverAnchorUnavailableException()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);

		// Act
		var exception = await Assert.ThrowsAsync<PopoverAnchorUnavailableException>(() => popover.ShowAsync(new Button(), token: TestContext.Current.CancellationToken));

		// Assert
		exception.Message.Should().Be("The anchor is not in a window.");
		popover.IsOpen.Should().BeFalse();
		popover.Parent.Should().BeNull();
		presenter.ShowCount.Should().Be(0);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_AnchorHidden_FaultsWithPopoverAnchorUnavailableException()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		Anchor.IsVisible = false;

		// Act
		var exception = await Assert.ThrowsAsync<PopoverAnchorUnavailableException>(() => popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken));

		// Assert
		exception.Message.Should().Be("The anchor or one of its parents is hidden.");
		presenter.ShowCount.Should().Be(0);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_AncestorOfAnchorHidden_FaultsWithPopoverAnchorUnavailableException()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		Window.Page = new ContentPage { Content = new VerticalStackLayout { IsVisible = false, Children = { Anchor } } };
		Anchor.Arrange(new Rect(0, 0, 100, 40));

		// Act & Assert
		await Assert.ThrowsAsync<PopoverAnchorUnavailableException>(() => popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken));
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_AnchorArrangedAtZeroSize_FaultsWithPopoverAnchorUnavailableException()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		var notLaidOutAnchor = new Button();
		Window.Page = new ContentPage { Content = notLaidOutAnchor };
		notLaidOutAnchor.Arrange(new Rect(0, 0, 0, 0));

		// Act
		var exception = await Assert.ThrowsAsync<PopoverAnchorUnavailableException>(() => popover.ShowAsync(notLaidOutAnchor, token: TestContext.Current.CancellationToken));

		// Assert
		notLaidOutAnchor.Width.Should().Be(0);
		exception.Message.Should().Be("The anchor has no size.");
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_AnchorNotArrangedYet_ShowsAfterTheAnchorIsArranged()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var unarrangedAnchor = new Button();
		Window.Page = new ContentPage { Content = unarrangedAnchor };

		// Act
		var showTask = popover.ShowAsync(unarrangedAnchor, token: TestContext.Current.CancellationToken);
		var isOpenWhileWaiting = popover.IsOpen;
		var showCountWhileWaiting = presenter.ShowCount;
		unarrangedAnchor.Arrange(new Rect(0, 0, 100, 40));
		await presenter.ShownTask;

		// Assert
		isOpenWhileWaiting.Should().BeTrue();
		showCountWhileWaiting.Should().Be(0);
		presenter.ShowCount.Should().Be(1);

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		(await showTask).CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_AnchorUnloadedWhileWaitingForTheArrange_FaultsWithPopoverAnchorUnavailableException()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var unarrangedAnchor = new Button();
		Window.Page = new ContentPage { Content = unarrangedAnchor };
		var uiThread = new QueueingSynchronizationContext();
		Task<IPopoverResult> showTask;

		// Act
		// The show releases the anchor in a continuation: an app's UI thread runs it after the navigation, but the thread pool can run it
		// while Window.Page still walks the old page's logical tree, which fails with "Collection was modified"
		using (new SynchronizationContextScope(uiThread))
		{
			showTask = popover.ShowAsync(unarrangedAnchor, token: TestContext.Current.CancellationToken);
			Window.Page = new ContentPage { Content = new Label() };
			uiThread.RunQueuedPosts();
		}

		var exception = await Assert.ThrowsAsync<PopoverAnchorUnavailableException>(() => showTask);

		// Assert
		exception.Message.Should().Be("The anchor is not in a window.");
		presenter.ShowCount.Should().Be(0);
		presenter.HideCount.Should().Be(0);
		popover.IsOpen.Should().BeFalse();
		popover.Parent.Should().BeNull();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_TokenCanceledWhileWaitingForTheArrange_FaultsAndReleasesTheWindow()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var unarrangedAnchor = new Button();
		Window.Page = new ContentPage { Content = unarrangedAnchor };
		using var cancellationTokenSource = new CancellationTokenSource();
		var showTask = popover.ShowAsync(unarrangedAnchor, token: cancellationTokenSource.Token);

		// Act
		await cancellationTokenSource.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => showTask);

		// Assert
		popover.IsOpen.Should().BeFalse();
		presenter.ShowCount.Should().Be(0);

		var nextPopover = CreatePopover(new FakePopoverPresenter());
		unarrangedAnchor.Arrange(new Rect(0, 0, 100, 40));
		var nextShowTask = nextPopover.ShowAsync(unarrangedAnchor, token: TestContext.Current.CancellationToken);
		nextPopover.IsOpen.Should().BeTrue();
		await nextPopover.CloseAsync(TestContext.Current.CancellationToken);
		await nextShowTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_TokenCanceledWhilePresenterWaitsBeforePresenting_FaultsAndReleasesTheWindow()
	{
		// Arrange
		var presenter = new FakePopoverPresenter { ShowCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously), StopsShowingWhenTheTokenIsCanceled = true };
		var popover = CreatePopover(presenter);
		using var cancellationTokenSource = new CancellationTokenSource();
		var showTask = popover.ShowAsync(Anchor, token: cancellationTokenSource.Token);
		await presenter.ShownTask;

		// Act
		await cancellationTokenSource.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => showTask);

		// Assert
		(presenter.Request ?? throw new InvalidOperationException("The popover was not shown.")).Token.Should().Be(cancellationTokenSource.Token);
		popover.IsOpen.Should().BeFalse();

		var nextPopover = CreatePopover(new FakePopoverPresenter());
		var nextShowTask = nextPopover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		nextPopover.IsOpen.Should().BeTrue();
		await nextPopover.CloseAsync(TestContext.Current.CancellationToken);
		await nextShowTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_CloseAsyncWhileWaitingForTheArrange_CompletesWithClosedByAppWithoutShowing()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var unarrangedAnchor = new Button();
		Window.Page = new ContentPage { Content = unarrangedAnchor };
		var closedCount = 0;
		var openedCount = 0;
		popover.Closed += (_, _) => closedCount++;
		popover.Opened += (_, _) => openedCount++;
		var uiThread = new QueueingSynchronizationContext();
		Task<IPopoverResult> showTask;
		Task closeTask;

		// Act
		using (new SynchronizationContextScope(uiThread))
		{
			showTask = popover.ShowAsync(unarrangedAnchor, token: TestContext.Current.CancellationToken);
			closeTask = popover.CloseAsync(TestContext.Current.CancellationToken);
			uiThread.RunQueuedPosts();
		}

		await closeTask;
		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
		closedCount.Should().Be(1);
		openedCount.Should().Be(0);
		presenter.ShowCount.Should().Be(0);
		presenter.HideCount.Should().Be(0);
		popover.IsOpen.Should().BeFalse();
		popover.Parent.Should().BeNull();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_CloseAsyncWhileWaitingForTheArrange_ShowResumesBeforeTheCloseReturns_CompletesWithClosedByApp()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var unarrangedAnchor = new Button();
		Window.Page = new ContentPage { Content = unarrangedAnchor };
		var closedCount = 0;
		var openedCount = 0;
		popover.Closed += (_, _) => closedCount++;
		popover.Opened += (_, _) => openedCount++;
		Task<IPopoverResult> showTask;
		Task closeTask;

		// Act
		using (new SynchronizationContextScope(new InlineSynchronizationContext()))
		{
			showTask = popover.ShowAsync(unarrangedAnchor, token: TestContext.Current.CancellationToken);
			closeTask = popover.CloseAsync(TestContext.Current.CancellationToken);
		}

		await closeTask;
		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
		closedCount.Should().Be(1);
		openedCount.Should().Be(0);
		presenter.ShowCount.Should().Be(0);
		presenter.HideCount.Should().Be(0);
		popover.IsOpen.Should().BeFalse();
		popover.Parent.Should().BeNull();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_WindowDestroyedWhileWaitingForTheArrange_CompletesWithWindowDestroyed()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var unarrangedAnchor = new Button();
		Window.Page = new ContentPage { Content = unarrangedAnchor };
		var closedCount = 0;
		popover.Closed += (_, _) => closedCount++;
		var uiThread = new QueueingSynchronizationContext();
		Task<IPopoverResult> showTask;

		// Act
		using (new SynchronizationContextScope(uiThread))
		{
			showTask = popover.ShowAsync(unarrangedAnchor, token: TestContext.Current.CancellationToken);
			((IWindow)Window).Destroying();
			uiThread.RunQueuedPosts();
		}

		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.WindowDestroyed);
		closedCount.Should().Be(1);
		presenter.ShowCount.Should().Be(0);
		presenter.HideCount.Should().Be(0);
		popover.IsOpen.Should().BeFalse();
		popover.Parent.Should().BeNull();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_WindowDestroyedWhileWaitingForTheArrange_ShowResumesBeforeTheDestroyingReturns_CompletesWithWindowDestroyed()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var unarrangedAnchor = new Button();
		Window.Page = new ContentPage { Content = unarrangedAnchor };
		var closedCount = 0;
		popover.Closed += (_, _) => closedCount++;
		Task<IPopoverResult> showTask;

		// Act
		using (new SynchronizationContextScope(new InlineSynchronizationContext()))
		{
			showTask = popover.ShowAsync(unarrangedAnchor, token: TestContext.Current.CancellationToken);
			((IWindow)Window).Destroying();
		}

		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.WindowDestroyed);
		closedCount.Should().Be(1);
		presenter.ShowCount.Should().Be(0);
		presenter.HideCount.Should().Be(0);
		popover.IsOpen.Should().BeFalse();
		popover.Parent.Should().BeNull();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_CloseAsyncBetweenTheArrangeAndTheContinuation_DoesNotShow()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var unarrangedAnchor = new Button();
		Window.Page = new ContentPage { Content = unarrangedAnchor };
		var uiThread = new QueueingSynchronizationContext();
		Task<IPopoverResult> showTask;
		Task closeTask;

		// Act
		using (new SynchronizationContextScope(uiThread))
		{
			showTask = popover.ShowAsync(unarrangedAnchor, token: TestContext.Current.CancellationToken);
			unarrangedAnchor.Arrange(new Rect(0, 0, 100, 40));
			closeTask = popover.CloseAsync(TestContext.Current.CancellationToken);
			uiThread.RunQueuedPosts();
		}

		await closeTask;
		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
		presenter.ShowCount.Should().Be(0);
		presenter.HideCount.Should().Be(0);
		popover.IsOpen.Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_TokenCanceledBetweenTheArrangeAndTheContinuation_FaultsWithoutShowing()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var unarrangedAnchor = new Button();
		Window.Page = new ContentPage { Content = unarrangedAnchor };
		var uiThread = new QueueingSynchronizationContext();
		using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		Task<IPopoverResult> showTask;
		Task cancelTask;

		// Act
		using (new SynchronizationContextScope(uiThread))
		{
			showTask = popover.ShowAsync(unarrangedAnchor, token: cancellationTokenSource.Token);
			unarrangedAnchor.Arrange(new Rect(0, 0, 100, 40));
			cancelTask = cancellationTokenSource.CancelAsync();
			uiThread.RunQueuedPosts();
		}

		await cancelTask;

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => showTask);
		presenter.ShowCount.Should().Be(0);
		popover.IsOpen.Should().BeFalse();
		popover.Parent.Should().BeNull();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_AnchorHiddenWhileWaitingForTheArrange_FaultsAndReleasesTheWindow()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var unarrangedAnchor = new Button();
		Window.Page = new ContentPage { Content = unarrangedAnchor };
		var showTask = popover.ShowAsync(unarrangedAnchor, token: TestContext.Current.CancellationToken);

		// Act
		unarrangedAnchor.IsVisible = false;
		var exception = await Assert.ThrowsAsync<PopoverAnchorUnavailableException>(() => showTask);

		// Assert
		exception.Message.Should().Be("The anchor or one of its parents is hidden.");
		presenter.ShowCount.Should().Be(0);
		popover.IsOpen.Should().BeFalse();

		unarrangedAnchor.IsVisible = true;
		unarrangedAnchor.Arrange(new Rect(0, 0, 100, 40));
		var nextPopover = CreatePopover(new FakePopoverPresenter());
		var nextShowTask = nextPopover.ShowAsync(unarrangedAnchor, token: TestContext.Current.CancellationToken);
		nextPopover.IsOpen.Should().BeTrue();
		await nextPopover.CloseAsync(TestContext.Current.CancellationToken);
		await nextShowTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowAsync_AnchorWithZeroOpacity_Shows()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		Anchor.Opacity = 0;

		// Act
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Assert
		popover.IsOpen.Should().BeTrue();

		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[InlineData(nameof(PopoverAnchorAvailability.NotInWindow), "The anchor is not in a window.")]
	[InlineData(nameof(PopoverAnchorAvailability.NotLaidOut), "The anchor has no size.")]
	[InlineData(nameof(PopoverAnchorAvailability.Hidden), "The anchor or one of its parents is hidden.")]
	[InlineData(nameof(PopoverAnchorAvailability.OutsideWindow), "The anchor is entirely outside its window, for example scrolled out of view.")]
	public async Task ShowAsync_PresenterReportsAnchorUnavailable_FaultsWithPopoverAnchorUnavailableException(string availabilityName, string expectedMessage)
	{
		// Arrange
		var presenter = new FakePopoverPresenter { AnchorAvailability = Enum.Parse<PopoverAnchorAvailability>(availabilityName) };
		var popover = CreatePopover(presenter);

		// Act
		var exception = await Assert.ThrowsAsync<PopoverAnchorUnavailableException>(() => popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken));

		// Assert
		exception.Message.Should().Be(expectedMessage);
		presenter.ShowCount.Should().Be(0);
		popover.IsOpen.Should().BeFalse();
		popover.Parent.Should().BeNull();
	}

	[Fact]
	public void PopoverAnchorUnavailableException_IsAnInvalidPopoverOperationException()
	{
		// Act
		var exception = new PopoverAnchorUnavailableException("message");

		// Assert
		Assert.IsType<InvalidPopoverOperationException>(exception, exactMatch: false);
		Assert.IsType<InvalidOperationException>(exception, exactMatch: false);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task AnchorHiddenWhileOpen_ClosesWithAnchorUnavailableAndHides()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		Anchor.IsVisible = false;
		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.AnchorUnavailable);
		presenter.HideCount.Should().Be(1);
		popover.IsOpen.Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task AncestorHiddenWhileOpen_ClosesWithAnchorUnavailable()
	{
		// Arrange
		var parent = new VerticalStackLayout { Children = { Anchor } };
		Window.Page = new ContentPage { Content = parent };
		Anchor.Arrange(new Rect(0, 0, 100, 40));
		var popover = CreatePopover(new FakePopoverPresenter());
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		parent.IsVisible = false;
		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.AnchorUnavailable);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task AnchorSizeBecomesZeroWhileOpen_ClosesWithAnchorUnavailable()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		Anchor.Arrange(new Rect(0, 0, 0, 0));
		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.AnchorUnavailable);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task PresenterReportsAnchorUnavailable_ClosesWithAnchorUnavailable()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		presenter.ReportAnchorUnavailable();
		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.AnchorUnavailable);
		presenter.HideCount.Should().Be(1);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task AnchorUnavailableWhileClosing_KeepsTheAppCloseReason()
	{
		// Arrange
		var presenter = new FakePopoverPresenter { HideCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously) };
		var popover = CreatePopover(presenter);
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		var closeTask = popover.CloseAsync(TestContext.Current.CancellationToken);

		// Act
		Anchor.IsVisible = false;
		presenter.ReportAnchorUnavailable();
		presenter.HideCompletionSource.SetResult();
		await closeTask;
		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.ClosedByApp);
		presenter.HideCount.Should().Be(1);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task AnchorUnloaded_ClosesWithAnchorUnloaded()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);

		// Act
		Window.Page = new ContentPage { Content = new Label() };
		var result = await showTask;

		// Assert
		result.CloseReason.Should().Be(PopoverCloseReason.AnchorUnloaded);
		presenter.HideCount.Should().Be(1);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task AfterClose_HidingTheAnchorDoesNothing()
	{
		// Arrange
		var presenter = new FakePopoverPresenter();
		var popover = CreatePopover(presenter);
		var showTask = popover.ShowAsync(Anchor, token: TestContext.Current.CancellationToken);
		await popover.CloseAsync(TestContext.Current.CancellationToken);
		await showTask;

		// Act
		Anchor.IsVisible = false;

		// Assert
		presenter.HideCount.Should().Be(1);
		popover.IsOpen.Should().BeFalse();
	}

	sealed class QueueingSynchronizationContext : SynchronizationContext
	{
		readonly Queue<(SendOrPostCallback Callback, object? State)> queuedPosts = new();

		public override void Post(SendOrPostCallback callback, object? state) => queuedPosts.Enqueue((callback, state));

		public void RunQueuedPosts()
		{
			while (queuedPosts.TryDequeue(out var post))
			{
				post.Callback(post.State);
			}
		}
	}

	// Runs a continuation before the call that completed its task returns, the order a thread-pool continuation can take on a busy test runner
	sealed class InlineSynchronizationContext : SynchronizationContext
	{
		public override void Post(SendOrPostCallback callback, object? state) => callback(state);
	}

	// Use a using block that ends before the test awaits: inside the scope, the test's own continuations would go to the context under test
	sealed class SynchronizationContextScope : IDisposable
	{
		readonly SynchronizationContext? previousContext = SynchronizationContext.Current;

		public SynchronizationContextScope(SynchronizationContext synchronizationContext) => SynchronizationContext.SetSynchronizationContext(synchronizationContext);

		public void Dispose() => SynchronizationContext.SetSynchronizationContext(previousContext);
	}
}