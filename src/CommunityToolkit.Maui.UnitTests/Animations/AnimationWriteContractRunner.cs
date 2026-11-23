using System.Collections;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Microsoft.Maui.Animations;
using MauiViewExtensions = Microsoft.Maui.Controls.ViewExtensions;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// UnderlyingValue is "the value sources as found" for a chain in which nothing else wrote
enum ChainOutcome
{
	UnderlyingValue,
	OriginalValueAsAHandlerValue,
	OriginalValueAsALocalValue,
}

enum ReplayedWriteKind
{
	LocalValue,
	SourceValue,
	SourceRefreshAll,
	BindingContextItem,
	VisualState,
	ClearedValue,
	StyleAssigned,
	ChainStarted,
	ChainEnded,
}

// Limit L2 covers only an equal write made inside a write of the property: between frames the stored box tells it from the animation's own write
sealed record ReplayedWrite(ReplayedWriteKind Kind, double Value = double.NaN, string StateName = "", bool IsAnEqualWriteInsideAWrite = false);

sealed record PropertySnapshot(string PropertyName, double ViewValue, double PlatformValue, double LastNotifiedValue);

sealed record ViewSnapshot(string Moment, IReadOnlyList<PropertySnapshot> Properties, double? TwoWaySourceValue, double? ExpectedTwoWaySourceValue);

sealed record RunFacts(string Label, TaskStatus Status, Exception? Exception, bool WasCancelledBeforeItEnded, Exception? ThrownInsideItsWriteBeforeItEnded,
	IReadOnlyList<string> PropertiesBeingSetWithQueuedWritesWhenItEnded, IReadOnlyDictionary<string, double> ValuesWhenItEnded, bool WasTheLastToEnd, bool DidAnythingActAfterItEnded);

sealed record ChainFacts(int Index, bool DidAnotherWriterWrite, bool WereAllOtherWritesEqualToTheValueTheyReplaced);

// What the shadow showed at a moment of the end, so a desync that .NET MAUI makes without any run is not blamed on the runs
sealed record ShadowMoment(string Moment, double ViewValue, double LastNotifiedValue, double? TwoWaySourceValue);

sealed record ExpectedOutcome(string Name, IReadOnlyList<ChainOutcome> ChainOutcomes, double EndValue, double ValueAfterTheLaterChange, IReadOnlyList<ShadowMoment> Moments);

sealed class MatrixOutcome
{
	public required MatrixScenario Scenario { get; init; }

	public List<string> ScenarioProblems { get; } = [];

	public List<RunFacts> Runs { get; } = [];

	public List<string> EscapedExceptions { get; } = [];

	public List<Exception> EscapedHandlerExceptions { get; } = [];

	public List<ViewSnapshot> Snapshots { get; } = [];

	public List<string> ChangesAfterTheLastRunEnded { get; } = [];

	public List<ChainFacts> Chains { get; } = [];

	public List<ExpectedOutcome> ExpectedOutcomes { get; } = [];

	public string? StuckPropertyName { get; set; }

	public double ValueOfTheThrowingWrite { get; set; } = double.NaN;

	public double PlatformValueBeforeTheThrowingWrite { get; set; } = double.NaN;

	public Exception? ThrownException { get; set; }

	public bool WasTheTwoWaySourceOutOfSyncAtTheThrow { get; set; }

	public double ActualEndValue { get; set; } = double.NaN;

	public double ActualValueAfterTheLaterChange { get; set; } = double.NaN;

	public double ValueTheAmbiguousWriteWrote { get; set; } = double.NaN;

	public bool WasTheReactionRunAbortedAtOnce { get; set; }

	public bool WasTheAppsOwnAnimationAborted { get; set; }

	public string? OtherAnimatedPropertyWrittenByTheApp { get; set; }

	public double ValueTheAppWroteToTheOtherAnimatedProperty { get; set; } = double.NaN;

	public required string Trace { get; set; }
}

// Frames run only when the test fires them, and every continuation posted between two frames runs before the next one, as on a UI thread
sealed class ManualFrameLoop : SynchronizationContext
{
	readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> postedWork = new();

	public List<Exception> EscapedExceptions { get; } = [];

	public bool HasPostedWork => !postedWork.IsEmpty;

	public override void Post(SendOrPostCallback d, object? state) => postedWork.Enqueue((d, state));

	public override void Send(SendOrPostCallback d, object? state) => d(state);

	public override SynchronizationContext CreateCopy() => this;

	public void RunPostedWork()
	{
		// A continuation that keeps posting itself would otherwise hang the test instead of failing the row
		for (var count = 0; count < 100_000 && postedWork.TryDequeue(out var work); count++)
		{
			try
			{
				work.Callback(work.State);
			}
			catch (Exception exception)
			{
				EscapedExceptions.Add(exception);
			}
		}
	}
}

// The mock ticker of EnableAnimations fires its first frame inside Start; a device ticker fires it on the next vsync
sealed class ManualFrameTicker(bool shouldFireInsideStart) : Ticker
{
	bool isRunning;

	public override bool IsRunning => isRunning;

	public int FireCount { get; private set; }

	public int FiringDepth { get; private set; }

	public List<Exception> EscapedExceptions { get; } = [];

	public override void Start()
	{
		if (isRunning)
		{
			return;
		}

		isRunning = true;

		if (shouldFireInsideStart)
		{
			FireFrame();
		}
	}

	public override void Stop() => isRunning = false;

	public void SwitchOffSystemAnimations() => SystemEnabled = false;

	public void FireFrame()
	{
		FireCount++;
		FiringDepth++;

		try
		{
			Fire?.Invoke();
		}
		catch (Exception exception)
		{
			EscapedExceptions.Add(exception);
		}
		finally
		{
			FiringDepth--;
		}
	}
}

// .NET MAUI hands a changed value to the platform view by calling the handler's mapper, which reads the value at that moment
sealed class PlatformViewRecorder
{
	readonly Dictionary<string, double> platformValues = new(StringComparer.Ordinal);

	public PlatformViewRecorder()
	{
		var mapper = new PropertyMapper<IView, IViewHandler>();

		foreach (var property in MatrixValues.AnimatableProperties)
		{
			mapper[property.PropertyName] = (_, view) => platformValues[property.PropertyName] = (double)((BindableObject)view).GetValue(property);
		}

		Mapper = mapper;
	}

	public IPropertyMapper Mapper { get; }

	public double GetPlatformValue(BindableProperty property) => platformValues.TryGetValue(property.PropertyName, out var value) ? value : double.NaN;
}

sealed class MatrixBindingSource : INotifyPropertyChanged
{
	public event PropertyChangedEventHandler? PropertyChanged;

	public bool ShouldIgnoreEqualValues { get; init; }

	public double Value
	{
		get;
		set
		{
			if (ShouldIgnoreEqualValues && field.Equals(value))
			{
				return;
			}

			field = value;
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
		}
	}

	public void RaiseRefreshAll() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
}

sealed class RoundingBackConverter : IValueConverter
{
	public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value;

	public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is double number ? Math.Round(number) : value;
}

sealed class MatrixHandlerException(string message) : Exception(message);

// AnimationBehavior starts its runs itself, so the run reports its Task through this wrapper
sealed class MatrixBehaviorAnimation(Func<VisualElement, CancellationToken, Task> startRun) : BaseAnimation
{
	public override Task Animate(VisualElement view, CancellationToken token = default) => startRun(view, token);
}

static class MatrixValues
{
	public const string NormalState = "Normal";
	public const string StateActiveAtTheStart = "Pressed";
	public const string StateTheWriterEnters = "Selected";
	public const string ResourceKey = "MatrixAnimatedValue";

