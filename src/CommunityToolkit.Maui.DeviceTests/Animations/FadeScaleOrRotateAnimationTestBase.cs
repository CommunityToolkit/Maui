using System.ComponentModel;
using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.Behaviors;

namespace CommunityToolkit.Maui.DeviceTests;

// Fade, Scale and Rotate runs use .NET MAUI's own animation handles, so a run started while another one runs interrupts it without AnimationBehavior's help
public abstract class FadeScaleOrRotateAnimationTestBase<TAnimation> : AnimationContractTestBase<TAnimation> where TAnimation : BaseAnimation
{
	// Longer than the way out of every round-trip Fade, Scale or Rotate run here (Fade's is the longest, 800 ms), so the late frame ends it at once
	protected virtual TimeSpan LateFrameDelay { get; } = TimeSpan.FromMilliseconds(runLength);

	protected abstract string MauiAnimationHandle { get; }

	// A round-trip animation's last frame shows the original value again
	protected virtual double ValueOfTheFinalFrame => OriginalValues.Single(original => original.Property == PeakProperty).Value;

	[Fact]
	public Task ThrowingPropertyChangedHandlerFaultsTheTaskAndLeavesNoAnimationRunning() => RunWithAThrowingPropertyChangedHandlerAsync(shouldDisableSystemAnimations: false);

	[Fact]
	public Task ThrowingPropertyChangedHandlerWithSystemAnimationsOffFaultsTheTaskAndLeavesNoAnimationRunning() => RunWithAThrowingPropertyChangedHandlerAsync(shouldDisableSystemAnimations: true);

	// .NET MAUI leaves a property whose PropertyChanged handler threw unable to change, so a later run must not clear the value it is stuck at
	[Fact]
	public async Task NextRunAfterAnAppWriteAndAThrowingPropertyChangedHandlerLeavesTheViewAtTheThrowingFramesValue()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var shouldThrow = false;
		var valueOfTheThrowingFrame = double.NaN;
		view.PropertyChanged += (_, e) =>
		{
			if (shouldThrow && e.PropertyName == PeakProperty.PropertyName)
			{
				shouldThrow = false;
				valueOfTheThrowingFrame = (double)view.GetValue(PeakProperty);
				throw new InvalidOperationException("Thrown by a PropertyChanged handler inside a frame.");
			}
		};

		await RunLoadedAsync(view, async (handler, _) =>
		{
			var failedRunTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), () =>
			{
				view.SetValue(PeakProperty, PeakValue);
				shouldThrow = true;
			});
			var runException = await Record.ExceptionAsync(() => failedRunTask.WaitAsync(waitTimeout));
			await CreateAnimation().Animate(view).WaitAsync(waitTimeout);

			Assert.IsType<InvalidOperationException>(runException);
			Assert.Equal(valueOfTheThrowingFrame, (double)view.GetValue(PeakProperty), peakTolerance);

