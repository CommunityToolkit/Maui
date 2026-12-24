using System.Runtime.CompilerServices;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.Popover)]
[Collection(TestCollections.DisableParallelization)]
public partial class PopoverTests : PopupWindowHostTestBase
{
	const int nativeStateTimeout = 5000;
	const int scenarioTimeout = 30000;

	// The first popover of a run can wait more than 5 s for a CI simulator that is still building its graphics pipelines
	const int openingTimeout = 20000;
	const string macCatalystPopoverPositionSkipReason = "Mac Catalyst shows a popover in its own NSPopover window (WWDC20 session 10143), and UIKit's window conversion leaves its frame in that window's coordinates, so it can't be compared with the anchor.";

	[Fact]
	public Task ShowAsyncShowsTheNativePopoverAndCloseAsyncHidesIt() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var label = new Label { Text = "Popover content" };
		var popover = CreatePopover(out var getPresenter, label);
		var openedCount = 0;
		popover.Opened += (_, _) => openedCount++;

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Assert
		await AssertNativePopoverIsShownAsync(getPresenter(), true);
		Assert.Equal(1, openedCount);
		Assert.NotNull(label.Handler);

		// Act
		var presenter = getPresenter();
		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		var result = await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");

		// Assert
		Assert.Equal(PopoverCloseReason.ClosedByApp, result.CloseReason);
		await AssertNativePopoverIsShownAsync(presenter, false);
		Assert.Null(label.Handler);
		Assert.Null(popover.Parent);
	});

	[Fact]
	public Task ShowAsyncReturnsTheResultOfCloseAsync() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = new Popover<string> { Content = new Label { Text = "Popover content" } };

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Top });
		await WaitForStepAsync(popover.CloseAsync("Result"), "CloseAsync");
		var result = await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");

		// Assert
		Assert.Equal(PopoverCloseReason.ClosedByApp, result.CloseReason);
		Assert.Equal("Result", result.Result);
	});

	[Fact]
	public Task ShowAsyncRaisesOpenedWhenTheNativePopoverIsShown() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		bool? wasNativePopoverShownWhenOpened = null;
		popover.Opened += (_, _) => wasNativePopoverShownWhenOpened = IsNativePopoverShown(getPresenter());

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Assert
		Assert.True(wasNativePopoverShownWhenOpened);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[Fact]
	public Task TryShowAsyncReturnsTheResultOfTryCloseAsync() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = new Popover<string> { Content = new Label { Text = "Popover content" } };

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, () => popover.TryShowAsync(anchor));
		var closeResultOrException = await WaitForStepAsync(popover.TryCloseAsync("Result"), "TryCloseAsync");
		var showResultOrException = await WaitForStepAsync(showTask, "TryShowAsync after TryCloseAsync");

		// Assert
		var closeResult = Assert.IsType<IPopoverResult<string>>(closeResultOrException.Value, exactMatch: false);
		Assert.Equal(PopoverCloseReason.ClosedByApp, closeResult.CloseReason);
		var showResult = Assert.IsType<IPopoverResult<string>>(showResultOrException.Value, exactMatch: false);
		Assert.Equal(PopoverCloseReason.ClosedByApp, showResult.CloseReason);
		Assert.Equal("Result", showResult.Result);
	});

	[Fact]
	public Task CloseAsyncRightAfterShowAsyncClosesThePopover() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });

		// Act
		var showTask = popover.ShowAsync(anchor);
		RememberNativePopover(getPresenter());
		var closeTask = popover.CloseAsync();
		await WaitForStepAsync(closeTask, "CloseAsync right after ShowAsync");
		var result = await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");

		// Assert
		Assert.Equal(PopoverCloseReason.ClosedByApp, result.CloseReason);
		Assert.False(popover.IsOpen);
		await AssertNativePopoverIsShownAsync(getPresenter(), false);
	});

	[Fact]
	public Task CloseAsyncWithTokenCanceledAfterTheCallStillClosesThePopover() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		using var cancellationTokenSource = new CancellationTokenSource();
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Act
		var closeTask = popover.CloseAsync(cancellationTokenSource.Token);
		await cancellationTokenSource.CancelAsync();
		await WaitForStepAsync(closeTask, "CloseAsync with a token canceled after the call");
		var result = await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");

		// Assert
		Assert.Equal(PopoverCloseReason.ClosedByApp, result.CloseReason);
		await AssertNativePopoverIsShownAsync(getPresenter(), false);
	});

	[Fact]
	public Task CloseAsyncCalledAgainWhileAndAfterThePopoverClosesCompletes() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var closedCount = 0;
		popover.Closed += (_, _) => closedCount++;
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Act
		var firstCloseTask = popover.CloseAsync();
		var secondCloseTask = popover.CloseAsync();
		await WaitForStepAsync(Task.WhenAll(firstCloseTask, secondCloseTask), "Two CloseAsync calls");
		var result = await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
		var thirdCloseResult = await WaitForStepAsync(popover.TryCloseAsync(), "TryCloseAsync after the popover closed");

		// Assert
		Assert.Equal(PopoverCloseReason.ClosedByApp, result.CloseReason);
		Assert.Same(result, thirdCloseResult.Value);
		Assert.Equal(1, closedCount);
		await AssertNativePopoverIsShownAsync(getPresenter(), false);
	});

	// Users tap outside right before the app closes the popover, while iOS and Windows still animate the dismissal
	[Fact]
	public Task CloseAsyncRightAfterTheUserDismissedThePopoverCompletes() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var closedCount = 0;
		popover.Closed += (_, _) => closedCount++;
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);
		var presenter = getPresenter();

		// Act
		StartNativeDismissal(presenter);
		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync during the native dismissal");
		await WaitForStepAsync(showTask, "ShowAsync after the native dismissal");
		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync after the popover closed");

		// Assert
		Assert.Equal(1, closedCount);
		Assert.False(popover.IsOpen);
		await AssertNativePopoverIsShownAsync(presenter, false);
	});

	[Fact]
	public Task CloseAsyncOffTheUIThreadClosesThePopover() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var isOpenChangedOnTheUIThread = new List<bool>();
		popover.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName is nameof(Popover.IsOpen))
			{
				isOpenChangedOnTheUIThread.Add(MainThread.IsMainThread);
			}
		};
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Act
		await WaitForStepAsync(Task.Run(() => popover.CloseAsync()), "CloseAsync off the UI thread");
		var result = await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");

		// Assert
		Assert.Equal(PopoverCloseReason.ClosedByApp, result.CloseReason);
		await AssertNativePopoverIsShownAsync(getPresenter(), false);
		AotSafeAssert.SequenceEqual([true, true], isOpenChangedOnTheUIThread);
	});

	[Fact]
	public Task ShowAsyncOffTheUIThreadShowsThePopover() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var isOpenChangedOnTheUIThread = new List<bool>();
		popover.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName is nameof(Popover.IsOpen))
			{
				isOpenChangedOnTheUIThread.Add(MainThread.IsMainThread);
			}
		};

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, () => Task.Run(() => popover.ShowAsync(anchor)));

		// Assert
		await AssertNativePopoverIsShownAsync(getPresenter(), true);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
		AotSafeAssert.SequenceEqual([true, true], isOpenChangedOnTheUIThread);
	});

	[Fact]
	public Task ThePopoverDoesNotLeak() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Act
		var (popoverReference, contentReference) = await ShowAndCloseWithoutKeepingReferencesAsync(anchor);

		// Assert
		await VisualBehaviorHelpers.WaitForGCAsync(popoverReference, contentReference);
	});

	[Fact]
	public Task ShowAsyncThrowsPopoverAnchorUnavailableExceptionForAHiddenAnchor() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var _, new Label { Text = "Popover content" });
		anchor.IsVisible = false;

		// Act & Assert
		await Assert.ThrowsAsync<PopoverAnchorUnavailableException>(() => popover.ShowAsync(anchor));
		Assert.False(popover.IsOpen);
	});

	[Fact]
	public Task ShowAsyncThrowsPopoverAnchorUnavailableExceptionForAnAnchorThatIsNotInTheWindow() => RunWithAnchorAsync(async (_, _) =>
	{
		// Arrange
		var popover = CreatePopover(out _, new Label { Text = "Popover content" });
		var anchorOutsideOfTheWindow = new Button { Text = "Not in the window" };

		// Act & Assert
		await Assert.ThrowsAsync<PopoverAnchorUnavailableException>(() => popover.ShowAsync(anchorOutsideOfTheWindow));
		Assert.False(popover.IsOpen);
	});

	[Fact]
	public Task ShowAsyncThrowsPopoverAnchorUnavailableExceptionForAnAnchorWithoutSize() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var _, new Label { Text = "Popover content" });
		anchor.WidthRequest = 0;
		await AssertionExtensions.AssertEventually(() => anchor.Width == 0, nativeStateTimeout, message: "The anchor did not shrink to zero width.");

		// Act & Assert
		await Assert.ThrowsAsync<PopoverAnchorUnavailableException>(() => popover.ShowAsync(anchor));
		Assert.False(popover.IsOpen);
	});

	[Fact]
	public Task ShowAsyncFromTheLoadedEventOfTheAnchorShowsThePopover() => RunWithAnchorAsync(async (page, _) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var anchorAddedLater = new Button { Text = "Added later", WidthRequest = 60, HeightRequest = 40, HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start };
		var showTaskSource = new TaskCompletionSource<Task<IPopoverResult>>(TaskCreationOptions.RunContinuationsAsynchronously);
		RunWhenLoaded(anchorAddedLater, ShowPopover);

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, () =>
		{
			Assert.IsType<Grid>(page.Content).Add(anchorAddedLater);
			return showTaskSource.Task.Unwrap();
		});

		// Assert
		await AssertNativePopoverIsShownAsync(getPresenter(), true);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");

		void ShowPopover() => showTaskSource.TrySetResult(popover.ShowAsync(anchorAddedLater));
	});

	// Android: see RunWhenThePlatformViewIsAttached
	static void RunWhenLoaded(View view, Action handleLoaded)
	{
#if ANDROID
		RunWhenThePlatformViewIsAttached(view, handleLoaded);
#else
		view.Loaded += OnLoaded;

		void OnLoaded(object? sender, EventArgs e)
		{
			view.Loaded -= OnLoaded;
			handleLoaded();
		}
#endif
	}

	[Fact]
	public Task ADisabledAnchorDoesNotDisableThePopoverContent() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var button = new Button { Text = "Popover content" };
		var popover = CreatePopover(out var _, button);
		anchor.IsEnabled = false;

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Assert
		Assert.True(popover.IsEnabled);
		Assert.True(button.IsEnabled);
		Assert.True(IsNativeViewEnabled(button));

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[Fact]
	public Task TryShowAsyncReturnsPopoverAnchorUnavailableExceptionForAHiddenAnchor() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var _, new Label { Text = "Popover content" });
		anchor.IsVisible = false;

		// Act
		var resultOrException = await WaitForStepAsync(popover.TryShowAsync(anchor), "TryShowAsync");

		// Assert
		Assert.IsType<PopoverAnchorUnavailableException>(resultOrException.Value);
		Assert.False(popover.IsOpen);
	});

	[Fact]
	public Task TryShowAsyncReturnsPopoverAnchorUnavailableExceptionForAnAnchorScrolledOutOfView() => RunWithAnchorInScrollViewAsync(async (_, _, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out _, new Label { Text = "Popover content" });
		await AssertionExtensions.AssertEventually(() => anchor.Height > 0, nativeStateTimeout, message: "The anchor was not laid out.");

		// Act
		var resultOrException = await WaitForStepAsync(popover.TryShowAsync(anchor), "TryShowAsync");

		// Assert
		Assert.IsType<PopoverAnchorUnavailableException>(resultOrException.Value);
		Assert.False(popover.IsOpen);
	}, anchorY: 3000);

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task HidingTheAnchorClosesThePopoverWithAnchorUnavailable(bool shouldHideTheParentOfTheAnchor) => RunWithAnchorAsync(async (page, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);
		var presenter = getPresenter();
		var viewToHide = shouldHideTheParentOfTheAnchor ? (VisualElement)page.Content : anchor;

		// Act
		viewToHide.IsVisible = false;
		var result = await WaitForStepAsync(showTask, "ShowAsync after the anchor was hidden");

		// Assert
		Assert.Equal(PopoverCloseReason.AnchorUnavailable, result.CloseReason);
		Assert.False(popover.IsOpen);
		await AssertNativePopoverIsShownAsync(presenter, false);
	});

	[Fact]
	public Task ScrollingTheAnchorOutOfViewClosesThePopoverWithAnchorUnavailable() => RunWithAnchorInScrollViewAsync(async (_, scrollView, anchor) =>
	{
		// Arrange
		var content = Assert.IsType<VerticalStackLayout>(scrollView.Content);
		content.Add(new BoxView { HeightRequest = 5000, Color = Colors.Transparent });
		await AssertionExtensions.AssertEventually(() => scrollView.ContentSize.Height > 3000 && anchor.Height > 0, nativeStateTimeout, message: "The ScrollView was not laid out.");

		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);
		var presenter = getPresenter();

		// Act
		await scrollView.ScrollToAsync(0, 3000, false);
		var result = await WaitForStepAsync(showTask, "ShowAsync after the anchor was scrolled out of view");

		// Assert
		Assert.Equal(PopoverCloseReason.AnchorUnavailable, result.CloseReason);
		await AssertNativePopoverIsShownAsync(presenter, false);
	}, anchorY: 100);

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public Task UnloadingTheAnchorClosesThePopoverWithAnchorUnloaded(bool canBeDismissedByTappingOutsideOfPopover) => RunWithAnchorAsync(async (page, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { CanBeDismissedByTappingOutsideOfPopover = canBeDismissedByTappingOutsideOfPopover });
		var presenter = getPresenter();

		// Act
		page.Content = new Label { Text = "Another view" };
		var result = await WaitForStepAsync(showTask, "ShowAsync after the anchor was unloaded");

		// Assert
		Assert.Equal(PopoverCloseReason.AnchorUnloaded, result.CloseReason);
		Assert.False(popover.IsOpen);
		await AssertNativePopoverIsShownAsync(presenter, false);
	});

	public static TheoryData<LayoutAlignment, LayoutAlignment, PopoverPlacement> AnchorPositionsAndPlacements
	{
		get
		{
			var data = new TheoryData<LayoutAlignment, LayoutAlignment, PopoverPlacement>();
			LayoutAlignment[] alignments = [LayoutAlignment.Start, LayoutAlignment.Center, LayoutAlignment.End];

			foreach (var horizontalAlignment in alignments)
			{
				foreach (var verticalAlignment in alignments)
				{
					foreach (var placement in Enum.GetValues<PopoverPlacement>())
					{
						data.Add(horizontalAlignment, verticalAlignment, placement);
					}
				}
			}

			return data;
		}
	}

	[Theory]
	[MemberData(nameof(AnchorPositionsAndPlacements))]
	public Task ThePopoverStaysInsideTheWindowWithTheAnchorAtEachEdge(LayoutAlignment horizontalAlignment, LayoutAlignment verticalAlignment, PopoverPlacement placement) => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		const double tolerance = 1;
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 200, HeightRequest = 100, Color = Colors.Red });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = placement });

		// Act
		var presenter = getPresenter();
		var bodyBounds = await GetLaidOutPopoverBoundsInWindowAsync(presenter);
		var anchorBounds = GetAnchorBoundsInWindow(anchor);
		var windowBounds = GetWindowBounds(anchor);
		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");

		// Assert
		Assert.True(bodyBounds.Width >= 200 - tolerance, $"The popover {bodyBounds} was squeezed in width.");
		Assert.True(bodyBounds.Height >= 100 - tolerance, $"The popover {bodyBounds} was squeezed in height.");
		Skip.If(OperatingSystem.IsMacCatalyst(), macCatalystPopoverPositionSkipReason);
		Assert.True(windowBounds.Inflate(tolerance, tolerance).Contains(bodyBounds), $"The popover {bodyBounds} is not inside the window {windowBounds}.");
		var anchorWithoutTolerance = new Rect(anchorBounds.X + tolerance, anchorBounds.Y + tolerance, anchorBounds.Width - 2 * tolerance, anchorBounds.Height - 2 * tolerance);
		Assert.False(bodyBounds.IntersectsWith(anchorWithoutTolerance), $"The popover {bodyBounds} covers the anchor {anchorBounds}.");
	}, new LayoutOptions(horizontalAlignment, false), new LayoutOptions(verticalAlignment, false));

	[Theory]
	[InlineData(FlowDirection.RightToLeft, FlowDirection.MatchParent, true, PopoverPlacement.Leading)]
	[InlineData(FlowDirection.RightToLeft, FlowDirection.MatchParent, true, PopoverPlacement.Trailing)]
	[InlineData(FlowDirection.LeftToRight, FlowDirection.RightToLeft, true, PopoverPlacement.Leading)]
	[InlineData(FlowDirection.LeftToRight, FlowDirection.RightToLeft, true, PopoverPlacement.Trailing)]
	[InlineData(FlowDirection.LeftToRight, FlowDirection.LeftToRight, false, PopoverPlacement.Leading)]
	[InlineData(FlowDirection.LeftToRight, FlowDirection.LeftToRight, false, PopoverPlacement.Trailing)]
	public async Task LeadingAndTrailingFollowTheReadingDirection(FlowDirection pageFlowDirection, FlowDirection anchorFlowDirection, bool isRightToLeft, PopoverPlacement placement)
	{
		Skip.If(OperatingSystem.IsMacCatalyst(), macCatalystPopoverPositionSkipReason);

		await RunWithAnchorAsync(async (_, anchor) =>
		{
			// Arrange
			var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 50, Color = Colors.Red });
			var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = placement });
			var expectedSide = (placement == PopoverPlacement.Leading) == isRightToLeft ? PopoverSide.Right : PopoverSide.Left;

			// Act
			var side = GetSideOfAnchor(await GetLaidOutPopoverBoundsInWindowAsync(getPresenter()), GetAnchorBoundsInWindow(anchor));

			// Assert
			Assert.Equal(expectedSide, side);

			await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
			await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
		}, pageFlowDirection: pageFlowDirection, anchorFlowDirection: anchorFlowDirection);
	}

	[Fact]
	public Task ContentThatGrowsWhileOpenGrowsThePopover() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var label = new Label { Text = "One line" };
		var popover = CreatePopover(out var getPresenter, label);
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);
		var presenter = getPresenter();
		var heightBeforeGrowing = (await GetLaidOutPopoverBoundsInWindowAsync(presenter)).Height;

		// Act
		label.Text = string.Join('\n', Enumerable.Repeat("A line of text", 10));

		// Assert
		await AssertionExtensions.AssertEventually(
			() => GetNativePopoverBoundsInWindow(presenter).Height > heightBeforeGrowing + 1,
			nativeStateTimeout,
			message: $"The popover did not grow from {heightBeforeGrowing} DIPs.");

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[Fact]
	public Task ThePopoverCanBeShownAgainAfterItClosed() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });

		for (var showCount = 0; showCount < 2; showCount++)
		{
			// Act
			var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

			// Assert
			await AssertNativePopoverIsShownAsync(getPresenter(), true);

			// Act
			var presenter = getPresenter();
			await WaitForStepAsync(popover.CloseAsync(), $"CloseAsync #{showCount + 1}");
			await WaitForStepAsync(showTask, $"ShowAsync #{showCount + 1} after CloseAsync");

			// Assert
			await AssertNativePopoverIsShownAsync(presenter, false);
		}
	});

	[Fact]
	public Task OpacityFadesTheWholePopoverOnceAndFollowsChangesWhileOpen() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		const double tolerance = 0.01;
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 200, HeightRequest = 100, Color = Colors.Blue });
		popover.BackgroundColor = Colors.Red;
		popover.Opacity = 0.5;

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Assert
		await AssertionExtensions.AssertEventually(() => Math.Abs(GetNativePopoverOpacity(getPresenter()) - 0.5) < tolerance, nativeStateTimeout, message: "The native popover was not faded to the Opacity.");
		Assert.Equal(1, GetContentOpacity(popover), tolerance);

		// Act
		popover.Opacity = 0.2;

		// Assert
		await AssertionExtensions.AssertEventually(() => Math.Abs(GetNativePopoverOpacity(getPresenter()) - 0.2) < tolerance, nativeStateTimeout, message: "The native popover did not follow the new Opacity.");
		Assert.Equal(1, GetContentOpacity(popover), tolerance);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[MethodImpl(MethodImplOptions.NoInlining)]
	static async Task<(WeakReference Popover, WeakReference Content)> ShowAndCloseWithoutKeepingReferencesAsync(View anchor)
	{
		var content = new Label { Text = "Popover content" };
		var popover = new Popover { Content = content };

		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);
		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");

		return (new WeakReference(popover), new WeakReference(content));
	}

	static Popover CreatePopover(out Func<PopoverPresenter> getPresenter, View content)
	{
		PopoverPresenter? presenter = null;
		var popover = new Popover
		{
			Content = content,
			CreatePresenter = () => presenter = new PopoverPresenter()
		};

		popover.Opened += (_, _) => RememberNativePopover(presenter ?? throw new InvalidOperationException("The popover was never shown."));
		getPresenter = () => presenter ?? throw new InvalidOperationException("The popover was never shown.");
		return popover;
	}

	// WinUI slides a flyout in by 50 DIP after Opened (FlyoutBase_partial.cpp:67, :2054-2080), so two reads 100 ms apart must agree
	static async Task<Rect> GetLaidOutPopoverBoundsInWindowAsync(PopoverPresenter presenter)
	{
		Rect? previousBounds = null;

		await AssertionExtensions.AssertEventually(() =>
		{
			var bounds = GetNativePopoverBoundsInWindow(presenter);
			var isLaidOutAndStill = bounds.Width > 0 && bounds.Height > 0 && bounds == previousBounds;
			previousBounds = bounds;
			return isLaidOutAndStill;
		}, nativeStateTimeout, interval: 100, message: "The native popover was not laid out and still.");

		return GetNativePopoverBoundsInWindow(presenter);
	}

	// The presenter clears its native popover when it releases it, so a "gone" check on the presenter always passes: the native object is kept from the time the popover opened
	static readonly ConditionalWeakTable<PopoverPresenter, object> openedNativePopovers = new();

	static void RememberNativePopover(PopoverPresenter presenter)
	{
		if (GetNativePopover(presenter) is object nativePopover)
		{
			openedNativePopovers.AddOrUpdate(presenter, nativePopover);
		}
	}

	static Task AssertNativePopoverIsShownAsync(PopoverPresenter presenter, bool isShown) =>
		AssertionExtensions.AssertEventually(() => IsNativePopoverObjectShown(presenter, isShown) == isShown, nativeStateTimeout,
			message: isShown ? "The native popover is not shown." : "The native popover is still shown.");

	static bool IsNativePopoverObjectShown(PopoverPresenter presenter, bool isShown) =>
		!isShown && openedNativePopovers.TryGetValue(presenter, out var nativePopover)
			? IsShown(nativePopover)
			: IsNativePopoverShown(presenter);

	// A popover that never finishes opening or closing fails the test with the step, instead of hanging the whole test run
	static async Task WaitForStepAsync(Task step, string description, int timeout = nativeStateTimeout)
	{
		try
		{
			await step.WaitAsync(TimeSpan.FromMilliseconds(timeout));
		}
		catch (TimeoutException exception)
		{
			throw new TimeoutException($"{description} did not complete in {timeout} ms.", exception);
		}
	}

	static async Task<T> WaitForStepAsync<T>(Task<T> step, string description, int timeout = nativeStateTimeout)
	{
		await WaitForStepAsync((Task)step, description, timeout);
		return await step;
	}

	static Task<Task<IPopoverResult>> ShowAndWaitUntilOpenedAsync(Popover popover, View anchor, PopoverOptions? options = null) =>
		ShowAndWaitUntilOpenedAsync(popover, () => popover.ShowAsync(anchor, options));

	static Task<Task<IPopoverResult<T>>> ShowAndWaitUntilOpenedAsync<T>(Popover<T> popover, View anchor, PopoverOptions? options = null) =>
		ShowAndWaitUntilOpenedAsync(popover, () => popover.ShowAsync(anchor, options));

	// Opened is subscribed before ShowAsync, so a popover that opens at once is not missed
	static async Task<Task<TShowResult>> ShowAndWaitUntilOpenedAsync<TShowResult>(Popover popover, Func<Task<TShowResult>> showAsync)
	{
		var openedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		popover.Opened += OnOpened;

		try
		{
			var showTask = showAsync();
			var firstCompletedTask = await Task.WhenAny(openedSource.Task, showTask).WaitAsync(TimeSpan.FromMilliseconds(openingTimeout));
			if (firstCompletedTask == showTask)
			{
				await showTask;
			}

			return showTask;
		}
		catch (TimeoutException exception)
		{
			throw new TimeoutException($"The popover was not opened in {openingTimeout} ms.", exception);
		}
		finally
		{
			popover.Opened -= OnOpened;
		}

		void OnOpened(object? sender, EventArgs e) => openedSource.TrySetResult();
	}

	// The side is measured by geometry, so it is the same on every platform, however a platform draws its arrow
	static PopoverSide GetSideOfAnchor(Rect popoverBounds, Rect anchorBounds)
	{
		const double tolerance = 1;

		if (popoverBounds.Bottom <= anchorBounds.Top + tolerance)
		{
			return PopoverSide.Top;
		}

		if (popoverBounds.Top >= anchorBounds.Bottom - tolerance)
		{
			return PopoverSide.Bottom;
		}

		if (popoverBounds.Right <= anchorBounds.Left + tolerance)
		{
			return PopoverSide.Left;
		}

		if (popoverBounds.Left >= anchorBounds.Right - tolerance)
		{
			return PopoverSide.Right;
		}

		throw new InvalidOperationException($"The popover {popoverBounds} is not on a side of the anchor {anchorBounds}.");
	}

	Task RunWithAnchorAsync(
		Func<ContentPage, Button, Task> scenario,
		LayoutOptions? horizontalOptions = null,
		LayoutOptions? verticalOptions = null,
		FlowDirection pageFlowDirection = FlowDirection.MatchParent,
		FlowDirection anchorFlowDirection = FlowDirection.MatchParent)
	{
		SetupBuilder();
		var anchor = new Button
		{
			Text = "Anchor",
			WidthRequest = 60,
			HeightRequest = 40,
			FlowDirection = anchorFlowDirection,
			HorizontalOptions = horizontalOptions ?? LayoutOptions.Center,
			VerticalOptions = verticalOptions ?? LayoutOptions.Center
		};
		var page = new ContentPage { FlowDirection = pageFlowDirection, Padding = 0, Content = new Grid { Children = { anchor } } };

		return RunInPageAsync(page, () => WaitForStepAsync(scenario(page, anchor), "the test", scenarioTimeout));
	}

	Task RunWithAnchorInScrollViewAsync(Func<ContentPage, ScrollView, Button, Task> scenario, double anchorY)
	{
		SetupBuilder();
		var anchor = new Button { Text = "Anchor", WidthRequest = 60, HeightRequest = 40, HorizontalOptions = LayoutOptions.Center };
		var spacer = new BoxView { HeightRequest = anchorY, Color = Colors.Transparent };
		var scrollView = new ScrollView { Content = new VerticalStackLayout { Children = { spacer, anchor } } };
		var page = new ContentPage { Padding = 0, Content = scrollView };

		return RunInPageAsync(page, () => WaitForStepAsync(scenario(page, scrollView, anchor), "the test", scenarioTimeout));
	}

	// A view's MeasureOverride is what IView.Measure calls even with a handler, so this wraps like text: the same area at any width
	sealed partial class WrappingAreaView : ContentView
	{
		const double defaultWidth = 300;

		readonly double area;

		public WrappingAreaView(double area)
		{
			this.area = area;
			BackgroundColor = Colors.Red;
		}

		protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
		{
			var width = double.IsFinite(widthConstraint) ? widthConstraint : defaultWidth;
			var height = Math.Min(area / width, heightConstraint);
			DesiredSize = new Size(width, height);

			return DesiredSize;
		}
	}
}