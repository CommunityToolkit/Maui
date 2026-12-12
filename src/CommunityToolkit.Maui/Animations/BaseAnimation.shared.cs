using CommunityToolkit.Maui.Core;
using Microsoft.Maui.Animations;
using ToolkitDispatcherExtensions = CommunityToolkit.Maui.Core.Extensions.DispatcherExtensions;

namespace CommunityToolkit.Maui.Animations;
/// <summary>
/// Abstract class for animation types to inherit.
/// </summary>
/// <typeparam name="TAnimatable">The type of element that the animation animates, such as <see cref="VisualElement"/>.</typeparam>
/// <remarks>
/// To create your own animation, derive from <see cref="BaseAnimation"/> and override <see cref="Animate"/>.
/// A custom animation does not get the behavior that the Toolkit's animations share, such as returning the view to its original values when it is cancelled: see <see href="https://learn.microsoft.com/dotnet/communitytoolkit/maui/animations/#behavior-shared-by-the-toolkits-animations">Behavior shared by the Toolkit's animations</see>.
/// </remarks>
/// <param name="defaultLength">The default time, in milliseconds, over which to animate the transition</param>
public abstract partial class BaseAnimation<TAnimatable>(uint defaultLength = BaseAnimationDefaults.Length) : BindableObject where TAnimatable : IAnimatable
{
	readonly uint defaultLength = defaultLength;

	/// <summary>
	/// Gets or sets the time, in milliseconds, over which to animate the transition.
	/// </summary>
	/// <remarks>
	/// At a Length of 0, the Toolkit's animations end at once, with the view at its original values.
	/// The default depends on the animation, for example 300 for <see cref="FadeAnimation"/>; each Toolkit animation's remarks give its default.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.OneWay, DefaultValueCreatorMethodName = nameof(CreateLengthDefaultValue))]
	public partial uint Length { get; set; }

	/// <summary>
	/// Gets or sets the easing function to use for the animation
	/// </summary>
	/// <remarks>
	/// The default is <see cref="Easing.Linear"/>.
	/// The Toolkit's animations play a <see langword="null"/> easing linearly, as .NET MAUI's own animations do.
	/// In the Toolkit's animations, an exception that the easing throws faults the <see cref="Task"/> that <see cref="Animate"/> returns.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.OneWay)]
	public partial Easing Easing { get; set; } = BaseAnimationDefaults.Easing;

	/// <summary>
	/// Performs the animation on the View
	/// </summary>
	/// <param name="view">The view to perform the animation on.</param>
	/// <param name="token">A token that stops the animation when it is cancelled.</param>
	/// <remarks>
	/// The Toolkit's animations can be called from any thread: each run starts on the view's dispatcher and reads its settings, such as <see cref="Length"/> and <see cref="Easing"/>, once when it starts, so a change during a run applies to the next run.
	/// With the system's animations turned off, for example Reduce Motion on iOS, they complete at once and leave the view at its original values.
	/// </remarks>
	public abstract Task Animate(TAnimatable view, CancellationToken token = default);

	// A NaN or infinite value would be written into the platform view's transform on every frame
	private protected static bool IsFinite(BindableObject bindable, object value) => value is double number && double.IsFinite(number);

	static object CreateLengthDefaultValue(BindableObject bindable) => ((BaseAnimation<TAnimatable>)bindable).defaultLength;
}

/// <inheritdoc/>
/// <summary>
/// Base class for animations of a <see cref="VisualElement"/>, such as the Toolkit's <see cref="FadeAnimation"/>. Derive from it to create your own animation.
/// </summary>
/// <param name="defaultLength">The default time, in milliseconds, over which to animate the transition</param>
public abstract class BaseAnimation(uint defaultLength = BaseAnimationDefaults.Length) : BaseAnimation<VisualElement>(defaultLength)
{
	// App code after an aborted animation's await runs inside this abort and can start a run; MAUI's abort loop ends that run here, before this run takes the newest tracker id.
	// StopRunAnimating comes second so it also stops a keyframe animation that code started.
	private protected static void StopAnimationsOf(VisualElement view, BindableProperty property, string animationHandle) => AnimatedWriteScope.Run(() =>
	{
		view.AbortAnimation(animationHandle);
		KeyframeAnimationExtensions.StopRunAnimating(view, property);
	});

