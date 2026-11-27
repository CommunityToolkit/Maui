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

		var readSource = SetUp(view, property, answeringSource, setup, originalValue);
		var readShadowsSource = SetUp(shadow, property, answeringSource, setup, originalValue);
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

			if (!hasTheOtherWriterWritten && rig.FrameCount >= frameOfTheOtherWrite && rig.GetValue(property) != originalValue)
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

		var description = FormattableString.Invariant($"{animation}, {answeringSource}, {setup}, {ending}: original {originalValue}, value before the answers {valueBeforeTheAnswers}, {rig.DescribeSync(property)}, source {readSource()} (shadow {shadow.GetValue(property)}, its source {readShadowsSource()}), {runTask.Status}");
		Assert.True(hasTheOtherWriterWritten, description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.GetValue(property).Equals(convertBack(valueBeforeTheAnswers)), "the run ends at the answer to the value from before the answers: " + description);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);
		Assert.True(readSource().Equals(convertBack(rig.GetValue(property))), "P0-b at the end: " + description);

		var laterStyleValue = MatrixValues.GetLaterStyleValue(property);
		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = laterStyleValue } } };
		shadow.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = laterStyleValue } } };
		rig.RunPostedWork();

		// .NET MAUI shows the same value without a PropertyChanged without any run when the binding's answer ranks above the app's or the VisualState's value (M3)
		var hasTheShadowTheSameDesync = (double)shadow.GetValue(property) != shadowsLastNotifiedValue && rig.GetValue(property) == (double)shadow.GetValue(property) && rig.GetLastNotifiedValue(property) == shadowsLastNotifiedValue;
		Assert.True(rig.IsInSync(property) || hasTheShadowTheSameDesync, "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);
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

	static Func<double> SetUp(Label target, BindableProperty property, AnsweringSource answeringSource, Setup setup, double originalValue)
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
				target.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay, new RoundingBackConverter(), source: roundingSource));
				readSource = () => roundingSource.Value;
				break;

			case AnsweringSource.IntViewModel:
				var intViewModel = new IntViewModel { Value = (int)originalValue };
				target.SetBinding(property, new Binding(nameof(IntViewModel.Value), BindingMode.TwoWay, source: intViewModel));
				readSource = () => intViewModel.Value;
				break;

			case AnsweringSource.ViewModelThatClampsAndIgnoresUnchangedValues:
				var clampingViewModel = new ClampingViewModel(property, originalValue) { Value = originalValue };
				target.SetBinding(property, new Binding(nameof(ClampingViewModel.Value), BindingMode.TwoWay, source: clampingViewModel));
				readSource = () => clampingViewModel.Value;
				break;

			case AnsweringSource.ConverterThatRoundsToHundredths:
				var hundredthsSource = new MatrixBindingSource { Value = originalValue };
				target.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay, new HundredthsConverter(property), source: hundredthsSource));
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

	// A view model that keeps its value within limits, as a zoom level or an offset often is, and ignores a value that leaves it unchanged
	sealed class ClampingViewModel(BindableProperty property, double originalValue) : INotifyPropertyChanged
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
					return;
				}

				field = clampedValue;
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
	sealed class HundredthsConverter(BindableProperty property) : IValueConverter
	{
		public static double Round(BindableProperty property, double value) => MatrixValues.GetGridStep(property) < 0.5 ? Math.Round(value, 2) : Math.Round(value);

		public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value;

		public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is double number ? Round(property, number) : value;
	}
}