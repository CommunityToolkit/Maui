using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using ToolkitDispatcherExtensions = CommunityToolkit.Maui.Core.Extensions.DispatcherExtensions;

namespace CommunityToolkit.Maui.Animations;

static class KeyframeAnimationExtensions
{
	// One handle for every keyframe animation: a view runs one at a time, so no run reads another run's keyframe values as the view's original values
	internal const string AnimationHandle = "CommunityToolkit.Maui.Animations.KeyframeAnimation";

	// A "To" animation that starts while a run animates one of its properties must stop that run, which the run's own handle cannot tell
	static readonly ConditionalWeakTable<VisualElement, RunningRun> runningRuns = new();

	internal static void StopRunAnimating(VisualElement view, BindableProperty property)
	{
		if (runningRuns.TryGetValue(view, out var run) && run.AnimatedProperties.Contains(property))
		{
			AnimatedWriteScope.AbortAnimation(view, AnimationHandle);
		}
	}

	public static async Task AnimateKeyframesAsync(this VisualElement view, IReadOnlyList<BindableProperty> animatedProperties,
		Func<KeyframeTarget, Animation> createKeyframes, uint length, Easing? easing, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();

		var animationEndedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var run = new RunningRun(animatedProperties);

		// The dispatch is not cancellable: a start that runs always leaves a run for the registration below to abort, so the view is never left mid-animation.
		// A token cancelled while the start waited skips it, because StartRun would stop an unrelated run and animate the view before anything could abort it.
		var wasCancelledBeforeStart = false;
		await ToolkitDispatcherExtensions.DispatchIfRequiredAsync(view.Dispatcher, () =>
		{
			if (token.IsCancellationRequested)
			{
				wasCancelledBeforeStart = true;
				return;
			}

			StartRun(view, run, createKeyframes, length, easing, animationEndedSource);
		}, CancellationToken.None);

		if (wasCancelledBeforeStart)
		{
			token.ThrowIfCancellationRequested();
		}

		await using (token.Register(() => AbortOnDispatcher(view, run)))
		{
			await animationEndedSource.Task;
		}

		// Cancelled before its Task ended, the run ends as canceled even once it played to its end
		token.ThrowIfCancellationRequested();
	}

