using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// BaseAnimation.Easing is app input: XAML's {x:Null} or a binding to a view model's Easing that is still null sets it to null, and an app's own Easing can throw
public class AnimationEasingTests : BaseAnimationTest
{
	const int frameOfTheCancel = 5;

	public enum StartingValue
	{
		LocalValue,
		OneWayBinding,
		TwoWayBinding,
	}

	public enum RunStarter
	{
		Animate,
		AnimationBehaviorCommand,
	}

	public enum RunEnding
	{
		NaturalEnd,
		TokenCancelledMidRun,
	}

	public enum EasingThrows
	{
		FromTheMiddleOfTheRun,
		FromTheStart,
	}

	public static TheoryData<string, StartingValue, RunStarter, RunEnding, string> AnimationsWithEveryStartStarterEndingAndTickerTiming { get; } = BuildNullEasingRows();

	public static TheoryData<string, EasingThrows, string> AnimationsWithEveryThrowingEasingAndTickerTiming { get; } = BuildThrowingEasingRows();

	// .NET MAUI's own animations play a null Easing linearly
	[Theory]
	[MemberData(nameof(AnimationsWithEveryStartStarterEndingAndTickerTiming))]
	public void Animate_WithANullEasing_PlaysTheFramesOfLinearAndEnds(string animationName, StartingValue startingValue, RunStarter runStarter, RunEnding runEnding, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var linearRun = Play(animation, timing, startingValue, runStarter, runEnding, easing: Easing.Linear);
		var nullEasingRun = Play(animation, timing, startingValue, runStarter, runEnding, easing: null);
		var description = FormattableString.Invariant($"{animation} over a {startingValue}, started by {runStarter}, {runEnding}: {nullEasingRun.Status} {nullEasingRun.Exception?.GetType().Name}, escaped {string.Join(", ", nullEasingRun.EscapedExceptions.Select(exception => exception.GetType().Name))}; {nullEasingRun.Sync}; frames {string.Join(", ", nullEasingRun.Frames)}; with Easing.Linear {string.Join(", ", linearRun.Frames)}");

		Assert.True(nullEasingRun.IsEasingNull, "the Easing must read back null: " + description);
		Assert.Equal(runEnding is RunEnding.NaturalEnd ? TaskStatus.RanToCompletion : TaskStatus.Canceled, linearRun.Status);
		Assert.True(nullEasingRun.Status == linearRun.Status, description);
		Assert.True(nullEasingRun.EscapedExceptions.Count is 0, "an exception escaped: " + description);
		Assert.True(nullEasingRun.Frames.SequenceEqual(linearRun.Frames), "the frames differ from an Easing.Linear run: " + description);
		Assert.True(nullEasingRun.IsAtTheOriginalValuesInSync, "the view must end at its original values, in sync: " + description);
		Assert.True(nullEasingRun.IsTheTwoWaySourceAtTheOriginalValue, "P0-b: " + description);
	}

	// The Easing runs inside the run's frame, as a PropertyChanged handler does, so its exception faults the run's Task instead of reaching .NET MAUI's ticker (AnimationWriteContract.md P0-d)
	[Theory]
	[MemberData(nameof(AnimationsWithEveryThrowingEasingAndTickerTiming))]
	public void Animate_WithAnEasingThatThrows_FaultsTheTaskAndNothingReachesTheTicker(string animationName, EasingThrows easingThrows, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var view = rig.View;
		var originalValues = MatrixAnimations.GetAnimatedProperties(animation).ToDictionary(property => property, rig.GetValue);
		var easingsException = new InvalidOperationException("Thrown by the animation's Easing");
		var throwingAnimation = MatrixAnimations.Create(animation);
		throwingAnimation.Easing = new Easing(progress => easingThrows is EasingThrows.FromTheStart || progress >= 0.5 ? throw easingsException : progress);

		Task? runTask = null;
		var startException = Record.Exception(() =>
		{
			runTask = throwingAnimation.Animate(view, TestContext.Current.CancellationToken);
		});
		rig.PumpUntil(() => runTask?.IsCompleted is not false && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation}, the Easing throws {easingThrows}: start threw {startException?.GetType().Name}, {runTask?.Status} with {runTask?.Exception?.InnerException?.GetType().Name}, escaped {string.Join(", ", rig.EscapedExceptions.Select(exception => exception.Message))}; {string.Join("; ", originalValues.Keys.Select(rig.DescribeSync))}");
		Assert.True(startException is null, "Animate must not throw: " + description);
		Assert.True(rig.EscapedExceptions.Any() is false, "the Easing's exception reached the ticker: " + description);
		Assert.True(runTask?.Status is TaskStatus.Faulted && ReferenceEquals(runTask.Exception?.InnerException, easingsException), "the Task must fault with the Easing's exception: " + description);

		foreach (var (property, originalValue) in originalValues)
		{
			Assert.True(rig.GetValue(property) == originalValue && rig.IsInSync(property), "the view must return to its original values, in sync: " + description);
		}
	}

