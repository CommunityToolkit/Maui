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
	TwoWayBindingSet,
	OneWayToSourceBindingSet,
	StyleWithABindingSetterAssigned,
	FrameKeptUnderABinding,
	VisualState,
	TriggerSwitched,
	ClearedValue,
	StyleAssigned,
	BindingContextItemThatRaisesNoPropertyChanged,
	BindingContextCleared,
	BindingRemoved,
	ChainStarted,
	ChainEnded,
}

static class MatrixValues
{
	public const string NormalState = "Normal";
	public const string StateActiveAtTheStart = "Pressed";
	public const string StateEnteredByTheExternalWrite = "Selected";
	public const string StateWithABindingSetter = "Focused";
	public const string TriggersValueWhenOn = "TriggerIsOn";
	public const string ResourceKey = "MatrixAnimatedValue";

	// Pixels per device-independent unit on a 420 dpi Android screen
	public const double PixelsPerUnit = 2.625;

	// The relative round-off AnimationWriteContract.md allows between a frame and its write-back
	const double relativeRoundOff = 1e-12;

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

	public static bool IsAUnitValue(BindableProperty property) => !IsTranslation(property) && !IsRotation(property);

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

	public static double GetExternalWritesValue(BindableProperty property, double startValue) => Pick(property, 0.45, -66, startValue - 20);

	public static double GetExternalWritesSecondValue(BindableProperty property, double startValue) => Pick(property, 0.55, -77, startValue + 30);

	public static double GetLaterValue(BindableProperty property) => Pick(property, 0.35, 55, 40);

	public static double GetLaterLocalValue(BindableProperty property) => Pick(property, 0.25, 44, 25);

	public static double GetStateValueAtTheStart(BindableProperty property) => Pick(property, 0.95, 95, 95);

	public static double GetEnteredStateValue(BindableProperty property) => Pick(property, 0.65, 85, 85);

	public static double GetLaterStyleValue(BindableProperty property) => Pick(property, 0.15, 33, 22);

	public static double GetMauiAnimationTarget(BindableProperty property) => property == VisualElement.OpacityProperty ? 0.15 : Pick(property, 1.7, 222, 140);

	public static double GetValueThatStartsTheRun(BindableProperty property, double startValue) => Pick(property, 0.6, 66, startValue + 15);

	public static double GetDistanceAtWhichTheHandlerRejectsOrClamps(BindableProperty property) => Pick(property, 0.04, 2, 2);

	// Powers of two, so a rounded value rounds to itself again
	public static double GetGridStep(BindableProperty property) => Pick(property, 0.0625, 0.5, 0.5);

	public static bool AreEqualUpToRoundOff(double value, double otherValue) => Math.Abs(value - otherValue) <= relativeRoundOff * Math.Max(1, Math.Max(Math.Abs(value), Math.Abs(otherValue)));

	public static double GetOneRoundingStepFrom(double value) => value + (1e-13 * Math.Max(1, Math.Abs(value)));

	static bool IsRotation(BindableProperty property) => property == VisualElement.RotationProperty || property == VisualElement.RotationXProperty || property == VisualElement.RotationYProperty;

	static double Pick(BindableProperty property, double unitValue, double rotationValue, double translationValue) =>
		IsTranslation(property) ? translationValue : IsRotation(property) ? rotationValue : unitValue;
}

// The view and its shadows take the same steps after the end, and the judge matches their moments by these names
static class EndMoments
{
	public const string AtTheEnd = "at the end";
	public const string AfterALaterChangeOfTheStartingValueSource = "after a later change of the starting value source";
	public const string AfterALaterLocalValue = "after a later local value";
	public const string AfterAOneWayBindingOnEveryOtherAnimatedProperty = "after a OneWay binding on every other animated property";
	public const string AfterALaterStyle = "after a later Style";
	public const string AfterALaterClearValue = "after a later ClearValue";
	public const string AfterAStyleRightAfterTheEnd = "after a Style right after the end";

	public static string Of(LaterStep laterStep) => laterStep switch
	{
		LaterStep.StyleAssigned => AfterALaterStyle,
		LaterStep.StyleAssignedRightAfterTheEnd => AfterAStyleRightAfterTheEnd,
		_ => AfterALaterClearValue
	};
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

// Limit L2 covers only an equal write made inside a write of the property: between frames the stored box tells it from the animation's own write
sealed record ReplayedWrite(ReplayedWriteKind Kind, double Value = double.NaN, string StateName = "", bool IsAnEqualWriteInsideAWrite = false, bool IsItInsideTheChainsFirstChange = false);

sealed record PropertySnapshot(string PropertyName, double ViewValue, double PlatformValue, double LastNotifiedValue);

sealed record ViewSnapshot(string Moment, IReadOnlyList<PropertySnapshot> Properties, double? TwoWaySourceValue, double? ExpectedTwoWaySourceValue);

sealed record RunFacts(string Label, TaskStatus Status, Exception? Exception, bool WasCancelledBeforeItEnded, Exception? ThrownInsideItsWriteBeforeItEnded,
	IReadOnlyList<string> PropertiesBeingSetWithQueuedWritesWhenItEnded, IReadOnlyDictionary<string, double> ValuesWhenItEnded, bool WasTheLastToEnd, bool DidAnythingActAfterItEnded);

sealed record ChainFacts(int Index, bool DidAnExternalWriteLand, bool WereAllExternalWritesEqualToTheValueTheyReplaced);

// What the shadow showed at a moment of the end, so a desync that .NET MAUI makes without any run is not blamed on the runs
sealed record ShadowMoment(string Moment, double ViewValue, double LastNotifiedValue, double? TwoWaySourceValue);

// A calibration run plays the first run alone, so everything that changes its frames is part of the key
sealed record CalibrationKey(MatrixAnimation Animation, TickerTiming Timing, MatrixEasing Easing, FadeOvershoot FadeOvershoot, uint Length, bool DoesTheFrameInsideStartSeeNoTimePass);

sealed record ExpectedOutcome(string Name, IReadOnlyList<ChainOutcome> ChainOutcomes, double EndValue, double ValueAfterTheLaterChange, double ValueAfterTheLaterStep, IReadOnlyList<ShadowMoment> Moments,
	bool DoTheEqualWritesInsideAWriteCountAsTheAnimationsOwn, bool DoesTheShadowKeepTheFrameUnderABinding, bool DoesTheShadowWriteTheOriginalValueAfterAFrame = false);

sealed class MatrixOutcome
{
	public required MatrixScenario Scenario { get; init; }

	public List<string> ScenarioProblems { get; } = [];

	public List<RunFacts> Runs { get; } = [];

	public List<string> EscapedExceptions { get; } = [];

	public List<Exception> EscapedHandlerExceptions { get; } = [];

	public List<ViewSnapshot> Snapshots { get; } = [];

	public List<string> ChangesAfterTheLastRunEnded { get; } = [];

	public List<string> WritesAfterARunsEndWrite { get; } = [];

	public List<ChainFacts> Chains { get; } = [];

	public List<ExpectedOutcome> ExpectedOutcomes { get; } = [];

	public string? StuckPropertyName { get; set; }

	public double ValueOfTheThrowingWrite { get; set; } = double.NaN;

	public double PlatformValueBeforeTheThrowingWrite { get; set; } = double.NaN;

	public Exception? ThrownException { get; set; }

	public bool WasTheTwoWaySourceOutOfSyncAtTheThrow { get; set; }

	public double ActualEndValue { get; set; } = double.NaN;

	public double ActualValueAfterTheLaterChange { get; set; } = double.NaN;

	public double ActualValueAfterTheLaterStep { get; set; } = double.NaN;

	public double ValueOfTheFrameKeptUnderABinding { get; set; } = double.NaN;

	// Limit L12: under an active VisualState the handler's local nested write goes under the state without a PropertyChanged, so the last PropertyChanged keeps the value it changed
	public double ValueOfTheLastPropertyChangedInWhichAHandlerWrote { get; set; } = double.NaN;

	public double ValueTheAmbiguousWriteWrote { get; set; } = double.NaN;

	public bool AreTheEqualWritesInsideAWriteHandlerWrites { get; set; }

	public bool WereTheEqualWritesInsideTheChainsFirstChange { get; set; }

	public double OriginalValue { get; set; } = double.NaN;

	public List<double> FramesOfTheFirstRun { get; } = [];

	public (double Lowest, double Highest) KeyframeOffsets { get; set; }

	public bool WasTheRunStartedInTheRestoreAbortedAtOnce { get; set; }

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