	static void StartRun(VisualElement view, RunningRun run, Func<KeyframeTarget, Animation> createKeyframes, uint length, Easing? easing, TaskCompletionSource animationEndedSource)
	{
		var animatedProperties = run.AnimatedProperties;

		// .NET MAUI's own animations play a null Easing linearly
		var progressEasing = easing ?? Easing.Linear;

		// Aborting the running keyframe animation returns the view to its underlying values before this run reads them.
		// A "To" animation that outlives this run would otherwise finish at its target after this run restored the view
		AnimatedWriteScope.Run(() =>
		{
			view.AbortAnimation(AnimationHandle);

			foreach (var property in animatedProperties)
			{
				AbortToAnimation(view, property);
			}
		});

		StopTheToolkitsToAnimationsStartedInsideTheAborts(view, animatedProperties);

		// The trackers, not the current values, know the original values while an animation of the same property, such as a ScaleAnimation, runs or was interrupted
		var trackers = new AnimatedPropertyTracker[animatedProperties.Count];
		var animationIds = new int[animatedProperties.Count];
		var originalValues = new Dictionary<BindableProperty, double>(animatedProperties.Count);
		for (var i = 0; i < animatedProperties.Count; i++)
		{
			trackers[i] = AnimatedPropertyTracker.GetOrCreate(view, animatedProperties[i]);
			(animationIds[i], originalValues[animatedProperties[i]]) = trackers[i].StartAnimationAndGetOriginalValue((double)view.GetValue(animatedProperties[i]));
		}

		List<BindableProperty>? propertiesTakenOverByTheApp = null;
		Exception? frameException = null;

		// MAUI plays the first step inside Commit, and with the system's animations off also the last frame and the finished callback;
		// an abort there would leave Commit to start an animation that no run owns
		var isCommitting = true;
		var target = new KeyframeTarget(view, animatedProperties, originalValues, TryAbortRunWithException);

		try
		{
			var playKeyframes = createKeyframes(target).GetCallback();

			// Recorded only now: a write in createKeyframes, such as Swing's anchor, runs PropertyChanged handlers that can start a run, which the Commit below aborts
			runningRuns.AddOrUpdate(view, run);

			// MAUI's finished step plays the step again at progress 1 while it still holds the handle and then removes the handle,
			// so a run started from a PropertyChanged of that write would lose its animation
			var hasPlayedTheLastFrame = false;

			new Animation(progress =>
			{
				if (frameException is not null || hasPlayedTheLastFrame)
				{
					return;
				}

				hasPlayedTheLastFrame = progress >= 1;

				// The frame is the outermost write, so the run settles only after the catch below recorded a handler's exception
				using var scope = AnimatedWriteScope.Enter();

				if (!isCommitting && TryFindPropertiesTakenOverByTheApp(view, animatedProperties, out var propertiesTakenOver))
				{
					propertiesTakenOverByTheApp = propertiesTakenOver;
					AnimatedWriteScope.AbortAnimation(view, AnimationHandle);
					return;
				}

				// MAUI's frame callback has no catch, so a throwing PropertyChanged handler would reach its ticker and crash the app instead of faulting the run's Task
				try
				{
					// Eased here, not by Commit: MAUI's finished step plays progress 1 uneased, which with an Ease(1) below 1 is another frame
					playKeyframes(progressEasing.Ease(progress));
				}
				catch (Exception exception)
				{
					if (!TryAbortRunWithException(exception))
					{
						throw;
					}
				}
			}).Commit(view, AnimationHandle, 16, length, Easing.Linear, (_, _) =>
			{
				// MAUI's finished step still calls this when the step it played first ended the run
				if (run.HasMauisAnimationEnded)
				{
					return;
				}

				run.HasMauisAnimationEnded = true;

				// Before any restore write: a keyframe or composer still writing would move the view off the restored value
				target.StopWriting();

				// Who took over and what the view would show without the run are known only once the write or abort that ended the run returned
				AnimatedWriteScope.SettleAfterTheOutermostScope(() =>
				{
					var runThatTookOver = GetRunThatTookOver(view, run);
					EndRun(view, run);

					// Runs inside MAUI's ticker or inside the code that ended the run, neither of which may see a throwing PropertyChanged handler: the run's Task faults instead
					try
					{
						ReturnToUnderlyingValues(view, animatedProperties, trackers, animationIds, runThatTookOver, propertiesTakenOverByTheApp);

						if (frameException is not null)
						{
							animationEndedSource.TrySetException(frameException);
						}
						else
						{
							animationEndedSource.TrySetResult();
						}
					}
					catch (Exception exception)
					{
						animationEndedSource.TrySetException(frameException ?? exception);
					}
				});
			});
			isCommitting = false;

			if (frameException is not null && !run.HasMauisAnimationEnded)
			{
				AnimatedWriteScope.AbortAnimation(view, AnimationHandle);
			}
		}
		catch
		{
			// createKeyframes may have moved an anchor, and Commit throws ArgumentException for a view without an IAnimationManager.
			// With animations disabled, Commit runs the finished callback itself, which has already restored the view
			if (!animationEndedSource.Task.IsCompleted)
			{
				target.StopWriting();
				var runThatTookOver = GetRunThatTookOver(view, run);
				EndRun(view, run);
				ReturnToUnderlyingValues(view, animatedProperties, trackers, animationIds, runThatTookOver, propertiesTakenOverByTheApp);
			}

			throw;
		}

		// A handler that ended the run before it threw leaves no Task to fault, so its exception goes on to MAUI as it would without the run
		bool TryAbortRunWithException(Exception exception)
		{
			if (animationEndedSource.Task.IsCompleted)
			{
				return false;
			}

			frameException ??= exception;

			if (!isCommitting && !run.HasMauisAnimationEnded)
			{
				AnimatedWriteScope.AbortAnimation(view, AnimationHandle);
			}

			return true;
		}
	}

	// The restore of the run aborted above settles only as those aborts return, and app code continues inside them, so either can start a ScaleAnimation or RotateAnimation
	// of these properties, which this run stops as one that ran before (AnimationWriteContract.md, Stopped). The app's own .NET MAUI animation started there takes the property
	// over in the first frame instead
	static void StopTheToolkitsToAnimationsStartedInsideTheAborts(VisualElement view, IReadOnlyList<BindableProperty> animatedProperties)
	{
		foreach (var property in animatedProperties)
		{
			var tracker = AnimatedPropertyTracker.GetOrCreate(view, property);

			// A To run whose token was cancelled off the UI thread restores the view when this stops it, and that restore can start one more
			while (tracker.IsTheToolkitsToAnimationRunning && GetToAnimationHandle(property) is string handle && view.AnimationIsRunning(handle))
			{
				AnimatedWriteScope.AbortAnimation(view, handle);
			}
		}
	}