	public static IReadOnlyList<BindableProperty> AnimatableProperties { get; } =
	[
		VisualElement.OpacityProperty,
		VisualElement.ScaleProperty,
		VisualElement.ScaleXProperty,
		VisualElement.ScaleYProperty,
		VisualElement.RotationProperty,
		VisualElement.RotationXProperty,
		VisualElement.RotationYProperty,
		VisualElement.TranslationXProperty,
		VisualElement.TranslationYProperty,
		VisualElement.AnchorXProperty,
		VisualElement.AnchorYProperty,
	];

	public static bool IsTranslation(BindableProperty property) => property == VisualElement.TranslationXProperty || property == VisualElement.TranslationYProperty;

	public static double GetLocalStartValue(BindableProperty property) => property.PropertyName switch
	{
		nameof(VisualElement.Opacity) => 0.9,
		nameof(VisualElement.Scale) => 0.8,
		nameof(VisualElement.ScaleX) => 1.1,
		nameof(VisualElement.ScaleY) => 0.9,
		nameof(VisualElement.Rotation) => 30,
		nameof(VisualElement.RotationX) => 20,
		nameof(VisualElement.RotationY) => 10,
		nameof(VisualElement.TranslationX) => 12,
		nameof(VisualElement.TranslationY) => 7,
		nameof(VisualElement.AnchorX) => 0.3,
		nameof(VisualElement.AnchorY) => 0.7,
		_ => throw new ArgumentOutOfRangeException(nameof(property), property.PropertyName, null)
	};

	public static double GetOtherWritersValue(BindableProperty property, double startValue) => Pick(property, 0.45, -66, startValue - 20);

	public static double GetOtherWritersSecondValue(BindableProperty property, double startValue) => Pick(property, 0.55, -77, startValue + 30);

	public static double GetLaterValue(BindableProperty property) => Pick(property, 0.35, 55, 40);

	public static double GetLaterLocalValue(BindableProperty property) => Pick(property, 0.25, 44, 25);

	public static double GetStateValueAtTheStart(BindableProperty property) => Pick(property, 0.95, 95, 95);

	public static double GetEnteredStateValue(BindableProperty property) => Pick(property, 0.65, 85, 85);

	public static double GetMauiAnimationTarget(BindableProperty property) => property == VisualElement.OpacityProperty ? 0.15 : Pick(property, 1.7, 222, 140);

	public static double GetValueThatStartsTheRun(BindableProperty property, double startValue) => Pick(property, 0.6, 66, startValue + 15);

	public static double GetDistanceAtWhichTheHandlerRejectsOrClamps(BindableProperty property) => Pick(property, 0.04, 2, 2);

	static bool IsRotation(BindableProperty property) => property == VisualElement.RotationProperty || property == VisualElement.RotationXProperty || property == VisualElement.RotationYProperty;

	static double Pick(BindableProperty property, double unitValue, double rotationValue, double translationValue) =>
		IsTranslation(property) ? translationValue : IsRotation(property) ? rotationValue : unitValue;
}

// Reads MAUI's internal state of a property only to observe it: library code never does this
static class BindablePropertyStateReader
{
	const int isBeingSetAttribute = 1 << 1;

	static readonly MethodInfo getContext = typeof(BindableObject).GetMethod("GetContext", BindingFlags.NonPublic | BindingFlags.Instance, [typeof(BindableProperty)])
		?? throw new InvalidOperationException("BindableObject.GetContext not found");

	public static (bool IsBeingSet, int QueuedWrites) Read(BindableObject bindable, BindableProperty property)
	{
		var context = getContext.Invoke(bindable, [property]);

		if (context is null)
		{
			return (false, 0);
		}

		var contextType = context.GetType();
		var attributes = System.Convert.ToInt32(contextType.GetField("Attributes")?.GetValue(context), CultureInfo.InvariantCulture);
		var queuedWrites = contextType.GetField("DelayedSetters")?.GetValue(context) as ICollection;

		return ((attributes & isBeingSetAttribute) is not 0, queuedWrites?.Count ?? 0);
	}
}

sealed class MatrixScenarioRunner : IDisposable
{
	const int writeFrame = 3;
	const int endingFrame = 6;
	const int frameOfTheSecondWriteInTheRunThatTookOver = 2;
	const int maximumFrames = 1500;
	const int quietFrameCount = 4;

	static readonly ConcurrentDictionary<(MatrixAnimation, TickerTiming), int> finalWriteFrames = new();

	readonly MatrixScenario scenario;
	readonly ManualFrameLoop loop = new();
	readonly ManualFrameTicker ticker;
	readonly PlatformViewRecorder platformView = new();
	readonly Label view = new();
	readonly BindableProperty property;
	readonly IReadOnlyList<BindableProperty> animatedProperties;
	readonly List<string> trace = [];
	readonly List<MatrixRun> runs = [];
	readonly List<ReplayedWrite> replayLog = [];
	readonly Dictionary<string, double> lastNotifiedValues = new(StringComparer.Ordinal);
	readonly MatrixOutcome outcome;
	readonly int finalWriteFrame;

	MatrixBindingSource? source;
	AnimationBehavior? behavior;
	string? pendingBehaviorRunLabel;
	CancellationTokenSource? pendingBehaviorCancellation;
	Task? appsMauiAnimationTask;
	MatrixRun? firstRun;
	MatrixRun? runThatTookOver;
	MatrixRun? reactionRun;
	int actCount;
	int endCount;
	int notificationCount;
	int notificationsOfTheRunThatTookOver;
	double originalValue;
	double lastAcceptedValue;
	double lastOtherWritersValue = double.NaN;
	bool isPerformingAnAct;
	bool isArmedToStartTheFirstRun;
	bool isFirstWriteDone;
	bool isSecondWriteDone;
	bool hasEndingStarted;
	bool hasEndingActionStarted;
	bool isScenarioOver;
	bool isEndingDone;
	bool isReactionDone;
	bool isSystemAnimationsSwitchDone;
	bool isFollowUpWriteDone;
	bool isThirdRunStarted;
	bool isFollowUpCancelDone;
	bool hasTheFirstRunLeftTheOriginalValue;

	MatrixScenarioRunner(MatrixScenario scenario, int finalWriteFrame)
	{
		this.scenario = scenario;
		this.finalWriteFrame = finalWriteFrame;
		ticker = new ManualFrameTicker(scenario.Timing is TickerTiming.TickerRestartsInsideStart);
		property = MatrixAnimations.GetPrimaryProperty(scenario.Animation);
		animatedProperties = [.. MatrixAnimations.GetAnimatedProperties(scenario.Animation).Concat(MatrixAnimations.GetAnimatedProperties(scenario.SecondAnimation)).Distinct()];
		outcome = new MatrixOutcome { Scenario = scenario, Trace = string.Empty };
	}

	int FrameOfTheLastNotification { get; set; }

	bool IsOutsideAnAct => !isPerformingAnAct;

	bool IsFirstRunRunning => firstRun is not null && !firstRun.HasEnded;

	// Heartbeat and Bounce pass their original value in mid-run frames, and a translation passes the value it rides on, where ending the run would restore nothing and raise no PropertyChanged.
	// A handler that rejects every frame keeps the view at its original value for good
	bool IsAwayFromTheOriginalValue => scenario.Moment is WriteMoment.OnEveryFrame
		|| ((double)view.GetValue(property) != originalValue && (double)view.GetValue(property) != lastOtherWritersValue);

	public static MatrixOutcome Run(MatrixScenario scenario)
	{
		using var runner = new MatrixScenarioRunner(scenario, GetFrameOfTheFinalWrite(scenario.Animation, scenario.Timing));

		return runner.Run();
	}

	public void Dispose()
	{
		pendingBehaviorCancellation?.Dispose();

		foreach (var run in runs)
		{
			run.Cancellation.Dispose();
		}
	}

