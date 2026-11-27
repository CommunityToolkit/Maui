using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// A TwoWay binding whose source converts each value, or a handler that answers each frame, answers every changed value with another value. The run then ends with an end
// write of the value from before those answers, and whatever answers that end write is the end (AnimationWriteContract.md, Other writer)
public class WriterThatAnswersEveryValueTests : BaseAnimationTest
{
	const int frameOfTheOtherWrite = 3;
	const int frameOfTheCancellation = 7;

	public enum AnsweringSource
	{
		ConverterThatRoundsToWholeNumbers,
		IntViewModel,
		ViewModelThatClampsAndIgnoresUnchangedValues,
		ConverterThatRoundsToHundredths,
		PlainSource,
	}

	public enum Setup
	{
		LocalValueSetBeforeTheBinding,
		LocalValueSetAfterTheBinding,
		AppWritesALocalValueBetweenFrames,
		VisualStateEnteredBetweenFrames,
	}

	public enum Ending
	{
		NaturalEnd,
		TokenCancelledBetweenFrames,
	}

	public enum HandlerEnding
	{
		NaturalEnd,
		TokenCancelledBetweenFrames,
		TokenCancelledInsideAFramesPropertyChanged,
	}

	public static TheoryData<string, AnsweringSource, Setup, Ending, string> SourceRows { get; } = BuildSourceRows();

	public static TheoryData<string, HandlerEnding, string> HandlerRows { get; } = BuildHandlerRows();