	static PlayedRun Play(MatrixAnimation animation, TickerTiming timing, StartingValue startingValue, RunStarter runStarter, RunEnding runEnding, Easing? easing)
	{
		using var rig = new ManualFrameRig(timing);
		var view = rig.View;
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var animatedProperties = MatrixAnimations.GetAnimatedProperties(animation);
		var originalValues = animatedProperties.ToDictionary(animated => animated, rig.GetValue);
		var source = ApplyTheStartingValue(view, property, startingValue);
		var frames = new List<string>();
		using var cancellation = new CancellationTokenSource();

		view.PropertyChanged += (_, e) =>
		{
			if (animatedProperties.FirstOrDefault(animated => animated.PropertyName == e.PropertyName) is BindableProperty notified)
			{
				frames.Add(FormattableString.Invariant($"{notified.PropertyName} {rig.GetValue(notified):R}"));
			}
		};

		var playedAnimation = MatrixAnimations.Create(animation);
		playedAnimation.SetValue(BaseAnimation.EasingProperty, easing);
		Task? runTask = null;

		if (runStarter is RunStarter.Animate)
		{
			runTask = playedAnimation.Animate(view, cancellation.Token);
		}
		else
		{
			var behavior = new AnimationBehavior { AnimationType = new MatrixBehaviorAnimation((animatedView, token) => runTask = playedAnimation.Animate(animatedView, token)) };
			view.Behaviors.Add(behavior);
			behavior.AnimateCommand.Execute(cancellation.Token);
		}

		rig.PumpUntil(() => runTask?.IsCompleted is true && view.GetTickingAnimationCount() is 0, () =>
		{
			if (runEnding is RunEnding.TokenCancelledMidRun && rig.FrameCount >= frameOfTheCancel && runTask?.IsCompleted is false)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var isAtTheOriginalValuesInSync = originalValues.All(original => rig.GetValue(original.Key) == original.Value && rig.IsInSync(original.Key));
		var isTheTwoWaySourceAtTheOriginalValue = startingValue is not StartingValue.TwoWayBinding || source?.Value == originalValues[property];

		return new PlayedRun(playedAnimation.Easing is null, runTask?.Status ?? TaskStatus.WaitingForActivation, runTask?.Exception?.InnerException, [.. rig.EscapedExceptions], frames,
			isAtTheOriginalValuesInSync, isTheTwoWaySourceAtTheOriginalValue, string.Join("; ", animatedProperties.Select(rig.DescribeSync)));
	}

	// A binding replaces the local value, so it is the only value source under the run
	static MatrixBindingSource? ApplyTheStartingValue(Label view, BindableProperty property, StartingValue startingValue)
	{
		if (startingValue is StartingValue.LocalValue)
		{
			return null;
		}

		var source = new MatrixBindingSource { Value = (double)view.GetValue(property) };
		view.ClearValue(property);
		view.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), startingValue is StartingValue.TwoWayBinding ? BindingMode.TwoWay : BindingMode.OneWay, source: source));

		return source;
	}

	static TheoryData<string, StartingValue, RunStarter, RunEnding, string> BuildNullEasingRows()
	{
		var rows = new TheoryData<string, StartingValue, RunStarter, RunEnding, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var startingValue in Enum.GetValues<StartingValue>())
			{
				foreach (var runStarter in Enum.GetValues<RunStarter>())
				{
					foreach (var runEnding in Enum.GetValues<RunEnding>())
					{
						foreach (var timing in Enum.GetValues<TickerTiming>())
						{
							rows.Add(animation.ToString(), startingValue, runStarter, runEnding, timing.ToString());
						}
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, EasingThrows, string> BuildThrowingEasingRows()
	{
		var rows = new TheoryData<string, EasingThrows, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var easingThrows in Enum.GetValues<EasingThrows>())
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(animation.ToString(), easingThrows, timing.ToString());
				}
			}
		}

		return rows;
	}

	sealed record PlayedRun(bool IsEasingNull, TaskStatus Status, Exception? Exception, IReadOnlyList<Exception> EscapedExceptions, IReadOnlyList<string> Frames,
		bool IsAtTheOriginalValuesInSync, bool IsTheTwoWaySourceAtTheOriginalValue, string Sync);
}