	// Measured by a calibration run, because the halves and keyframes of each animation end in a different frame
	static int GetFrameOfTheFinalWrite(MatrixAnimation animation, TickerTiming timing) => finalWriteFrames.GetOrAdd((animation, timing), static key =>
	{
		using var calibration = new MatrixScenarioRunner(new MatrixScenario(key.Item1, StartingValueSource.LocalValue, OtherWrite.None, WriteMoment.None, RunEnding.NaturalEnd, key.Item2) { Family = "calibration" }, int.MaxValue);
		calibration.Run();

		return calibration.FrameOfTheLastNotification;
	});

	static MatrixBindingSource? ApplyStartingValueSource(Label target, BindableProperty property, MatrixScenario scenario)
	{
		foreach (var animatable in MatrixValues.AnimatableProperties)
		{
			target.SetValue(animatable, MatrixValues.GetLocalStartValue(animatable));
		}

		var localValue = MatrixValues.GetLocalStartValue(property);

		if (scenario.Start is StartingValueSource.VisualStateSetterOverALocalValue || scenario.Write is OtherWrite.VisualStateEntered || scenario.SecondWrite is OtherWrite.VisualStateEntered)
		{
			var activeAtTheStart = new VisualState { Name = MatrixValues.StateActiveAtTheStart };
			activeAtTheStart.Setters.Add(new Setter { Property = property, Value = MatrixValues.GetStateValueAtTheStart(property) });
			var enteredByTheWriter = new VisualState { Name = MatrixValues.StateTheWriterEnters };
			enteredByTheWriter.Setters.Add(new Setter { Property = property, Value = MatrixValues.GetEnteredStateValue(property) });
			VisualStateManager.SetVisualStateGroups(target, [new VisualStateGroup { Name = "CommonStates", States = { new VisualState { Name = MatrixValues.NormalState }, activeAtTheStart, enteredByTheWriter } }]);
			VisualStateManager.GoToState(target, MatrixValues.NormalState);
		}

		switch (scenario.Start)
		{
			case StartingValueSource.DefaultValue:
				target.ClearValue(property);
				return null;

			case StartingValueSource.LocalValue:
				return null;

			case StartingValueSource.OneWayBinding:
				return Bind(target, property, new MatrixBindingSource { Value = localValue }, BindingMode.OneWay);

			case StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet:
				return Bind(target, property, new MatrixBindingSource { Value = localValue }, BindingMode.TwoWay);

			case StartingValueSource.TwoWayBindingWhoseSourceIgnoresEqualValues:
				return Bind(target, property, new MatrixBindingSource { Value = localValue, ShouldIgnoreEqualValues = true }, BindingMode.TwoWay);

			case StartingValueSource.TwoWayBindingOnAViewWithoutALocalValue:
				target.ClearValue(property);
				return Bind(target, property, new MatrixBindingSource { Value = (double)target.GetValue(property) }, BindingMode.TwoWay);

			case StartingValueSource.TwoWayBindingThatRoundsBack:
				var roundingSource = new MatrixBindingSource { Value = localValue };
				target.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay, new RoundingBackConverter(), source: roundingSource));
				return roundingSource;

			case StartingValueSource.StyleSetter:
				target.ClearValue(property);
				target.Style = CreateStyle(property, localValue);
				return null;

			case StartingValueSource.VisualStateSetterOverALocalValue:
				VisualStateManager.GoToState(target, MatrixValues.StateActiveAtTheStart);
				return null;