	// Each posted continuation is a turn of its own, as on a UI thread, which the end-write check counts
	public void RunPostedWork(Action startATurn)
	{
		// A continuation that keeps posting itself would otherwise hang the test instead of failing the row
		for (var count = 0; count < 100_000 && postedWork.TryDequeue(out var work); count++)
		{
			startATurn();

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

// The mock ticker of EnableAnimations fires its first frame inside Start; a device ticker fires it on the next vsync, except Android's, which fires it inside Start
// right after .NET MAUI's AnimationManager read the clock, so that no time passed for it
sealed class ManualFrameTicker(bool shouldFireInsideStart, bool doesTheFrameInsideStartSeeNoTimePass = false) : Ticker, ITickerThatMeasuresItsFrames
{
	const int frameMilliseconds = 16;

	bool isRunning;
	bool isFiringInsideStart;

	public override bool IsRunning => isRunning;

	public int FireCount { get; private set; }

	public int FiringDepth { get; private set; }

	public List<Exception> EscapedExceptions { get; } = [];

	public int MillisecondsSinceTheLastFrame => isFiringInsideStart && doesTheFrameInsideStartSeeNoTimePass ? 0 : frameMilliseconds;

	public override void Start()
	{
		if (isRunning)
		{
			return;
		}

		isRunning = true;

		if (shouldFireInsideStart)
		{
			isFiringInsideStart = true;

			try
			{
				FireFrame();
			}
			finally
			{
				isFiringInsideStart = false;
			}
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

	// A plain item: a TwoWay binding still writes the view's changes into it, but nothing it holds reaches the view again
	public bool ShouldRaisePropertyChanged { get; init; } = true;

	// Above 1 the source stores another unit, as pixels for device-independent units, so a value can come back one rounding step off
	public double UnitsPerValue { get; init; } = 1;

	// A PropertyChanged that reaches .NET MAUI after the setter returned makes it apply the value later, between frames: one raised off the UI thread,
	// which .NET MAUI posts, or one the source posts to the UI thread itself, as Dispatcher.Dispatch does
	public Action<Action>? PostPropertyChanged { get; init; }

	public double Value
	{
		get => field / UnitsPerValue;
		set
		{
			if (ShouldIgnoreEqualValues && field.Equals(value))
			{
				return;
			}

			field = value * UnitsPerValue;

			if (PostPropertyChanged is null)
			{
				RaiseValueChangedAgain();
			}
			else
			{
				PostPropertyChanged(RaiseValueChangedAgain);
			}
		}
	}

	public void RaiseValueChangedAgain()
	{
		if (ShouldRaisePropertyChanged)
		{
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

sealed class MatrixScenarioRunner : IDisposable
{
	const int writeFrame = 3;
	const int endingFrame = 6;
	const int frameThatLeavesTheStateWithABindingSetter = 5;
	const int frameOfTheSecondWriteInTheReplacingRun = 2;
	const int maximumFrames = 1500;
	const int quietFrameCount = 4;

	static readonly ConcurrentDictionary<CalibrationKey, int> finalWriteFrames = new();
	static readonly ConcurrentDictionary<CalibrationKey, (double Lowest, double Highest)> keyframeOffsets = new();

	readonly MatrixScenario scenario;
	readonly ManualFrameLoop loop = new();
	readonly ManualFrameTicker ticker;
	readonly PlatformViewRecorder platformView = new();
	readonly Label view = new();
	readonly BindableProperty property;
	readonly IReadOnlyList<BindableProperty> animatedProperties;
	readonly IReadOnlyList<BindableProperty> otherAnimatedProperties;
	readonly List<string> trace = [];
	readonly List<MatrixRun> runs = [];
	readonly List<MatrixRun> runsWhoseStartIsRunning = [];
	readonly List<ReplayedWrite> replayLog = [];
	readonly Dictionary<string, double> lastNotifiedValues = new(StringComparer.Ordinal);
	readonly List<(string PropertyName, double Value)> valuesQueuedByExternalWrites = [];
	readonly MatrixOutcome outcome;
	readonly int finalWriteFrame;

	MatrixBindingSource? source;
	AnimationBehavior? behavior;
	AnimationBehavior? behaviorOfAnotherAnimation;
	string? pendingBehaviorRunLabel;
	CancellationTokenSource? pendingBehaviorCancellation;
	Task? appsMauiAnimationTask;
	MatrixRun? firstRun;
	MatrixRun? runThatReplacedIt;
	MatrixRun? runStartedInTheRestore;
	int actCount;
	int endCount;
	int notificationCount;
	int changesOfThePropertyInTheChain;
	int notificationsOfTheReplacingRun;
	int currentTurn;
	int externalWriteDepth;
	double originalValue;
	double lastAcceptedValue;
	double lastExternalWritesValue = double.NaN;
	double valueAnExternalWriteLastShowed = double.NaN;
	bool isPerformingAnAct;
	bool isArmedToStartTheFirstRun;
	bool isFirstWriteDone;
	bool isSecondWriteDone;
	bool hasEndingStarted;
	bool hasEndingActionStarted;
	bool isScenarioOver;
	bool isEndingDone;
	bool isTheRunStartedInTheRestoreDone;
	bool isSystemAnimationsSwitchDone;
	bool isFollowUpWriteDone;
	bool isThirdRunStarted;
	bool isFollowUpCancelDone;
	bool hasTheFirstRunLeftTheOriginalValue;
	bool isTheStateWithABindingSetterLeft;
	int frameOfTheFirstWrite;
	int frameOfTheFartherValue = -1;
	int frameOfTheLastMirroredValue = -1;
	bool hasWrittenWithinRoundOff;
	double viewModelPixels = double.NaN;

	MatrixScenarioRunner(MatrixScenario scenario, int finalWriteFrame)
	{
		this.scenario = scenario;
		this.finalWriteFrame = finalWriteFrame;
		ticker = new ManualFrameTicker(scenario.Timing is TickerTiming.TickerRestartsInsideStart, scenario.DoesTheFrameInsideStartSeeNoTimePass);
		property = MatrixAnimations.GetPrimaryProperty(scenario.Animation);
		animatedProperties = [.. MatrixAnimations.GetAnimatedProperties(scenario.Animation).Concat(MatrixAnimations.GetAnimatedProperties(scenario.SecondAnimation)).Distinct()];
		otherAnimatedProperties = [.. animatedProperties.Where(animated => animated != property)];
		outcome = new MatrixOutcome { Scenario = scenario, Trace = string.Empty };
	}

	int FrameOfTheLastNotification { get; set; }

	double LowestFrameOfTheFirstRun { get; set; } = double.PositiveInfinity;

	double HighestFrameOfTheFirstRun { get; set; } = double.NegativeInfinity;

	bool IsOutsideAnAct => !isPerformingAnAct;

	bool IsAnExternalWriteInProgress => externalWriteDepth > 0;

	bool IsTheAppsOwnAnimationRunning => appsMauiAnimationTask?.IsCompleted is false;

	bool IsFirstRunRunning => firstRun is not null && !firstRun.HasEnded;

	// The calibrated frame plays the first run's final write, so the turn before it is the last one in which an external write can act before that write
	bool IsJustBeforeTheFinalWriteOfTheFirstRun => firstRun is not null && !firstRun.HasEnded && FramesSince(firstRun) >= finalWriteFrame - 1;

	// Heartbeat and Bounce pass their original value in mid-run frames, and a translation passes the value it adds its offsets to, where ending the run would restore nothing and raise no PropertyChanged.
	// A handler that rejects every frame keeps the view at its original value for good
	bool IsAwayFromTheOriginalValue => scenario.Moment is WriteMoment.OnEveryFrame
		|| ((double)view.GetValue(property) != originalValue && (double)view.GetValue(property) != lastExternalWritesValue);

	public static MatrixOutcome Run(MatrixScenario scenario)
	{
		using var runner = new MatrixScenarioRunner(scenario, GetFrameOfTheFinalWrite(GetCalibrationKey(scenario)));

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

	static CalibrationKey GetCalibrationKey(MatrixScenario scenario) => new(scenario.Animation, scenario.Timing, scenario.Easing, scenario.FadeOvershoot, scenario.Length, scenario.DoesTheFrameInsideStartSeeNoTimePass);

	// Measured by a calibration run, because the halves and keyframes of each animation end in a different frame
	static int GetFrameOfTheFinalWrite(CalibrationKey key)
	{
		Calibrate(key);

		return finalWriteFrames[key];
	}

	// The offsets from the original value that the frames of a run alone reach
	static (double Lowest, double Highest) GetKeyframeOffsets(CalibrationKey key)
	{
		Calibrate(key);

		return keyframeOffsets[key];
	}

	static void Calibrate(CalibrationKey key)
	{
		if (finalWriteFrames.ContainsKey(key) && keyframeOffsets.ContainsKey(key))
		{
			return;
		}

		var calibrationScenario = new MatrixScenario(key.Animation, StartingValueSource.LocalValue, OtherWrite.None, WriteMoment.None, RunEnding.NaturalEnd, key.Timing)
		{
			Family = "calibration",
			Easing = key.Easing,
			FadeOvershoot = key.FadeOvershoot,
			Length = key.Length,
			DoesTheFrameInsideStartSeeNoTimePass = key.DoesTheFrameInsideStartSeeNoTimePass,
		};
		using var calibration = new MatrixScenarioRunner(calibrationScenario, int.MaxValue);
		calibration.Run();
		var originalValue = MatrixValues.GetLocalStartValue(MatrixAnimations.GetPrimaryProperty(key.Animation));
		keyframeOffsets[key] = (Math.Min(0, calibration.LowestFrameOfTheFirstRun - originalValue), Math.Max(0, calibration.HighestFrameOfTheFirstRun - originalValue));
		finalWriteFrames[key] = calibration.FrameOfTheLastNotification;
	}

	// The shadows pass no postPropertyChanged: they replay the values .NET MAUI applied between frames as source writes
	static MatrixBindingSource? ApplyStartingValueSource(Label target, BindableProperty property, MatrixScenario scenario, Action<Action>? postPropertyChanged = null)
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
			var enteredByTheExternalWrite = new VisualState { Name = MatrixValues.StateEnteredByTheExternalWrite };
			enteredByTheExternalWrite.Setters.Add(new Setter { Property = property, Value = MatrixValues.GetEnteredStateValue(property) });
			VisualStateManager.SetVisualStateGroups(target, [new VisualStateGroup { Name = "CommonStates", States = { new VisualState { Name = MatrixValues.NormalState }, activeAtTheStart, enteredByTheExternalWrite } }]);
			VisualStateManager.GoToState(target, MatrixValues.NormalState);
		}

		if (scenario.Write is OtherWrite.VisualStateWithABindingSetterEnteredThenLeft)
		{
			var stateWithABindingSetter = new VisualState { Name = MatrixValues.StateWithABindingSetter };
			stateWithABindingSetter.Setters.Add(new Setter { Property = property, Value = new Binding(nameof(MatrixBindingSource.Value), BindingMode.OneWay, source: new MatrixBindingSource { Value = MatrixValues.GetEnteredStateValue(property) }) });
			VisualStateManager.SetVisualStateGroups(target, [new VisualStateGroup { Name = "CommonStates", States = { new VisualState { Name = MatrixValues.NormalState }, stateWithABindingSetter } }]);
			VisualStateManager.GoToState(target, MatrixValues.NormalState);
		}

		if (scenario.Write is OtherWrite.DataTriggerWithABindingSetterEnteredThenLeft)
		{
			var dataTrigger = new DataTrigger(typeof(Label)) { Binding = new Binding(nameof(VisualElement.StyleId), source: RelativeBindingSource.Self), Value = MatrixValues.TriggersValueWhenOn };
			dataTrigger.Setters.Add(new Setter { Property = property, Value = new Binding(nameof(MatrixBindingSource.Value), BindingMode.OneWay, source: new MatrixBindingSource { Value = MatrixValues.GetEnteredStateValue(property) }) });
			target.Triggers.Add(dataTrigger);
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

			// SetBinding moves an earlier local value under the binding, while a local value set after it stays a local value
			case StartingValueSource.TwoWayBindingThatRoundsBackWithALocalValueSetAfterIt:
				target.ClearValue(property);
				var sourceUnderALocalValue = new MatrixBindingSource { Value = localValue };
				target.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay, new RoundingBackConverter(), source: sourceUnderALocalValue));
				target.SetValue(property, localValue);
				return sourceUnderALocalValue;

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

			case StartingValueSource.TwoWayBindingWithoutABindingContext:
				target.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay));
				return null;

			case StartingValueSource.TwoWayBindingWhoseSourceConvertsUnits:
				return Bind(target, property, new MatrixBindingSource { UnitsPerValue = MatrixValues.PixelsPerUnit, Value = localValue }, BindingMode.TwoWay);

			case StartingValueSource.TwoWayBindingWhoseSourcePostsPropertyChanged:
				return Bind(target, property, new MatrixBindingSource { Value = localValue, PostPropertyChanged = postPropertyChanged }, BindingMode.TwoWay);

			case StartingValueSource.TwoWayBindingThatRoundsBackWhoseSourcePostsPropertyChanged:
				var postingRoundingSource = new MatrixBindingSource { Value = localValue, PostPropertyChanged = postPropertyChanged };
				target.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay, new RoundingBackConverter(), source: postingRoundingSource));
				return postingRoundingSource;

			case StartingValueSource.TwoWayBindingThroughBindingContext:
				var twoWayItem = new MatrixBindingSource { Value = localValue };
				target.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay));
				target.BindingContext = twoWayItem;
				return twoWayItem;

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

	static Style CreateStyleWithABindingSetter(BindableProperty property, double value) =>
		new(typeof(Label)) { Setters = { new Setter { Property = property, Value = new Binding(nameof(MatrixBindingSource.Value), BindingMode.OneWay, source: new MatrixBindingSource { Value = value }) } } };

	static void ApplyTheLaterStep(Label target, BindableProperty property, LaterStep laterStep)
	{
		switch (laterStep)
		{
			case LaterStep.StyleAssigned:
			case LaterStep.StyleAssignedRightAfterTheEnd:
				target.Style = CreateStyle(property, MatrixValues.GetLaterStyleValue(property));
				break;

			case LaterStep.ValueCleared:
				target.ClearValue(property);
				break;
		}
	}

	// A binding's write ranks below a local value, so it drops a handler value left over the local value of an external write without a PropertyChanged (M3)
	static void BindOneWayToALaterValue(Label target, IEnumerable<BindableProperty> properties)
	{
		foreach (var boundProperty in properties)
		{
			target.SetBinding(boundProperty, new Binding(nameof(MatrixBindingSource.Value), BindingMode.OneWay, source: new MatrixBindingSource { Value = MatrixValues.GetLaterValue(boundProperty) }));
		}
	}

	static void ApplyTheLaterChange(Label target, MatrixBindingSource? targetSource, BindableProperty property, MatrixScenario scenario)
	{
		var laterValue = MatrixValues.GetLaterValue(property);

		if (MatrixScenarios.HasABinding(scenario) && targetSource is not null)
		{
			targetSource.Value = laterValue;
		}
		else if (scenario.Start is StartingValueSource.VisualStateSetterOverALocalValue)
		{
			VisualStateManager.GoToState(target, MatrixValues.NormalState);
		}
		else if (scenario.Start is StartingValueSource.DynamicResource)
		{
			target.Resources[MatrixValues.ResourceKey] = laterValue;
		}
		else
		{
			target.Style = CreateStyle(property, laterValue);
		}
	}

	// AnimationWriteContract.md, Stopped: a keyframe animation stops a Fade, Scale or Rotate run of its properties that starts inside its start, as one that ran before
	static bool IsStoppedByTheKeyframeAnimationInWhoseStartItStarted(MatrixRun run) =>
		MatrixAnimations.GetKind(run.Animation) is AnimatedPropertyKind.FadeScaleOrRotate && run.RunWhoseStartWasRunning is MatrixRun keyframeAnimation
		&& MatrixAnimations.GetKind(keyframeAnimation.Animation) is not AnimatedPropertyKind.FadeScaleOrRotate && keyframeAnimation.Animates(MatrixAnimations.GetPrimaryProperty(run.Animation));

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

			PumpUntil(() => view.GetTickingAnimationCount() is 0 && !IsTheAppsOwnAnimationRunning, "every animation of the view to stop ticking");
			isScenarioOver = true;
			CheckThatNothingChangesAfterTheLastRun();
			RecordTheEnd();
			outcome.OriginalValue = originalValue;
			outcome.KeyframeOffsets = scenario.IsJudgedByTheTranslationFrameRule ? GetKeyframeOffsets(GetCalibrationKey(scenario)) : default;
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
		source = ApplyStartingValueSource(view, property, scenario, PostThePropertyChangedOfTheSource);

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

		var isAChangeAfterEveryRunEnded = !isScenarioOver && !isPerformingAnAct && runs.Count > 0 && runs.TrueForAll(run => run.HasEnded) && !IsTheAppsOwnAnimationRunning;

		if (isAChangeAfterEveryRunEnded)
		{
			outcome.ChangesAfterTheLastRunEnded.Add(FormattableString.Invariant($"{notifiedProperty.PropertyName} raised PropertyChanged ({value:0.####}) after every run's Task ended, outside any act of the scenario"));
		}

		CheckThatNoRunWritesAfterItsEndWrite(notifiedProperty, value, isAChangeAfterEveryRunEnded);

		if (notifiedProperty == property)
		{
			if (IsAnExternalWriteInProgress || valuesQueuedByExternalWrites.Contains((notifiedProperty.PropertyName, value)))
			{
				valueAnExternalWriteLastShowed = value;
			}

			changesOfThePropertyInTheChain++;
			trace.Add(FormattableString.Invariant($"f{ticker.FireCount}:{value:0.####}"));

			if (firstRun is not null && !firstRun.HasEnded)
			{
				FrameOfTheLastNotification = FramesSince(firstRun);
				hasTheFirstRunLeftTheOriginalValue |= value != originalValue;
			}
		}
	}

