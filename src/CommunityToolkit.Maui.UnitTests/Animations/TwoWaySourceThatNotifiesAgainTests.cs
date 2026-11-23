using System.ComponentModel;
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

	public static TheoryData<string, SourceAct, string> AnimationsWithEveryActAndTickerTiming { get; } = BuildRows();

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
	sealed class SourceThatNotifiesAgain(Action<Action>? postPropertyChanged = null) : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public event Action<double>? PostedPropertyChangedRaised;

		public double Value
		{
			get;
			set
			{
				field = value;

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
}