			case StartingValueSource.OneWayBindingThroughBindingContext:
				var item = new MatrixBindingSource { Value = localValue };
				target.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.OneWay));
				target.BindingContext = item;
				return item;

			case StartingValueSource.DynamicResource:
				target.ClearValue(property);
				target.Resources[MatrixValues.ResourceKey] = localValue;
				target.SetDynamicResource(property, MatrixValues.ResourceKey);
				return null;

			default:
				throw new ArgumentOutOfRangeException(nameof(scenario), scenario.Start, null);
		}
	}

	static MatrixBindingSource Bind(Label target, BindableProperty property, MatrixBindingSource bindingSource, BindingMode mode)
	{
		target.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), mode, source: bindingSource));

		return bindingSource;
	}

	static Style CreateStyle(BindableProperty property, double value) => new(typeof(Label)) { Setters = { new Setter { Property = property, Value = value } } };

	static void ApplyTheLaterChange(Label target, MatrixBindingSource? targetSource, BindableProperty property, StartingValueSource start)
	{
		var laterValue = MatrixValues.GetLaterValue(property);

		if (MatrixScenarios.IsBindingStart(start) && targetSource is not null)
		{
			targetSource.Value = laterValue;
		}
		else if (start is StartingValueSource.VisualStateSetterOverALocalValue)
		{
			VisualStateManager.GoToState(target, MatrixValues.NormalState);
		}
		else if (start is StartingValueSource.DynamicResource)
		{
			target.Resources[MatrixValues.ResourceKey] = laterValue;
		}
		else
		{
			target.Style = CreateStyle(property, laterValue);
		}
	}

	static IEnumerable<ChainOutcome[]> EnumerateChainOutcomes(int chainCount)
	{
		if (chainCount is 0)
		{
			yield return [];
			yield break;
		}

		foreach (var rest in EnumerateChainOutcomes(chainCount - 1))
		{
			foreach (var chainOutcome in Enum.GetValues<ChainOutcome>())
			{
				yield return [.. rest, chainOutcome];
			}
		}
	}

	MatrixOutcome Run()
	{
		var previousContext = SynchronizationContext.Current;
		SynchronizationContext.SetSynchronizationContext(loop);

		try
		{
			SetUp();
			StartTheScenario();
			PumpUntil(IsEveryActDoneAndEveryRunEnded, "every run to end");

			if (scenario.FollowUp is ChainFollowUp.SecondRunAfterRest)
			{
				PumpQuietFrames();
				PerformTheActionAtRest();
				var secondRun = StartRun("second run", scenario.SecondAnimation);
				PumpUntil(() => secondRun.Task.IsCompleted, "the second run to end");
			}

			PumpUntil(() => view.GetTickingAnimationCount() is 0 && appsMauiAnimationTask?.IsCompleted is not false, "every animation of the view to stop ticking");
			isScenarioOver = true;
			CheckThatNothingChangesAfterTheLastRun();
			RecordTheEnd();
			ComputeTheExpectedOutcomes();
		}
		catch (Exception exception)
		{
			outcome.ScenarioProblems.Add($"the scenario itself threw {exception.GetType().Name}: {exception.Message} at {exception.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}");
		}
		finally
		{
			SynchronizationContext.SetSynchronizationContext(previousContext);
		}

		outcome.EscapedExceptions.AddRange(ticker.EscapedExceptions.Concat(loop.EscapedExceptions).Select(exception => $"{exception.GetType().Name}: {exception.Message}"));
		outcome.EscapedHandlerExceptions.AddRange(ticker.EscapedExceptions.Concat(loop.EscapedExceptions).Where(exception => exception is MatrixHandlerException));
		outcome.Trace = string.Join(" ", trace.Count > 90 ? trace.Take(45).Append("...").Concat(trace.TakeLast(45)) : trace);

		return outcome;
	}

	void SetUp()
	{
		view.EnableAnimationsWithTicker(ticker, platformView.Mapper);
		source = ApplyStartingValueSource(view, property, scenario);

		foreach (var animatedProperty in animatedProperties)
		{
			lastNotifiedValues[animatedProperty.PropertyName] = (double)view.GetValue(animatedProperty);
		}

		view.PropertyChanged += RecordNotification;

		if (scenario.HandlerSubscription is HandlerSubscription.BeforeTheRun)
		{
			view.PropertyChanged += HandlePropertyChanged;
		}
	}

	void RecordNotification(object? sender, PropertyChangedEventArgs e)
	{
		if (animatedProperties.FirstOrDefault(animated => animated.PropertyName == e.PropertyName) is not BindableProperty notifiedProperty)
		{
			return;
		}

		var value = (double)view.GetValue(notifiedProperty);
		lastNotifiedValues[notifiedProperty.PropertyName] = value;
		notificationCount++;

		if (!isScenarioOver && !isPerformingAnAct && runs.Count > 0 && runs.TrueForAll(run => run.HasEnded) && appsMauiAnimationTask?.IsCompleted is not false)
		{
			outcome.ChangesAfterTheLastRunEnded.Add(FormattableString.Invariant($"{notifiedProperty.PropertyName} raised PropertyChanged ({value:0.####}) after every run's Task ended, outside any act of the scenario"));
		}

		if (notifiedProperty == property)
		{
			trace.Add(FormattableString.Invariant($"f{ticker.FireCount}:{value:0.####}"));

			if (firstRun is not null && !firstRun.HasEnded)
			{
				FrameOfTheLastNotification = FramesSince(firstRun);
				hasTheFirstRunLeftTheOriginalValue |= value != originalValue;
			}
		}
	}

	void StartTheScenario()
	{
		if (scenario.SystemAnimations is SystemAnimations.OffBeforeTheRun)
		{
			ticker.SwitchOffSystemAnimations();
		}

		switch (scenario.RunStart)
		{
			case RunStart.FromAppCode:
				StartTheFirstRun();
				break;

			case RunStart.InsideABindingSourceChangesPropertyChanged:
				isArmedToStartTheFirstRun = true;
				ChangeTheSource(MatrixValues.GetValueThatStartsTheRun(property, (double)view.GetValue(property)));
				break;

			case RunStart.InsideALocalWritesPropertyChanged:
				isArmedToStartTheFirstRun = true;
				WriteALocalValue(MatrixValues.GetValueThatStartsTheRun(property, (double)view.GetValue(property)));
				break;

			case RunStart.ByAnimationBehavior:
				behavior = new AnimationBehavior { AnimationType = new MatrixBehaviorAnimation((_, token) => StartRunFromBehavior(token)) };
				view.Behaviors.Add(behavior);
				ExecuteTheBehavior("first run");
				break;
		}

		if (firstRun is null)
		{
			outcome.ScenarioProblems.Add("the scenario did not happen: the first run never started");
			return;
		}

		if (scenario.Moment is WriteMoment.RightAfterAnimateReturns)
		{
			PerformWrite(scenario.Write, isSecondWrite: false);
		}

		if (scenario.Ending is RunEnding.TokenCancelledRightAfterAnimateReturns)
		{
			PerformTheEnding();
		}
	}

	void StartTheFirstRun()
	{
		isArmedToStartTheFirstRun = false;
		originalValue = (double)view.GetValue(property);
		lastAcceptedValue = originalValue;

		if (scenario.Ending is RunEnding.TokenCancelledBeforeAnimate)
		{
			hasEndingStarted = true;
			hasEndingActionStarted = true;
			isEndingDone = true;
			trace.Add("<token cancelled before Animate>");
		}

		firstRun = StartRun("first run", scenario.Animation, isTokenCancelledBeforeTheStart: scenario.Ending is RunEnding.TokenCancelledBeforeAnimate);

		if (scenario.HandlerSubscription is HandlerSubscription.AfterAnimateReturns)
		{
			view.PropertyChanged += HandlePropertyChanged;
		}
	}

	MatrixRun StartRun(string label, MatrixAnimation animation, bool isTokenCancelledBeforeTheStart = false)
	{
		var cancellation = new CancellationTokenSource();

		if (isTokenCancelledBeforeTheStart)
		{
			cancellation.Cancel();
		}

		var run = StartRunCore(label, cancellation, () => MatrixAnimations.Create(animation).Animate(view, cancellation.Token));

		run.WasCancelledBeforeItEnded |= isTokenCancelledBeforeTheStart;

		return run;
	}

	void ExecuteTheBehavior(string label)
	{
		pendingBehaviorRunLabel = label;
		pendingBehaviorCancellation = new CancellationTokenSource();
		behavior?.AnimateCommand.Execute(pendingBehaviorCancellation.Token);
	}

	Task StartRunFromBehavior(CancellationToken token)
	{
		var cancellation = pendingBehaviorCancellation ?? new CancellationTokenSource();
		var label = pendingBehaviorRunLabel ?? "behavior run";
		var run = StartRunCore(label, cancellation, () => MatrixAnimations.Create(label is "first run" ? scenario.Animation : scenario.SecondAnimation).Animate(view, token));

		if (label is "first run")
		{
			isArmedToStartTheFirstRun = false;
			firstRun = run;
		}

		return run.Task;
	}

	MatrixRun StartRunCore(string label, CancellationTokenSource cancellation, Func<Task> animate)
	{
		if (runs.TrueForAll(run => run.HasEnded))
		{
			replayLog.Add(new ReplayedWrite(ReplayedWriteKind.ChainStarted));
		}

		if (label is "first run")
		{
			originalValue = (double)view.GetValue(property);
			lastAcceptedValue = originalValue;
		}

		trace.Add($"[start {label}]");
		var run = new MatrixRun(label, cancellation, ticker.FireCount);
		runs.Add(run);

		// Assigned before the start: with the system's animations off every frame plays inside Animate
		if (label is "first run")
		{
			firstRun = run;
		}

		run.Task = animate();
		run.HasStartReturned = true;
		run.Task.ContinueWith(_ => RecordTheEndOf(run), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

		return run;
	}

	void RecordTheEndOf(MatrixRun run)
	{
		var queued = new List<string>();
		var values = new Dictionary<string, double>(StringComparer.Ordinal);

		foreach (var animatedProperty in animatedProperties)
		{
			var (isBeingSet, queuedWrites) = BindablePropertyStateReader.Read(view, animatedProperty);

			if (isBeingSet && queuedWrites > 0)
			{
				queued.Add(FormattableString.Invariant($"{animatedProperty.PropertyName} ({queuedWrites} queued)"));
			}

			values[animatedProperty.PropertyName] = (double)view.GetValue(animatedProperty);
		}

		run.PropertiesBeingSetWithQueuedWritesWhenItEnded = queued;
		run.ValuesWhenItEnded = values;
		run.ActCountWhenItEnded = actCount;
		run.EndOrder = ++endCount;
		run.FramesBeforeItEnded = FramesSince(run);
		trace.Add($"[{run.Label} {run.Task.Status}]");

		if (runs.TrueForAll(other => other.HasEnded))
		{
			replayLog.Add(new ReplayedWrite(ReplayedWriteKind.ChainEnded));
		}
	}

	int FramesSince(MatrixRun run) => ticker.FireCount - run.FireCountAtStart;

	bool IsInsideAFrameOfTheFirstRun(int frame)
	{
		if (firstRun is null || firstRun.HasEnded)
		{
			return false;
		}

		// With the system's animations off every frame plays inside Animate, without the ticker
		if (scenario.SystemAnimations is SystemAnimations.OffBeforeTheRun)
		{
			return (double)view.GetValue(property) != originalValue;
		}

		return ticker.FiringDepth > 0 && FramesSince(firstRun) >= frame;
	}

	bool IsTheFinalWriteOfTheFirstRun(double value)
	{
		if (firstRun is null || firstRun.HasEnded)
		{
			return false;
		}

		// With the system's animations off the frames play at once, so the calibrated frame count does not apply
		if (scenario.SystemAnimations is SystemAnimations.OffBeforeTheRun)
		{
			return hasTheFirstRunLeftTheOriginalValue && value == originalValue;
		}

		return ticker.FiringDepth > 0 && (FramesSince(firstRun) >= finalWriteFrame || isSystemAnimationsSwitchDone) && (MatrixValues.IsTranslation(property) || value == originalValue);
	}

	void HandlePropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName != property.PropertyName || isScenarioOver)
		{
			return;
		}

		var value = (double)view.GetValue(property);

		if (isArmedToStartTheFirstRun && !isPerformingAnAct)
		{
			StartTheFirstRun();
			return;
		}

		if (IsTheRestoresPropertyChanged(value))
		{
			PerformTheActsOfTheRestoresPropertyChanged();
		}

		// BindableObject drains the app's queued write after the animated write's handlers returned
		if (scenario.SecondMoment is WriteMoment.WhenTheFirstWriteLands && isFirstWriteDone && !isSecondWriteDone && IsOutsideAnAct && value == lastOtherWritersValue)
		{
			PerformWrite(scenario.SecondWrite, isSecondWrite: true);
		}

		if (!IsOutsideAnAct)
		{
			return;
		}

		if (scenario.Moment is WriteMoment.OnEveryFrame && IsInsideAFrameOfTheFirstRun(1))
		{
			RejectOrClampTheFrame(value);
		}

		if (!isFirstWriteDone && scenario.Moment is WriteMoment.InsideAFramesPropertyChanged && IsInsideAFrameOfTheFirstRun(writeFrame))
		{
			PerformWrite(scenario.Write, isSecondWrite: false);
		}

		if (!hasEndingStarted && MatrixScenarios.IsEndingInsideAHandler(scenario.Ending) && IsInsideAFrameOfTheFirstRun(endingFrame) && IsAwayFromTheOriginalValue)
		{
			PerformTheEnding();
		}
		else if (!hasEndingStarted && scenario.Ending is RunEnding.HandlerThrowsOnTheFinalWrite && IsTheFinalWriteOfTheFirstRun(value))
		{
			PerformTheEnding();
		}

		if (scenario.FollowUp is ChainFollowUp.NestedRunCancelledInsideItsThirdPropertyChanged && runThatTookOver is not null && !isFollowUpCancelDone && ++notificationsOfTheRunThatTookOver >= 3)
		{
			isFollowUpCancelDone = true;
			Act("cancel the run that took over", () => CancelRun(runThatTookOver));
		}
	}

	bool IsTheRestoresPropertyChanged(double value)
	{
		var isWaitingForTheRestore = (scenario.Moment is WriteMoment.InsideTheRestoresPropertyChanged && !isFirstWriteDone)
			|| (scenario.SecondMoment is WriteMoment.InsideTheRestoresPropertyChanged && !isSecondWriteDone)
			|| (scenario.Reaction is not RestoreReaction.None && !isReactionDone);

		if (!isWaitingForTheRestore || firstRun is null)
		{
			return false;
		}

		return scenario.Ending is RunEnding.NaturalEnd ? IsTheFinalWriteOfTheFirstRun(value) : hasEndingActionStarted && !firstRun.HasEnded;
	}

	void PerformTheActsOfTheRestoresPropertyChanged()
	{
		var wasPerformingAnAct = isPerformingAnAct;
		isPerformingAnAct = false;

		try
		{
			if (scenario.Moment is WriteMoment.InsideTheRestoresPropertyChanged && !isFirstWriteDone)
			{
				PerformWrite(scenario.Write, isSecondWrite: false);
			}

			if (scenario.SecondMoment is WriteMoment.InsideTheRestoresPropertyChanged && !isSecondWriteDone)
			{
				PerformWrite(scenario.SecondWrite, isSecondWrite: true);
			}

			if (scenario.Reaction is not RestoreReaction.None && !isReactionDone)
			{
				isReactionDone = true;
				Act("the restore's handler starts a run", () =>
				{
					reactionRun = StartRun("reaction run", scenario.SecondAnimation);

					if (scenario.Reaction is RestoreReaction.StartsARunAndCancelsIt)
					{
						CancelRun(reactionRun);
					}
				});
			}
		}
		finally
		{
			isPerformingAnAct = wasPerformingAnAct;
		}
	}

	void RejectOrClampTheFrame(double value)
	{
		var distance = MatrixValues.GetDistanceAtWhichTheHandlerRejectsOrClamps(property);

		if (Math.Abs(value - originalValue) <= distance)
		{
			lastAcceptedValue = value;
			return;
		}

		var answer = scenario.Write is OtherWrite.HandlerRejectsFramesWithThePreviousValue ? lastAcceptedValue : originalValue + (Math.Sign(value - originalValue) * distance);
		isFirstWriteDone = true;
		Act(FormattableString.Invariant($"handler answers with {answer:0.####}"), () => WriteALocalValue(answer));
	}

	void PerformBetweenFramesActs()
	{
		if (firstRun is null || !IsOutsideAnAct)
		{
			return;
		}

		if (scenario.SystemAnimations is SystemAnimations.SwitchedOffDuringTheRun && !isSystemAnimationsSwitchDone && FramesSince(firstRun) >= writeFrame)
		{
			isSystemAnimationsSwitchDone = true;
			Act("switch the system's animations off", ticker.SwitchOffSystemAnimations);
		}

		if (!isFirstWriteDone && scenario.Moment is WriteMoment.BetweenFrames && IsFirstRunRunning && FramesSince(firstRun) >= writeFrame)
		{
			PerformWrite(scenario.Write, isSecondWrite: false);
		}

		if (!hasEndingStarted && MatrixScenarios.IsEndingBetweenFrames(scenario.Ending) && IsFirstRunRunning && FramesSince(firstRun) >= endingFrame && IsAwayFromTheOriginalValue)
		{
			PerformTheEnding();
		}

		if (!isSecondWriteDone && scenario.SecondMoment is WriteMoment.BetweenFrames && runThatTookOver is not null && FramesSince(runThatTookOver) >= frameOfTheSecondWriteInTheRunThatTookOver)
		{
			PerformWrite(scenario.SecondWrite, isSecondWrite: true);
		}

		if (scenario.FollowUp is ChainFollowUp.AppWritesDuringTheReactionsRunThenAThirdRunReplacesIt && reactionRun is not null)
		{
			if (!isFollowUpWriteDone && FramesSince(reactionRun) >= 2)
			{
				isFollowUpWriteDone = true;
				Act("app writes during the reaction run", () => WriteALocalValue(MatrixValues.GetOtherWritersSecondValue(property, originalValue)));
			}
			else if (isFollowUpWriteDone && !isThirdRunStarted && FramesSince(reactionRun) >= 4)
			{
				isThirdRunStarted = true;
				Act("a third run replaces the reaction run", () => StartRun("third run", scenario.Animation));
			}
		}
	}

	void PerformTheEnding()
	{
		hasEndingStarted = true;

		if (scenario.Moment is WriteMoment.JustBeforeTheEndingAction && !isFirstWriteDone)
		{
			PerformWrite(scenario.Write, isSecondWrite: false);
		}

		if (scenario.SecondMoment is WriteMoment.JustBeforeTheEndingAction && !isSecondWriteDone)
		{
			PerformWrite(scenario.SecondWrite, isSecondWrite: true);
		}

		hasEndingActionStarted = true;

		try
		{
			Act(scenario.Ending.ToString(), PerformTheEndingAction);
		}
		finally
		{
			isEndingDone = true;
		}

		if (scenario.Moment is WriteMoment.JustAfterTheEndingAction && !isFirstWriteDone)
		{
			PerformWrite(scenario.Write, isSecondWrite: false);
		}

		if (scenario.SecondMoment is WriteMoment.JustAfterTheEndingAction && !isSecondWriteDone)
		{
			PerformWrite(scenario.SecondWrite, isSecondWrite: true);
		}
	}

	void PerformTheEndingAction()
	{
		var run = firstRun ?? throw new InvalidOperationException("No first run to end");

		switch (scenario.Ending)
		{
			case RunEnding.TokenCancelledBetweenFrames:
			case RunEnding.TokenCancelledInsideAFramesPropertyChanged:
			case RunEnding.TokenCancelledRightAfterAnimateReturns:
				CancelRun(run);
				break;

			case RunEnding.TokenCancelledAndNewRunStartedInsideAFramesPropertyChanged:
				CancelRun(run);
				runThatTookOver = StartRun("second run", scenario.SecondAnimation);
				break;

			case RunEnding.NestedRunStartedInsideAFramesPropertyChanged:
				runThatTookOver = StartRun("second run", scenario.SecondAnimation);
				break;

			case RunEnding.ReplacingRunStartedBetweenFrames:
				if (behavior is not null)
				{
					ExecuteTheBehavior("second run");
					runThatTookOver = runs.LastOrDefault(started => started.Label is "second run");
				}
				else
				{
					runThatTookOver = StartRun("second run", scenario.SecondAnimation);
				}

				break;

			case RunEnding.CancelAnimationsBetweenFrames:
				view.CancelAnimations();
				break;

			case RunEnding.HandlerThrowsOnAFrame:
			case RunEnding.HandlerThrowsOnTheFinalWrite:
				ThrowFromTheHandler(run);
				break;

			default:
				throw new InvalidOperationException($"{scenario.Ending} has no ending action");
		}
	}

	void ThrowFromTheHandler(MatrixRun run)
	{
		var exception = new MatrixHandlerException("A PropertyChanged handler of the matrix throws");
		outcome.ThrownException = exception;
		outcome.StuckPropertyName = property.PropertyName;
		outcome.ValueOfTheThrowingWrite = (double)view.GetValue(property);
		outcome.PlatformValueBeforeTheThrowingWrite = platformView.GetPlatformValue(property);

		// A write pushes its value to a TwoWay source before its PropertyChanged, but an app's ClearValue in the same handler never does (M8), and after the throw no write lands
		outcome.WasTheTwoWaySourceOutOfSyncAtTheThrow = MatrixScenarios.IsTwoWayStart(scenario.Start) && source is not null && source.Value != GetExpectedTwoWaySourceValue(outcome.ValueOfTheThrowingWrite);

		if (!run.HasEnded)
		{
			run.ThrownInsideItsWriteBeforeItEnded = exception;
		}

		throw exception;
	}

	void PerformWrite(OtherWrite write, bool isSecondWrite)
	{
		if (isSecondWrite)
		{
			isSecondWriteDone = true;
		}
		else
		{
			isFirstWriteDone = true;
		}

		var currentValue = (double)view.GetValue(property);

		switch (write)
		{
			case OtherWrite.None:
				return;

			case OtherWrite.AppWritesALocalValue:
				var appsValue = isSecondWrite ? MatrixValues.GetOtherWritersSecondValue(property, originalValue) : MatrixValues.GetOtherWritersValue(property, originalValue);
				Act(FormattableString.Invariant($"app writes {appsValue:0.####}"), () => WriteALocalValue(appsValue));
				break;

			case OtherWrite.BindingSourceChanges:
				var sourcesValue = isSecondWrite ? MatrixValues.GetOtherWritersSecondValue(property, originalValue) : MatrixValues.GetOtherWritersValue(property, originalValue);
				Act(FormattableString.Invariant($"source changes to {sourcesValue:0.####}"), () => ChangeTheSource(sourcesValue));
				break;

			case OtherWrite.HandlerWritesTheValueItWasTold:
				Act(FormattableString.Invariant($"handler writes {currentValue:0.####} back"), () => WriteALocalValue(currentValue));
				break;

			case OtherWrite.VisualStateEntered:
				Act("enter a VisualState", () =>
				{
					replayLog.Add(new ReplayedWrite(ReplayedWriteKind.VisualState, StateName: MatrixValues.StateTheWriterEnters));
					VisualStateManager.GoToState(view, MatrixValues.StateTheWriterEnters);
				});
				break;

			case OtherWrite.AppClearsTheValue:
				Act("app clears the value", ClearTheValue);
				break;

			case OtherWrite.StyleChanges:
				var stylesValue = MatrixValues.GetOtherWritersValue(property, originalValue);
				Act(FormattableString.Invariant($"app assigns a Style with {stylesValue:0.####}"), () => AssignAStyle(stylesValue));
				break;

			case OtherWrite.VisualStateLeft:
				Act("leave the VisualState", () =>
				{
					var valueBefore = (double)view.GetValue(property);
					var isInsideAWrite = IsInsideAWriteOfTheProperty();
					VisualStateManager.GoToState(view, MatrixValues.NormalState);
					lastOtherWritersValue = (double)view.GetValue(property);
					replayLog.Add(new ReplayedWrite(ReplayedWriteKind.VisualState, StateName: MatrixValues.NormalState, IsAnEqualWriteInsideAWrite: isInsideAWrite && valueBefore == lastOtherWritersValue));
				});
				break;

			case OtherWrite.AppWritesTheCurrentValue:
				Act(FormattableString.Invariant($"app writes {currentValue:0.####}, the value the view shows"), () => WriteALocalValue(currentValue));
				break;

			case OtherWrite.AppWritesTheOtherAnimatedProperty:
				var otherProperty = MatrixAnimations.GetAnimatedProperties(scenario.Animation)[1];
				var otherPropertysValue = MatrixValues.GetOtherWritersValue(otherProperty, MatrixValues.GetLocalStartValue(otherProperty));
				outcome.OtherAnimatedPropertyWrittenByTheApp = otherProperty.PropertyName;
				outcome.ValueTheAppWroteToTheOtherAnimatedProperty = otherPropertysValue;
				Act(FormattableString.Invariant($"app writes {otherPropertysValue:0.####} to {otherProperty.PropertyName}"), () => view.SetValue(otherProperty, otherPropertysValue));
				break;

			case OtherWrite.HandlerThrows:
				Act("handler throws", () => ThrowFromTheHandler(firstRun ?? throw new InvalidOperationException("No first run to throw in")));
				break;

			case OtherWrite.AppStartsItsOwnMauiAnimation:
				var target = MatrixValues.GetMauiAnimationTarget(property);
				Act(FormattableString.Invariant($"app animates to {target:0.####}"), () =>
				{
					replayLog.Add(new ReplayedWrite(ReplayedWriteKind.LocalValue, target));
					appsMauiAnimationTask = StartTheAppsMauiAnimation(target);
				});
				break;

			default:
				throw new ArgumentOutOfRangeException(nameof(write), write, null);
		}
	}

	Task StartTheAppsMauiAnimation(double target) => property.PropertyName switch
	{
		nameof(VisualElement.Opacity) => view.FadeToAsync(target, 100),
		nameof(VisualElement.Scale) => view.ScaleToAsync(target, 100),
		nameof(VisualElement.ScaleX) => view.ScaleXToAsync(target, 100),
		nameof(VisualElement.Rotation) => view.RotateToAsync(target, 100),
		nameof(VisualElement.RotationX) => view.RotateXToAsync(target, 100),
		nameof(VisualElement.RotationY) => view.RotateYToAsync(target, 100),
		nameof(VisualElement.TranslationX) => view.TranslateToAsync(target, view.TranslationY, 100),
		nameof(VisualElement.TranslationY) => view.TranslateToAsync(view.TranslationX, target, 100),
		_ => throw new ArgumentOutOfRangeException(nameof(target), property.PropertyName, null)
	};

	void WriteALocalValue(double value)
	{
		lastOtherWritersValue = value;
		replayLog.Add(new ReplayedWrite(ReplayedWriteKind.LocalValue, value, IsAnEqualWriteInsideAWrite: IsInsideAWriteOfTheProperty() && value == (double)view.GetValue(property)));
		view.SetValue(property, value);
	}

	void ClearTheValue()
	{
		var valueBefore = (double)view.GetValue(property);
		var isInsideAWrite = IsInsideAWriteOfTheProperty();
		view.ClearValue(property);
		lastOtherWritersValue = (double)view.GetValue(property);
		replayLog.Add(new ReplayedWrite(ReplayedWriteKind.ClearedValue, lastOtherWritersValue, IsAnEqualWriteInsideAWrite: isInsideAWrite && valueBefore == lastOtherWritersValue));
	}

	// Inside a write BindableObject queues the setter's write, so only the setter's value can be compared with the value the view shows
	void AssignAStyle(double value)
	{
		lastOtherWritersValue = value;
		replayLog.Add(new ReplayedWrite(ReplayedWriteKind.StyleAssigned, value, IsAnEqualWriteInsideAWrite: IsInsideAWriteOfTheProperty() && value == (double)view.GetValue(property)));
		view.Style = CreateStyle(property, value);
	}

	bool IsInsideAWriteOfTheProperty() => BindablePropertyStateReader.Read(view, property).IsBeingSet;

	void ChangeTheSource(double value)
	{
		if (source is null)
		{
			throw new InvalidOperationException("The scenario changes a binding source but has no binding");
		}

		lastOtherWritersValue = value;
		replayLog.Add(new ReplayedWrite(ReplayedWriteKind.SourceValue, value, IsAnEqualWriteInsideAWrite: IsInsideAWriteOfTheProperty() && value == (double)view.GetValue(property)));
		source.Value = value;
	}

	void CancelRun(MatrixRun run)
	{
		if (!run.HasEnded)
		{
			run.WasCancelledBeforeItEnded = true;
		}

		try
		{
			run.Cancellation.Cancel();
		}
		catch (Exception exception)
		{
			outcome.EscapedExceptions.Add($"cancelling {run.Label}'s token threw {exception.GetType().Name}: {exception.Message}");
		}
	}

	void Act(string description, Action act)
	{
		actCount++;
		trace.Add($"<{description}>");
		var wasPerformingAnAct = isPerformingAnAct;
		isPerformingAnAct = true;

		try
		{
			act();
		}
		finally
		{
			isPerformingAnAct = wasPerformingAnAct;
		}
	}

	void PerformTheActionAtRest()
	{
		switch (scenario.AtRest)
		{
			case AtRestAction.None:
				break;

			case AtRestAction.BindingSourceRefreshesAnEqualValue:
				Act("source sets its value again", () => ChangeTheSource(source?.Value ?? double.NaN));
				break;

			case AtRestAction.BindingSourceRaisesRefreshAll:
				Act("source raises PropertyChanged for every property", () =>
				{
					replayLog.Add(new ReplayedWrite(ReplayedWriteKind.SourceRefreshAll));
					source?.RaiseRefreshAll();
				});
				break;

			case AtRestAction.BindingContextResetToAnEqualItem:
				Act("BindingContext reset to an equal item", () =>
				{
					var item = new MatrixBindingSource { Value = source?.Value ?? double.NaN };
					replayLog.Add(new ReplayedWrite(ReplayedWriteKind.BindingContextItem, item.Value));
					source = item;
					view.BindingContext = item;
				});
				break;

			case AtRestAction.AppWritesALocalValue:
				Act("app writes at rest", () => WriteALocalValue(MatrixValues.GetOtherWritersSecondValue(property, originalValue)));
				break;

			default:
				throw new ArgumentOutOfRangeException(nameof(scenario), scenario.AtRest, null);
		}
	}

	bool IsEveryActDoneAndEveryRunEnded()
	{
		if (!runs.TrueForAll(run => run.HasEnded))
		{
			return false;
		}

		var isFirstWritePending = scenario.Write is not OtherWrite.None && scenario.Moment is not (WriteMoment.None or WriteMoment.OnEveryFrame) && !isFirstWriteDone;
		var isEndingPending = scenario.Ending is not RunEnding.NaturalEnd && !isEndingDone;
		var isSecondWritePending = scenario.SecondWrite is not OtherWrite.None && !isSecondWriteDone;
		var isReactionPending = scenario.Reaction is not RestoreReaction.None && !isReactionDone;
		// L3: .NET MAUI's AbortAnimation loops while its handle exists, so it also aborts a run started inside the abort it is running
		outcome.WasTheReactionRunAbortedAtOnce = reactionRun is not null && reactionRun.HasEnded && reactionRun.FramesBeforeItEnded <= 1 && !reactionRun.WasCancelledBeforeItEnded;

		var isFollowUpPending = scenario.FollowUp switch
		{
			ChainFollowUp.AppWritesDuringTheReactionsRunThenAThirdRunReplacesIt => !isThirdRunStarted && !outcome.WasTheReactionRunAbortedAtOnce,
			ChainFollowUp.NestedRunCancelledInsideItsThirdPropertyChanged => !isFollowUpCancelDone,
			_ => false
		};

		if (isFirstWritePending || isEndingPending || isSecondWritePending || isReactionPending || isFollowUpPending)
		{
			outcome.ScenarioProblems.Add($"the scenario did not happen: every run ended before {(isFirstWritePending ? "the other write" : isEndingPending ? "the ending action" : isSecondWritePending ? "the second write" : isReactionPending ? "the restore's reaction" : "the follow-up")} could act");
		}

		return true;
	}

	void PumpUntil(Func<bool> isDone, string goal)
	{
		for (var frame = 0; frame < maximumFrames; frame++)
		{
			loop.RunPostedWork();
			PerformBetweenFramesActs();
			loop.RunPostedWork();

			if (isDone())
			{
				return;
			}

			if (ticker.IsRunning)
			{
				ticker.FireFrame();
			}
			else if (!loop.HasPostedWork)
			{
				outcome.ScenarioProblems.Add($"P0-d: waiting for {goal}, but no frame or continuation is left to run (a Task that never ends)");
				return;
			}
		}

		outcome.ScenarioProblems.Add($"P0-d: {goal} did not happen within {maximumFrames} frames");
	}

	void PumpQuietFrames()
	{
		for (var frame = 0; frame < quietFrameCount; frame++)
		{
			loop.RunPostedWork();

			if (ticker.IsRunning)
			{
				ticker.FireFrame();
			}
		}

		loop.RunPostedWork();
	}

	void CheckThatNothingChangesAfterTheLastRun()
	{
		var valuesBefore = animatedProperties.ToDictionary(animated => animated.PropertyName, animated => (double)view.GetValue(animated), StringComparer.Ordinal);
		var notificationsBefore = notificationCount;
		PumpQuietFrames();

		foreach (var animated in animatedProperties)
		{
			var valueAfter = (double)view.GetValue(animated);

			if (valueAfter != valuesBefore[animated.PropertyName])
			{
				outcome.ChangesAfterTheLastRunEnded.Add(FormattableString.Invariant($"{animated.PropertyName} changed from {valuesBefore[animated.PropertyName]:0.####} to {valueAfter:0.####}"));
			}
		}

		if (notificationCount != notificationsBefore)
		{
			outcome.ChangesAfterTheLastRunEnded.Add($"{notificationCount - notificationsBefore} PropertyChanged after every run ended");
		}
	}

	void RecordTheEnd()
	{
		// A throw in a PropertyChanged of ClearValue, which BindableObject never queues, leaves the property able to change, so limit L1 does not apply
		if (outcome.StuckPropertyName is not null && !BindablePropertyStateReader.Read(view, property).IsBeingSet)
		{
			outcome.StuckPropertyName = null;
		}

		outcome.WasTheAppsOwnAnimationAborted = appsMauiAnimationTask is Task<bool> appsAnimationTask && appsAnimationTask.IsCompletedSuccessfully && appsAnimationTask.Result;

		var lastRunToEnd = runs.Count is 0 ? null : runs.MaxBy(run => run.EndOrder);

		foreach (var run in runs)
		{
			outcome.Runs.Add(new RunFacts(run.Label, run.Task.Status, run.Task.Exception?.InnerException, run.WasCancelledBeforeItEnded, run.ThrownInsideItsWriteBeforeItEnded,
				run.PropertiesBeingSetWithQueuedWritesWhenItEnded, run.ValuesWhenItEnded, ReferenceEquals(run, lastRunToEnd), run.ActCountWhenItEnded != actCount));
		}

		outcome.Snapshots.Add(TakeSnapshot("at the end"));
		outcome.ActualEndValue = (double)view.GetValue(property);

		ApplyTheLaterChange(view, source, property, scenario.Start);
		loop.RunPostedWork();
		outcome.Snapshots.Add(TakeSnapshot("after a later change of the starting value source"));
		outcome.ActualValueAfterTheLaterChange = (double)view.GetValue(property);

		view.SetValue(property, MatrixValues.GetLaterLocalValue(property));
		loop.RunPostedWork();
		outcome.Snapshots.Add(TakeSnapshot("after a later local value"));

		// A binding's write ranks below a local value, so it drops a handler value left over another writer's local value without a PropertyChanged (M3)
		var otherAnimatedProperties = animatedProperties.Where(animated => animated != property).ToList();

		if (otherAnimatedProperties.Count > 0)
		{
			foreach (var otherProperty in otherAnimatedProperties)
			{
				view.SetBinding(otherProperty, new Binding(nameof(MatrixBindingSource.Value), BindingMode.OneWay, source: new MatrixBindingSource { Value = MatrixValues.GetLaterValue(otherProperty) }));
			}

			loop.RunPostedWork();
			outcome.Snapshots.Add(TakeSnapshot("after a OneWay binding on every other animated property"));
		}
	}

	ViewSnapshot TakeSnapshot(string moment)
	{
		var properties = animatedProperties.Select(animated => new PropertySnapshot(animated.PropertyName, (double)view.GetValue(animated), platformView.GetPlatformValue(animated), lastNotifiedValues[animated.PropertyName])).ToList();
		var isTwoWay = MatrixScenarios.IsTwoWayStart(scenario.Start);
		double? expectedSourceValue = GetExpectedTwoWaySourceValue((double)view.GetValue(property));

		return new ViewSnapshot(moment, properties, isTwoWay ? source?.Value : null, isTwoWay ? expectedSourceValue : null);
	}

	double GetExpectedTwoWaySourceValue(double viewValue) => scenario.Start is StartingValueSource.TwoWayBindingThatRoundsBack ? Math.Round(viewValue) : viewValue;

	void ComputeTheExpectedOutcomes()
	{
		var chains = new List<(bool DidAnotherWriterWrite, bool WereAllEqual)>();
		var isInsideAChain = false;
		var didAnotherWriterWrite = false;
		var wereAllEqual = true;

		foreach (var write in replayLog)
		{
			switch (write.Kind)
			{
				case ReplayedWriteKind.ChainStarted:
					isInsideAChain = true;
					didAnotherWriterWrite = false;
					wereAllEqual = true;
					break;

				case ReplayedWriteKind.ChainEnded:
					chains.Add((didAnotherWriterWrite, wereAllEqual));
					isInsideAChain = false;
					break;

				default:
					if (isInsideAChain)
					{
						didAnotherWriterWrite = true;
						wereAllEqual &= write.IsAnEqualWriteInsideAWrite;

						if (write.IsAnEqualWriteInsideAWrite)
						{
							outcome.ValueTheAmbiguousWriteWrote = write.Value;
						}
					}

					break;
			}
		}

		for (var i = 0; i < chains.Count; i++)
		{
			outcome.Chains.Add(new ChainFacts(i, chains[i].DidAnotherWriterWrite, chains[i].DidAnotherWriterWrite && chains[i].WereAllEqual));
		}

		foreach (var chainOutcomes in EnumerateChainOutcomes(chains.Count))
		{
			var moments = Replay(chainOutcomes);
			outcome.ExpectedOutcomes.Add(new ExpectedOutcome(string.Join("+", chainOutcomes), chainOutcomes, moments[0].ViewValue, moments[1].ViewValue, moments));
		}
	}

	// The shadow shows what the view would show had the runs never written, plus the end write each chain outcome stands for
	List<ShadowMoment> Replay(IReadOnlyList<ChainOutcome> chainOutcomes)
	{
		var shadow = new Label();
		var shadowSource = ApplyStartingValueSource(shadow, property, scenario);
		var shadowsLastNotifiedValue = (double)shadow.GetValue(property);
		shadow.PropertyChanged += (_, e) => shadowsLastNotifiedValue = e.PropertyName == property.PropertyName ? (double)shadow.GetValue(property) : shadowsLastNotifiedValue;
		var isTwoWay = MatrixScenarios.IsTwoWayStart(scenario.Start);
		var chainIndex = 0;
		var chainOriginalValue = double.NaN;

		foreach (var write in replayLog)
		{
			switch (write.Kind)
			{
				case ReplayedWriteKind.LocalValue:
					shadow.SetValue(property, write.Value);
					break;

				case ReplayedWriteKind.SourceValue:
					if (shadowSource is not null)
					{
						shadowSource.Value = write.Value;
					}

					break;

				case ReplayedWriteKind.SourceRefreshAll:
					shadowSource?.RaiseRefreshAll();
					break;

				case ReplayedWriteKind.BindingContextItem:
					shadowSource = new MatrixBindingSource { Value = write.Value };
					shadow.BindingContext = shadowSource;
					break;

				case ReplayedWriteKind.VisualState:
					VisualStateManager.GoToState(shadow, write.StateName);
					break;

				case ReplayedWriteKind.ClearedValue:
					shadow.ClearValue(property);
					break;

				case ReplayedWriteKind.StyleAssigned:
					shadow.Style = CreateStyle(property, write.Value);
					break;

				case ReplayedWriteKind.ChainStarted:
					chainOriginalValue = (double)shadow.GetValue(property);
					break;

				case ReplayedWriteKind.ChainEnded:
					switch (chainOutcomes[chainIndex++])
					{
						case ChainOutcome.OriginalValueAsAHandlerValue:
							shadow.SetValueFromRenderer(property, chainOriginalValue);
							break;

						case ChainOutcome.OriginalValueAsALocalValue:
							shadow.SetValue(property, chainOriginalValue);
							break;
					}

					break;
			}
		}

		List<ShadowMoment> moments = [CreateShadowMoment("at the end")];
		ApplyTheLaterChange(shadow, shadowSource, property, scenario.Start);
		moments.Add(CreateShadowMoment("after a later change of the starting value source"));
		shadow.SetValue(property, MatrixValues.GetLaterLocalValue(property));
		moments.Add(CreateShadowMoment("after a later local value"));

		return moments;

		ShadowMoment CreateShadowMoment(string moment) => new(moment, (double)shadow.GetValue(property), shadowsLastNotifiedValue, isTwoWay ? shadowSource?.Value : null);
	}

	sealed class MatrixRun(string label, CancellationTokenSource cancellation, int fireCountAtStart)
	{
		public string Label { get; } = label;

		public CancellationTokenSource Cancellation { get; } = cancellation;

		public int FireCountAtStart { get; } = fireCountAtStart;

		public Task Task { get; set; } = Task.CompletedTask;

		public bool HasStartReturned { get; set; }

		public int FramesBeforeItEnded { get; set; }

		public bool HasEnded => HasStartReturned && Task.IsCompleted;

		public bool WasCancelledBeforeItEnded { get; set; }

		public Exception? ThrownInsideItsWriteBeforeItEnded { get; set; }

		public IReadOnlyList<string> PropertiesBeingSetWithQueuedWritesWhenItEnded { get; set; } = [];

		public IReadOnlyDictionary<string, double> ValuesWhenItEnded { get; set; } = new Dictionary<string, double>();

		public int ActCountWhenItEnded { get; set; }

		public int EndOrder { get; set; }
	}
}