	[Theory]
	[MemberData(nameof(SourceRows))]
	public void Animate_TwoWayBindingWhoseSourceAnswersEveryValue_EndsAtItsAnswerToTheValueFromBeforeItsAnswers(string animationName, AnsweringSource answeringSource, Setup setup, Ending ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var shadow = new Label();
		var originalValue = GetAFixedValueOf(answeringSource, property, MatrixValues.GetLocalStartValue(property));
		var convertBack = GetConvertBack(answeringSource, property, originalValue);
		var shadowsLastNotifiedValue = double.NaN;
		shadow.PropertyChanged += (_, e) => shadowsLastNotifiedValue = e.PropertyName == property.PropertyName ? (double)shadow.GetValue(property) : shadowsLastNotifiedValue;

		var answersToTheRunsFrames = new AnswerLog(() => rig.IsFiringAFrame);
		var readSource = SetUp(view, property, answeringSource, setup, originalValue, answersToTheRunsFrames);
		var readShadowsSource = SetUp(shadow, property, answeringSource, setup, originalValue, new AnswerLog(() => false));
		shadowsLastNotifiedValue = (double)shadow.GetValue(property);
		var valueBeforeTheAnswers = rig.GetValue(property);
		var hasTheOtherWriterWritten = setup is Setup.LocalValueSetBeforeTheBinding or Setup.LocalValueSetAfterTheBinding;

		using var cancellation = new CancellationTokenSource();
		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (runTask.IsCompleted)
			{
				return;
			}

			// A source that rounds to whole numbers holds a scale or an opacity at its original value between frames, so the other writer does not wait for a change
			if (!hasTheOtherWriterWritten && rig.FrameCount >= frameOfTheOtherWrite)
			{
				hasTheOtherWriterWritten = true;
				WriteAsTheOtherWriter(view, property, setup);
				WriteAsTheOtherWriter(shadow, property, setup);
				rig.RunPostedWork();
				valueBeforeTheAnswers = rig.GetValue(property);
			}

			if (ending is Ending.TokenCancelledBetweenFrames && rig.FrameCount >= frameOfTheCancellation && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var doesTheSourceAnswerEveryValue = answersToTheRunsFrames.HasAnsweredTwoChangedValuesInARowWithAnotherValue;
		var endValue = rig.GetValue(property);
		var description = FormattableString.Invariant($"{animation}, {answeringSource}, {setup}, {ending}: original {originalValue}, value before the answers {valueBeforeTheAnswers}, answers every value {doesTheSourceAnswerEveryValue}, {rig.DescribeSync(property)}, source {readSource()} (shadow {shadow.GetValue(property)}, its source {readShadowsSource()}), {runTask.Status}");
		Assert.True(hasTheOtherWriterWritten, description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);
		Assert.True(readSource().Equals(convertBack(endValue)), "P0-b at the end: " + description);

		if (doesTheSourceAnswerEveryValue)
		{
			Assert.True(endValue.Equals(convertBack(valueBeforeTheAnswers)), "the run ends at the answer to the value from before the answers: " + description);
		}

		var laterStyleValue = MatrixValues.GetLaterStyleValue(property);
		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = laterStyleValue } } };
		shadow.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = laterStyleValue } } };
		rig.RunPostedWork();

		// .NET MAUI shows the same value without a PropertyChanged without any run when the binding's answer ranks above the app's or the VisualState's value (M3)
		var hasTheShadowTheSameDesync = (double)shadow.GetValue(property) != shadowsLastNotifiedValue && rig.GetValue(property) == (double)shadow.GetValue(property) && rig.GetLastNotifiedValue(property) == shadowsLastNotifiedValue;

		// Limit L10: an answer that the next changed value does not repeat counts as a one-time answer, which the run ends at, and the binding keeps it above the value under it
		var hasTheLimitL10Shape = !doesTheSourceAnswerEveryValue && rig.GetValue(property) == (double)shadow.GetValue(property) && rig.GetPlatformValue(property) == endValue;
		Assert.True(rig.IsInSync(property) || hasTheShadowTheSameDesync || hasTheLimitL10Shape, "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);
	}

	// A handler that answers every value, also with the value the frame already holds, answers the run's end write too
	[Theory]
	[MemberData(nameof(HandlerRows))]
	public void Animate_HandlerThatAnswersEveryValue_EndsAtItsAnswerToTheOriginalValue(string animationName, HandlerEnding ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var view = rig.View;
		var originalValue = rig.GetValue(property);
		var gridStep = MatrixValues.GetGridStep(property);
		var answers = 0;
		using var cancellation = new CancellationTokenSource();

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != property.PropertyName)
			{
				return;
			}

			answers++;
			view.SetValue(property, SnapToTheGrid(rig.GetValue(property), gridStep));

			if (ending is HandlerEnding.TokenCancelledInsideAFramesPropertyChanged && rig.IsFiringAFrame && rig.FrameCount >= frameOfTheCancellation && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		};

		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (ending is HandlerEnding.TokenCancelledBetweenFrames && !runTask.IsCompleted && rig.FrameCount >= frameOfTheCancellation && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation}, {ending}: original {originalValue}, grid {gridStep}, answers {answers}, {rig.DescribeSync(property)}, {runTask.Status}");
		Assert.True(answers > 2, description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.GetValue(property).Equals(SnapToTheGrid(originalValue, gridStep)), "the run ends at the handler's answer to the original value: " + description);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();
		Assert.True(rig.IsInSync(property), "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);
	}

	static double SnapToTheGrid(double value, double gridStep) => Math.Round(value / gridStep) * gridStep;

	// The rows start from a value that the source keeps as it is, so without the run the source and the view agree
	static double GetAFixedValueOf(AnsweringSource answeringSource, BindableProperty property, double value) => answeringSource is AnsweringSource.ConverterThatRoundsToWholeNumbers or AnsweringSource.IntViewModel
		? Math.Round(value)
		: value;

	static Func<double, double> GetConvertBack(AnsweringSource answeringSource, BindableProperty property, double originalValue) => answeringSource switch
	{
		AnsweringSource.ConverterThatRoundsToWholeNumbers => Math.Round,
		AnsweringSource.IntViewModel => value => (int)Math.Round(value, MidpointRounding.ToEven),
		AnsweringSource.ViewModelThatClampsAndIgnoresUnchangedValues => value => ClampingViewModel.Clamp(property, originalValue, value),
		AnsweringSource.ConverterThatRoundsToHundredths => value => HundredthsConverter.Round(property, value),
		_ => value => value
	};

	static Func<double> SetUp(Label target, BindableProperty property, AnsweringSource answeringSource, Setup setup, double originalValue, AnswerLog answerLog)
	{
		if (setup is Setup.LocalValueSetBeforeTheBinding)
		{
			target.SetValue(property, originalValue);
		}

		if (setup is Setup.VisualStateEnteredBetweenFrames)
		{
			var selected = new VisualState { Name = MatrixValues.StateTheWriterEnters };
			selected.Setters.Add(new Setter { Property = property, Value = GetAFixedValueOf(answeringSource, property, MatrixValues.GetEnteredStateValue(property)) });
			VisualStateManager.SetVisualStateGroups(target, [new VisualStateGroup { Name = "CommonStates", States = { new VisualState { Name = MatrixValues.NormalState }, selected } }]);
			VisualStateManager.GoToState(target, MatrixValues.NormalState);
		}

		Func<double> readSource;

		switch (answeringSource)
		{
			case AnsweringSource.ConverterThatRoundsToWholeNumbers:
				var roundingSource = new MatrixBindingSource { Value = originalValue };
				target.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay, new LoggingConverter(Math.Round, answerLog), source: roundingSource));
				readSource = () => roundingSource.Value;
				break;

			// .NET MAUI converts the double to an int the same way, rounding a midpoint to even
			case AnsweringSource.IntViewModel:
				var intViewModel = new IntViewModel { Value = (int)originalValue };
				target.SetBinding(property, new Binding(nameof(IntViewModel.Value), BindingMode.TwoWay, new LoggingConverter(value => Math.Round(value, MidpointRounding.ToEven), answerLog, value => (int)value), source: intViewModel));
				readSource = () => intViewModel.Value;
				break;

			case AnsweringSource.ViewModelThatClampsAndIgnoresUnchangedValues:
				var clampingViewModel = new ClampingViewModel(property, originalValue, answerLog) { Value = originalValue };
				target.SetBinding(property, new Binding(nameof(ClampingViewModel.Value), BindingMode.TwoWay, source: clampingViewModel));
				readSource = () => clampingViewModel.Value;
				break;

			case AnsweringSource.ConverterThatRoundsToHundredths:
				var hundredthsSource = new MatrixBindingSource { Value = originalValue };
				target.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay, new LoggingConverter(value => HundredthsConverter.Round(property, value), answerLog), source: hundredthsSource));
				readSource = () => hundredthsSource.Value;
				break;

			default:
				var plainSource = new MatrixBindingSource { Value = originalValue };
				target.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay, source: plainSource));
				readSource = () => plainSource.Value;
				break;
		}

		if (setup is Setup.LocalValueSetAfterTheBinding)
		{
			target.SetValue(property, originalValue);
		}

		return readSource;
	}

	static void WriteAsTheOtherWriter(Label target, BindableProperty property, Setup setup)
	{
		if (setup is Setup.VisualStateEnteredBetweenFrames)
		{
			VisualStateManager.GoToState(target, MatrixValues.StateTheWriterEnters);
		}
		else
		{
			target.SetValue(property, MatrixValues.GetOtherWritersValue(property, MatrixValues.GetLocalStartValue(property)));
		}
	}

	static TheoryData<string, AnsweringSource, Setup, Ending, string> BuildSourceRows()
	{
		var rows = new TheoryData<string, AnsweringSource, Setup, Ending, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var answeringSource in Enum.GetValues<AnsweringSource>())
			{
				foreach (var setup in Enum.GetValues<Setup>())
				{
					foreach (var ending in Enum.GetValues<Ending>())
					{
						foreach (var timing in Enum.GetValues<TickerTiming>())
						{
							rows.Add(animation.ToString(), answeringSource, setup, ending, timing.ToString());
						}
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, HandlerEnding, string> BuildHandlerRows()
	{
		var rows = new TheoryData<string, HandlerEnding, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var ending in Enum.GetValues<HandlerEnding>())
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(animation.ToString(), ending, timing.ToString());
				}
			}
		}

		return rows;
	}

	sealed class IntViewModel : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public int Value
		{
			get;
			set
			{
				field = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
			}
		}
	}

	// What the source answered to each value the run's frames pushed into it, with no answer when it raised no PropertyChanged
	sealed class AnswerLog(Func<bool> isAFrameFiring)
	{
		readonly List<(double Pushed, double? Answered)> answers = [];

		public bool HasAnsweredTwoChangedValuesInARowWithAnotherValue => answers.Zip(answers.Skip(1)).Any(pair => IsAnotherValue(pair.First) && IsAnotherValue(pair.Second));

		public void Record(double pushed, double? answered)
		{
			if (isAFrameFiring())
			{
				answers.Add((pushed, answered));
			}
		}

		static bool IsAnotherValue((double Pushed, double? Answered) answer) => answer.Answered is double answered && !MatrixValues.AreEqualUpToRoundOff(answered, answer.Pushed);
	}

	// The source raises PropertyChanged for every value it is given, so it answers each one with the value it converts it to
	sealed class LoggingConverter(Func<double, double> convertBack, AnswerLog answerLog, Func<double, object>? toTheSourcesType = null) : IValueConverter
	{
		public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is int number ? (double)number : value;

		public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
		{
			if (value is not double number)
			{
				return value;
			}

			var answer = convertBack(number);
			answerLog.Record(number, answer);

			return toTheSourcesType is null ? answer : toTheSourcesType(answer);
		}
	}

	// A view model that keeps its value within limits, as a zoom level or an offset often is, and ignores a value that leaves it unchanged
	sealed class ClampingViewModel(BindableProperty property, double originalValue, AnswerLog answerLog) : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public double Value
		{
			get;
			set
			{
				var clampedValue = Clamp(property, originalValue, value);

				if (clampedValue.Equals(field))
				{
					answerLog.Record(value, null);
					return;
				}

				field = clampedValue;
				answerLog.Record(value, clampedValue);
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
			}
		}

		// Wide enough for the other writer's value and narrower than the run's frames on the other side
		public static double Clamp(BindableProperty property, double originalValue, double value)
		{
			var span = Math.Abs(MatrixValues.GetOtherWritersValue(property, MatrixValues.GetLocalStartValue(property)) - originalValue) + 1;

			return Math.Clamp(value, originalValue - span, originalValue + (span / 4));
		}
	}

	// Stores hundredths of a unit, or whole degrees and units for rotations and translations, as a slider bound to a view model often does
	static class HundredthsConverter
	{
		public static double Round(BindableProperty property, double value) => MatrixValues.GetGridStep(property) < 0.5 ? Math.Round(value, 2) : Math.Round(value);
	}
}