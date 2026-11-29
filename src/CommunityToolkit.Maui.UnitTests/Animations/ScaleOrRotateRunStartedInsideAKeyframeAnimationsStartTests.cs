using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// A keyframe animation stops the running ScaleAnimation or RotateAnimation of its properties when it starts, and so also one that app code starts inside that start:
// in the restore of the keyframe animation it replaced, or in a continuation that runs inside its aborts. The app's own .NET MAUI animation started there still reaches its target (AnimationWriteContract.md, Stopped)
public class ScaleOrRotateRunStartedInsideAKeyframeAnimationsStartTests : BaseAnimationTest
{
	const uint replacedRunLength = 1200;
	const uint keyframeAnimationLength = 480;
	const uint scaleOrRotateRunLength = 320;
	const uint appsAnimationLength = 160;
	const int framesBeforeTheCancellation = 4;

	public enum Start
	{
		InsideTheRestoreOfTheReplacedBounce,
		InsideTheRestoreOfTheReplacedKeyframeAnimationOfTheSameProperty,
		InsideTheContinuationOfTheAppsAnimationOfTheOtherProperty,
		InsideTheRestoreThroughAnAnimationBehavior,
		InsideTheContinuationOfTheAppsAnimationOfTheSameProperty,
		InsideSwingsAnchorWrite,
	}

	public enum Ending
	{
		NaturalEnd,
		ScaleOrRotateRunsTokenCancelled,
		KeyframeAnimationsTokenCancelled,
	}

	public static TheoryData<string, string, Start, Ending, string> Rows { get; } = BuildRows();

	public static TheoryData<string, string, string> KeyframeAnimationsAndScaleOrRotateRunsWithEveryTickerTiming { get; } = BuildKeyframeAnimationsAndScaleOrRotateRunsWithEveryTickerTiming();

	public static TheoryData<string> EveryTickerTiming { get; } = [.. Enum.GetValues<TickerTiming>().Select(timing => timing.ToString())];

	public static TheoryData<string, string> KeyframeAnimationsAndTheScaleOrRotateRunsOfTheirProperties { get; } = [.. EnumerateKeyframeAnimationsAndTheScaleOrRotateRunsOfTheirProperties().Select(pair => (pair.KeyframeAnimation, pair.ScaleOrRotateRun))];

