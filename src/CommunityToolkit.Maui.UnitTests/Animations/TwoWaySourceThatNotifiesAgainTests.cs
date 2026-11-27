using System.ComponentModel;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// A TwoWay source that raises PropertyChanged again without a change makes .NET MAUI write the frame it holds again between frames, which looks exactly like the app's equal write (AnimationWriteContract.md L9)
public class TwoWaySourceThatNotifiesAgainTests : BaseAnimationTest
{
	const int frameOfTheAct = 3;

	public enum SourceAct
	{
		RaisesPropertyChangedForTheSamePropertyAgain,
		RaisesPropertyChangedForEveryProperty,
		PostsEveryPropertyChanged,
		None,
		AppWritesTheValueTheViewShows,
		PostsEveryPropertyChangedToTheUIThread,
	}

	public enum ConvertingSource
	{
		IntViewModelThatPosts,
		FloatViewModelThatPosts,
		HalfStepSourceThatPosts,
	}

	public enum Ending
	{
		NaturalEnd,
		TokenCancelledBetweenFrames,
	}

	public static TheoryData<string, SourceAct, string> AnimationsWithEveryActAndTickerTiming { get; } = BuildRows();

	public static TheoryData<string, ConvertingSource, Ending, string> AnimationsWithEveryConvertingSourceEndingAndTickerTiming { get; } = BuildConvertingSourceRows();

	public static TheoryData<string, int, string> TranslationsWithTriggerCountsAndTickerTiming { get; } = BuildAnimationBehaviorRows();

	[Theory]
	[MemberData(nameof(AnimationsWithEveryActAndTickerTiming))]
	public void Animate_TwoWaySourceThatRaisesPropertyChangedWithoutAChange_EndsAtTheFrameItWroteAgain(string animationName, SourceAct act, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var largestDistanceOfARunAlone = Play(animation, SourceAct.None, timing).LargestDistanceFromTheOriginalValue;
		var played = Play(animation, act, timing);
		var expectedEndValue = act switch
		{
			SourceAct.None => played.OriginalValue,
			SourceAct.PostsEveryPropertyChanged or SourceAct.PostsEveryPropertyChangedToTheUIThread => played.LastValueWrittenAgainBeforeTheEnd,
			_ => played.ValueWhenItActed
		};
		var description = FormattableString.Invariant($"{animation}, the source {act} between frames {frameOfTheAct} and {frameOfTheAct + 1}: acted at {played.ValueWhenItActed}, end {played.EndValue} (expected {expectedEndValue}), source {played.SourceValue}, {played.Sync}, largest distance from {played.OriginalValue} {played.LargestDistanceFromTheOriginalValue} (a run alone {largestDistanceOfARunAlone}), {played.Status}");

		Assert.True(played.EndValue == expectedEndValue, "limit L9: " + description);
		Assert.True(played.IsInSync, description);
		Assert.True(played.SourceValue == played.EndValue, "P0-b: " + description);
		Assert.Equal(TaskStatus.RanToCompletion, played.Status);

		// An equal write between frames already holds the run's offset, so the translation must not ride on it (AnimationWriteContract.md, Translation frames)
		if (MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.Translation)
		{
			Assert.True(played.LargestDistanceFromTheOriginalValue <= largestDistanceOfARunAlone + 1e-9, "the translation rode on the frame written again: " + description);
		}
	}

	// A source that converts each value and posts its PropertyChanged makes .NET MAUI write the frame it rounded again between frames, which a translation
	// must not ride on: it already holds the run's offset (AnimationWriteContract.md L9, Translation frames)
	[Theory]
	[MemberData(nameof(AnimationsWithEveryConvertingSourceEndingAndTickerTiming))]
	public void Animate_TwoWaySourceThatConvertsEveryValueAndPostsItsPropertyChanged_EndsAtTheFrameItWroteAgainWithTranslationsWithinTheirOffsets(string animationName, ConvertingSource convertingSource, Ending ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var largestDistanceOfARunAlone = PlayAlone(animation, timing);
		var played = PlayUnderAConvertingSource(animation, convertingSource, ending, timing);
		var step = GetTheStepOfTheAnswers(convertingSource);
		var description = FormattableString.Invariant($"{animation}, a source that {convertingSource}, {ending}: original {played.OriginalValue}, end {played.EndValue} (expected {played.LastValueWrittenAgainBeforeTheEnd}), source {played.SourceValue}, {played.Sync}, largest distance {played.LargestDistanceFromTheOriginalValue} (a run alone {largestDistanceOfARunAlone}, step {step}), {played.Status}");

		Assert.True(played.EndValue == played.LastValueWrittenAgainBeforeTheEnd, "limit L9: " + description);
		Assert.True(played.IsInSync, description);
		Assert.True(played.SourceValue == played.EndValue, "P0-b: " + description);
		Assert.Equal(ending is Ending.NaturalEnd ? TaskStatus.RanToCompletion : TaskStatus.Canceled, played.Status);

		if (MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.Translation)
		{
			Assert.True(played.LargestDistanceFromTheOriginalValue <= largestDistanceOfARunAlone + step + 1e-9, "the translation rode on its own frames written again: " + description);
		}
	}

