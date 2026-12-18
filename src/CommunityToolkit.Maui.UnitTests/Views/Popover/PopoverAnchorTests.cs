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
	public async Task ShowAsync_AnchorNotLaidOut_FaultsWithPopoverAnchorUnavailableException()
	{
		// Arrange
		var popover = CreatePopover(new FakePopoverPresenter());
		var notLaidOutAnchor = new Button();
		Window.Page = new ContentPage { Content = notLaidOutAnchor };

		// Act
		var exception = await Assert.ThrowsAsync<PopoverAnchorUnavailableException>(() => popover.ShowAsync(notLaidOutAnchor, token: TestContext.Current.CancellationToken));

		// Assert
		notLaidOutAnchor.Width.Should().BeLessThanOrEqualTo(0);
		exception.Message.Should().Be("The anchor has not been laid out. Show the popover once the anchor has loaded.");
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
	[InlineData(nameof(PopoverAnchorAvailability.NotLaidOut), "The anchor has not been laid out. Show the popover once the anchor has loaded.")]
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
		// Arrange & Act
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
}