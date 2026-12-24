using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.Behaviors;
using Xunit.Sdk;

namespace CommunityToolkit.Maui.DeviceTests;

public abstract class AnimationContractTestBase<TAnimation> : AnimationTestBase where TAnimation : BaseAnimation
{
	// Every run reaches its peak exactly: the segment that leads there ends on it
	protected const double peakTolerance = 0.001;

	// A pool thread's cancellation queues the abort, and a frame after a stall can run ahead of a queued item on some platforms (Android draws at the vsync time),
	// so the rest of the run must outlast a stall of several seconds
	protected const uint lengthOfARunActedOnOffTheUIThread = 10 * runLength;

	// Makes a missed attempt rare
	const uint lengthOfARunCancelledMidRun = 3 * runLength;

	// Not the defaults: a view that ends at a default value instead of its own value fails
	protected abstract IReadOnlyList<(BindableProperty Property, double Value)> OriginalValues { get; }

	protected abstract BindableProperty PeakProperty { get; }

	// The first extreme of each run, from OriginalValues
	protected abstract double PeakValue { get; }

	// Rotate's last frame is turned by its full Rotation, and a translation's frames add their offsets to an external value, so no later frame is sure to show the original value again
	protected virtual bool DoesALaterFrameShowTheOriginalValueAfterAnExternalWrite => true;