	// Each trigger stops the run and starts a new chain from the value the stopped run ended at, whose frames stay within their offsets around it
	[Theory]
	[MemberData(nameof(TranslationsWithTriggerCountsAndTickerTiming))]
	public void AnimationBehavior_TriggeredUnderAnIntViewModelThatPostsItsPropertyChanged_KeepsEachRunWithinItsOffsets(string animationName, int triggerCount, string tickerTimingName)
	{
		const int framesBetweenTriggers = 6;

		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var largestDistanceOfARunAlone = PlayAlone(animation, timing);
		using var rig = new ManualFrameRig(timing, shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = Math.Round(MatrixValues.GetLocalStartValue(property));
		var viewModel = new IntViewModelThatPosts(CreateAPostToTheUIThread()) { Value = (int)originalValue };
		view.SetBinding(property, new Binding(nameof(IntViewModelThatPosts.Value), BindingMode.TwoWay, source: viewModel));
		rig.RunPostedWork();

		var startValuesOfTheRuns = new List<double>();
		var runTasks = new List<Task>();
		var largestDistanceOfEachRun = new List<double>();
		var behavior = new AnimationBehavior
		{
			AnimationType = new MatrixBehaviorAnimation((target, token) =>
			{
				startValuesOfTheRuns.Add(rig.GetValue(property));
				largestDistanceOfEachRun.Add(0);
				var runTask = MatrixAnimations.Create(animation).Animate(target, token);
				runTasks.Add(runTask);
				return runTask;
			})
		};
		view.Behaviors.Add(behavior);
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == property.PropertyName && startValuesOfTheRuns.Count > 0)
			{
				largestDistanceOfEachRun[^1] = Math.Max(largestDistanceOfEachRun[^1], Math.Abs(rig.GetValue(property) - startValuesOfTheRuns[^1]));
			}
		};

