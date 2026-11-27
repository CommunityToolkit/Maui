using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// An attention seeker stops the running ScaleAnimation or RotateAnimation of its properties when it starts, and so also one that app code starts inside that start:
// in the restore of the seeker it replaced, or in a continuation that runs inside its aborts. The app's own .NET MAUI animation started there still takes over (AnimationWriteContract.md, Stopped)
public class ToRunStartedInsideASeekersStartTests : BaseAnimationTest
{
	const uint replacedRunLength = 1200;
	const uint seekerLength = 480;
	const uint toRunLength = 320;
	const uint appsAnimationLength = 160;
	const int framesBeforeTheCancellation = 4;

	public enum Start
	{
		InsideTheRestoreOfTheReplacedBounce,
		InsideTheRestoreOfTheReplacedSeekerOfTheSameProperty,
		InsideTheContinuationOfTheAppsAnimationOfTheOtherProperty,
		InsideTheRestoreThroughAnAnimationBehavior,
		InsideTheContinuationOfTheAppsAnimationOfTheSameProperty,
		InsideSwingsAnchorWrite,
	}

	public enum Ending
	{
		NaturalEnd,
		ToRunsTokenCancelled,
		SeekersTokenCancelled,
	}

	public static TheoryData<string, string, Start, Ending, string> Rows { get; } = BuildRows();

	public static TheoryData<string, string, string> SeekersAndToRunsWithEveryTickerTiming { get; } = BuildSeekersAndToRunsWithEveryTickerTiming();