	[Theory]
	[MemberData(nameof(Rows))]
	public void Animate_ScaleOrRotateRunStartedInsideAKeyframeAnimationsStart_IsStoppedAndTheKeyframeAnimationReturnsTheViewToItsOriginalValues(string keyframeAnimationName, string scaleOrRotateRunName, Start start, Ending ending, string tickerTimingName)
	{
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var view = rig.View;
		var property = GetProperty(scaleOrRotateRunName);
		var originalValues = MatrixValues.AnimatableProperties.ToDictionary(animatable => animatable, rig.GetValue);
		using var scaleOrRotateRunCancellation = new CancellationTokenSource();
		using var keyframeAnimationCancellation = new CancellationTokenSource();
		Task? scaleOrRotateRunTask = null;
		Task? replacedTask = null;
		Task? appsAnimationTask = null;
		var isArmed = false;

		void StartTheScaleOrRotateRun() => scaleOrRotateRunTask = CreateScaleOrRotateRun(scaleOrRotateRunName).Animate(view, scaleOrRotateRunCancellation.Token);

		var watchedProperty = start switch
		{
			Start.InsideTheRestoreOfTheReplacedKeyframeAnimationOfTheSameProperty => property,
			Start.InsideSwingsAnchorWrite => VisualElement.AnchorYProperty,
			_ => VisualElement.TranslationYProperty
		};
		var watchedValue = start is Start.InsideSwingsAnchorWrite ? 0 : originalValues[watchedProperty];
		view.PropertyChanged += (_, e) =>
		{
			if (isArmed && e.PropertyName == watchedProperty.PropertyName && rig.GetValue(watchedProperty) == watchedValue)
			{
				isArmed = false;
				StartTheScaleOrRotateRun();
			}
		};

		switch (start)
		{
			case Start.InsideTheContinuationOfTheAppsAnimationOfTheOtherProperty:
				appsAnimationTask = AnimateTheOtherPropertyThenStartTheScaleOrRotateRunAsync();
				break;
			case Start.InsideTheContinuationOfTheAppsAnimationOfTheSameProperty:
				appsAnimationTask = AnimateTheSamePropertyThenStartTheScaleOrRotateRunAsync();
				break;
			case Start.InsideTheRestoreOfTheReplacedKeyframeAnimationOfTheSameProperty:
				replacedTask = (scaleOrRotateRunName is nameof(ScaleAnimation) ? (BaseAnimation)new HeartbeatAnimation { Length = replacedRunLength } : new SwingAnimation { Length = replacedRunLength }).Animate(view, TestContext.Current.CancellationToken);
				break;
			case Start.InsideSwingsAnchorWrite:
				break;
			default:
				replacedTask = new BounceAnimation { Length = replacedRunLength }.Animate(view, TestContext.Current.CancellationToken);
				break;
		}

		Task? keyframeAnimationTaskFromTheBehavior = null;
		var behavior = new AnimationBehavior { AnimationType = new MatrixBehaviorAnimation((target, token) => keyframeAnimationTaskFromTheBehavior = CreateKeyframeAnimation(keyframeAnimationName).Animate(target, token)) };
		view.Behaviors.Add(behavior);

		for (var frame = 0; frame < 4 || (replacedTask is not null && rig.GetValue(watchedProperty) == watchedValue); frame++)
		{
			Assert.True(frame < 40, "the replaced run never left its resting value");
			rig.FireFrame();
		}

		isArmed = start is not (Start.InsideTheContinuationOfTheAppsAnimationOfTheOtherProperty or Start.InsideTheContinuationOfTheAppsAnimationOfTheSameProperty);
		Task keyframeAnimationTask;

		if (start is Start.InsideTheRestoreThroughAnAnimationBehavior)
		{
			// The behavior's command swallows only the cancellation of the token it was given, which is the one the keyframe animation runs with
			behavior.AnimateCommand.Execute(keyframeAnimationCancellation.Token);
			keyframeAnimationTask = keyframeAnimationTaskFromTheBehavior ?? throw new InvalidOperationException("The behavior did not start the keyframe animation");
		}
		else
		{
			keyframeAnimationTask = CreateKeyframeAnimation(keyframeAnimationName).Animate(view, keyframeAnimationCancellation.Token);
		}

		isArmed = false;
		Assert.True(scaleOrRotateRunTask is not null, "the Scale or Rotate run did not start inside the keyframe animation's start");
		var changesAfterTheKeyframeAnimationsStart = RecordTheChanges(view, property);
		rig.RunPostedWork();
		var isTheScaleOrRotateRunOverOneTurnAfterTheKeyframeAnimationsStart = scaleOrRotateRunTask.IsCompleted;

		if (ending is not Ending.NaturalEnd)
		{
			for (var frame = 0; frame < framesBeforeTheCancellation; frame++)
			{
				rig.FireFrame();
			}

			(ending is Ending.ScaleOrRotateRunsTokenCancelled ? scaleOrRotateRunCancellation : keyframeAnimationCancellation).Cancel();
			rig.RunPostedWork();
		}

		rig.PumpUntil(() => keyframeAnimationTask.IsCompleted && scaleOrRotateRunTask.IsCompleted && (replacedTask?.IsCompleted ?? true) && (appsAnimationTask?.IsCompleted ?? true) && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var endValues = MatrixValues.AnimatableProperties.ToDictionary(animatable => animatable, rig.GetValue);
		var description = FormattableString.Invariant($"{keyframeAnimationName} + {scaleOrRotateRunName}, {start}, {ending}: {rig.DescribeSync(property)} (original {originalValues[property]}), changes after the keyframe animation's start [{string.Join(", ", changesAfterTheKeyframeAnimationsStart)}], keyframe animation {keyframeAnimationTask.Status}, Scale or Rotate run {scaleOrRotateRunTask.Status}, replaced {replacedTask?.Status}, app's animation {appsAnimationTask?.Status}");
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(MatrixValues.AnimatableProperties.All(animatable => endValues[animatable] == originalValues[animatable]), "P1: every property ends at its original value: " + description);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);

		// Swing's anchor write comes after the keyframe animation's trackers started, so the Scale or Rotate run started there gets the rotation and returns it itself
		if (start is Start.InsideSwingsAnchorWrite)
		{
			Assert.Equal(ending is Ending.ScaleOrRotateRunsTokenCancelled ? TaskStatus.Canceled : TaskStatus.RanToCompletion, scaleOrRotateRunTask.Status);
		}
		else
		{
			Assert.True(isTheScaleOrRotateRunOverOneTurnAfterTheKeyframeAnimationsStart, "the keyframe animation stops the Scale or Rotate run as it starts: " + description);
			Assert.True(scaleOrRotateRunTask.Status is TaskStatus.RanToCompletion, "the Scale or Rotate run ended before its token was cancelled (AnimationWriteContract.md P0-d): " + description);
			Assert.Equal(ending is Ending.KeyframeAnimationsTokenCancelled ? TaskStatus.Canceled : TaskStatus.RanToCompletion, keyframeAnimationTask.Status);
		}

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();
		Assert.True(rig.IsInSync(property), "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);

		// The keyframe animation aborts the .NET MAUI animation of this other property after that of the Scale or Rotate run's property, and this continuation runs inline inside that abort
		async Task AnimateTheOtherPropertyThenStartTheScaleOrRotateRunAsync()
		{
			await (property == VisualElement.ScaleProperty
				? view.RotateToAsync(view.Rotation, 5000, Easing.Linear, TestContext.Current.CancellationToken)
				: view.ScaleToAsync(view.Scale, 5000, Easing.Linear, TestContext.Current.CancellationToken));
			StartTheScaleOrRotateRun();
		}

		// .NET MAUI's abort loop still aborts the handle that this continuation's run takes, inside the same abort
		async Task AnimateTheSamePropertyThenStartTheScaleOrRotateRunAsync()
		{
			await (property == VisualElement.ScaleProperty
				? view.ScaleToAsync(view.Scale, 5000, Easing.Linear, TestContext.Current.CancellationToken)
				: view.RotateToAsync(view.Rotation, 5000, Easing.Linear, TestContext.Current.CancellationToken));
			StartTheScaleOrRotateRun();
		}
	}

	// The XAML way to react to a value: a Trigger whose EnterActions play the Scale or Rotate run each time a Bounce lands, so the Bounce's restore starts one inside the keyframe animation's start
	[Theory]
	[MemberData(nameof(KeyframeAnimationsAndScaleOrRotateRunsWithEveryTickerTiming))]
	public void Animate_TriggerWhoseEnterActionsPlayAScaleOrRotateRunWhenTheReplacedBounceLands_LeavesTheViewAtItsOriginalValue(string keyframeAnimationName, string scaleOrRotateRunName, string tickerTimingName)
	{
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var view = rig.View;
		var property = GetProperty(scaleOrRotateRunName);
		var originalValue = rig.GetValue(property);
		var scaleOrRotateRunTasks = new List<Task>();
		var landing = new Trigger(typeof(Label)) { Property = VisualElement.TranslationYProperty, Value = view.TranslationY };
		landing.EnterActions.Add(new PlayAnimationTriggerAction(() => CreateScaleOrRotateRun(scaleOrRotateRunName), scaleOrRotateRunTasks));
		view.Triggers.Add(landing);

		var bounceTask = new BounceAnimation { Length = replacedRunLength }.Animate(view, TestContext.Current.CancellationToken);

		for (var frame = 0; frame < 5; frame++)
		{
			rig.FireFrame();
		}

		var scaleOrRotateRunsBeforeTheKeyframeAnimation = scaleOrRotateRunTasks.Count;
		var keyframeAnimationTask = CreateKeyframeAnimation(keyframeAnimationName).Animate(view, TestContext.Current.CancellationToken);
		var scaleOrRotateRunsStartedInsideTheKeyframeAnimationsStart = scaleOrRotateRunTasks.Count - scaleOrRotateRunsBeforeTheKeyframeAnimation;
		rig.PumpUntil(() => keyframeAnimationTask.IsCompleted && bounceTask.IsCompleted && scaleOrRotateRunTasks.All(task => task.IsCompleted) && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{keyframeAnimationName} + {scaleOrRotateRunName}: Scale or Rotate runs before the keyframe animation {scaleOrRotateRunsBeforeTheKeyframeAnimation}, inside its start {scaleOrRotateRunsStartedInsideTheKeyframeAnimationsStart}, {rig.DescribeSync(property)} (original {originalValue}), keyframe animation {keyframeAnimationTask.Status}, Scale or Rotate runs {string.Join(", ", scaleOrRotateRunTasks.Select(task => task.Status))}");
		Assert.True(scaleOrRotateRunsStartedInsideTheKeyframeAnimationsStart > 0, description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.GetValue(property) == originalValue && rig.IsInSync(property), description);

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();
		Assert.True(rig.IsInSync(property), "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);
	}

	// The app's own .NET MAUI animation started in the replaced keyframe animation's restore gets the property in the keyframe animation's first frame, as one started while the keyframe animation runs does
	[Theory]
	[MemberData(nameof(KeyframeAnimationsAndScaleOrRotateRunsWithEveryTickerTiming))]
	public void Animate_AppsOwnMauiAnimationStartedInsideTheRestoreOfTheReplacedBounce_ReachesItsTarget(string keyframeAnimationName, string scaleOrRotateRunName, string tickerTimingName)
	{
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var view = rig.View;
		var property = GetProperty(scaleOrRotateRunName);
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
		var keyframeAnimationTask = CreateKeyframeAnimation(keyframeAnimationName).Animate(view, TestContext.Current.CancellationToken);
		isArmed = false;
		Assert.True(appsAnimationTask is not null, "the app's animation did not start inside the keyframe animation's start");
		rig.PumpUntil(() => keyframeAnimationTask.IsCompleted && bounceTask.IsCompleted && appsAnimationTask.IsCompleted && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{keyframeAnimationName} + the app's {scaleOrRotateRunName}: {rig.DescribeSync(property)} (the app's target {appsTarget}), keyframe animation {keyframeAnimationTask.Status}, app's animation {appsAnimationTask.Status} (aborted {wasTheAppsAnimationAborted})");
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(wasTheAppsAnimationAborted is false, "the app's animation was aborted: " + description);
		Assert.True(Math.Abs(rig.GetValue(property) - appsTarget) <= 1e-9 && rig.IsInSync(property), description);

		async Task AnimateAsTheAppAsync() => wasTheAppsAnimationAborted = await (property == VisualElement.ScaleProperty
			? view.ScaleToAsync(appsTarget, appsAnimationLength, Easing.Linear, TestContext.Current.CancellationToken)
			: view.RotateToAsync(appsTarget, appsAnimationLength, Easing.Linear, TestContext.Current.CancellationToken));
	}

	// A ScaleAnimation that the keyframe animation's start aborted inside a frame's write settles only once that write returned, and the app's own ScaleToAsync that a
	// continuation inside the keyframe animation's aborts starts meanwhile is still the app's: it gets the scale
	[Theory]
	[MemberData(nameof(EveryTickerTiming))]
	public void Animate_AppsScaleToAsyncStartedInsideTheStartOfAKeyframeAnimationThatAScaleAnimationsFrameStarted_ReachesItsTarget(string tickerTimingName)
	{
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var view = rig.View;
		var originalRotation = view.Rotation;
		var appsTarget = MatrixValues.GetMauiAnimationTarget(VisualElement.ScaleProperty);
		bool? wasTheAppsScaleToAsyncAborted = null;
		Task? keyframeAnimationTask = null;
		var appsSequenceTask = RotateThenScaleAsync();
		var scaleTask = new ScaleAnimation { Length = scaleOrRotateRunLength }.Animate(view, TestContext.Current.CancellationToken);
		var scaleChanges = 0;
		view.PropertyChanged += (_, e) =>
		{
			if (keyframeAnimationTask is null && e.PropertyName == VisualElement.ScaleProperty.PropertyName && ++scaleChanges is 3)
			{
				keyframeAnimationTask = new TadaAnimation { Length = keyframeAnimationLength }.Animate(view, TestContext.Current.CancellationToken);
			}
		};

		rig.PumpUntil(() => keyframeAnimationTask?.IsCompleted is true && scaleTask.IsCompleted && appsSequenceTask.IsCompleted && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{rig.DescribeSync(VisualElement.ScaleProperty)} (the app's target {appsTarget}); {rig.DescribeSync(VisualElement.RotationProperty)} (original {originalRotation}); keyframe animation {keyframeAnimationTask?.Status}, ScaleAnimation {scaleTask.Status}, app's ScaleToAsync aborted {wasTheAppsScaleToAsyncAborted}");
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

	// A token cancelled off the UI thread queues its abort, so the keyframe animation's stop of that Scale or Rotate run restores the view, from the frame the ticker fired inside the Scale or Rotate run's start,
	// and the PropertyChanged of that restore starts one more Scale or Rotate run, which the keyframe animation stops too
	[Theory]
	[MemberData(nameof(KeyframeAnimationsAndTheScaleOrRotateRunsOfTheirProperties))]
	public void Animate_ScaleOrRotateRunStartedInTheRestoreOfAScaleOrRotateRunThatTheKeyframeAnimationStopped_IsStoppedToo(string keyframeAnimationName, string scaleOrRotateRunName)
	{
		// The tests run one at a time, and BaseTest sets the provider again for the next one
		var dispatcher = new DispatcherThatQueuesWhileAskedTo();
		DispatcherProvider.SetCurrent(new SingleDispatcherProvider(dispatcher));
		using var rig = new ManualFrameRig(TickerTiming.TickerRestartsInsideStart);
		var view = rig.View;
		var property = GetProperty(scaleOrRotateRunName);
		var originalValues = MatrixValues.AnimatableProperties.ToDictionary(animatable => animatable, rig.GetValue);
		var originalTranslationY = view.TranslationY;
		using var firstScaleOrRotateRunCancellation = new CancellationTokenSource();
		Task? firstScaleOrRotateRunTask = null;
		Task? secondScaleOrRotateRunTask = null;
		var isArmed = false;
		view.PropertyChanged += (_, e) =>
		{
			if (isArmed && e.PropertyName == VisualElement.TranslationYProperty.PropertyName && view.TranslationY == originalTranslationY)
			{
				isArmed = false;
				firstScaleOrRotateRunTask = CreateScaleOrRotateRun(scaleOrRotateRunName).Animate(view, firstScaleOrRotateRunCancellation.Token);
				dispatcher.IsQueueing = true;
				firstScaleOrRotateRunCancellation.Cancel();
				dispatcher.IsQueueing = false;
			}
			else if (firstScaleOrRotateRunTask is not null && secondScaleOrRotateRunTask is null && e.PropertyName == property.PropertyName && rig.GetValue(property) == originalValues[property])
			{
				secondScaleOrRotateRunTask = CreateScaleOrRotateRun(scaleOrRotateRunName).Animate(view, TestContext.Current.CancellationToken);
			}
		};

		var bounceTask = new BounceAnimation { Length = replacedRunLength }.Animate(view, TestContext.Current.CancellationToken);

		for (var frame = 0; frame < 4 || view.TranslationY == originalTranslationY; frame++)
		{
			Assert.True(frame < 40, "the Bounce never left its resting value");
			rig.FireFrame();
		}

		isArmed = true;
		var keyframeAnimationTask = CreateKeyframeAnimation(keyframeAnimationName).Animate(view, TestContext.Current.CancellationToken);
		isArmed = false;
		Assert.True(firstScaleOrRotateRunTask is not null && dispatcher.QueuedWorkCount > 0, "the first Scale or Rotate run did not start, or its token's abort was not queued");
		Assert.True(secondScaleOrRotateRunTask is not null, "the restore of the first Scale or Rotate run did not start the second one");
		rig.RunPostedWork();
		var isTheSecondScaleOrRotateRunOverOneTurnAfterTheKeyframeAnimationsStart = secondScaleOrRotateRunTask.IsCompleted;
		dispatcher.RunQueuedWork();
		rig.PumpUntil(() => keyframeAnimationTask.IsCompleted && bounceTask.IsCompleted && firstScaleOrRotateRunTask.IsCompleted && secondScaleOrRotateRunTask.IsCompleted && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{keyframeAnimationName} + {scaleOrRotateRunName}: {rig.DescribeSync(property)} (original {originalValues[property]}), keyframe animation {keyframeAnimationTask.Status}, first Scale or Rotate run {firstScaleOrRotateRunTask.Status}, second Scale or Rotate run {secondScaleOrRotateRunTask.Status}");
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(isTheSecondScaleOrRotateRunOverOneTurnAfterTheKeyframeAnimationsStart, "the keyframe animation stops the second Scale or Rotate run as it starts: " + description);
		Assert.Equal(TaskStatus.Canceled, firstScaleOrRotateRunTask.Status);
		Assert.Equal(TaskStatus.RanToCompletion, secondScaleOrRotateRunTask.Status);
		Assert.Equal(TaskStatus.RanToCompletion, keyframeAnimationTask.Status);
		Assert.True(MatrixValues.AnimatableProperties.All(animatable => rig.GetValue(animatable) == originalValues[animatable]), "P1: every property ends at its original value: " + description);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();
		Assert.True(rig.IsInSync(property), "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);
	}

	static BindableProperty GetProperty(string scaleOrRotateRunName) => scaleOrRotateRunName is nameof(ScaleAnimation) ? VisualElement.ScaleProperty : VisualElement.RotationProperty;

	static BaseAnimation CreateScaleOrRotateRun(string scaleOrRotateRunName) => scaleOrRotateRunName is nameof(ScaleAnimation) ? new ScaleAnimation { Length = scaleOrRotateRunLength } : new RotateAnimation { Length = scaleOrRotateRunLength };

	static BaseAnimation CreateKeyframeAnimation(string keyframeAnimationName) => keyframeAnimationName switch
	{
		nameof(TadaAnimation) => new TadaAnimation { Length = keyframeAnimationLength },
		nameof(HeartbeatAnimation) => new HeartbeatAnimation { Length = keyframeAnimationLength },
		nameof(SwingAnimation) => new SwingAnimation { Length = keyframeAnimationLength },
		_ => new WobbleAnimation { Length = keyframeAnimationLength }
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

	static IEnumerable<(string KeyframeAnimation, string ScaleOrRotateRun)> EnumerateKeyframeAnimationsAndTheScaleOrRotateRunsOfTheirProperties() =>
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

		foreach (var (keyframeAnimation, scaleOrRotateRun) in EnumerateKeyframeAnimationsAndTheScaleOrRotateRunsOfTheirProperties())
		{
			foreach (var start in Enum.GetValues<Start>())
			{
				// Only Tada aborts the .NET MAUI animation of another property after that of the Scale or Rotate run's property; only Swing writes an anchor
				if ((start is Start.InsideTheContinuationOfTheAppsAnimationOfTheOtherProperty && (keyframeAnimation, scaleOrRotateRun) is not (nameof(TadaAnimation), nameof(ScaleAnimation)))
					|| (start is Start.InsideSwingsAnchorWrite && keyframeAnimation is not nameof(SwingAnimation)))
				{
					continue;
				}

				foreach (var ending in Enum.GetValues<Ending>())
				{
					foreach (var timing in Enum.GetValues<TickerTiming>())
					{
						rows.Add(keyframeAnimation, scaleOrRotateRun, start, ending, timing.ToString());
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, string, string> BuildKeyframeAnimationsAndScaleOrRotateRunsWithEveryTickerTiming()
	{
		var rows = new TheoryData<string, string, string>();

		foreach (var (keyframeAnimation, scaleOrRotateRun) in EnumerateKeyframeAnimationsAndTheScaleOrRotateRunsOfTheirProperties())
		{
			foreach (var timing in Enum.GetValues<TickerTiming>())
			{
				rows.Add(keyframeAnimation, scaleOrRotateRun, timing.ToString());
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