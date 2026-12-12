using System.Collections.Concurrent;
using System.Diagnostics;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.UnitTests.Animations;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class ExpanderTransitionTests : BaseViewTest
{
	const double headerHeight = ExpanderFrameRig.HeaderHeight;
	const double expandedHeight = ExpanderFrameRig.HeaderHeight + ExpanderFrameRig.ContentHeight;

	public static TheoryData<string> TickerTimings { get; } = BuildTickerTimings();

	[Theory]
	[MemberData(nameof(TickerTimings))]
	public void ChangeWithTheBehavior_RunsCommandAndRaisesExpandedChangedInsideTheSetter(string tickerTimingName)
	{
		// Arrange
		var dispatchedActions = new Queue<Action>();
		DispatcherProvider.SetCurrent(new MainThreadQueueingDispatcherProvider(dispatchedActions));
		using var rig = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var commandCount = 0;
		var raisedChanges = new List<bool>();
		var isExpandedSeenInsideExpandedChanging = new List<bool>();
		var statesSeenInsideExpandedChanging = new List<ExpanderState>();
		rig.Expander.Command = new Command(() => commandCount++);
		rig.Expander.ExpandedChanging += (_, e) =>
		{
			isExpandedSeenInsideExpandedChanging.Add(rig.Expander.IsExpanded);
			statesSeenInsideExpandedChanging.Add(e.State);
		};
		rig.Expander.ExpandedChanged += (_, e) => raisedChanges.Add(e.IsExpanded);

		// Act
		rig.Tap();

		// Assert
		Assert.Equal(1, commandCount);
		Assert.Equal<bool>([true], raisedChanges);
		Assert.Equal<bool>([false], isExpandedSeenInsideExpandedChanging);
		Assert.Equal<ExpanderState>([ExpanderState.Expanding], statesSeenInsideExpandedChanging);

		// Act
		rig.Tap();

		// Assert
		Assert.Equal(2, commandCount);
		Assert.Equal<bool>([true, false], raisedChanges);
		Assert.Equal<bool>([false, true], isExpandedSeenInsideExpandedChanging);
		Assert.Equal<ExpanderState>([ExpanderState.Expanding, ExpanderState.Collapsing], statesSeenInsideExpandedChanging);
		Assert.Empty(dispatchedActions);

		// Act
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		// Assert
		Assert.Equal(2, commandCount);
		Assert.Equal<bool>([true, false], raisedChanges);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ChangeWhereTheDispatcherRequiresADispatch_WithTheBehavior_ShowsAtOnce(bool isExpandedAtStart)
	{
		// Arrange
		var dispatchedActions = new Queue<Action>();
		DispatcherProvider.SetCurrent(new QueueingDispatcherProvider(dispatchedActions));
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, isExpandedAtStart);
		var commandCount = 0;
		var raisedChanges = new List<bool>();
		rig.Expander.Command = new Command(() => commandCount++);
		rig.Expander.ExpandedChanged += (_, e) => raisedChanges.Add(e.IsExpanded);

		// Act
		rig.Expander.IsExpanded = !isExpandedAtStart;

		// Assert
		Assert.False(rig.ContentGrid.IsInTransition);
		Assert.Equal(0, rig.FractionChangeCount);
		Assert.Equal(1, commandCount);
		Assert.Equal<bool>([!isExpandedAtStart], raisedChanges);

		// Act
		while (dispatchedActions.TryDequeue(out var action))
		{
			action();
		}

		// Assert
		Assert.Equal(!isExpandedAtStart, rig.Content.IsVisible);
		Assert.Equal(!isExpandedAtStart ? expandedHeight : headerHeight, rig.MeasureHeight(), 0.000001);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ChangeOnAWorkerThreadDuringATransition_CleansUpOnTheUIThread(bool isExpandedAtStart)
	{
		// Arrange
		var dispatchedActions = new ConcurrentQueue<Action>();
		DispatcherProvider.SetCurrent(new ThreadAwareQueueingDispatcherProvider(dispatchedActions));
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, isExpandedAtStart);
		var commandCount = 0;
		var raisedChanges = new List<bool>();
		rig.Expander.Command = new Command(() => commandCount++);
		rig.Expander.ExpandedChanged += (_, e) => raisedChanges.Add(e.IsExpanded);

		rig.Tap();
		rig.PumpFrames(3);
		Assert.True(rig.ContentGrid.IsInTransition);

		var layoutWrites = new ConcurrentQueue<string>();
		rig.ContentGrid.PropertyChanged += (_, e) => layoutWrites.Enqueue(e.PropertyName ?? string.Empty);
		rig.Content.PropertyChanged += (_, e) => layoutWrites.Enqueue(e.PropertyName ?? string.Empty);
		var commandCountBeforeTheChange = commandCount;
		raisedChanges.Clear();

		// Act
		var workerThread = new Thread(() => rig.Expander.IsExpanded = isExpandedAtStart);
		workerThread.Start();
		workerThread.Join();

		// Assert
		Assert.Empty(layoutWrites);
		Assert.Equal(commandCountBeforeTheChange + 1, commandCount);
		Assert.Equal<bool>([isExpandedAtStart], raisedChanges);

		// Act
		while (dispatchedActions.TryDequeue(out var action))
		{
			action();
		}

		rig.PumpQuietFrames();

		// Assert
		Assert.Equal(isExpandedAtStart, rig.Content.IsVisible);
		Assert.Equal(isExpandedAtStart ? expandedHeight : headerHeight, rig.MeasureHeight(), 0.000001);
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void QueuedCleanupOfAReplacedChange_DoesNotStopTheNewerTransition(bool isExpandedAtStart)
	{
		// Arrange
		var dispatchedActions = new ConcurrentQueue<Action>();
		DispatcherProvider.SetCurrent(new ThreadAwareQueueingDispatcherProvider(dispatchedActions));
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, isExpandedAtStart);

		rig.Tap();
		rig.PumpFrames(3);
		Assert.True(rig.ContentGrid.IsInTransition);

		var workerThread = new Thread(() => rig.Expander.IsExpanded = isExpandedAtStart);

		// Act
		workerThread.Start();
		workerThread.Join();
		rig.Tap();

		while (dispatchedActions.TryDequeue(out var action))
		{
			action();
		}

		// Assert
		Assert.True(rig.ContentGrid.IsInTransition);

		// Act
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		// Assert
		Assert.Equal(!isExpandedAtStart, rig.Expander.IsExpanded);
		Assert.Equal(!isExpandedAtStart, rig.Content.IsVisible);
		Assert.Equal(!isExpandedAtStart ? expandedHeight : headerHeight, rig.MeasureHeight(), 0.000001);
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ChangeWithoutAController_SettlesEverythingInsideTheSetter(bool isExpandedAtStart)
	{
		// Arrange
		var dispatchedActions = new Queue<Action>();
		DispatcherProvider.SetCurrent(new MainThreadQueueingDispatcherProvider(dispatchedActions));
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, isExpandedAtStart, shouldAttachTheBehavior: false);
		var commandCount = 0;
		var raisedChanges = new List<bool>();
		rig.Expander.Command = new Command(() => commandCount++);
		rig.Expander.ExpandedChanged += (_, e) => raisedChanges.Add(e.IsExpanded);

		// Act
		rig.Expander.IsExpanded = !isExpandedAtStart;

		// Assert
		Assert.Equal(!isExpandedAtStart, rig.Content.IsVisible);
		Assert.False(rig.ContentGrid.IsInTransition);
		Assert.False(rig.ContentGrid.IsSet(Maui.Views.Expander.ExpanderLayout.ShownContentFractionProperty));
		Assert.Equal(1, commandCount);
		Assert.Equal<bool>([!isExpandedAtStart], raisedChanges);
		Assert.Empty(dispatchedActions);
		Assert.Equal(0, rig.FractionChangeCount);
		Assert.Equal(!isExpandedAtStart ? expandedHeight : headerHeight, rig.MeasureHeight(), 0.000001);
	}

	[Fact]
	public void ControllerThatThrows_EndsInTheNewStateAndReportsTheFault()
	{
		// Arrange
		const string faultMessage = "The controller of ControllerThatThrows_EndsInTheNewStateAndReportsTheFault failed";
		using var traceCapture = new TraceCapture(faultMessage);
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, shouldAttachTheBehavior: false);
		rig.Expander.ExpansionController = new ThrowingController(faultMessage);

		// Act
		rig.Tap();
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		// Assert
		Assert.True(rig.Expander.IsExpanded);
		Assert.True(rig.Content.IsVisible);
		Assert.False(rig.ContentGrid.IsInTransition);
		Assert.False(rig.ContentGrid.IsSet(Maui.Views.Expander.ExpanderLayout.ShownContentFractionProperty));
		Assert.Equal(expandedHeight, rig.MeasureHeight(), 0.000001);
		// Awaiting would post its continuation to the rig's loop, which no one pumps
		Assert.True(SpinWait.SpinUntil(() => traceCapture.WasFaultReported, TimeSpan.FromSeconds(10)));
		Assert.Empty(rig.EscapedExceptions);
	}

	[Fact]
	public void CommandThatThrowsWithoutAController_ReachesTheCodeThatSetIsExpanded()
	{
		// Arrange
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, shouldAttachTheBehavior: false);
		rig.Expander.Command = new Command(static () => throw new InvalidOperationException("The command failed"));

		// Act
		var exception = Assert.Throws<InvalidOperationException>(() => rig.Expander.IsExpanded = true);

		// Assert
		Assert.Equal("The command failed", exception.Message);
		Assert.False(rig.HasPostedWork());
		Assert.Empty(rig.EscapedExceptions);
	}

	[Fact]
	public void SecondChange_CancelsTheFirstControllersToken()
	{
		// Arrange
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, shouldAttachTheBehavior: false);
		var controller = new WaitingExpandController();
		rig.Expander.ExpansionController = controller;

		// Act
		rig.Tap();

		// Assert
		Assert.NotNull(controller.ExpandToken);
		Assert.False(controller.ExpandToken.Value.IsCancellationRequested);

		// Act
		rig.Tap();
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		// Assert
		Assert.True(controller.ExpandToken.Value.IsCancellationRequested);
		Assert.True(controller.WasTheExpandTokenCancelledWhenTheCollapseStarted);
		Assert.False(rig.Expander.IsExpanded);
		Assert.False(rig.Content.IsVisible);
		Assert.False(rig.ContentGrid.IsInTransition);
		Assert.False(rig.ContentGrid.IsSet(Maui.Views.Expander.ExpanderLayout.ShownContentFractionProperty));
		Assert.Empty(rig.EscapedExceptions);
	}

	[Fact]
	public void TokenOfAFinishedExpand_StaysUncancelledWhenTheNextChangeStarts()
	{
		// Arrange
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, shouldAttachTheBehavior: false);
		var controller = new ManuallyFinishedController(doesTheCancelCallbackThrowIfTheExpandFinished: false);
		rig.Expander.ExpansionController = controller;

		// Act
		rig.Tap();
		controller.FinishTheExpand();
		rig.PumpUntilTheTransitionEnds();

		// Assert
		Assert.False(controller.ExpandToken?.IsCancellationRequested);

		// Act
		rig.Tap();

		// Assert
		Assert.False(controller.ExpandToken?.IsCancellationRequested);
	}

	[Fact]
	public void ControllerWhoseUndisposedCancelCallbackCompletesItsSource_DoesNotThrowFromTheNextTap()
	{
		// Arrange
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, shouldAttachTheBehavior: false);
		var controller = new ManuallyFinishedController(doesTheCancelCallbackThrowIfTheExpandFinished: true);
		rig.Expander.ExpansionController = controller;
		var raisedChanges = new List<bool>();
		var commandCount = 0;
		rig.Expander.ExpandedChanged += (_, e) => raisedChanges.Add(e.IsExpanded);
		rig.Expander.Command = new Command(() => commandCount++);

		rig.Tap();
		controller.FinishTheExpand();
		rig.PumpUntilTheTransitionEnds();

		// Act
		var exception = Record.Exception(rig.Tap);

		// Assert
		Assert.Null(exception);
		Assert.False(rig.Expander.IsExpanded);
		Assert.Equal<bool>([true, false], raisedChanges);
		Assert.Equal(2, commandCount);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ControllerWhoseCancelCallbackChangesTheBindingContext_EndsAtRestInTheNewState(bool isExpandedAtStart)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, isExpanded: isExpandedAtStart, shouldAttachTheBehavior: false);
		var controller = new ControllerWithAppCodeInItsCancelCallback(() => rig.Expander.BindingContext = new object());
		rig.Expander.ExpansionController = controller;
		rig.Tap();

		// Act
		rig.Tap();
		rig.RunPostedWork();
		controller.FinishEveryChange();
		rig.PumpQuietFrames();

		// Assert
		Assert.Equal(isExpandedAtStart, rig.Expander.IsExpanded);
		Assert.Equal(isExpandedAtStart, rig.Content.IsVisible);
		Assert.False(rig.ContentGrid.IsInTransition);
		Assert.False(rig.ContentGrid.IsClippedToBounds);
		Assert.False(rig.ContentGrid.IsSet(View.VerticalOptionsProperty));
		Assert.Equal(isExpandedAtStart ? expandedHeight : headerHeight, rig.MeasureHeight(), 0.000001);
		Assert.Empty(rig.EscapedExceptions);
	}

	[Fact]
	public void ControllerWhoseCancelCallbackThrows_RunsTheNewerChangeAndReportsTheFault()
	{
		// Arrange
		const string faultMessage = "The cancel callback of ControllerWhoseCancelCallbackThrows_RunsTheNewerChangeAndReportsTheFault failed";
		using var traceCapture = new TraceCapture(faultMessage);
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, shouldAttachTheBehavior: false);
		var controller = new ControllerWithAppCodeInItsCancelCallback(() => throw new InvalidOperationException(faultMessage));
		rig.Expander.ExpansionController = controller;
		var raisedChanges = new List<bool>();
		var commandCount = 0;
		rig.Expander.ExpandedChanged += (_, e) => raisedChanges.Add(e.IsExpanded);
		rig.Expander.Command = new Command(() => commandCount++);
		rig.Tap();

		// Act
		var exception = Record.Exception(rig.Tap);
		controller.FinishEveryChange();
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		// Assert
		Assert.Null(exception);
		Assert.False(rig.Expander.IsExpanded);
		Assert.False(rig.Content.IsVisible);
		Assert.False(rig.ContentGrid.IsInTransition);
		Assert.Equal(headerHeight, rig.MeasureHeight(), 0.000001);
		Assert.Equal<bool>([true, false], raisedChanges);
		Assert.Equal(2, commandCount);
		// Awaiting would post its continuation to the rig's loop, which no one pumps
		Assert.True(SpinWait.SpinUntil(() => traceCapture.WasFaultReported, TimeSpan.FromSeconds(10)));
		Assert.Empty(rig.EscapedExceptions);

		// Act
		rig.Tap();
		controller.FinishEveryChange();
		rig.PumpUntilTheTransitionEnds();

		// Assert
		Assert.True(rig.Expander.IsExpanded);
		Assert.Equal<bool>([true, false, true], raisedChanges);
	}

	[Fact]
	public void TapWithoutAController_ResizesInsideEachTapWithoutPumping()
	{
		// Arrange
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, shouldAttachTheBehavior: false);

		// Act
		rig.Expander.HandleHeaderTap(new TappedEventArgs(null));

		// Assert
		Assert.Equal(1, rig.Expander.ItemsViewResizeCount);

		// Act
		rig.Expander.HandleHeaderTap(new TappedEventArgs(null));

		// Assert
		Assert.Equal(2, rig.Expander.ItemsViewResizeCount);
	}

	[Fact]
	public void ChangeWithoutAController_RunsTheCommandBeforeRaisingExpandedChanged()
	{
		// Arrange
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, shouldAttachTheBehavior: false);
		var order = new List<string>();
		rig.Expander.Command = new Command(() => order.Add("Command"));
		rig.Expander.ExpandedChanged += (_, _) => order.Add("ExpandedChanged");

		// Act
		rig.Expander.IsExpanded = true;

		// Assert
		Assert.Equal<string>(["Command", "ExpandedChanged"], order);
	}

	[Theory]
	[MemberData(nameof(TickerTimings))]
	public void TwoTapsDuringATransition_ResizeOnceAfterTheLastTransition(string tickerTimingName)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));

		// Act
		rig.Tap();
		rig.PumpFrames(3);
		rig.Tap();
		rig.PumpFrames(3);

		// Assert
		Assert.Equal(0, rig.Expander.ItemsViewResizeCount);

		// Act
		rig.PumpUntil(() => rig.Expander.ItemsViewResizeCount > 0);

		// Assert
		Assert.False(rig.ContentGrid.IsInTransition);
		Assert.False(rig.Expander.IsExpanded);

		// Act
		rig.PumpQuietFrames();

		// Assert
		Assert.Equal(1, rig.Expander.ItemsViewResizeCount);
	}

	[Theory]
	[MemberData(nameof(TickerTimings))]
	public void AnimatedExpandThenAnInstantCollapse_ResizesOnceForTheInstantCollapse(string tickerTimingName)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		rig.Behavior!.CollapsingLength = 0;

		rig.Tap();
		rig.PumpFrames(3);
		Assert.True(rig.ContentGrid.IsInTransition);

		// Act
		rig.Tap();

		// Assert
		Assert.False(rig.Expander.IsExpanded);
		Assert.Equal(1, rig.Expander.ItemsViewResizeCount);

		// Act
		rig.PumpQuietFrames();

		// Assert
		Assert.Equal(1, rig.Expander.ItemsViewResizeCount);
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[MemberData(nameof(TickerTimings))]
	public void AnimatedCollapseThenAnInstantExpand_ResizesOnceForTheInstantExpand(string tickerTimingName)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), isExpanded: true);
		rig.Behavior!.ExpandingLength = 0;

		rig.Tap();
		rig.PumpFrames(3);
		Assert.True(rig.ContentGrid.IsInTransition);

		// Act
		rig.Tap();

		// Assert
		Assert.True(rig.Expander.IsExpanded);
		Assert.Equal(1, rig.Expander.ItemsViewResizeCount);

		// Act
		rig.PumpQuietFrames();

		// Assert
		Assert.Equal(1, rig.Expander.ItemsViewResizeCount);
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[MemberData(nameof(TickerTimings))]
	public void TapThenABindingChange_ResizesAfterTheBindingsTransition(string tickerTimingName)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));

		// Act
		rig.Tap();
		rig.PumpFrames(3);
		rig.Expander.IsExpanded = false;
		rig.PumpFrames(2);

		// Assert
		Assert.Equal(0, rig.Expander.ItemsViewResizeCount);

		// Act
		rig.PumpUntil(() => rig.Expander.ItemsViewResizeCount > 0);

		// Assert
		Assert.False(rig.ContentGrid.IsInTransition);
		Assert.False(rig.Content.IsVisible);

		// Act
		rig.PumpQuietFrames();

		// Assert
		Assert.Equal(1, rig.Expander.ItemsViewResizeCount);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void CustomController_GetsTheWholeContentForTheWholeChange(bool isExpandedAtStart)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, isExpandedAtStart, shouldAttachTheBehavior: false);
		var controller = new SnapshotController(rig);
		rig.Expander.ExpansionController = controller;

		// Act
		rig.Tap();

		// Assert
		var snapshot = Assert.Single(controller.Snapshots);
		Assert.False(snapshot.IsFractionSet);
		Assert.Equal(expandedHeight, snapshot.Height, 0.000001);
		Assert.True(snapshot.IsContentVisible);
		Assert.True(snapshot.IsClipped);
		Assert.Equal(isExpandedAtStart ? nameof(IExpansionController.CollapseContentAsync) : nameof(IExpansionController.ExpandContentAsync), snapshot.MethodName);

		// Act
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		// Assert
		Assert.Equal(!isExpandedAtStart, rig.Content.IsVisible);
		Assert.False(rig.ContentGrid.IsInTransition);
		Assert.Equal(!isExpandedAtStart ? expandedHeight : headerHeight, rig.MeasureHeight(), 0.000001);
		Assert.Equal(0, rig.FractionChangeCount);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ControllerReplacedDuringTheBehaviorsAnimation_GetsTheWholeContent(bool isExpandedAtStart)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, isExpandedAtStart);

		rig.Tap();
		rig.PumpFrames(3);
		Assert.InRange(rig.ContentGrid.ShownContentFraction, 0.01, 0.99);
		var controller = new SnapshotController(rig);
		rig.Expander.ExpansionController = controller;

		// Act
		rig.Tap();

		// Assert
		var snapshot = Assert.Single(controller.Snapshots);
		Assert.False(snapshot.IsFractionSet);
		Assert.Equal(expandedHeight, snapshot.Height, 0.000001);

		// Act
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		// Assert
		Assert.Equal(isExpandedAtStart ? expandedHeight : headerHeight, rig.MeasureHeight(), 0.000001);
		Assert.Empty(rig.EscapedExceptions);
	}

	static TheoryData<string> BuildTickerTimings()
	{
		var rows = new TheoryData<string>();

		foreach (var timing in Enum.GetValues<TickerTiming>())
		{
			rows.Add(timing.ToString());
		}

		return rows;
	}

	sealed class ThrowingController(string faultMessage) : IExpansionController
	{
		public async Task ExpandContentAsync(Maui.Views.Expander expander, CancellationToken token = default)
		{
			await Task.Yield();
			throw new InvalidOperationException(faultMessage);
		}

		public async Task CollapseContentAsync(Maui.Views.Expander expander, CancellationToken token = default)
		{
			await Task.Yield();
			throw new InvalidOperationException(faultMessage);
		}
	}

	sealed class WaitingExpandController : IExpansionController
	{
		public CancellationToken? ExpandToken { get; private set; }

		public bool WasTheExpandTokenCancelledWhenTheCollapseStarted { get; private set; }

		public Task ExpandContentAsync(Maui.Views.Expander expander, CancellationToken token = default)
		{
			ExpandToken = token;
			return Task.Delay(Timeout.Infinite, token);
		}

		public Task CollapseContentAsync(Maui.Views.Expander expander, CancellationToken token = default)
		{
			WasTheExpandTokenCancelledWhenTheCollapseStarted = ExpandToken?.IsCancellationRequested is true;
			return Task.CompletedTask;
		}
	}

	// Like a hand-written controller: its cancel callback completes the source, and the registration is never disposed.
	sealed class ManuallyFinishedController(bool doesTheCancelCallbackThrowIfTheExpandFinished) : IExpansionController
	{
		TaskCompletionSource? expandSource;

		public CancellationToken? ExpandToken { get; private set; }

		public void FinishTheExpand() => expandSource?.SetResult();

		public Task ExpandContentAsync(Maui.Views.Expander expander, CancellationToken token = default)
		{
			ExpandToken = token;
			var source = new TaskCompletionSource();
			expandSource = source;
			token.Register(() =>
			{
				if (doesTheCancelCallbackThrowIfTheExpandFinished)
				{
					source.SetCanceled(token);
				}
				else
				{
					source.TrySetCanceled(token);
				}
			});

			return source.Task;
		}

		public Task CollapseContentAsync(Maui.Views.Expander expander, CancellationToken token = default) => Task.CompletedTask;
	}

	// Like a hand-written controller whose cancel callback runs app code before it completes the source
	sealed class ControllerWithAppCodeInItsCancelCallback(Action runTheAppCode) : IExpansionController
	{
		readonly List<TaskCompletionSource> sources = [];

		public void FinishEveryChange()
		{
			foreach (var source in sources)
			{
				source.TrySetResult();
			}
		}

		public Task ExpandContentAsync(Maui.Views.Expander expander, CancellationToken token = default) => StartTheChange(token);

		public Task CollapseContentAsync(Maui.Views.Expander expander, CancellationToken token = default) => StartTheChange(token);

		Task StartTheChange(CancellationToken token)
		{
			var source = new TaskCompletionSource();
			sources.Add(source);
			token.Register(() =>
			{
				runTheAppCode();
				source.TrySetCanceled(token);
			});

			return source.Task;
		}
	}

	sealed class SnapshotController(ExpanderFrameRig rig) : IExpansionController
	{
		public List<ControllerSnapshot> Snapshots { get; } = [];

		public Task ExpandContentAsync(Maui.Views.Expander expander, CancellationToken token = default) => TakeSnapshot(nameof(ExpandContentAsync));

		public Task CollapseContentAsync(Maui.Views.Expander expander, CancellationToken token = default) => TakeSnapshot(nameof(CollapseContentAsync));

		Task TakeSnapshot(string methodName)
		{
			Snapshots.Add(new ControllerSnapshot(
				methodName,
				rig.ContentGrid.IsSet(Maui.Views.Expander.ExpanderLayout.ShownContentFractionProperty),
				rig.MeasureHeight(),
				rig.Content.IsVisible,
				rig.ContentGrid.IsClippedToBounds));

			return Task.CompletedTask;
		}
	}

	sealed record ControllerSnapshot(string MethodName, bool IsFractionSet, double Height, bool IsContentVisible, bool IsClipped);

	sealed class TraceCapture : TraceListener
	{
		readonly string expectedText;
		volatile bool wasFaultReported;

		public TraceCapture(string expectedText)
		{
			this.expectedText = expectedText;
			Trace.Listeners.Add(this);
		}

		public bool WasFaultReported => wasFaultReported;

		public override void Write(string? message) => WriteLine(message);

		public override void WriteLine(string? message)
		{
			if (message?.Contains(expectedText, StringComparison.Ordinal) is true)
			{
				wasFaultReported = true;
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