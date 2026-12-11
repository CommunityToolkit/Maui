using System.Text;
using CommunityToolkit.Maui.Animations;

namespace CommunityToolkit.Maui.UnitTests.Animations;

enum MatrixAnimation
{
	Fade,
	Scale,
	Rotate,
	FlipHorizontal,
	FlipVertical,
	Tada,
	Heartbeat,
	RubberBand,
	Swing,
	Bounce,
	Shake,
	Wobble,
}

enum AnimatedPropertyKind
{
	FadeScaleOrRotate,
	Keyframe,
	Translation,
}

enum StartingValueSource
{
	DefaultValue,
	LocalValue,
	OneWayBinding,
	TwoWayBindingWhoseSourceRaisesOnEverySet,
	TwoWayBindingWhoseSourceIgnoresEqualValues,
	TwoWayBindingOnAViewWithoutALocalValue,
	TwoWayBindingThatRoundsBack,
	StyleSetter,
	VisualStateSetterOverALocalValue,
	OneWayBindingThroughBindingContext,
	DynamicResource,
	TwoWayBindingWithoutABindingContext,
	TwoWayBindingWhoseSourceConvertsUnits,
	TwoWayBindingWhoseSourcePostsPropertyChanged,
	TwoWayBindingThroughBindingContext,
	TwoWayBindingThatRoundsBackWithALocalValueSetAfterIt,
	TwoWayBindingThatRoundsBackWhoseSourcePostsPropertyChanged,
}

enum OtherWrite
{
	None,
	AppWritesALocalValue,
	BindingSourceChanges,
	HandlerWritesTheValueItWasTold,
	VisualStateEntered,
	AppStartsItsOwnMauiAnimation,
	HandlerRejectsFramesWithThePreviousValue,
	HandlerClampsFrames,
	AppClearsTheValue,
	StyleChanges,
	VisualStateLeft,
	AppWritesTheCurrentValue,
	AppWritesTheOtherAnimatedProperty,
	HandlerThrows,
	AppSetsATwoWayBinding,
	BindingContextGivenToATwoWayBinding,
	HandlerRoundsFramesToAGrid,
	AppSetsATwoWayBindingToTheCurrentValue,
	BindingContextWithTheCurrentValueGivenToATwoWayBinding,
	AppSetsAOneWayToSourceBinding,
	StyleWithABindingSetterAssigned,
	VisualStateWithABindingSetterEnteredThenLeft,
	DataTriggerWithABindingSetterEnteredThenLeft,
	HandlerWritesTheValueItWasToldOneRoundingStepOff,
	HandlerMirrorsToPixelsAndWritesBackARoundTripThatDiffers,
	HandlerSetsAFrameFartherThenTheNextWithinRoundOff,
	BindingSourceRaisesPropertyChangedAgain,
	BindingSourceRaisesPropertyChangedForEveryProperty,
	BindingContextSwitchedToAnItemThatRaisesNoPropertyChanged,
	BindingContextSetToNull,
	AppRemovesTheBindingAndWritesALocalValue,
	HandlerRoundsTheTranslationInsideTheRotationsPropertyChanged,
}

enum WriteMoment
{
	None,
	RightAfterAnimateReturns,
	BetweenFrames,
	InsideAFramesPropertyChanged,
	JustBeforeTheEndingAction,
	JustAfterTheEndingAction,
	InsideTheRestoresPropertyChanged,
	OnEveryFrame,
	WhenTheFirstWriteLands,
	JustBeforeTheFinalWrite,
	InsideTheFirstChangesPropertyChanged,
	InsideTheNextChangesPropertyChanged,
	InsideAFramesPropertyChangedTwoFramesLater,
	InsideTheFirstLaterFrameThatShowsTheValueItReveals,
}

enum RunEnding
{
	NaturalEnd,
	TokenCancelledBetweenFrames,
	TokenCancelledInsideAFramesPropertyChanged,
	TokenCancelledAndNewRunStartedInsideAFramesPropertyChanged,
	NestedRunStartedInsideAFramesPropertyChanged,
	ReplacingRunStartedBetweenFrames,
	CancelAnimationsBetweenFrames,
	HandlerThrowsOnAFrame,
	HandlerThrowsOnTheFinalWrite,
	TokenCancelledRightAfterAnimateReturns,
	TokenCancelledBeforeAnimate,
	CancelAnimationsThenTokenCancelledBetweenFrames,
	ReplacingRunStartedThenTokenCancelledBetweenFrames,
	AnimationBehaviorOfAnotherAnimationTriggeredBetweenFrames,
	TokenCancelledInsideTheEndWriteOfANaturalEnd,
	TokenCancelledInTheTurnOfANaturalEnd,
}

enum RestoreHandlerAction
{
	None,
	StartsARun,
	StartsARunAndCancelsIt,
}

enum ChainFollowUp
{
	None,
	AppWritesDuringTheRunStartedInTheRestoreThenAThirdRunReplacesIt,
	NestedRunCancelledInsideItsThirdPropertyChanged,
	SecondRunAfterRest,
	RunStartedInTheRestoreCancelledAfterItsFirstFrame,
}

enum AtRestAction
{
	None,
	BindingSourceRefreshesAnEqualValue,
	BindingSourceRaisesRefreshAll,
	BindingContextResetToAnEqualItem,
	AppWritesALocalValue,
}

enum RunStart
{
	FromAppCode,
	InsideABindingSourceChangesPropertyChanged,
	InsideALocalWritesPropertyChanged,
	ByAnimationBehavior,
}

enum SystemAnimations
{
	On,
	OffBeforeTheRun,
	SwitchedOffDuringTheRun,
}

enum HandlerSubscription
{
	BeforeTheRun,
	AfterAnimateReturns,
}

// A step after the end that removes the handler's entry: a Style ranks below a binding's value, ClearValue removes only a local value (AnimationWriteContract.md L8).
// A TwoWay binding's later source change writes at the handler's specificity too, so only a Style right after the end shows what lies under the run's end value
enum LaterStep
{
	None,
	StyleAssigned,
	ValueCleared,
	StyleAssignedRightAfterTheEnd,
}

enum TickerTiming
{
	TickerRestartsInsideStart,
	TickerFiresOnTheNextFrame,
}

// Ease(1) below 1 leaves a keyframe run's last frame a step short of its end, which .NET MAUI's finished step would play (AnimationWriteContract.md M10)
enum MatrixEasing
{
	Linear,
	SinIn,
	EndsJustBelowOne,
	Null,
}

// .NET MAUI clamps Opacity to 0..1, so a fade whose frames leave that range shows another value than it writes (AnimationWriteContract.md M11).
// SpringOut overshoots its target by about a tenth, so only a few frames leave the range and the others still raise PropertyChanged for the handlers and bindings to act in
enum FadeOvershoot
{
	None,
	SpringOutPastZero,
	SpringOutPastOne,
}

sealed record MatrixScenario(MatrixAnimation Animation, StartingValueSource Start, OtherWrite Write, WriteMoment Moment, RunEnding Ending, TickerTiming Timing)
{
	public required string Family { get; init; }

	// A short, stable argument for the theory row, so the row's name is the readable scenario and not the argument
	public string Key { get; init; } = string.Empty;

	public MatrixAnimation SecondAnimation { get; init; } = Animation;

	public OtherWrite SecondWrite { get; init; }

	public WriteMoment SecondMoment { get; init; }

	public RestoreHandlerAction ActionInTheRestore { get; init; }

	// The run the restore's PropertyChanged starts, when it is not the second animation: a Fade, Scale or Rotate run started inside the start of the keyframe animation that replaces the first run
	public MatrixAnimation? AnimationStartedInTheRestore { get; init; }

	public ChainFollowUp FollowUp { get; init; }

	public AtRestAction AtRest { get; init; }

	public RunStart RunStart { get; init; }

	public SystemAnimations SystemAnimations { get; init; }

	public HandlerSubscription HandlerSubscription { get; init; }

	public LaterStep LaterStep { get; init; }

	public MatrixEasing Easing { get; init; }

	public FadeOvershoot FadeOvershoot { get; init; }

	// A run of 0 ms, or a Fade, Scale or Rotate run whose halves last 0 ms, gets a progress of 0 / 0 from .NET MAUI in a frame that sees no time pass (AnimationWriteContract.md P0-e)
	public uint Length { get; init; } = MatrixAnimations.Length;

	// Android's ticker fires its first frame inside Start, right after .NET MAUI's AnimationManager read the clock
	public bool DoesTheFrameInsideStartSeeNoTimePass { get; init; }

	public string Name => Describe(includeAnimation: true);

	// The rows of one group differ only in their animation, so P2-same-rule compares their outcomes
	public string GroupName => Describe(includeAnimation: false);

	public bool IsP0Only => Start is StartingValueSource.TwoWayBindingThatRoundsBack or StartingValueSource.TwoWayBindingThatRoundsBackWithALocalValueSetAfterIt
		or StartingValueSource.TwoWayBindingThatRoundsBackWhoseSourcePostsPropertyChanged;

	// Every other write of these rows is a nested write inside one of the run's frames, or writes again between frames the value the view shows,
	// so a translation's frames keep adding their offsets to the original value (AnimationWriteContract.md, Translation frames)
	public bool IsJudgedByTheTranslationFrameRule => MatrixAnimations.GetKind(Animation) is AnimatedPropertyKind.Translation && SecondWrite is OtherWrite.None && Family is "A" or "G" or "I" or "M" or "P" or "Q"
		&& Write is OtherWrite.None or OtherWrite.HandlerWritesTheValueItWasTold or OtherWrite.HandlerClampsFrames or OtherWrite.HandlerRejectsFramesWithThePreviousValue or OtherWrite.HandlerRoundsFramesToAGrid
			or OtherWrite.HandlerRoundsTheTranslationInsideTheRotationsPropertyChanged or OtherWrite.HandlerWritesTheValueItWasToldOneRoundingStepOff or OtherWrite.HandlerMirrorsToPixelsAndWritesBackARoundTripThatDiffers or OtherWrite.HandlerSetsAFrameFartherThenTheNextWithinRoundOff
			or OtherWrite.BindingSourceRaisesPropertyChangedAgain or OtherWrite.BindingSourceRaisesPropertyChangedForEveryProperty;

	static string DescribeStart(StartingValueSource start) => start switch
	{
		StartingValueSource.DefaultValue => "default value",
		StartingValueSource.LocalValue => "local value",
		StartingValueSource.OneWayBinding => "OneWay binding",
		StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet => "TwoWay binding (source raises on every set)",
		StartingValueSource.TwoWayBindingWhoseSourceIgnoresEqualValues => "TwoWay binding (source ignores equal values)",
		StartingValueSource.TwoWayBindingOnAViewWithoutALocalValue => "TwoWay binding on a view without a local value",
		StartingValueSource.TwoWayBindingThatRoundsBack => "TwoWay binding whose ConvertBack rounds",
		StartingValueSource.TwoWayBindingThatRoundsBackWithALocalValueSetAfterIt => "TwoWay binding whose ConvertBack rounds, with a local value set after it",
		StartingValueSource.StyleSetter => "Style setter",
		StartingValueSource.VisualStateSetterOverALocalValue => "VisualState setter over a local value",
		StartingValueSource.OneWayBindingThroughBindingContext => "OneWay binding through BindingContext",
		StartingValueSource.DynamicResource => "DynamicResource",
		StartingValueSource.TwoWayBindingWithoutABindingContext => "TwoWay binding declared without a BindingContext",
		StartingValueSource.TwoWayBindingWhoseSourceConvertsUnits => "TwoWay binding whose source converts units",
		StartingValueSource.TwoWayBindingWhoseSourcePostsPropertyChanged => "TwoWay binding whose source posts its PropertyChanged",
		StartingValueSource.TwoWayBindingThatRoundsBackWhoseSourcePostsPropertyChanged => "TwoWay binding whose ConvertBack rounds and whose source posts its PropertyChanged",
		StartingValueSource.TwoWayBindingThroughBindingContext => "TwoWay binding through BindingContext",
		_ => throw new ArgumentOutOfRangeException(nameof(start), start, null)
	};

	static string DescribeRunStart(RunStart runStart) => runStart switch
	{
		RunStart.InsideABindingSourceChangesPropertyChanged => "inside the PropertyChanged of a binding source change",
		RunStart.InsideALocalWritesPropertyChanged => "inside the PropertyChanged of the app's local write",
		RunStart.ByAnimationBehavior => "by AnimationBehavior",
		_ => throw new ArgumentOutOfRangeException(nameof(runStart), runStart, null)
	};

