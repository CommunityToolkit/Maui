using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// An equal write inside a frame after an external write in the chain: where the Toolkit can tell it from a binding's write-back, it is an external value (AnimationWriteContract.md L2)
public class EqualWriteInsideAFrameAfterAnExternalWriteTests : BaseAnimationTest
{
	const int frameOfTheExternalWrite = 3;
	const int framesFromTheExternalWriteToTheEqualWrite = 2;
	const int frameOfTheReplacingRun = 5;

	public enum StartingValue
	{
		LocalValue,
		OneWayBinding,
		StyleSetter,
	}

	public enum BindingChange
	{
		BindingContextSwitchedToAnItemThatRaisesNoPropertyChanged,
		BindingContextSwitchedToAnItemThatRaisesPropertyChanged,
		SourceChanges,
		BindingContextSetToNull,
		BindingRemovedThenTheAppWritesALocalValue,
	}

	public enum ExternalTranslationWrite
	{
		AppWritesALocalValue,
		OneWaySourceChanges,
	}

	public enum ReplacingRun
	{
		RunOfTheSameAnimationStarted,
		AnimationBehaviorTriggeredAgain,
	}

	public static TheoryData<string, StartingValue, string> AnimationsWithEveryStartAndTickerTiming { get; } = BuildRows(MatrixAnimations.All, Enum.GetValues<StartingValue>());

	public static TheoryData<string, BindingChange, int, string> AnimationsWithEveryBindingChangeFrameOfTheEqualWriteAndTickerTiming { get; } = BuildBindingChangeRows();

	public static TheoryData<string, ExternalTranslationWrite, string> TranslationsWithEveryExternalWriteAndTickerTiming { get; } = BuildRows(MatrixAnimations.All.Where(animation => MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.Translation), Enum.GetValues<ExternalTranslationWrite>());

	public static TheoryData<string, ReplacingRun, string> AnimationsWithEveryReplacingRunAndTickerTiming { get; } = BuildRows(MatrixAnimations.All, Enum.GetValues<ReplacingRun>());

	public static TheoryData<string> EveryAnimation { get; } = [.. MatrixAnimations.All.Select(animation => animation.ToString())];