		behavior.AnimateCommand.Execute(TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTasks.Count >= triggerCount && runTasks.TrueForAll(runTask => runTask.IsCompleted) && view.GetTickingAnimationCount() is 0, () =>
		{
			if (runTasks.Count < triggerCount && rig.FrameCount >= runTasks.Count * framesBetweenTriggers)
			{
				behavior.AnimateCommand.Execute(TestContext.Current.CancellationToken);
			}
		});
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation} triggered {triggerCount} times by an AnimationBehavior under an int view model that posts its PropertyChanged: runs started at {string.Join(", ", startValuesOfTheRuns)}, largest distance of each run {string.Join(", ", largestDistanceOfEachRun)} (a run alone {largestDistanceOfARunAlone}), end {rig.GetValue(property)}, source {viewModel.Value}, {rig.DescribeSync(property)}");

		Assert.Equal(triggerCount, runTasks.Count);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.IsInSync(property), description);
		Assert.True(viewModel.Value == rig.GetValue(property), "P0-b: " + description);
		Assert.True(largestDistanceOfEachRun.TrueForAll(distance => distance <= largestDistanceOfARunAlone + GetTheStepOfTheAnswers(ConvertingSource.IntViewModelThatPosts) + 1e-9), "a run rode on its own frames written again: " + description);
	}

	static double GetTheStepOfTheAnswers(ConvertingSource convertingSource) => convertingSource switch
	{
		ConvertingSource.IntViewModelThatPosts => 1,
		ConvertingSource.HalfStepSourceThatPosts => 0.5,
		_ => 1e-4
	};

	static double PlayAlone(MatrixAnimation animation, TickerTiming timing)
	{
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(timing, shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = Math.Round(MatrixValues.GetLocalStartValue(property));
		view.SetValue(property, originalValue);
		var largestDistance = 0.0;
		view.PropertyChanged += (_, e) => largestDistance = e.PropertyName == property.PropertyName ? Math.Max(largestDistance, Math.Abs(rig.GetValue(property) - originalValue)) : largestDistance;

		var runTask = MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0);

		return largestDistance;
	}

	static PlayedRun PlayUnderAConvertingSource(MatrixAnimation animation, ConvertingSource convertingSource, Ending ending, TickerTiming timing)
	{
		const int frameOfTheCancellation = 7;

		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(timing, shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = Math.Round(MatrixValues.GetLocalStartValue(property));
		var post = CreateAPostToTheUIThread();
		var runTask = Task.CompletedTask;
		var lastValueWrittenAgainBeforeTheEnd = double.NaN;
		void RecordTheValueWrittenAgain(double value) => lastValueWrittenAgainBeforeTheEnd = runTask.IsCompleted ? lastValueWrittenAgainBeforeTheEnd : value;
		Func<double> readSource;

		switch (convertingSource)
		{
			case ConvertingSource.IntViewModelThatPosts:
				var intViewModel = new IntViewModelThatPosts(post) { Value = (int)originalValue };
				intViewModel.PostedPropertyChangedRaised += RecordTheValueWrittenAgain;
				view.SetBinding(property, new Binding(nameof(IntViewModelThatPosts.Value), BindingMode.TwoWay, source: intViewModel));
				readSource = () => intViewModel.Value;
				break;

			case ConvertingSource.FloatViewModelThatPosts:
				var floatViewModel = new FloatViewModelThatPosts(post) { Value = (float)originalValue };
				floatViewModel.PostedPropertyChangedRaised += RecordTheValueWrittenAgain;
				view.SetBinding(property, new Binding(nameof(FloatViewModelThatPosts.Value), BindingMode.TwoWay, source: floatViewModel));
				readSource = () => floatViewModel.Value;
				break;

			default:
				var halfStepSource = new SourceThatNotifiesAgain(post, step: 0.5) { Value = originalValue };
				halfStepSource.PostedPropertyChangedRaised += RecordTheValueWrittenAgain;
				view.SetBinding(property, new Binding(nameof(SourceThatNotifiesAgain.Value), BindingMode.TwoWay, source: halfStepSource));
				readSource = () => halfStepSource.Value;
				break;
		}

		rig.RunPostedWork();
		var largestDistance = 0.0;
		view.PropertyChanged += (_, e) => largestDistance = e.PropertyName == property.PropertyName ? Math.Max(largestDistance, Math.Abs(rig.GetValue(property) - originalValue)) : largestDistance;

		using var cancellation = new CancellationTokenSource();
		runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (ending is Ending.TokenCancelledBetweenFrames && rig.FrameCount >= frameOfTheCancellation && !runTask.IsCompleted && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		return new PlayedRun(originalValue, double.NaN, lastValueWrittenAgainBeforeTheEnd, rig.GetValue(property), readSource(), rig.IsInSync(property), rig.DescribeSync(property), largestDistance, runTask.Status);
	}

	static Action<Action> CreateAPostToTheUIThread()
	{
		var uiThread = SynchronizationContext.Current ?? throw new InvalidOperationException("The rig runs the test on a UI thread's SynchronizationContext");

		return raise => uiThread.Post(_ => raise(), null);
	}

	static TheoryData<string, ConvertingSource, Ending, string> BuildConvertingSourceRows()
	{
		var rows = new TheoryData<string, ConvertingSource, Ending, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var convertingSource in Enum.GetValues<ConvertingSource>())
			{
				foreach (var ending in Enum.GetValues<Ending>())
				{
					foreach (var timing in Enum.GetValues<TickerTiming>())
					{
						rows.Add(animation.ToString(), convertingSource, ending, timing.ToString());
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, int, string> BuildAnimationBehaviorRows()
	{
		var rows = new TheoryData<string, int, string>();

		foreach (var animation in MatrixAnimations.All.Where(animation => MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.Translation))
		{
			foreach (var triggerCount in new[] { 1, 3 })
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(animation.ToString(), triggerCount, timing.ToString());
				}
			}
		}

		return rows;
	}

	static PlayedRun Play(MatrixAnimation animation, SourceAct act, TickerTiming timing)
	{
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(timing, shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = rig.GetValue(property);
		var source = act switch
		{
			SourceAct.PostsEveryPropertyChanged => new SourceThatNotifiesAgain(PostToTheCurrentContext) { Value = originalValue },
			SourceAct.PostsEveryPropertyChangedToTheUIThread => CreateASourceThatPostsToTheUIThread(originalValue),
			_ => new SourceThatNotifiesAgain() { Value = originalValue }
		};
		view.SetBinding(property, new Binding(nameof(SourceThatNotifiesAgain.Value), BindingMode.TwoWay, source: source));
		var valueWhenItActed = double.NaN;
		var largestDistance = 0.0;
		var runTask = Task.CompletedTask;
		var lastValueWrittenAgainBeforeTheEnd = double.NaN;

		view.PropertyChanged += (_, e) => largestDistance = e.PropertyName == property.PropertyName ? Math.Max(largestDistance, Math.Abs(rig.GetValue(property) - originalValue)) : largestDistance;
		source.PostedPropertyChangedRaised += value => lastValueWrittenAgainBeforeTheEnd = runTask.IsCompleted ? lastValueWrittenAgainBeforeTheEnd : value;

		runTask = MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (!double.IsNaN(valueWhenItActed) || rig.FrameCount < frameOfTheAct || rig.GetValue(property) == originalValue)
			{
				return;
			}

			valueWhenItActed = rig.GetValue(property);

			switch (act)
			{
				case SourceAct.RaisesPropertyChangedForTheSamePropertyAgain:
					source.RaisePropertyChanged(nameof(SourceThatNotifiesAgain.Value));
					break;
				case SourceAct.RaisesPropertyChangedForEveryProperty:
					source.RaisePropertyChanged(string.Empty);
					break;
				case SourceAct.AppWritesTheValueTheViewShows:
					view.SetValue(property, valueWhenItActed);
					break;
			}
		});
		rig.PumpQuietFrames();

		return new PlayedRun(originalValue, valueWhenItActed, lastValueWrittenAgainBeforeTheEnd, rig.GetValue(property), source.Value, rig.IsInSync(property), rig.DescribeSync(property), largestDistance, runTask.Status);
	}

	static void PostToTheCurrentContext(Action raise)
	{
		if (SynchronizationContext.Current is SynchronizationContext context)
		{
			context.Post(_ => raise(), null);
		}
		else
		{
			raise();
		}
	}

	// As a view model does that hands every PropertyChanged to Dispatcher.Dispatch or MainThread.BeginInvokeOnMainThread, which queue it on the UI thread even from the UI thread
	static SourceThatNotifiesAgain CreateASourceThatPostsToTheUIThread(double originalValue)
	{
		var uiThread = SynchronizationContext.Current ?? throw new InvalidOperationException("The rig runs the test on a UI thread's SynchronizationContext");

		return new SourceThatNotifiesAgain(raise => uiThread.Post(_ => raise(), null)) { Value = originalValue };
	}

	static TheoryData<string, SourceAct, string> BuildRows()
	{
		var rows = new TheoryData<string, SourceAct, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var act in Enum.GetValues<SourceAct>())
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(animation.ToString(), act, timing.ToString());
				}
			}
		}

		return rows;
	}

	sealed record PlayedRun(double OriginalValue, double ValueWhenItActed, double LastValueWrittenAgainBeforeTheEnd, double EndValue, double SourceValue, bool IsInSync, string Sync, double LargestDistanceFromTheOriginalValue, TaskStatus Status);

	// Raises PropertyChanged again on request, or posts every PropertyChanged, which .NET MAUI then applies between frames: a source that raises it off the UI thread,
	// which .NET MAUI posts to the UI thread, and a source that posts it to the UI thread itself both reach .NET MAUI after the setter returned
	sealed class SourceThatNotifiesAgain(Action<Action>? postPropertyChanged = null, double step = 0) : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public event Action<double>? PostedPropertyChangedRaised;

		public double Value
		{
			get;
			set
			{
				field = step > 0 ? Math.Round(value / step) * step : value;

				if (postPropertyChanged is null)
				{
					RaisePropertyChanged(nameof(Value));
				}
				else
				{
					postPropertyChanged(() =>
					{
						PostedPropertyChangedRaised?.Invoke(Value);
						RaisePropertyChanged(nameof(Value));
					});
				}
			}
		}

		public void RaisePropertyChanged(string propertyName) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
	}

	// Stores whole numbers, as a view model with an int property does, and posts its PropertyChanged, as one that raises it through Dispatcher.Dispatch does
	sealed class IntViewModelThatPosts(Action<Action> postPropertyChanged) : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public event Action<double>? PostedPropertyChangedRaised;

		public int Value
		{
			get;
			set
			{
				field = value;
				postPropertyChanged(() =>
				{
					PostedPropertyChangedRaised?.Invoke(Value);
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
				});
			}
		}
	}

	// A float keeps about seven digits, so the value it gives back differs from the frame by more than round-off
	sealed class FloatViewModelThatPosts(Action<Action> postPropertyChanged) : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public event Action<double>? PostedPropertyChangedRaised;

		public float Value
		{
			get;
			set
			{
				field = value;
				postPropertyChanged(() =>
				{
					PostedPropertyChangedRaised?.Invoke(Value);
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
				});
			}
		}
	}
}