	// Returns false when this animation was interrupted (another animation replaced it, or CancelAnimations stopped it), which ends the run: the rest of the run would interrupt whatever replaced it.
	private protected static async Task<bool> TryAnimateAndRestoreIfStoppedAsync(VisualElement view, BindableProperty property, AnimatedPropertyTracker tracker, string animationHandle, int animationId, double targetValue, uint length, Easing? easing, CancellationToken token)
	{
		bool wasAborted;

		try
		{
			wasAborted = await AnimateToAsync(view, tracker, animationHandle, targetValue, length, easing, token);
		}
		catch
		{
			await ReturnToUnderlyingValueAfterAFailureAsync(tracker, animationId);
			throw;
		}

		if (!wasAborted)
		{
			return true;
		}

		// A cancelled animation has no successor to return the view, except the app's own animation that got the handle as it cancelled
		if (token.IsCancellationRequested)
		{
			if (view.AnimationIsRunning(animationHandle))
			{
				tracker.EndAnimation(animationId, (double)view.GetValue(property));
				tracker.RecordHandOverToApp(animationId);
			}
			else
			{
				await ReturnToUnderlyingValueIfLatestAsync(tracker, animationId);
			}

			token.ThrowIfCancellationRequested();
		}

		// With the system's animations off, also when they were switched off during this animation, MAUI jumps the animation to its end and reports it as aborted
		if (!AreSystemAnimationsOn(view))
		{
			return true;
		}

		// Ending the run before the yield lets a value the app sets in this turn become the next run's original
		tracker.EndAnimation(animationId, (double)view.GetValue(property));

		// The abort (CancelAnimations, a new run, a keyframe animation) resumes this method before whatever replaced this animation starts in the same turn
		await Task.Yield();

		if (tracker.IsLatest(animationId))
		{
			// The tracker sees only the toolkit's runs; the app's own FadeToAsync, ScaleToAsync, RotateToAsync, RotateYToAsync or RotateXToAsync holds the handle
			if (view.AnimationIsRunning(animationHandle))
			{
				tracker.RecordHandOverToApp(animationId);
			}
			else
			{
				tracker.TryReturnToUnderlyingValue();
			}
		}

		// Cancelled before its Task ended, the run ends as canceled even after something replaced it
		token.ThrowIfCancellationRequested();

		return false;
	}

	// Cancelled before its Task ended, the run ends as canceled even once it played to its end
	private protected static async Task ReturnToUnderlyingValueAtTheNaturalEndAsync(AnimatedPropertyTracker tracker, int animationId, CancellationToken token)
	{
		await ReturnToUnderlyingValueIfLatestAsync(tracker, animationId);
		token.ThrowIfCancellationRequested();
	}

	// Inside a write of the property or an abort, the run settles once the outermost of them returned, so its Task never ends with the property's writes still queued
	private protected static async Task ReturnToUnderlyingValueIfLatestAsync(AnimatedPropertyTracker tracker, int animationId)
	{
		await AnimatedWriteScope.WhenTheOutermostScopeEndsAsync();

		// Queued behind a write that the toolkit does not own, the value lands only once that write returns
		if (tracker.IsLatest(animationId) && !tracker.TryReturnToUnderlyingValue())
		{
			await Task.Yield();
		}
	}

	// Started off the dispatcher's thread, every await would continue on the thread pool and write the view's properties there.
	// An async method, not DispatchAsync(Func<Task>): that overload turns a cancellation into a fault and never completes when the dispatcher refuses the work
	private protected static async Task AnimateOnDispatcherAsync(VisualElement view, Func<Task> animate)
	{
		var animationTask = Task.CompletedTask;
		await ToolkitDispatcherExtensions.DispatchIfRequiredAsync(view.Dispatcher, () => animationTask = animate());
		await animationTask;
	}