	// AnimationWriteContract.md P0-d: once a run stopped animating, all it still changes lands in one turn, its end write, so a value an external write sets after that turn stays.
	// A change counts as a run's only when nothing else explains it
	void CheckThatNoRunWritesAfterItsEndWrite(BindableProperty notifiedProperty, double value, bool isAlreadyReportedAsAChangeAfterEveryRunEnded)
	{
		if (isScenarioOver || IsAnExternalWriteInProgress || IsTheAppsOwnAnimationRunning || TryTakeAQueuedExternalWrite(notifiedProperty, value))
		{
			return;
		}

		var runsOfTheProperty = runs.Where(run => run.Animates(notifiedProperty)).ToList();

		if (runsOfTheProperty.Exists(run => !run.HasEnded && !run.HasStoppedAnimating))
		{
			RecordAFrameOfTheFirstRun(notifiedProperty, value, runsOfTheProperty);
			return;
		}

		var stoppedRuns = runsOfTheProperty.Where(run => !run.HasEnded).ToList();

		if (stoppedRuns.Exists(run => run.IsTheTurnOfItsEndWrite(notifiedProperty, currentTurn)))
		{
			return;
		}

		if (stoppedRuns.Find(run => !run.HasAnEndWrite(notifiedProperty)) is MatrixRun runWhoseEndWriteThisIs)
		{
			runWhoseEndWriteThisIs.RecordTheTurnOfItsEndWrite(notifiedProperty, currentTurn);
		}
		else if (stoppedRuns.Count > 0)
		{
			outcome.WritesAfterARunsEndWrite.Add(FormattableString.Invariant($"the {string.Join(" or the ", stoppedRuns.Select(run => run.Label))} changed {notifiedProperty.PropertyName} to {value:0.####} in a later turn than its end write"));
		}
		else if (runsOfTheProperty.Count > 0 && !isAlreadyReportedAsAChangeAfterEveryRunEnded)
		{
			outcome.WritesAfterARunsEndWrite.Add(FormattableString.Invariant($"{notifiedProperty.PropertyName} changed to {value:0.####} after every run that animates it ended, outside an external write"));
		}
	}

	// Only while the first run animates the property alone, so every recorded value is one of its frames; a translation's end write lands after its keyframes ended
	void RecordAFrameOfTheFirstRun(BindableProperty notifiedProperty, double value, List<MatrixRun> runsOfTheProperty)
	{
		if (notifiedProperty != property || firstRun is null || firstRun.HasStoppedAnimating || !runsOfTheProperty.TrueForAll(run => ReferenceEquals(run, firstRun) || run.HasEnded)
			|| (MatrixValues.IsTranslation(property) && !view.AnimationIsRunning(KeyframeAnimationExtensions.AnimationHandle)))
		{
			return;
		}

		outcome.FramesOfTheFirstRun.Add(value);
		LowestFrameOfTheFirstRun = Math.Min(LowestFrameOfTheFirstRun, value);
		HighestFrameOfTheFirstRun = Math.Max(HighestFrameOfTheFirstRun, value);
	}

	bool TryTakeAQueuedExternalWrite(BindableProperty notifiedProperty, double value)
	{
		var index = valuesQueuedByExternalWrites.IndexOf((notifiedProperty.PropertyName, value));

		if (index < 0)
		{
			return false;
		}

		valuesQueuedByExternalWrites.RemoveAt(index);

		return true;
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
		viewModelPixels = originalValue * MatrixValues.PixelsPerUnit;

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

		return StartRunCore(label, animation, cancellation, () => CreateTheAnimation(label, animation).Animate(view, cancellation.Token));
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
		var animation = label is "first run" ? scenario.Animation : scenario.SecondAnimation;
		var run = StartRunCore(label, animation, cancellation, () => CreateTheAnimation(label, animation).Animate(view, token));

		if (label is "first run")
		{
			isArmedToStartTheFirstRun = false;
			firstRun = run;
		}

		return run.Task;
	}

	// Only the first run plays the scenario's easing, fade and length, so the runs that replace it stay the same in every row
	BaseAnimation CreateTheAnimation(string label, MatrixAnimation animation)
	{
		if (label is not "first run")
		{
			return MatrixAnimations.Create(animation);
		}

		var firstRunsAnimation = MatrixAnimations.Create(animation, scenario.Easing, scenario.FadeOvershoot);
		firstRunsAnimation.Length = scenario.Length;

		return firstRunsAnimation;
	}

	MatrixRun StartRunCore(string label, MatrixAnimation animation, CancellationTokenSource cancellation, Func<Task> animate)
	{
		if (runs.TrueForAll(run => run.HasEnded))
		{
			replayLog.Add(new ReplayedWrite(ReplayedWriteKind.ChainStarted));
			changesOfThePropertyInTheChain = 0;
		}

		// A run that animates any animated property of a running run ends that run, so whatever that run still changes is its end write.
		// The matrix starts a Fade, Scale or Rotate run inside a keyframe animation's start only in the restore of the run that keyframe animation replaces, where the keyframe animation stops it instead
		var keyframeAnimationWhoseStartIsRunning = MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.FadeScaleOrRotate
			? runsWhoseStartIsRunning.LastOrDefault(starting => MatrixAnimations.GetKind(starting.Animation) is not AnimatedPropertyKind.FadeScaleOrRotate)
			: null;

		foreach (var replacedRun in runs.Where(running => !running.HasEnded && running != keyframeAnimationWhoseStartIsRunning && MatrixAnimations.GetAnimatedProperties(animation).Any(running.Animates)))
		{
			replacedRun.RecordThatItStoppedAnimating();
		}

		if (label is "first run")
		{
			originalValue = (double)view.GetValue(property);
			lastAcceptedValue = originalValue;
		}

		trace.Add($"[start {label}]");
		var run = new MatrixRun(label, animation, cancellation, ticker.FireCount);
		runs.Add(run);

		if (cancellation.IsCancellationRequested)
		{
			run.WasCancelledBeforeItEnded = true;
			run.RecordThatItStoppedAnimating();
		}

		// Assigned before the start: with the system's animations off every frame plays inside Animate
		if (label is "first run")
		{
			firstRun = run;
		}

		run.RunWhoseStartWasRunning = runsWhoseStartIsRunning.LastOrDefault();
		runsWhoseStartIsRunning.Add(run);

		try
		{
			run.Task = animate();
		}
		finally
		{
			runsWhoseStartIsRunning.Remove(run);
		}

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
		run.WasTheAppsOwnAnimationRunningWhenItEnded = IsTheAppsOwnAnimationRunning;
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

	bool IsInsideAFrameOfTheRunStartedInTheRestore() => runStartedInTheRestore is not null && !runStartedInTheRestore.HasEnded && ticker.FiringDepth > 0;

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

		// A translation's last frame shows the value it adds its offsets to, which an external write may have moved
		return ticker.FiringDepth > 0 && (FramesSince(firstRun) >= finalWriteFrame || isSystemAnimationsSwitchDone)
			&& (value == originalValue || IsTheEndWriteOfARotation(value) || (MatrixValues.IsTranslation(property) && (value == lastExternalWritesValue || value == valueAnExternalWriteLastShowed)));
	}

