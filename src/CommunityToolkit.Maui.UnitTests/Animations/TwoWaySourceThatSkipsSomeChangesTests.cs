using System.ComponentModel;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// A TwoWay source that raises PropertyChanged for only some of the run's changes writes only those back. The app writes between frames, so the run ends at the app's value,
// and the binding's write-backs stay the run's own: two of them in a row show a binding, until a changed value is not written back (AnimationWriteContract.md L2).
// A write-back that the next change does not repeat looks like a handler's one-time equal write, which the run ends at (limit L2, a source that notifies only some changes)
public class TwoWaySourceThatSkipsSomeChangesTests : BaseAnimationTest
{
	const int frameOfTheAppsWrite = 3;
	const int frameOfTheCancellation = 9;

	public enum SkippingSource
	{
		SkipsTheFirstAndFourthChangeAfterTheAppsWrite,
		RaisesOnlyForChangesAboveAThreshold,
		RaisesForEveryChange,
	}

	public enum Ending
	{
		NaturalEnd,
		TokenCancelledBetweenFrames,
	}

	public static TheoryData<string, SkippingSource, Ending, string> Rows { get; } = BuildRows();

	[Theory]
	[MemberData(nameof(Rows))]
	public void Animate_TwoWaySourceThatSkipsSomeChangesAfterAnAppWrite_EndsAtTheAppsValueInSync(string animationName, SkippingSource skippingSource, Ending ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = MatrixValues.GetLocalStartValue(property);
		var appsValue = MatrixValues.GetExternalWritesValue(property, originalValue);
		var threshold = MatrixValues.IsTranslation(property) || property == VisualElement.RotationProperty || property == VisualElement.RotationXProperty || property == VisualElement.RotationYProperty ? 3 : 0.03;
		var hasTheAppWritten = false;
		var changesSinceTheAppsWrite = 0;
		var source = new SometimesNotifyingSource(originalValue, (previousValue, newValue) =>
		{
			if (!hasTheAppWritten)
			{
				return true;
			}

			changesSinceTheAppsWrite++;

			// The app's own write is the first change the source sees after it
			return skippingSource switch
			{
				SkippingSource.SkipsTheFirstAndFourthChangeAfterTheAppsWrite => changesSinceTheAppsWrite is not (2 or 5),
				SkippingSource.RaisesOnlyForChangesAboveAThreshold => Math.Abs(newValue - previousValue) >= threshold,
				_ => true
			};
		});
		view.SetBinding(property, new Binding(nameof(SometimesNotifyingSource.Value), BindingMode.TwoWay, source: source));

		using var cancellation = new CancellationTokenSource();
		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (runTask.IsCompleted)
			{
				return;
			}

			if (!hasTheAppWritten && rig.FrameCount >= frameOfTheAppsWrite && rig.GetValue(property) != originalValue)
			{
				hasTheAppWritten = true;
				view.SetValue(property, appsValue);
			}

			if (ending is Ending.TokenCancelledBetweenFrames && rig.FrameCount >= frameOfTheCancellation && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var endValue = rig.GetValue(property);
		var description = FormattableString.Invariant($"{animation}, {skippingSource}, {ending}: original {originalValue}, app {appsValue}, {rig.DescribeSync(property)}, source {source.Value}, skipped [{string.Join(", ", source.SkippedValues)}], {runTask.Status}");
		Assert.True(hasTheAppWritten, description);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);
		Assert.True(source.Value.Equals(endValue), "P0-b at the end: " + description);
		Assert.Empty(rig.EscapedExceptions);

		var isTheLimitsEnd = skippingSource is SkippingSource.RaisesOnlyForChangesAboveAThreshold && !endValue.Equals(appsValue) && source.RaisedValues.Contains(endValue);
		Assert.True(endValue.Equals(appsValue) || isTheLimitsEnd, "the run ends at the app's value (AnimationWriteContract.md P2-external-write), or at a write-back the next change did not repeat (limit L2): " + description);

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();

		// The binding keeps that write-back at the handler's specificity above the app's value, which the Style shows without a PropertyChanged (M3)
		var hasTheLimitsShape = isTheLimitsEnd && rig.GetValue(property).Equals(appsValue) && rig.GetPlatformValue(property).Equals(endValue);
		Assert.True(rig.IsInSync(property) || hasTheLimitsShape, "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);
	}

	static TheoryData<string, SkippingSource, Ending, string> BuildRows()
	{
		var rows = new TheoryData<string, SkippingSource, Ending, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var skippingSource in Enum.GetValues<SkippingSource>())
			{
				foreach (var ending in Enum.GetValues<Ending>())
				{
					foreach (var timing in Enum.GetValues<TickerTiming>())
					{
						rows.Add(animation.ToString(), skippingSource, ending, timing.ToString());
					}
				}
			}
		}

		return rows;
	}

	// Stores every value, as a view model's setter does, but raises PropertyChanged only when it is asked to, as one that notifies above a threshold or debounces does
	sealed class SometimesNotifyingSource(double initialValue, Func<double, double, bool> shouldRaisePropertyChanged) : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public List<double> SkippedValues { get; } = [];

		public List<double> RaisedValues { get; } = [];

		public double Value
		{
			get;
			set
			{
				var previousValue = field;
				field = value;

				if (previousValue.Equals(value) || shouldRaisePropertyChanged(previousValue, value))
				{
					RaisedValues.Add(value);
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
				}
				else
				{
					SkippedValues.Add(value);
				}
			}
		} = initialValue;
	}
}