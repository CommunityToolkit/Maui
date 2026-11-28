using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// A write inside the run's write within round-off of the frame is classified like an equal write (AnimationWriteContract.md L2), so one external write never turns a converting source's write-backs into external values
public class RoundOffWriteInsideAFrameTests : BaseAnimationTest
{
	const int frameOfTheWrite = 3;
	const int frameOfTheCancel = 6;

	public enum WriteInsideAFrame
	{
		AppWritesALocalValue,
		VisualStateEntered,
		SourceChanges,
	}

	public enum Ending
	{
		NaturalEnd,
		TokenCancelledBetweenFrames,
	}

	public enum RoundOffNestedWrite
	{
		OnceInsideFrame3,
		OnceInsideTheFirstChange,
		ViewModelInPixelsThatWritesBackARoundTripThatDiffers,
	}

	public enum StartingValue
	{
		LocalValue,
		OneWayBinding,
		StyleSetter,
		TwoWayBinding,
	}

	public static TheoryData<string, WriteInsideAFrame, Ending, string> AnimationsWithEveryWriteEndingAndTickerTiming { get; } = BuildConvertingSourceRows();

	public static TheoryData<string, RoundOffNestedWrite, StartingValue, string> AnimationsWithEveryRoundOffWriteStartAndTickerTiming { get; } = BuildRowsOfRoundOffWrites();

	[Theory]
	[MemberData(nameof(AnimationsWithEveryWriteEndingAndTickerTiming))]
	public void Animate_TwoWaySourceThatConvertsUnitsWithOneWriteInsideAFrame_EndsAtThatWritesValue(string animationName, WriteInsideAFrame write, Ending ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = rig.GetValue(property);
		var source = BindToASourceThatConvertsUnits(view, property, originalValue);
		using var cancellation = new CancellationTokenSource();
		var hasWritten = false;

		// Without the run, the same write over the same source shows the value the external write leaves
		var shadow = new Label();
		var shadowSource = BindToASourceThatConvertsUnits(shadow, property, originalValue);
		var shadowsLastNotifiedValue = (double)shadow.GetValue(property);
		shadow.PropertyChanged += (_, e) => shadowsLastNotifiedValue = e.PropertyName == property.PropertyName ? (double)shadow.GetValue(property) : shadowsLastNotifiedValue;
		ApplyTheWrite(shadow, shadowSource, property, originalValue, write);
		var externalWritesValue = (double)shadow.GetValue(property);

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != property.PropertyName || hasWritten || !rig.IsFiringAFrame || rig.FrameCount < frameOfTheWrite || rig.GetValue(property) == originalValue)
			{
				return;
			}

