using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using ToolkitDispatcherExtensions = CommunityToolkit.Maui.Core.Extensions.DispatcherExtensions;

namespace CommunityToolkit.Maui.Animations;

readonly record struct KeyframeRunSettings(uint Length, Easing? Easing, Func<KeyframeTarget, Animation> CreateKeyframes);

static class KeyframeAnimationExtensions
{
	// One handle for every keyframe animation: a view runs one at a time, so no run reads another run's keyframe values as the view's original values
	internal const string AnimationHandle = "CommunityToolkit.Maui.Animations.KeyframeAnimation";

	// A Fade, Scale or Rotate run that starts while a keyframe animation animates one of its properties must stop that keyframe animation, which the shared keyframe handle alone cannot tell
	static readonly ConditionalWeakTable<VisualElement, RunningRun> runningRuns = new();

	public static Task AnimateKeyframesAsync(this VisualElement view, IReadOnlyList<BindableProperty> animatedProperties,
		Func<KeyframeRunSettings> readRunSettings, CancellationToken token)
	{
		// A BindableObject's values are not thread-safe, so off the UI thread the settings are read where the run starts.
		// On it they are read at the call, so a setting that is not valid throws there, as an invalid argument does.
		if (view.Dispatcher.IsDispatchRequired)
		{
			return AnimateKeyframesCoreAsync(view, animatedProperties, readRunSettings, token);
		}

		var runSettings = readRunSettings();

		return AnimateKeyframesCoreAsync(view, animatedProperties, () => runSettings, token);
	}

	internal static void StopRunAnimating(VisualElement view, BindableProperty property)
	{
		if (runningRuns.TryGetValue(view, out var run) && run.AnimatedProperties.Contains(property))
		{
			AnimatedWriteScope.AbortAnimation(view, AnimationHandle);
		}
	}

	static async Task AnimateKeyframesCoreAsync(VisualElement view, IReadOnlyList<BindableProperty> animatedProperties,
		Func<KeyframeRunSettings> readRunSettings, CancellationToken token)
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

			StartRun(view, run, readRunSettings(), animationEndedSource);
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