	// The app's own ScaleToAsync or RotateToAsync that started during the run usually ticks after it, so it hides the run, which would then undo it when it restores the view.
	// The handle, not the value, tells it apart from a direct write, which the run keeps overwriting as before
	static bool TryFindPropertiesTakenOverByTheApp(VisualElement view, IReadOnlyList<BindableProperty> animatedProperties, [NotNullWhen(true)] out List<BindableProperty>? propertiesTakenOverByTheApp)
	{
		propertiesTakenOverByTheApp = null;

		foreach (var property in animatedProperties)
		{
			if (GetToAnimationHandle(property) is string handle && view.AnimationIsRunning(handle))
			{
				propertiesTakenOverByTheApp ??= [];
				propertiesTakenOverByTheApp.Add(property);
			}
		}

		return propertiesTakenOverByTheApp is not null;
	}

	// App code that runs while the next run starts, such as the continuation of an aborted To animation, can start a run that the next run's Commit aborts after it recorded itself
	static void EndRun(VisualElement view, RunningRun run)
	{
		if (runningRuns.TryGetValue(view, out var currentRun) && ReferenceEquals(currentRun, run))
		{
			runningRuns.Remove(view);
		}
	}

	static RunningRun? GetRunThatTookOver(VisualElement view, RunningRun run) =>
		runningRuns.TryGetValue(view, out var currentRun) && !ReferenceEquals(currentRun, run) ? currentRun : null;

	static void AbortToAnimation(VisualElement view, BindableProperty property)
	{
		var handle = GetToAnimationHandle(property);

		if (handle is not null)
		{
			view.AbortAnimation(handle);
		}
	}

	static string? GetToAnimationHandle(BindableProperty property)
	{
		if (property == VisualElement.RotationProperty)
		{
			return nameof(Microsoft.Maui.Controls.ViewExtensions.RotateToAsync);
		}

		if (property == VisualElement.ScaleProperty)
		{
			return nameof(Microsoft.Maui.Controls.ViewExtensions.ScaleToAsync);
		}

		if (property == VisualElement.ScaleXProperty)
		{
			return nameof(Microsoft.Maui.Controls.ViewExtensions.ScaleXToAsync);
		}

		if (property == VisualElement.ScaleYProperty)
		{
			return nameof(Microsoft.Maui.Controls.ViewExtensions.ScaleYToAsync);
		}

		// TranslateToAsync drives both axes in one handle, so aborting it for one axis would strand the other axis mid-way
		return null;
	}

	static void ReturnToUnderlyingValues(VisualElement view, IReadOnlyList<BindableProperty> animatedProperties, AnimatedPropertyTracker[] trackers, int[] animationIds, RunningRun? runThatTookOver, IReadOnlyList<BindableProperty>? propertiesTakenOverByTheApp)
	{
		// A throwing PropertyChanged handler must not leave later properties unrestored, or any tracker with a stale original value
		ExceptionDispatchInfo? firstException = null;

		for (var i = 0; i < animatedProperties.Count; i++)
		{
			try
			{
				// The app's animation owns the value now, so the next animation of the property starts from where the app leaves it, even from the value this run reached
				if (propertiesTakenOverByTheApp?.Contains(animatedProperties[i]) is true)
				{
					trackers[i].EndAnimation(animationIds[i], (double)view.GetValue(animatedProperties[i]));
					trackers[i].RecordHandOverToApp(animationIds[i]);
				}

				// A run that took over the property returns it when it ends; returning it now would undo what that run's start already set, such as Swing's anchor.
				// A seeker that started inside this run's start takes over the handle with an earlier tracker id
				else if (!trackers[i].HasALaterRunTakenOver(animationIds[i]) && runThatTookOver?.AnimatedProperties.Contains(animatedProperties[i]) is not true)
				{
					trackers[i].TryReturnToUnderlyingValue();
				}
			}
			catch (Exception exception)
			{
				firstException ??= ExceptionDispatchInfo.Capture(exception);
			}
			finally
			{
				trackers[i].EndAnimation(animationIds[i], (double)view.GetValue(animatedProperties[i]));
			}
		}

		firstException?.Throw();
	}

	// Dispatch returns false only for a dispatcher that takes no more work (app closing), which leaves no animation to stop
	static void AbortOnDispatcher(VisualElement view, RunningRun run)
	{
		var dispatcher = view.Dispatcher;

		if (dispatcher.IsDispatchRequired)
		{
			dispatcher.Dispatch(() => AbortIfRunning(view, run));
		}
		else
		{
			AbortIfRunning(view, run);
		}
	}

	static void AbortIfRunning(VisualElement view, RunningRun run)
	{
		// Once this run's animation ended the handle may belong to a newer run, which this token must not stop, even before this run settled
		if (!run.HasMauisAnimationEnded)
		{
			AnimatedWriteScope.AbortAnimation(view, AnimationHandle);
		}
	}

	sealed class RunningRun(IReadOnlyList<BindableProperty> animatedProperties)
	{
		public IReadOnlyList<BindableProperty> AnimatedProperties { get; } = animatedProperties;

		public bool HasMauisAnimationEnded { get; set; }
	}
}