			hasWritten = true;
			ApplyTheWrite(view, source, property, originalValue, write);
		};

		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (ending is Ending.TokenCancelledBetweenFrames && hasWritten && rig.FrameCount >= frameOfTheCancel && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation}, {write} inside frame {frameOfTheWrite}, {ending}: {runTask.Status}, {rig.DescribeSync(property)}, source {source.Value}, the external write's value {externalWritesValue}");
		Assert.True(hasWritten, "the write never came: " + description);
		Assert.True(rig.GetValue(property) == externalWritesValue, "P2-external-write: " + description);
		Assert.True(rig.IsInSync(property), description);
		AssertTheSourceHoldsTheConvertedValue(source, rig.GetValue(property), description);

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		shadow.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();

		// The source's round trip ranks above the app's local value, so without any run a later Style shows that local value without a PropertyChanged too (M3)
		var hasTheShadowTheSameDesync = (double)shadow.GetValue(property) != shadowsLastNotifiedValue && rig.GetValue(property) == (double)shadow.GetValue(property) && rig.GetLastNotifiedValue(property) == shadowsLastNotifiedValue;
		Assert.True(rig.IsInSync(property) || hasTheShadowTheSameDesync, "after a later Style: " + rig.DescribeSync(property));

		source.Value = MatrixValues.GetLaterValue(property);
		rig.RunPostedWork();
		Assert.True(rig.IsInSync(property), "after a later source change: " + rig.DescribeSync(property));
		AssertTheSourceHoldsTheConvertedValue(source, rig.GetValue(property), description);
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[MemberData(nameof(AnimationsWithEveryRoundOffWriteStartAndTickerTiming))]
	public void Animate_HandlerThatSetsAFrameOneRoundingStepOff_EndsAsDocumented(string animationName, RoundOffNestedWrite nestedWrite, StartingValue startingValue, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		// A local value under a TwoWay binding would show at a later Style without any run, since the binding's value ranks above it (M3)
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: startingValue is StartingValue.LocalValue);
		var view = rig.View;

		if (startingValue is StartingValue.StyleSetter)
		{
			view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLocalStartValue(property) } } };
		}

		var source = startingValue is StartingValue.OneWayBinding or StartingValue.TwoWayBinding ? new MatrixBindingSource { Value = MatrixValues.GetLocalStartValue(property) } : null;

		if (source is not null)
		{
			view.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), startingValue is StartingValue.TwoWayBinding ? BindingMode.TwoWay : BindingMode.OneWay, source: source));
		}

		var originalValue = rig.GetValue(property);

		var nestedWrites = new List<double>();
		var wasTheFirstNestedWriteInsideTheFirstChange = false;
		var hasTheRunChangedTheValue = false;
		var viewModelPixels = originalValue * MatrixValues.PixelsPerUnit;

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != property.PropertyName || !rig.IsFiringAFrame)
			{
				return;
			}

			var value = rig.GetValue(property);
			var isTheFirstChange = !hasTheRunChangedTheValue && value != originalValue;
			hasTheRunChangedTheValue |= value != originalValue;
			double? valueSetInsideTheFrame = nestedWrite switch
			{
				RoundOffNestedWrite.OnceInsideFrame3 when nestedWrites.Count is 0 && rig.FrameCount >= frameOfTheWrite && value != originalValue => OneRoundingStepFrom(value),
				RoundOffNestedWrite.OnceInsideTheFirstChange when nestedWrites.Count is 0 && isTheFirstChange => OneRoundingStepFrom(value),
				RoundOffNestedWrite.ViewModelInPixelsThatWritesBackARoundTripThatDiffers => GetTheRoundTripThatDiffers(value, ref viewModelPixels),
				_ => null
			};

			if (valueSetInsideTheFrame is double nestedValue)
			{
				wasTheFirstNestedWriteInsideTheFirstChange |= nestedWrites.Count is 0 && isTheFirstChange;
				nestedWrites.Add(nestedValue);
				view.SetValue(property, nestedValue);
			}
		};

		var runTask = MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var endValue = rig.GetValue(property);
		var isTheNestedWriteTheAnimationsOwn = MatrixValues.IsTranslation(property) || startingValue is StartingValue.TwoWayBinding || (nestedWrites.Count is 1 && wasTheFirstNestedWriteInsideTheFirstChange);
		var description = FormattableString.Invariant($"{animation}, {nestedWrite} over a {startingValue}: nested writes {string.Join(", ", nestedWrites)}, original {originalValue}, end {endValue}, {rig.DescribeSync(property)}, {runTask.Status}");
		Assert.True(nestedWrites.Count > 0, "the handler never wrote inside a frame: " + description);
		Assert.True(endValue == (isTheNestedWriteTheAnimationsOwn ? originalValue : nestedWrites[^1]), "the run ends as AnimationWriteContract.md L2 documents: " + description);
		Assert.True(rig.IsInSync(property), description);
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);

		if (startingValue is StartingValue.TwoWayBinding)
		{
			Assert.True(source?.Value == endValue, "P0-b: " + description);
		}

		ApplyALaterChange(view, source, property, startingValue);
		rig.RunPostedWork();
		AssertInSyncOrTheLimitL2Shape(rig, property, nestedWrites[^1], endValue, isTheNestedWriteTheAnimationsOwn, "after a later change of the starting value source: " + description);

		var platformValueBeforeTheLaterStyle = rig.GetPlatformValue(property);
		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterLocalValue(property) } } };
		rig.RunPostedWork();
		AssertInSyncOrTheLimitL2Shape(rig, property, nestedWrites[^1], platformValueBeforeTheLaterStyle, isTheNestedWriteTheAnimationsOwn, "after a later Style: " + description);
		Assert.Empty(rig.EscapedExceptions);
	}

	// Limit L2: a nested write that counted as the run's own is still a real local value, which a later lower write can show while the platform view keeps the value it showed before
	static void AssertInSyncOrTheLimitL2Shape(ManualFrameRig rig, BindableProperty property, double nestedValue, double platformValueBefore, bool isTheNestedWriteTheAnimationsOwn, string description)
	{
		var hasTheLimitL2Shape = isTheNestedWriteTheAnimationsOwn && rig.GetValue(property) == nestedValue && rig.GetPlatformValue(property) == platformValueBefore;
		Assert.True(rig.IsInSync(property) || hasTheLimitL2Shape, rig.DescribeSync(property) + ": " + description);
	}

	static void ApplyALaterChange(Label view, MatrixBindingSource? source, BindableProperty property, StartingValue startingValue)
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

	static MatrixBindingSource BindToASourceThatConvertsUnits(Label target, BindableProperty property, double value)
	{
		var source = new MatrixBindingSource { UnitsPerValue = MatrixValues.PixelsPerUnit, Value = value };
		target.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay, source: source));
		AddAStateWithASetter(target, property);

		return source;
	}

	static void ApplyTheWrite(Label target, MatrixBindingSource source, BindableProperty property, double originalValue, WriteInsideAFrame write)
	{
		switch (write)
		{
			case WriteInsideAFrame.AppWritesALocalValue:
				target.SetValue(property, MatrixValues.GetExternalWritesValue(property, originalValue));
				break;
			case WriteInsideAFrame.VisualStateEntered:
				VisualStateManager.GoToState(target, MatrixValues.StateEnteredByTheExternalWrite);
				break;
			case WriteInsideAFrame.SourceChanges:
				source.Value = MatrixValues.GetExternalWritesValue(property, originalValue);
				break;
		}
	}

	static double OneRoundingStepFrom(double value) => value + (1e-13 * Math.Max(1, Math.Abs(value)));

	// A view model that stores pixels and mirrors the view by hand, writing back only a round trip that changed the value
	static double? GetTheRoundTripThatDiffers(double value, ref double viewModelPixels)
	{
		var pixels = value * MatrixValues.PixelsPerUnit;

		if (pixels == viewModelPixels)
		{
			return null;
		}

		viewModelPixels = pixels;
		var roundTrip = pixels / MatrixValues.PixelsPerUnit;

		return roundTrip == value ? null : roundTrip;
	}

	static void AssertTheSourceHoldsTheConvertedValue(MatrixBindingSource source, double viewValue, string description)
	{
		var expected = viewValue * MatrixValues.PixelsPerUnit / MatrixValues.PixelsPerUnit;
		Assert.True(source.Value == expected, FormattableString.Invariant($"P0-b: the source holds {source.Value}, expected {expected}: {description}"));
	}

	static void AddAStateWithASetter(VisualElement view, BindableProperty property)
	{
		var enteredByTheExternalWrite = new VisualState { Name = MatrixValues.StateEnteredByTheExternalWrite };
		enteredByTheExternalWrite.Setters.Add(new Setter { Property = property, Value = MatrixValues.GetEnteredStateValue(property) });
		VisualStateManager.SetVisualStateGroups(view, [new VisualStateGroup { Name = "CommonStates", States = { new VisualState { Name = MatrixValues.NormalState }, enteredByTheExternalWrite } }]);
		VisualStateManager.GoToState(view, MatrixValues.NormalState);
	}

	static TheoryData<string, WriteInsideAFrame, Ending, string> BuildConvertingSourceRows()
	{
		var rows = new TheoryData<string, WriteInsideAFrame, Ending, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var write in Enum.GetValues<WriteInsideAFrame>())
			{
				foreach (var ending in Enum.GetValues<Ending>())
				{
					foreach (var timing in Enum.GetValues<TickerTiming>())
					{
						rows.Add(animation.ToString(), write, ending, timing.ToString());
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, RoundOffNestedWrite, StartingValue, string> BuildRowsOfRoundOffWrites()
	{
		var rows = new TheoryData<string, RoundOffNestedWrite, StartingValue, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var nestedWrite in Enum.GetValues<RoundOffNestedWrite>())
			{
				foreach (var startingValue in Enum.GetValues<StartingValue>())
				{
					foreach (var timing in Enum.GetValues<TickerTiming>())
					{
						rows.Add(animation.ToString(), nestedWrite, startingValue, timing.ToString());
					}
				}
			}
		}

		return rows;
	}
}