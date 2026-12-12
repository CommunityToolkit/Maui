using ToolkitDispatcherExtensions = CommunityToolkit.Maui.Core.Extensions.DispatcherExtensions;

namespace CommunityToolkit.Maui.Animations.Engine;

static class ValueAnimation
{
	// Leaves a local value, as .NET MAUI's To methods do: state-driven animations keep .NET MAUI's write semantics.
	// A later call under the same handle takes over from the value this one reached
	public static Task AnimateToAsync(VisualElement view, BindableProperty property, string animationHandle, double targetValue, uint length, Easing? easing, ValueAnimationEndpointMode endpointMode, CancellationToken token)
	{
		ArgumentNullException.ThrowIfNull(view);
		ArgumentNullException.ThrowIfNull(property);
		ArgumentException.ThrowIfNullOrEmpty(animationHandle);

		if (property.ReturnType != typeof(double))
		{
			throw new ArgumentException($"{property.PropertyName} is not a double property.", nameof(property));
		}

		// Every step would be skipped, so the view would never move
		if (!double.IsFinite(targetValue))
		{
			throw new ArgumentOutOfRangeException(nameof(targetValue), targetValue, "The target must be a finite number.");
		}

		return AnimateOnDispatcherAsync(view, property, animationHandle, targetValue, length, easing, endpointMode, token);
	}

	// Dispatch returns false only for a dispatcher that takes no more work (app closing), which leaves no animation to stop
	public static void AbortAnimationOnDispatcher(VisualElement view, string animationHandle, Func<bool> hasAnimationEnded)
	{
		var dispatcher = view.Dispatcher;

		if (dispatcher.IsDispatchRequired)
		{
			dispatcher.Dispatch(() => AbortIfAnimationIsRunning(view, animationHandle, hasAnimationEnded));
		}
		else
		{
			AbortIfAnimationIsRunning(view, animationHandle, hasAnimationEnded);
		}
	}

	static void AbortIfAnimationIsRunning(VisualElement view, string animationHandle, Func<bool> hasAnimationEnded)
	{
		if (!hasAnimationEnded())
		{
			AnimatedWriteScope.AbortAnimation(view, animationHandle);
		}
	}

	// Started off the dispatcher's thread, every await would continue on the thread pool and write the view's properties there.
	// An async method, not DispatchAsync(Func<Task>): that overload turns a cancellation into a fault and never completes when the dispatcher refuses the work.
	// The token stays out of the dispatch: AnimateAsync checks it, so a cancelled call ends as canceled, and the returned Task never ends before the animation it started
	static async Task AnimateOnDispatcherAsync(VisualElement view, BindableProperty property, string animationHandle, double targetValue, uint length, Easing? easing, ValueAnimationEndpointMode endpointMode, CancellationToken token)
	{
		var animationTask = Task.CompletedTask;
		await ToolkitDispatcherExtensions.DispatchIfRequiredAsync(view.Dispatcher, () => animationTask = AnimateAsync(view, property, animationHandle, targetValue, length, easing, endpointMode, token), CancellationToken.None);
		await animationTask;
	}

	static async Task AnimateAsync(VisualElement view, BindableProperty property, string animationHandle, double targetValue, uint length, Easing? easing, ValueAnimationEndpointMode endpointMode, CancellationToken token)
	{
		// A call whose token is already cancelled must leave the running animation alone
		token.ThrowIfCancellationRequested();

		// Inside a scope, as everywhere the toolkit aborts an animation (AnimatedWriteScope explains why)
		AnimatedWriteScope.AbortAnimation(view, animationHandle);

		var startValue = (double)view.GetValue(property);
		var animationEasing = easing ?? Easing.Linear;

		// Continues inline once the abort or write that ended the animation returned, so the caller resumes before whatever replaces the animation starts
		var animationEndedSource = new TaskCompletionSource();
		Exception? frameException = null;

		// Once MAUI's animation ended, whatever ended it, the handle may belong to a newer animation, which nothing here may stop
		var hasMauisAnimationEnded = false;

		// With the system's animations off, every frame and the finished callback run inside Commit, which must not see an abort
		var isCommitting = true;

		// MAUI's finished step writes the last frame again while it still holds the handle
		var hasWrittenTheLastFrame = false;

		// .NET MAUI's Animate(name, callback, start, end, easing) writes the start uneased when it commits, whatever the Easing returns for 0
		var hasWrittenTheFirstFrame = false;

		new Microsoft.Maui.Controls.Animation(progress =>
		{
			if (!hasWrittenTheLastFrame)
			{
				hasWrittenTheLastFrame = progress >= 1;
				WriteFrameAt(progress);
			}
		}).Commit(view, animationHandle, 16, length, finished: (_, _) =>
		{
			hasMauisAnimationEnded = true;

			// A PropertyChanged handler can still throw in the write that ended the animation, and that exception faults the animation
			AnimatedWriteScope.SettleAfterTheOutermostScope(() =>
			{
				if (frameException is not null)
				{
					animationEndedSource.TrySetException(frameException);
				}
				else
				{
					animationEndedSource.TrySetResult();
				}
			});
		});

		isCommitting = false;

		if (frameException is not null && !hasMauisAnimationEnded)
		{
			AnimatedWriteScope.AbortAnimation(view, animationHandle);
		}

		// Not passed to MAUI, which queues AbortAnimation(handle) for a token cancelled off the UI thread, when a newer animation can own the handle.
		// MAUI's animation starts first, so that a token cancelled meanwhile aborts it
		await using (token.Register(() => AbortAnimationOnDispatcher(view, animationHandle, () => hasMauisAnimationEnded)))
		{
			await animationEndedSource.Task;
		}

		// Cancelled before its Task ended, the animation ends as canceled even once it reached its target
		token.ThrowIfCancellationRequested();

		void WriteFrameAt(double progress)
		{
			if (frameException is not null)
			{
				return;
			}

			// The frame is the outermost write, so the animation settles only after the catch below recorded a handler's exception
			using var scope = AnimatedWriteScope.Enter();

			// A plain catch, not a filter: filters run before the handler's own finally blocks. The Easing is app code that runs in the frame, as a handler does
			try
			{
				var value = endpointMode switch
				{
					ValueAnimationEndpointMode.Exact when progress >= 1 => targetValue,
					ValueAnimationEndpointMode.Exact when !hasWrittenTheFirstFrame => startValue,
					ValueAnimationEndpointMode.Exact or ValueAnimationEndpointMode.Eased => startValue + ((targetValue - startValue) * animationEasing.Ease(progress))
				};
				hasWrittenTheFirstFrame = true;

				// A 0 ms animation on Android reports a NaN progress, and an Easing can return NaN or an infinity (AnimationWriteContract.md P0-e)
				if (double.IsFinite(value))
				{
					view.SetValue(property, value);
				}
			}
			catch (Exception exception)
			{
				if (animationEndedSource.Task.IsCompleted)
				{
					throw;
				}

				frameException = exception;

				if (!isCommitting && !hasMauisAnimationEnded)
				{
					AnimatedWriteScope.AbortAnimation(view, animationHandle);
				}
			}
		}
	}
}