	static string DescribeWrite(OtherWrite write, WriteMoment moment, RunEnding ending, bool isSecondWrite)
	{
		var what = write switch
		{
			OtherWrite.None => "no external write",
			OtherWrite.AppWritesALocalValue => isSecondWrite ? "app writes another local value" : "app writes a local value",
			OtherWrite.BindingSourceChanges => isSecondWrite ? "binding source changes again" : "binding source changes",
			OtherWrite.HandlerWritesTheValueItWasTold => "handler writes the value it was told",
			OtherWrite.VisualStateEntered => "a VisualState with a setter is entered",
			OtherWrite.AppStartsItsOwnMauiAnimation => "app starts its own .NET MAUI animation",
			OtherWrite.HandlerRejectsFramesWithThePreviousValue => "handler rejects frames by writing the previous value back",
			OtherWrite.HandlerClampsFrames => "handler clamps frames",
			OtherWrite.AppClearsTheValue => "app clears the value",
			OtherWrite.StyleChanges => "app assigns a Style with a setter",
			OtherWrite.VisualStateLeft => "the VisualState is left",
			OtherWrite.AppWritesTheCurrentValue => "app writes the value the view shows",
			OtherWrite.AppWritesTheOtherAnimatedProperty => "app writes the other animated property",
			OtherWrite.HandlerThrows => "handler throws",
			OtherWrite.AppSetsATwoWayBinding => "app sets a TwoWay binding",
			OtherWrite.BindingContextGivenToATwoWayBinding => "the TwoWay binding is given its BindingContext",
			OtherWrite.HandlerRoundsFramesToAGrid => "handler rounds frames to a grid",
			OtherWrite.AppSetsATwoWayBindingToTheCurrentValue => "app sets a TwoWay binding whose source holds the value the view shows",
			OtherWrite.BindingContextWithTheCurrentValueGivenToATwoWayBinding => "the TwoWay binding is given a BindingContext that holds the value the view shows",
			OtherWrite.AppSetsAOneWayToSourceBinding => "app sets a OneWayToSource binding",
			OtherWrite.StyleWithABindingSetterAssigned => "app assigns a Style whose setter is a binding",
			OtherWrite.VisualStateWithABindingSetterEnteredThenLeft => "a VisualState whose setter is a binding is entered, and left between frames 5 and 6,",
			OtherWrite.DataTriggerWithABindingSetterEnteredThenLeft => "a DataTrigger whose setter is a binding is entered, and left between frames 5 and 6,",
			OtherWrite.HandlerWritesTheValueItWasToldOneRoundingStepOff => "handler writes the value it was told one rounding step off",
			OtherWrite.HandlerMirrorsToPixelsAndWritesBackARoundTripThatDiffers => "handler mirrors the value to pixels and writes back a round trip that differs",
			OtherWrite.HandlerSetsAFrameFartherThenTheNextWithinRoundOff => "handler sets frame 3 to a farther value, then frame 4 one rounding step off,",
			OtherWrite.BindingSourceRaisesPropertyChangedAgain => "binding source raises PropertyChanged again without a change",
			OtherWrite.BindingSourceRaisesPropertyChangedForEveryProperty => "binding source raises PropertyChanged for every property",
			OtherWrite.BindingContextSwitchedToAnItemThatRaisesNoPropertyChanged => "BindingContext switched to an item that raises no PropertyChanged",
			OtherWrite.BindingContextSetToNull => "BindingContext set to null",
			OtherWrite.AppRemovesTheBindingAndWritesALocalValue => "app removes the binding and writes a local value",
			OtherWrite.HandlerRoundsTheTranslationInsideTheRotationsPropertyChanged => "handler rounds the translation to a grid inside the rotation's PropertyChanged",
			_ => throw new ArgumentOutOfRangeException(nameof(write), write, null)
		};

		var isEndingInsideAHandler = MatrixScenarios.IsEndingInsideAHandler(ending) || ending is RunEnding.HandlerThrowsOnTheFinalWrite;

		var when = moment switch
		{
			WriteMoment.None => string.Empty,
			WriteMoment.RightAfterAnimateReturns => " right after Animate returns",
			WriteMoment.BetweenFrames => isSecondWrite ? " between frames 2 and 3 of the replacing run" : " between frames 3 and 4",
			WriteMoment.InsideAFramesPropertyChanged => " inside frame 3's PropertyChanged",
			WriteMoment.JustBeforeTheEndingAction => isEndingInsideAHandler ? ", before the ending action, in the same handler" : ", just before the ending action, in the same turn",
			WriteMoment.JustAfterTheEndingAction => isEndingInsideAHandler ? ", after the ending action, in the same handler" : ", just after the ending action, in the same turn",
			WriteMoment.InsideTheRestoresPropertyChanged => " inside the restore's PropertyChanged",
			WriteMoment.OnEveryFrame => " on every frame",
			WriteMoment.WhenTheFirstWriteLands => " when that write lands",
			WriteMoment.JustBeforeTheFinalWrite => " just before the first run's final write",
			WriteMoment.InsideTheFirstChangesPropertyChanged => " inside the PropertyChanged of the run's first change",
			WriteMoment.InsideTheNextChangesPropertyChanged => " inside the PropertyChanged of the next change",
			WriteMoment.InsideAFramesPropertyChangedTwoFramesLater => " inside a frame's PropertyChanged two frames later",
			WriteMoment.InsideTheFirstLaterFrameThatShowsTheValueItReveals => " inside the PropertyChanged of the first later frame that shows exactly the value it reveals",
			_ => throw new ArgumentOutOfRangeException(nameof(moment), moment, null)
		};

		return what + when;
	}

	static string DescribeEnding(RunEnding ending, string secondAnimation) => ending switch
	{
		RunEnding.NaturalEnd => "natural end",
		RunEnding.TokenCancelledBetweenFrames => "token cancelled between frames 6 and 7",
		RunEnding.TokenCancelledInsideAFramesPropertyChanged => "token cancelled inside frame 6's PropertyChanged",
		RunEnding.TokenCancelledAndNewRunStartedInsideAFramesPropertyChanged => $"token cancelled and a new run{secondAnimation} started inside frame 6's PropertyChanged",
		RunEnding.NestedRunStartedInsideAFramesPropertyChanged => $"nested run{secondAnimation} started inside frame 6's PropertyChanged",
		RunEnding.ReplacingRunStartedBetweenFrames => $"replacing run{secondAnimation} started between frames 6 and 7",
		RunEnding.CancelAnimationsBetweenFrames => "CancelAnimations between frames 6 and 7",
		RunEnding.HandlerThrowsOnAFrame => "handler throws on frame 6",
		RunEnding.HandlerThrowsOnTheFinalWrite => "handler throws on the final write",
		RunEnding.TokenCancelledRightAfterAnimateReturns => "token cancelled right after Animate returns",
		RunEnding.TokenCancelledBeforeAnimate => "token cancelled before Animate",
		RunEnding.CancelAnimationsThenTokenCancelledBetweenFrames => "CancelAnimations, then the token cancelled in the same turn, between frames 6 and 7",
		RunEnding.ReplacingRunStartedThenTokenCancelledBetweenFrames => $"replacing run{secondAnimation} started, then the first run's token cancelled in the same turn, between frames 6 and 7",
		RunEnding.AnimationBehaviorOfAnotherAnimationTriggeredBetweenFrames => "an AnimationBehavior of another animation triggered between frames 6 and 7",
		RunEnding.TokenCancelledInsideTheEndWriteOfANaturalEnd => "natural end, its token cancelled inside the PropertyChanged of its end write",
		RunEnding.TokenCancelledInTheTurnOfANaturalEnd => "natural end, its token cancelled in that turn, before its Task ended",
		_ => throw new ArgumentOutOfRangeException(nameof(ending), ending, null)
	};

	static string DescribeAtRest(AtRestAction atRest) => atRest switch
	{
		AtRestAction.None => "nothing",
		AtRestAction.BindingSourceRefreshesAnEqualValue => "binding source sets its equal value again",
		AtRestAction.BindingSourceRaisesRefreshAll => "binding source raises PropertyChanged for every property",
		AtRestAction.BindingContextResetToAnEqualItem => "BindingContext reset to an item with an equal value",
		AtRestAction.AppWritesALocalValue => "app writes a local value",
		_ => throw new ArgumentOutOfRangeException(nameof(atRest), atRest, null)
	};

	string Describe(bool includeAnimation)
	{
		var name = new StringBuilder();

		if (includeAnimation)
		{
			name.Append(Animation).Append(" (").Append(MatrixAnimations.GetPrimaryProperty(Animation).PropertyName).Append(") | ");
		}
		else
		{
			name.Append(MatrixAnimations.GetKindClass(Animation)).Append(" | ");
		}

		name.Append(DescribeStart(Start));

		if (RunStart is not RunStart.FromAppCode)
		{
			name.Append(" | run starts ").Append(DescribeRunStart(RunStart));
		}

		if (SystemAnimations is not SystemAnimations.On)
		{
			name.Append(" | system animations ").Append(SystemAnimations is SystemAnimations.OffBeforeTheRun ? "off" : "switched off between frames 3 and 4");
		}

		if (HandlerSubscription is HandlerSubscription.AfterAnimateReturns)
		{
			name.Append(" | handler subscribed after Animate returns");
		}

		name.Append(" | ").Append(DescribeWrite(Write, Moment, Ending, isSecondWrite: false));

		if (SecondWrite is not OtherWrite.None)
		{
			name.Append(", then ").Append(DescribeWrite(SecondWrite, SecondMoment, Ending, isSecondWrite: true));
		}

		name.Append(" | ").Append(DescribeEnding(Ending, includeAnimation ? DescribeSecondAnimation() : DescribeSecondAnimationKind()));

		if (ActionInTheRestore is not RestoreHandlerAction.None)
		{
			name.Append(" | the restore's PropertyChanged ").Append(ActionInTheRestore is RestoreHandlerAction.StartsARun ? "starts a run" : "starts a run and cancels it").Append(includeAnimation ? DescribeTheAnimationStartedInTheRestore() : DescribeTheKindOfAnimationStartedInTheRestore());
		}

		switch (FollowUp)
		{
			case ChainFollowUp.AppWritesDuringTheRunStartedInTheRestoreThenAThirdRunReplacesIt:
				name.Append(" | the app writes during that run, then a third run replaces it");
				break;
			case ChainFollowUp.NestedRunCancelledInsideItsThirdPropertyChanged:
				name.Append(" | the ").Append(MatrixScenarios.GetTheEndingWithoutItsSameTurnTokenCancellation(Ending) is RunEnding.ReplacingRunStartedBetweenFrames ? "replacing" : "nested").Append(" run's token is cancelled inside its third PropertyChanged");
				break;
			case ChainFollowUp.SecondRunAfterRest:
				name.Append(" | at rest: ").Append(DescribeAtRest(AtRest)).Append(" | a second run").Append(includeAnimation ? DescribeSecondAnimation() : DescribeSecondAnimationKind()).Append(" completes");
				break;
			case ChainFollowUp.RunStartedInTheRestoreCancelledAfterItsFirstFrame:
				name.Append(" | that run's token is cancelled after its first frame");
				break;
		}

		if (LaterStep is not LaterStep.None)
		{
			name.Append(" | after the end: ").Append(LaterStep switch
			{
				LaterStep.StyleAssigned => "a later Style",
				LaterStep.StyleAssignedRightAfterTheEnd => "a Style right after the end",
				_ => "a later ClearValue"
			});
		}

		if (Easing is not MatrixEasing.Linear)
		{
			name.Append(" | easing ").Append(Easing switch
			{
				MatrixEasing.SinIn => "SinIn",
				MatrixEasing.EndsJustBelowOne => "whose Ease(1) is just below 1",
				_ => "null"
			});
		}

		if (FadeOvershoot is not FadeOvershoot.None)
		{
			name.Append(" | fade ").Append(FadeOvershoot is FadeOvershoot.SpringOutPastZero ? "to 0.05 with SpringOut" : "to 1 with SpringOut");
		}

		if (Length != MatrixAnimations.Length)
		{
			name.Append(" | Length ").Append(Length);
		}

		name.Append(" | ").Append(DoesTheFrameInsideStartSeeNoTimePass ? "Android's ticker, whose frame inside Start sees no time pass"
			: Timing is TickerTiming.TickerRestartsInsideStart ? "ticker restarts inside Start" : "device frame timing");

		return name.ToString();
	}

	string DescribeSecondAnimation() => SecondAnimation == Animation ? string.Empty : $" by {SecondAnimation}";

	string DescribeTheAnimationStartedInTheRestore() => AnimationStartedInTheRestore is MatrixAnimation animationStartedInTheRestore ? $" by {animationStartedInTheRestore}" : DescribeSecondAnimation();

	string DescribeTheKindOfAnimationStartedInTheRestore() => AnimationStartedInTheRestore is null ? DescribeSecondAnimationKind() : " by a Fade, Scale or Rotate run of the property";

	string DescribeSecondAnimationKind() => SecondAnimation == Animation
		? string.Empty
		: MatrixAnimations.GetAnimationsSharingThePrimaryProperty(Animation).Contains(SecondAnimation) ? " by another animation of the property" : " by an animation that shares another animated property";
}

static class MatrixAnimations
{
	public const uint Length = 200;

	// Created on first use, not while the theory rows are discovered
	static readonly Lazy<double> rotationOfARotateRun = new(() => ((RotateAnimation)Create(MatrixAnimation.Rotate)).Rotation);

	public static IReadOnlyList<MatrixAnimation> All { get; } = Enum.GetValues<MatrixAnimation>();

	public static double RotationOfARotateRun => rotationOfARotateRun.Value;

	public static BaseAnimation Create(MatrixAnimation animation, MatrixEasing easing, FadeOvershoot fadeOvershoot)
	{
		var created = Create(animation);

		// XAML's {x:Null}, or a binding to a view model's Easing that is still null, sets it to null
		created.SetValue(BaseAnimation.EasingProperty, easing switch
		{
			MatrixEasing.SinIn => Easing.SinIn,
			MatrixEasing.EndsJustBelowOne => new Easing(progress => progress * (1 - 1e-9)),
			MatrixEasing.Null => null,
			_ => created.Easing
		});

		if (created is FadeAnimation fade && fadeOvershoot is not FadeOvershoot.None)
		{
			fade.Opacity = fadeOvershoot is FadeOvershoot.SpringOutPastZero ? 0.05 : 1;
			fade.Easing = Easing.SpringOut;
		}

		return created;
	}

	public static BaseAnimation Create(MatrixAnimation animation)
	{
		BaseAnimation created = animation switch
		{
			MatrixAnimation.Fade => new FadeAnimation(),
			MatrixAnimation.Scale => new ScaleAnimation(),
			MatrixAnimation.Rotate => new RotateAnimation(),
			MatrixAnimation.FlipHorizontal => new FlipHorizontalAnimation(),
			MatrixAnimation.FlipVertical => new FlipVerticalAnimation(),
			MatrixAnimation.Tada => new TadaAnimation(),
			MatrixAnimation.Heartbeat => new HeartbeatAnimation(),
			MatrixAnimation.RubberBand => new RubberBandAnimation(),
			MatrixAnimation.Swing => new SwingAnimation(),
			MatrixAnimation.Bounce => new BounceAnimation(),
			MatrixAnimation.Shake => new ShakeAnimation(),
			MatrixAnimation.Wobble => new WobbleAnimation(),
			_ => throw new ArgumentOutOfRangeException(nameof(animation), animation, null)
		};
		created.Length = Length;

		return created;
	}