	// Not MAUI's own FadeToAsync, ScaleToAsync or RotateToAsync under the same handles: their local writes outrank bindings for good, and a throwing handler crashes the ticker
	static async Task<bool> AnimateToAsync(VisualElement view, AnimatedPropertyTracker tracker, string animationHandle, double targetValue, uint length, Easing? easing, CancellationToken token)
	{
		var writer = tracker.Writer;

		// Continues inline once the abort or write that ended the animation returned, so the caller resumes before whatever replaces the animation starts
		var animationEndedSource = new TaskCompletionSource<bool>();
		Exception? frameException = null;

		// Once MAUI's animation ended, whatever ended it, the handle may belong to the app's own animation or a newer run, which nothing here may stop
		var hasMauisAnimationEnded = false;

		// With the system's animations off, every frame and the finished callback run inside Commit, which must not see an abort
		var isCommitting = true;

		// MAUI's finished step writes the last frame again while it still holds the handle, and over an external write's value that write would start
		// PropertyChanged handlers whose run under this handle MAUI then removes
		var hasWrittenTheLastFrame = false;
		var startValue = writer.ReadValue();
		var animationEasing = easing ?? Easing.Linear;

		tracker.RecordThatAFadeScaleOrRotateAnimationStarted(animationEndedSource);

		try
		{
			new Microsoft.Maui.Controls.Animation(progress =>
			{
				if (!hasWrittenTheLastFrame)
				{
					hasWrittenTheLastFrame = progress >= 1;
					WriteFrameAt(progress);
				}
			}).Commit(view, animationHandle, 16, length, finished: (_, wasAborted) =>
			{
				hasMauisAnimationEnded = true;
				tracker.RecordThatAFadeScaleOrRotateAnimationEnded(animationEndedSource);

				// A PropertyChanged handler can still throw in the write that ended the animation, and that exception faults the run
				AnimatedWriteScope.SettleAfterTheOutermostScope(() =>
				{
					if (frameException is not null)
					{
						animationEndedSource.TrySetException(frameException);
					}
					else
					{
						animationEndedSource.TrySetResult(wasAborted);
					}
				});
			});
		}
		catch
		{
			// Commit throws for a view without an IAnimationManager before it starts anything
			tracker.RecordThatAFadeScaleOrRotateAnimationEnded(animationEndedSource);
			throw;
		}

		isCommitting = false;

		if (frameException is not null && !hasMauisAnimationEnded)
		{
			AnimatedWriteScope.AbortAnimation(view, animationHandle);
		}

		// Not passed to MAUI, which queues AbortAnimation(handle) for a token cancelled off the UI thread, when a newer run can own the handle.
		// MAUI's animation starts first, so that a token that is already cancelled aborts it
		await using (token.Register(() => AbortAnimationOnDispatcher(view, animationHandle, () => hasMauisAnimationEnded)))
		{
			return await animationEndedSource.Task;
		}

		void WriteFrameAt(double progress)
		{
			if (frameException is not null)
			{
				return;
			}

			// The frame is the outermost write, so the run settles only after the catch below recorded a handler's exception
			using var scope = AnimatedWriteScope.Enter();

			// A plain catch, not a filter: filters run before the handler's own finally blocks. The Easing is app code that runs in the frame, as a handler does
			try
			{
				writer.WriteFrame(startValue + ((targetValue - startValue) * animationEasing.Ease(progress)));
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

	static async Task ReturnToUnderlyingValueAfterAFailureAsync(AnimatedPropertyTracker tracker, int animationId)
	{
		try
		{
			await ReturnToUnderlyingValueIfLatestAsync(tracker, animationId);
		}
		catch
		{
			// The exception that failed the animation is the one the returned Task reports
		}
	}

	// Dispatch returns false only for a dispatcher that takes no more work (app closing), which leaves no animation to stop
	static void AbortAnimationOnDispatcher(VisualElement view, string animationHandle, Func<bool> hasAnimationEnded)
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

	// MAUI's own animations read the same ticker to decide that an animation was aborted
	static bool AreSystemAnimationsOn(VisualElement view) =>
		FindMauiContext(view)?.Services.GetService(typeof(IAnimationManager)) is not IAnimationManager animationManager || animationManager.Ticker.SystemEnabled;

	// How MAUI finds the IAnimationManager that runs a view's animations (ViewExtensions.GetAnimationManager, which is internal)
	static IMauiContext? FindMauiContext(VisualElement view)
	{
		for (Element? element = view; element is not null; element = element.Parent)
		{
			if (element.Handler?.MauiContext is IMauiContext mauiContext)
			{
				return mauiContext;
			}
		}

		return Application.Current?.Handler?.MauiContext;
	}
}