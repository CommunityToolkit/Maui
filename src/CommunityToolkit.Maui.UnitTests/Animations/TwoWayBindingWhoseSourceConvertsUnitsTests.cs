using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// A source that stores another unit sends the run's value back one rounding step off, which is still the run's own value (AnimationWriteContract.md, External write)
public class TwoWayBindingWhoseSourceConvertsUnitsTests : BaseAnimationTest
{
	const double endTolerance = 1e-9;
	const int frameOfTheCancel = 7;

	// Values with many significant digits rarely survive a unit conversion and back exactly; the first that meets round-off in the run is the row's start
	static readonly double[] startValueScales = [1.0123456789, 1.0987654321, 1.0555555555, 0.9876543211, 0.9333333333, 1.0271828183];

	public enum UnitConversion
	{
		TurnsViewModel,
		PercentConverter,
		RadiansViewModel,
	}

	public enum RunEnd
	{
		NaturalEnd,
		TokenCancelledBetweenFrames,
	}

	public static TheoryData<string, UnitConversion, RunEnd, string> AnimationsWithEveryConversionEndAndTickerTiming { get; } = BuildAnimationsWithEveryConversionEndAndTickerTiming();

	[Theory]
	[MemberData(nameof(AnimationsWithEveryConversionEndAndTickerTiming))]
	public void Animate_TwoWayBindingWhoseSourceConvertsUnits_EndsAtTheOriginalValue(string animationName, UnitConversion conversion, RunEnd runEnd, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var run = startValueScales.Select(scale => Play(animation, conversion, runEnd, timing, scale)).FirstOrDefault(played => played.CountOfInexactRoundTrips > 0);

		Assert.True(run is not null, FormattableString.Invariant($"{animation} with a {conversion}, {runEnd}: no start value met round-off"));
		var description = FormattableString.Invariant($"{animation} with a {conversion}, {runEnd}: original {run.OriginalValue}, {run.Sync}, source holds {run.StoredValue} (ConvertBack of the view {run.ConvertedBackEndValue}), inexact round trips {run.CountOfInexactRoundTrips}, {run.Status}");
		Assert.True(Math.Abs(run.EndValue - run.OriginalValue) <= endTolerance, "a run that nothing else wrote returns to the original value: " + description);
		Assert.True(Math.Abs(run.StoredValue - run.ConvertedBackEndValue) <= endTolerance, "the source holds the value the view shows: " + description);
		Assert.True(run.IsInSync, description);
		Assert.Equal(runEnd is RunEnd.NaturalEnd ? TaskStatus.RanToCompletion : TaskStatus.Canceled, run.Status);
		Assert.Empty(run.EscapedExceptions);
	}

	static PlayedRun Play(MatrixAnimation animation, UnitConversion conversion, RunEnd runEnd, TickerTiming timing, double startValueScale)
	{
		using var rig = new ManualFrameRig(timing);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var source = new UnitConvertingSource(conversion, rig.GetValue(property) * startValueScale);
		rig.View.SetBinding(property, CreateBinding(source, conversion));
		var originalValue = rig.GetValue(property);
		source.CountOfInexactRoundTrips = 0;
		using var cancellation = new CancellationTokenSource();

		var runTask = MatrixAnimations.Create(animation).Animate(rig.View, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0, () =>
		{
			if (runEnd is RunEnd.TokenCancelledBetweenFrames && rig.FrameCount >= frameOfTheCancel)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var endValue = rig.GetValue(property);

		return new PlayedRun(originalValue, endValue, source.StoredValue, source.ConvertBack(endValue), source.CountOfInexactRoundTrips, rig.IsInSync(property), rig.DescribeSync(property), runTask.Status, [.. rig.EscapedExceptions]);
	}

	static Binding CreateBinding(UnitConvertingSource source, UnitConversion conversion) => conversion is UnitConversion.PercentConverter
		? new Binding(nameof(UnitConvertingSource.StoredValue), BindingMode.TwoWay, new PercentConverter(source), source: source)
		: new Binding(nameof(UnitConvertingSource.Value), BindingMode.TwoWay, source: source);

	static TheoryData<string, UnitConversion, RunEnd, string> BuildAnimationsWithEveryConversionEndAndTickerTiming()
	{
		var rows = new TheoryData<string, UnitConversion, RunEnd, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var conversion in Enum.GetValues<UnitConversion>())
			{
				foreach (var runEnd in Enum.GetValues<RunEnd>())
				{
					foreach (var timing in Enum.GetValues<TickerTiming>())
					{
						rows.Add(animation.ToString(), conversion, runEnd, timing.ToString());
					}
				}
			}
		}

		return rows;
	}

	// Stores the view's value in another unit, as a view model in turns or radians does, or as the percent a converter hands it
	sealed class UnitConvertingSource : INotifyPropertyChanged
	{
		readonly UnitConversion conversion;

		public UnitConvertingSource(UnitConversion conversion, double value)
		{
			this.conversion = conversion;
			StoredValue = ConvertBack(value);
		}

		public event PropertyChangedEventHandler? PropertyChanged;

		public int CountOfInexactRoundTrips { get; set; }

		public double StoredValue
		{
			get;
			set
			{
				if (field.Equals(value))
				{
					return;
				}

				field = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(conversion is UnitConversion.PercentConverter ? nameof(StoredValue) : nameof(Value)));
			}
		}

		public double Value
		{
			get => Convert(StoredValue);
			set
			{
				CountTheRoundTripOf(value);
				StoredValue = ConvertBack(value);
			}
		}

		public double Convert(double storedValue) => conversion switch
		{
			UnitConversion.TurnsViewModel => storedValue * 360,
			UnitConversion.PercentConverter => storedValue / 100,
			_ => storedValue * 180 / Math.PI
		};

		public double ConvertBack(double value) => conversion switch
		{
			UnitConversion.TurnsViewModel => value / 360,
			UnitConversion.PercentConverter => value * 100,
			_ => value * Math.PI / 180
		};

		public void CountTheRoundTripOf(double value)
		{
			if (Convert(ConvertBack(value)) != value)
			{
				CountOfInexactRoundTrips++;
			}
		}
	}

	sealed class PercentConverter(UnitConvertingSource source) : IValueConverter
	{
		public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is double percent ? source.Convert(percent) : value;

		public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
		{
			if (value is not double number)
			{
				return value;
			}

			source.CountTheRoundTripOf(number);

			return source.ConvertBack(number);
		}
	}

	sealed record PlayedRun(double OriginalValue, double EndValue, double StoredValue, double ConvertedBackEndValue, int CountOfInexactRoundTrips, bool IsInSync, string Sync, TaskStatus Status, IReadOnlyList<Exception> EscapedExceptions);
}