	public static BindableProperty GetPrimaryProperty(MatrixAnimation animation) => GetAnimatedProperties(animation)[0];

	public static IReadOnlyList<BindableProperty> GetAnimatedProperties(MatrixAnimation animation) => animation switch
	{
		MatrixAnimation.Fade => [VisualElement.OpacityProperty],
		MatrixAnimation.Scale => [VisualElement.ScaleProperty],
		MatrixAnimation.Rotate => [VisualElement.RotationProperty],
		MatrixAnimation.FlipHorizontal => [VisualElement.RotationYProperty],
		MatrixAnimation.FlipVertical => [VisualElement.RotationXProperty],
		MatrixAnimation.Tada => [VisualElement.ScaleProperty, VisualElement.RotationProperty],
		MatrixAnimation.Heartbeat => [VisualElement.ScaleProperty],
		MatrixAnimation.RubberBand => [VisualElement.ScaleXProperty, VisualElement.ScaleYProperty],
		MatrixAnimation.Swing => [VisualElement.RotationProperty, VisualElement.AnchorYProperty],
		MatrixAnimation.Bounce => [VisualElement.TranslationYProperty],
		MatrixAnimation.Shake => [VisualElement.TranslationXProperty],
		MatrixAnimation.Wobble => [VisualElement.TranslationXProperty, VisualElement.RotationProperty],
		_ => throw new ArgumentOutOfRangeException(nameof(animation), animation, null)
	};

	public static AnimatedPropertyKind GetKind(MatrixAnimation animation) => animation switch
	{
		MatrixAnimation.Fade or MatrixAnimation.Scale or MatrixAnimation.Rotate or MatrixAnimation.FlipHorizontal or MatrixAnimation.FlipVertical => AnimatedPropertyKind.FadeScaleOrRotate,
		MatrixAnimation.Bounce or MatrixAnimation.Shake or MatrixAnimation.Wobble => AnimatedPropertyKind.Translation,
		_ => AnimatedPropertyKind.Keyframe
	};

	// P2-same-rule: Fade, Scale and Rotate runs and keyframe runs write their own value, translations compose with the absolute values of external writes
	public static string GetKindClass(MatrixAnimation animation) => GetKind(animation) is AnimatedPropertyKind.Translation ? "translation" : "Fade, Scale, Rotate or keyframe";

	// Every other animation that animates the same primary property, for runs that replace or nest inside each other
	public static IReadOnlyList<MatrixAnimation> GetAnimationsSharingThePrimaryProperty(MatrixAnimation animation) => animation switch
	{
		MatrixAnimation.Scale => [MatrixAnimation.Tada, MatrixAnimation.Heartbeat],
		MatrixAnimation.Tada => [MatrixAnimation.Scale, MatrixAnimation.Heartbeat],
		MatrixAnimation.Heartbeat => [MatrixAnimation.Scale, MatrixAnimation.Tada],
		MatrixAnimation.Rotate => [MatrixAnimation.Swing],
		MatrixAnimation.Swing => [MatrixAnimation.Rotate],
		MatrixAnimation.Shake => [MatrixAnimation.Wobble],
		MatrixAnimation.Wobble => [MatrixAnimation.Shake],
		_ => []
	};

	// Runs of these animations overlap on a property that only one of the two animates first, so both chains of that property run under different handles at once
	public static IReadOnlyList<MatrixAnimation> GetAnimationsSharingAnotherAnimatedProperty(MatrixAnimation animation) => animation switch
	{
		MatrixAnimation.Tada => [MatrixAnimation.Rotate, MatrixAnimation.Swing, MatrixAnimation.Wobble],
		MatrixAnimation.Wobble => [MatrixAnimation.Rotate, MatrixAnimation.Swing, MatrixAnimation.Tada],
		MatrixAnimation.Rotate => [MatrixAnimation.Tada, MatrixAnimation.Wobble],
		MatrixAnimation.Swing => [MatrixAnimation.Tada, MatrixAnimation.Wobble],
		_ => []
	};

	public static bool HasAnotherAnimatedProperty(MatrixAnimation animation) => GetAnimatedProperties(animation).Count > 1;
}

static class MatrixScenarios
{
	static readonly StartingValueSource[] mainStarts =
	[
		StartingValueSource.DefaultValue,
		StartingValueSource.LocalValue,
		StartingValueSource.OneWayBinding,
		StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet,
		StartingValueSource.TwoWayBindingWhoseSourceIgnoresEqualValues,
		StartingValueSource.TwoWayBindingOnAViewWithoutALocalValue,
		StartingValueSource.StyleSetter,
		StartingValueSource.VisualStateSetterOverALocalValue,
		StartingValueSource.DynamicResource,
	];

	static readonly TickerTiming[] timings = Enum.GetValues<TickerTiming>();

	public static IReadOnlyList<MatrixScenario> All { get; } = Generate();

	public static IReadOnlyDictionary<string, MatrixScenario> ByKey { get; } = All.ToDictionary(scenario => scenario.Key, StringComparer.Ordinal);

	public static int DistinctNameCount { get; } = All.Select(scenario => scenario.Name).Distinct(StringComparer.Ordinal).Count();

	public static IReadOnlyDictionary<string, IReadOnlyList<MatrixScenario>> ByGroup { get; } = All.GroupBy(scenario => scenario.GroupName, StringComparer.Ordinal).ToDictionary(group => group.Key, group => (IReadOnlyList<MatrixScenario>)[.. group], StringComparer.Ordinal);

	public static bool IsBindingStart(StartingValueSource start) => start is StartingValueSource.OneWayBinding or StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet
		or StartingValueSource.TwoWayBindingWhoseSourceIgnoresEqualValues or StartingValueSource.TwoWayBindingOnAViewWithoutALocalValue or StartingValueSource.TwoWayBindingThatRoundsBack
		or StartingValueSource.TwoWayBindingThatRoundsBackWithALocalValueSetAfterIt
		or StartingValueSource.OneWayBindingThroughBindingContext or StartingValueSource.TwoWayBindingWithoutABindingContext or StartingValueSource.TwoWayBindingWhoseSourceConvertsUnits
		or StartingValueSource.TwoWayBindingWhoseSourcePostsPropertyChanged or StartingValueSource.TwoWayBindingThatRoundsBackWhoseSourcePostsPropertyChanged
		or StartingValueSource.TwoWayBindingThroughBindingContext;

	public static bool IsTwoWayStart(StartingValueSource start) => start is StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet or StartingValueSource.TwoWayBindingWhoseSourceIgnoresEqualValues
		or StartingValueSource.TwoWayBindingOnAViewWithoutALocalValue or StartingValueSource.TwoWayBindingThatRoundsBack or StartingValueSource.TwoWayBindingThatRoundsBackWithALocalValueSetAfterIt
		or StartingValueSource.TwoWayBindingWithoutABindingContext
		or StartingValueSource.TwoWayBindingWhoseSourceConvertsUnits or StartingValueSource.TwoWayBindingWhoseSourcePostsPropertyChanged or StartingValueSource.TwoWayBindingThatRoundsBackWhoseSourcePostsPropertyChanged
		or StartingValueSource.TwoWayBindingThroughBindingContext;

	public static bool DoesTheAppSetATwoWayBinding(OtherWrite write) => write is OtherWrite.AppSetsATwoWayBinding or OtherWrite.AppSetsATwoWayBindingToTheCurrentValue;

	// A binding the app sets during the run keeps following its source after it, so P0-b and the later change follow its source
	public static bool HasATwoWayBinding(MatrixScenario scenario) => IsTwoWayStart(scenario.Start) || DoesTheAppSetATwoWayBinding(scenario.Write);

	public static bool HasABinding(MatrixScenario scenario) => IsBindingStart(scenario.Start) || DoesTheAppSetATwoWayBinding(scenario.Write);

	// A TwoWay binding writes every changed value back, so an equal write inside the run's write can be its write-back (AnimationWriteContract.md L2)
	public static bool DoesABindingWriteEveryValueBack(MatrixScenario scenario) => IsTwoWayStart(scenario.Start) && scenario.Start is not (StartingValueSource.TwoWayBindingWithoutABindingContext or StartingValueSource.TwoWayBindingWhoseSourcePostsPropertyChanged
		or StartingValueSource.TwoWayBindingThatRoundsBackWhoseSourcePostsPropertyChanged);

	public static bool IsEndingInsideAHandler(RunEnding ending) => ending is RunEnding.TokenCancelledInsideAFramesPropertyChanged or RunEnding.TokenCancelledAndNewRunStartedInsideAFramesPropertyChanged
		or RunEnding.NestedRunStartedInsideAFramesPropertyChanged or RunEnding.HandlerThrowsOnAFrame;

	public static bool IsEndingBetweenFrames(RunEnding ending) => GetTheEndingWithoutItsSameTurnTokenCancellation(ending) is RunEnding.TokenCancelledBetweenFrames or RunEnding.ReplacingRunStartedBetweenFrames or RunEnding.CancelAnimationsBetweenFrames
		or RunEnding.AnimationBehaviorOfAnotherAnimationTriggeredBetweenFrames;

	public static bool DoesEndingStartASecondRun(RunEnding ending) => GetTheEndingWithoutItsSameTurnTokenCancellation(ending) is RunEnding.TokenCancelledAndNewRunStartedInsideAFramesPropertyChanged or RunEnding.NestedRunStartedInsideAFramesPropertyChanged
		or RunEnding.ReplacingRunStartedBetweenFrames;

	// A token cancelled in the same turn as CancelAnimations or a replacing run meets the run at the same moments as that stop alone; only the run's Task status tells them apart (AnimationWriteContract.md P0-d)
	public static RunEnding GetTheEndingWithoutItsSameTurnTokenCancellation(RunEnding ending) => ending switch
	{
		RunEnding.CancelAnimationsThenTokenCancelledBetweenFrames => RunEnding.CancelAnimationsBetweenFrames,
		RunEnding.ReplacingRunStartedThenTokenCancelledBetweenFrames => RunEnding.ReplacingRunStartedBetweenFrames,
		_ => ending
	};

	static List<MatrixScenario> Generate()
	{
		var scenarios = new List<MatrixScenario>();

		AddOneExternalWriteScenarios(scenarios);
		AddTwoExternalWritesScenarios(scenarios);
		AddRunStartedInTheRestoreScenarios(scenarios);
		AddScaleOrRotateRunStartedInsideAKeyframeAnimationsStartScenarios(scenarios);
		AddSequentialChainScenarios(scenarios);
		AddRunStartScenarios(scenarios);
		AddSystemAnimationsScenarios(scenarios);
		AddRoundingTwoWayScenarios(scenarios);
		AddCancelledNestedRunScenarios(scenarios);
		AddLateHandlerScenarios(scenarios);
		AddJustBeforeTheFinalWriteScenarios(scenarios);
		AddTwoWayBindingThatStartsMidRunScenarios(scenarios);
		AddRunStartedInTheRestoreByAnAnimationBehaviorScenarios(scenarios);
		AddTwoWayBindingThatStartsWritingBackWithAnEqualWriteScenarios(scenarios);
		AddUnitConvertingTwoWayScenarios(scenarios);
		AddRoundingHandlerScenarios(scenarios);
		AddCancelAtTheNaturalEndScenarios(scenarios);
		AddBindingsThatKeepTheFrameUnderThemScenarios(scenarios);
		AddRunStartedInTheRestoreWithAnEasingThatEndsBelowOneScenarios(scenarios);
		AddFadeThatLeavesZeroToOneScenarios(scenarios);
		AddUnitConvertingTwoWayWithOneWriteInsideAFrameScenarios(scenarios);
		AddRoundOffWriteInsideAFrameScenarios(scenarios);
		AddFartherThenRoundOffWriteInsideAFrameScenarios(scenarios);
		AddEqualWriteInsideAFrameAfterAnExternalWriteScenarios(scenarios);
		AddFrameWrittenAgainBetweenFramesScenarios(scenarios);
		AddRevealOfTheFramesValueScenarios(scenarios);
		AddBindingThatStopsWritingBackThenAnEqualWriteInsideAFrameScenarios(scenarios);
		AddRoundingOfTheTranslationInsideTheRotationsWriteScenarios(scenarios);
		AddNullEasingScenarios(scenarios);
		AddShortRunOnAndroidsTickerScenarios(scenarios);
		AddEveryFrameHandlerOverAPlainTwoWayBindingScenarios(scenarios);
		AddRunStartedInTheRestoreUnderAHandlerOrBindingThatChangesEveryValueScenarios(scenarios);
		AddEveryFrameHandlerUnderAnActiveVisualStateScenarios(scenarios);

		return [.. scenarios.GroupBy(scenario => scenario.Family, StringComparer.Ordinal).SelectMany(family => family.Select((scenario, index) => scenario with { Key = FormattableString.Invariant($"{family.Key}{index:00000}") }))];
	}

