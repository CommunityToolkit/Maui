using System.Globalization;
using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// .NET MAUI clamps Opacity to 0..1, so a fade frame outside that range shows another value than the one written (AnimationWriteContract.md M11)
public class OpacityOutsideZeroToOneTests : BaseAnimationTest
{
	const double laterSourceValue = 0.35;
	const double laterStyleValue = 0.15;

	public enum FadeEasing
	{
		SpringOut,
		SpringIn,
		Linear,
	}

	public enum StartingValue
	{
		LocalValue,
		OneWayBinding,
		TwoWayBinding,
		TwoWayBindingToAPercent,
	}

	public enum Starter
	{
		Animate,
		AnimationBehavior,
	}

	public static TheoryData<double, double, FadeEasing, StartingValue, Starter, string> FadesThatLeaveZeroToOne { get; } = BuildRows();

	// Nothing but the run wrote Opacity, so it ends at its original value with every value source as found, as two FadeToAsync calls did in v17.0.0
	[Theory]
	[MemberData(nameof(FadesThatLeaveZeroToOne))]
	public void Animate_FadeWhoseFramesLeaveZeroToOne_EndsAtTheOriginalOpacity(double originalOpacity, double targetOpacity, FadeEasing fadeEasing, StartingValue startingValue, Starter starter, string tickerTimingName)
	{
		// No local value under a binding: a later Style would show it without any run, since a TwoWay binding's value ranks above a local value (M3)
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var property = VisualElement.OpacityProperty;
		var source = ApplyTheStartingValue(view, originalOpacity, startingValue);
		var originalValue = rig.GetValue(property);
		var fade = new FadeAnimation { Opacity = targetOpacity, Easing = CreateEasing(fadeEasing), Length = MatrixAnimations.Length };
		var notifiedValues = new List<double>();
		view.PropertyChanged += (_, e) => notifiedValues.Add(e.PropertyName == property.PropertyName ? rig.GetValue(property) : double.NaN);

		var runTask = Start(view, fade, starter);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"Fade {originalOpacity} -> {targetOpacity} with {fadeEasing} over a {startingValue}, started by {starter}: {runTask.Status}, {rig.DescribeSync(property)}, frames {string.Join(", ", notifiedValues.Where(value => !double.IsNaN(value)))}");
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);
		Assert.True(notifiedValues.Exists(value => value is 0 or 1), "no frame left 0..1: " + description);
		Assert.True(rig.GetValue(property) == originalValue, description);
		Assert.True(rig.IsInSync(property), description);
		AssertTheSourceHoldsTheViewsValue(source, rig.GetValue(property), startingValue, description);

		ApplyALaterChangeOfTheStartingValueSource(view, source, startingValue);
		rig.RunPostedWork();
		var expectedAfterTheLaterChange = startingValue is StartingValue.LocalValue ? originalValue : laterSourceValue;
		Assert.True(rig.GetValue(property) == expectedAfterTheLaterChange, "after a later change of the starting value source: " + description + ", now " + rig.DescribeSync(property));
		Assert.True(rig.IsInSync(property), "after a later change of the starting value source: " + rig.DescribeSync(property));
		AssertTheSourceHoldsTheViewsValue(source, rig.GetValue(property), startingValue, description);

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = laterStyleValue } } };
		rig.RunPostedWork();
		Assert.True(rig.IsInSync(property), "after a later Style: " + rig.DescribeSync(property));
		Assert.Empty(rig.EscapedExceptions);
	}

	static Task Start(VisualElement view, FadeAnimation fade, Starter starter)
	{
		if (starter is Starter.Animate)
		{
			return fade.Animate(view, TestContext.Current.CancellationToken);
		}

		Task? runTask = null;
		var behavior = new AnimationBehavior { AnimationType = new MatrixBehaviorAnimation((animatedView, token) => runTask = fade.Animate(animatedView, token)) };
		view.Behaviors.Add(behavior);
		behavior.AnimateCommand.Execute(TestContext.Current.CancellationToken);

		return runTask ?? throw new InvalidOperationException("The AnimationBehavior started no run");
	}

	static MatrixBindingSource? ApplyTheStartingValue(Label view, double originalOpacity, StartingValue startingValue)
	{
		switch (startingValue)
		{
			case StartingValue.LocalValue:
				view.Opacity = originalOpacity;
				return null;

			case StartingValue.TwoWayBindingToAPercent:
				var percentSource = new MatrixBindingSource { Value = originalOpacity * 100 };
				view.SetBinding(VisualElement.OpacityProperty, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay, new PercentConverter(), source: percentSource));
				return percentSource;

			default:
				var source = new MatrixBindingSource { Value = originalOpacity };
				view.SetBinding(VisualElement.OpacityProperty, new Binding(nameof(MatrixBindingSource.Value), startingValue is StartingValue.TwoWayBinding ? BindingMode.TwoWay : BindingMode.OneWay, source: source));
				return source;
		}
	}

	static void ApplyALaterChangeOfTheStartingValueSource(Label view, MatrixBindingSource? source, StartingValue startingValue)
	{
		switch (startingValue)
		{
			case StartingValue.LocalValue:
				view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = VisualElement.OpacityProperty, Value = laterSourceValue } } };
				break;

			case StartingValue.TwoWayBindingToAPercent when source is not null:
				source.Value = laterSourceValue * 100;
				break;

			default:
				if (source is not null)
				{
					source.Value = laterSourceValue;
				}

				break;
		}
	}

	static void AssertTheSourceHoldsTheViewsValue(MatrixBindingSource? source, double viewValue, StartingValue startingValue, string description)
	{
		if (startingValue is StartingValue.TwoWayBinding)
		{
			Assert.True(source?.Value == viewValue, FormattableString.Invariant($"the TwoWay source holds {source?.Value}: {description}"));
		}
		else if (startingValue is StartingValue.TwoWayBindingToAPercent)
		{
			Assert.True(source?.Value == viewValue * 100, FormattableString.Invariant($"the TwoWay source holds {source?.Value} percent: {description}"));
		}
	}

	static Easing CreateEasing(FadeEasing fadeEasing) => fadeEasing switch
	{
		FadeEasing.SpringOut => Easing.SpringOut,
		FadeEasing.SpringIn => Easing.SpringIn,
		FadeEasing.Linear => Easing.Linear,
		_ => throw new ArgumentOutOfRangeException(nameof(fadeEasing), fadeEasing, null)
	};

	// Each pair leaves 0..1 with at least one easing: an overshooting easing toward 0 or 1, or a target outside 0..1
	static TheoryData<double, double, FadeEasing, StartingValue, Starter, string> BuildRows()
	{
		(double Original, double Target)[] pairs = [(0.8, 0), (0.5, 0), (0.2, 1), (1, 0), (1, 0.3), (0.6, 1.5), (0.6, -0.5), (0.13, 0.95), (0.97, 0.3)];
		var rows = new TheoryData<double, double, FadeEasing, StartingValue, Starter, string>();

		foreach (var (original, target) in pairs)
		{
			foreach (var fadeEasing in Enum.GetValues<FadeEasing>())
			{
				if (!DoesAFrameLeaveZeroToOne(original, target, CreateEasing(fadeEasing)))
				{
					continue;
				}

				foreach (var startingValue in Enum.GetValues<StartingValue>())
				{
					foreach (var starter in Enum.GetValues<Starter>())
					{
						foreach (var timing in Enum.GetValues<TickerTiming>())
						{
							rows.Add(original, target, fadeEasing, startingValue, starter, timing.ToString());
						}
					}
				}
			}
		}

		return rows;
	}

	static bool DoesAFrameLeaveZeroToOne(double original, double target, Easing easing)
	{
		for (var step = 0; step <= 100; step++)
		{
			var eased = easing.Ease(step / 100.0);
			var fadingOut = original + (target - original) * eased;
			var fadingBack = target + (original - target) * eased;

			if (fadingOut is < 0 or > 1 || fadingBack is < 0 or > 1)
			{
				return true;
			}
		}

		return false;
	}

	sealed class PercentConverter : IValueConverter
	{
		public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is double percent ? percent / 100 : value;

		public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is double opacity ? opacity * 100 : value;
	}
}