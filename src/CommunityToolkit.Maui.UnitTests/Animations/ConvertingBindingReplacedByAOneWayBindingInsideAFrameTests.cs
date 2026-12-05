using System.ComponentModel;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// Limit L14: to the run, a OneWay binding that replaces a converting TwoWay binding inside the PropertyChanged of a frame that binding wrote back exactly looks like a binding
// removed after it changed a frame, so the run ends at the original value over the OneWay binding's value (AnimationWriteContract.md, L14)
public class ConvertingBindingReplacedByAOneWayBindingInsideAFrameTests : BaseAnimationTest
{
	public enum Ending
	{
		NaturalEnd,
		TokenCancelledBetweenFrames,
	}

	public static TheoryData<string, Ending, string> Rows { get; } = BuildRows();

	[Theory]
	[MemberData(nameof(Rows))]
	public void Animate_IntViewModelBindingReplacedByAOneWayBindingInsideAFrameItWroteBackExactly_EndsAtTheOriginalValueOverTheOneWayBindingsValue(string animationName, Ending ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = Math.Round(MatrixValues.GetLocalStartValue(property));
		var oneWayValue = Math.Round(MatrixValues.GetExternalWritesValue(property, originalValue));
		var intViewModel = new IntViewModel { Number = (int)originalValue };
		var oneWaySource = new OneWaySource { Number = oneWayValue };
		view.SetValue(property, originalValue);
		view.SetBinding(property, new Binding(nameof(IntViewModel.Number), BindingMode.TwoWay, source: intViewModel));
		rig.RunPostedWork();

		var hasReplacedTheBinding = false;
		var frameOfTheLastPropertyChanged = -1;
		var recentValues = new Queue<string>();
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != property.PropertyName)
			{
				return;
			}

			var value = rig.GetValue(property);
			recentValues.Enqueue(FormattableString.Invariant($"f{rig.FrameCount}{(rig.IsFiringAFrame ? string.Empty : "b")}:{value}"));

			if (recentValues.Count > 20)
			{
				recentValues.Dequeue();
			}

			var isTheFramesOwnPropertyChanged = rig.IsFiringAFrame && rig.FrameCount != frameOfTheLastPropertyChanged;
			frameOfTheLastPropertyChanged = rig.IsFiringAFrame ? rig.FrameCount : frameOfTheLastPropertyChanged;
			var isAFrameTheViewModelWroteBackExactly = isTheFramesOwnPropertyChanged && rig.FrameCount >= 3 && value != originalValue && Math.Round(value) == value;

			if (!hasReplacedTheBinding && isAFrameTheViewModelWroteBackExactly)
			{
				hasReplacedTheBinding = true;
				view.RemoveBinding(property);
				view.SetBinding(property, new Binding(nameof(OneWaySource.Number), BindingMode.OneWay, source: oneWaySource));
			}
		};

		using var cancellation = new CancellationTokenSource();
		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (ending is Ending.TokenCancelledBetweenFrames && !runTask.IsCompleted && hasReplacedTheBinding && rig.FrameCount >= 9 && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var endValue = rig.GetValue(property);
		var description = FormattableString.Invariant($"{animation}, {ending}: original {originalValue}, OneWay binding's value {oneWayValue}, end {endValue}, {rig.DescribeSync(property)}, {runTask.Status}, PropertyChanged {string.Join(" ", recentValues)}");
		Assert.True(hasReplacedTheBinding, "the binding was never replaced: " + description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.Equal(ending is Ending.NaturalEnd ? TaskStatus.RanToCompletion : TaskStatus.Canceled, runTask.Status);
		Assert.True(endValue.Equals(originalValue), "L14: the end is the original value, not the OneWay binding's: " + description);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);

		// The OneWay binding's value sits under the original value, so a later Style shows it without a PropertyChanged
		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();
		Assert.True(rig.GetValue(property).Equals(oneWayValue) && rig.GetPlatformValue(property).Equals(originalValue) && rig.GetLastNotifiedValue(property).Equals(originalValue),
			"after a later Style, the OneWay binding's value shows without a PropertyChanged: " + rig.DescribeSync(property) + "; " + description);
	}

	static TheoryData<string, Ending, string> BuildRows()
	{
		var rows = new TheoryData<string, Ending, string>();

		foreach (var animation in new[] { MatrixAnimation.Shake, MatrixAnimation.Wobble })
		{
			foreach (var ending in Enum.GetValues<Ending>())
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

		public int Number
		{
			get;
			set
			{
				field = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Number)));
			}
		}
	}

	sealed class OneWaySource : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public double Number
		{
			get;
			set
			{
				field = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Number)));
			}
		}
	}
}