	static void AddOneExternalWriteScenarios(List<MatrixScenario> scenarios)
	{
		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var start in mainStarts)
			{
				foreach (var (write, moment) in GetWritesAndMoments(start))
				{
					foreach (var ending in Enum.GetValues<RunEnding>())
					{
						if (!IsValidOneExternalWriteCombination(animation, write, moment, ending))
						{
							continue;
						}

						foreach (var secondAnimation in GetSecondAnimations(animation, ending, shouldIncludeAnimationsSharingAnotherProperty: true))
						{
							foreach (var timing in timings)
							{
								scenarios.Add(new MatrixScenario(animation, start, write, moment, ending, timing) { Family = "A", SecondAnimation = secondAnimation });
							}
						}
					}
				}
			}
		}
	}

	static IEnumerable<(OtherWrite Write, WriteMoment Moment)> GetWritesAndMoments(StartingValueSource start)
	{
		yield return (OtherWrite.None, WriteMoment.None);

		WriteMoment[] everyMoment = [WriteMoment.BetweenFrames, WriteMoment.InsideAFramesPropertyChanged, WriteMoment.JustBeforeTheEndingAction, WriteMoment.JustAfterTheEndingAction, WriteMoment.InsideTheRestoresPropertyChanged];

		foreach (var moment in everyMoment.Prepend(WriteMoment.RightAfterAnimateReturns))
		{
			yield return (OtherWrite.AppWritesALocalValue, moment);
		}

		if (IsBindingStart(start))
		{
			foreach (var moment in everyMoment.Prepend(WriteMoment.RightAfterAnimateReturns))
			{
				yield return (OtherWrite.BindingSourceChanges, moment);
			}
		}

		foreach (var moment in new[] { WriteMoment.InsideAFramesPropertyChanged, WriteMoment.JustBeforeTheEndingAction, WriteMoment.JustAfterTheEndingAction, WriteMoment.InsideTheRestoresPropertyChanged })
		{
			yield return (OtherWrite.HandlerWritesTheValueItWasTold, moment);
		}

		// ClearValue is never queued, so inside a write it shows the value underneath at once
		foreach (var moment in everyMoment.Prepend(WriteMoment.RightAfterAnimateReturns))
		{
			yield return (OtherWrite.AppClearsTheValue, moment);
		}

		// Not inside a write, so the stored box tells it from the animation's own write, unlike limit L2
		yield return (OtherWrite.AppWritesTheCurrentValue, WriteMoment.RightAfterAnimateReturns);
		yield return (OtherWrite.AppWritesTheCurrentValue, WriteMoment.BetweenFrames);
		yield return (OtherWrite.AppWritesTheCurrentValue, WriteMoment.JustAfterTheEndingAction);

		yield return (OtherWrite.AppWritesTheOtherAnimatedProperty, WriteMoment.BetweenFrames);
		yield return (OtherWrite.AppWritesTheOtherAnimatedProperty, WriteMoment.InsideAFramesPropertyChanged);
		yield return (OtherWrite.AppWritesTheOtherAnimatedProperty, WriteMoment.JustBeforeTheEndingAction);

		yield return (OtherWrite.HandlerThrows, WriteMoment.InsideTheRestoresPropertyChanged);

		if (start is StartingValueSource.DefaultValue or StartingValueSource.LocalValue or StartingValueSource.OneWayBinding or StartingValueSource.StyleSetter
			or StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet or StartingValueSource.DynamicResource)
		{
			yield return (OtherWrite.StyleChanges, WriteMoment.BetweenFrames);
			yield return (OtherWrite.StyleChanges, WriteMoment.InsideAFramesPropertyChanged);
		}

		if (start is StartingValueSource.LocalValue or StartingValueSource.OneWayBinding or StartingValueSource.VisualStateSetterOverALocalValue or StartingValueSource.StyleSetter
			or StartingValueSource.DefaultValue or StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet)
		{
			yield return (OtherWrite.VisualStateEntered, WriteMoment.BetweenFrames);
			yield return (OtherWrite.VisualStateEntered, WriteMoment.InsideAFramesPropertyChanged);
		}

		if (start is StartingValueSource.VisualStateSetterOverALocalValue)
		{
			yield return (OtherWrite.VisualStateLeft, WriteMoment.BetweenFrames);
			yield return (OtherWrite.VisualStateLeft, WriteMoment.InsideAFramesPropertyChanged);
		}

		if (start is StartingValueSource.LocalValue or StartingValueSource.OneWayBinding)
		{
			yield return (OtherWrite.AppStartsItsOwnMauiAnimation, WriteMoment.BetweenFrames);
			yield return (OtherWrite.AppStartsItsOwnMauiAnimation, WriteMoment.InsideAFramesPropertyChanged);
			yield return (OtherWrite.AppStartsItsOwnMauiAnimation, WriteMoment.JustBeforeTheEndingAction);
			yield return (OtherWrite.HandlerRejectsFramesWithThePreviousValue, WriteMoment.OnEveryFrame);
			yield return (OtherWrite.HandlerClampsFrames, WriteMoment.OnEveryFrame);
		}
	}

	static bool IsValidOneExternalWriteCombination(MatrixAnimation animation, OtherWrite write, WriteMoment moment, RunEnding ending)
	{
		var kind = MatrixAnimations.GetKind(animation);
		ending = GetTheEndingWithoutItsSameTurnTokenCancellation(ending);

		// Their own families generate these endings
		if (ending is RunEnding.AnimationBehaviorOfAnotherAnimationTriggeredBetweenFrames or RunEnding.TokenCancelledInsideTheEndWriteOfANaturalEnd or RunEnding.TokenCancelledInTheTurnOfANaturalEnd)
		{
			return false;
		}

		// .NET MAUI's CancelAnimations stops only animations under its own handles, which the keyframe runs do not use
		if (ending is RunEnding.CancelAnimationsBetweenFrames && kind is not AnimatedPropertyKind.FadeScaleOrRotate)
		{
			return false;
		}

		// Before its first frame on a device the run has written only Commit's first step, so only the app's own writes around the cancel meet it
		if (ending is RunEnding.TokenCancelledRightAfterAnimateReturns)
		{
			return moment is WriteMoment.None
				|| (moment is WriteMoment.JustBeforeTheEndingAction or WriteMoment.JustAfterTheEndingAction
					&& write is OtherWrite.AppWritesALocalValue or OtherWrite.BindingSourceChanges or OtherWrite.AppClearsTheValue);
		}

		if (ending is RunEnding.TokenCancelledBeforeAnimate)
		{
			return moment is WriteMoment.None || (moment is WriteMoment.RightAfterAnimateReturns && write is OtherWrite.AppWritesALocalValue);
		}

		switch (write)
		{
			case OtherWrite.AppStartsItsOwnMauiAnimation:
				// The app's animation stops the run at once, so only an ending in the same handler or turn still meets the run
				return moment is WriteMoment.JustBeforeTheEndingAction
					? ending is RunEnding.HandlerThrowsOnAFrame or RunEnding.TokenCancelledInsideAFramesPropertyChanged or RunEnding.TokenCancelledBetweenFrames
					: ending is RunEnding.NaturalEnd;

			case OtherWrite.HandlerRejectsFramesWithThePreviousValue:
			case OtherWrite.HandlerClampsFrames:
			case OtherWrite.HandlerRoundsFramesToAGrid:
				return ending is RunEnding.NaturalEnd or RunEnding.TokenCancelledBetweenFrames or RunEnding.TokenCancelledInsideAFramesPropertyChanged;

			case OtherWrite.AppWritesTheOtherAnimatedProperty:
				return MatrixAnimations.HasAnotherAnimatedProperty(animation)
					&& (moment is not WriteMoment.JustBeforeTheEndingAction || ending is RunEnding.TokenCancelledInsideAFramesPropertyChanged or RunEnding.NestedRunStartedInsideAFramesPropertyChanged)
					&& ending is not (RunEnding.HandlerThrowsOnAFrame or RunEnding.HandlerThrowsOnTheFinalWrite);

			// As you stop the run, setting the value the view shows counts as an external write too (the remarks of Fade, Scale and Rotate)
			case OtherWrite.AppWritesTheCurrentValue:
				return moment is WriteMoment.JustAfterTheEndingAction
					? IsEndingBetweenFrames(ending)
					: ending is RunEnding.NaturalEnd or RunEnding.TokenCancelledBetweenFrames or RunEnding.TokenCancelledInsideAFramesPropertyChanged or RunEnding.ReplacingRunStartedBetweenFrames;

			case OtherWrite.StyleChanges:
			case OtherWrite.VisualStateLeft:
				return ending is not (RunEnding.HandlerThrowsOnAFrame or RunEnding.HandlerThrowsOnTheFinalWrite);

			// A natural end's restore is the final write, which RunEnding.HandlerThrowsOnTheFinalWrite already throws in
			case OtherWrite.HandlerThrows:
				return ending switch
				{
					RunEnding.TokenCancelledBetweenFrames or RunEnding.TokenCancelledInsideAFramesPropertyChanged or RunEnding.CancelAnimationsBetweenFrames => true,
					RunEnding.ReplacingRunStartedBetweenFrames => kind is not AnimatedPropertyKind.FadeScaleOrRotate,
					_ => false
				};
		}

		return moment switch
		{
			WriteMoment.None or WriteMoment.BetweenFrames or WriteMoment.InsideAFramesPropertyChanged => true,
			WriteMoment.RightAfterAnimateReturns => ending is RunEnding.NaturalEnd or RunEnding.TokenCancelledBetweenFrames or RunEnding.ReplacingRunStartedBetweenFrames,
			WriteMoment.JustBeforeTheEndingAction => IsEndingInsideAHandler(ending) || IsEndingBetweenFrames(ending) || ending is RunEnding.HandlerThrowsOnTheFinalWrite,
			WriteMoment.JustAfterTheEndingAction => (IsEndingInsideAHandler(ending) && ending is not RunEnding.HandlerThrowsOnAFrame) || IsEndingBetweenFrames(ending),

			// A Fade, Scale or Rotate run that another run of its property replaces hands the view to it without a restore
			WriteMoment.InsideTheRestoresPropertyChanged => ending switch
			{
				RunEnding.NaturalEnd or RunEnding.TokenCancelledBetweenFrames or RunEnding.TokenCancelledInsideAFramesPropertyChanged or RunEnding.CancelAnimationsBetweenFrames => true,
				RunEnding.ReplacingRunStartedBetweenFrames or RunEnding.NestedRunStartedInsideAFramesPropertyChanged => kind is not AnimatedPropertyKind.FadeScaleOrRotate,
				_ => false
			},
			_ => false
		};
	}

	static IEnumerable<MatrixAnimation> GetSecondAnimations(MatrixAnimation animation, RunEnding ending, bool shouldIncludeAnimationsSharingAnotherProperty = false)
	{
		yield return animation;

		if (!DoesEndingStartASecondRun(ending))
		{
			yield break;
		}

		foreach (var other in MatrixAnimations.GetAnimationsSharingThePrimaryProperty(animation))
		{
			yield return other;
		}

		if (shouldIncludeAnimationsSharingAnotherProperty)
		{
			foreach (var other in MatrixAnimations.GetAnimationsSharingAnotherAnimatedProperty(animation))
			{
				yield return other;
			}
		}
	}

	// Two other writes in one run, because the second one can land inside the cancel, nested run or restore that follows the first
	static void AddTwoExternalWritesScenarios(List<MatrixScenario> scenarios)
	{
		(OtherWrite First, WriteMoment FirstMoment, OtherWrite Second, WriteMoment SecondMoment, bool NeedsABinding, RunEnding[] Endings)[] shapes =
		[
			(OtherWrite.BindingSourceChanges, WriteMoment.JustBeforeTheEndingAction, OtherWrite.AppWritesALocalValue, WriteMoment.JustBeforeTheEndingAction, true, [RunEnding.TokenCancelledInsideAFramesPropertyChanged, RunEnding.NestedRunStartedInsideAFramesPropertyChanged]),
			(OtherWrite.AppWritesALocalValue, WriteMoment.JustBeforeTheEndingAction, OtherWrite.BindingSourceChanges, WriteMoment.JustBeforeTheEndingAction, true, [RunEnding.TokenCancelledInsideAFramesPropertyChanged, RunEnding.NestedRunStartedInsideAFramesPropertyChanged]),
			(OtherWrite.BindingSourceChanges, WriteMoment.JustBeforeTheEndingAction, OtherWrite.AppWritesALocalValue, WriteMoment.JustAfterTheEndingAction, true, [RunEnding.TokenCancelledInsideAFramesPropertyChanged, RunEnding.NestedRunStartedInsideAFramesPropertyChanged]),
			(OtherWrite.BindingSourceChanges, WriteMoment.JustBeforeTheEndingAction, OtherWrite.BindingSourceChanges, WriteMoment.JustAfterTheEndingAction, true, [RunEnding.TokenCancelledInsideAFramesPropertyChanged, RunEnding.NestedRunStartedInsideAFramesPropertyChanged]),
			(OtherWrite.AppWritesALocalValue, WriteMoment.JustBeforeTheEndingAction, OtherWrite.AppWritesALocalValue, WriteMoment.BetweenFrames, false, [RunEnding.NestedRunStartedInsideAFramesPropertyChanged]),
			(OtherWrite.AppWritesALocalValue, WriteMoment.BetweenFrames, OtherWrite.AppWritesALocalValue, WriteMoment.InsideTheRestoresPropertyChanged, false, [RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames, RunEnding.TokenCancelledInsideAFramesPropertyChanged]),
			(OtherWrite.BindingSourceChanges, WriteMoment.BetweenFrames, OtherWrite.AppWritesALocalValue, WriteMoment.InsideTheRestoresPropertyChanged, true, [RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames, RunEnding.TokenCancelledInsideAFramesPropertyChanged]),
			(OtherWrite.AppWritesALocalValue, WriteMoment.BetweenFrames, OtherWrite.HandlerWritesTheValueItWasTold, WriteMoment.InsideTheRestoresPropertyChanged, false, [RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames, RunEnding.TokenCancelledInsideAFramesPropertyChanged]),

			// A handler that throws while BindableObject drains the writes queued inside the animated write
			(OtherWrite.AppWritesALocalValue, WriteMoment.InsideAFramesPropertyChanged, OtherWrite.HandlerThrows, WriteMoment.WhenTheFirstWriteLands, false, [RunEnding.NaturalEnd]),
			(OtherWrite.AppWritesALocalValue, WriteMoment.JustBeforeTheEndingAction, OtherWrite.HandlerThrows, WriteMoment.WhenTheFirstWriteLands, false, [RunEnding.TokenCancelledInsideAFramesPropertyChanged, RunEnding.NestedRunStartedInsideAFramesPropertyChanged]),

			// Each property of a two-property animation set by a different external write
			(OtherWrite.AppWritesTheOtherAnimatedProperty, WriteMoment.RightAfterAnimateReturns, OtherWrite.AppWritesALocalValue, WriteMoment.JustBeforeTheEndingAction, false, [RunEnding.TokenCancelledBetweenFrames, RunEnding.TokenCancelledInsideAFramesPropertyChanged, RunEnding.NestedRunStartedInsideAFramesPropertyChanged]),
			(OtherWrite.BindingSourceChanges, WriteMoment.JustBeforeTheEndingAction, OtherWrite.AppWritesTheOtherAnimatedProperty, WriteMoment.JustBeforeTheEndingAction, true, [RunEnding.TokenCancelledInsideAFramesPropertyChanged, RunEnding.NestedRunStartedInsideAFramesPropertyChanged]),
		];

		StartingValueSource[] bindingStarts = [StartingValueSource.OneWayBinding, StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet, StartingValueSource.TwoWayBindingWhoseSourceIgnoresEqualValues];
		StartingValueSource[] appOnlyStarts = [StartingValueSource.LocalValue, StartingValueSource.OneWayBinding, StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet];

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var shape in shapes)
			{
				if ((shape.First is OtherWrite.AppWritesTheOtherAnimatedProperty || shape.Second is OtherWrite.AppWritesTheOtherAnimatedProperty) && !MatrixAnimations.HasAnotherAnimatedProperty(animation))
				{
					continue;
				}

				foreach (var start in shape.NeedsABinding ? bindingStarts : appOnlyStarts)
				{
					foreach (var ending in shape.Endings)
					{
						foreach (var secondAnimation in GetSecondAnimations(animation, ending))
						{
							foreach (var timing in timings)
							{
								scenarios.Add(new MatrixScenario(animation, start, shape.First, shape.FirstMoment, ending, timing)
								{
									Family = "B",
									SecondWrite = shape.Second,
									SecondMoment = shape.SecondMoment,
									SecondAnimation = secondAnimation
								});
							}
						}
					}
				}
			}
		}
	}

	// A run that a PropertyChanged handler of the restore starts
	static void AddRunStartedInTheRestoreScenarios(List<MatrixScenario> scenarios)
	{
		StartingValueSource[] starts = [StartingValueSource.LocalValue, StartingValueSource.OneWayBinding, StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet];
		RunEnding[] endings = [RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames, RunEnding.TokenCancelledInsideAFramesPropertyChanged];

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var start in starts)
			{
				foreach (var write in IsBindingStart(start) ? new[] { OtherWrite.None, OtherWrite.AppWritesALocalValue, OtherWrite.BindingSourceChanges } : [OtherWrite.None, OtherWrite.AppWritesALocalValue])
				{
					foreach (var ending in endings)
					{
						foreach (var actionInTheRestore in new[] { RestoreHandlerAction.StartsARun, RestoreHandlerAction.StartsARunAndCancelsIt })
						{
							foreach (var secondAnimation in MatrixAnimations.GetAnimationsSharingThePrimaryProperty(animation).Prepend(animation))
							{
								foreach (var followUp in actionInTheRestore is RestoreHandlerAction.StartsARun ? new[] { ChainFollowUp.None, ChainFollowUp.AppWritesDuringTheRunStartedInTheRestoreThenAThirdRunReplacesIt } : [ChainFollowUp.None])
								{
									foreach (var timing in timings)
									{
										scenarios.Add(new MatrixScenario(animation, start, write, write is OtherWrite.None ? WriteMoment.None : WriteMoment.BetweenFrames, ending, timing)
										{
											Family = "C",
											ActionInTheRestore = actionInTheRestore,
											SecondAnimation = secondAnimation,
											FollowUp = followUp
										});
									}
								}
							}
						}
					}
				}
			}
		}
	}

	// The restore of the keyframe animation that another keyframe animation replaces settles only once the replacing keyframe animation's aborts returned, so a ScaleAnimation or RotateAnimation that a PropertyChanged handler starts in that restore
	// begins inside that keyframe animation's start, which stops it (AnimationWriteContract.md, Stopped)
	static void AddScaleOrRotateRunStartedInsideAKeyframeAnimationsStartScenarios(List<MatrixScenario> scenarios)
	{
		(MatrixAnimation Replaced, MatrixAnimation Replacing, MatrixAnimation ScaleOrRotateRun)[] keyframeAnimations =
		[
			(MatrixAnimation.Heartbeat, MatrixAnimation.Tada, MatrixAnimation.Scale),
			(MatrixAnimation.Tada, MatrixAnimation.Heartbeat, MatrixAnimation.Scale),
			(MatrixAnimation.Swing, MatrixAnimation.Tada, MatrixAnimation.Rotate),
			(MatrixAnimation.Swing, MatrixAnimation.Wobble, MatrixAnimation.Rotate),
		];
		StartingValueSource[] starts = [StartingValueSource.LocalValue, StartingValueSource.OneWayBinding, StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet];

		foreach (var (replaced, replacing, scaleOrRotateRun) in keyframeAnimations)
		{
			foreach (var start in starts)
			{
				foreach (var (actionInTheRestore, followUp) in new[]
				{
					(RestoreHandlerAction.StartsARun, ChainFollowUp.None),
					(RestoreHandlerAction.StartsARun, ChainFollowUp.NestedRunCancelledInsideItsThirdPropertyChanged),
					(RestoreHandlerAction.StartsARunAndCancelsIt, ChainFollowUp.None),
				})
				{
					foreach (var timing in timings)
					{
						scenarios.Add(new MatrixScenario(replaced, start, OtherWrite.None, WriteMoment.None, RunEnding.ReplacingRunStartedBetweenFrames, timing)
						{
							Family = "C",
							SecondAnimation = replacing,
							ActionInTheRestore = actionInTheRestore,
							AnimationStartedInTheRestore = scaleOrRotateRun,
							FollowUp = followUp
						});
					}
				}
			}
		}
	}

	// Writes at rest between two runs, because what a run leaves behind can break the next run
	static void AddSequentialChainScenarios(List<MatrixScenario> scenarios)
	{
		StartingValueSource[] starts = [StartingValueSource.DefaultValue, StartingValueSource.LocalValue, StartingValueSource.OneWayBinding, StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet, StartingValueSource.StyleSetter, StartingValueSource.OneWayBindingThroughBindingContext];
		(OtherWrite Write, WriteMoment Moment, RunEnding Ending)[] firstRuns =
		[
			(OtherWrite.None, WriteMoment.None, RunEnding.NaturalEnd),
			(OtherWrite.AppWritesALocalValue, WriteMoment.BetweenFrames, RunEnding.NaturalEnd),
			(OtherWrite.AppWritesALocalValue, WriteMoment.JustBeforeTheEndingAction, RunEnding.TokenCancelledInsideAFramesPropertyChanged),
			(OtherWrite.None, WriteMoment.None, RunEnding.HandlerThrowsOnAFrame),
			(OtherWrite.AppWritesALocalValue, WriteMoment.BetweenFrames, RunEnding.HandlerThrowsOnAFrame),
		];

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var start in starts)
			{
				foreach (var firstRun in firstRuns)
				{
					foreach (var atRest in GetAtRestActions(start))
					{
						foreach (var secondAnimation in MatrixAnimations.GetAnimationsSharingThePrimaryProperty(animation).Prepend(animation))
						{
							foreach (var timing in timings)
							{
								scenarios.Add(new MatrixScenario(animation, start, firstRun.Write, firstRun.Moment, firstRun.Ending, timing)
								{
									Family = "D",
									FollowUp = ChainFollowUp.SecondRunAfterRest,
									AtRest = atRest,
									SecondAnimation = secondAnimation
								});
							}
						}
					}
				}
			}
		}
	}

	static IEnumerable<AtRestAction> GetAtRestActions(StartingValueSource start)
	{
		yield return AtRestAction.None;
		yield return AtRestAction.AppWritesALocalValue;

		if (start is StartingValueSource.OneWayBindingThroughBindingContext)
		{
			yield return AtRestAction.BindingContextResetToAnEqualItem;
		}
		else if (IsBindingStart(start))
		{
			yield return AtRestAction.BindingSourceRefreshesAnEqualValue;
			yield return AtRestAction.BindingSourceRaisesRefreshAll;
		}
	}

	// A run that starts inside an external write defers its first writes
	static void AddRunStartScenarios(List<MatrixScenario> scenarios)
	{
		StartingValueSource[] starts = [StartingValueSource.DefaultValue, StartingValueSource.LocalValue, StartingValueSource.OneWayBinding, StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet];

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var start in starts)
			{
				foreach (var runStart in new[] { RunStart.InsideABindingSourceChangesPropertyChanged, RunStart.InsideALocalWritesPropertyChanged, RunStart.ByAnimationBehavior })
				{
					if (runStart is RunStart.InsideABindingSourceChangesPropertyChanged && !IsBindingStart(start))
					{
						continue;
					}

					(OtherWrite Write, WriteMoment Moment, RunEnding Ending)[] shapes = runStart is RunStart.ByAnimationBehavior
						? [(OtherWrite.None, WriteMoment.None, RunEnding.NaturalEnd), (OtherWrite.None, WriteMoment.None, RunEnding.TokenCancelledBetweenFrames), (OtherWrite.AppWritesALocalValue, WriteMoment.BetweenFrames, RunEnding.ReplacingRunStartedBetweenFrames), (OtherWrite.None, WriteMoment.None, RunEnding.ReplacingRunStartedBetweenFrames)]
						: [(OtherWrite.None, WriteMoment.None, RunEnding.NaturalEnd), (OtherWrite.None, WriteMoment.None, RunEnding.TokenCancelledBetweenFrames), (OtherWrite.AppWritesALocalValue, WriteMoment.BetweenFrames, RunEnding.NaturalEnd)];

					foreach (var shape in shapes)
					{
						foreach (var timing in timings)
						{
							scenarios.Add(new MatrixScenario(animation, start, shape.Write, shape.Moment, shape.Ending, timing) { Family = "E", RunStart = runStart });
						}
					}
				}
			}
		}
	}

	// iOS Reduce Motion and Android's "Remove animations" play every frame inside Animate
	static void AddSystemAnimationsScenarios(List<MatrixScenario> scenarios)
	{
		StartingValueSource[] starts = [StartingValueSource.LocalValue, StartingValueSource.OneWayBinding, StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet, StartingValueSource.StyleSetter];
		(SystemAnimations Mode, OtherWrite Write, WriteMoment Moment, RunEnding Ending)[] shapes =
		[
			(SystemAnimations.OffBeforeTheRun, OtherWrite.None, WriteMoment.None, RunEnding.NaturalEnd),
			(SystemAnimations.OffBeforeTheRun, OtherWrite.AppWritesALocalValue, WriteMoment.InsideAFramesPropertyChanged, RunEnding.NaturalEnd),
			(SystemAnimations.OffBeforeTheRun, OtherWrite.HandlerWritesTheValueItWasTold, WriteMoment.InsideAFramesPropertyChanged, RunEnding.NaturalEnd),
			(SystemAnimations.OffBeforeTheRun, OtherWrite.None, WriteMoment.None, RunEnding.HandlerThrowsOnAFrame),
			(SystemAnimations.SwitchedOffDuringTheRun, OtherWrite.None, WriteMoment.None, RunEnding.NaturalEnd),
			(SystemAnimations.SwitchedOffDuringTheRun, OtherWrite.AppWritesALocalValue, WriteMoment.RightAfterAnimateReturns, RunEnding.NaturalEnd),
			(SystemAnimations.OffBeforeTheRun, OtherWrite.None, WriteMoment.None, RunEnding.TokenCancelledInsideAFramesPropertyChanged),
			(SystemAnimations.OffBeforeTheRun, OtherWrite.None, WriteMoment.None, RunEnding.NestedRunStartedInsideAFramesPropertyChanged),
			(SystemAnimations.OffBeforeTheRun, OtherWrite.AppWritesALocalValue, WriteMoment.JustBeforeTheEndingAction, RunEnding.TokenCancelledInsideAFramesPropertyChanged),
			(SystemAnimations.OffBeforeTheRun, OtherWrite.AppWritesALocalValue, WriteMoment.JustBeforeTheEndingAction, RunEnding.NestedRunStartedInsideAFramesPropertyChanged),
			(SystemAnimations.OffBeforeTheRun, OtherWrite.AppWritesALocalValue, WriteMoment.InsideTheRestoresPropertyChanged, RunEnding.NaturalEnd),
			(SystemAnimations.OffBeforeTheRun, OtherWrite.AppClearsTheValue, WriteMoment.InsideAFramesPropertyChanged, RunEnding.NaturalEnd),
			(SystemAnimations.OffBeforeTheRun, OtherWrite.VisualStateEntered, WriteMoment.InsideAFramesPropertyChanged, RunEnding.NaturalEnd),
			(SystemAnimations.SwitchedOffDuringTheRun, OtherWrite.AppWritesALocalValue, WriteMoment.InsideAFramesPropertyChanged, RunEnding.NaturalEnd),
			(SystemAnimations.SwitchedOffDuringTheRun, OtherWrite.None, WriteMoment.None, RunEnding.HandlerThrowsOnTheFinalWrite),
		];

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var start in starts)
			{
				foreach (var shape in shapes)
				{
					foreach (var timing in timings)
					{
						scenarios.Add(new MatrixScenario(animation, start, shape.Write, shape.Moment, shape.Ending, timing) { Family = "F", SystemAnimations = shape.Mode });
					}
				}
			}
		}
	}

	// A nested run that the app's write in the same handler preceded, then cancelled inside its own frames
	static void AddCancelledNestedRunScenarios(List<MatrixScenario> scenarios)
	{
		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var start in new[] { StartingValueSource.LocalValue, StartingValueSource.OneWayBinding })
			{
				foreach (var (write, moment) in new[] { (OtherWrite.None, WriteMoment.None), (OtherWrite.AppWritesALocalValue, WriteMoment.JustBeforeTheEndingAction) })
				{
					foreach (var timing in timings)
					{
						scenarios.Add(new MatrixScenario(animation, start, write, moment, RunEnding.NestedRunStartedInsideAFramesPropertyChanged, timing)
						{
							Family = "H",
							FollowUp = ChainFollowUp.NestedRunCancelledInsideItsThirdPropertyChanged
						});
					}
				}
			}
		}
	}

	// A design that listens to PropertyChanged for the whole run sees an app handler subscribed after Animate returns only after its own handler
	static void AddLateHandlerScenarios(List<MatrixScenario> scenarios)
	{
		StartingValueSource[] starts = [StartingValueSource.LocalValue, StartingValueSource.OneWayBinding, StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet, StartingValueSource.StyleSetter];
		RunEnding[] endings = [RunEnding.NaturalEnd, RunEnding.TokenCancelledInsideAFramesPropertyChanged, RunEnding.TokenCancelledAndNewRunStartedInsideAFramesPropertyChanged, RunEnding.NestedRunStartedInsideAFramesPropertyChanged, RunEnding.HandlerThrowsOnAFrame];

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var start in starts)
			{
				foreach (var (write, moment) in GetWritesAndMoments(start).Where(writeAndMoment => writeAndMoment.Moment is WriteMoment.None or WriteMoment.InsideAFramesPropertyChanged
					or WriteMoment.JustBeforeTheEndingAction or WriteMoment.JustAfterTheEndingAction or WriteMoment.InsideTheRestoresPropertyChanged))
				{
					if (write is OtherWrite.AppStartsItsOwnMauiAnimation or OtherWrite.AppWritesTheOtherAnimatedProperty or OtherWrite.StyleChanges or OtherWrite.VisualStateEntered)
					{
						continue;
					}

					foreach (var ending in endings)
					{
						if (!IsValidOneExternalWriteCombination(animation, write, moment, ending))
						{
							continue;
						}

						foreach (var secondAnimation in GetSecondAnimations(animation, ending))
						{
							foreach (var timing in timings)
							{
								scenarios.Add(new MatrixScenario(animation, start, write, moment, ending, timing) { Family = "I", SecondAnimation = secondAnimation, HandlerSubscription = HandlerSubscription.AfterAnimateReturns });
							}
						}
					}
				}
			}
		}
	}

	// A final frame that writes exactly the value a clear or a VisualState left just showed is an equal write, which never reaches a TwoWay binding's source (M5, M8, M9),
	// and one after a Style that BindableObject stored silently leaves the platform view behind (M3)
	static void AddJustBeforeTheFinalWriteScenarios(List<MatrixScenario> scenarios)
	{
		(OtherWrite Write, StartingValueSource[] Starts)[] oneExternalWriteShapes =
		[
			(OtherWrite.AppClearsTheValue, mainStarts),
			(OtherWrite.VisualStateLeft, [StartingValueSource.VisualStateSetterOverALocalValue]),
			(OtherWrite.StyleChanges, mainStarts),
			(OtherWrite.AppWritesTheCurrentValue, mainStarts),
		];

		// Over a binding, a VisualState is active only once an external write entered it
		(OtherWrite First, WriteMoment FirstMoment, OtherWrite Second)[] twoExternalWriteShapes =
		[
			(OtherWrite.VisualStateEntered, WriteMoment.BetweenFrames, OtherWrite.VisualStateLeft),
			(OtherWrite.AppWritesALocalValue, WriteMoment.JustBeforeTheFinalWrite, OtherWrite.AppClearsTheValue),
			(OtherWrite.BindingSourceChanges, WriteMoment.JustBeforeTheFinalWrite, OtherWrite.AppClearsTheValue),
		];

		StartingValueSource[] bindingStarts = [StartingValueSource.OneWayBinding, StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet, StartingValueSource.TwoWayBindingWhoseSourceIgnoresEqualValues, StartingValueSource.TwoWayBindingOnAViewWithoutALocalValue];

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var timing in timings)
			{
				foreach (var (write, starts) in oneExternalWriteShapes)
				{
					foreach (var start in starts)
					{
						scenarios.Add(new MatrixScenario(animation, start, write, WriteMoment.JustBeforeTheFinalWrite, RunEnding.NaturalEnd, timing) { Family = "J" });
					}
				}

				foreach (var (first, firstMoment, second) in twoExternalWriteShapes)
				{
					foreach (var start in bindingStarts)
					{
						scenarios.Add(new MatrixScenario(animation, start, first, firstMoment, RunEnding.NaturalEnd, timing)
						{
							Family = "J",
							SecondWrite = second,
							SecondMoment = WriteMoment.JustBeforeTheFinalWrite
						});
					}
				}
			}
		}
	}

	// A TwoWay binding set, or given its BindingContext, mid-run writes the run's frames back only from then on, after the run already saw frames that no binding wrote back
	static void AddTwoWayBindingThatStartsMidRunScenarios(List<MatrixScenario> scenarios)
	{
		(OtherWrite Write, StartingValueSource[] Starts)[] externalWrites =
		[
			(OtherWrite.AppSetsATwoWayBinding, [StartingValueSource.LocalValue, StartingValueSource.DefaultValue, StartingValueSource.OneWayBinding]),
			(OtherWrite.BindingContextGivenToATwoWayBinding, [StartingValueSource.TwoWayBindingWithoutABindingContext]),
		];
		RunEnding[] endings = [RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames, RunEnding.CancelAnimationsBetweenFrames, RunEnding.ReplacingRunStartedBetweenFrames];

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var (write, starts) in externalWrites)
			{
				foreach (var start in starts)
				{
					foreach (var moment in new[] { WriteMoment.BetweenFrames, WriteMoment.InsideAFramesPropertyChanged })
					{
						foreach (var ending in endings.Where(ending => IsValidOneExternalWriteCombination(animation, write, moment, ending)))
						{
							foreach (var secondAnimation in GetSecondAnimations(animation, ending, shouldIncludeAnimationsSharingAnotherProperty: true))
							{
								foreach (var timing in timings)
								{
									scenarios.Add(new MatrixScenario(animation, start, write, moment, ending, timing) { Family = "K", SecondAnimation = secondAnimation });
								}
							}
						}
					}
				}
			}
		}
	}

	// AnimationBehavior stops every running animation of its view, keyframe animations too, before its own run starts
	static void AddRunStartedInTheRestoreByAnAnimationBehaviorScenarios(List<MatrixScenario> scenarios)
	{
		StartingValueSource[] starts = [StartingValueSource.LocalValue, StartingValueSource.OneWayBinding, StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet];

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var start in starts)
			{
				foreach (var write in IsBindingStart(start) ? new[] { OtherWrite.None, OtherWrite.AppWritesALocalValue, OtherWrite.BindingSourceChanges } : [OtherWrite.None, OtherWrite.AppWritesALocalValue])
				{
					foreach (var actionInTheRestore in new[] { RestoreHandlerAction.StartsARun, RestoreHandlerAction.StartsARunAndCancelsIt })
					{
						foreach (var secondAnimation in MatrixAnimations.GetAnimationsSharingThePrimaryProperty(animation).Prepend(animation))
						{
							foreach (var timing in timings)
							{
								scenarios.Add(new MatrixScenario(animation, start, write, write is OtherWrite.None ? WriteMoment.None : WriteMoment.BetweenFrames, RunEnding.AnimationBehaviorOfAnotherAnimationTriggeredBetweenFrames, timing)
								{
									Family = "C",
									ActionInTheRestore = actionInTheRestore,
									SecondAnimation = secondAnimation
								});
							}
						}
					}
				}
			}
		}
	}

	// Set inside a frame's write, such a binding's first write-back is an equal write, which looks like an external equal write until the next changed value is written back too
	static void AddTwoWayBindingThatStartsWritingBackWithAnEqualWriteScenarios(List<MatrixScenario> scenarios)
	{
		(OtherWrite Write, StartingValueSource[] Starts)[] externalWrites =
		[
			(OtherWrite.AppSetsATwoWayBindingToTheCurrentValue, [StartingValueSource.LocalValue, StartingValueSource.DefaultValue, StartingValueSource.OneWayBinding]),
			(OtherWrite.BindingContextWithTheCurrentValueGivenToATwoWayBinding, [StartingValueSource.TwoWayBindingWithoutABindingContext]),
		];
		RunEnding[] endings = [RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames, RunEnding.CancelAnimationsBetweenFrames, RunEnding.ReplacingRunStartedBetweenFrames];

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var (write, starts) in externalWrites)
			{
				foreach (var start in starts)
				{
					foreach (var moment in new[] { WriteMoment.BetweenFrames, WriteMoment.InsideAFramesPropertyChanged })
					{
						foreach (var ending in endings.Where(ending => IsValidOneExternalWriteCombination(animation, write, moment, ending)))
						{
							foreach (var secondAnimation in GetSecondAnimations(animation, ending, shouldIncludeAnimationsSharingAnotherProperty: true))
							{
								foreach (var timing in timings)
								{
									scenarios.Add(new MatrixScenario(animation, start, write, moment, ending, timing) { Family = "K", SecondAnimation = secondAnimation });
								}
							}
						}
					}
				}
			}
		}
	}

	// A source that stores another unit (pixels, radians, percent) writes the run's values back one rounding step off
	static void AddUnitConvertingTwoWayScenarios(List<MatrixScenario> scenarios)
	{
		(OtherWrite Write, WriteMoment Moment)[] writes = [(OtherWrite.None, WriteMoment.None), (OtherWrite.BindingSourceChanges, WriteMoment.BetweenFrames), (OtherWrite.AppWritesALocalValue, WriteMoment.BetweenFrames)];
		RunEnding[] endings = [RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames, RunEnding.ReplacingRunStartedBetweenFrames, RunEnding.CancelAnimationsBetweenFrames];

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var (write, moment) in writes)
			{
				foreach (var ending in endings.Where(ending => IsValidOneExternalWriteCombination(animation, write, moment, ending)))
				{
					foreach (var secondAnimation in GetSecondAnimations(animation, ending))
					{
						foreach (var timing in timings)
						{
							scenarios.Add(new MatrixScenario(animation, StartingValueSource.TwoWayBindingWhoseSourceConvertsUnits, write, moment, ending, timing) { Family = "L", SecondAnimation = secondAnimation });
						}
					}
				}
			}
		}
	}

	// A nested write that is not the frame's value holds the run's offset, which a translation must not add again in the next frame
	static void AddRoundingHandlerScenarios(List<MatrixScenario> scenarios)
	{
		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var start in new[] { StartingValueSource.LocalValue, StartingValueSource.OneWayBinding })
			{
				foreach (var ending in new[] { RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames, RunEnding.TokenCancelledInsideAFramesPropertyChanged })
				{
					foreach (var timing in timings)
					{
						scenarios.Add(new MatrixScenario(animation, start, OtherWrite.HandlerRoundsFramesToAGrid, WriteMoment.OnEveryFrame, ending, timing) { Family = "M" });
					}
				}
			}
		}
	}

	// A token cancelled once the run reached its end, but before its Task ended, ends the Task canceled (AnimationWriteContract.md P0-d, Task status)
	static void AddCancelAtTheNaturalEndScenarios(List<MatrixScenario> scenarios)
	{
		foreach (var animation in MatrixAnimations.All)
		{
			var kind = MatrixAnimations.GetKind(animation);

			foreach (var start in mainStarts)
			{
				foreach (var timing in timings)
				{
					// A translation's final frame already shows the external write's value, so only another kind's end write raises a PropertyChanged then.
					// Under an active VisualState the app's local value never shows, so the run's end write shows nothing new
					if (kind is not AnimatedPropertyKind.Translation && start is not StartingValueSource.VisualStateSetterOverALocalValue)
					{
						scenarios.Add(new MatrixScenario(animation, start, OtherWrite.AppWritesALocalValue, WriteMoment.BetweenFrames, RunEnding.TokenCancelledInsideTheEndWriteOfANaturalEnd, timing) { Family = "N" });
					}

					// Rotate's final frame turns the view by its full Rotation, so its end write changes the value with no external write too
					if (animation is MatrixAnimation.Rotate)
					{
						scenarios.Add(new MatrixScenario(animation, start, OtherWrite.None, WriteMoment.None, RunEnding.TokenCancelledInsideTheEndWriteOfANaturalEnd, timing) { Family = "N" });
					}

					// A Fade, Scale or Rotate run's Task ends in the turn of its end write; a keyframe run's Task ends in a later turn
					if (kind is not AnimatedPropertyKind.FadeScaleOrRotate)
					{
						scenarios.Add(new MatrixScenario(animation, start, OtherWrite.None, WriteMoment.None, RunEnding.TokenCancelledInTheTurnOfANaturalEnd, timing) { Family = "N" });
					}
				}
			}
		}
	}

	// .NET MAUI's SetBinding, also a VisualState's or Trigger's setter whose value is a binding (and on .NET MAUI 11.0.10 a Style's), keeps the frame the view shows under the binding,
	// where a later Style or ClearValue finds it (AnimationWriteContract.md L8). The later steps check every binding a run meets mid-run
	static void AddBindingsThatKeepTheFrameUnderThemScenarios(List<MatrixScenario> scenarios)
	{
		StartingValueSource[] starts = [StartingValueSource.DefaultValue, StartingValueSource.LocalValue, StartingValueSource.OneWayBinding];
		(OtherWrite Write, StartingValueSource[] Starts, LaterStep[] LaterSteps)[] externalWrites =
		[
			(OtherWrite.AppSetsATwoWayBinding, starts, [LaterStep.StyleAssigned, LaterStep.ValueCleared]),
			(OtherWrite.AppSetsATwoWayBindingToTheCurrentValue, starts, [LaterStep.StyleAssigned, LaterStep.ValueCleared]),
			(OtherWrite.BindingContextGivenToATwoWayBinding, [StartingValueSource.TwoWayBindingWithoutABindingContext], [LaterStep.StyleAssigned, LaterStep.ValueCleared]),
			(OtherWrite.AppSetsAOneWayToSourceBinding, starts, [LaterStep.None, LaterStep.StyleAssigned, LaterStep.ValueCleared]),
			(OtherWrite.StyleWithABindingSetterAssigned, starts, [LaterStep.None, LaterStep.StyleAssigned, LaterStep.ValueCleared]),
			(OtherWrite.VisualStateWithABindingSetterEnteredThenLeft, starts, [LaterStep.None, LaterStep.StyleAssigned, LaterStep.ValueCleared]),
			(OtherWrite.DataTriggerWithABindingSetterEnteredThenLeft, starts, [LaterStep.None, LaterStep.StyleAssigned, LaterStep.ValueCleared]),
		];
		RunEnding[] endings = [RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames, RunEnding.CancelAnimationsBetweenFrames, RunEnding.ReplacingRunStartedBetweenFrames];

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var (write, startingValueSources, laterSteps) in externalWrites)
			{
				foreach (var start in startingValueSources)
				{
					foreach (var moment in new[] { WriteMoment.BetweenFrames, WriteMoment.InsideAFramesPropertyChanged })
					{
						foreach (var ending in endings.Where(ending => IsValidOneExternalWriteCombination(animation, write, moment, ending)))
						{
							foreach (var laterStep in laterSteps)
							{
								foreach (var timing in timings)
								{
									scenarios.Add(new MatrixScenario(animation, start, write, moment, ending, timing) { Family = "K", LaterStep = laterStep });
								}
							}
						}
					}
				}
			}
		}
	}

	// .NET MAUI's finished step plays progress 1 again while it still holds the handle, so with an easing whose Ease(1) is below 1 it can raise the PropertyChanged that shows R (AnimationWriteContract.md M10)
	static void AddRunStartedInTheRestoreWithAnEasingThatEndsBelowOneScenarios(List<MatrixScenario> scenarios)
	{
		StartingValueSource[] starts = [StartingValueSource.LocalValue, StartingValueSource.OneWayBinding, StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet];

		foreach (var animation in MatrixAnimations.All.Where(animation => MatrixAnimations.GetKind(animation) is not AnimatedPropertyKind.FadeScaleOrRotate))
		{
			foreach (var start in starts)
			{
				foreach (var actionInTheRestore in new[] { RestoreHandlerAction.StartsARun, RestoreHandlerAction.StartsARunAndCancelsIt })
				{
					foreach (var secondAnimation in MatrixAnimations.GetAnimationsSharingThePrimaryProperty(animation).Prepend(animation))
					{
						foreach (var easing in new[] { MatrixEasing.SinIn, MatrixEasing.EndsJustBelowOne })
						{
							foreach (var timing in timings)
							{
								scenarios.Add(new MatrixScenario(animation, start, OtherWrite.None, WriteMoment.None, RunEnding.NaturalEnd, timing)
								{
									Family = "C",
									ActionInTheRestore = actionInTheRestore,
									SecondAnimation = secondAnimation,
									Easing = easing
								});
							}
						}
					}
				}
			}
		}
	}

	// A fade with an easing that overshoots past 0 or 1 writes frames that .NET MAUI clamps (AnimationWriteContract.md M11)
	static void AddFadeThatLeavesZeroToOneScenarios(List<MatrixScenario> scenarios)
	{
		foreach (var start in mainStarts)
		{
			foreach (var (write, moment) in GetWritesAndMoments(start))
			{
				foreach (var ending in Enum.GetValues<RunEnding>())
				{
					// From the default opacity 1, the way back overshoots 1 and stays there, so no PropertyChanged comes at the final write
					var isTheFinalWriteAnEqualWrite = start is StartingValueSource.DefaultValue or StartingValueSource.TwoWayBindingOnAViewWithoutALocalValue
						&& (ending is RunEnding.HandlerThrowsOnTheFinalWrite || (ending is RunEnding.NaturalEnd && moment is WriteMoment.InsideTheRestoresPropertyChanged));

					if (!IsValidOneExternalWriteCombination(MatrixAnimation.Fade, write, moment, ending) || isTheFinalWriteAnEqualWrite)
					{
						continue;
					}

					// From the default opacity 1, a fade to 1 does not move the view
					foreach (var fadeOvershoot in new[] { FadeOvershoot.SpringOutPastZero, FadeOvershoot.SpringOutPastOne }.Where(overshoot => overshoot is not FadeOvershoot.SpringOutPastOne || start is not (StartingValueSource.DefaultValue or StartingValueSource.TwoWayBindingOnAViewWithoutALocalValue)))
					{
						foreach (var timing in timings)
						{
							scenarios.Add(new MatrixScenario(MatrixAnimation.Fade, start, write, moment, ending, timing) { Family = "O", FadeOvershoot = fadeOvershoot });
						}
					}
				}
			}
		}
	}

	// One write of another value inside a frame must not turn the converting source's later write-backs into external values (AnimationWriteContract.md L2, round-off)
	static void AddUnitConvertingTwoWayWithOneWriteInsideAFrameScenarios(List<MatrixScenario> scenarios)
	{
		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var write in new[] { OtherWrite.AppWritesALocalValue, OtherWrite.VisualStateEntered, OtherWrite.BindingSourceChanges })
			{
				foreach (var ending in new[] { RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames })
				{
					foreach (var timing in timings)
					{
						scenarios.Add(new MatrixScenario(animation, StartingValueSource.TwoWayBindingWhoseSourceConvertsUnits, write, WriteMoment.InsideAFramesPropertyChanged, ending, timing) { Family = "L", LaterStep = LaterStep.StyleAssigned });
					}
				}
			}
		}
	}

	// A handler's nested write one rounding step from the frame is classified like an equal write (AnimationWriteContract.md L2), and so is a view model that mirrors the view in pixels by hand
	static void AddRoundOffWriteInsideAFrameScenarios(List<MatrixScenario> scenarios)
	{
		StartingValueSource[] starts = [StartingValueSource.LocalValue, StartingValueSource.OneWayBinding, StartingValueSource.StyleSetter, StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet];
		(OtherWrite Write, WriteMoment Moment)[] nestedWrites =
		[
			(OtherWrite.HandlerWritesTheValueItWasToldOneRoundingStepOff, WriteMoment.InsideAFramesPropertyChanged),
			(OtherWrite.HandlerWritesTheValueItWasToldOneRoundingStepOff, WriteMoment.InsideTheFirstChangesPropertyChanged),
			(OtherWrite.HandlerMirrorsToPixelsAndWritesBackARoundTripThatDiffers, WriteMoment.OnEveryFrame),
		];
		RunEnding[] endings = [RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames, RunEnding.ReplacingRunStartedBetweenFrames, RunEnding.CancelAnimationsBetweenFrames];

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var start in starts)
			{
				foreach (var (write, moment) in nestedWrites)
				{
					foreach (var ending in endings.Where(ending => ending is not RunEnding.CancelAnimationsBetweenFrames || MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.FadeScaleOrRotate))
					{
						foreach (var laterStep in new[] { LaterStep.None, LaterStep.StyleAssigned })
						{
							foreach (var timing in timings)
							{
								scenarios.Add(new MatrixScenario(animation, start, write, moment, ending, timing) { Family = "Q", LaterStep = laterStep });
							}
						}
					}
				}
			}
		}
	}

	// A handler whose farther nested write is followed by one within round-off: that later value is the handler's too, not a binding's write-back
	static void AddFartherThenRoundOffWriteInsideAFrameScenarios(List<MatrixScenario> scenarios)
	{
		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var start in new[] { StartingValueSource.LocalValue, StartingValueSource.OneWayBinding })
			{
				foreach (var ending in new[] { RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames, RunEnding.TokenCancelledInsideAFramesPropertyChanged })
				{
					foreach (var timing in timings)
					{
						scenarios.Add(new MatrixScenario(animation, start, OtherWrite.HandlerSetsAFrameFartherThenTheNextWithinRoundOff, WriteMoment.OnEveryFrame, ending, timing) { Family = "M", LaterStep = LaterStep.StyleAssigned });
					}
				}
			}
		}
	}

	// After an external change, an equal write that the next changed value does not repeat was a one-time write, not a binding that started writing back
	static void AddEqualWriteInsideAFrameAfterAnExternalWriteScenarios(List<MatrixScenario> scenarios)
	{
		(OtherWrite First, StartingValueSource[] Starts)[] firstExternalWrites =
		[
			(OtherWrite.AppWritesALocalValue, [StartingValueSource.LocalValue, StartingValueSource.OneWayBinding, StartingValueSource.StyleSetter]),
			(OtherWrite.BindingSourceChanges, [StartingValueSource.OneWayBinding]),
		];

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var (first, starts) in firstExternalWrites)
			{
				foreach (var start in starts)
				{
					foreach (var secondMoment in new[] { WriteMoment.InsideTheNextChangesPropertyChanged, WriteMoment.InsideAFramesPropertyChangedTwoFramesLater })
					{
						// Tada holds its Scale from frame 4 to its last frames, so a change two frames after the write comes only after any cancel could
						foreach (var ending in new[] { RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames }.Where(ending => ending is RunEnding.NaturalEnd || animation is not MatrixAnimation.Tada || secondMoment is not WriteMoment.InsideAFramesPropertyChangedTwoFramesLater))
						{
							foreach (var timing in timings)
							{
								scenarios.Add(new MatrixScenario(animation, start, first, WriteMoment.BetweenFrames, ending, timing)
								{
									Family = "B",
									SecondWrite = OtherWrite.HandlerWritesTheValueItWasTold,
									SecondMoment = secondMoment,
									LaterStep = LaterStep.StyleAssigned
								});
							}
						}
					}
				}
			}
		}
	}

	// A TwoWay source that raises PropertyChanged without a change, or posts it as a source raising it off the UI thread does, makes .NET MAUI write the frame it holds again between frames (AnimationWriteContract.md L9)
	static void AddFrameWrittenAgainBetweenFramesScenarios(List<MatrixScenario> scenarios)
	{
		StartingValueSource[] twoWayStarts = [StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet, StartingValueSource.TwoWayBindingWhoseSourceIgnoresEqualValues, StartingValueSource.TwoWayBindingOnAViewWithoutALocalValue];
		RunEnding[] endings = [RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames];

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var ending in endings)
			{
				foreach (var timing in timings)
				{
					foreach (var start in twoWayStarts)
					{
						foreach (var write in new[] { OtherWrite.BindingSourceRaisesPropertyChangedAgain, OtherWrite.BindingSourceRaisesPropertyChangedForEveryProperty })
						{
							scenarios.Add(new MatrixScenario(animation, start, write, WriteMoment.BetweenFrames, ending, timing) { Family = "P" });
						}
					}

					// A source that rounds every value it posts makes .NET MAUI write the run's frame again rounded, which a translation must not add its offsets to (Translation frames)
					foreach (var start in new[] { StartingValueSource.TwoWayBindingWhoseSourcePostsPropertyChanged, StartingValueSource.TwoWayBindingThatRoundsBackWhoseSourcePostsPropertyChanged })
					{
						foreach (var (write, moment) in new[] { (OtherWrite.None, WriteMoment.None), (OtherWrite.AppWritesALocalValue, WriteMoment.BetweenFrames) })
						{
							scenarios.Add(new MatrixScenario(animation, start, write, moment, ending, timing) { Family = "P" });
						}
					}

					// The source rounds the handler's rounded value too, which already holds the run's offset. An opacity or a scale between whole units is a value
					// that source cannot hold, so its rounded end changes again after the run
					if (!MatrixValues.IsAUnitValue(MatrixAnimations.GetPrimaryProperty(animation)))
					{
						scenarios.Add(new MatrixScenario(animation, StartingValueSource.TwoWayBindingThatRoundsBackWhoseSourcePostsPropertyChanged, OtherWrite.HandlerRoundsFramesToAGrid, WriteMoment.OnEveryFrame, ending, timing) { Family = "P" });
					}
				}
			}
		}
	}

	// ClearValue and a VisualState left are never queued: inside a frame's PropertyChanged they replace the frame at once, and a reveal of the frame's own value raises no PropertyChanged.
	// Over these starts the write reveals the original value, which the final frame shows (Heartbeat's also mid-run); Rotate's final frame is turned by its full Rotation, and a translation adds its offsets to the first write
	static void AddRevealOfTheFramesValueScenarios(List<MatrixScenario> scenarios)
	{
		(OtherWrite First, OtherWrite Reveal, StartingValueSource[] Starts)[] shapes =
		[
			(OtherWrite.VisualStateEntered, OtherWrite.VisualStateLeft, [StartingValueSource.LocalValue, StartingValueSource.StyleSetter]),
			(OtherWrite.AppWritesALocalValue, OtherWrite.AppClearsTheValue, [StartingValueSource.StyleSetter, StartingValueSource.DefaultValue]),
		];

		foreach (var animation in MatrixAnimations.All.Where(animation => animation is not MatrixAnimation.Rotate && MatrixAnimations.GetKind(animation) is not AnimatedPropertyKind.Translation))
		{
			foreach (var (first, reveal, starts) in shapes)
			{
				foreach (var start in starts)
				{
					foreach (var ending in animation is MatrixAnimation.Heartbeat ? new[] { RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames } : [RunEnding.NaturalEnd])
					{
						foreach (var subscription in Enum.GetValues<HandlerSubscription>())
						{
							foreach (var timing in timings)
							{
								scenarios.Add(new MatrixScenario(animation, start, first, WriteMoment.BetweenFrames, ending, timing)
								{
									Family = subscription is HandlerSubscription.BeforeTheRun ? "B" : "I",
									SecondWrite = reveal,
									SecondMoment = WriteMoment.InsideTheFirstLaterFrameThatShowsTheValueItReveals,
									HandlerSubscription = subscription,
									LaterStep = LaterStep.StyleAssigned
								});
							}
						}
					}
				}
			}
		}
	}

	// A TwoWay binding that wrote two changed values back stops writing back at an external change, so an equal nested write in the next changed frame is a one-time write
	static void AddBindingThatStopsWritingBackThenAnEqualWriteInsideAFrameScenarios(List<MatrixScenario> scenarios)
	{
		(OtherWrite First, StartingValueSource Start)[] firstExternalWrites =
		[
			(OtherWrite.BindingContextSwitchedToAnItemThatRaisesNoPropertyChanged, StartingValueSource.TwoWayBindingThroughBindingContext),
			(OtherWrite.BindingContextSetToNull, StartingValueSource.TwoWayBindingThroughBindingContext),
			(OtherWrite.AppRemovesTheBindingAndWritesALocalValue, StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet),
		];

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var (first, start) in firstExternalWrites)
			{
				foreach (var secondMoment in new[] { WriteMoment.InsideTheNextChangesPropertyChanged, WriteMoment.InsideAFramesPropertyChangedTwoFramesLater })
				{
					// Tada holds its Scale from frame 4 to its last frames, so a change two frames after the write comes only after any cancel could
					foreach (var ending in new[] { RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames }.Where(ending => ending is RunEnding.NaturalEnd || animation is not MatrixAnimation.Tada || secondMoment is not WriteMoment.InsideAFramesPropertyChangedTwoFramesLater))
					{
						foreach (var timing in timings)
						{
							scenarios.Add(new MatrixScenario(animation, start, first, WriteMoment.BetweenFrames, ending, timing)
							{
								Family = "B",
								SecondWrite = OtherWrite.HandlerWritesTheValueItWasTold,
								SecondMoment = secondMoment,
								LaterStep = LaterStep.StyleAssigned
							});
						}
					}
				}
			}
		}
	}

	// Wobble writes its translation first and its rotation second in every frame, so a write of the translation in the rotation's PropertyChanged is made inside the run's write too
	static void AddRoundingOfTheTranslationInsideTheRotationsWriteScenarios(List<MatrixScenario> scenarios)
	{
		foreach (var start in new[] { StartingValueSource.LocalValue, StartingValueSource.OneWayBinding })
		{
			foreach (var ending in new[] { RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames, RunEnding.TokenCancelledInsideAFramesPropertyChanged })
			{
				foreach (var timing in timings)
				{
					scenarios.Add(new MatrixScenario(MatrixAnimation.Wobble, start, OtherWrite.HandlerRoundsTheTranslationInsideTheRotationsPropertyChanged, WriteMoment.OnEveryFrame, ending, timing) { Family = "M" });
				}
			}
		}
	}

	// .NET MAUI's own animations play a null Easing linearly
	static void AddNullEasingScenarios(List<MatrixScenario> scenarios)
	{
		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var start in mainStarts)
			{
				foreach (var (write, moment) in new[] { (OtherWrite.None, WriteMoment.None), (OtherWrite.AppWritesALocalValue, WriteMoment.BetweenFrames) })
				{
					foreach (var ending in new[] { RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames })
					{
						foreach (var timing in timings)
						{
							scenarios.Add(new MatrixScenario(animation, start, write, moment, ending, timing) { Family = "A", Easing = MatrixEasing.Null });
						}
					}
				}
			}
		}
	}

	// Android's ticker fires inside Start with no time passed, so .NET MAUI reports the progress of a 0 ms animation, or of a 0 ms half of one, as 0 / 0 = NaN
	static void AddShortRunOnAndroidsTickerScenarios(List<MatrixScenario> scenarios)
	{
		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var start in mainStarts)
			{
				foreach (var (write, moment, ending) in new[]
				{
					(OtherWrite.None, WriteMoment.None, RunEnding.NaturalEnd),
					(OtherWrite.None, WriteMoment.None, RunEnding.TokenCancelledRightAfterAnimateReturns),
					(OtherWrite.AppWritesALocalValue, WriteMoment.RightAfterAnimateReturns, RunEnding.NaturalEnd),
				})
				{
					foreach (var length in new uint[] { 0, 1 })
					{
						scenarios.Add(new MatrixScenario(animation, start, write, moment, ending, TickerTiming.TickerRestartsInsideStart)
						{
							Family = "R",
							Length = length,
							DoesTheFrameInsideStartSeeNoTimePass = true,
						});
					}
				}
			}
		}
	}

	// A TwoWay binding whose ConvertBack rounds sets another value inside every write, so only P0 can judge it
	static void AddRoundingTwoWayScenarios(List<MatrixScenario> scenarios)
	{
		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var ending in new[] { RunEnding.NaturalEnd, RunEnding.TokenCancelledInsideAFramesPropertyChanged, RunEnding.NestedRunStartedInsideAFramesPropertyChanged })
			{
				foreach (var timing in timings)
				{
					scenarios.Add(new MatrixScenario(animation, StartingValueSource.TwoWayBindingThatRoundsBack, OtherWrite.None, WriteMoment.None, ending, timing) { Family = "G" });
				}
			}
		}

		// The binding's nested write lies over the value it moved under itself, or one set after it, an app's write or a VisualState, which a Style right after the end shows (AnimationWriteContract.md, External write)
		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var start in new[] { StartingValueSource.TwoWayBindingThatRoundsBack, StartingValueSource.TwoWayBindingThatRoundsBackWithALocalValueSetAfterIt })
			{
				foreach (var (write, moment) in new[] { (OtherWrite.None, WriteMoment.None), (OtherWrite.AppWritesALocalValue, WriteMoment.BetweenFrames), (OtherWrite.VisualStateEntered, WriteMoment.BetweenFrames) })
				{
					// The binding gives a local value set after it back too, so a run from it shows that value between frames, where an ending between frames never finds the view away from it
					foreach (var ending in start is StartingValueSource.TwoWayBindingThatRoundsBack
						? new[] { RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames, RunEnding.TokenCancelledInsideAFramesPropertyChanged }
						: [RunEnding.NaturalEnd, RunEnding.TokenCancelledInsideAFramesPropertyChanged])
					{
						foreach (var laterStep in new[] { LaterStep.StyleAssignedRightAfterTheEnd, LaterStep.StyleAssigned })
						{
							foreach (var timing in timings)
							{
								scenarios.Add(new MatrixScenario(animation, start, write, moment, ending, timing) { Family = "G", LaterStep = laterStep });
							}
						}
					}
				}
			}
		}

		// An external write inside a frame's PropertyChanged lands in the drain after the binding's nested write, or reveals the value under the frame before it,
		// and keeps its value (AnimationWriteContract.md, External write)
		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var start in new[] { StartingValueSource.TwoWayBindingThatRoundsBack, StartingValueSource.TwoWayBindingThatRoundsBackWithALocalValueSetAfterIt })
			{
				foreach (var write in new[] { OtherWrite.AppWritesALocalValue, OtherWrite.VisualStateEntered, OtherWrite.AppClearsTheValue })
				{
					foreach (var ending in new[] { RunEnding.NaturalEnd, RunEnding.TokenCancelledInsideAFramesPropertyChanged })
					{
						foreach (var laterStep in new[] { LaterStep.StyleAssignedRightAfterTheEnd, LaterStep.StyleAssigned })
						{
							foreach (var timing in timings)
							{
								scenarios.Add(new MatrixScenario(animation, start, write, WriteMoment.InsideAFramesPropertyChanged, ending, timing) { Family = "G", LaterStep = laterStep });
							}
						}
					}
				}
			}
		}
	}

	// The run that the restore's PropertyChanged starts continues the chain on every stop path, also when it is stopped at once or after its first frame, so the handler
	// or binding that changed the first run's frames still decides the end; a handler that changes every frame changes that run's frames too (AnimationWriteContract.md, External write)
	static void AddRunStartedInTheRestoreUnderAHandlerOrBindingThatChangesEveryValueScenarios(List<MatrixScenario> scenarios)
	{
		(StartingValueSource Start, OtherWrite Write)[] handlersAndBindingsThatChangeEveryValue =
		[
			(StartingValueSource.LocalValue, OtherWrite.HandlerRoundsFramesToAGrid),
			(StartingValueSource.LocalValue, OtherWrite.HandlerClampsFrames),
			(StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet, OtherWrite.HandlerRoundsFramesToAGrid),
			(StartingValueSource.TwoWayBindingWhoseSourceIgnoresEqualValues, OtherWrite.HandlerRoundsFramesToAGrid),
			(StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet, OtherWrite.HandlerClampsFrames),
			(StartingValueSource.TwoWayBindingWhoseSourceIgnoresEqualValues, OtherWrite.HandlerClampsFrames),
			(StartingValueSource.TwoWayBindingThatRoundsBack, OtherWrite.None),
		];
		(RestoreHandlerAction ActionInTheRestore, ChainFollowUp FollowUp)[] actionsInTheRestore =
		[
			(RestoreHandlerAction.StartsARun, ChainFollowUp.None),
			(RestoreHandlerAction.StartsARunAndCancelsIt, ChainFollowUp.None),
			(RestoreHandlerAction.StartsARun, ChainFollowUp.RunStartedInTheRestoreCancelledAfterItsFirstFrame),
		];

		foreach (var animation in MatrixAnimations.All)
		{
			// .NET MAUI's CancelAnimations stops only animations under its own handles, which the keyframe runs do not use
			RunEnding[] endings = MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.FadeScaleOrRotate
				? [RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames, RunEnding.CancelAnimationsBetweenFrames, RunEnding.AnimationBehaviorOfAnotherAnimationTriggeredBetweenFrames]
				: [RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames, RunEnding.AnimationBehaviorOfAnotherAnimationTriggeredBetweenFrames];

			foreach (var (start, write) in handlersAndBindingsThatChangeEveryValue)
			{
				foreach (var ending in endings)
				{
					foreach (var (actionInTheRestore, followUp) in actionsInTheRestore)
					{
						foreach (var timing in timings)
						{
							scenarios.Add(new MatrixScenario(animation, start, write, write is OtherWrite.None ? WriteMoment.None : WriteMoment.OnEveryFrame, ending, timing)
							{
								Family = "C",
								ActionInTheRestore = actionInTheRestore,
								FollowUp = followUp,
								LaterStep = LaterStep.StyleAssignedRightAfterTheEnd
							});
						}
					}
				}
			}
		}
	}

	// A handler's local nested write goes under an active VisualState's setter without a PropertyChanged, so the view shows the state's value while the platform view and the last
	// PropertyChanged keep the frame, until the run hands that value to the platform view (AnimationWriteContract.md L12)
	static void AddEveryFrameHandlerUnderAnActiveVisualStateScenarios(List<MatrixScenario> scenarios)
	{
		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var write in new[] { OtherWrite.HandlerClampsFrames, OtherWrite.HandlerRejectsFramesWithThePreviousValue, OtherWrite.HandlerRoundsFramesToAGrid })
			{
				foreach (var ending in new[] { RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames, RunEnding.TokenCancelledInsideAFramesPropertyChanged })
				{
					foreach (var laterStep in new[] { LaterStep.None, LaterStep.StyleAssignedRightAfterTheEnd })
					{
						foreach (var timing in timings)
						{
							scenarios.Add(new MatrixScenario(animation, StartingValueSource.VisualStateSetterOverALocalValue, write, WriteMoment.OnEveryFrame, ending, timing)
							{
								Family = write is OtherWrite.HandlerRoundsFramesToAGrid ? "M" : "A",
								LaterStep = laterStep
							});
						}
					}
				}
			}
		}
	}

	// A plain TwoWay binding writes a handler's local nested writes back, and a Style right after the end shows the local value under the end (AnimationWriteContract.md, External write)
	static void AddEveryFrameHandlerOverAPlainTwoWayBindingScenarios(List<MatrixScenario> scenarios)
	{
		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var start in new[] { StartingValueSource.TwoWayBindingWhoseSourceRaisesOnEverySet, StartingValueSource.TwoWayBindingWhoseSourceIgnoresEqualValues, StartingValueSource.TwoWayBindingOnAViewWithoutALocalValue })
			{
				foreach (var write in new[] { OtherWrite.HandlerClampsFrames, OtherWrite.HandlerRejectsFramesWithThePreviousValue, OtherWrite.HandlerRoundsFramesToAGrid })
				{
					foreach (var ending in new[] { RunEnding.NaturalEnd, RunEnding.TokenCancelledBetweenFrames, RunEnding.TokenCancelledInsideAFramesPropertyChanged })
					{
						foreach (var laterStep in new[] { LaterStep.None, LaterStep.StyleAssignedRightAfterTheEnd })
						{
							foreach (var timing in timings)
							{
								scenarios.Add(new MatrixScenario(animation, start, write, WriteMoment.OnEveryFrame, ending, timing) { Family = write is OtherWrite.HandlerRoundsFramesToAGrid ? "M" : "A", LaterStep = laterStep });
							}
						}
					}
				}
			}
		}
	}
}