	// The end write moves the view from the final frame to the external write's value, or, for Rotate alone, from its full Rotation back to the original value
	bool IsTheEndWriteOfANaturalEndOfTheFirstRun(double value) => firstRun is not null && !firstRun.HasEnded && ticker.FiringDepth > 0 && FramesSince(firstRun) >= finalWriteFrame
		&& value == (isFirstWriteDone ? lastExternalWritesValue : originalValue);

	// RotateAnimation's last frame shows the original rotation turned by its full Rotation, and a design that ends at an external value never shows the original again,
	// so its separate end write is the first change away from the last frame's value
	bool IsTheEndWriteOfARotation(double value) => scenario.Animation is MatrixAnimation.Rotate && value != originalValue + MatrixAnimations.RotationOfARotateRun;

	void HandlePropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (scenario.Write is OtherWrite.HandlerRoundsTheTranslationInsideTheRotationsPropertyChanged && e.PropertyName == VisualElement.RotationProperty.PropertyName && !isScenarioOver && IsOutsideAnAct && IsInsideAFrameOfTheFirstRun(1))
		{
			RoundTheFrame((double)view.GetValue(property));
			return;
		}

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
		if (scenario.SecondMoment is WriteMoment.WhenTheFirstWriteLands && isFirstWriteDone && !isSecondWriteDone && IsOutsideAnAct && value == lastExternalWritesValue)
		{
			PerformWrite(scenario.SecondWrite, isSecondWrite: true);
		}

		if (!IsOutsideAnAct)
		{
			return;
		}

		if (scenario.Moment is WriteMoment.OnEveryFrame && (IsInsideAFrameOfTheFirstRun(1) || IsInsideAFrameOfTheRunStartedInTheRestore()))
		{
			switch (scenario.Write)
			{
				case OtherWrite.HandlerRoundsFramesToAGrid:
					RoundTheFrame(value);
					break;
				case OtherWrite.HandlerMirrorsToPixelsAndWritesBackARoundTripThatDiffers:
					MirrorTheFrameToPixels(value);
					break;
				case OtherWrite.HandlerSetsAFrameFartherThenTheNextWithinRoundOff:
					SetAFrameFartherThenTheNextWithinRoundOff(value);
					break;
				case OtherWrite.HandlerRoundsTheTranslationInsideTheRotationsPropertyChanged:
					break;
				default:
					RejectOrClampTheFrame(value);
					break;
			}
		}

		if (!isFirstWriteDone && scenario.Moment is WriteMoment.InsideAFramesPropertyChanged && IsInsideAFrameOfTheFirstRun(writeFrame))
		{
			PerformWrite(scenario.Write, isSecondWrite: false);
		}

		if (!isFirstWriteDone && scenario.Moment is WriteMoment.InsideTheFirstChangesPropertyChanged && IsInsideAFrameOfTheFirstRun(1) && value != originalValue)
		{
			PerformWrite(scenario.Write, isSecondWrite: false);
		}

		// The rows of the revealing moment choose starts where the write reveals the original value
		if (isFirstWriteDone && !isSecondWriteDone && IsInsideAFrameOfTheFirstRun(1) && firstRun is not null
			&& ((scenario.SecondMoment is WriteMoment.InsideTheNextChangesPropertyChanged && value != lastExternalWritesValue)
				|| (scenario.SecondMoment is WriteMoment.InsideAFramesPropertyChangedTwoFramesLater && FramesSince(firstRun) >= frameOfTheFirstWrite + 2)
				|| (scenario.SecondMoment is WriteMoment.InsideTheFirstLaterFrameThatShowsTheValueItReveals && FramesSince(firstRun) > frameOfTheFirstWrite && value == originalValue)))
		{
			PerformWrite(scenario.SecondWrite, isSecondWrite: true);
		}

		if (!hasEndingStarted && MatrixScenarios.IsEndingInsideAHandler(scenario.Ending) && IsInsideAFrameOfTheFirstRun(endingFrame) && IsAwayFromTheOriginalValue)
		{
			PerformTheEnding();
		}
		else if (!hasEndingStarted && scenario.Ending is RunEnding.HandlerThrowsOnTheFinalWrite && IsTheFinalWriteOfTheFirstRun(value))
		{
			PerformTheEnding();
		}
		else if (!hasEndingStarted && scenario.Ending is RunEnding.TokenCancelledInsideTheEndWriteOfANaturalEnd && IsTheEndWriteOfANaturalEndOfTheFirstRun(value))
		{
			PerformTheEnding();
		}

		if (scenario.FollowUp is ChainFollowUp.NestedRunCancelledInsideItsThirdPropertyChanged && runThatReplacedIt is not null && !isFollowUpCancelDone && ++notificationsOfTheReplacingRun >= 3)
		{
			isFollowUpCancelDone = true;
			Act("cancel the replacing run", () => CancelRun(runThatReplacedIt));
		}
	}

