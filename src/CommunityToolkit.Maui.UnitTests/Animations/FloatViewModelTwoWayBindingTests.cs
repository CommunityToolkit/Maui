using System.ComponentModel;
using Microsoft.Maui.Handlers;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// A float view model is the common TwoWay source: it keeps exactly the value it is given
public class FloatViewModelTwoWayBindingTests : BaseAnimationTest
{
	public static TheoryData<string, string, string, string, string> FloatRows { get; } = BuildFloatRows();

	[Theory]
	[MemberData(nameof(FloatRows))]
	public void RunEndsInSyncWithAFloatViewModel(string animationName, string viewModelKind, string otherWriter, string ending, string timingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var timing = Enum.Parse<TickerTiming>(timingName);
		(double View, double Platform, double LastNotified) afterTheLaterStyle;
		using (var rig = new ManualFrameRig(timing, shouldStartFromLocalValues: false))
		{
			var view = rig.View;
			var viewModel = new FloatSource { ShouldRaiseOnlyForAChange = viewModelKind == "RaisesOnlyForAChange", Value = (float)MatrixValues.GetLocalStartValue(property) };
			view.SetValue(property, (double)viewModel.Value);
			view.SetBinding(property, new Binding(nameof(FloatSource.Value), BindingMode.TwoWay, source: viewModel));
			rig.RunPostedWork();
			var originalValue = rig.GetValue(property);
			var otherWritersValue = MatrixValues.GetOtherWritersValue(property, originalValue);
			var expectedSourceValue = otherWriter == "None" ? (float)originalValue : (float)otherWritersValue;

			var startFrame = rig.FrameCount;
			var hasWritten = false;
			var hasEnded = false;
			Task? replacingRunTask = null;
			using var cancellation = new CancellationTokenSource();
			var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);

			rig.PumpUntil(() => runTask.IsCompleted && (replacingRunTask?.IsCompleted ?? true), () =>
			{
				var frames = rig.FrameCount - startFrame;

				if (!hasWritten && otherWriter != "None" && frames >= 3 && !runTask.IsCompleted)
				{
					hasWritten = true;

					if (otherWriter == "SourceChange")
					{
						viewModel.Value = (float)otherWritersValue;
					}
					else
					{
						view.SetValue(property, otherWritersValue);
					}
				}

				if (!hasEnded && ending != "Natural" && frames >= 6 && !runTask.IsCompleted)
				{
					hasEnded = true;

					switch (ending)
					{
						case "Token":
							cancellation.Cancel();
							break;
						case "CancelAnimations":
							view.CancelAnimations();
							break;
						case "ReplacedBySameAnimation":
							replacingRunTask = MatrixAnimations.Create(animation).Animate(view);
							break;
					}
				}
			});
			rig.PumpQuietFrames();

			var endValue = rig.GetValue(property);
			var description = FormattableString.Invariant($"{animation}, {viewModelKind}, {otherWriter}, {ending}, {timingName}: original {originalValue}, other writer's {otherWritersValue}, end {endValue}, source {viewModel.Value}, expected source {expectedSourceValue}, {rig.DescribeSync(property)}, status {runTask.Status} {runTask.Exception?.InnerException?.Message}, replacing {replacingRunTask?.Status}");
			Assert.Empty(rig.EscapedExceptions);
			Assert.True(otherWriter == "None" || hasWritten, "never wrote: " + description);
			Assert.True(ending == "Token" ? runTask.IsCanceled : runTask.IsCompletedSuccessfully, "status: " + description);
			Assert.True(replacingRunTask is null || replacingRunTask.IsCompletedSuccessfully, "replacing run status: " + description);
			Assert.True(rig.IsInSync(property), "P0-a: " + description);
			Assert.True(viewModel.Value.Equals((float)endValue), "P0-b: " + description);
			Assert.True(viewModel.Value.Equals(expectedSourceValue) && endValue.Equals((double)expectedSourceValue), "end (P1 / P2-other-writer): " + description);

			var laterValue = (float)MatrixValues.GetLaterValue(property);
			viewModel.Value = laterValue;
			rig.RunPostedWork();
			Assert.True(rig.GetValue(property).Equals((double)laterValue) && rig.IsInSync(property), "P0 after a later source change: " + rig.DescribeSync(property) + "; " + description);

			view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
			rig.RunPostedWork();
			afterTheLaterStyle = (rig.GetValue(property), rig.GetPlatformValue(property), rig.GetLastNotifiedValue(property));
		}

		// The shadow: the same writes without the run (P0 blames the run only for a desync .NET MAUI makes without it too)
		using var shadowRig = new ManualFrameRig(timing, shouldStartFromLocalValues: false);
		var shadowView = shadowRig.View;
		var shadowViewModel = new FloatSource { ShouldRaiseOnlyForAChange = viewModelKind == "RaisesOnlyForAChange", Value = (float)MatrixValues.GetLocalStartValue(property) };
		shadowView.SetValue(property, (double)shadowViewModel.Value);
		shadowView.SetBinding(property, new Binding(nameof(FloatSource.Value), BindingMode.TwoWay, source: shadowViewModel));
		shadowRig.RunPostedWork();
		var shadowOtherWritersValue = MatrixValues.GetOtherWritersValue(property, shadowRig.GetValue(property));

		if (otherWriter == "SourceChange")
		{
			shadowViewModel.Value = (float)shadowOtherWritersValue;
		}
		else if (otherWriter == "AppWrite")
		{
			shadowView.SetValue(property, shadowOtherWritersValue);
		}

		shadowRig.RunPostedWork();
		shadowViewModel.Value = (float)MatrixValues.GetLaterValue(property);
		shadowRig.RunPostedWork();
		shadowView.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		shadowRig.RunPostedWork();
		var shadowAfterTheLaterStyle = (shadowRig.GetValue(property), shadowRig.GetPlatformValue(property), shadowRig.GetLastNotifiedValue(property));
		Assert.True(afterTheLaterStyle.Equals(shadowAfterTheLaterStyle), FormattableString.Invariant($"after a later Style, as the shadow without the run: run {afterTheLaterStyle}, shadow {shadowAfterTheLaterStyle}"));
	}

	static TheoryData<string, string, string, string, string> BuildFloatRows()
	{
		var rows = new TheoryData<string, string, string, string, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var kind in new[] { "RaisesOnEverySet", "RaisesOnlyForAChange" })
			{
				foreach (var otherWriter in new[] { "None", "SourceChange", "AppWrite" })
				{
					foreach (var ending in new[] { "Natural", "Token", "CancelAnimations", "ReplacedBySameAnimation" })
					{
						if (ending == "CancelAnimations" && MatrixAnimations.GetKind(animation) is not AnimatedPropertyKind.ToAnimation)
						{
							continue;
						}

						foreach (var timing in Enum.GetValues<TickerTiming>())
						{
							rows.Add(animation.ToString(), kind, otherWriter, ending, timing.ToString());
						}
					}
				}
			}
		}

		return rows;
	}

	sealed class FloatSource : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public bool ShouldRaiseOnlyForAChange { get; init; }

		public float Value
		{
			get;
			set
			{
				if (ShouldRaiseOnlyForAChange && field.Equals(value))
				{
					return;
				}

				field = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
			}
		}
	}
}