	[Theory]
	[MemberData(nameof(Rows))]
	public void Animate_ToRunStartedInsideASeekersStart_IsStoppedAndTheSeekerReturnsTheViewToItsOriginalValues(string seekerName, string toRunName, Start start, Ending ending, string tickerTimingName)
	{
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var view = rig.View;
		var property = GetProperty(toRunName);
		var originalValues = MatrixValues.AnimatableProperties.ToDictionary(animatable => animatable, rig.GetValue);
		using var toRunCancellation = new CancellationTokenSource();
		using var seekerCancellation = new CancellationTokenSource();
		Task? toRunTask = null;
		Task? replacedTask = null;
		Task? appsAnimationTask = null;
		var isArmed = false;

		void StartTheToRun() => toRunTask = CreateToRun(toRunName).Animate(view, toRunCancellation.Token);

		var watchedProperty = start switch
		{
			Start.InsideTheRestoreOfTheReplacedSeekerOfTheSameProperty => property,
			Start.InsideSwingsAnchorWrite => VisualElement.AnchorYProperty,
			_ => VisualElement.TranslationYProperty
		};
		var watchedValue = start is Start.InsideSwingsAnchorWrite ? 0 : originalValues[watchedProperty];
		view.PropertyChanged += (_, e) =>
		{
			if (isArmed && e.PropertyName == watchedProperty.PropertyName && rig.GetValue(watchedProperty) == watchedValue)
			{
				isArmed = false;
				StartTheToRun();
			}
		};

		switch (start)
		{
			case Start.InsideTheContinuationOfTheAppsAnimationOfTheOtherProperty:
				appsAnimationTask = AnimateTheOtherPropertyThenStartTheToRunAsync();
				break;
			case Start.InsideTheContinuationOfTheAppsAnimationOfTheSameProperty:
				appsAnimationTask = AnimateTheSamePropertyThenStartTheToRunAsync();
				break;
			case Start.InsideTheRestoreOfTheReplacedSeekerOfTheSameProperty:
				replacedTask = (toRunName is nameof(ScaleAnimation) ? (BaseAnimation)new HeartbeatAnimation { Length = replacedRunLength } : new SwingAnimation { Length = replacedRunLength }).Animate(view, TestContext.Current.CancellationToken);
				break;
			case Start.InsideSwingsAnchorWrite:
				break;
			default:
				replacedTask = new BounceAnimation { Length = replacedRunLength }.Animate(view, TestContext.Current.CancellationToken);
				break;
		}

		Task? seekerTaskFromTheBehavior = null;
		var behavior = new AnimationBehavior { AnimationType = new MatrixBehaviorAnimation((target, token) => seekerTaskFromTheBehavior = CreateSeeker(seekerName).Animate(target, token)) };
		view.Behaviors.Add(behavior);

		for (var frame = 0; frame < 4 || (replacedTask is not null && rig.GetValue(watchedProperty) == watchedValue); frame++)
		{
			Assert.True(frame < 40, "the replaced run never left its resting value");
			rig.FireFrame();
		}

		isArmed = start is not (Start.InsideTheContinuationOfTheAppsAnimationOfTheOtherProperty or Start.InsideTheContinuationOfTheAppsAnimationOfTheSameProperty);
		Task seekerTask;

		if (start is Start.InsideTheRestoreThroughAnAnimationBehavior)
		{
			// The behavior's command swallows only the cancellation of the token it was given, which is the one the seeker runs with
			behavior.AnimateCommand.Execute(seekerCancellation.Token);
			seekerTask = seekerTaskFromTheBehavior ?? throw new InvalidOperationException("The behavior did not start the seeker");
		}
		else
		{
			seekerTask = CreateSeeker(seekerName).Animate(view, seekerCancellation.Token);
		}

		isArmed = false;
		Assert.True(toRunTask is not null, "the To run did not start inside the seeker's start");
		var changesAfterTheSeekersStart = RecordTheChanges(view, property);
		rig.RunPostedWork();
		var isTheToRunOverOneTurnAfterTheSeekersStart = toRunTask.IsCompleted;

		if (ending is not Ending.NaturalEnd)
		{
			for (var frame = 0; frame < framesBeforeTheCancellation; frame++)
			{
				rig.FireFrame();
			}

			(ending is Ending.ToRunsTokenCancelled ? toRunCancellation : seekerCancellation).Cancel();
			rig.RunPostedWork();
		}

		rig.PumpUntil(() => seekerTask.IsCompleted && toRunTask.IsCompleted && (replacedTask?.IsCompleted ?? true) && (appsAnimationTask?.IsCompleted ?? true) && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var endValues = MatrixValues.AnimatableProperties.ToDictionary(animatable => animatable, rig.GetValue);
		var description = FormattableString.Invariant($"{seekerName} + {toRunName}, {start}, {ending}: {rig.DescribeSync(property)} (original {originalValues[property]}), changes after the seeker's start [{string.Join(", ", changesAfterTheSeekersStart)}], seeker {seekerTask.Status}, To run {toRunTask.Status}, replaced {replacedTask?.Status}, app's animation {appsAnimationTask?.Status}");
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(MatrixValues.AnimatableProperties.All(animatable => endValues[animatable] == originalValues[animatable]), "P1: every property ends at its original value: " + description);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);

		// Swing's anchor write comes after the seeker's trackers started, so the To run started there takes the rotation over and returns it itself
		if (start is Start.InsideSwingsAnchorWrite)
		{
			Assert.Equal(ending is Ending.ToRunsTokenCancelled ? TaskStatus.Canceled : TaskStatus.RanToCompletion, toRunTask.Status);
		}
		else
		{
			Assert.True(isTheToRunOverOneTurnAfterTheSeekersStart, "the seeker stops the To run as it starts: " + description);
			Assert.True(toRunTask.Status is TaskStatus.RanToCompletion, "the To run ended before its token was cancelled (AnimationWriteContract.md P0-d): " + description);
			Assert.Equal(ending is Ending.SeekersTokenCancelled ? TaskStatus.Canceled : TaskStatus.RanToCompletion, seekerTask.Status);
		}

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();
		Assert.True(rig.IsInSync(property), "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);

		// The seeker aborts the To animation of this other property after that of the To run's property, and this continuation runs inline inside that abort
		async Task AnimateTheOtherPropertyThenStartTheToRunAsync()
		{
			await (property == VisualElement.ScaleProperty
				? view.RotateToAsync(view.Rotation, 5000, Easing.Linear, TestContext.Current.CancellationToken)
				: view.ScaleToAsync(view.Scale, 5000, Easing.Linear, TestContext.Current.CancellationToken));
			StartTheToRun();
		}

		// .NET MAUI's abort loop still aborts the handle that this continuation's run takes, inside the same abort
		async Task AnimateTheSamePropertyThenStartTheToRunAsync()
		{
			await (property == VisualElement.ScaleProperty
				? view.ScaleToAsync(view.Scale, 5000, Easing.Linear, TestContext.Current.CancellationToken)
				: view.RotateToAsync(view.Rotation, 5000, Easing.Linear, TestContext.Current.CancellationToken));
			StartTheToRun();
		}
	}

	// The XAML way to react to a value: a Trigger whose EnterActions play the To run each time a Bounce lands, so the Bounce's restore starts one inside the seeker's start
	[Theory]
	[MemberData(nameof(SeekersAndToRunsWithEveryTickerTiming))]
	public void Animate_TriggerWhoseEnterActionsPlayAToRunWhenTheReplacedBounceLands_LeavesTheViewAtItsOriginalValue(string seekerName, string toRunName, string tickerTimingName)
	{
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var view = rig.View;
		var property = GetProperty(toRunName);
		var originalValue = rig.GetValue(property);
		var toRunTasks = new List<Task>();
		var landing = new Trigger(typeof(Label)) { Property = VisualElement.TranslationYProperty, Value = view.TranslationY };
		landing.EnterActions.Add(new PlayAnimationTriggerAction(() => CreateToRun(toRunName), toRunTasks));
		view.Triggers.Add(landing);

		var bounceTask = new BounceAnimation { Length = replacedRunLength }.Animate(view, TestContext.Current.CancellationToken);

		for (var frame = 0; frame < 5; frame++)
		{
			rig.FireFrame();
		}

		var toRunsBeforeTheSeeker = toRunTasks.Count;
		var seekerTask = CreateSeeker(seekerName).Animate(view, TestContext.Current.CancellationToken);
		var toRunsStartedInsideTheSeekersStart = toRunTasks.Count - toRunsBeforeTheSeeker;
		rig.PumpUntil(() => seekerTask.IsCompleted && bounceTask.IsCompleted && toRunTasks.All(task => task.IsCompleted) && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{seekerName} + {toRunName}: To runs before the seeker {toRunsBeforeTheSeeker}, inside its start {toRunsStartedInsideTheSeekersStart}, {rig.DescribeSync(property)} (original {originalValue}), seeker {seekerTask.Status}, To runs {string.Join(", ", toRunTasks.Select(task => task.Status))}");
		Assert.True(toRunsStartedInsideTheSeekersStart > 0, description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.GetValue(property) == originalValue && rig.IsInSync(property), description);

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();
		Assert.True(rig.IsInSync(property), "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);
	}

	// The app's own .NET MAUI animation started in the replaced seeker's restore takes over in the seeker's first frame, as one started while the seeker runs does
	[Theory]
	[MemberData(nameof(SeekersAndToRunsWithEveryTickerTiming))]
	public void Animate_AppsOwnMauiAnimationStartedInsideTheRestoreOfTheReplacedBounce_TakesOverAndKeepsItsTarget(string seekerName, string toRunName, string tickerTimingName)
	{
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var view = rig.View;
		var property = GetProperty(toRunName);
		var appsTarget = MatrixValues.GetMauiAnimationTarget(property);
		var originalTranslationY = view.TranslationY;
		Task? appsAnimationTask = null;
		bool? wasTheAppsAnimationAborted = null;
		var isArmed = false;
		view.PropertyChanged += (_, e) =>
		{
			if (isArmed && e.PropertyName == VisualElement.TranslationYProperty.PropertyName && view.TranslationY == originalTranslationY)
			{
				isArmed = false;
				appsAnimationTask = AnimateAsTheAppAsync();
			}
		};

		var bounceTask = new BounceAnimation { Length = replacedRunLength }.Animate(view, TestContext.Current.CancellationToken);

		for (var frame = 0; frame < 4 || view.TranslationY == originalTranslationY; frame++)
		{
			Assert.True(frame < 40, "the Bounce never left its resting value");
			rig.FireFrame();
		}

		isArmed = true;
		var seekerTask = CreateSeeker(seekerName).Animate(view, TestContext.Current.CancellationToken);
		isArmed = false;
		Assert.True(appsAnimationTask is not null, "the app's animation did not start inside the seeker's start");
		rig.PumpUntil(() => seekerTask.IsCompleted && bounceTask.IsCompleted && appsAnimationTask.IsCompleted && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{seekerName} + the app's {toRunName}: {rig.DescribeSync(property)} (the app's target {appsTarget}), seeker {seekerTask.Status}, app's animation {appsAnimationTask.Status} (aborted {wasTheAppsAnimationAborted})");
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(wasTheAppsAnimationAborted is false, "the app's animation was aborted: " + description);
		Assert.True(Math.Abs(rig.GetValue(property) - appsTarget) <= 1e-9 && rig.IsInSync(property), description);

		async Task AnimateAsTheAppAsync() => wasTheAppsAnimationAborted = await (property == VisualElement.ScaleProperty
			? view.ScaleToAsync(appsTarget, appsAnimationLength, Easing.Linear, TestContext.Current.CancellationToken)
			: view.RotateToAsync(appsTarget, appsAnimationLength, Easing.Linear, TestContext.Current.CancellationToken));
	}

	// A ScaleAnimation that the seeker's start aborted inside a frame's write settles only once that write returned, and the app's own ScaleToAsync that a
	// continuation inside the seeker's aborts starts meanwhile is still the app's: it takes the scale over
	[Theory]
	[MemberData(nameof(EveryTickerTiming))]
	public void Animate_AppsScaleToAsyncStartedInsideTheStartOfASeekerThatAToRunsFrameStarted_TakesOverAndKeepsItsTarget(string tickerTimingName)
	{
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var view = rig.View;
		var originalRotation = view.Rotation;
		var appsTarget = MatrixValues.GetMauiAnimationTarget(VisualElement.ScaleProperty);
		bool? wasTheAppsScaleToAsyncAborted = null;
		Task? seekerTask = null;
		var appsSequenceTask = RotateThenScaleAsync();
		var scaleTask = new ScaleAnimation { Length = toRunLength }.Animate(view, TestContext.Current.CancellationToken);
		var scaleChanges = 0;
		view.PropertyChanged += (_, e) =>
		{
			if (seekerTask is null && e.PropertyName == VisualElement.ScaleProperty.PropertyName && ++scaleChanges is 3)
			{
				seekerTask = new TadaAnimation { Length = seekerLength }.Animate(view, TestContext.Current.CancellationToken);
			}
		};

		rig.PumpUntil(() => seekerTask?.IsCompleted is true && scaleTask.IsCompleted && appsSequenceTask.IsCompleted && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{rig.DescribeSync(VisualElement.ScaleProperty)} (the app's target {appsTarget}); {rig.DescribeSync(VisualElement.RotationProperty)} (original {originalRotation}); seeker {seekerTask?.Status}, ScaleAnimation {scaleTask.Status}, app's ScaleToAsync aborted {wasTheAppsScaleToAsyncAborted}");
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(wasTheAppsScaleToAsyncAborted is false, "the app's ScaleToAsync was aborted: " + description);
		Assert.True(Math.Abs(view.Scale - appsTarget) <= 1e-9 && rig.IsInSync(VisualElement.ScaleProperty), description);
		Assert.True(view.Rotation == originalRotation && rig.IsInSync(VisualElement.RotationProperty), description);

		async Task RotateThenScaleAsync()
		{
			await view.RotateToAsync(originalRotation, 5000, Easing.Linear, TestContext.Current.CancellationToken);
			wasTheAppsScaleToAsyncAborted = await view.ScaleToAsync(appsTarget, appsAnimationLength, Easing.Linear, TestContext.Current.CancellationToken);
		}
	}

	// A token cancelled off the UI thread queues its abort, so the seeker's stop of that To run restores the view, from the frame the ticker fired inside the To run's start,
	// and the PropertyChanged of that restore starts one more To run, which the seeker stops too
	[Theory]
	[MemberData(nameof(SeekersAndTheToRunsOfTheirProperties))]
	public void Animate_ToRunStartedInsideTheRestoreThatTheSeekersStopOfAnotherToRunWrites_IsStoppedToo(string seekerName, string toRunName)
	{
		// The tests run one at a time, and BaseTest sets the provider again for the next one
		var dispatcher = new DispatcherThatQueuesWhileAskedTo();
		DispatcherProvider.SetCurrent(new SingleDispatcherProvider(dispatcher));
		using var rig = new ManualFrameRig(TickerTiming.TickerRestartsInsideStart);
		var view = rig.View;
		var property = GetProperty(toRunName);
		var originalValues = MatrixValues.AnimatableProperties.ToDictionary(animatable => animatable, rig.GetValue);
		var originalTranslationY = view.TranslationY;
		using var firstToRunCancellation = new CancellationTokenSource();
		Task? firstToRunTask = null;
		Task? secondToRunTask = null;
		var isArmed = false;
		view.PropertyChanged += (_, e) =>
		{
			if (isArmed && e.PropertyName == VisualElement.TranslationYProperty.PropertyName && view.TranslationY == originalTranslationY)
			{
				isArmed = false;
				firstToRunTask = CreateToRun(toRunName).Animate(view, firstToRunCancellation.Token);
				dispatcher.IsQueueing = true;
				firstToRunCancellation.Cancel();
				dispatcher.IsQueueing = false;
			}
			else if (firstToRunTask is not null && secondToRunTask is null && e.PropertyName == property.PropertyName && rig.GetValue(property) == originalValues[property])
			{
				secondToRunTask = CreateToRun(toRunName).Animate(view, TestContext.Current.CancellationToken);
			}
		};

		var bounceTask = new BounceAnimation { Length = replacedRunLength }.Animate(view, TestContext.Current.CancellationToken);

		for (var frame = 0; frame < 4 || view.TranslationY == originalTranslationY; frame++)
		{
			Assert.True(frame < 40, "the Bounce never left its resting value");
			rig.FireFrame();
		}

		isArmed = true;
		var seekerTask = CreateSeeker(seekerName).Animate(view, TestContext.Current.CancellationToken);
		isArmed = false;
		Assert.True(firstToRunTask is not null && dispatcher.QueuedWorkCount > 0, "the first To run did not start, or its token's abort was not queued");
		Assert.True(secondToRunTask is not null, "the restore of the first To run did not start the second one");
		rig.RunPostedWork();
		var isTheSecondToRunOverOneTurnAfterTheSeekersStart = secondToRunTask.IsCompleted;
		dispatcher.RunQueuedWork();
		rig.PumpUntil(() => seekerTask.IsCompleted && bounceTask.IsCompleted && firstToRunTask.IsCompleted && secondToRunTask.IsCompleted && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{seekerName} + {toRunName}: {rig.DescribeSync(property)} (original {originalValues[property]}), seeker {seekerTask.Status}, first To run {firstToRunTask.Status}, second To run {secondToRunTask.Status}");
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(isTheSecondToRunOverOneTurnAfterTheSeekersStart, "the seeker stops the second To run as it starts: " + description);
		Assert.Equal(TaskStatus.Canceled, firstToRunTask.Status);
		Assert.Equal(TaskStatus.RanToCompletion, secondToRunTask.Status);
		Assert.Equal(TaskStatus.RanToCompletion, seekerTask.Status);
		Assert.True(MatrixValues.AnimatableProperties.All(animatable => rig.GetValue(animatable) == originalValues[animatable]), "P1: every property ends at its original value: " + description);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();
		Assert.True(rig.IsInSync(property), "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);
	}

	public static TheoryData<string> EveryTickerTiming { get; } = [.. Enum.GetValues<TickerTiming>().Select(timing => timing.ToString())];

	public static TheoryData<string, string> SeekersAndTheToRunsOfTheirProperties { get; } = [.. EnumerateSeekersAndTheToRunsOfTheirProperties().Select(pair => (pair.Seeker, pair.ToRun))];

	static BindableProperty GetProperty(string toRunName) => toRunName is nameof(ScaleAnimation) ? VisualElement.ScaleProperty : VisualElement.RotationProperty;

	static BaseAnimation CreateToRun(string toRunName) => toRunName is nameof(ScaleAnimation) ? new ScaleAnimation { Length = toRunLength } : new RotateAnimation { Length = toRunLength };

	static BaseAnimation CreateSeeker(string seekerName) => seekerName switch
	{
		nameof(TadaAnimation) => new TadaAnimation { Length = seekerLength },
		nameof(HeartbeatAnimation) => new HeartbeatAnimation { Length = seekerLength },
		nameof(SwingAnimation) => new SwingAnimation { Length = seekerLength },
		_ => new WobbleAnimation { Length = seekerLength }
	};

	static List<double> RecordTheChanges(VisualElement view, BindableProperty property)
	{
		var changes = new List<double>();
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == property.PropertyName)
			{
				changes.Add((double)view.GetValue(property));
			}
		};

		return changes;
	}

	static IEnumerable<(string Seeker, string ToRun)> EnumerateSeekersAndTheToRunsOfTheirProperties() =>
	[
		(nameof(TadaAnimation), nameof(ScaleAnimation)),
		(nameof(HeartbeatAnimation), nameof(ScaleAnimation)),
		(nameof(TadaAnimation), nameof(RotateAnimation)),
		(nameof(SwingAnimation), nameof(RotateAnimation)),
		(nameof(WobbleAnimation), nameof(RotateAnimation)),
	];

	static TheoryData<string, string, Start, Ending, string> BuildRows()
	{
		var rows = new TheoryData<string, string, Start, Ending, string>();

		foreach (var (seeker, toRun) in EnumerateSeekersAndTheToRunsOfTheirProperties())
		{
			foreach (var start in Enum.GetValues<Start>())
			{
				// Only Tada aborts the To animation of another property after that of the To run's property; only Swing writes an anchor
				if ((start is Start.InsideTheContinuationOfTheAppsAnimationOfTheOtherProperty && (seeker, toRun) is not (nameof(TadaAnimation), nameof(ScaleAnimation)))
					|| (start is Start.InsideSwingsAnchorWrite && seeker is not nameof(SwingAnimation)))
				{
					continue;
				}

				foreach (var ending in Enum.GetValues<Ending>())
				{
					foreach (var timing in Enum.GetValues<TickerTiming>())
					{
						rows.Add(seeker, toRun, start, ending, timing.ToString());
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, string, string> BuildSeekersAndToRunsWithEveryTickerTiming()
	{
		var rows = new TheoryData<string, string, string>();

		foreach (var (seeker, toRun) in EnumerateSeekersAndTheToRunsOfTheirProperties())
		{
			foreach (var timing in Enum.GetValues<TickerTiming>())
			{
				rows.Add(seeker, toRun, timing.ToString());
			}
		}

		return rows;
	}

	sealed class PlayAnimationTriggerAction(Func<BaseAnimation> createAnimation, List<Task> startedTasks) : TriggerAction<VisualElement>
	{
		protected override void Invoke(VisualElement sender) => startedTasks.Add(createAnimation().Animate(sender, TestContext.Current.CancellationToken));
	}

	// The UI thread's dispatcher as seen from another thread while asked to: a token cancelled there queues its abort until the UI thread gets to it
	sealed class DispatcherThatQueuesWhileAskedTo : IDispatcher
	{
		readonly Queue<Action> queuedWork = new();

		public bool IsQueueing { get; set; }

		public int QueuedWorkCount => queuedWork.Count;

		public bool IsDispatchRequired => IsQueueing;

		public IDispatcherTimer CreateTimer() => throw new NotSupportedException();

		public bool Dispatch(Action action)
		{
			if (IsQueueing)
			{
				queuedWork.Enqueue(action);
			}
			else
			{
				action();
			}

			return true;
		}

		public bool DispatchDelayed(TimeSpan delay, Action action) => throw new NotSupportedException();

		public void RunQueuedWork()
		{
			while (queuedWork.TryDequeue(out var work))
			{
				work();
			}
		}
	}

	sealed class SingleDispatcherProvider(IDispatcher dispatcher) : IDispatcherProvider
	{
		public IDispatcher GetForCurrentThread() => dispatcher;
	}
}