	static void StartRun(VisualElement view, RunningRun run, KeyframeRunSettings runSettings, TaskCompletionSource animationEndedSource)
	{
		var animatedProperties = run.AnimatedProperties;

		// .NET MAUI's own animations play a null Easing linearly
		var progressEasing = runSettings.Easing ?? Easing.Linear;

		// Aborting the running keyframe animation returns the view to its underlying values before this run reads them.
		// A .NET MAUI animation of these properties, the app's own or a ScaleAnimation's or RotateAnimation's, that outlives this run would otherwise finish at its target after this run restored the view
		AnimatedWriteScope.Run(() =>
		{
			view.AbortAnimation(AnimationHandle);

			foreach (var property in animatedProperties)
			{
				AbortTheMauiAnimationOf(view, property);
			}
		});

		StopTheToolkitsScaleAndRotateRunsStartedInsideTheAborts(view, animatedProperties);

		// The trackers, not the current values, know the original values while an animation of the same property, such as a ScaleAnimation, runs or was interrupted
		var trackers = new AnimatedPropertyTracker[animatedProperties.Count];
		var animationIds = new int[animatedProperties.Count];
		var originalValues = new Dictionary<BindableProperty, double>(animatedProperties.Count);
		for (var i = 0; i < animatedProperties.Count; i++)
		{
			trackers[i] = AnimatedPropertyTracker.GetOrCreate(view, animatedProperties[i]);
			(animationIds[i], originalValues[animatedProperties[i]]) = trackers[i].StartAnimationAndGetOriginalValue((double)view.GetValue(animatedProperties[i]));
		}

		List<BindableProperty>? propertiesTheAppAnimates = null;
		Exception? frameException = null;

		// MAUI plays the first step inside Commit, and with the system's animations off also the last frame and the finished callback;
		// an abort there would leave Commit to start an animation that no run owns
		var isCommitting = true;
		var target = new KeyframeTarget(view, animatedProperties, originalValues, TryAbortRunWithException);

		try
		{
			var playKeyframes = runSettings.CreateKeyframes(target).GetCallback();

			// Recorded only now: a write in CreateKeyframes, such as Swing's anchor, runs PropertyChanged handlers that can start a run, which the Commit below aborts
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

				if (!isCommitting && TryFindPropertiesTheAppAnimates(view, animatedProperties, out var propertiesTheAppAnimatesNow))
				{
					propertiesTheAppAnimates = propertiesTheAppAnimatesNow;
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
			}).Commit(view, AnimationHandle, 16, runSettings.Length, Easing.Linear, (_, _) =>
			{
				// MAUI's finished step still calls this when the step it played first ended the run
				if (run.HasMauisAnimationEnded)
				{
					return;
				}

				run.HasMauisAnimationEnded = true;

				// Before any restore write: a keyframe or composer still writing would move the view off the restored value
				target.StopWriting();

				// Which run replaced this one and what the view would show without the run are known only once the write or abort that ended the run returned
				AnimatedWriteScope.SettleAfterTheOutermostScope(() =>
				{
					var runThatReplacedIt = GetRunThatReplacedIt(view, run);
					EndRun(view, run);

					// Runs inside MAUI's ticker or inside the code that ended the run, neither of which may see a throwing PropertyChanged handler: the run's Task faults instead
					try
					{
						ReturnToUnderlyingValues(view, animatedProperties, trackers, animationIds, runThatReplacedIt, propertiesTheAppAnimates);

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
			// CreateKeyframes may have moved an anchor, and Commit throws ArgumentException for a view without an IAnimationManager.
			// With animations disabled, Commit runs the finished callback itself, which has already restored the view
			if (!animationEndedSource.Task.IsCompleted)
			{
				target.StopWriting();
				var runThatReplacedIt = GetRunThatReplacedIt(view, run);
				EndRun(view, run);
				ReturnToUnderlyingValues(view, animatedProperties, trackers, animationIds, runThatReplacedIt, propertiesTheAppAnimates);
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

	// A replaced run settles, and app code continues, inside these aborts, so either can start a ScaleAnimation or RotateAnimation
	// this run must stop (AnimationWriteContract.md, Stopped)
	static void StopTheToolkitsScaleAndRotateRunsStartedInsideTheAborts(VisualElement view, IReadOnlyList<BindableProperty> animatedProperties)
	{
		foreach (var property in animatedProperties)
		{
			var tracker = AnimatedPropertyTracker.GetOrCreate(view, property);

			// A ScaleAnimation or RotateAnimation run whose token was cancelled off the UI thread restores the view when this stops it, and that restore can start one more
			while (tracker.IsTheToolkitsFadeScaleOrRotateAnimationRunning && GetMauiAnimationHandle(property) is string handle && view.AnimationIsRunning(handle))
			{
				AnimatedWriteScope.AbortAnimation(view, handle);
			}
		}
	}

	// The app's own ScaleToAsync or RotateToAsync that started during the run usually ticks after it, so it hides the run, which would then undo it when it restores the view.
	// The handle, not the value, tells it apart from a direct write, which the run keeps overwriting as before
	static bool TryFindPropertiesTheAppAnimates(VisualElement view, IReadOnlyList<BindableProperty> animatedProperties, [NotNullWhen(true)] out List<BindableProperty>? propertiesTheAppAnimates)
	{
		propertiesTheAppAnimates = null;

		foreach (var property in animatedProperties)
		{
			if (GetMauiAnimationHandle(property) is string handle && view.AnimationIsRunning(handle))
			{
				propertiesTheAppAnimates ??= [];
				propertiesTheAppAnimates.Add(property);
			}
		}

		return propertiesTheAppAnimates is not null;
	}

	// App code that runs while the next run starts, such as the app's code after an aborted ScaleToAsync, can start a run that the next run's Commit aborts after it recorded itself
	static void EndRun(VisualElement view, RunningRun run)
	{
		if (runningRuns.TryGetValue(view, out var currentRun) && ReferenceEquals(currentRun, run))
		{
			runningRuns.Remove(view);
		}
	}

	static RunningRun? GetRunThatReplacedIt(VisualElement view, RunningRun run) =>
		runningRuns.TryGetValue(view, out var currentRun) && !ReferenceEquals(currentRun, run) ? currentRun : null;

	static void AbortTheMauiAnimationOf(VisualElement view, BindableProperty property)
	{
		var handle = GetMauiAnimationHandle(property);

		if (handle is not null)
		{
			view.AbortAnimation(handle);
		}
	}

	static string? GetMauiAnimationHandle(BindableProperty property)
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

	static void ReturnToUnderlyingValues(VisualElement view, IReadOnlyList<BindableProperty> animatedProperties, AnimatedPropertyTracker[] trackers, int[] animationIds, RunningRun? runThatReplacedIt, IReadOnlyList<BindableProperty>? propertiesTheAppAnimates)
	{
		// A throwing PropertyChanged handler must not leave later properties unrestored, or any tracker with a stale original value
		ExceptionDispatchInfo? firstException = null;

		for (var i = 0; i < animatedProperties.Count; i++)
		{
			try
			{
				// The app's animation owns the value now, so the next animation of the property starts from where the app leaves it, even from the value this run reached
				if (propertiesTheAppAnimates?.Contains(animatedProperties[i]) is true)
				{
					trackers[i].EndAnimation(animationIds[i], (double)view.GetValue(animatedProperties[i]));
					trackers[i].RecordHandOverToApp(animationIds[i]);
				}

				// A run that replaced this one on the property returns it when it ends; returning it now would undo what that run's start already set, such as Swing's anchor.
				// A keyframe animation that started inside this run's start gets the handle with an earlier tracker id
				else if (!trackers[i].HasALaterRunReplacedIt(animationIds[i]) && runThatReplacedIt?.AnimatedProperties.Contains(animatedProperties[i]) is not true)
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