	[Fact]
	public async Task AnimateCompletesAndReturnsTheViewToItsOriginalValues()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var runTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view),
				() => AssertPlatformViewFollows(handler, view, nativeStateAtRest, "in the middle of the run"),
				async missedRun =>
				{
					await missedRun.WaitAsync(waitTimeout);
					AssertAtOriginalValues(handler, view, OriginalValues, nativeStateAtRest, "after a run that ended before the test could act completed");
				});

			await runTask.WaitAsync(waitTimeout);
			AssertAtOriginalValues(handler, view, OriginalValues, nativeStateAtRest, "after the run completed");
		});
	}

	[Fact]
	public async Task TokenCancelledMidRunReturnsTheViewToItsOriginalValuesAndCancelsTheTask()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			using var cancellation = new CancellationTokenSource();
			var animation = CreateAnimation();
			animation.Length = lengthOfARunCancelledMidRun;

			// On the UI thread, as from a button's Clicked handler: the cancelled run can continue inside Cancel
			var runTask = await StartAndActMidRunAsync(view, () => animation.Animate(view, cancellation.Token), () => Assert.Null(Record.Exception(cancellation.Cancel)));

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runTask.WaitAsync(waitTimeout));
			Assert.True(runTask.IsCanceled, $"The run ended {runTask.Status}, expected Canceled.");
			await AssertStaysAtOriginalValuesAsync(handler, view, OriginalValues, nativeStateAtRest, "after the run was cancelled");
		});
	}

	// Cancelled inside a write of the property: MAUI still plays the rest of that frame, and BindableObject holds the restore until that write ends
	[Fact]
	public async Task TokenCancelledFromAPropertyChangedHandlerMidRunReturnsTheViewToItsOriginalValuesAndCancelsTheTask()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var lastRunMissedTheCancellation = "no run started";

			await RepeatAttemptsThatMissedTheRunAsync(async () =>
			{
				using var cancellation = new CancellationTokenSource();
				var animation = CreateAnimation();
				animation.Length = lengthOfARunCancelledMidRun;
				var hasCancelled = false;
				view.PropertyChanged += CancelOnTheFirstWriteInTheMiddleOfTheRun;

				try
				{
					var runTask = animation.Animate(view, cancellation.Token);
					var runException = await Record.ExceptionAsync(() => runTask.WaitAsync(waitTimeout));

					if (!hasCancelled)
					{
						lastRunMissedTheCancellation = $"the run ended {runTask.Status} without a write in the middle of the run";
						return false;
					}

					Assert.IsType<OperationCanceledException>(runException, exactMatch: false);
					Assert.True(runTask.IsCanceled, $"The run ended {runTask.Status}, expected Canceled.");
					await AssertStaysAtOriginalValuesAsync(handler, view, OriginalValues, nativeStateAtRest, "after the run was cancelled from a PropertyChanged handler");
					return true;
				}
				finally
				{
					view.PropertyChanged -= CancelOnTheFirstWriteInTheMiddleOfTheRun;
				}

				void CancelOnTheFirstWriteInTheMiddleOfTheRun(object? sender, PropertyChangedEventArgs e)
				{
					if (!hasCancelled && e.PropertyName == PeakProperty.PropertyName)
					{
						var value = (double)view.GetValue(PeakProperty);

						if (IsMidRun(value) && !IsAtPeak(value))
						{
							hasCancelled = true;
							cancellation.Cancel();
						}
					}
				}
			}, () => lastRunMissedTheCancellation);
		});
	}

	[Fact]
	public async Task AnimateCalledOffTheUIThreadChangesTheViewOnlyOnTheUIThread()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var uiThreadId = Environment.CurrentManagedThreadId;
			var changesOffTheUIThread = new ConcurrentQueue<string>();
			view.PropertyChanged += RecordChangeOffTheUIThread;

			try
			{
				var animation = CreateAnimation();

				var completionError = await Record.ExceptionAsync(() => Task.Run(() => animation.Animate(view)).WaitAsync(waitTimeout));
				AssertNoChangeOffTheUIThread("while a run started off the UI thread played");
				Assert.Null(completionError);
				AssertAtOriginalValues(handler, view, OriginalValues, nativeStateAtRest, "after a run started off the UI thread completed");

				animation.Length = lengthOfARunActedOnOffTheUIThread;
				using var cancellation = new CancellationTokenSource();
				// The UI thread waits while a pool thread cancels, so no frame can end the run before the cancellation queued its abort
				var runTask = await StartAndActMidRunAsync(view, () => Task.Run(() => animation.Animate(view, cancellation.Token)),
					() => Assert.True(Task.Run(cancellation.Cancel).Wait(waitTimeout), "The pool thread did not cancel the token."));

				var cancellationOutcome = await Record.ExceptionAsync(() => runTask.WaitAsync(waitTimeout));
				AssertNoChangeOffTheUIThread("while a run started off the UI thread was cancelled off the UI thread");
				Assert.IsType<OperationCanceledException>(cancellationOutcome, exactMatch: false);
				Assert.True(runTask.IsCanceled, $"The run ended {runTask.Status}, expected Canceled.");
				await AssertStaysAtOriginalValuesAsync(handler, view, OriginalValues, nativeStateAtRest, "after a run started off the UI thread was cancelled");
			}
			finally
			{
				view.PropertyChanged -= RecordChangeOffTheUIThread;
			}

			// .NET MAUI maps each change to the platform view on the thread that made it, and only the UI thread may touch platform views
			void AssertNoChangeOffTheUIThread(string moment) =>
				Assert.True(changesOffTheUIThread.IsEmpty, $"The view changed off the UI thread {moment}: {string.Join(", ", changesOffTheUIThread)}.");

			void RecordChangeOffTheUIThread(object? sender, PropertyChangedEventArgs e)
			{
				if (Environment.CurrentManagedThreadId != uiThreadId)
				{
					changesOffTheUIThread.Enqueue(string.Create(CultureInfo.InvariantCulture, $"{e.PropertyName} on thread {Environment.CurrentManagedThreadId}"));
				}
			}
		});
	}

	[Fact]
	public async Task AnimationBehaviorTriggeredMidRunReturnsTheViewToItsOriginalValues()
	{
		SetupBuilder();

		var animation = new ObservedAnimation(CreateAnimation());
		var behavior = new AnimationBehavior { AnimationType = animation };
		var view = CreateAnimatedView(OriginalValues);
		view.Behaviors.Add(behavior);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			Task? peakAgainTask = null;
			await TriggerAndActMidRunAsync(view, behavior, animation, () =>
			{
				peakAgainTask = WaitForPeakAsync(view);
				behavior.AnimateCommand.Execute(CancellationToken.None);
			}, CancellationToken.None);
			await animation.WaitForEndedAnimationsAsync(2);

			// The wait task completes through a continuation, so it can trail the end of the run by a moment
			Assert.NotNull(peakAgainTask);
			var peakError = await Record.ExceptionAsync(() => peakAgainTask);
			Assert.True(peakError is null, "The animation triggered again did not reach its peak.");
			AssertAtOriginalValues(handler, view, OriginalValues, nativeStateAtRest, "after the animation triggered again");

			behavior.AnimateCommand.Execute(CancellationToken.None);
			await animation.WaitForEndedAnimationsAsync(1);

			AssertAtOriginalValues(handler, view, OriginalValues, nativeStateAtRest, "after a later animation");
		});
	}

	[Fact]
	public async Task AnimateWithTheSystemsAnimationsOffCompletesAndLeavesTheViewAtItsOriginalValues()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			await DisableSystemAnimationsAsync(handler);

			await CreateAnimation().Animate(view).WaitAsync(waitTimeout);

			AssertAtOriginalValues(handler, view, OriginalValues, nativeStateAtRest, "after a run with the system's animations off");
		});
	}

	[Fact]
	public async Task SystemAnimationsSwitchedOffMidRunEndTheRunAtTheOriginalValues()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			// MAUI force-finishes every running animation when its ticker reports the system's animations off, as when Reduce Motion is switched on
			var runTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), () => DisableSystemAnimations(handler));

			await runTask.WaitAsync(waitTimeout);
			Assert.True(runTask.IsCompletedSuccessfully, $"The run ended {runTask.Status}, expected it to complete.");
			await AssertStaysAtOriginalValuesAsync(handler, view, OriginalValues, nativeStateAtRest, "after the system's animations were switched off mid-run");
		});
	}

	// .NET MAUI disconnects the handlers of a page that is popped, so the platform view stops following the view while the run goes on
	[Fact]
	public async Task PageLeftMidRunCompletesTheRunAtTheOriginalValuesAndTheReconnectedViewShowsThem()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var source = BindOneWayAndGetSource(view);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var runTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view),
				() => Assert.Null(Record.Exception(() => view.Handler?.DisconnectHandler())),
				async missedRun => await missedRun.WaitAsync(waitTimeout));

			await runTask.WaitAsync(waitTimeout);
			Assert.True(runTask.IsCompletedSuccessfully, $"The run ended {runTask.Status}, expected it to complete.");
			AssertTheViewHasItsOriginalValues(view, "after the page was left mid-run");

			var reconnectedHandler = await ShowTheViewAgainAsync(view, nativeStateAtRest);
			AssertAtOriginalValues(reconnectedHandler, view, OriginalValues, nativeStateAtRest, "after the page was left mid-run and shown again");

			source.Value = GetValueBetweenOriginalAndPeak();

			Assert.Equal(source.Value, (double)view.GetValue(PeakProperty), peakTolerance);
			AssertPlatformViewFollows(reconnectedHandler, view, nativeStateAtRest, "after a source change that followed the page being shown again");
		});
	}

	[Fact]
	public async Task TokenCancelledAfterThePageWasLeftMidRunCancelsTheTaskAndReturnsTheViewToItsOriginalValues()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			using var cancellation = new CancellationTokenSource();
			var animation = CreateAnimation();
			animation.Length = lengthOfARunCancelledMidRun;

			var runTask = await StartAndActMidRunAsync(view, () => animation.Animate(view, cancellation.Token),
				() =>
				{
					Assert.Null(Record.Exception(() => view.Handler?.DisconnectHandler()));
					Assert.Null(Record.Exception(cancellation.Cancel));
				},
				async missedRun => await missedRun.WaitAsync(waitTimeout));

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runTask.WaitAsync(waitTimeout));
			Assert.True(runTask.IsCanceled, $"The run ended {runTask.Status}, expected Canceled.");
			AssertTheViewHasItsOriginalValues(view, "after the page was left and the run was cancelled");

			var reconnectedHandler = await ShowTheViewAgainAsync(view, nativeStateAtRest);
			AssertAtOriginalValues(reconnectedHandler, view, OriginalValues, nativeStateAtRest, "after the page was left, the run was cancelled and the page was shown again");
		});
	}

	[Fact]
	public async Task AnimationBehaviorCommandTokenCancelledMidRunReturnsTheViewToItsOriginalValues()
	{
		SetupBuilder();

		var animation = new ObservedAnimation(CreateAnimation());
		var behavior = new AnimationBehavior { AnimationType = animation };
		var view = CreateAnimatedView(OriginalValues);
		view.Behaviors.Add(behavior);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			using var cancellation = new CancellationTokenSource();

			// The command is async void: an OperationCanceledException escaping it would crash this test app
			await TriggerAndActMidRunAsync(view, behavior, animation, cancellation.Cancel, cancellation.Token);
			await animation.WaitForEndedAnimationsAsync(1);

			await AssertStaysAtOriginalValuesAsync(handler, view, OriginalValues, nativeStateAtRest, "after the command's token was cancelled mid-run");
		});
	}

	[Fact]
	public async Task AnimateFromDefaultValuesReturnsTheViewToThem()
	{
		SetupBuilder();

		// Views at rest usually have the default values, for which .NET MAUI's platform code takes other paths (Windows removes the transform)
		var defaultValues = OriginalValues.Select(originalValue => (originalValue.Property, (double)originalValue.Property.DefaultValue)).ToList();
		var view = CreateAnimatedView(defaultValues);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			await CreateAnimation().Animate(view).WaitAsync(waitTimeout);

			AssertAtOriginalValues(handler, view, defaultValues, nativeStateAtRest, "after a run from the default values");
		});
	}

	[Fact]
	public async Task AnimateLetsLaterSourceChangesOfAOneWayBindingReachThePlatformView()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var source = BindOneWayAndGetSource(view);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			await CreateAnimation().Animate(view).WaitAsync(waitTimeout);
			source.Value = GetValueBetweenOriginalAndPeak();

			Assert.Equal(source.Value, (double)view.GetValue(PeakProperty), peakTolerance);
			AssertPlatformViewFollows(handler, view, nativeStateAtRest, "after a source change that followed the run");
		});
	}

	[Fact]
	public async Task AnimateTwiceWithAnEqualSourceRefreshBetweenLetsLaterSourceChangesReachThePlatformView()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var source = BindOneWayAndGetSource(view);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			await CreateAnimation().Animate(view).WaitAsync(waitTimeout);

			// A view model that refreshes a property with its current value makes the binding store a new box without a PropertyChanged on the view
			source.Value = GetOriginalPeakValue();
			await CreateAnimation().Animate(view).WaitAsync(waitTimeout);
			source.Value = GetValueBetweenOriginalAndPeak();

			Assert.Equal(source.Value, (double)view.GetValue(PeakProperty), peakTolerance);
			AssertPlatformViewFollows(handler, view, nativeStateAtRest, "after two runs with an equal source refresh between them and a source change that followed them");
		});
	}

	// A Fade, Scale or Rotate run writes its start value inside Commit, so a run that a PropertyChanged handler starts writes inside the running one's write
	[Fact]
	public async Task AnimateStartedFromAPropertyChangedHandlerMidRunLetsLaterSourceChangesReachThePlatformView()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var source = BindOneWayAndGetSource(view);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			Task? secondRunTask = null;

			await RepeatAttemptsThatMissedTheRunAsync(async () =>
			{
				view.PropertyChanged += StartASecondRunOnTheFirstWriteInTheMiddleOfTheRun;

				try
				{
					await CreateAnimation().Animate(view).WaitAsync(waitTimeout);
				}
				finally
				{
					view.PropertyChanged -= StartASecondRunOnTheFirstWriteInTheMiddleOfTheRun;
				}

				return secondRunTask is not null;
			}, () => "the run ended without a write in the middle of the run");

			Assert.NotNull(secondRunTask);
			await secondRunTask.WaitAsync(waitTimeout);
			source.Value = GetValueBetweenOriginalAndPeak();

			Assert.Equal(source.Value, (double)view.GetValue(PeakProperty), peakTolerance);
			AssertPlatformViewFollows(handler, view, nativeStateAtRest, "after a run started from a PropertyChanged handler mid-run and a source change that followed both runs");

			void StartASecondRunOnTheFirstWriteInTheMiddleOfTheRun(object? sender, PropertyChangedEventArgs e)
			{
				if (secondRunTask is null && e.PropertyName == PeakProperty.PropertyName)
				{
					var value = (double)view.GetValue(PeakProperty);

					if (IsMidRun(value) && !IsAtPeak(value))
					{
						secondRunTask = CreateAnimation().Animate(view);
					}
				}
			}
		});
	}

	// BindableObject drains the app's queued write ahead of the nested run's, so the chain must still see the app's write
	[Fact]
	public async Task AnimateStartedFromAPropertyChangedHandlerThatAlsoWroteThePropertyKeepsThePlatformViewInSync()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var source = BindOneWayAndGetSource(view);
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == PeakProperty.PropertyName ? (double)view.GetValue(PeakProperty) : lastNotifiedValue;

		await RunLoadedAsync(view, async (handler, _) =>
		{
			Task? secondRunTask = null;

			await RepeatAttemptsThatMissedTheRunAsync(async () =>
			{
				view.PropertyChanged += WriteThenStartASecondRunOnTheFirstWriteInTheMiddleOfTheRun;

				try
				{
					await CreateAnimation().Animate(view).WaitAsync(waitTimeout);
				}
				finally
				{
					view.PropertyChanged -= WriteThenStartASecondRunOnTheFirstWriteInTheMiddleOfTheRun;
				}

				return secondRunTask is not null;
			}, () => "the run ended without a write in the middle of the run");

			Assert.NotNull(secondRunTask);
			await secondRunTask.WaitAsync(waitTimeout);
			source.Value = GetValueBetweenOriginalAndPeak() + (PeakValue - GetValueBetweenOriginalAndPeak()) / 2;

			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} (after a handler wrote the property and started a second run mid-run, and a source change that followed both runs)");
			Assert.Equal(lastNotifiedValue, (double)view.GetValue(PeakProperty), peakTolerance);

			void WriteThenStartASecondRunOnTheFirstWriteInTheMiddleOfTheRun(object? sender, PropertyChangedEventArgs e)
			{
				if (secondRunTask is null && e.PropertyName == PeakProperty.PropertyName)
				{
					var value = (double)view.GetValue(PeakProperty);

					// Only a value the frame does not hold: an equal write there can count as the run's own (AnimationWriteContract.md L2)
					if (IsMidRun(value) && !IsAtPeak(value) && Math.Abs(value - GetValueBetweenOriginalAndPeak()) > peakTolerance)
					{
						view.SetValue(PeakProperty, GetValueBetweenOriginalAndPeak());
						secondRunTask = CreateAnimation().Animate(view);
					}
				}
			}
		});
	}

	// BindableObject drains the binding's write inside the running write, ahead of the nested run's start, so the runs see that write only there
	[Fact]
	public Task AnimateStartedFromAPropertyChangedHandlerThatChangedTheBindingsSourceKeepsThePlatformViewInSync() =>
		AssertASecondRunStartedFromAHandlerThatChangedTheSourceKeepsTheViewInSyncAsync(BindingMode.OneWay);

	// A TwoWay binding writes each value that lands in the drain back to its source, and BindableObject drains those writes after the animation's own
	[Fact]
	public Task AnimateStartedFromAPropertyChangedHandlerThatChangedATwoWayBindingsSourceKeepsTheSourceAndThePlatformViewInSync() =>
		AssertASecondRunStartedFromAHandlerThatChangedTheSourceKeepsTheViewInSyncAsync(BindingMode.TwoWay);

	// BindableObject drains the handler's write inside the running write, after the handler cancelled the run, so the run sees that write only there
	[Fact]
	public async Task TokenCancelledFromAPropertyChangedHandlerThatAlsoWroteThePropertyKeepsThePlatformViewInSync()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var source = BindOneWayAndGetSource(view);
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == PeakProperty.PropertyName ? (double)view.GetValue(PeakProperty) : lastNotifiedValue;

		await RunLoadedAsync(view, async (handler, _) =>
		{
			var lastRunMissedTheCancellation = "no run started";

			await RepeatAttemptsThatMissedTheRunAsync(async () =>
			{
				using var cancellation = new CancellationTokenSource();
				var animation = CreateAnimation();
				animation.Length = lengthOfARunCancelledMidRun;
				var hasCancelled = false;
				view.PropertyChanged += WriteThenCancelOnTheFirstWriteInTheMiddleOfTheRun;

				try
				{
					var runTask = animation.Animate(view, cancellation.Token);
					var runException = await Record.ExceptionAsync(() => runTask.WaitAsync(waitTimeout));

					if (!hasCancelled)
					{
						lastRunMissedTheCancellation = $"the run ended {runTask.Status} without a write in the middle of the run";
						return false;
					}

					Assert.IsType<OperationCanceledException>(runException, exactMatch: false);
					Assert.True(runTask.IsCanceled, $"The run ended {runTask.Status}, expected Canceled.");
					return true;
				}
				finally
				{
					view.PropertyChanged -= WriteThenCancelOnTheFirstWriteInTheMiddleOfTheRun;
				}

				void WriteThenCancelOnTheFirstWriteInTheMiddleOfTheRun(object? sender, PropertyChangedEventArgs e)
				{
					if (!hasCancelled && e.PropertyName == PeakProperty.PropertyName)
					{
						var value = (double)view.GetValue(PeakProperty);

						// Only a value the frame does not hold: an equal write there can count as the run's own (AnimationWriteContract.md L2)
						if (IsMidRun(value) && !IsAtPeak(value) && Math.Abs(value - GetValueBetweenOriginalAndPeak()) > peakTolerance)
						{
							hasCancelled = true;
							view.SetValue(PeakProperty, GetValueBetweenOriginalAndPeak());
							cancellation.Cancel();
						}
					}
				}
			}, () => lastRunMissedTheCancellation);

			AssertThePeakPropertyIs(view, GetValueBetweenOriginalAndPeak(), "after a handler wrote the property and cancelled the run mid-run");
			source.Value = GetValueBetweenOriginalAndPeak() + (PeakValue - GetValueBetweenOriginalAndPeak()) / 2;

			// The run ends at the app's value, a local value that a later source change stays beneath
			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} (after a handler wrote the property and cancelled the run mid-run, and a source change that followed the run)");
			Assert.Equal(lastNotifiedValue, (double)view.GetValue(PeakProperty), peakTolerance);
			AssertThePeakPropertyIs(view, GetValueBetweenOriginalAndPeak(), "after a handler wrote the property and cancelled the run mid-run, and a source change that followed the run");
		});
	}

	// BindableObject drains the binding's write ahead of the restore that the cancellation queues, so that restore lands over the binding's value
	[Fact]
	public Task TokenCancelledFromAPropertyChangedHandlerThatChangedTheBindingsSourceKeepsThePlatformViewInSync() =>
		AssertACancellationFromAHandlerThatChangedTheSourceKeepsTheViewInSyncAsync(BindingMode.OneWay);

	// A TwoWay binding writes each value that lands in the drain back to its source, and BindableObject drains those writes after the animation's own
	[Fact]
	public Task TokenCancelledFromAPropertyChangedHandlerThatChangedATwoWayBindingsSourceKeepsTheSourceAndThePlatformViewInSync() =>
		AssertACancellationFromAHandlerThatChangedTheSourceKeepsTheViewInSyncAsync(BindingMode.TwoWay);

	// Cancelled in the same turn as the app's write, the run ends with no frame after that write, so the view already shows the value the run ends at
	[Fact]
	public async Task TokenCancelledAfterAnAppWriteMidRunEndsAtTheAppsValueWithTheTwoWaySourceThere()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var source = BindAndGetSource(view, BindingMode.TwoWay);
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == PeakProperty.PropertyName ? (double)view.GetValue(PeakProperty) : lastNotifiedValue;

		await RunLoadedAsync(view, async (handler, _) =>
		{
			using var cancellation = new CancellationTokenSource();
			var animation = CreateAnimation();
			animation.Length = lengthOfARunCancelledMidRun;

			var runTask = await StartAndActMidRunAsync(view, () => animation.Animate(view, cancellation.Token), () =>
			{
				view.SetValue(PeakProperty, GetValueBetweenOriginalAndPeak());
				Assert.Null(Record.Exception(cancellation.Cancel));
			});

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runTask.WaitAsync(waitTimeout));
			Assert.True(runTask.IsCanceled, $"The run ended {runTask.Status}, expected Canceled.");

			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} (after an app write mid-run and a cancellation that followed it)");
			Assert.Equal(lastNotifiedValue, (double)view.GetValue(PeakProperty), peakTolerance);
			AssertThePeakPropertyIs(view, GetValueBetweenOriginalAndPeak(), "after an app write mid-run and a cancellation that followed it");
			AssertTheTwoWaySourceHoldsTheViewsValue(view, source, "after an app write mid-run and a cancellation that followed it");
		});
	}

	[Fact]
	public async Task AnimateWithAnAppWriteWhileRunningKeepsThePlatformViewInSync()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var source = BindOneWayAndGetSource(view);
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == PeakProperty.PropertyName ? (double)view.GetValue(PeakProperty) : lastNotifiedValue;

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var runTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), () => view.SetValue(PeakProperty, GetValueBetweenOriginalAndPeak()));

			await runTask.WaitAsync(waitTimeout);
			AssertThePeakPropertyIs(view, GetValueBetweenOriginalAndPeak(), "after an app write during the run");
			source.Value = GetValueBetweenOriginalAndPeak() + (PeakValue - GetValueBetweenOriginalAndPeak()) / 2;

			// The run ends at the app's value, a local value that a later source change stays beneath
			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} (after an app write during the run and a source change that followed the run)");
			Assert.Equal(lastNotifiedValue, (double)view.GetValue(PeakProperty), peakTolerance);
			AssertThePeakPropertyIs(view, GetValueBetweenOriginalAndPeak(), "after an app write during the run and a source change that followed the run");
		});
	}

	[Fact]
	public async Task AnimateWithAnAppWriteThenASecondRunKeepsThePlatformViewInSync()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var source = BindOneWayAndGetSource(view);
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == PeakProperty.PropertyName ? (double)view.GetValue(PeakProperty) : lastNotifiedValue;

		await RunLoadedAsync(view, async (handler, _) =>
		{
			Task? secondRunTask = null;
			var firstRunTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), () =>
			{
				view.SetValue(PeakProperty, GetValueBetweenOriginalAndPeak());
				secondRunTask = CreateAnimation().Animate(view);
			});

			Assert.NotNull(secondRunTask);
			await Task.WhenAll(firstRunTask, secondRunTask).WaitAsync(waitTimeout);
			source.Value = GetValueBetweenOriginalAndPeak() + (PeakValue - GetValueBetweenOriginalAndPeak()) / 2;

			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} (after an app write, a second run and a source change that followed the runs)");
			Assert.Equal(lastNotifiedValue, (double)view.GetValue(PeakProperty), peakTolerance);
		});
	}

	[Fact]
	public async Task AnimateWhenAPropertyChangedHandlerMakesALocalWriteInsideAnAnimatedWriteKeepsThePlatformViewInSync()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var source = BindOneWayAndGetSource(view);
		var valueTheHandlerSets = GetValueBetweenOriginalAndPeak();
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		var hasTheHandlerWritten = false;
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != PeakProperty.PropertyName)
			{
				return;
			}

			var value = (double)view.GetValue(PeakProperty);

			// Only a value the frame does not hold: an equal write there can count as the run's own (AnimationWriteContract.md L2)
			if (!hasTheHandlerWritten && IsMidRun(value) && !IsAtPeak(value) && Math.Abs(value - valueTheHandlerSets) > peakTolerance)
			{
				hasTheHandlerWritten = true;
				view.SetValue(PeakProperty, valueTheHandlerSets);
			}

			lastNotifiedValue = (double)view.GetValue(PeakProperty);
		};

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			await RepeatAttemptsThatMissedTheRunAsync(async () =>
			{
				hasTheHandlerWritten = false;
				await CreateAnimation().Animate(view).WaitAsync(waitTimeout);
				return hasTheHandlerWritten;
			}, () => "the handler saw no mid-run write below the peak");

			source.Value = GetOriginalPeakValue() + (PeakValue - GetOriginalPeakValue()) / 4;

			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} (after a handler wrote inside an animated write and a source change that followed the run)");
			Assert.Equal(lastNotifiedValue, (double)view.GetValue(PeakProperty), peakTolerance);
		});
	}

	[Fact]
	public async Task AnimateWithABindingSourceChangeWhileRunningLetsTheBindingKeepFollowingItsSource()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var source = BindOneWayAndGetSource(view);
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == PeakProperty.PropertyName ? (double)view.GetValue(PeakProperty) : lastNotifiedValue;

		await RunLoadedAsync(view, async (handler, _) =>
		{
			var runTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), () => source.Value = GetValueBetweenOriginalAndPeak());

			await runTask.WaitAsync(waitTimeout);
			AssertThePeakPropertyIs(view, GetValueBetweenOriginalAndPeak(), "after the binding's source changed during the run");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after the binding's source changed during the run");

			source.Value = GetValueBetweenOriginalAndPeak() + (PeakValue - GetValueBetweenOriginalAndPeak()) / 2;

			AssertThePeakPropertyIs(view, source.Value, "after a source change that followed the run: the binding that wrote during the run keeps following its source");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after a source change that followed the run");
		});
	}

	// The binding writes the run's frames back only from the moment it is set, after the run already saw frames that no binding wrote back
	[Fact]
	public async Task TwoWayBindingSetMidRunEndsAtTheSourcesValue()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var source = new ValueSource { Value = GetValueBetweenOriginalAndPeak() };
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == PeakProperty.PropertyName ? (double)view.GetValue(PeakProperty) : lastNotifiedValue;

		await RunLoadedAsync(view, async (handler, _) =>
		{
			var runTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view),
				() => view.SetBinding(PeakProperty, new Binding(nameof(ValueSource.Value), BindingMode.TwoWay, source: source)));

			await runTask.WaitAsync(waitTimeout);
			AssertThePeakPropertyIs(view, GetValueBetweenOriginalAndPeak(), "after a TwoWay binding was set during the run");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after a TwoWay binding was set during the run");
			AssertTheTwoWaySourceHoldsTheViewsValue(view, source, "after a TwoWay binding was set during the run");

			source.Value = GetValueBetweenOriginalAndPeak() + (PeakValue - GetValueBetweenOriginalAndPeak()) / 2;

			AssertThePeakPropertyIs(view, source.Value, "after a source change that followed the run: the TwoWay binding set during the run keeps following its source");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after a source change that followed the run");
			AssertTheTwoWaySourceHoldsTheViewsValue(view, source, "after a source change that followed the run");
		});
	}

	// .NET MAUI's SetBinding keeps the frame the view shows under the binding, where a later Style lands without a PropertyChanged (AnimationWriteContract.md L8)
	[Fact]
	public async Task TwoWayBindingSetMidRunKeepsTheFrameUnderItForALaterStyle()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var source = new ValueSource { Value = GetValueBetweenOriginalAndPeak() };
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		var frameKeptUnderTheBinding = double.NaN;
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == PeakProperty.PropertyName ? (double)view.GetValue(PeakProperty) : lastNotifiedValue;

		await RunLoadedAsync(view, async (handler, _) =>
		{
			var runTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), () =>
			{
				frameKeptUnderTheBinding = (double)view.GetValue(PeakProperty);
				view.SetBinding(PeakProperty, new Binding(nameof(ValueSource.Value), BindingMode.TwoWay, source: source));
			});

			await runTask.WaitAsync(waitTimeout);
			AssertThePeakPropertyIs(view, source.Value, "after a TwoWay binding was set during the run");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after a TwoWay binding was set during the run");
			var endValue = (double)view.GetValue(PeakProperty);
			var nativeStateAtTheEnd = DescribeNativeState(handler);

			view.Style = new Style(view.GetType()) { Setters = { new Setter { Property = PeakProperty, Value = GetValueBeyondTheOriginalValue() } } };

			var value = (double)view.GetValue(PeakProperty);
			Assert.True(value.Equals(frameKeptUnderTheBinding), $"The view's {PeakProperty.PropertyName} is {value} after a later Style, expected the frame {frameKeptUnderTheBinding} that the binding kept under it.");
			Assert.True(lastNotifiedValue.Equals(endValue), $"The later Style raised a {PeakProperty.PropertyName} PropertyChanged ({lastNotifiedValue}); .NET MAUI stores it under the kept frame without one.");
			Assert.True(DescribeNativeState(handler) == nativeStateAtTheEnd, $"The platform view changed after the later Style ({DescribeNativeState(handler)}); without a PropertyChanged it keeps {nativeStateAtTheEnd}.");
		});
	}

	// Set inside a frame's write, the binding's first write-back is an equal write, which the next changed value, written back too, shows to be the binding's (AnimationWriteContract.md, External write)
	[Fact]
	public async Task TwoWayBindingWhoseSourceHoldsTheFrameSetInsideThatFramesPropertyChangedEndsAtTheOriginalValues()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		ValueSource? source = null;

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			await RepeatAttemptsThatMissedTheRunAsync(async () =>
			{
				view.PropertyChanged += SetABindingToTheFrameInTheMiddleOfTheRun;

				try
				{
					await CreateAnimation().Animate(view).WaitAsync(waitTimeout);
				}
				finally
				{
					view.PropertyChanged -= SetABindingToTheFrameInTheMiddleOfTheRun;
				}

				return source is not null;
			}, () => "the run ended without a write in the middle of the run");

			Assert.NotNull(source);
			await AssertStaysAtOriginalValuesAsync(handler, view, OriginalValues, nativeStateAtRest, "after a TwoWay binding whose source held the frame was set inside that frame's PropertyChanged");
			AssertTheTwoWaySourceHoldsTheViewsValue(view, source, "after a TwoWay binding whose source held the frame was set inside that frame's PropertyChanged");

			source.Value = GetValueBetweenOriginalAndPeak();

			AssertThePeakPropertyIs(view, source.Value, "after a source change that followed the run: the binding set during the run keeps following its source");
			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} (after a source change that followed the run)");

			void SetABindingToTheFrameInTheMiddleOfTheRun(object? sender, PropertyChangedEventArgs e)
			{
				if (source is null && e.PropertyName == PeakProperty.PropertyName)
				{
					var value = (double)view.GetValue(PeakProperty);

					if (IsMidRun(value) && !IsAtPeak(value))
					{
						source = new ValueSource { Value = value };
						view.SetBinding(PeakProperty, new Binding(nameof(ValueSource.Value), BindingMode.TwoWay, source: source));
					}
				}
			}
		});
	}

	// The source sends each value back one rounding step off, which is still the run's own value (AnimationWriteContract.md, External write)
	[Fact]
	public async Task TwoWayBindingWhoseSourceConvertsUnitsEndsAtTheOriginalValues()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var source = new PixelsSource { Value = GetOriginalPeakValue() };
		view.SetBinding(PeakProperty, new Binding(nameof(PixelsSource.Value), BindingMode.TwoWay, source: source));

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			await CreateAnimation().Animate(view).WaitAsync(waitTimeout);

			await AssertStaysAtOriginalValuesAsync(handler, view, OriginalValues, nativeStateAtRest, "after a run whose TwoWay source stores pixels");
			var value = (double)view.GetValue(PeakProperty);
			Assert.True(source.Value.Equals(value), $"The source holds {source.Value} ({source.Pixels} pixels), but the view's {PeakProperty.PropertyName} is {value}.");
		});
	}

	// A nested write inside a frame already holds the run's offset, so a translation must not add its offsets to it; the run ends at the last nested write (AnimationWriteContract.md, Translation frames)
	[Fact]
	public async Task PropertyChangedHandlerThatRoundsEveryFrameToAGridKeepsTheFramesInRangeAndEndsAtTheHandlersLastValue()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var gridStep = PeakProperty == VisualElement.OpacityProperty || PeakProperty == VisualElement.ScaleProperty || PeakProperty == VisualElement.ScaleXProperty ? 0.0625 : 0.5;
		var originalValue = GetOriginalPeakValue();
		var largestDistanceOfTheKeyframes = Math.Abs(PeakValue - originalValue);
		var notifiedValues = new List<double>();
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		var lastValueTheHandlerSet = double.NaN;

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != PeakProperty.PropertyName)
			{
				return;
			}

			var value = (double)view.GetValue(PeakProperty);
			notifiedValues.Add(value);
			lastNotifiedValue = value;
			var valueOnTheGrid = Math.Round(value / gridStep) * gridStep;

			if (valueOnTheGrid != value)
			{
				lastValueTheHandlerSet = valueOnTheGrid;
				view.SetValue(PeakProperty, valueOnTheGrid);
			}
		};

		await RunLoadedAsync(view, async (handler, _) =>
		{
			await CreateAnimation().Animate(view).WaitAsync(waitTimeout);

			Assert.False(double.IsNaN(lastValueTheHandlerSet), "The handler never rounded a frame.");
			var value = (double)view.GetValue(PeakProperty);
			Assert.True(value.Equals(lastValueTheHandlerSet), $"The view's {PeakProperty.PropertyName} is {value} after the run, expected the handler's last value {lastValueTheHandlerSet}.");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after a run whose frames a handler rounded to a grid");

			if (PeakProperty == VisualElement.TranslationXProperty || PeakProperty == VisualElement.TranslationYProperty)
			{
				var indexOutOfRange = notifiedValues.FindIndex(notified => Math.Abs(notified - originalValue) > largestDistanceOfTheKeyframes + gridStep + peakTolerance);
				Assert.True(indexOutOfRange < 0, $"The view showed {(indexOutOfRange < 0 ? 0 : notifiedValues[indexOutOfRange])}, farther than {largestDistanceOfTheKeyframes + gridStep} from its original {originalValue}: the translation added its offsets to the handler's nested writes. Values: {string.Join(", ", notifiedValues)}");
			}
		});
	}

	// A token cancelled before the Task ended ends the run canceled, also from inside the last change of a natural end (AnimationWriteContract.md P0-d)
	[Fact]
	public async Task TokenCancelledInsideTheLastChangeOfANaturalEndCancelsTheTask()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var source = BindOneWayAndGetSource(view);
		var sourcesValue = GetValueBetweenOriginalAndPeak();
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		var hasTheSourceChanged = false;
		var wasTheLastChangeCancelled = false;
		var wasTheRunPendingAtTheCancel = false;
		Task? latestRunTask = null;
		using var cancellation = new CancellationTokenSource();
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == PeakProperty.PropertyName ? (double)view.GetValue(PeakProperty) : lastNotifiedValue;

		await RunLoadedAsync(view, async (handler, _) =>
		{
			view.PropertyChanged += CancelInsideTheLastChange;

			try
			{
				var runTask = await StartAndActMidRunAsync(view, () => latestRunTask = CreateAnimation().Animate(view, cancellation.Token), () =>
				{
					source.Value = sourcesValue;
					hasTheSourceChanged = true;
				});
				var runException = await Record.ExceptionAsync(() => runTask.WaitAsync(waitTimeout));

				Assert.True(wasTheLastChangeCancelled, "No PropertyChanged showed the source's value after it changed.");
				Assert.True(wasTheRunPendingAtTheCancel, "The run's Task had ended before the token was cancelled.");
				Assert.IsType<OperationCanceledException>(runException, exactMatch: false);
				Assert.True(runTask.IsCanceled, $"The run ended {runTask.Status}, expected Canceled.");
			}
			finally
			{
				view.PropertyChanged -= CancelInsideTheLastChange;
			}

			AssertThePeakPropertyIs(view, sourcesValue, "after the run whose token was cancelled inside its last change");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after the run whose token was cancelled inside its last change");

			// The run's frames never show the source's value, except a translation's final frame, which adds its offsets to it, so the first change to that value is the last change of the run
			void CancelInsideTheLastChange(object? sender, PropertyChangedEventArgs e)
			{
				if (hasTheSourceChanged && !wasTheLastChangeCancelled && e.PropertyName == PeakProperty.PropertyName && (double)view.GetValue(PeakProperty) == sourcesValue)
				{
					wasTheLastChangeCancelled = true;
					wasTheRunPendingAtTheCancel = latestRunTask?.IsCompleted is false;
					cancellation.Cancel();
				}
			}
		});
	}

	// One write of another value inside a frame must not turn the source's later write-backs one rounding step off into external values (AnimationWriteContract.md L2)
	[Fact]
	public async Task TwoWaySourceThatConvertsUnitsWithAVisualStateEnteredInsideAFrameEndsAtTheStatesValue()
	{
		const string stateWithASetter = "CommunityToolkit.Maui.DeviceTests.StateWithASetter";

		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);

		// Eighths round-trip exactly through 2.625 pixels per unit, so the source sends the state's value back unchanged, as it does without the run
		var statesValue = Math.Round(GetValueBeyondTheOriginalValue() * 8) / 8;
		var states = new VisualStateGroup { Name = "CommonStates" };
		states.States.Add(new VisualState { Name = "Normal" });
		var stateWithItsSetter = new VisualState { Name = stateWithASetter };
		stateWithItsSetter.Setters.Add(new Setter { Property = PeakProperty, Value = statesValue });
		states.States.Add(stateWithItsSetter);
		VisualStateManager.GetVisualStateGroups(view).Add(states);
		var source = new PixelsSource { Value = GetOriginalPeakValue() };
		view.SetBinding(PeakProperty, new Binding(nameof(PixelsSource.Value), BindingMode.TwoWay, source: source));
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		var hasEnteredTheState = false;
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == PeakProperty.PropertyName ? (double)view.GetValue(PeakProperty) : lastNotifiedValue;

		await RunLoadedAsync(view, async (handler, _) =>
		{
			await RepeatAttemptsThatMissedTheRunAsync(async () =>
			{
				view.PropertyChanged += EnterTheStateInTheMiddleOfTheRun;

				try
				{
					await CreateAnimation().Animate(view).WaitAsync(waitTimeout);
				}
				finally
				{
					view.PropertyChanged -= EnterTheStateInTheMiddleOfTheRun;
				}

				return hasEnteredTheState;
			}, () => "the run ended without a write in the middle of the run");

			AssertThePeakPropertyIs(view, statesValue, "after a VisualState was entered inside a frame of a run whose TwoWay source stores pixels");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after a VisualState was entered inside a frame of a run whose TwoWay source stores pixels");
			Assert.True(source.Value.Equals((double)view.GetValue(PeakProperty)), $"The source holds {source.Value} ({source.Pixels} pixels), but the view's {PeakProperty.PropertyName} is {view.GetValue(PeakProperty)}.");

			view.Style = new Style(view.GetType()) { Setters = { new Setter { Property = PeakProperty, Value = GetValueBetweenOriginalAndPeak() } } };

			AssertThePeakPropertyIs(view, statesValue, "after a later Style: the VisualState's setter outranks it");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after a later Style");

			void EnterTheStateInTheMiddleOfTheRun(object? sender, PropertyChangedEventArgs e)
			{
				if (!hasEnteredTheState && e.PropertyName == PeakProperty.PropertyName)
				{
					var value = (double)view.GetValue(PeakProperty);

					if (IsMidRun(value) && !IsAtPeak(value))
					{
						hasEnteredTheState = true;
						Assert.True(VisualStateManager.GoToState(view, stateWithASetter), "The view did not enter the VisualState.");
					}
				}
			}
		});
	}

	// Limit L12: a handler's local nested write goes under the active state's setter without a PropertyChanged, so only the platform view can follow the state's value at the end
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task PropertyChangedHandlerThatWritesInsideFramesUnderAnActiveVisualStateEndsAtTheStatesValueWithThePlatformViewInSync(bool doesTheHandlerSetEveryValueAgain)
	{
		const string stateWithASetter = "CommunityToolkit.Maui.DeviceTests.StateWithASetter";

		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var statesValue = GetValueBetweenOriginalAndPeak();
		var states = new VisualStateGroup { Name = "CommonStates" };
		states.States.Add(new VisualState { Name = "Normal" });
		var stateWithItsSetter = new VisualState { Name = stateWithASetter };
		stateWithItsSetter.Setters.Add(new Setter { Property = PeakProperty, Value = statesValue });
		states.States.Add(stateWithItsSetter);
		VisualStateManager.GetVisualStateGroups(view).Add(states);
		Assert.True(VisualStateManager.GoToState(view, stateWithASetter), "The view did not enter the VisualState.");

		var clampDistance = Math.Abs(PeakValue - GetOriginalPeakValue()) / 4;
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		var nestedWrites = 0;
		var lastValueTheHandlerSaw = double.NaN;
		var didTheHandlerWriteForTheLastValueItSaw = false;

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != PeakProperty.PropertyName)
			{
				return;
			}

			var value = (double)view.GetValue(PeakProperty);
			lastNotifiedValue = value;
			lastValueTheHandlerSaw = value;
			double? nestedWrite = doesTheHandlerSetEveryValueAgain ? value
				: Math.Abs(value - statesValue) > clampDistance ? statesValue + (Math.Sign(value - statesValue) * clampDistance)
				: null;
			didTheHandlerWriteForTheLastValueItSaw = nestedWrite is not null;

			if (nestedWrite is double localValue)
			{
				nestedWrites++;
				view.SetValue(PeakProperty, localValue);
			}
		};

		await RunLoadedAsync(view, async (handler, _) =>
		{
			await CreateAnimation().Animate(view).WaitAsync(waitTimeout);

			var description = FormattableString.Invariant($"nested writes {nestedWrites}, last value the handler saw {lastValueTheHandlerSaw} (handler wrote {didTheHandlerWriteForTheLastValueItSaw}), last PropertyChanged {lastNotifiedValue}");
			var lastNotifiedValueAtTheEnd = lastNotifiedValue;
			Assert.True(nestedWrites > 0, "The handler never wrote inside a frame: " + description);
			AssertThePeakPropertyIs(view, statesValue, "after a handler wrote inside the run's frames under an active VisualState: the state keeps its value");
			AssertThePlatformViewFollowsTheViewWithTheLastPropertyChangedInSyncOrAtTheHandlersLastValue(handler, view, statesValue, lastNotifiedValue, lastValueTheHandlerSaw, didTheHandlerWriteForTheLastValueItSaw, "at the end: " + description);

			view.Style = new Style(view.GetType()) { Setters = { new Setter { Property = PeakProperty, Value = GetValueBeyondTheOriginalValue() } } };

			AssertThePeakPropertyIs(view, statesValue, "after a later Style: the VisualState's setter outranks it");
			Assert.True(lastNotifiedValue.Equals(lastNotifiedValueAtTheEnd), $"A later Style below the VisualState raised a PropertyChanged that showed {lastNotifiedValue}: " + description);
			AssertThePlatformViewFollowsTheViewWithTheLastPropertyChangedInSyncOrAtTheHandlersLastValue(handler, view, statesValue, lastNotifiedValue, lastValueTheHandlerSaw, didTheHandlerWriteForTheLastValueItSaw, "after a later Style: " + description);

			Assert.True(VisualStateManager.GoToState(view, "Normal"), "The view did not leave the VisualState.");

			// A value under the state equal to the state's own raises no PropertyChanged when the state is left
			if (!((double)view.GetValue(PeakProperty)).Equals(statesValue))
			{
				AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after the VisualState was left");
			}
		});
	}

	// A binding set inside a frame's PropertyChanged writes its source's value like a source change; .NET MAUI hands that value to the source, which writes it back,
	// and that tells it from the binding's nested write inside the frame (AnimationWriteContract.md, External write)
	[Fact]
	public async Task TwoWayBindingWhoseSourceRoundsEveryValueSetInsideAFrameEndsAtTheSourcesValue()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var stepsPerUnit = PeakProperty == VisualElement.OpacityProperty || PeakProperty == VisualElement.ScaleProperty || PeakProperty == VisualElement.ScaleXProperty ? 100 : 1;
		var source = new RoundingSource(stepsPerUnit);
		var sourcesValue = source.Round(GetValueBeyondTheOriginalValue());
		source.Value = sourcesValue;
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		var hasBound = false;
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == PeakProperty.PropertyName ? (double)view.GetValue(PeakProperty) : lastNotifiedValue;

		await RunLoadedAsync(view, async (handler, _) =>
		{
			await RepeatAttemptsThatMissedTheRunAsync(async () =>
			{
				view.PropertyChanged += BindInTheMiddleOfTheRun;

				try
				{
					await CreateAnimation().Animate(view).WaitAsync(waitTimeout);
				}
				finally
				{
					view.PropertyChanged -= BindInTheMiddleOfTheRun;
				}

				return hasBound;
			}, () => "the run ended without a write in the middle of the run");

			// Its nested writes in the run's later frames decide the end: two in a row make the run write the source's value again, which it keeps; else its last nested write stays (limit L10)
			var expectedEnd = source.HasChangedTwoValuesInARow ? sourcesValue : source.LastChangedValue ?? sourcesValue;
			AssertThePeakPropertyIs(view, expectedEnd, $"after a TwoWay binding whose source rounds every value was set inside a frame's PropertyChanged ({source})");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after a TwoWay binding whose source rounds every value was set inside a frame's PropertyChanged");
			Assert.True(source.Value.Equals((double)view.GetValue(PeakProperty)), $"The source holds {source.Value}, but the view's {PeakProperty.PropertyName} is {view.GetValue(PeakProperty)}.");

			source.Value = source.Round(GetValueBetweenOriginalAndPeak());

			AssertThePeakPropertyIs(view, source.Value, "after a later source change");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after a later source change");
		});

		void BindInTheMiddleOfTheRun(object? sender, PropertyChangedEventArgs e)
		{
			if (!hasBound && e.PropertyName == PeakProperty.PropertyName)
			{
				var value = (double)view.GetValue(PeakProperty);

				if (IsMidRun(value) && !IsAtPeak(value))
				{
					hasBound = true;
					view.SetBinding(PeakProperty, new Binding(nameof(RoundingSource.ViewsValue), BindingMode.TwoWay, source: source));
				}
			}
		}
	}

	// The next changed value gets no nested write, so the nested write after the app's write was a one-time write, which the run ends at (AnimationWriteContract.md L2)
	[Fact]
	public async Task AppWriteThenTheSameValueWrittenOnceInsideTheNextChangeEndsAtThatValue()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var appsValue = GetValueBetweenOriginalAndPeak();
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		var hasTheAppWritten = false;
		var nestedValue = double.NaN;
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == PeakProperty.PropertyName ? (double)view.GetValue(PeakProperty) : lastNotifiedValue;

		await RunLoadedAsync(view, async (handler, _) =>
		{
			view.PropertyChanged += SetTheSameValueOnceInsideTheNextChange;

			try
			{
				var runTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), () =>
				{
					view.SetValue(PeakProperty, appsValue);
					hasTheAppWritten = true;
				});

				await runTask.WaitAsync(waitTimeout);
			}
			finally
			{
				view.PropertyChanged -= SetTheSameValueOnceInsideTheNextChange;
			}

			Assert.False(double.IsNaN(nestedValue), "No change came after the app's write.");
			AssertThePeakPropertyIs(view, nestedValue, "after a one-time equal write inside the change after the app's write");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after a one-time equal write inside the change after the app's write");

			view.Style = new Style(view.GetType()) { Setters = { new Setter { Property = PeakProperty, Value = GetValueBeyondTheOriginalValue() } } };

			AssertThePeakPropertyIs(view, nestedValue, "after a later Style: the nested write's local value outranks it");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after a later Style");
		});

		void SetTheSameValueOnceInsideTheNextChange(object? sender, PropertyChangedEventArgs e)
		{
			if (hasTheAppWritten && double.IsNaN(nestedValue) && e.PropertyName == PeakProperty.PropertyName && (double)view.GetValue(PeakProperty) != appsValue)
			{
				nestedValue = (double)view.GetValue(PeakProperty);
				view.SetValue(PeakProperty, nestedValue);
			}
		}
	}

	// .NET MAUI writes the frame the source holds again, which counts as setting the value the view shows (AnimationWriteContract.md L9)
	[Fact]
	public async Task TwoWaySourceThatRaisesPropertyChangedForEveryPropertyMidRunEndsAtTheValueTheViewShowed()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var source = new ValueSource { Value = GetOriginalPeakValue() };
		view.SetBinding(PeakProperty, new Binding(nameof(ValueSource.Value), BindingMode.TwoWay, source: source));
		var originalValue = GetOriginalPeakValue();
		var largestDistanceOfTheKeyframes = Math.Abs(PeakValue - originalValue);
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		var notifiedValues = new List<double>();
		var valueWrittenAgain = double.NaN;
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == PeakProperty.PropertyName)
			{
				lastNotifiedValue = (double)view.GetValue(PeakProperty);
				notifiedValues.Add(lastNotifiedValue);
			}
		};

		await RunLoadedAsync(view, async (handler, _) =>
		{
			var runTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), () =>
			{
				valueWrittenAgain = (double)view.GetValue(PeakProperty);
				source.RaisePropertyChangedForEveryProperty();
			});

			await runTask.WaitAsync(waitTimeout);

			AssertThePeakPropertyIs(view, valueWrittenAgain, "after the TwoWay source raised PropertyChanged for every property during the run");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after the TwoWay source raised PropertyChanged for every property during the run");
			AssertTheTwoWaySourceHoldsTheViewsValue(view, source, "after the TwoWay source raised PropertyChanged for every property during the run");

			if (PeakProperty == VisualElement.TranslationXProperty || PeakProperty == VisualElement.TranslationYProperty)
			{
				var indexOutOfRange = notifiedValues.FindIndex(notified => Math.Abs(notified - originalValue) > largestDistanceOfTheKeyframes + peakTolerance);
				Assert.True(indexOutOfRange < 0, $"The view showed {(indexOutOfRange < 0 ? 0 : notifiedValues[indexOutOfRange])}, farther than {largestDistanceOfTheKeyframes} from its original {originalValue}: the translation added its offsets to the frame written again. Values: {string.Join(", ", notifiedValues)}");
			}
		});
	}

	// A VisualState setter outranks the binding but not the run's frames, and leaving the state clears the setter's value with whatever the run left above it
	[Fact]
	public async Task VisualStateEnteredWhileRunningThenLeftShowsTheBindingsValue()
	{
		const string stateWithASetter = "CommunityToolkit.Maui.DeviceTests.StateWithASetter";
		const string stateWithoutSetters = "CommunityToolkit.Maui.DeviceTests.StateWithoutSetters";

		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var source = BindOneWayAndGetSource(view);
		var stateValue = GetValueBeyondTheOriginalValue();
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == PeakProperty.PropertyName ? (double)view.GetValue(PeakProperty) : lastNotifiedValue;

		// .NET MAUI itself goes to Normal, PointerOver, Focused and the like, which these names never match, so only the test changes the state
		VisualStateManager.SetVisualStateGroups(view,
		[
			new VisualStateGroup
			{
				Name = "CommunityToolkit.Maui.DeviceTests.AnimationStates",
				States =
				{
					new VisualState { Name = stateWithoutSetters },
					new VisualState { Name = stateWithASetter, Setters = { new Setter { Property = PeakProperty, Value = stateValue } } }
				}
			}
		]);

		await RunLoadedAsync(view, async (handler, _) =>
		{
			var runTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), () => Assert.True(VisualStateManager.GoToState(view, stateWithASetter), "The view did not enter the VisualState."));

			await runTask.WaitAsync(waitTimeout);
			AssertThePeakPropertyIs(view, stateValue, "after a VisualState was entered during the run");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after a VisualState was entered during the run");

			Assert.True(VisualStateManager.GoToState(view, stateWithoutSetters), "The view did not leave the VisualState.");

			AssertThePeakPropertyIs(view, source.Value, "after the VisualState entered during the run was left");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after the VisualState entered during the run was left");

			source.Value = GetValueBetweenOriginalAndPeak();

			AssertThePeakPropertyIs(view, source.Value, "after the VisualState was left and the binding's source changed");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after the VisualState was left and the binding's source changed");
		});
	}

	// A clear shows the value underneath without writing it to a TwoWay binding's source, so only the run's end can bring the source there.
	// Cancelled in the same turn, the run ends with no frame after the clear
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AnimateWithAClearValueWhileRunningKeepsATwoWayBindingsSourceAndThePlatformViewInSync(bool shouldCancelTheTokenRightAfterTheClear)
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var source = BindAndGetSource(view, BindingMode.TwoWay);
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == PeakProperty.PropertyName ? (double)view.GetValue(PeakProperty) : lastNotifiedValue;

		await RunLoadedAsync(view, async (handler, _) =>
		{
			using var cancellation = new CancellationTokenSource();
			var animation = CreateAnimation();
			if (shouldCancelTheTokenRightAfterTheClear)
			{
				animation.Length = lengthOfARunCancelledMidRun;
			}

			var valueTheClearShowed = double.NaN;

			var runTask = await StartAndActMidRunAsync(view, () => animation.Animate(view, cancellation.Token), () =>
			{
				view.ClearValue(PeakProperty);
				valueTheClearShowed = (double)view.GetValue(PeakProperty);

				if (shouldCancelTheTokenRightAfterTheClear)
				{
					Assert.Null(Record.Exception(cancellation.Cancel));
				}
			});

			var runException = await Record.ExceptionAsync(() => runTask.WaitAsync(waitTimeout));
			var moment = shouldCancelTheTokenRightAfterTheClear ? "after a clear mid-run and a cancellation in the same turn" : "after a clear mid-run and the rest of the run";

			if (shouldCancelTheTokenRightAfterTheClear)
			{
				Assert.IsType<OperationCanceledException>(runException, exactMatch: false);
				Assert.True(runTask.IsCanceled, $"The run ended {runTask.Status}, expected Canceled.");
			}
			else
			{
				Assert.True(runException is null, $"The run ended with {runException}, expected it to complete.");
			}

			AssertThePeakPropertyIs(view, valueTheClearShowed, moment);
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, moment);
			AssertTheTwoWaySourceHoldsTheViewsValue(view, source, moment);

			await WaitForTickerFramesAsync(view);
			AssertThePeakPropertyIs(view, valueTheClearShowed, $"a few frames {moment}");
			AssertTheTwoWaySourceHoldsTheViewsValue(view, source, $"a few frames {moment}");
		});
	}

	// The run ends after .NET MAUI's AbortAnimation returned: inside it, MAUI's abort loop, which aborts the handle for as long as it exists, would end the new run at once
	[Fact]
	public async Task RunStartedFromTheEndWritesPropertyChangedOfACancelledRunPlaysToItsEnd()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			using var cancellation = new CancellationTokenSource();
			var animation = CreateAnimation();
			animation.Length = lengthOfARunCancelledMidRun;
			var isWaitingForTheEndWrite = false;
			Task? runStartedFromTheEndWriteTask = null;
			Task? peakOfTheRunStartedFromTheEndWriteTask = null;
			view.PropertyChanged += StartARunOnTheEndWrite;

			try
			{
				// On the UI thread, as from a button's Clicked handler: the cancelled run can end inside Cancel
				var cancelledRunTask = await StartAndActMidRunAsync(view, () => animation.Animate(view, cancellation.Token), () =>
				{
					isWaitingForTheEndWrite = true;
					Assert.Null(Record.Exception(cancellation.Cancel));
				});

				await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelledRunTask.WaitAsync(waitTimeout));
				Assert.True(cancelledRunTask.IsCanceled, $"The cancelled run ended {cancelledRunTask.Status}, expected Canceled.");
			}
			finally
			{
				view.PropertyChanged -= StartARunOnTheEndWrite;
			}

			Assert.True(runStartedFromTheEndWriteTask is not null, $"The cancelled run's end raised no {PeakProperty.PropertyName} PropertyChanged.");
			await runStartedFromTheEndWriteTask.WaitAsync(waitTimeout);
			Assert.True(runStartedFromTheEndWriteTask.IsCompletedSuccessfully, $"The run started from the end write ended {runStartedFromTheEndWriteTask.Status}, expected it to complete.");

			// The wait task completes through a continuation, so it can trail the end of the run by a moment
			Assert.NotNull(peakOfTheRunStartedFromTheEndWriteTask);
			var peakError = await Record.ExceptionAsync(() => peakOfTheRunStartedFromTheEndWriteTask);
			Assert.True(peakError is null, "The run started from the cancelled run's end write did not reach its peak: it was ended before it played.");
			await AssertStaysAtOriginalValuesAsync(handler, view, OriginalValues, nativeStateAtRest, "after the run started from the cancelled run's end write ended");

			// No frame of the cancelled run follows the cancellation, so the first change is its end write
			void StartARunOnTheEndWrite(object? sender, PropertyChangedEventArgs e)
			{
				if (isWaitingForTheEndWrite && e.PropertyName == PeakProperty.PropertyName)
				{
					isWaitingForTheEndWrite = false;
					peakOfTheRunStartedFromTheEndWriteTask = WaitForPeakAsync(view);
					runStartedFromTheEndWriteTask = CreateAnimation().Animate(view);
				}
			}
		});
	}

	// AnimationBehavior stops the run inside its aborts and returns the view once they returned, so .NET MAUI's abort loop cannot end a run that this return starts (AnimationWriteContract.md P0-d, L3)
	[Fact]
	public async Task RunStartedFromTheEndWriteOfARunThatAnAnimationBehaviorStoppedPlaysToItsEnd()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var behaviorsAnimation = new ObservedAnimation(OriginalValues.Any(original => original.Property == VisualElement.OpacityProperty) ? new FlipVerticalAnimation { Length = runLength } : new FadeAnimation { Length = runLength });
		var behavior = new AnimationBehavior { AnimationType = behaviorsAnimation };
		view.Behaviors.Add(behavior);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var isWaitingForTheEndWrite = false;
			Task? runStartedFromTheEndWriteTask = null;
			Task? peakOfTheRunStartedFromTheEndWriteTask = null;
			view.PropertyChanged += StartARunOnTheEndWrite;

			try
			{
				var stoppedRunTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), () =>
				{
					isWaitingForTheEndWrite = true;
					behaviorsAnimation.Trigger(behavior, CancellationToken.None);
				});

				await stoppedRunTask.WaitAsync(waitTimeout);
			}
			finally
			{
				view.PropertyChanged -= StartARunOnTheEndWrite;
			}

			Assert.True(runStartedFromTheEndWriteTask is not null, $"The stopped run's end raised no {PeakProperty.PropertyName} PropertyChanged.");
			await runStartedFromTheEndWriteTask.WaitAsync(waitTimeout);
			Assert.True(runStartedFromTheEndWriteTask.IsCompletedSuccessfully, $"The run started from the end write ended {runStartedFromTheEndWriteTask.Status}, expected it to complete.");

			// The wait task completes through a continuation, so it can trail the end of the run by a moment
			Assert.NotNull(peakOfTheRunStartedFromTheEndWriteTask);
			var peakError = await Record.ExceptionAsync(() => peakOfTheRunStartedFromTheEndWriteTask);
			Assert.True(peakError is null, "The run started from the stopped run's end write did not reach its peak: it was ended before it played.");
			await behaviorsAnimation.WaitForEndedAnimationsAsync(1);
			await AssertStaysAtOriginalValuesAsync(handler, view, OriginalValues, nativeStateAtRest, "after the run started from the stopped run's end write and the behavior's animation ended");

			// No frame of the stopped run follows the trigger, so the first change is its end write
			void StartARunOnTheEndWrite(object? sender, PropertyChangedEventArgs e)
			{
				if (isWaitingForTheEndWrite && e.PropertyName == PeakProperty.PropertyName)
				{
					isWaitingForTheEndWrite = false;
					peakOfTheRunStartedFromTheEndWriteTask = WaitForPeakAsync(view);
					runStartedFromTheEndWriteTask = CreateAnimation().Animate(view);
				}
			}
		});
	}

	// .NET MAUI's own animations play a null Easing linearly, which XAML's {x:Null} or a binding to a view model's Easing that is still null sets
	[Fact]
	public async Task AnimateWithANullEasingPlaysAndReturnsTheViewToItsOriginalValues()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var animation = CreateAnimation();
			animation.SetValue(BaseAnimation.EasingProperty, null);
			var peakTask = WaitForPeakAsync(view);

			await animation.Animate(view).WaitAsync(waitTimeout);

			// The wait task completes through a continuation, so it can trail the end of the run by a moment
			var peakError = await Record.ExceptionAsync(() => peakTask);
			Assert.True(peakError is null, "The run with a null Easing did not reach its peak.");
			await AssertStaysAtOriginalValuesAsync(handler, view, OriginalValues, nativeStateAtRest, "after a run with a null Easing");
		});
	}

	// The Easing runs inside the frame, as a PropertyChanged handler does, so its exception faults the run instead of reaching the platform's animation ticker (AnimationWriteContract.md P0-d)
	[Fact]
	public async Task AnimateWithAnEasingThatThrowsFaultsTheTaskAndReturnsTheViewToItsOriginalValues()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var easingsException = new InvalidOperationException("Thrown by the animation's Easing.");

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var animation = CreateAnimation();
			animation.Easing = new Easing(progress => progress >= 0.5 ? throw easingsException : progress);

			var runException = await Record.ExceptionAsync(() => animation.Animate(view).WaitAsync(waitTimeout));

			Assert.Same(easingsException, runException);
			await AssertStaysAtOriginalValuesAsync(handler, view, OriginalValues, nativeStateAtRest, "after a run whose Easing threw");
		});
	}

	// Leaving a VisualState is never queued: inside a frame's PropertyChanged it removes the frame at once, and when the value underneath is the frame's value no
	// PropertyChanged tells of it. The handler subscribes before Animate, as XAML and constructors do, so it runs before the Toolkit's (AnimationWriteContract.md, External write)
	[Fact]
	public async Task VisualStateLeftInsideTheFrameThatShowsTheValueUnderneathEndsAtThatValue()
	{
		const string stateWithASetter = "CommunityToolkit.Maui.DeviceTests.StateWithASetter";
		const string stateWithoutSetters = "CommunityToolkit.Maui.DeviceTests.StateWithoutSetters";

		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var originalValue = GetOriginalPeakValue();
		var lastNotifiedValue = originalValue;
		var hasEnteredTheState = false;
		var valueWhenTheStateWasLeft = double.NaN;
		var didTheViewLeaveTheState = false;

		// .NET MAUI itself goes to Normal, PointerOver, Focused and the like, which these names never match, so only the test changes the state
		VisualStateManager.SetVisualStateGroups(view,
		[
			new VisualStateGroup
			{
				Name = "CommunityToolkit.Maui.DeviceTests.AnimationStates",
				States =
				{
					new VisualState { Name = stateWithoutSetters },
					new VisualState { Name = stateWithASetter, Setters = { new Setter { Property = PeakProperty, Value = GetValueBeyondTheOriginalValue() } } }
				}
			}
		]);
		view.PropertyChanged += LeaveTheStateInsideTheFrameThatShowsTheValueUnderneath;
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == PeakProperty.PropertyName ? (double)view.GetValue(PeakProperty) : lastNotifiedValue;

		await RunLoadedAsync(view, async (handler, _) =>
		{
			var runTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), () =>
			{
				Assert.True(VisualStateManager.GoToState(view, stateWithASetter), "The view did not enter the VisualState.");
				hasEnteredTheState = true;
			});

			await runTask.WaitAsync(waitTimeout);

			Assert.False(double.IsNaN(valueWhenTheStateWasLeft), "No frame of the run came after the VisualState was entered.");
			Assert.True(didTheViewLeaveTheState, "The view did not leave the VisualState.");
			var moment = FormattableString.Invariant($"after the VisualState was left inside the PropertyChanged of a frame that showed {valueWhenTheStateWasLeft}");
			AssertThePeakPropertyIs(view, originalValue, moment);
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, moment);

			view.Style = new Style(view.GetType()) { Setters = { new Setter { Property = PeakProperty, Value = GetValueBetweenOriginalAndPeak() } } };

			AssertThePeakPropertyIs(view, originalValue, "after a later Style: the original local value outranks it");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after a later Style");
		});

		void LeaveTheStateInsideTheFrameThatShowsTheValueUnderneath(object? sender, PropertyChangedEventArgs e)
		{
			if (!hasEnteredTheState || !double.IsNaN(valueWhenTheStateWasLeft) || e.PropertyName != PeakProperty.PropertyName)
			{
				return;
			}

			var value = (double)view.GetValue(PeakProperty);

			if (value == originalValue || !DoesALaterFrameShowTheOriginalValueAfterAnExternalWrite)
			{
				valueWhenTheStateWasLeft = value;
				didTheViewLeaveTheState = VisualStateManager.GoToState(view, stateWithoutSetters);
			}
		}
	}

	// A TwoWay binding that wrote the frames back stops at the switch, so a one-time equal write inside the next change is the handler's, which the run ends at (AnimationWriteContract.md L2)
	[Fact]
	public async Task TwoWayBindingSwitchedToAPlainItemMidRunThenTheSameValueWrittenOnceInsideTheNextChangeEndsAtThatValue()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var plainItemsValue = GetValueBetweenOriginalAndPeak();
		var plainItem = new PlainItem { Value = plainItemsValue };
		view.ClearValue(PeakProperty);
		view.SetBinding(PeakProperty, new Binding(nameof(ValueSource.Value), BindingMode.TwoWay));
		view.BindingContext = new ValueSource { Value = GetOriginalPeakValue() };
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		var hasSwitched = false;
		var nestedValue = double.NaN;
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == PeakProperty.PropertyName ? (double)view.GetValue(PeakProperty) : lastNotifiedValue;

		await RunLoadedAsync(view, async (handler, _) =>
		{
			view.PropertyChanged += SetTheSameValueOnceInsideTheNextChange;

			try
			{
				var runTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), () =>
				{
					view.BindingContext = plainItem;
					hasSwitched = true;
				});

				await runTask.WaitAsync(waitTimeout);
			}
			finally
			{
				view.PropertyChanged -= SetTheSameValueOnceInsideTheNextChange;
			}

			Assert.False(double.IsNaN(nestedValue), "No change came after the BindingContext was switched.");
			AssertThePeakPropertyIs(view, nestedValue, "after a one-time equal write inside the change after the BindingContext was switched to an item that raises no PropertyChanged");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after a one-time equal write inside the change after the BindingContext was switched");

			view.Style = new Style(view.GetType()) { Setters = { new Setter { Property = PeakProperty, Value = GetValueBeyondTheOriginalValue() } } };

			AssertThePeakPropertyIs(view, nestedValue, "after a later Style: the nested write's local value outranks it");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after a later Style");
		});

		void SetTheSameValueOnceInsideTheNextChange(object? sender, PropertyChangedEventArgs e)
		{
			if (hasSwitched && double.IsNaN(nestedValue) && e.PropertyName == PeakProperty.PropertyName && (double)view.GetValue(PeakProperty) != plainItemsValue)
			{
				nestedValue = (double)view.GetValue(PeakProperty);
				view.SetValue(PeakProperty, nestedValue);
			}
		}
	}

	// Android's ticker fires inside Start, right after .NET MAUI's AnimationManager read the clock, where .NET MAUI reports the progress of a 0 ms animation as 0 / 0 = NaN,
	// and the run skips that frame (AnimationWriteContract.md P0-e). The ticker fires inside Start only when nothing else animates
	[Theory]
	[InlineData(0u)]
	[InlineData(1u)]
	public async Task RunWithALengthOfZeroOrOneStartedOnAnIdleTickerEndsAtTheOriginalValuesAndNeverShowsANonFiniteValue(uint length)
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var nonFiniteValues = new ConcurrentQueue<string>();
		view.PropertyChanged += (_, e) =>
		{
			if (OriginalValues.FirstOrDefault(original => original.Property.PropertyName == e.PropertyName).Property is BindableProperty property && !double.IsFinite((double)view.GetValue(property)))
			{
				nonFiniteValues.Enqueue(FormattableString.Invariant($"{property.PropertyName}={(double)view.GetValue(property)}"));
			}
		};

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			if (handler.MauiContext?.Services.GetService(typeof(Microsoft.Maui.Animations.IAnimationManager)) is Microsoft.Maui.Animations.IAnimationManager animationManager)
			{
				await AssertionExtensions.AssertEventually(() => !animationManager.Ticker.IsRunning, (int)waitTimeout.TotalMilliseconds, 20, "The ticker never stopped before the run.");
			}

			var animation = CreateAnimation();
			animation.Length = length;
			await animation.Animate(view).WaitAsync(waitTimeout);

			var moment = $"after a run with a Length of {length} (non-finite PropertyChanged values: [{string.Join(", ", nonFiniteValues)}])";
			await AssertStaysAtOriginalValuesAsync(handler, view, OriginalValues, nativeStateAtRest, moment);
			Assert.True(nonFiniteValues.IsEmpty, moment);
		});
	}

	// Once the source changed two values in a row, the run's end write of the original value leaves nothing above the local value for a later Style to uncover.
	// The cancel waits for those two nested writes: a run cancelled after one ends at it (limit L10)
	[Fact]
	public async Task TwoWayBindingWhoseSourceRoundsEveryValueCancelledMidRunEndsAtTheOriginalValueInSync()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var originalValue = GetOriginalPeakValue();
		var converter = new RoundingConverterThatLogsItsValues(PeakProperty);
		var source = new ValueSource { Value = originalValue };
		view.SetBinding(PeakProperty, new Binding(nameof(ValueSource.Value), BindingMode.TwoWay, converter, source: source));

		// Set after the binding, so it stays a local value under the binding's nested writes
		view.SetValue(PeakProperty, originalValue);
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == PeakProperty.PropertyName ? (double)view.GetValue(PeakProperty) : lastNotifiedValue;

		await RunLoadedAsync(view, async (handler, _) =>
		{
			using var cancellation = new CancellationTokenSource();
			var runTask = await StartAndActMidRunAsync(view, PeakProperty, values => IsMidRun(values[^1]) && !IsAtPeak(values[^1]) && converter.HasChangedTwoValuesInARow, () =>
			{
				// A missed run whose source changed only one value ends at that value (limit L10), so each attempt starts from the original value again
				source.Value = originalValue;
				view.SetValue(PeakProperty, originalValue);
				converter.ForgetTheNestedWrites();
				return CreateAnimation().Animate(view, cancellation.Token);
			}, cancellation.Cancel);
			var runException = await Record.ExceptionAsync(() => runTask.WaitAsync(waitTimeout));
			var moment = $"after a run under a source that rounds every value, whose token was cancelled mid-run once the source changed two values in a row (the source's nested writes: {converter.DescribeTheNestedWrites()})";

			Assert.IsType<OperationCanceledException>(runException, exactMatch: false);
			AssertThePeakPropertyIs(view, originalValue, moment);
			AssertTheTwoWaySourceHoldsTheViewsValue(view, source, moment);
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, moment);

			view.Style = new Style(view.GetType()) { Setters = { new Setter { Property = PeakProperty, Value = GetValueBeyondTheOriginalValue() } } };

			AssertThePeakPropertyIs(view, originalValue, "after a later Style: the local value under the binding outranks it");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after a later Style");
		});
	}

	// A source that rounds every value and posts its PropertyChanged, as a view model that raises it through Dispatcher.Dispatch does, makes .NET MAUI write each frame
	// back rounded between frames: the run ends at the frame written again, and a translation must not add its offsets to it (AnimationWriteContract.md L9, Translation frames)
	[Fact]
	public async Task TwoWaySourceThatRoundsEveryValueAndPostsItsPropertyChangedKeepsTheViewInSyncAndATranslationWithinItsOffsets()
	{
		// A source that stores whole units writes a translation's frame back at most half a unit off
		const double halfAUnit = 0.5;

		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var originalValue = GetOriginalPeakValue();
		var source = await BindToASourceThatPostsItsPropertyChangedAsync(view, () => new RoundingSourceThatPostsItsPropertyChanged(PeakProperty, view.Dispatcher) { Value = originalValue }, nameof(RoundingSourceThatPostsItsPropertyChanged.Value));
		var largestDistanceOfTheKeyframes = Math.Abs(PeakValue - originalValue);
		var notifiedValues = new List<double>();
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == PeakProperty.PropertyName)
			{
				lastNotifiedValue = (double)view.GetValue(PeakProperty);
				notifiedValues.Add(lastNotifiedValue);
			}
		};

		await RunLoadedAsync(view, async (handler, _) =>
		{
			await CreateAnimation().Animate(view).WaitAsync(waitTimeout);

			// The source's PropertyChanged for the run's last writes lands after the run ended
			await WaitForTickerFramesAsync(view);

			var moment = $"after a run under a source that rounds every value and posts its PropertyChanged (values {string.Join(", ", notifiedValues.Select(FormatNativeValue))})";
			Assert.True(source.Value.Equals((double)view.GetValue(PeakProperty)), $"The TwoWay binding's source holds {source.Value}, but the view's {PeakProperty.PropertyName} is {view.GetValue(PeakProperty)} ({moment}).");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, moment);

			if (PeakProperty == VisualElement.TranslationXProperty || PeakProperty == VisualElement.TranslationYProperty)
			{
				var indexOutOfRange = notifiedValues.FindIndex(notified => Math.Abs(notified - originalValue) > largestDistanceOfTheKeyframes + halfAUnit + peakTolerance);
				Assert.True(indexOutOfRange < 0, $"The view showed {(indexOutOfRange < 0 ? 0 : notifiedValues[indexOutOfRange])}, farther than {largestDistanceOfTheKeyframes + halfAUnit} from its original {originalValue}: the translation added its offsets to its own frames written again ({moment}).");
			}
		});
	}

	// A source that drops the fraction, as a ConvertBack that casts to an int does, writes a frame back less than a unit off, and a translation must not add its offsets to that either
	// (AnimationWriteContract.md L9, Translation frames)
	[Fact]
	public async Task TwoWaySourceThatTruncatesEveryValueAndPostsItsPropertyChangedKeepsTheViewInSyncAndATranslationWithinItsOffsets()
	{
		const double wholeUnit = 1;

		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var originalValue = GetOriginalPeakValue();
		var source = await BindToASourceThatPostsItsPropertyChangedAsync(view, () => new TruncatingSourceThatPostsItsPropertyChanged(PeakProperty, view.Dispatcher) { Value = originalValue }, nameof(TruncatingSourceThatPostsItsPropertyChanged.Value));
		var largestDistanceOfTheKeyframes = Math.Abs(PeakValue - originalValue);
		var notifiedValues = new List<double>();
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == PeakProperty.PropertyName)
			{
				lastNotifiedValue = (double)view.GetValue(PeakProperty);
				notifiedValues.Add(lastNotifiedValue);
			}
		};

		await RunLoadedAsync(view, async (handler, _) =>
		{
			await CreateAnimation().Animate(view).WaitAsync(waitTimeout);

			// The source's PropertyChanged for the run's last writes lands after the run ended
			await WaitForTickerFramesAsync(view);

			var moment = $"after a run under a source that truncates every value and posts its PropertyChanged (values {string.Join(", ", notifiedValues.Select(FormatNativeValue))})";
			Assert.True(source.Value.Equals((double)view.GetValue(PeakProperty)), $"The TwoWay binding's source holds {source.Value}, but the view's {PeakProperty.PropertyName} is {view.GetValue(PeakProperty)} ({moment}).");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, moment);

			if (PeakProperty == VisualElement.TranslationXProperty || PeakProperty == VisualElement.TranslationYProperty)
			{
				var indexOutOfRange = notifiedValues.FindIndex(notified => Math.Abs(notified - originalValue) > largestDistanceOfTheKeyframes + wholeUnit + peakTolerance);
				Assert.True(indexOutOfRange < 0, $"The view showed {(indexOutOfRange < 0 ? 0 : notifiedValues[indexOutOfRange])}, farther than {largestDistanceOfTheKeyframes + wholeUnit} from its original {originalValue}: the translation added its offsets to its own frames written again ({moment}).");
			}
		});
	}

	// The test's thread is not the UI thread, and a source that posts its PropertyChanged makes the binding write the view on the UI thread: a binding set up on the test's thread
	// wrote the view's property from both threads at once, which corrupts .NET MAUI's SetterSpecificityList of that property, and a later write of the run threw
	// IndexOutOfRangeException. Catches: BindToASourceThatPostsItsPropertyChangedAsync setting the binding up off the UI thread, or returning before the posted PropertyChanged ran.
	[Fact]
	public async Task BindingToASourceThatPostsItsPropertyChangedWritesTheViewOnlyOnTheUiThread()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var isEachWriteOnTheUiThread = new ConcurrentQueue<bool>();
		view.PropertyChanging += (_, e) =>
		{
			if (e.PropertyName == PeakProperty.PropertyName)
			{
				isEachWriteOnTheUiThread.Enqueue(Microsoft.Maui.ApplicationModel.MainThread.IsMainThread);
			}
		};

		// The posted PropertyChanged holds the UI thread until a timer lets it go, well after the binding is set up: a helper that returned without
		// waiting for it would return while it still runs, and the counts below would differ. The gate is not disposed: after such a failure the
		// notification still waits on it.
		var propertyChangedGate = new ManualResetEventSlim();
		var source = await BindToASourceThatPostsItsPropertyChangedAsync(view, () =>
		{
			var createdSource = new RoundingSourceThatPostsItsPropertyChanged(PeakProperty, view.Dispatcher);
			createdSource.PropertyChanged += (_, _) => propertyChangedGate.Wait(TimeSpan.FromSeconds(5));

			// Another value than the view's, so that the binding writes the view when it is set up
			createdSource.Value = PeakValue;
			_ = Task.Delay(200).ContinueWith(_ => propertyChangedGate.Set(), TaskScheduler.Default);
			return createdSource;
		}, nameof(RoundingSourceThatPostsItsPropertyChanged.Value));

		Assert.Equal(source.PostedPropertyChangedCount, source.FinishedPropertyChangedCount);
		Assert.False(isEachWriteOnTheUiThread.IsEmpty, "The binding never wrote the view.");
		Assert.True(isEachWriteOnTheUiThread.All(static isOnTheUiThread => isOnTheUiThread), $"The view's {PeakProperty.PropertyName} was written off the UI thread ({string.Join(", ", isEachWriteOnTheUiThread)}).");
		Assert.True(source.PostedPropertyChangedCount > 0, "The source never posted its PropertyChanged.");
		Assert.True(source.Value.Equals((double)view.GetValue(PeakProperty)), $"The source holds {source.Value}, but the view's {PeakProperty.PropertyName} is {view.GetValue(PeakProperty)}.");
	}

	// A handler's local nested write inside a frame already holds the run's offset, and so does the source's posted write-back of that value between frames
	// (AnimationWriteContract.md, Translation frames)
	[Fact]
	public async Task HandlerThatRoundsEveryChangeToAGridUnderASourceThatRoundsEveryValueAndPostsKeepsTheViewInSyncAndATranslationWithinItsOffsets()
	{
		// A source that rounds whole units moves a rounded frame at most half a unit
		const double halfAUnit = 0.5;

		SetupBuilder();

		// The source keeps every value on this grid, so the handler and the source never change each other's values between frames
		var gridStep = PeakProperty == VisualElement.OpacityProperty || PeakProperty == VisualElement.ScaleProperty || PeakProperty == VisualElement.ScaleXProperty || PeakProperty == VisualElement.ScaleYProperty ? 0.25 : 0.5;
		var view = CreateAnimatedView(OriginalValues);
		var originalValue = GetOriginalPeakValue();
		var source = await BindToASourceThatPostsItsPropertyChangedAsync(view, () => new RoundingSourceThatPostsItsPropertyChanged(PeakProperty, view.Dispatcher) { Value = originalValue }, nameof(RoundingSourceThatPostsItsPropertyChanged.Value));
		var largestDistanceOfTheKeyframes = Math.Abs(PeakValue - originalValue);
		var notifiedValues = new List<double>();
		var nestedWrites = new List<double>();
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != PeakProperty.PropertyName)
			{
				return;
			}

			var value = (double)view.GetValue(PeakProperty);
			notifiedValues.Add(value);
			lastNotifiedValue = value;
			var valueOnTheGrid = Math.Round(value / gridStep) * gridStep;

			if (valueOnTheGrid != value)
			{
				nestedWrites.Add(valueOnTheGrid);
				view.SetValue(PeakProperty, valueOnTheGrid);
			}
		};

		await RunLoadedAsync(view, async (handler, _) =>
		{
			await CreateAnimation().Animate(view).WaitAsync(waitTimeout);

			// The source's PropertyChanged for the run's last writes lands after the run ended
			await WaitForTickerFramesAsync(view);

			var moment = $"after a run whose frames a handler rounded to a grid under a source that rounds every value and posts its PropertyChanged (nested writes {string.Join(", ", nestedWrites.Select(FormatNativeValue))}; values {string.Join(", ", notifiedValues.Select(FormatNativeValue))})";
			Assert.True(nestedWrites.Count > 0, $"The handler never rounded a frame ({moment}).");
			Assert.True(source.Value.Equals((double)view.GetValue(PeakProperty)), $"The TwoWay binding's source holds {source.Value}, but the view's {PeakProperty.PropertyName} is {view.GetValue(PeakProperty)} ({moment}).");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, moment);

			if (PeakProperty == VisualElement.TranslationXProperty || PeakProperty == VisualElement.TranslationYProperty)
			{
				var allowedDistance = largestDistanceOfTheKeyframes + gridStep + halfAUnit;
				var indexOutOfRange = notifiedValues.FindIndex(notified => Math.Abs(notified - originalValue) > allowedDistance + peakTolerance);
				Assert.True(indexOutOfRange < 0, $"The view showed {(indexOutOfRange < 0 ? 0 : notifiedValues[indexOutOfRange])}, farther than {allowedDistance} from its original {originalValue}: the translation added its offsets to the source's write-back of the handler's nested write ({moment}).");
			}
		});
	}

	// The source writes back two changes in a row between the two it skips, so those write-backs are the run's own and the run ends at the app's value (AnimationWriteContract.md L2)
	[Fact]
	public async Task TwoWaySourceThatSkipsTheFirstAndFourthChangeAfterAnAppWriteEndsAtTheAppsValue()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var appsValue = GetValueBetweenOriginalAndPeak();
		var source = new SourceThatSkipsTheFirstAndFourthChange { Value = (double)view.GetValue(PeakProperty) };
		view.SetBinding(PeakProperty, new Binding(nameof(SourceThatSkipsTheFirstAndFourthChange.Value), BindingMode.TwoWay, source: source));
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		var notifiedValues = new List<double>();
		var notifiedValuesBeforeTheAppWrote = -1;
		var valueShownWhenTheAppWrote = double.NaN;
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == PeakProperty.PropertyName)
			{
				lastNotifiedValue = (double)view.GetValue(PeakProperty);
				notifiedValues.Add(lastNotifiedValue);
			}
		};

		string Describe(string moment) => FormattableString.Invariant($"{moment}; the app wrote {appsValue} after {notifiedValuesBeforeTheAppWrote} PropertyChanged, when the view showed {valueShownWhenTheAppWrote}; every PropertyChanged value: {string.Join(", ", notifiedValues.Select(FormatNativeValue))}; the source held {source.Value}, skipped {string.Join(", ", source.SkippedValues.Select(FormatNativeValue))} and raised {string.Join(", ", source.RaisedValues.Select(FormatNativeValue))}");

		await RunLoadedAsync(view, async (handler, _) =>
		{
			var runTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), () =>
			{
				notifiedValuesBeforeTheAppWrote = notifiedValues.Count;
				valueShownWhenTheAppWrote = (double)view.GetValue(PeakProperty);
				// A write of the value the view already shows is no change, so the source's skip counter would shift by one
				while (valueShownWhenTheAppWrote.Equals(appsValue))
				{
					appsValue += (GetOriginalPeakValue() - appsValue) / 16;
				}

				source.StartSkipping();
				view.SetValue(PeakProperty, appsValue);
			});

			await runTask.WaitAsync(waitTimeout);

			Assert.True(source.SkippedValues.Count > 0, Describe("The source skipped no change after the app's write"));
			AssertThePeakPropertyIs(view, appsValue, Describe("after a run in which the app wrote and the source skipped the first and fourth change after it"));
			Assert.True(source.Value.Equals((double)view.GetValue(PeakProperty)), Describe($"The TwoWay binding's source holds {source.Value}, but the view's {PeakProperty.PropertyName} is {view.GetValue(PeakProperty)}"));
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, Describe("after a run in which the app wrote and the source skipped some changes"));

			view.Style = new Style(view.GetType()) { Setters = { new Setter { Property = PeakProperty, Value = GetValueBeyondTheOriginalValue() } } };

			AssertThePeakPropertyIs(view, appsValue, Describe("after a later Style: the app's local value outranks it"));
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, Describe("after a later Style"));
		});
	}

	// A plain TwoWay binding writes the handler's local nested writes back, never its own, so the run ends at the handler's last value, which a Style right after
	// the end leaves on view (AnimationWriteContract.md, External write)
	[Fact]
	public async Task HandlerThatClampsFramesUnderATwoWayViewModelWhenAnAnimationBehaviorRunsTheAnimationStaysInSyncAfterAStyleRightAfterTheEnd()
	{
		SetupBuilder();

		var animation = new ObservedAnimation(CreateAnimation());
		var behavior = new AnimationBehavior { AnimationType = animation };
		var view = CreateAnimatedView(OriginalValues);
		view.Behaviors.Add(behavior);
		var originalValue = GetOriginalPeakValue();
		var source = new ValueSource { Value = originalValue };
		view.SetBinding(PeakProperty, new Binding(nameof(ValueSource.Value), BindingMode.TwoWay, source: source));
		var distance = Math.Abs(PeakValue - originalValue) / 4;
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		double? lastValueTheHandlerSet = null;

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != PeakProperty.PropertyName)
			{
				return;
			}

			var value = (double)view.GetValue(PeakProperty);
			lastNotifiedValue = value;

			if (Math.Abs(value - originalValue) > distance)
			{
				lastValueTheHandlerSet = originalValue + (Math.Sign(value - originalValue) * distance);
				view.SetValue(PeakProperty, lastValueTheHandlerSet.Value);
			}
		};

		await RunLoadedAsync(view, async (handler, _) =>
		{
			// A stalled UI thread can skip every frame far enough from the original value, so that run gives the handler nothing to clamp
			await RepeatAttemptsThatMissedTheRunAsync(async () =>
			{
				behavior.AnimateCommand.Execute(CancellationToken.None);
				await animation.WaitForEndedAnimationsAsync(1);
				return lastValueTheHandlerSet is not null;
			}, () => $"the run never wrote a {PeakProperty.PropertyName} farther than {distance} from {originalValue}, so the handler clamped nothing");

			Assert.True(lastValueTheHandlerSet is not null, "The handler never clamped a frame.");
			AssertThePeakPropertyIs(view, lastValueTheHandlerSet.Value, "after a run whose frames a handler clamped under a TwoWay binding: the run ends at the handler's last value");
			AssertTheTwoWaySourceHoldsTheViewsValue(view, source, "after a run whose frames a handler clamped under a TwoWay binding");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after a run whose frames a handler clamped under a TwoWay binding");

			view.Style = new Style(view.GetType()) { Setters = { new Setter { Property = PeakProperty, Value = GetValueBeyondTheOriginalValue() } } };

			AssertThePeakPropertyIs(view, lastValueTheHandlerSet.Value, "after a Style right after the end: the handler's local value outranks it");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after a Style right after the end");
		});
	}

	// A plain TwoWay binding writes back the restore in which the app starts the animation again, and on Android the new run's first frame lands right after that
	// write-back's new box: the handler's nested writes keep their rank, so the chain ends at its last value, in sync after a Style right after the end (AnimationWriteContract.md, External write)
	[Fact]
	public async Task HandlerThatClampsFramesUnderATwoWayViewModelWithTheAnimationStartedAgainInTheRestoreOfACancelledRunEndsAtTheHandlersLastValueInSync()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var originalValue = GetOriginalPeakValue();
		var source = new ValueSource { Value = originalValue };
		view.SetBinding(PeakProperty, new Binding(nameof(ValueSource.Value), BindingMode.TwoWay, source: source));
		var distance = Math.Abs(PeakValue - originalValue) / 4;
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		var hasTheTestCancelledTheRun = false;
		Task? runStartedInTheRestoreTask = null;
		double? lastValueTheHandlerSet = null;
		var nestedWrites = 0;
		var secondNestedWriteSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		// Subscribed before the run and before the handler that clamps, as an app's handlers usually are
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == PeakProperty.PropertyName && hasTheTestCancelledTheRun && runStartedInTheRestoreTask is null && ((double)view.GetValue(PeakProperty)).Equals(originalValue))
			{
				runStartedInTheRestoreTask = CreateAnimation().Animate(view);
			}
		};

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != PeakProperty.PropertyName)
			{
				return;
			}

			var value = (double)view.GetValue(PeakProperty);
			lastNotifiedValue = value;

			// The tolerance keeps the handler from clamping its own value again by floating-point error, which would make it write a value it leaves unchanged (limit L11)
			if (Math.Abs(value - originalValue) > distance + 1e-9)
			{
				lastValueTheHandlerSet = originalValue + (Math.Sign(value - originalValue) * distance);
				view.SetValue(PeakProperty, lastValueTheHandlerSet.Value);

				if (++nestedWrites >= 2)
				{
					secondNestedWriteSource.TrySetResult();
				}
			}
		};

		await RunLoadedAsync(view, async (handler, _) =>
		{
			await RepeatAttemptsThatMissedTheRunAsync(async () =>
			{
				// A missed run ends at the handler's last value, so each attempt starts from the original value again
				view.SetValue(PeakProperty, originalValue);
				lastValueTheHandlerSet = null;
				nestedWrites = 0;
				secondNestedWriteSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

				using var cancellation = new CancellationTokenSource();
				var runTask = CreateAnimation().Animate(view, cancellation.Token);
				await Task.WhenAny(secondNestedWriteSource.Task, runTask).WaitAsync(waitTimeout);

				// In the turn that sees the run still in progress, so no frame can end it first
				if (!runTask.IsCompleted)
				{
					hasTheTestCancelledTheRun = true;
					cancellation.Cancel();
				}

				await Record.ExceptionAsync(() => runTask.WaitAsync(waitTimeout));

				// A restore that changed nothing started no run, and the next attempt's reset must not start one either
				hasTheTestCancelledTheRun = false;
				return runStartedInTheRestoreTask is not null;
			}, () => FormattableString.Invariant($"the handler clamped {nestedWrites} frame(s) before the run's end, or the cancelled run's restore changed nothing"));

			Assert.True(runStartedInTheRestoreTask is not null, "The restore of the cancelled run started no run.");
			await runStartedInTheRestoreTask.WaitAsync(waitTimeout);

			Assert.True(lastValueTheHandlerSet is not null, "The handler never clamped a frame.");
			var moment = FormattableString.Invariant($"after a run whose restore started the animation again, under a handler that clamped {nestedWrites} frame(s) and a TwoWay binding");
			AssertThePeakPropertyIs(view, lastValueTheHandlerSet.Value, moment + ": the chain ends at the handler's last value");
			AssertTheTwoWaySourceHoldsTheViewsValue(view, source, moment);
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, moment);

			view.Style = new Style(view.GetType()) { Setters = { new Setter { Property = PeakProperty, Value = GetValueBeyondTheOriginalValue() } } };

			AssertThePeakPropertyIs(view, lastValueTheHandlerSet.Value, "after a Style right after the end: the handler's local value outranks it");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after a Style right after the end");
		});
	}

	// The restore of a run that an AnimationBehavior or its token stopped starts the animation again, and that run is stopped at its first frame: the chain goes on
	// through both runs on every stop path, so it ends where the handler's own log says, which a Style right after the end leaves on view (AnimationWriteContract.md, External write, L11)
	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public async Task HandlerThatClampsFramesWithTheAnimationStartedAgainInTheRestoreAndStoppedAtItsFirstFrameEndsWhereTheHandlersLogSaysInSync(bool isTheFirstRunStoppedByAnAnimationBehavior, bool doesTheHandlerWriteEveryValue)
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var behaviorsAnimation = new ObservedAnimation(OriginalValues.Any(original => original.Property == VisualElement.OpacityProperty) ? new FlipVerticalAnimation { Length = runLength } : new FadeAnimation { Length = runLength });
		var behavior = new AnimationBehavior { AnimationType = behaviorsAnimation };
		view.Behaviors.Add(behavior);
		var originalValue = GetOriginalPeakValue();
		var distance = Math.Abs(PeakValue - originalValue) / 4;
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		var log = new ClampingHandlerLog();
		var hasTheTestStoppedTheFirstRun = false;
		var isTheRunStartedInTheRestoreStopped = false;
		Task? runStartedInTheRestoreTask = null;
		Task? behaviorsRunTask = null;
		var restartCancellation = new CancellationTokenSource();
		var secondNestedWriteSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		// Subscribed before the run and before the handler that clamps, as an app's handlers usually are
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != PeakProperty.PropertyName)
			{
				return;
			}

			var value = (double)view.GetValue(PeakProperty);

			if (hasTheTestStoppedTheFirstRun && runStartedInTheRestoreTask is null && value.Equals(originalValue))
			{
				runStartedInTheRestoreTask = CreateAnimation().Animate(view, restartCancellation.Token);
			}
			else if (runStartedInTheRestoreTask is not null && !isTheRunStartedInTheRestoreStopped && !value.Equals(originalValue))
			{
				isTheRunStartedInTheRestoreStopped = true;
				restartCancellation.Cancel();
			}
		};

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != PeakProperty.PropertyName)
			{
				return;
			}

			var value = (double)view.GetValue(PeakProperty);
			lastNotifiedValue = value;

			// The tolerance keeps the handler from clamping its own value again by floating-point error, which would make it write a value it leaves unchanged (limit L11)
			var clampedValue = Math.Abs(value - originalValue) > distance + 1e-9 ? originalValue + (Math.Sign(value - originalValue) * distance) : value;

			if (clampedValue != value)
			{
				log.RecordANestedWrite(clampedValue);

				if (log.NestedWrites >= 2)
				{
					secondNestedWriteSource.TrySetResult();
				}
			}

			if (clampedValue != value || doesTheHandlerWriteEveryValue)
			{
				log.RecordAWrite(clampedValue);
				view.SetValue(PeakProperty, clampedValue);
			}
		};

		await RunLoadedAsync(view, async (handler, _) =>
		{
			// On Android, a run restarted on an idle ticker can move the value inside the restore, where a handler that writes back every value keeps .NET MAUI's delayed setters cycling for good (limit L15)
			using var tickerKeeper = doesTheHandlerWriteEveryValue ? KeepMauisTickerRunning((VisualElement)view.Parent) : null;

			await RepeatAttemptsThatMissedTheRunAsync(async () =>
			{
				// A missed run ends at the handler's last value, so each attempt starts from the original value with a fresh log
				view.SetValue(PeakProperty, originalValue);
				log = new ClampingHandlerLog();
				secondNestedWriteSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				restartCancellation.Dispose();
				restartCancellation = new CancellationTokenSource();
				isTheRunStartedInTheRestoreStopped = false;

				using var cancellation = new CancellationTokenSource();
				var runTask = CreateAnimation().Animate(view, cancellation.Token);
				await Task.WhenAny(secondNestedWriteSource.Task, runTask).WaitAsync(waitTimeout);

				// In the turn that sees the run still in progress, so no frame can end it first
				if (!runTask.IsCompleted)
				{
					hasTheTestStoppedTheFirstRun = true;

					if (isTheFirstRunStoppedByAnAnimationBehavior)
					{
						behaviorsRunTask = behaviorsAnimation.Trigger(behavior, CancellationToken.None);
					}
					else
					{
						cancellation.Cancel();
					}
				}

				await Record.ExceptionAsync(() => runTask.WaitAsync(waitTimeout));

				// A restore that changed nothing started no run, and the next attempt's reset must not start one either
				hasTheTestStoppedTheFirstRun = false;
				return runStartedInTheRestoreTask is not null;
			}, () => FormattableString.Invariant($"the handler clamped {log.NestedWrites} frame(s) before the run's end, or the stopped run's restore changed nothing"));

			Assert.True(runStartedInTheRestoreTask is not null, "The restore of the stopped run started no run.");
			await Record.ExceptionAsync(() => runStartedInTheRestoreTask.WaitAsync(waitTimeout));

			if (behaviorsRunTask is not null)
			{
				await behaviorsRunTask.WaitAsync(waitTimeout);
			}

			// A handler that also writes the values it leaves unchanged makes an equal write inside the end write, which tells it from a TwoWay binding only once it left
			// a value unchanged between two nested writes (limit L11): from then on the end is the value it sets for the original value, until then the last value it changed
			var expectedEnd = log.HasLeftAValueUnchangedBetweenTwoNestedWrites ? originalValue : log.LastNestedValue ?? originalValue;
			var moment = FormattableString.Invariant($"after a run stopped by {(isTheFirstRunStoppedByAnAnimationBehavior ? "an AnimationBehavior" : "its token")} whose restore started the animation again, stopped at its first frame (run {runStartedInTheRestoreTask.Status}), under a handler that clamped {log.NestedWrites} frame(s) and {(doesTheHandlerWriteEveryValue ? "writes every value" : "writes only the values it changes")} ({log})");
			Assert.True(log.LastNestedValue is not null, "The handler never clamped a frame.");
			AssertThePeakPropertyIs(view, expectedEnd, moment + ": the chain ends where the handler's log says");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, moment);

			view.Style = new Style(view.GetType()) { Setters = { new Setter { Property = PeakProperty, Value = GetValueBeyondTheOriginalValue() } } };

			AssertThePeakPropertyIs(view, expectedEnd, "after a Style right after the end: the handler's local value outranks it");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after a Style right after the end");
		});

		restartCancellation.Dispose();
	}

	// A VisualState entered inside a frame's PropertyChanged ranks below the run's frames, so under a binding whose source rounds every value it keeps its value,
	// also over a Style right after the end. The source's own log tells whether it changed two values in a row before the end (AnimationWriteContract.md, External write, L10)
	[Fact]
	public async Task VisualStateEnteredInsideAFrameUnderASourceThatRoundsEveryValueKeepsItsValueAfterAStyleRightAfterTheEnd()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var originalValue = GetOriginalPeakValue();
		var converter = new RoundingConverterThatLogsItsValues(PeakProperty);
		var stateValue = converter.Round(GetValueBeyondTheOriginalValue());
		var source = new ValueSource { Value = originalValue };
		view.SetBinding(PeakProperty, new Binding(nameof(ValueSource.Value), BindingMode.TwoWay, converter, source: source));

		// Set after the binding, so it stays a local value under the binding's nested writes
		view.SetValue(PeakProperty, originalValue);
		var selected = new VisualState { Name = "Selected" };
		selected.Setters.Add(new Setter { Property = PeakProperty, Value = stateValue });
		VisualStateManager.SetVisualStateGroups(view, [new VisualStateGroup { Name = "CommonStates", States = { new VisualState { Name = "Normal" }, selected } }]);
		VisualStateManager.GoToState(view, "Normal");
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		var hasEnteredTheState = false;

		// Subscribed before the run, as an app's handler usually is, so it runs before the Toolkit's
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != PeakProperty.PropertyName)
			{
				return;
			}

			var value = (double)view.GetValue(PeakProperty);
			lastNotifiedValue = value;

			if (!hasEnteredTheState && IsMidRun(value) && !IsAtPeak(value))
			{
				hasEnteredTheState = true;
				converter.StopLoggingNestedWritesTo(stateValue);
				VisualStateManager.GoToState(view, "Selected");
			}
		};

		await RunLoadedAsync(view, async (handler, _) =>
		{
			await RepeatAttemptsThatMissedTheRunAsync(async () =>
			{
				// A missed run's nested writes would pair with this run's in the log
				converter.ForgetTheNestedWrites();
				await CreateAnimation().Animate(view).WaitAsync(waitTimeout);
				return hasEnteredTheState;
			}, () => "the run wrote no value in the middle of the run");

			var endValue = (double)view.GetValue(PeakProperty);
			var moment = $"after a run under a source that rounds every value, inside one of whose frames a VisualState was entered (the source's nested writes: {converter.DescribeTheNestedWrites()})";
			Assert.True(source.Value.Equals(converter.Round(endValue)), $"The TwoWay binding's source holds {source.Value}, but the view's {PeakProperty.PropertyName} is {endValue} ({moment}).");
			AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, moment);

			if (converter.HasChangedTwoValuesInARow)
			{
				AssertThePeakPropertyIs(view, stateValue, moment + ": the VisualState keeps its value");
			}

			view.Style = new Style(view.GetType()) { Setters = { new Setter { Property = PeakProperty, Value = GetValueBetweenOriginalAndPeak() } } };

			AssertThePeakPropertyIs(view, stateValue, "after a Style right after the end: the VisualState outranks it");

			// Limit L10: a source whose changed values never came two in a row makes one-time nested writes, and the run ends at the last one, above the state's value
			if (converter.HasChangedTwoValuesInARow || endValue.Equals(stateValue))
			{
				AssertInSyncWithTheLastPropertyChanged(handler, view, lastNotifiedValue, "after a Style right after the end");
			}
		});
	}

	protected abstract TAnimation CreateAnimation();

	// The restore of the Bounce that a keyframe animation replaces settles only once the keyframe animation's aborts returned, so a ScaleAnimation or RotateAnimation that a TranslationY PropertyChanged handler starts in that restore
	// begins inside the keyframe animation's start, which stops it (AnimationWriteContract.md, Stopped)
	protected async Task AssertAScaleOrRotateRunStartedInTheRestoreOfAReplacedBounceIsStoppedAsync(BindableProperty scaleOrRotateRunsProperty, Func<BaseAnimation> createScaleOrRotateRun)
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var originalValue = (double)view.GetValue(scaleOrRotateRunsProperty);
		var originalTranslationY = view.TranslationY;
		var lastNotifiedValue = originalValue;
		Task? scaleOrRotateRunTask = null;
		Task? keyframeAnimationTask = null;
		var isArmed = false;
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == scaleOrRotateRunsProperty.PropertyName)
			{
				lastNotifiedValue = (double)view.GetValue(scaleOrRotateRunsProperty);
			}

			if (isArmed && e.PropertyName == VisualElement.TranslationYProperty.PropertyName && view.TranslationY == originalTranslationY)
			{
				isArmed = false;
				scaleOrRotateRunTask = createScaleOrRotateRun().Animate(view);
			}
		};

		await RunLoadedAsync(view, async (handler, _) =>
		{
			var bounceTask = await StartAndActMidRunAsync(view, VisualElement.TranslationYProperty, translationY => Math.Abs(translationY - originalTranslationY) > peakTolerance,
				() => new BounceAnimation { Length = runLength }.Animate(view), () =>
				{
					isArmed = true;
					keyframeAnimationTask = CreateAnimation().Animate(view);
					isArmed = false;
				});

			await bounceTask.WaitAsync(waitTimeout);
			Assert.True(keyframeAnimationTask is not null && scaleOrRotateRunTask is not null, "The Bounce's restore did not start the ScaleAnimation or RotateAnimation inside the keyframe animation's start.");
			await scaleOrRotateRunTask.WaitAsync(waitTimeout);
			await keyframeAnimationTask.WaitAsync(waitTimeout);
			await WaitForTickerFramesAsync(view);

			var value = (double)view.GetValue(scaleOrRotateRunsProperty);
			Assert.True(value.Equals(originalValue), $"The view's {scaleOrRotateRunsProperty.PropertyName} is {value} after the keyframe animation, the Bounce it replaced and the ScaleAnimation or RotateAnimation that the Bounce's restore started, expected {originalValue}.");
			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} (after the keyframe animation and the ScaleAnimation or RotateAnimation it stopped)");
			Assert.True(lastNotifiedValue.Equals(value), $"The last {scaleOrRotateRunsProperty.PropertyName} PropertyChanged showed {lastNotifiedValue}, but the view's {scaleOrRotateRunsProperty.PropertyName} is {value}.");

			view.Style = new Style(view.GetType()) { Setters = { new Setter { Property = scaleOrRotateRunsProperty, Value = originalValue + 1 } } };

			mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null && (double)view.GetValue(scaleOrRotateRunsProperty) == originalValue, $"{mismatch} (after a later Style: the original local value outranks it, and the view shows {view.GetValue(scaleOrRotateRunsProperty)})");
		});
	}

	// A keyframe animation that app code starts while a ScaleAnimation or RotateAnimation of its property runs stops that animation and returns the view to the value before that animation started
	protected async Task AssertAKeyframeAnimationStartedDuringAScaleOrRotateRunStopsItAndReturnsToTheValueBeforeItAsync(BindableProperty scaleOrRotateRunsProperty, Func<BaseAnimation> createScaleOrRotateRun)
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var originalValue = (double)view.GetValue(scaleOrRotateRunsProperty);
		var lastNotifiedValue = originalValue;
		Task? keyframeAnimationTask = null;
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == scaleOrRotateRunsProperty.PropertyName)
			{
				lastNotifiedValue = (double)view.GetValue(scaleOrRotateRunsProperty);
			}
		};

		await RunLoadedAsync(view, async (handler, _) =>
		{
			var scaleOrRotateRunTask = await StartAndActMidRunAsync(view, scaleOrRotateRunsProperty, value => Math.Abs(value - originalValue) > peakTolerance,
				() => createScaleOrRotateRun().Animate(view), () => keyframeAnimationTask = CreateAnimation().Animate(view));

			await scaleOrRotateRunTask.WaitAsync(waitTimeout);
			Assert.NotNull(keyframeAnimationTask);
			await keyframeAnimationTask.WaitAsync(waitTimeout);
			await WaitForTickerFramesAsync(view);

			var value = (double)view.GetValue(scaleOrRotateRunsProperty);
			Assert.True(value.Equals(originalValue), $"The view's {scaleOrRotateRunsProperty.PropertyName} is {value} after the keyframe animation stopped the {scaleOrRotateRunsProperty.PropertyName} animation, expected the value before that animation, {originalValue}.");
			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} (after the keyframe animation stopped the animation)");
			Assert.True(lastNotifiedValue.Equals(value), $"The last {scaleOrRotateRunsProperty.PropertyName} PropertyChanged showed {lastNotifiedValue}, but the view's {scaleOrRotateRunsProperty.PropertyName} is {value}.");
		});
	}

	// A late frame can end the way out at once, and a run started while the view holds its peak writes the peak over itself, which raises no PropertyChanged
	protected Task<Task> StartAndActMidRunAsync(VisualElement view, Func<Task> startRun, Action actMidRun, Func<Task, Task>? waitForAMissedRunToEnd = null) =>
		StartAndActMidRunAsync(view, PeakProperty, values => IsMidRun(values[^1]) && !IsAtPeak(values[^1]), startRun, actMidRun, waitForAMissedRunToEnd);

	// A missed run's end is not one of the ends the test waits for afterwards
	protected Task<Task> TriggerAndActMidRunAsync(VisualElement view, AnimationBehavior behavior, ObservedAnimation animation, Action actMidRun, CancellationToken token) =>
		StartAndActMidRunAsync(view, () => animation.Trigger(behavior, token), actMidRun, _ => animation.WaitForEndedAnimationsAsync(1));

	protected Task WaitForPeakAsync(VisualElement view) => WaitForValueAsync(view, PeakProperty, IsAtPeak);

	async Task AssertASecondRunStartedFromAHandlerThatChangedTheSourceKeepsTheViewInSyncAsync(BindingMode bindingMode)
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var source = BindAndGetSource(view, bindingMode);
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == PeakProperty.PropertyName ? (double)view.GetValue(PeakProperty) : lastNotifiedValue;

		await RunLoadedAsync(view, async (handler, _) =>
		{
			Task? secondRunTask = null;

			await RepeatAttemptsThatMissedTheRunAsync(async () =>
			{
				view.PropertyChanged += ChangeTheSourceThenStartASecondRunOnTheFirstWriteInTheMiddleOfTheRun;

				try
				{
					await CreateAnimation().Animate(view).WaitAsync(waitTimeout);
				}
				finally
				{
					view.PropertyChanged -= ChangeTheSourceThenStartASecondRunOnTheFirstWriteInTheMiddleOfTheRun;
				}

				return secondRunTask is not null;
			}, () => "the run ended without a write in the middle of the run");

			Assert.NotNull(secondRunTask);
			await secondRunTask.WaitAsync(waitTimeout);
			AssertThePeakPropertyIs(view, GetValueBetweenOriginalAndPeak(), $"after a handler changed the {bindingMode} binding's source and started a second run mid-run, and both runs ended");

			if (bindingMode is BindingMode.TwoWay)
			{
				AssertTheTwoWaySourceHoldsTheViewsValue(view, source, "after a handler changed the source and started a second run mid-run, and both runs ended");
			}

			source.Value = GetValueBetweenOriginalAndPeak() + (PeakValue - GetValueBetweenOriginalAndPeak()) / 2;

			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} (after a handler changed the {bindingMode} binding's source and started a second run mid-run, and a source change that followed both runs)");
			Assert.Equal(lastNotifiedValue, (double)view.GetValue(PeakProperty), peakTolerance);
			AssertThePeakPropertyIs(view, source.Value, $"after both runs and a source change that followed them: the {bindingMode} binding that wrote during the runs keeps following its source");

			if (bindingMode is BindingMode.TwoWay)
			{
				AssertTheTwoWaySourceHoldsTheViewsValue(view, source, "after both runs and a source change that followed them");
			}

			void ChangeTheSourceThenStartASecondRunOnTheFirstWriteInTheMiddleOfTheRun(object? sender, PropertyChangedEventArgs e)
			{
				if (secondRunTask is null && e.PropertyName == PeakProperty.PropertyName)
				{
					var value = (double)view.GetValue(PeakProperty);

					// Only a source value the frame does not hold: an equal write there can count as the run's own (AnimationWriteContract.md L2)
					if (IsMidRun(value) && !IsAtPeak(value) && Math.Abs(value - GetValueBetweenOriginalAndPeak()) > peakTolerance)
					{
						source.Value = GetValueBetweenOriginalAndPeak();
						secondRunTask = CreateAnimation().Animate(view);
					}
				}
			}
		});
	}

	async Task AssertACancellationFromAHandlerThatChangedTheSourceKeepsTheViewInSyncAsync(BindingMode bindingMode)
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var source = BindAndGetSource(view, bindingMode);
		var lastNotifiedValue = (double)view.GetValue(PeakProperty);
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == PeakProperty.PropertyName ? (double)view.GetValue(PeakProperty) : lastNotifiedValue;

		await RunLoadedAsync(view, async (handler, _) =>
		{
			var lastRunMissedTheCancellation = "no run started";

			await RepeatAttemptsThatMissedTheRunAsync(async () =>
			{
				using var cancellation = new CancellationTokenSource();
				var animation = CreateAnimation();
				animation.Length = lengthOfARunCancelledMidRun;
				var hasCancelled = false;
				view.PropertyChanged += ChangeTheSourceThenCancelOnTheFirstWriteInTheMiddleOfTheRun;

				try
				{
					var runTask = animation.Animate(view, cancellation.Token);
					var runException = await Record.ExceptionAsync(() => runTask.WaitAsync(waitTimeout));

					if (!hasCancelled)
					{
						lastRunMissedTheCancellation = $"the run ended {runTask.Status} without a write in the middle of the run";
						return false;
					}

					Assert.IsType<OperationCanceledException>(runException, exactMatch: false);
					Assert.True(runTask.IsCanceled, $"The run ended {runTask.Status}, expected Canceled.");
					return true;
				}
				finally
				{
					view.PropertyChanged -= ChangeTheSourceThenCancelOnTheFirstWriteInTheMiddleOfTheRun;
				}

				void ChangeTheSourceThenCancelOnTheFirstWriteInTheMiddleOfTheRun(object? sender, PropertyChangedEventArgs e)
				{
					if (!hasCancelled && e.PropertyName == PeakProperty.PropertyName)
					{
						var value = (double)view.GetValue(PeakProperty);

						// Only a source value the frame does not hold: an equal write there can count as the run's own (AnimationWriteContract.md L2)
						if (IsMidRun(value) && !IsAtPeak(value) && Math.Abs(value - GetValueBetweenOriginalAndPeak()) > peakTolerance)
						{
							hasCancelled = true;
							source.Value = GetValueBetweenOriginalAndPeak();
							cancellation.Cancel();
						}
					}
				}
			}, () => lastRunMissedTheCancellation);

			AssertThePeakPropertyIs(view, GetValueBetweenOriginalAndPeak(), $"after a handler changed the {bindingMode} binding's source and cancelled the run mid-run");

			if (bindingMode is BindingMode.TwoWay)
			{
				AssertTheTwoWaySourceHoldsTheViewsValue(view, source, "after a handler changed the source and cancelled the run mid-run");
			}

			source.Value = GetValueBetweenOriginalAndPeak() + (PeakValue - GetValueBetweenOriginalAndPeak()) / 2;

			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} (after a handler changed the {bindingMode} binding's source and cancelled the run mid-run, and a source change that followed the run)");
			Assert.Equal(lastNotifiedValue, (double)view.GetValue(PeakProperty), peakTolerance);
			AssertThePeakPropertyIs(view, source.Value, $"after the run and a source change that followed it: the {bindingMode} binding that wrote during the run keeps following its source");

			if (bindingMode is BindingMode.TwoWay)
			{
				AssertTheTwoWaySourceHoldsTheViewsValue(view, source, "after the run and a source change that followed it");
			}
		});
	}

	void AssertTheTwoWaySourceHoldsTheViewsValue(VisualElement view, ValueSource source, string moment)
	{
		var value = (double)view.GetValue(PeakProperty);
		Assert.True(source.Value.Equals(value), $"The TwoWay binding's source holds {source.Value}, but the view's {PeakProperty.PropertyName} is {value} ({moment}).");
	}

	void AssertThePeakPropertyIs(VisualElement view, double expectedValue, string moment)
	{
		var value = (double)view.GetValue(PeakProperty);
		Assert.True(Math.Abs(value - expectedValue) <= peakTolerance, $"The view's {PeakProperty.PropertyName} is {value} {moment}, expected {expectedValue}.");
	}

	void AssertInSyncWithTheLastPropertyChanged(IPlatformViewHandler handler, VisualElement view, double lastNotifiedValue, string moment)
	{
		var mismatch = FindNativeMismatch(handler, view);
		Assert.True(mismatch is null, $"{mismatch} ({moment})");

		var value = (double)view.GetValue(PeakProperty);
		Assert.True(lastNotifiedValue.Equals(value), $"The last {PeakProperty.PropertyName} PropertyChanged showed {lastNotifiedValue}, but the view's {PeakProperty.PropertyName} is {value} ({moment}).");
	}

	// Limit L12: the last PropertyChanged may keep the last value a handler set under an active VisualState, but the platform view always follows the view
	void AssertThePlatformViewFollowsTheViewWithTheLastPropertyChangedInSyncOrAtTheHandlersLastValue(IPlatformViewHandler handler, VisualElement view, double statesValue, double lastNotifiedValue,
		double lastValueTheHandlerSaw, bool didTheHandlerWriteForTheLastValueItSaw, string moment)
	{
		var mismatch = FindNativeMismatch(handler, view);
		Assert.True(mismatch is null, $"{mismatch} ({moment})");

		var isAtTheHandlersLastValue = lastNotifiedValue.Equals(lastValueTheHandlerSaw) && didTheHandlerWriteForTheLastValueItSaw;
		Assert.True(lastNotifiedValue.Equals(statesValue) || isAtTheHandlersLastValue, $"The last {PeakProperty.PropertyName} PropertyChanged showed {lastNotifiedValue}, neither the state's value {statesValue} nor the last value the handler set ({moment}).");
	}

	bool IsAtPeak(double value) => Math.Abs(value - PeakValue) <= peakTolerance;

	// A third of the way to the peak: the run moves the view, and most of it is still ahead
	bool IsMidRun(double value) => Math.Abs(value - GetOriginalPeakValue()) >= Math.Abs(PeakValue - GetOriginalPeakValue()) / 3;

	double GetOriginalPeakValue() => OriginalValues.Single(original => original.Property == PeakProperty).Value;

	void AssertTheViewHasItsOriginalValues(VisualElement view, string moment)
	{
		foreach (var (property, originalValue) in OriginalValues)
		{
			var value = (double)view.GetValue(property);
			Assert.True(Math.Abs(value - originalValue) <= peakTolerance, $"The view's {property.PropertyName} is {value} {moment}, expected {originalValue}.");
		}
	}

	// .NET MAUI builds a new handler and platform view when the view of a page that was left is shown again.
	// Clear, not Remove: the layout's handler removes a child through the child's handler, which the left view no longer has. RunLoadedAsync's Grid holds only this view.
	static async Task<IPlatformViewHandler> ShowTheViewAgainAsync(VisualElement view, string nativeStateAtRest)
	{
		var parent = view.Parent as Layout ?? throw new InvalidOperationException("The view is not in a layout.");
		IPlatformViewHandler? reconnectedHandler = null;
		string? problem = "The view has no new handler.";

		parent.Children.Clear();
		parent.Children.Add(view);

		try
		{
			// The new platform view gets its place and size in a later layout pass, while the view keeps the Frame it had before the page was left
			await AssertionExtensions.AssertEventually(
				() => (reconnectedHandler = view.Handler as IPlatformViewHandler) is not null && (problem = FindNativeMismatch(reconnectedHandler, view) ?? FindDifferenceFromTheStateAtRest(reconnectedHandler)) is null,
				timeout: 3000, interval: 20);
		}
		catch (XunitException)
		{
			throw new XunitException($"The view shown again did not get a platform view in its state at rest: {problem}");
		}

		return reconnectedHandler ?? throw new InvalidOperationException("The view has no handler.");

		string? FindDifferenceFromTheStateAtRest(IPlatformViewHandler handler)
		{
			var nativeState = DescribeNativeState(handler);
			return nativeState == nativeStateAtRest ? null : $"The platform view has {nativeState}; at rest it had {nativeStateAtRest}.";
		}
	}

	ValueSource BindOneWayAndGetSource(VisualElement view) => BindAndGetSource(view, BindingMode.OneWay);

	ValueSource BindAndGetSource(VisualElement view, BindingMode bindingMode)
	{
		var source = new ValueSource { Value = (double)view.GetValue(PeakProperty) };
		view.SetBinding(PeakProperty, new Binding(nameof(ValueSource.Value), bindingMode, source: source));

		return source;
	}

	double GetValueBetweenOriginalAndPeak() => GetOriginalPeakValue() + (PeakValue - GetOriginalPeakValue()) / 2;

	// On the other side of the original value from the peak, so it is neither a value the view holds at rest nor the run's first extreme
	double GetValueBeyondTheOriginalValue() => GetOriginalPeakValue() - (PeakValue - GetOriginalPeakValue()) / 10;

	// Stores pixels on a 420 dpi Android screen, as a view model that works in pixels does, so a value can come back one rounding step off
	sealed class PixelsSource : INotifyPropertyChanged
	{
		const double pixelsPerUnit = 2.625;

		public event PropertyChangedEventHandler? PropertyChanged;

		public double Pixels { get; private set; }

		public double Value
		{
			get => Pixels / pixelsPerUnit;
			set
			{
				Pixels = value * pixelsPerUnit;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
			}
		}
	}

	// A TwoWay binding still writes the view's changes into it, but nothing it holds reaches the view again
	sealed class PlainItem
	{
		public double Value { get; set; }
	}

	// The test's own thread is not the UI thread, and the source's posted PropertyChanged makes the binding write the view on the UI thread, at any moment: a binding set
	// up on the test's thread at that moment wrote the view's property from both threads, which corrupts .NET MAUI's SetterSpecificityList of that property, and a later
	// write then threw IndexOutOfRangeException. The binding is set up on the UI thread, and the test goes on once the PropertyChanged posted meanwhile has run there.
	protected async Task<TSource> BindToASourceThatPostsItsPropertyChangedAsync<TSource>(VisualElement view, Func<TSource> createSource, string path)
	{
		var source = await InvokeOnMainThreadAsync(() =>
		{
			var createdSource = createSource();
			view.SetBinding(PeakProperty, new Binding(path, BindingMode.TwoWay, source: createdSource));
			return createdSource;
		});

		// Posted after the source's PropertyChanged, so it runs after it
		await InvokeOnMainThreadAsync(() => { });

		return source;
	}

	// Stores hundredths of a unit, or whole degrees and device-independent units, and raises PropertyChanged through the dispatcher, which runs it after the setter returned
	sealed class RoundingSourceThatPostsItsPropertyChanged(BindableProperty property, IDispatcher dispatcher) : INotifyPropertyChanged
	{
		readonly int digits = property == VisualElement.OpacityProperty || property == VisualElement.ScaleProperty || property == VisualElement.ScaleXProperty || property == VisualElement.ScaleYProperty ? 2 : 0;

		int postedPropertyChangedCount;
		int finishedPropertyChangedCount;

		public event PropertyChangedEventHandler? PropertyChanged;

		public int PostedPropertyChangedCount => Volatile.Read(ref postedPropertyChangedCount);

		// The posted PropertyChanged notifications whose handlers have all returned
		public int FinishedPropertyChangedCount => Volatile.Read(ref finishedPropertyChangedCount);

		public double Value
		{
			get;
			set
			{
				field = Math.Round(value, digits);
				Interlocked.Increment(ref postedPropertyChangedCount);
				dispatcher.Dispatch(() =>
				{
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
					Interlocked.Increment(ref finishedPropertyChangedCount);
				});
			}
		}
	}

	// Drops the fraction of hundredths of a unit, or of whole degrees and device-independent units, as a ConvertBack that casts to an int does,
	// and raises PropertyChanged through the dispatcher, which runs it after the setter returned
	sealed class TruncatingSourceThatPostsItsPropertyChanged(BindableProperty property, IDispatcher dispatcher) : INotifyPropertyChanged
	{
		readonly double stepsPerUnit = property == VisualElement.OpacityProperty || property == VisualElement.ScaleProperty || property == VisualElement.ScaleXProperty || property == VisualElement.ScaleYProperty ? 100 : 1;

		public event PropertyChangedEventHandler? PropertyChanged;

		public double Value
		{
			get;
			set
			{
				field = Math.Truncate(value * stepsPerUnit) / stepsPerUnit;
				dispatcher.Dispatch(() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value))));
			}
		}
	}

	// Logs the value it gives back for each value the view pushed, so a test can tell which end rule the run followed (AnimationWriteContract.md, External write)
	sealed class RoundingConverterThatLogsItsValues(BindableProperty property) : IValueConverter
	{
		readonly int digits = property == VisualElement.OpacityProperty || property == VisualElement.ScaleProperty || property == VisualElement.ScaleXProperty || property == VisualElement.ScaleYProperty ? 2 : 0;
		readonly ConcurrentQueue<(double Pushed, double NestedValue)> nestedWrites = new();
		double? valueNotToLog;

		public bool HasChangedTwoValuesInARow => nestedWrites.Zip(nestedWrites.Skip(1)).Any(pair => IsAnotherValue(pair.First) && IsAnotherValue(pair.Second));

		public double Round(double value) => Math.Round(value, digits);

		// The app's own write reaches the source too, but it is no nested write of a frame
		public void StopLoggingNestedWritesTo(double value) => valueNotToLog = value;

		public void ForgetTheNestedWrites() => nestedWrites.Clear();

		public string DescribeTheNestedWrites() => string.Join(", ", nestedWrites.Select(nestedWrite => string.Create(CultureInfo.InvariantCulture, $"{nestedWrite.Pushed}->{nestedWrite.NestedValue}")));

		public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value;

		public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
		{
			if (value is not double number)
			{
				return value;
			}

			var nestedWrite = Round(number);

			if (number != valueNotToLog)
			{
				nestedWrites.Enqueue((number, nestedWrite));
			}

			return nestedWrite;
		}

		static bool IsAnotherValue((double Pushed, double NestedValue) nestedWrite) => Math.Abs(nestedWrite.NestedValue - nestedWrite.Pushed) > 1e-12 * Math.Max(1, Math.Abs(nestedWrite.Pushed));
	}

	// Stores every value, as a view model's setter does, but once asked, raises no PropertyChanged for the first and fourth change after the next one, as one that debounces might
	sealed class SourceThatSkipsTheFirstAndFourthChange : INotifyPropertyChanged
	{
		int? changesSinceTheStart;

		public event PropertyChangedEventHandler? PropertyChanged;

		public List<double> SkippedValues { get; } = [];

		public List<double> RaisedValues { get; } = [];

		public double Value
		{
			get;
			set
			{
				var hasChanged = !field.Equals(value);
				field = value;

				if (hasChanged && changesSinceTheStart is int changes)
				{
					changesSinceTheStart = changes + 1;

					if (changesSinceTheStart is 2 or 5)
					{
						SkippedValues.Add(value);
						return;
					}
				}

				RaisedValues.Add(value);
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
			}
		}

		public void StartSkipping() => changesSinceTheStart = 0;
	}

	// What a handler that clamps frames wrote: one that also writes the values it leaves unchanged shows that only by such a value, other than its previous nested write,
	// that the next nested write finds under the run's write (AnimationWriteContract.md L11)
	sealed class ClampingHandlerLog
	{
		double? lastWrite;

		public int NestedWrites { get; private set; }

		public double? LastNestedValue { get; private set; }

		public bool HasLeftAValueUnchangedBetweenTwoNestedWrites { get; private set; }

		public void RecordANestedWrite(double nestedWrite)
		{
			HasLeftAValueUnchangedBetweenTwoNestedWrites |= LastNestedValue is double previousNestedValue && lastWrite != previousNestedValue;
			LastNestedValue = nestedWrite;
			NestedWrites++;
		}

		public void RecordAWrite(double value) => lastWrite = value;

		public override string ToString() => FormattableString.Invariant($"nested writes {NestedWrites}, last value {LastNestedValue}, a value left unchanged between two nested writes {HasLeftAValueUnchangedBetweenTwoNestedWrites}");
	}

	// Stores every value it is given rounded to its step and raises PropertyChanged in its setter for every set, as an int view model does; it logs whether each value it was given came back as another value
	sealed class RoundingSource(int stepsPerUnit) : INotifyPropertyChanged
	{
		readonly List<bool> wasEachNestedWriteAnotherValue = [];

		public event PropertyChangedEventHandler? PropertyChanged;

		public bool HasChangedTwoValuesInARow => wasEachNestedWriteAnotherValue.Zip(wasEachNestedWriteAnotherValue.Skip(1)).Any(pair => pair.First && pair.Second);

		public double? LastChangedValue { get; private set; }

		public double Value
		{
			get;
			set
			{
				field = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ViewsValue)));
			}
		}

		public double ViewsValue
		{
			get => Value;
			set
			{
				var roundedValue = Round(value);

				// One rounding step off is the run's own value written back (AnimationWriteContract.md L2)
				var isAnotherValue = Math.Abs(roundedValue - value) > 1e-12 * Math.Max(1, Math.Max(Math.Abs(roundedValue), Math.Abs(value)));
				wasEachNestedWriteAnotherValue.Add(isAnotherValue);
				LastChangedValue = isAnotherValue ? roundedValue : LastChangedValue;
				Value = roundedValue;
			}
		}

		public double Round(double value) => Math.Round(value * stepsPerUnit) / stepsPerUnit;

		public override string ToString() => FormattableString.Invariant($"nested writes of another value {string.Join(string.Empty, wasEachNestedWriteAnotherValue.Select(isAnotherValue => isAnotherValue ? 'A' : '-'))}, last {LastChangedValue}");
	}

	sealed class ValueSource : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public double Value
		{
			get;
			set
			{
				field = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
			}
		}

		public void RaisePropertyChangedForEveryProperty() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
	}
}