	bool IsTheRestoresPropertyChanged(double value)
	{
		var isWaitingForTheRestore = (scenario.Moment is WriteMoment.InsideTheRestoresPropertyChanged && !isFirstWriteDone)
			|| (scenario.SecondMoment is WriteMoment.InsideTheRestoresPropertyChanged && !isSecondWriteDone)
			|| (scenario.ActionInTheRestore is not RestoreHandlerAction.None && !isTheRunStartedInTheRestoreDone);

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

			if (scenario.ActionInTheRestore is not RestoreHandlerAction.None && !isTheRunStartedInTheRestoreDone)
			{
				isTheRunStartedInTheRestoreDone = true;
				Act("the restore's handler starts a run", () =>
				{
					runStartedInTheRestore = StartRun("run started in the restore", scenario.AnimationStartedInTheRestore ?? scenario.SecondAnimation);

					if (scenario.ActionInTheRestore is RestoreHandlerAction.StartsARunAndCancelsIt)
					{
						CancelRun(runStartedInTheRestore);
					}
				});
			}
		}
		finally
		{
			isPerformingAnAct = wasPerformingAnAct;
		}
	}

	void RoundTheFrame(double value)
	{
		var step = MatrixValues.GetGridStep(property);
		var valueOnTheGrid = Math.Round(value / step) * step;

		if (valueOnTheGrid != value)
		{
			isFirstWriteDone = true;
			outcome.ValueOfTheLastPropertyChangedInWhichAHandlerWrote = value;
			Act(FormattableString.Invariant($"handler rounds to {valueOnTheGrid:0.####}"), () => WriteALocalValue(valueOnTheGrid));
		}
	}

	// A view model that stores pixels and mirrors the view by hand writes back only a round trip that changed the value, at most once a frame
	void MirrorTheFrameToPixels(double value)
	{
		var pixels = value * MatrixValues.PixelsPerUnit;

		if (pixels == viewModelPixels || frameOfTheLastMirroredValue == ticker.FireCount)
		{
			viewModelPixels = pixels;
			return;
		}

		viewModelPixels = pixels;
		var roundTrip = pixels / MatrixValues.PixelsPerUnit;

		if (roundTrip != value)
		{
			isFirstWriteDone = true;
			frameOfTheLastMirroredValue = ticker.FireCount;
			Act(FormattableString.Invariant($"view model writes back {roundTrip:R}"), () => WriteALocalValue(roundTrip));
		}
	}

	void SetAFrameFartherThenTheNextWithinRoundOff(double value)
	{
		if (firstRun is null || value == originalValue)
		{
			return;
		}

		if (frameOfTheFartherValue < 0 && FramesSince(firstRun) >= writeFrame)
		{
			frameOfTheFartherValue = FramesSince(firstRun);
			isFirstWriteDone = true;
			var fartherValue = value + MatrixValues.GetGridStep(property);
			Act(FormattableString.Invariant($"handler sets {fartherValue:R}"), () => WriteALocalValue(fartherValue));
		}
		else if (frameOfTheFartherValue >= 0 && !hasWrittenWithinRoundOff && FramesSince(firstRun) > frameOfTheFartherValue)
		{
			hasWrittenWithinRoundOff = true;
			var valueWithinRoundOff = MatrixValues.GetOneRoundingStepFrom(value);
			Act(FormattableString.Invariant($"handler sets {valueWithinRoundOff:R}, one rounding step from {value:R}"), () => WriteALocalValue(valueWithinRoundOff));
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

		var nestedWrite = scenario.Write is OtherWrite.HandlerRejectsFramesWithThePreviousValue ? lastAcceptedValue : originalValue + (Math.Sign(value - originalValue) * distance);
		isFirstWriteDone = true;
		outcome.ValueOfTheLastPropertyChangedInWhichAHandlerWrote = value;
		Act(FormattableString.Invariant($"handler sets {nestedWrite:0.####}"), () => WriteALocalValue(nestedWrite));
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
		// Between frames whatever moment entered it: a run can hold its value for several frames, which then raise no PropertyChanged to leave it in
		else if (IsTheStateWithABindingSetterToBeLeft() && IsFirstRunRunning && FramesSince(firstRun) >= frameThatLeavesTheStateWithABindingSetter)
		{
			LeaveTheStateWithABindingSetter();
		}

		if (IsJustBeforeTheFinalWriteOfTheFirstRun)
		{
			if (!isFirstWriteDone && scenario.Moment is WriteMoment.JustBeforeTheFinalWrite)
			{
				PerformWrite(scenario.Write, isSecondWrite: false);
			}

			if (!isSecondWriteDone && scenario.SecondMoment is WriteMoment.JustBeforeTheFinalWrite)
			{
				PerformWrite(scenario.SecondWrite, isSecondWrite: true);
			}
		}

		// A run that holds its value for some frames, as Tada does, raises no PropertyChanged there, so a second write that waits for a change comes later
		var isASecondWriteInsideAFrameStillToCome = scenario.SecondMoment is WriteMoment.InsideTheNextChangesPropertyChanged or WriteMoment.InsideAFramesPropertyChangedTwoFramesLater or WriteMoment.InsideTheFirstLaterFrameThatShowsTheValueItReveals
			&& !isSecondWriteDone;

		if (!hasEndingStarted && MatrixScenarios.IsEndingBetweenFrames(scenario.Ending) && IsFirstRunRunning && FramesSince(firstRun) >= endingFrame && IsAwayFromTheOriginalValue && !isASecondWriteInsideAFrameStillToCome)
		{
			PerformTheEnding();
		}

		if (!isSecondWriteDone && scenario.SecondMoment is WriteMoment.BetweenFrames && runThatReplacedIt is not null && FramesSince(runThatReplacedIt) >= frameOfTheSecondWriteInTheReplacingRun)
		{
			PerformWrite(scenario.SecondWrite, isSecondWrite: true);
		}

		if (scenario.FollowUp is ChainFollowUp.RunStartedInTheRestoreCancelledAfterItsFirstFrame && runStartedInTheRestore is not null && !isFollowUpCancelDone && !runStartedInTheRestore.HasEnded && FramesSince(runStartedInTheRestore) >= 1)
		{
			isFollowUpCancelDone = true;
			Act("cancel the run started in the restore after its first frame", () => CancelRun(runStartedInTheRestore));
		}

		if (scenario.FollowUp is ChainFollowUp.AppWritesDuringTheRunStartedInTheRestoreThenAThirdRunReplacesIt && runStartedInTheRestore is not null)
		{
			if (!isFollowUpWriteDone && FramesSince(runStartedInTheRestore) >= 2)
			{
				isFollowUpWriteDone = true;
				Act("app writes during the run started in the restore", () => WriteALocalValue(MatrixValues.GetExternalWritesSecondValue(property, originalValue)));
			}
			else if (isFollowUpWriteDone && !isThirdRunStarted && FramesSince(runStartedInTheRestore) >= 4)
			{
				isThirdRunStarted = true;
				Act("a third run replaces the run started in the restore", () => StartRun("third run", scenario.Animation));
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
				runThatReplacedIt = StartRun("second run", scenario.SecondAnimation);
				break;

			case RunEnding.NestedRunStartedInsideAFramesPropertyChanged:
				runThatReplacedIt = StartRun("second run", scenario.SecondAnimation);
				break;

			case RunEnding.ReplacingRunStartedBetweenFrames:
				if (behavior is not null)
				{
					ExecuteTheBehavior("second run");
					runThatReplacedIt = runs.LastOrDefault(started => started.Label is "second run");
				}
				else
				{
					runThatReplacedIt = StartRun("second run", scenario.SecondAnimation);
				}

				break;

			case RunEnding.CancelAnimationsBetweenFrames:
				CancelTheViewsAnimations();
				break;

			case RunEnding.AnimationBehaviorOfAnotherAnimationTriggeredBetweenFrames:
				TriggerAnAnimationBehaviorOfAnotherAnimation();
				break;

			case RunEnding.TokenCancelledInsideTheEndWriteOfANaturalEnd:
			case RunEnding.TokenCancelledInTheTurnOfANaturalEnd:
				CancelRun(run);
				break;

			case RunEnding.CancelAnimationsThenTokenCancelledBetweenFrames:
				CancelTheViewsAnimations();
				CancelRun(run);
				break;

			case RunEnding.ReplacingRunStartedThenTokenCancelledBetweenFrames:
				runThatReplacedIt = StartRun("second run", scenario.SecondAnimation);
				CancelRun(run);
				break;

			case RunEnding.HandlerThrowsOnAFrame:
			case RunEnding.HandlerThrowsOnTheFinalWrite:
				ThrowFromTheHandler(run);
				break;

			default:
				throw new InvalidOperationException($"{scenario.Ending} has no ending action");
		}
	}

	void CancelTheViewsAnimations()
	{
		// .NET MAUI's CancelAnimations stops the animations under its handles, and of the Toolkit's animations only Fade, Scale and Rotate run under them
		foreach (var run in runs.Where(run => !run.HasEnded && MatrixAnimations.GetKind(run.Animation) is AnimatedPropertyKind.FadeScaleOrRotate))
		{
			run.RecordThatItStoppedAnimating();
		}

		view.CancelAnimations();
	}

	// AnimationBehavior stops every running animation of its view, keyframe animations too. Its own run is a Fade, Scale or Rotate run of another property,
	// because a keyframe run would replace a keyframe run that the restore started
	void TriggerAnAnimationBehaviorOfAnotherAnimation()
	{
		foreach (var run in runs.Where(run => !run.HasEnded))
		{
			run.RecordThatItStoppedAnimating();
		}

		var otherAnimation = new[] { MatrixAnimation.Fade, MatrixAnimation.FlipVertical }.First(candidate => !MatrixAnimations.GetAnimatedProperties(candidate).Any(animatedProperties.Contains));
		behaviorOfAnotherAnimation ??= new AnimationBehavior { AnimationType = MatrixAnimations.Create(otherAnimation) };

		if (!view.Behaviors.Contains(behaviorOfAnotherAnimation))
		{
			view.Behaviors.Add(behaviorOfAnotherAnimation);
		}

		behaviorOfAnotherAnimation.AnimateCommand.Execute(CancellationToken.None);
	}

	void ThrowFromTheHandler(MatrixRun run)
	{
		var exception = new MatrixHandlerException("A PropertyChanged handler of the matrix throws");
		outcome.ThrownException = exception;
		outcome.StuckPropertyName = property.PropertyName;
		outcome.ValueOfTheThrowingWrite = (double)view.GetValue(property);
		outcome.PlatformValueBeforeTheThrowingWrite = platformView.GetPlatformValue(property);

		// A write pushes its value to a TwoWay source before its PropertyChanged, but an app's ClearValue in the same handler never does (M8), and after the throw no write lands
		outcome.WasTheTwoWaySourceOutOfSyncAtTheThrow = MatrixScenarios.HasATwoWayBinding(scenario) && source is not null && source.Value != GetExpectedTwoWaySourceValue(outcome.ValueOfTheThrowingWrite);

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
			frameOfTheFirstWrite = firstRun is null ? 0 : FramesSince(firstRun);
		}

		var currentValue = (double)view.GetValue(property);

		switch (write)
		{
			case OtherWrite.None:
				return;

			case OtherWrite.HandlerWritesTheValueItWasToldOneRoundingStepOff:
				var nestedWrite = MatrixValues.GetOneRoundingStepFrom(currentValue);
				Act(FormattableString.Invariant($"handler writes {nestedWrite:R}, one rounding step from {currentValue:R}"), () => WriteALocalValue(nestedWrite));
				break;

			case OtherWrite.BindingSourceRaisesPropertyChangedAgain:
				Act("source raises PropertyChanged again without a change", () => WriteTheSourcesValueAgain(source => source.RaiseValueChangedAgain()));
				break;

			case OtherWrite.BindingSourceRaisesPropertyChangedForEveryProperty:
				Act("source raises PropertyChanged for every property", () => WriteTheSourcesValueAgain(source => source.RaiseRefreshAll()));
				break;

			case OtherWrite.AppWritesALocalValue:
				var appsValue = isSecondWrite ? MatrixValues.GetExternalWritesSecondValue(property, originalValue) : MatrixValues.GetExternalWritesValue(property, originalValue);
				Act(FormattableString.Invariant($"app writes {appsValue:0.####}"), () => WriteALocalValue(appsValue));
				break;

			case OtherWrite.BindingSourceChanges:
				var sourcesValue = isSecondWrite ? MatrixValues.GetExternalWritesSecondValue(property, originalValue) : MatrixValues.GetExternalWritesValue(property, originalValue);
				Act(FormattableString.Invariant($"source changes to {sourcesValue:0.####}"), () => ChangeTheSource(sourcesValue));
				break;

			case OtherWrite.HandlerWritesTheValueItWasTold:
				Act(FormattableString.Invariant($"handler writes {currentValue:0.####} back"), () => WriteALocalValue(currentValue));
				break;

			case OtherWrite.VisualStateEntered:
				Act("enter a VisualState", () =>
				{
					replayLog.Add(new ReplayedWrite(ReplayedWriteKind.VisualState, StateName: MatrixValues.StateEnteredByTheExternalWrite));
					WriteAsAnExternalWrite(property, MatrixValues.GetEnteredStateValue(property), () => VisualStateManager.GoToState(view, MatrixValues.StateEnteredByTheExternalWrite));
				});
				break;

			case OtherWrite.AppClearsTheValue:
				Act("app clears the value", ClearTheValue);
				break;

			case OtherWrite.StyleChanges:
				var stylesValue = MatrixValues.GetExternalWritesValue(property, originalValue);
				Act(FormattableString.Invariant($"app assigns a Style with {stylesValue:0.####}"), () => AssignAStyle(stylesValue));
				break;

			case OtherWrite.VisualStateLeft:
				Act("leave the VisualState", () =>
				{
					var valueBefore = (double)view.GetValue(property);
					var isInsideAWrite = IsInsideAWriteOfTheProperty();
					WriteAsAnExternalWrite(() => VisualStateManager.GoToState(view, MatrixValues.NormalState));
					lastExternalWritesValue = (double)view.GetValue(property);
					replayLog.Add(new ReplayedWrite(ReplayedWriteKind.VisualState, StateName: MatrixValues.NormalState, IsAnEqualWriteInsideAWrite: isInsideAWrite && valueBefore == lastExternalWritesValue));
				});
				break;

			case OtherWrite.AppWritesTheCurrentValue:
				Act(FormattableString.Invariant($"app writes {currentValue:0.####}, the value the view shows"), () => WriteALocalValue(currentValue));
				break;

			case OtherWrite.AppWritesTheOtherAnimatedProperty:
				var otherProperty = MatrixAnimations.GetAnimatedProperties(scenario.Animation)[1];
				var otherPropertysValue = MatrixValues.GetExternalWritesValue(otherProperty, MatrixValues.GetLocalStartValue(otherProperty));
				outcome.OtherAnimatedPropertyWrittenByTheApp = otherProperty.PropertyName;
				outcome.ValueTheAppWroteToTheOtherAnimatedProperty = otherPropertysValue;
				Act(FormattableString.Invariant($"app writes {otherPropertysValue:0.####} to {otherProperty.PropertyName}"), () => WriteAsAnExternalWrite(otherProperty, otherPropertysValue, () => view.SetValue(otherProperty, otherPropertysValue)));
				break;

			case OtherWrite.HandlerThrows:
				Act("handler throws", () => ThrowFromTheHandler(firstRun ?? throw new InvalidOperationException("No first run to throw in")));
				break;

			case OtherWrite.AppSetsATwoWayBinding:
				var boundValue = MatrixValues.GetExternalWritesValue(property, originalValue);
				Act(FormattableString.Invariant($"app sets a TwoWay binding to {boundValue:0.####}"), () => SetATwoWayBinding(boundValue));
				break;

			case OtherWrite.AppSetsATwoWayBindingToTheCurrentValue:
				Act(FormattableString.Invariant($"app sets a TwoWay binding to {currentValue:0.####}, the value the view shows"), () => SetATwoWayBinding(currentValue));
				break;

			case OtherWrite.BindingContextGivenToATwoWayBinding:
				var bindingContextsValue = MatrixValues.GetExternalWritesValue(property, originalValue);
				Act(FormattableString.Invariant($"BindingContext given with {bindingContextsValue:0.####}"), () => GiveTheTwoWayBindingItsBindingContext(bindingContextsValue));
				break;

			case OtherWrite.BindingContextWithTheCurrentValueGivenToATwoWayBinding:
				Act(FormattableString.Invariant($"BindingContext given with {currentValue:0.####}, the value the view shows"), () => GiveTheTwoWayBindingItsBindingContext(currentValue));
				break;

			case OtherWrite.AppSetsAOneWayToSourceBinding:
				Act("app sets a OneWayToSource binding", () =>
				{
					RecordTheFrameABindingKeepsUnderIt();
					replayLog.Add(new ReplayedWrite(ReplayedWriteKind.OneWayToSourceBindingSet));
					WriteAsAnExternalWrite(() => Bind(view, property, new MatrixBindingSource(), BindingMode.OneWayToSource));
				});
				break;

			// On .NET MAUI 11.0.10 the setter's binding ranks below the frame it keeps under it, so its value never shows during the run; from 11.0.20 on it replaces the frame as a plain Style setter does, unless a binding the app set keeps it from applying (AnimationWriteContract.md L8)
			case OtherWrite.StyleWithABindingSetterAssigned:
				var bindingSettersValue = MatrixValues.GetExternalWritesValue(property, originalValue);
				Act(FormattableString.Invariant($"app assigns a Style whose setter binds {bindingSettersValue:0.####}"), () =>
				{
					RecordTheFrameABindingKeepsUnderIt();
					replayLog.Add(new ReplayedWrite(ReplayedWriteKind.StyleWithABindingSetterAssigned, bindingSettersValue));
					WriteAsAnExternalWrite(() => view.Style = CreateStyleWithABindingSetter(property, bindingSettersValue));
				});
				break;

			case OtherWrite.VisualStateWithABindingSetterEnteredThenLeft:
				Act("enter a VisualState whose setter is a binding", () =>
				{
					RecordTheFrameABindingKeepsUnderIt();
					replayLog.Add(new ReplayedWrite(ReplayedWriteKind.VisualState, StateName: MatrixValues.StateWithABindingSetter));
					WriteAsAnExternalWrite(property, MatrixValues.GetEnteredStateValue(property), () => VisualStateManager.GoToState(view, MatrixValues.StateWithABindingSetter));
					lastExternalWritesValue = MatrixValues.GetEnteredStateValue(property);
				});
				break;

			case OtherWrite.DataTriggerWithABindingSetterEnteredThenLeft:
				Act("enter a DataTrigger whose setter is a binding", () =>
				{
					RecordTheFrameABindingKeepsUnderIt();
					replayLog.Add(new ReplayedWrite(ReplayedWriteKind.TriggerSwitched, StateName: MatrixValues.TriggersValueWhenOn));
					WriteAsAnExternalWrite(property, MatrixValues.GetEnteredStateValue(property), () => view.StyleId = MatrixValues.TriggersValueWhenOn);
					lastExternalWritesValue = MatrixValues.GetEnteredStateValue(property);
				});
				break;

			case OtherWrite.BindingContextSwitchedToAnItemThatRaisesNoPropertyChanged:
				var plainItemsValue = MatrixValues.GetExternalWritesValue(property, originalValue);
				Act(FormattableString.Invariant($"BindingContext switched to an item with {plainItemsValue:0.####} that raises no PropertyChanged"), () =>
				{
					var plainItem = new MatrixBindingSource { Value = plainItemsValue, ShouldRaisePropertyChanged = false };
					lastExternalWritesValue = plainItemsValue;
					replayLog.Add(new ReplayedWrite(ReplayedWriteKind.BindingContextItemThatRaisesNoPropertyChanged, plainItemsValue));
					source = plainItem;
					WriteAsAnExternalWrite(property, plainItemsValue, () => view.BindingContext = plainItem);
				});
				break;

			// Without a source the binding writes the property's default value
			case OtherWrite.BindingContextSetToNull:
				Act("BindingContext set to null", () =>
				{
					replayLog.Add(new ReplayedWrite(ReplayedWriteKind.BindingContextCleared));
					source = null;
					WriteAsAnExternalWrite(property, (double)property.DefaultValue, () => view.BindingContext = null);
					lastExternalWritesValue = (double)view.GetValue(property);
				});
				break;

			case OtherWrite.AppRemovesTheBindingAndWritesALocalValue:
				var valueAfterTheRemove = MatrixValues.GetExternalWritesValue(property, originalValue);
				Act(FormattableString.Invariant($"app removes the binding and writes {valueAfterTheRemove:0.####}"), () =>
				{
					replayLog.Add(new ReplayedWrite(ReplayedWriteKind.BindingRemoved));
					source = null;
					WriteAsAnExternalWrite(() => view.RemoveBinding(property));
					WriteALocalValue(valueAfterTheRemove);
				});
				break;

			case OtherWrite.AppStartsItsOwnMauiAnimation:
				var target = MatrixValues.GetMauiAnimationTarget(property);
				Act(FormattableString.Invariant($"app animates to {target:0.####}"), () =>
				{
					replayLog.Add(new ReplayedWrite(ReplayedWriteKind.LocalValue, target));
					WriteAsAnExternalWrite(() => appsMauiAnimationTask = StartTheAppsMauiAnimation(target));
				});
				break;

			default:
				throw new ArgumentOutOfRangeException(nameof(write), write, null);
		}
	}

	// .NET MAUI writes the source's value again, which holds the frame the run last wrote; the shadow, whose source never got that frame, replays it as a source write (AnimationWriteContract.md L9)
	void WriteTheSourcesValueAgain(Action<MatrixBindingSource> raise)
	{
		var bindingSource = source ?? throw new InvalidOperationException("The scenario raises a binding source's PropertyChanged but has no binding");
		lastExternalWritesValue = bindingSource.Value;
		replayLog.Add(new ReplayedWrite(ReplayedWriteKind.SourceValue, bindingSource.Value));
		WriteAsAnExternalWrite(() => raise(bindingSource));
	}

	// Runs the PropertyChanged that the source raised while the property was being written later, between frames, as .NET MAUI's dispatch does for a source on another thread
	void PostThePropertyChangedOfTheSource(Action raise) => loop.Post(_ =>
	{
		if (runs.Exists(run => !run.HasEnded) && source is not null)
		{
			replayLog.Add(new ReplayedWrite(ReplayedWriteKind.SourceValue, source.Value));
		}

		WriteAsAnExternalWrite(raise);
	}, null);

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

	// AnimationWriteContract.md L2 classifies a write within round-off of the frame like an equal write
	void WriteALocalValue(double value)
	{
		lastExternalWritesValue = value;
		replayLog.Add(new ReplayedWrite(ReplayedWriteKind.LocalValue, value, IsAnEqualWriteInsideAWrite: IsInsideAWriteOfTheProperty() && MatrixValues.AreEqualUpToRoundOff(value, (double)view.GetValue(property)),
			IsItInsideTheChainsFirstChange: changesOfThePropertyInTheChain is 1));
		WriteAsAnExternalWrite(property, value, () => view.SetValue(property, value));
	}

	void ClearTheValue()
	{
		var valueBefore = (double)view.GetValue(property);
		var isInsideAWrite = IsInsideAWriteOfTheProperty();
		WriteAsAnExternalWrite(() => view.ClearValue(property));
		lastExternalWritesValue = (double)view.GetValue(property);
		replayLog.Add(new ReplayedWrite(ReplayedWriteKind.ClearedValue, lastExternalWritesValue, IsAnEqualWriteInsideAWrite: isInsideAWrite && valueBefore == lastExternalWritesValue));
	}

	// Inside a write BindableObject queues the setter's write, so only the setter's value can be compared with the value the view shows
	void AssignAStyle(double value)
	{
		lastExternalWritesValue = value;
		replayLog.Add(new ReplayedWrite(ReplayedWriteKind.StyleAssigned, value, IsAnEqualWriteInsideAWrite: IsInsideAWriteOfTheProperty() && value == (double)view.GetValue(property)));
		WriteAsAnExternalWrite(property, value, () => view.Style = CreateStyle(property, value));
	}

	bool IsTheStateWithABindingSetterToBeLeft() => scenario.Write is (OtherWrite.VisualStateWithABindingSetterEnteredThenLeft or OtherWrite.DataTriggerWithABindingSetterEnteredThenLeft) && isFirstWriteDone && !isTheStateWithABindingSetterLeft;

	void LeaveTheStateWithABindingSetter()
	{
		isTheStateWithABindingSetterLeft = true;
		var isATrigger = scenario.Write is OtherWrite.DataTriggerWithABindingSetterEnteredThenLeft;
		Act(isATrigger ? "leave the DataTrigger whose setter is a binding" : "leave the VisualState whose setter is a binding", () =>
		{
			WriteAsAnExternalWrite(() =>
			{
				if (isATrigger)
				{
					view.StyleId = string.Empty;
				}
				else
				{
					VisualStateManager.GoToState(view, MatrixValues.NormalState);
				}
			});
			lastExternalWritesValue = (double)view.GetValue(property);
			replayLog.Add(isATrigger
				? new ReplayedWrite(ReplayedWriteKind.TriggerSwitched, StateName: string.Empty)
				: new ReplayedWrite(ReplayedWriteKind.VisualState, StateName: MatrixValues.NormalState));
		});
	}

	// SetBinding moves the top entry into the binding's slot when it ranks above it (from .NET MAUI 11.0.20 on only for a binding at or above that slot, which a Style's setter is not): during a run that entry is the run's frame (AnimationWriteContract.md L8)
	void RecordTheFrameABindingKeepsUnderIt()
	{
		if (runs.Exists(run => !run.HasEnded && run.Animates(property)))
		{
			outcome.ValueOfTheFrameKeptUnderABinding = (double)view.GetValue(property);
			replayLog.Add(new ReplayedWrite(ReplayedWriteKind.FrameKeptUnderABinding, outcome.ValueOfTheFrameKeptUnderABinding));
		}
	}

	void SetATwoWayBinding(double value)
	{
		RecordTheFrameABindingKeepsUnderIt();
		var bindingSource = new MatrixBindingSource { Value = value };
		lastExternalWritesValue = value;
		replayLog.Add(new ReplayedWrite(ReplayedWriteKind.TwoWayBindingSet, value, IsAnEqualWriteInsideAWrite: IsInsideAWriteOfTheProperty() && value == (double)view.GetValue(property)));
		source = bindingSource;
		WriteAsAnExternalWrite(property, value, () => Bind(view, property, bindingSource, BindingMode.TwoWay));
	}

	void GiveTheTwoWayBindingItsBindingContext(double value)
	{
		var item = new MatrixBindingSource { Value = value };
		lastExternalWritesValue = value;
		replayLog.Add(new ReplayedWrite(ReplayedWriteKind.BindingContextItem, value, IsAnEqualWriteInsideAWrite: IsInsideAWriteOfTheProperty() && value == (double)view.GetValue(property)));
		source = item;
		WriteAsAnExternalWrite(property, value, () => view.BindingContext = item);
	}

	bool IsInsideAWriteOfTheProperty() => BindablePropertyStateReader.Read(view, property).IsBeingSet;

	void ChangeTheSource(double value)
	{
		if (source is null)
		{
			throw new InvalidOperationException("The scenario changes a binding source but has no binding");
		}

		lastExternalWritesValue = value;
		replayLog.Add(new ReplayedWrite(ReplayedWriteKind.SourceValue, value, IsAnEqualWriteInsideAWrite: IsInsideAWriteOfTheProperty() && value == (double)view.GetValue(property)));
		WriteAsAnExternalWrite(property, value, () => source.Value = value);
	}

	// BindableObject queues a write made while the property is being set and lands it after that set returned, outside this write, so its value tells it apart then
	void WriteAsAnExternalWrite(BindableProperty writtenProperty, double valueItLands, Action write)
	{
		if (BindablePropertyStateReader.Read(view, writtenProperty).IsBeingSet)
		{
			valuesQueuedByExternalWrites.Add((writtenProperty.PropertyName, valueItLands));
		}

		WriteAsAnExternalWrite(write);
	}

	// For writes BindableObject never queues (ClearValue, which leaving a VisualState uses too) or that write the value the view already shows
	void WriteAsAnExternalWrite(Action write)
	{
		externalWriteDepth++;

		try
		{
			write();
		}
		finally
		{
			externalWriteDepth--;
		}
	}

	void CancelRun(MatrixRun run)
	{
		if (!run.HasEnded)
		{
			run.WasCancelledBeforeItEnded = true;
			run.RecordThatItStoppedAnimating();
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
					WriteAsAnExternalWrite(() => source?.RaiseRefreshAll());
				});
				break;

			case AtRestAction.BindingContextResetToAnEqualItem:
				Act("BindingContext reset to an equal item", () =>
				{
					var item = new MatrixBindingSource { Value = source?.Value ?? double.NaN };
					replayLog.Add(new ReplayedWrite(ReplayedWriteKind.BindingContextItem, item.Value));
					source = item;
					WriteAsAnExternalWrite(() => view.BindingContext = item);
				});
				break;

			case AtRestAction.AppWritesALocalValue:
				Act("app writes at rest", () => WriteALocalValue(MatrixValues.GetExternalWritesSecondValue(property, originalValue)));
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

		var isFirstWritePending = scenario.Write is not OtherWrite.None && scenario.Moment is not (WriteMoment.None or WriteMoment.OnEveryFrame)
			&& (!isFirstWriteDone || IsTheStateWithABindingSetterToBeLeft());
		var isEndingPending = scenario.Ending is not RunEnding.NaturalEnd && !isEndingDone;
		var isSecondWritePending = scenario.SecondWrite is not OtherWrite.None && !isSecondWriteDone;
		var isTheRunStartedInTheRestorePending = scenario.ActionInTheRestore is not RestoreHandlerAction.None && !isTheRunStartedInTheRestoreDone;
		// L3: .NET MAUI's AbortAnimation loops while its handle exists, so it also aborts a run started inside the abort it is running
		outcome.WasTheRunStartedInTheRestoreAbortedAtOnce = runStartedInTheRestore is not null && runStartedInTheRestore.HasEnded && runStartedInTheRestore.FramesBeforeItEnded <= 1 && !runStartedInTheRestore.WasCancelledBeforeItEnded
			&& !IsStoppedByTheKeyframeAnimationInWhoseStartItStarted(runStartedInTheRestore);

		var isFollowUpPending = scenario.FollowUp switch
		{
			ChainFollowUp.AppWritesDuringTheRunStartedInTheRestoreThenAThirdRunReplacesIt => !isThirdRunStarted && !outcome.WasTheRunStartedInTheRestoreAbortedAtOnce,
			ChainFollowUp.NestedRunCancelledInsideItsThirdPropertyChanged or ChainFollowUp.RunStartedInTheRestoreCancelledAfterItsFirstFrame => !isFollowUpCancelDone,
			_ => false
		};

		// AnimationWriteContract.md, cell "Replaced inside a write": a run that another run of its property replaces may hand the view to it without a restore, so no restore's PropertyChanged comes to act in
		var wasHandedOverWithoutARestore = isFirstWritePending && !isEndingPending && !isSecondWritePending && !isTheRunStartedInTheRestorePending && !isFollowUpPending
			&& scenario.Moment is WriteMoment.InsideTheRestoresPropertyChanged
			&& MatrixScenarios.GetTheEndingWithoutItsSameTurnTokenCancellation(scenario.Ending) is RunEnding.NestedRunStartedInsideAFramesPropertyChanged or RunEnding.ReplacingRunStartedBetweenFrames
			&& MatrixAnimations.GetAnimatedProperties(scenario.SecondAnimation).Contains(property);

		if (wasHandedOverWithoutARestore)
		{
			trace.Add("[handed over without a restore: the write inside the restore's PropertyChanged does not apply]");
		}
		else if (isFirstWritePending || isEndingPending || isSecondWritePending || isTheRunStartedInTheRestorePending || isFollowUpPending)
		{
			outcome.ScenarioProblems.Add($"the scenario did not happen: every run ended before {(isFirstWritePending ? "the other write" : isEndingPending ? "the ending action" : isSecondWritePending ? "the second write" : isTheRunStartedInTheRestorePending ? "the run started in the restore" : "the follow-up")} could act");
		}

		return true;
	}

	void PumpUntil(Func<bool> isDone, string goal)
	{
		for (var frame = 0; frame < maximumFrames; frame++)
		{
			loop.RunPostedWork(StartATurn);
			StartATurn();
			PerformBetweenFramesActs();
			loop.RunPostedWork(StartATurn);

			if (isDone())
			{
				return;
			}

			if (ticker.IsRunning)
			{
				StartATurn();
				ticker.FireFrame();
				PerformTheActsOfTheTurnThatEndedAFrame();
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
			loop.RunPostedWork(StartATurn);

			if (ticker.IsRunning)
			{
				StartATurn();
				ticker.FireFrame();
			}
		}

		loop.RunPostedWork(StartATurn);
	}

	// A keyframe run's MAUI animation ends in the frame that plays its end, and its Task ends in a later turn
	void PerformTheActsOfTheTurnThatEndedAFrame()
	{
		if (!hasEndingStarted && scenario.Ending is RunEnding.TokenCancelledInTheTurnOfANaturalEnd && firstRun is not null && !firstRun.HasEnded && FramesSince(firstRun) >= finalWriteFrame
			&& !view.AnimationIsRunning(KeyframeAnimationExtensions.AnimationHandle))
		{
			PerformTheEnding();
		}
	}

	// A frame the ticker fires inside Start belongs to the turn that started the run, so only the frame loop's own steps start a turn
	void StartATurn() => currentTurn++;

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
			// The app's own animation that stopped the run keeps writing after the run's Task ended, as the contract allows
			var didAnythingActAfterItEnded = run.ActCountWhenItEnded != actCount || run.WasTheAppsOwnAnimationRunningWhenItEnded;

			outcome.Runs.Add(new RunFacts(run.Label, run.Task.Status, run.Task.Exception?.InnerException, run.WasCancelledBeforeItEnded, run.ThrownInsideItsWriteBeforeItEnded,
				run.PropertiesBeingSetWithQueuedWritesWhenItEnded, run.ValuesWhenItEnded, ReferenceEquals(run, lastRunToEnd), didAnythingActAfterItEnded));
		}

		outcome.Snapshots.Add(TakeSnapshot(EndMoments.AtTheEnd));
		outcome.ActualEndValue = (double)view.GetValue(property);

		if (scenario.LaterStep is LaterStep.StyleAssignedRightAfterTheEnd)
		{
			ApplyTheLaterStep(view, property, scenario.LaterStep);
			loop.RunPostedWork(StartATurn);
			outcome.Snapshots.Add(TakeSnapshot(EndMoments.AfterAStyleRightAfterTheEnd));
			outcome.ActualValueAfterTheLaterStep = (double)view.GetValue(property);
		}

		ApplyTheLaterChange(view, source, property, scenario);
		loop.RunPostedWork(StartATurn);
		outcome.Snapshots.Add(TakeSnapshot(EndMoments.AfterALaterChangeOfTheStartingValueSource));
		outcome.ActualValueAfterTheLaterChange = (double)view.GetValue(property);

		if (scenario.LaterStep is LaterStep.StyleAssigned or LaterStep.ValueCleared)
		{
			ApplyTheLaterStep(view, property, scenario.LaterStep);
			loop.RunPostedWork(StartATurn);
			outcome.Snapshots.Add(TakeSnapshot(EndMoments.Of(scenario.LaterStep)));
			outcome.ActualValueAfterTheLaterStep = (double)view.GetValue(property);
		}

		view.SetValue(property, MatrixValues.GetLaterLocalValue(property));
		loop.RunPostedWork(StartATurn);
		outcome.Snapshots.Add(TakeSnapshot(EndMoments.AfterALaterLocalValue));

		if (otherAnimatedProperties.Count > 0)
		{
			BindOneWayToALaterValue(view, otherAnimatedProperties);
			loop.RunPostedWork(StartATurn);
			outcome.Snapshots.Add(TakeSnapshot(EndMoments.AfterAOneWayBindingOnEveryOtherAnimatedProperty));
		}
	}

	ViewSnapshot TakeSnapshot(string moment)
	{
		var properties = animatedProperties.Select(animated => new PropertySnapshot(animated.PropertyName, (double)view.GetValue(animated), platformView.GetPlatformValue(animated), lastNotifiedValues[animated.PropertyName])).ToList();
		var isTwoWay = MatrixScenarios.HasATwoWayBinding(scenario);
		double? expectedSourceValue = GetExpectedTwoWaySourceValue((double)view.GetValue(property));

		return new ViewSnapshot(moment, properties, isTwoWay ? source?.Value : null, isTwoWay ? expectedSourceValue : null);
	}

	double GetExpectedTwoWaySourceValue(double viewValue) => scenario.IsP0Only ? Math.Round(viewValue) : viewValue;

	void ComputeTheExpectedOutcomes()
	{
		var chains = new List<(bool DidAnExternalWriteLand, bool WereAllEqual)>();
		var isInsideAChain = false;
		var didAnExternalWriteLand = false;
		var wereAllEqual = true;
		var areTheEqualWritesHandlerWrites = true;
		var wereTheEqualWritesInsideTheFirstChange = true;

		foreach (var write in replayLog)
		{
			switch (write.Kind)
			{
				case ReplayedWriteKind.ChainStarted:
					isInsideAChain = true;
					didAnExternalWriteLand = false;
					wereAllEqual = true;
					break;

				case ReplayedWriteKind.ChainEnded:
					chains.Add((didAnExternalWriteLand, wereAllEqual));
					isInsideAChain = false;
					break;

				// Only the limit L8 replay writes it
				case ReplayedWriteKind.FrameKeptUnderABinding:
					break;

				default:
					if (isInsideAChain)
					{
						didAnExternalWriteLand = true;
						wereAllEqual &= write.IsAnEqualWriteInsideAWrite;

						if (write.IsAnEqualWriteInsideAWrite)
						{
							outcome.ValueTheAmbiguousWriteWrote = write.Value;
							areTheEqualWritesHandlerWrites &= write.Kind is ReplayedWriteKind.LocalValue;
							wereTheEqualWritesInsideTheFirstChange &= write.IsItInsideTheChainsFirstChange;
						}
					}

					break;
			}
		}

		for (var i = 0; i < chains.Count; i++)
		{
			outcome.Chains.Add(new ChainFacts(i, chains[i].DidAnExternalWriteLand, chains[i].DidAnExternalWriteLand && chains[i].WereAllEqual));
		}

		outcome.AreTheEqualWritesInsideAWriteHandlerWrites = areTheEqualWritesHandlerWrites;
		outcome.WereTheEqualWritesInsideTheChainsFirstChange = wereTheEqualWritesInsideTheFirstChange;

		AddTheExpectedOutcomesOfAReplay(replayLog, doTheEqualWritesInsideAWriteCountAsTheAnimationsOwn: false, doesTheShadowKeepTheFrameUnderABinding: false);

		// Limit L2 holds per write: in a chain with other writes too, the equal writes made inside a write may count as the animation's own, as a replay without them shows
		var writesWithoutTheEqualWritesInsideAWrite = replayLog.Where(write => !write.IsAnEqualWriteInsideAWrite).ToList();

		if (writesWithoutTheEqualWritesInsideAWrite.Count != replayLog.Count)
		{
			AddTheExpectedOutcomesOfAReplay(writesWithoutTheEqualWritesInsideAWrite, doTheEqualWritesInsideAWriteCountAsTheAnimationsOwn: true, doesTheShadowKeepTheFrameUnderABinding: false);
		}

		// Limit L8: the shadow shows the frame that the binding kept under it, as .NET MAUI does on the view
		if (replayLog.Exists(write => write.Kind is ReplayedWriteKind.FrameKeptUnderABinding))
		{
			AddTheExpectedOutcomesOfAReplay(replayLog, doTheEqualWritesInsideAWriteCountAsTheAnimationsOwn: false, doesTheShadowKeepTheFrameUnderABinding: true);
		}

		// Limit L10: a binding whose ConvertBack does not give back the original value sets another value inside any write of it, .NET MAUI's own last write of it too
		if (scenario.IsP0Only && GetExpectedTwoWaySourceValue(MatrixValues.GetLocalStartValue(property)) != MatrixValues.GetLocalStartValue(property))
		{
			AddTheExpectedOutcomesOfAReplay(replayLog, doTheEqualWritesInsideAWriteCountAsTheAnimationsOwn: false, doesTheShadowKeepTheFrameUnderABinding: false, doesTheShadowWriteTheOriginalValueAfterAFrame: true);
		}
	}

	void AddTheExpectedOutcomesOfAReplay(IReadOnlyList<ReplayedWrite> writes, bool doTheEqualWritesInsideAWriteCountAsTheAnimationsOwn, bool doesTheShadowKeepTheFrameUnderABinding, bool doesTheShadowWriteTheOriginalValueAfterAFrame = false)
	{
		var nameSuffix = (doTheEqualWritesInsideAWriteCountAsTheAnimationsOwn ? " (limit L2: the equal writes inside a write count as the animation's own)" : string.Empty)
			+ (doesTheShadowKeepTheFrameUnderABinding ? " (limit L8: the frame stays under the binding)" : string.Empty)
			+ (doesTheShadowWriteTheOriginalValueAfterAFrame ? " (limit L10: the binding gives the original value back as another value)" : string.Empty);

		foreach (var chainOutcomes in EnumerateChainOutcomes(outcome.Chains.Count))
		{
			if (doesTheShadowWriteTheOriginalValueAfterAFrame && !chainOutcomes.All(chainOutcome => chainOutcome is ChainOutcome.OriginalValueAsAHandlerValue))
			{
				continue;
			}

			var moments = Replay(writes, chainOutcomes, doesTheShadowKeepTheFrameUnderABinding, doesTheShadowWriteTheOriginalValueAfterAFrame);
			var valueAfterTheLaterChange = moments.First(moment => moment.Moment == EndMoments.AfterALaterChangeOfTheStartingValueSource).ViewValue;
			var valueAfterTheLaterStep = scenario.LaterStep is LaterStep.None ? double.NaN : moments.First(moment => moment.Moment == EndMoments.Of(scenario.LaterStep)).ViewValue;
			outcome.ExpectedOutcomes.Add(new ExpectedOutcome(string.Join("+", chainOutcomes) + nameSuffix, chainOutcomes, moments[0].ViewValue, valueAfterTheLaterChange, valueAfterTheLaterStep, moments,
				doTheEqualWritesInsideAWriteCountAsTheAnimationsOwn, doesTheShadowKeepTheFrameUnderABinding, doesTheShadowWriteTheOriginalValueAfterAFrame));
		}
	}

	// The shadow shows what the view would show had the runs never written, plus the end write each chain outcome stands for
	List<ShadowMoment> Replay(IReadOnlyList<ReplayedWrite> writes, IReadOnlyList<ChainOutcome> chainOutcomes, bool doesTheShadowKeepTheFrameUnderABinding, bool doesTheShadowWriteTheOriginalValueAfterAFrame)
	{
		var shadow = new Label();
		var shadowSource = ApplyStartingValueSource(shadow, property, scenario);
		var shadowsLastNotifiedValue = (double)shadow.GetValue(property);
		shadow.PropertyChanged += (_, e) => shadowsLastNotifiedValue = e.PropertyName == property.PropertyName ? (double)shadow.GetValue(property) : shadowsLastNotifiedValue;
		var isTwoWay = MatrixScenarios.HasATwoWayBinding(scenario);
		var chainIndex = 0;
		var chainOriginalValue = double.NaN;

		foreach (var write in writes)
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

				case ReplayedWriteKind.TwoWayBindingSet:
					shadowSource = Bind(shadow, property, new MatrixBindingSource { Value = write.Value }, BindingMode.TwoWay);
					break;

				case ReplayedWriteKind.OneWayToSourceBindingSet:
					Bind(shadow, property, new MatrixBindingSource(), BindingMode.OneWayToSource);
					break;

				case ReplayedWriteKind.StyleWithABindingSetterAssigned:
					shadow.Style = CreateStyleWithABindingSetter(property, write.Value);
					break;

				case ReplayedWriteKind.FrameKeptUnderABinding:
					if (doesTheShadowKeepTheFrameUnderABinding)
					{
						shadow.SetValueFromRenderer(property, write.Value);
					}

					break;

				case ReplayedWriteKind.VisualState:
					VisualStateManager.GoToState(shadow, write.StateName);
					break;

				case ReplayedWriteKind.TriggerSwitched:
					shadow.StyleId = write.StateName;
					break;

				case ReplayedWriteKind.ClearedValue:
					shadow.ClearValue(property);
					break;

				case ReplayedWriteKind.StyleAssigned:
					shadow.Style = CreateStyle(property, write.Value);
					break;

				case ReplayedWriteKind.BindingContextItemThatRaisesNoPropertyChanged:
					shadowSource = new MatrixBindingSource { Value = write.Value, ShouldRaisePropertyChanged = false };
					shadow.BindingContext = shadowSource;
					break;

				case ReplayedWriteKind.BindingContextCleared:
					shadowSource = null;
					shadow.BindingContext = null;
					break;

				case ReplayedWriteKind.BindingRemoved:
					shadowSource = null;
					shadow.RemoveBinding(property);
					break;

				case ReplayedWriteKind.ChainStarted:
					chainOriginalValue = (double)shadow.GetValue(property);
					break;

				case ReplayedWriteKind.ChainEnded:
					switch (chainOutcomes[chainIndex++])
					{
						case ChainOutcome.OriginalValueAsAHandlerValue:
							// The run writes its frames before its end write, so the binding writes inside that end write as it does inside a change
							if (doesTheShadowWriteTheOriginalValueAfterAFrame)
							{
								shadow.SetValueFromRenderer(property, MatrixValues.GetExternalWritesValue(property, chainOriginalValue));
							}

							shadow.SetValueFromRenderer(property, chainOriginalValue);
							break;

						case ChainOutcome.OriginalValueAsALocalValue:
							shadow.SetValue(property, chainOriginalValue);
							break;
					}

					break;
			}
		}

		List<ShadowMoment> moments = [CreateShadowMoment(EndMoments.AtTheEnd)];

		if (scenario.LaterStep is LaterStep.StyleAssignedRightAfterTheEnd)
		{
			ApplyTheLaterStep(shadow, property, scenario.LaterStep);
			moments.Add(CreateShadowMoment(EndMoments.AfterAStyleRightAfterTheEnd));
		}

		ApplyTheLaterChange(shadow, shadowSource, property, scenario);
		moments.Add(CreateShadowMoment(EndMoments.AfterALaterChangeOfTheStartingValueSource));

		if (scenario.LaterStep is LaterStep.StyleAssigned or LaterStep.ValueCleared)
		{
			ApplyTheLaterStep(shadow, property, scenario.LaterStep);
			moments.Add(CreateShadowMoment(EndMoments.Of(scenario.LaterStep)));
		}
		shadow.SetValue(property, MatrixValues.GetLaterLocalValue(property));
		moments.Add(CreateShadowMoment(EndMoments.AfterALaterLocalValue));

		// The shadow takes every step the view takes after the end, so a desync that .NET MAUI makes without the runs is excused at each of them
		BindOneWayToALaterValue(shadow, otherAnimatedProperties);
		moments.Add(CreateShadowMoment(EndMoments.AfterAOneWayBindingOnEveryOtherAnimatedProperty));

		return moments;

		ShadowMoment CreateShadowMoment(string moment) => new(moment, (double)shadow.GetValue(property), shadowsLastNotifiedValue, isTwoWay ? shadowSource?.Value : null);
	}

	sealed class MatrixRun(string label, MatrixAnimation animation, CancellationTokenSource cancellation, int fireCountAtStart)
	{
		readonly IReadOnlyList<BindableProperty> animatedProperties = MatrixAnimations.GetAnimatedProperties(animation);
		readonly Dictionary<string, int> turnsOfTheEndWrites = new(StringComparer.Ordinal);

		public string Label { get; } = label;

		public MatrixAnimation Animation { get; } = animation;

		public CancellationTokenSource Cancellation { get; } = cancellation;

		public int FireCountAtStart { get; } = fireCountAtStart;

		public Task Task { get; set; } = Task.CompletedTask;

		public bool HasStartReturned { get; set; }

		public MatrixRun? RunWhoseStartWasRunning { get; set; }

		public int FramesBeforeItEnded { get; set; }

		public bool HasEnded => HasStartReturned && Task.IsCompleted;

		public bool WasCancelledBeforeItEnded { get; set; }

		public Exception? ThrownInsideItsWriteBeforeItEnded { get; set; }

		public IReadOnlyList<string> PropertiesBeingSetWithQueuedWritesWhenItEnded { get; set; } = [];

		public IReadOnlyDictionary<string, double> ValuesWhenItEnded { get; set; } = new Dictionary<string, double>();

		public int ActCountWhenItEnded { get; set; }

		public bool WasTheAppsOwnAnimationRunningWhenItEnded { get; set; }

		public int EndOrder { get; set; }

		public bool HasStoppedAnimating { get; private set; }

		public bool Animates(BindableProperty animatedProperty) => animatedProperties.Contains(animatedProperty);

		public void RecordThatItStoppedAnimating() => HasStoppedAnimating = true;

		public bool HasAnEndWrite(BindableProperty animatedProperty) => turnsOfTheEndWrites.ContainsKey(animatedProperty.PropertyName);

		public bool IsTheTurnOfItsEndWrite(BindableProperty animatedProperty, int turn) => turnsOfTheEndWrites.TryGetValue(animatedProperty.PropertyName, out var turnOfTheEndWrite) && turnOfTheEndWrite == turn;

		public void RecordTheTurnOfItsEndWrite(BindableProperty animatedProperty, int turn) => turnsOfTheEndWrites[animatedProperty.PropertyName] = turn;
	}
}