			// .NET MAUI itself skips the platform update of a write whose PropertyChanged handler threw
			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} (after a PropertyChanged handler threw inside a frame and a later run)");
		});
	}

	[Fact]
	public async Task AnimationStartedMidRunStopsTheRunningOneAndReturnsTheViewToItsOriginalValues()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			Task? peakAgainTask = null;
			Task? secondRunTask = null;
			var firstRunTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), () =>
			{
				peakAgainTask = WaitForPeakAsync(view);
				secondRunTask = CreateAnimation().Animate(view);
			});
			Assert.NotNull(secondRunTask);
			await Task.WhenAll(firstRunTask, secondRunTask).WaitAsync(waitTimeout);

			// The wait task completes through a continuation, so it can trail the end of the run by a moment
			Assert.NotNull(peakAgainTask);
			var peakError = await Record.ExceptionAsync(() => peakAgainTask);
			Assert.True(peakError is null, "The second animation did not reach its peak.");
			AssertAtOriginalValues(handler, view, OriginalValues, nativeStateAtRest, "after both animations ended");
		});
	}

	// A cold process can draw a run's first frame this late, as on Windows in the first test of a launch
	[Fact]
	public async Task AnimationStartedMidRunAfterALateFrameReachesItsPeak()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			Task? peakAgainTask = null;
			Task? secondRunTask = null;
			var firstRunTask = await StartAndActMidRunAsync(view, StartARunWhoseFirstFrameIsLate, () =>
			{
				peakAgainTask = WaitForPeakAsync(view);
				secondRunTask = CreateAnimation().Animate(view);
			});
			Assert.NotNull(secondRunTask);
			await Task.WhenAll(firstRunTask, secondRunTask).WaitAsync(waitTimeout);

			// The wait task completes through a continuation, so it can trail the end of the run by a moment
			Assert.NotNull(peakAgainTask);
			var peakError = await Record.ExceptionAsync(() => peakAgainTask);
			Assert.True(peakError is null, "The animation started after the running one's late frame did not reach its peak.");
			AssertAtOriginalValues(handler, view, OriginalValues, nativeStateAtRest, "after both animations ended");
		});

		Task StartARunWhoseFirstFrameIsLate()
		{
			var runTask = CreateAnimation().Animate(view);
			Thread.Sleep(LateFrameDelay);
			return runTask;
		}
	}

	[Fact]
	public async Task SystemAnimationsSwitchedOffMidRunReturnTheViewToItsOriginalValueBeforeTheSwitchReturns()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var originalValue = OriginalValues.Single(original => original.Property == PeakProperty).Value;

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var valueRightAfterTheSwitch = double.NaN;
			var runTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), () =>
			{
				DisableSystemAnimations(handler);
				valueRightAfterTheSwitch = (double)view.GetValue(PeakProperty);
			});

			// MAUI's ticker force-finishes the animation inside the switch, so no frame may show the view at the animation's target in between
			Assert.True(Math.Abs(valueRightAfterTheSwitch - originalValue) <= 1e-6, $"The view's {PeakProperty.PropertyName} is {valueRightAfterTheSwitch} right after the system's animations were switched off, expected the original {originalValue}.");

			await runTask.WaitAsync(waitTimeout);
			Assert.True(runTask.IsCompletedSuccessfully, $"The run ended {runTask.Status}, expected it to complete.");
			AssertAtOriginalValues(handler, view, OriginalValues, nativeStateAtRest, "after the system's animations were switched off mid-run");
		});
	}

	[Fact]
	public async Task CancelAnimationsMidRunReturnsTheViewToItsOriginalValuesAndCompletesTheTask()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			// On the UI thread, as from a button's Clicked handler: nothing replaces the run, so it returns the view itself
			var runTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), view.CancelAnimations);

			await runTask.WaitAsync(waitTimeout);
			Assert.True(runTask.IsCompletedSuccessfully, $"The run ended {runTask.Status}; a run stopped by CancelAnimations completes.");
			await AssertStaysAtOriginalValuesAsync(handler, view, OriginalValues, nativeStateAtRest, "after CancelAnimations stopped the run");
		});
	}

	[Fact]
	public async Task AnimationBehaviorTriggeredMidRunRestartsWithoutReturningTheViewFirst()
	{
		SetupBuilder();

		var animation = new ObservedAnimation(CreateAnimation());
		var behavior = new AnimationBehavior { AnimationType = animation };
		var view = CreateAnimatedView(OriginalValues);
		view.Behaviors.Add(behavior);
		var originalValue = OriginalValues.Single(original => original.Property == PeakProperty).Value;

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var restoreWrites = 0;
			var wasPeakReached = false;
			try
			{
				await TriggerAndActMidRunAsync(view, behavior, animation, () =>
				{
					view.PropertyChanged += CountRestoreWritesUntilThePeak;
					behavior.AnimateCommand.Execute(CancellationToken.None);
				}, CancellationToken.None);
				await animation.WaitForEndedAnimationsAsync(2);
			}
			finally
			{
				view.PropertyChanged -= CountRestoreWritesUntilThePeak;
			}

			Assert.True(wasPeakReached, "The animation triggered again did not reach its peak.");
			Assert.True(restoreWrites is 0, $"The interrupted run wrote the original value {restoreWrites} time(s) before the new run's peak; it must leave the view to the new run.");
			AssertAtOriginalValues(handler, view, OriginalValues, nativeStateAtRest, "after the animation triggered again");

			// A restore writes the original value itself, while the new run moves from where the view is toward the peak
			void CountRestoreWritesUntilThePeak(object? sender, PropertyChangedEventArgs e)
			{
				if (wasPeakReached || e.PropertyName != PeakProperty.PropertyName)
				{
					return;
				}

				var value = (double)view.GetValue(PeakProperty);
				if (value == originalValue)
				{
					restoreWrites++;
				}

				wasPeakReached = Math.Abs(value - PeakValue) <= peakTolerance;
			}
		});
	}

	[Fact]
	public async Task AnimationBehaviorTriggeredOffTheUIThreadMidRunRestartsWithoutReturningToRest()
	{
		SetupBuilder();

		var animationPlayedByTheBehavior = CreateAnimation();
		var lengthOfTheNewRun = animationPlayedByTheBehavior.Length;
		animationPlayedByTheBehavior.Length = lengthOfARunActedOnOffTheUIThread;
		var animation = new ObservedAnimation(animationPlayedByTheBehavior);
		var behavior = new AnimationBehavior { AnimationType = animation };
		var view = CreateAnimatedView(OriginalValues);
		view.Behaviors.Add(behavior);
		var originalValue = OriginalValues.Single(original => original.Property == PeakProperty).Value;

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var restoreWrites = 0;
			var writesOffTheUIThread = 0;
			var wasPeakReached = false;
			try
			{
				// The UI thread waits while a pool thread triggers the behavior, so no frame can end the run before the new run's start is queued
				await TriggerAndActMidRunAsync(view, behavior, animation, () =>
				{
					// The running run read its length when it started
					animationPlayedByTheBehavior.Length = lengthOfTheNewRun;
					view.PropertyChanged += CountWritesUntilThePeak;
					Assert.True(Task.Run(() => behavior.AnimateCommand.Execute(CancellationToken.None)).Wait(waitTimeout), "The pool thread did not trigger the behavior.");
				}, CancellationToken.None);
				await animation.WaitForEndedAnimationsAsync(2);
			}
			finally
			{
				view.PropertyChanged -= CountWritesUntilThePeak;
			}

			Assert.True(wasPeakReached, "The animation triggered from a background thread did not reach its peak.");
			Assert.True(restoreWrites is 0, $"The interrupted run wrote the original value {restoreWrites} time(s) before the new run's peak; it must leave the view to the new run.");
			Assert.True(writesOffTheUIThread is 0, $"The view changed {writesOffTheUIThread} time(s) off the UI thread.");
			AssertAtOriginalValues(handler, view, OriginalValues, nativeStateAtRest, "after the animation triggered from a background thread");

			void CountWritesUntilThePeak(object? sender, PropertyChangedEventArgs e)
			{
				if (view.Dispatcher.IsDispatchRequired)
				{
					writesOffTheUIThread++;
				}

				if (wasPeakReached || e.PropertyName != PeakProperty.PropertyName)
				{
					return;
				}

				var value = (double)view.GetValue(PeakProperty);
				if (value == originalValue)
				{
					restoreWrites++;
				}

				wasPeakReached = Math.Abs(value - PeakValue) <= peakTolerance;
			}
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AppsOwnMauiAnimationHoldingTheCurrentValueStartedMidRunKeepsTheInterruptedRunFromReturningTheView(bool shouldCancelAnimationsFirst)
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var originalValue = OriginalValues.Single(original => original.Property == PeakProperty).Value;

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var restoreWrites = 0;
			var appTarget = double.NaN;
			try
			{
				Task<bool>? appRunTask = null;
				var runTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), () =>
				{
					appTarget = (double)view.GetValue(PeakProperty);
					view.PropertyChanged += CountOriginalValueWrites;

					if (shouldCancelAnimationsFirst)
					{
						view.CancelAnimations();
					}

					appRunTask = StartAppsMauiAnimation(view, appTarget);
				});
				Assert.NotNull(appRunTask);
				await Task.WhenAll(runTask, appRunTask).WaitAsync(waitTimeout);
			}
			finally
			{
				view.PropertyChanged -= CountOriginalValueWrites;
			}

			Assert.True(restoreWrites is 0, $"The interrupted run wrote the original value {restoreWrites} time(s) under the app's own .NET MAUI animation; it must leave the view to it.");
			var valueAtTheEnd = (double)view.GetValue(PeakProperty);
			Assert.True(Math.Abs(valueAtTheEnd - appTarget) <= peakTolerance, $"The view ended at {valueAtTheEnd}, expected the app's target {appTarget}.");

			void CountOriginalValueWrites(object? sender, PropertyChangedEventArgs e)
			{
				if (e.PropertyName == PeakProperty.PropertyName && (double)view.GetValue(PeakProperty) == originalValue)
				{
					restoreWrites++;
				}
			}
		});
	}

	[Fact]
	public async Task AnimationStartedAfterTheAppSetTheValueInTheSameTurnAsCancelAnimationsReturnsToTheAppsValue()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var originalValue = OriginalValues.Single(original => original.Property == PeakProperty).Value;
		// Outside the run's span, so no frame holds it: the run sees the app's write only as a change of value
		var appValue = originalValue - (PeakValue - originalValue) / 10;

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var interruptedRunTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), () =>
			{
				view.CancelAnimations();
				view.SetValue(PeakProperty, appValue);
			});
			await interruptedRunTask.WaitAsync(waitTimeout);

			var valueAfterInterruptedRun = (double)view.GetValue(PeakProperty);
			Assert.True(Math.Abs(valueAfterInterruptedRun - appValue) <= peakTolerance, $"The interrupted run left the view at {valueAfterInterruptedRun}; it must keep the value {appValue} the app set.");

			await CreateAnimation().Animate(view).WaitAsync(waitTimeout);

			var valueAfterSecondRun = (double)view.GetValue(PeakProperty);
			Assert.True(Math.Abs(valueAfterSecondRun - appValue) <= peakTolerance, $"The second run ended at {valueAfterSecondRun}; it must return to the value {appValue} the app set.");
		});
	}

	[Fact]
	public async Task CancelAnimationsMidRunThenTheAppSetsTheInterruptedValueTheNextRunReturnsToIt()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var originalValue = OriginalValues.Single(original => original.Property == PeakProperty).Value;

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var interruptedValue = double.NaN;
			var interruptedRunTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), () =>
			{
				interruptedValue = (double)view.GetValue(PeakProperty);
				view.CancelAnimations();
			});
			await interruptedRunTask.WaitAsync(waitTimeout);
			Assert.True(Math.Abs((double)view.GetValue(PeakProperty) - originalValue) <= peakTolerance, "CancelAnimations did not return the view to its original value.");

			view.SetValue(PeakProperty, interruptedValue);
			await CreateAnimation().Animate(view).WaitAsync(waitTimeout);

			var valueAfterNextRun = (double)view.GetValue(PeakProperty);
			Assert.True(Math.Abs(valueAfterNextRun - interruptedValue) <= peakTolerance, $"The next run ended at {valueAfterNextRun}; it must return to the value {interruptedValue} the app set.");

			view.SetValue(PeakProperty, originalValue);
			AssertAtOriginalValues(handler, view, OriginalValues, nativeStateAtRest, "after the app set the original value again");
		});
	}

	[Fact]
	public async Task AppsOwnMauiAnimationStartedAtTheInterruptedValueMakesTheNextRunReturnToThatValue()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var interruptedValue = double.NaN;
			Task<bool>? appRunTask = null;
			var interruptedRunTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), () =>
			{
				interruptedValue = (double)view.GetValue(PeakProperty);
				appRunTask = StartAppsMauiAnimation(view, interruptedValue);
			});
			Assert.NotNull(appRunTask);
			await Task.WhenAll(interruptedRunTask, appRunTask).WaitAsync(waitTimeout);

			await CreateAnimation().Animate(view).WaitAsync(waitTimeout);

			var valueAfterNextRun = (double)view.GetValue(PeakProperty);
			Assert.True(Math.Abs(valueAfterNextRun - interruptedValue) <= peakTolerance, $"The next run ended at {valueAfterNextRun}; it must return to the value {interruptedValue} the app's own animation left the view at.");
		});
	}

	[Fact]
	public async Task AnimationCancelledOffTheUIThreadWhoseAbortIsStillQueuedDoesNotAbortTheNewRun()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			using var cancellation = new CancellationTokenSource();
			Task? peakAgainTask = null;
			Task? secondRunTask = null;
			var firstRunTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view, cancellation.Token), () =>
			{
				peakAgainTask = WaitForPeakAsync(view);

				// This turn keeps the UI thread busy, so the abort that the pool thread's cancellation queues can only run after the new run took the handle
				var wasCancelled = Task.Run(cancellation.Cancel).Wait(waitTimeout);
				Assert.True(wasCancelled, "The pool thread did not cancel the token.");
				secondRunTask = CreateAnimation().Animate(view);
			});

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => firstRunTask.WaitAsync(waitTimeout));
			Assert.NotNull(secondRunTask);
			await secondRunTask.WaitAsync(waitTimeout);

			Assert.NotNull(peakAgainTask);
			var peakError = await Record.ExceptionAsync(() => peakAgainTask);
			Assert.True(peakError is null, "The new run did not reach its peak; the abort that the cancelled run queued stopped it.");
			AssertAtOriginalValues(handler, view, OriginalValues, nativeStateAtRest, "after the new run ended");
		});
	}

	[Fact]
	public async Task RunStartedByTheAppWhenAnotherRunsStartAbortsTheAppsOwnMauiAnimationReturnsTheViewToItsOriginalValues()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			Task? runStartedByTheAppTask = null;
			var appRunTask = StartAppsMauiAnimation(view, (double)view.GetValue(PeakProperty));
			var appCodeTask = appRunTask.ContinueWith(_ => runStartedByTheAppTask = CreateAnimation().Animate(view), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

			// The run's start aborts the app's animation, whose continuation starts a run inside that abort
			var runTask = CreateAnimation().Animate(view);
			Assert.True(runStartedByTheAppTask is not null, "The app's continuation did not run inside the abort of its animation.");

			await Task.WhenAll(runTask, appCodeTask, runStartedByTheAppTask).WaitAsync(waitTimeout);
			AssertAtOriginalValues(handler, view, OriginalValues, nativeStateAtRest, "after both runs ended");
		});
	}

	// .NET MAUI's finished step plays progress 1 again while it still holds the handle (AnimationWriteContract.md M10): writing the frame there would show it over the app's value,
	// and a run that the app's write starts would lose its animation when MAUI then removes the handle
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AppWriteInsideTheFinalFrameEndsAtTheAppsValueWithoutTheFrameWrittenAgain(bool shouldStartARunWhereTheAppsWriteLands)
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var originalValue = OriginalValues.Single(original => original.Property == PeakProperty).Value;
		var appsValue = originalValue + ((PeakValue - originalValue) / 2);
		var lastNotifiedValue = originalValue;
		var hasTheRunLeftTheValueOfTheFinalFrame = false;
		var hasTheAppWritten = false;
		var valuesAfterTheAppsWrite = new List<double>();
		Task? runStartedWhereTheAppsWriteLandedTask = null;
		view.PropertyChanged += WriteInsideTheFinalFrame;
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == PeakProperty.PropertyName ? (double)view.GetValue(PeakProperty) : lastNotifiedValue;

		await RunLoadedAsync(view, async (handler, _) =>
		{
			await CreateAnimation().Animate(view).WaitAsync(waitTimeout);
			Assert.True(hasTheAppWritten, $"No PropertyChanged showed the final frame's {ValueOfTheFinalFrame}.");

			if (shouldStartARunWhereTheAppsWriteLands)
			{
				Assert.NotNull(runStartedWhereTheAppsWriteLandedTask);
				await runStartedWhereTheAppsWriteLandedTask.WaitAsync(waitTimeout);
				Assert.True(valuesAfterTheAppsWrite.Exists(value => value != appsValue), $"The run started where the app's write landed never moved the view: it lost its animation. Values: {string.Join(", ", valuesAfterTheAppsWrite)}");
			}
			else
			{
				Assert.False(valuesAfterTheAppsWrite.Contains(ValueOfTheFinalFrame), $"The final frame's {ValueOfTheFinalFrame} was written again after the app's write. Values: {string.Join(", ", valuesAfterTheAppsWrite)}");
			}

			var moment = shouldStartARunWhereTheAppsWriteLands ? "after the app wrote inside the final frame and a run started where that write landed" : "after the app wrote inside the final frame";
			Assert.Equal(appsValue, (double)view.GetValue(PeakProperty), peakTolerance);
			Assert.Equal(lastNotifiedValue, (double)view.GetValue(PeakProperty));
			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} ({moment})");

			await WaitForTickerFramesAsync(view);
			Assert.Equal(appsValue, (double)view.GetValue(PeakProperty), peakTolerance);
			mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} (a few frames {moment})");
		});

		void WriteInsideTheFinalFrame(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName != PeakProperty.PropertyName)
			{
				return;
			}

			var value = (double)view.GetValue(PeakProperty);

			if (hasTheAppWritten)
			{
				valuesAfterTheAppsWrite.Add(value);

				if (shouldStartARunWhereTheAppsWriteLands && runStartedWhereTheAppsWriteLandedTask is null && value == appsValue)
				{
					runStartedWhereTheAppsWriteLandedTask = CreateAnimation().Animate(view);
				}

				return;
			}

			hasTheRunLeftTheValueOfTheFinalFrame |= value != ValueOfTheFinalFrame;

			if (hasTheRunLeftTheValueOfTheFinalFrame && value == ValueOfTheFinalFrame)
			{
				hasTheAppWritten = true;
				view.SetValue(PeakProperty, appsValue);
			}
		}
	}

	protected abstract Task<bool> StartAppsMauiAnimation(VisualElement view, double target);

	async Task RunWithAThrowingPropertyChangedHandlerAsync(bool shouldDisableSystemAnimations)
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);

		await RunLoadedAsync(view, async (handler, _) =>
		{
			if (shouldDisableSystemAnimations)
			{
				await DisableSystemAnimationsAsync(handler);
			}

			var hasThrown = false;
			var valueOfTheThrowingFrame = double.NaN;
			view.PropertyChanged += (_, e) =>
			{
				if (!hasThrown && e.PropertyName == PeakProperty.PropertyName)
				{
					hasThrown = true;
					valueOfTheThrowingFrame = (double)view.GetValue(PeakProperty);
					throw new InvalidOperationException("Thrown by a PropertyChanged handler inside a frame.");
				}
			};

			var runException = await Record.ExceptionAsync(() => CreateAnimation().Animate(view).WaitAsync(waitTimeout));

			Assert.True(hasThrown, "The handler never saw an animated write.");
			Assert.IsType<InvalidOperationException>(runException);
			Assert.False(view.AnimationIsRunning(MauiAnimationHandle), $"The failed run left {MauiAnimationHandle} running.");
			Assert.Equal(valueOfTheThrowingFrame, (double)view.GetValue(PeakProperty), peakTolerance);

			// .NET MAUI itself skips the platform update of a write whose PropertyChanged handler threw
			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} (after a PropertyChanged handler threw inside a frame)");

			await WaitForTickerFramesAsync(view);
			Assert.Equal(valueOfTheThrowingFrame, (double)view.GetValue(PeakProperty), peakTolerance);
			mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} (a few frames after a PropertyChanged handler threw inside a frame)");
		});
	}
}