	// The next changed value gets no nested write, so the nested write was a one-time write, not a binding that started writing back
	[Theory]
	[MemberData(nameof(AnimationsWithEveryStartAndTickerTiming))]
	public void Animate_AppWritesThenAHandlerSetsTheSameValueOnceInsideTheNextChange_EndsAtThatValue(string animationName, StartingValue startingValue, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: startingValue is not StartingValue.StyleSetter);
		var view = rig.View;
		var source = ApplyTheStartingValue(view, property, startingValue);
		var originalValue = rig.GetValue(property);
		var appsValue = MatrixValues.GetExternalWritesValue(property, originalValue);
		var hasTheAppWritten = false;
		var nestedValue = double.NaN;

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == property.PropertyName && hasTheAppWritten && double.IsNaN(nestedValue) && rig.IsFiringAFrame && rig.GetValue(property) != appsValue)
			{
				nestedValue = rig.GetValue(property);
				view.SetValue(property, nestedValue);
			}
		};

		var runTask = MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (!hasTheAppWritten && rig.FrameCount >= frameOfTheExternalWrite && rig.GetValue(property) != originalValue)
			{
				hasTheAppWritten = true;
				view.SetValue(property, appsValue);
			}
		});
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation} over a {startingValue}: app wrote {appsValue}, wrote again {nestedValue}, {runTask.Status}, {rig.DescribeSync(property)}");
		Assert.False(double.IsNaN(nestedValue), "the handler never set the same value again: " + description);
		Assert.True(rig.GetValue(property) == nestedValue, "P2-external-write: " + description);
		Assert.True(rig.IsInSync(property), description);
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);

		ApplyALaterChange(view, source, property);
		rig.RunPostedWork();
		Assert.True(rig.IsInSync(property), "after a later change of the starting value source: " + rig.DescribeSync(property));

		ApplyALaterStyle(view, property);
		rig.RunPostedWork();
		Assert.True(rig.IsInSync(property), "after a later Style: " + rig.DescribeSync(property));
		Assert.Empty(rig.EscapedExceptions);
	}

	// The animation's own first change of the value is the chain's first change even after the app's write, so the equal write inside it counts as the animation's own, for a translation too.
	// On a device the first frame comes after Animate returned, so the app's write lands before it
	[Theory]
	[MemberData(nameof(EveryAnimation))]
	public void Animate_AppWritesBeforeTheFirstFrameThenAHandlerSetsTheSameValueOnceInsideTheFirstChange_EndsAtTheAppsValue(string animationName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(TickerTiming.TickerFiresOnTheNextFrame);
		var view = rig.View;
		var appsValue = MatrixValues.GetExternalWritesValue(property, rig.GetValue(property));
		var hasTheAppWritten = false;
		var nestedValue = double.NaN;

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == property.PropertyName && hasTheAppWritten && double.IsNaN(nestedValue) && rig.IsFiringAFrame && rig.GetValue(property) != appsValue)
			{
				nestedValue = rig.GetValue(property);
				view.SetValue(property, nestedValue);
			}
		};

		var runTask = MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken);
		var framesBeforeTheAppsWrite = rig.FrameCount;
		view.SetValue(property, appsValue);
		hasTheAppWritten = true;
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation}: app wrote {appsValue} after {framesBeforeTheAppsWrite} frames, wrote again {nestedValue}, {runTask.Status}, {rig.DescribeSync(property)}");
		Assert.Equal(0, framesBeforeTheAppsWrite);
		Assert.False(double.IsNaN(nestedValue), "the handler never set the same value again: " + description);
		Assert.True(rig.GetValue(property) == appsValue, "the run ends as AnimationWriteContract.md L2 documents: " + description);
		Assert.True(rig.IsInSync(property), description);
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);
		Assert.Empty(rig.EscapedExceptions);
	}

	// A TwoWay binding that keeps writing back makes every equal write inside a frame look like its write-back (limit L2); one that stopped writing back does not,
	// also when it wrote two changed values back before the change and the equal write comes in the first changed frame after it
	[Theory]
	[MemberData(nameof(AnimationsWithEveryBindingChangeFrameOfTheEqualWriteAndTickerTiming))]
	public void Animate_TwoWayBindingChangesThenAHandlerSetsTheSameValueOnceInsideAFrame_EndsAsDocumented(string animationName, BindingChange bindingChange, int framesFromTheChangeToTheEqualWrite, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = rig.GetValue(property);
		var bindingsValue = MatrixValues.GetExternalWritesValue(property, originalValue);
		var firstItem = new MatrixBindingSource { Value = originalValue };
		view.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay));
		view.BindingContext = firstItem;
		var frameOfTheChange = -1;
		var nestedValue = double.NaN;

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == property.PropertyName && frameOfTheChange >= 0 && double.IsNaN(nestedValue) && rig.IsFiringAFrame && rig.FrameCount >= frameOfTheChange + framesFromTheChangeToTheEqualWrite)
			{
				nestedValue = rig.GetValue(property);
				view.SetValue(property, nestedValue);
			}
		};

		var runTask = MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (frameOfTheChange >= 0 || rig.FrameCount < frameOfTheExternalWrite || rig.GetValue(property) == originalValue)
			{
				return;
			}

			frameOfTheChange = rig.FrameCount;

			switch (bindingChange)
			{
				case BindingChange.BindingContextSwitchedToAnItemThatRaisesNoPropertyChanged:
					view.BindingContext = new ItemThatRaisesNoPropertyChanged { Value = bindingsValue };
					break;
				case BindingChange.BindingContextSwitchedToAnItemThatRaisesPropertyChanged:
					view.BindingContext = new MatrixBindingSource { Value = bindingsValue };
					break;
				case BindingChange.SourceChanges:
					firstItem.Value = bindingsValue;
					break;
				case BindingChange.BindingContextSetToNull:
					view.BindingContext = null;
					break;
				case BindingChange.BindingRemovedThenTheAppWritesALocalValue:
					view.RemoveBinding(property);
					view.SetValue(property, bindingsValue);
					break;
			}
		});
		rig.PumpQuietFrames();

		var endValue = rig.GetValue(property);
		var doesTheBindingKeepWritingBack = bindingChange is BindingChange.BindingContextSwitchedToAnItemThatRaisesPropertyChanged or BindingChange.SourceChanges;
		var description = FormattableString.Invariant($"{animation}, {bindingChange} in frame {frameOfTheChange}, equal write {framesFromTheChangeToTheEqualWrite} frames later: wrote {nestedValue}, end {endValue}, {runTask.Status}, {rig.DescribeSync(property)}");
		Assert.False(double.IsNaN(nestedValue), "the handler never set the same value again: " + description);
		Assert.True(endValue == (doesTheBindingKeepWritingBack ? bindingsValue : nestedValue), "the run ends as AnimationWriteContract.md L2 documents: " + description);
		Assert.True(rig.IsInSync(property), description);
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);

		ApplyALaterStyle(view, property);
		rig.RunPostedWork();
		var hasTheLimitL2Shape = doesTheBindingKeepWritingBack && rig.GetValue(property) == nestedValue && rig.GetPlatformValue(property) == endValue;
		Assert.True(rig.IsInSync(property) || hasTheLimitL2Shape, "after a later Style: " + rig.DescribeSync(property) + ": " + description);
		Assert.Empty(rig.EscapedExceptions);
	}

	// An external value already decides where a translation ends, so the equal write of it there is external too; the frames keep their offsets where they were
	[Theory]
	[MemberData(nameof(TranslationsWithEveryExternalWriteAndTickerTiming))]
	public void Animate_TranslationWithAnExternalWriteThenAnEqualWriteInsideALaterFrame_EndsAtThatValue(string animationName, ExternalTranslationWrite externalWrite, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var framesWithoutTheEqualWrite = PlayATranslation(animation, externalWrite, timing, shouldWriteTheValueAgain: false);
		var played = PlayATranslation(animation, externalWrite, timing, shouldWriteTheValueAgain: true);
		var description = FormattableString.Invariant($"{animation}, {externalWrite}: wrote again {played.NestedValue}, end {played.EndValue}, {played.Sync}; after a later Style {played.SyncAfterALaterStyle}; frames {string.Join(", ", played.Frames)}; without the equal write {string.Join(", ", framesWithoutTheEqualWrite.Frames)}");

		Assert.False(double.IsNaN(played.NestedValue), "the handler never set the same value again: " + description);
		Assert.True(played.EndValue == played.NestedValue, "P2-external-write: " + description);
		Assert.True(played.IsInSync, description);
		Assert.True(played.IsInSyncAfterALaterStyle, description);
		Assert.True(played.Frames.Take(framesWithoutTheEqualWrite.Frames.Count).SequenceEqual(framesWithoutTheEqualWrite.Frames), "the equal write moved the frames: " + description);
		Assert.Equal(TaskStatus.RanToCompletion, played.Status);
	}

	// A run that replaces another continues the chain's animations of the property, so its first change is not the chain's first change
	[Theory]
	[MemberData(nameof(AnimationsWithEveryReplacingRunAndTickerTiming))]
	public void Animate_HandlerSetsTheSameValueOnceInsideTheFirstChangeOfAReplacingRun_EndsAsDocumented(string animationName, ReplacingRun replacingRun, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var view = rig.View;
		var originalValue = rig.GetValue(property);
		var behavior = new AnimationBehavior { AnimationType = MatrixAnimations.Create(animation) };
		view.Behaviors.Add(behavior);
		var isWaitingForTheFirstChange = false;
		var nestedValue = double.NaN;
		var runTasks = new List<Task>();

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == property.PropertyName && isWaitingForTheFirstChange && rig.IsFiringAFrame)
			{
				isWaitingForTheFirstChange = false;
				nestedValue = rig.GetValue(property);
				view.SetValue(property, nestedValue);
			}
		};

		runTasks.Add(MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken));
		rig.PumpUntil(() => rig.FrameCount >= frameOfTheReplacingRun && rig.GetValue(property) != originalValue);
		isWaitingForTheFirstChange = true;

		if (replacingRun is ReplacingRun.RunOfTheSameAnimationStarted)
		{
			runTasks.Add(MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken));
		}
		else
		{
			behavior.AnimateCommand.Execute(TestContext.Current.CancellationToken);
		}

		rig.PumpUntil(() => runTasks.TrueForAll(runTask => runTask.IsCompleted) && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		// A keyframe animation ends the run it replaces first, so the replacing run starts a new chain
		var doesTheReplacingRunStartANewChain = MatrixAnimations.GetKind(animation) is not AnimatedPropertyKind.FadeScaleOrRotate;
		var endValue = rig.GetValue(property);
		var description = FormattableString.Invariant($"{animation}, {replacingRun}: wrote again {nestedValue}, end {endValue}, {rig.DescribeSync(property)}");
		Assert.False(double.IsNaN(nestedValue), "the handler never set the same value again: " + description);
		Assert.True(endValue == (doesTheReplacingRunStartANewChain ? originalValue : nestedValue), "the run ends as AnimationWriteContract.md L2 documents: " + description);
		Assert.True(rig.IsInSync(property), description);

		ApplyALaterStyle(view, property);
		rig.RunPostedWork();
		var hasTheLimitL2Shape = doesTheReplacingRunStartANewChain && rig.GetValue(property) == nestedValue && rig.GetPlatformValue(property) == endValue;
		Assert.True(rig.IsInSync(property) || hasTheLimitL2Shape, "after a later Style: " + rig.DescribeSync(property) + ": " + description);
		Assert.Empty(rig.EscapedExceptions);
	}

	static PlayedTranslation PlayATranslation(MatrixAnimation animation, ExternalTranslationWrite externalWrite, TickerTiming timing, bool shouldWriteTheValueAgain)
	{
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(timing);
		var view = rig.View;
		var originalValue = rig.GetValue(property);
		var source = new MatrixBindingSource { Value = originalValue };

		if (externalWrite is ExternalTranslationWrite.OneWaySourceChanges)
		{
			view.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.OneWay, source: source));
		}

		var externalWritesValue = MatrixValues.GetExternalWritesValue(property, originalValue);
		var frameOfTheWrite = -1;
		var nestedValue = double.NaN;
		var frames = new List<double>();

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != property.PropertyName)
			{
				return;
			}

			frames.Add(rig.GetValue(property));

			if (shouldWriteTheValueAgain && frameOfTheWrite >= 0 && double.IsNaN(nestedValue) && rig.IsFiringAFrame && rig.FrameCount >= frameOfTheWrite + framesFromTheExternalWriteToTheEqualWrite)
			{
				nestedValue = rig.GetValue(property);
				view.SetValue(property, nestedValue);
			}
		};

		var runTask = MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (frameOfTheWrite < 0 && rig.FrameCount >= frameOfTheExternalWrite && rig.GetValue(property) != originalValue)
			{
				frameOfTheWrite = rig.FrameCount;

				if (externalWrite is ExternalTranslationWrite.OneWaySourceChanges)
				{
					source.Value = externalWritesValue;
				}
				else
				{
					view.SetValue(property, externalWritesValue);
				}
			}
		});
		rig.PumpQuietFrames();

		var endValue = rig.GetValue(property);
		var isInSync = rig.IsInSync(property);
		var sync = rig.DescribeSync(property);
		ApplyALaterStyle(view, property);
		rig.RunPostedWork();

		return new PlayedTranslation(nestedValue, endValue, isInSync, sync, rig.IsInSync(property), rig.DescribeSync(property), frames, runTask.Status);
	}

	static MatrixBindingSource? ApplyTheStartingValue(Label view, BindableProperty property, StartingValue startingValue)
	{
		switch (startingValue)
		{
			case StartingValue.StyleSetter:
				view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLocalStartValue(property) } } };
				return null;

			case StartingValue.OneWayBinding:
				var source = new MatrixBindingSource { Value = (double)view.GetValue(property) };
				view.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.OneWay, source: source));
				return source;

			default:
				return null;
		}
	}

	static void ApplyALaterChange(Label view, MatrixBindingSource? source, BindableProperty property)
	{
		if (source is not null)
		{
			source.Value = MatrixValues.GetLaterValue(property);
		}
		else
		{
			view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterValue(property) } } };
		}
	}

	static void ApplyALaterStyle(Label view, BindableProperty property) =>
		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };

	static TheoryData<string, BindingChange, int, string> BuildBindingChangeRows()
	{
		var rows = new TheoryData<string, BindingChange, int, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var bindingChange in Enum.GetValues<BindingChange>())
			{
				foreach (var framesFromTheChangeToTheEqualWrite in new[] { 1, framesFromTheExternalWriteToTheEqualWrite })
				{
					foreach (var timing in Enum.GetValues<TickerTiming>())
					{
						rows.Add(animation.ToString(), bindingChange, framesFromTheChangeToTheEqualWrite, timing.ToString());
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, TDimension, string> BuildRows<TDimension>(IEnumerable<MatrixAnimation> animations, IEnumerable<TDimension> dimension)
	{
		var rows = new TheoryData<string, TDimension, string>();

		foreach (var animation in animations)
		{
			foreach (var value in dimension)
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(animation.ToString(), value, timing.ToString());
				}
			}
		}

		return rows;
	}

	sealed record PlayedTranslation(double NestedValue, double EndValue, bool IsInSync, string Sync, bool IsInSyncAfterALaterStyle, string SyncAfterALaterStyle, IReadOnlyList<double> Frames, TaskStatus Status);

	sealed class ItemThatRaisesNoPropertyChanged
	{
		public double Value { get; set; }
	}
}