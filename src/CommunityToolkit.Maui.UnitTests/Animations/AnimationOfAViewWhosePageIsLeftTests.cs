using System.ComponentModel;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Microsoft.Maui.Handlers;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// A page that is left disconnects the view's handler while a run is going; the run must still end in sync
public class AnimationOfAViewWhosePageIsLeftTests : BaseAnimationTest
{
	public static TheoryData<string, string, string, string, string> PageLeftRows { get; } = BuildPageLeftRows();

	[Theory]
	[MemberData(nameof(PageLeftRows))]
	public void RunEndsInSyncWhenThePageIsLeft(string animationName, string start, string ending, string disconnectMoment, string timingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(timingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var parent = new ContentView { Content = view };
		parent.Handler = new ContextOnlyHandler(view.Handler?.MauiContext ?? throw new InvalidOperationException("no MauiContext"));
		var originalValue = MatrixValues.GetLocalStartValue(property);
		var source = new DoubleSource { Value = originalValue };

		switch (start)
		{
			case "Local":
				view.SetValue(property, originalValue);
				break;
			case "OneWay":
				view.SetBinding(property, new Binding(nameof(DoubleSource.Value), BindingMode.OneWay, source: source));
				break;
			case "TwoWay":
				view.SetBinding(property, new Binding(nameof(DoubleSource.Value), BindingMode.TwoWay, source: source));
				break;
		}

		rig.RunPostedWork();
		var startFrame = rig.FrameCount;
		var hasDisconnected = false;
		var hasEnded = false;
		var exceptions = new List<Exception>();
		using var cancellation = new CancellationTokenSource();
		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);

		void Disconnect()
		{
			hasDisconnected = true;
			view.Handler?.DisconnectHandler();
			view.Handler = null;
		}

		try
		{
			rig.PumpUntil(() => runTask.IsCompleted, () =>
			{
				var frames = rig.FrameCount - startFrame;

				if (!hasDisconnected && disconnectMoment == "BetweenFrames3" && frames >= 3)
				{
					Disconnect();
				}

				if (!hasEnded && ending != "Natural" && frames >= 6 && !runTask.IsCompleted)
				{
					hasEnded = true;

					if (ending == "Token")
					{
						cancellation.Cancel();
					}
					else
					{
						view.CancelAnimations();
					}

					if (disconnectMoment == "RightAfterTheEndingAction")
					{
						Disconnect();
					}
				}
			});
			rig.PumpQuietFrames();
		}
		catch (Exception exception)
		{
			exceptions.Add(exception);
		}

		var endValue = rig.GetValue(property);
		var description = FormattableString.Invariant($"{animation}, {start}, {ending}, {disconnectMoment}, {timingName}: original {originalValue}, end {endValue}, source {source.Value}, status {runTask.Status} {runTask.Exception?.InnerException?.GetType().Name} {runTask.Exception?.InnerException?.Message}, disconnected {hasDisconnected}");
		Assert.Empty(exceptions);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(hasDisconnected, "never disconnected: " + description);
		Assert.True(runTask.IsCompleted, "the run never ended: " + description);
		Assert.True(ending == "Token" ? runTask.IsCanceled : runTask.IsCompletedSuccessfully, "status: " + description);
		Assert.True(endValue.Equals(originalValue), "P1: the end is the original value: " + description);
		Assert.True(start != "TwoWay" || source.Value.Equals(endValue), "P0-b: " + description);
		Assert.True(rig.GetLastNotifiedValue(property).Equals(endValue), "last PropertyChanged: " + description);

		var platformView = new PlatformViewRecorder();
		view.EnableAnimationsWithTicker(rig.Ticker, platformView.Mapper);
		Assert.True(platformView.GetPlatformValue(property).Equals(endValue), "P0-a after the handler reconnected: platform " + platformView.GetPlatformValue(property) + "; " + description);

		var laterValue = MatrixValues.GetLaterValue(property);

		if (start == "Local")
		{
			view.SetValue(property, laterValue);
		}
		else
		{
			source.Value = laterValue;
		}

		rig.RunPostedWork();
		Assert.True(rig.GetValue(property).Equals(laterValue) && platformView.GetPlatformValue(property).Equals(laterValue) && rig.GetLastNotifiedValue(property).Equals(laterValue),
			"P0 after a later change: view " + rig.GetValue(property) + ", platform " + platformView.GetPlatformValue(property) + ", last PropertyChanged " + rig.GetLastNotifiedValue(property) + "; " + description);
	}

	static TheoryData<string, string, string, string, string> BuildPageLeftRows()
	{
		var rows = new TheoryData<string, string, string, string, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var start in new[] { "Local", "OneWay", "TwoWay" })
			{
				foreach (var ending in new[] { "Natural", "Token", "CancelAnimations" })
				{
					if (ending == "CancelAnimations" && MatrixAnimations.GetKind(animation) is not AnimatedPropertyKind.FadeScaleOrRotate)
					{
						continue;
					}

					foreach (var moment in ending == "Natural" ? new[] { "BetweenFrames3" } : new[] { "BetweenFrames3", "RightAfterTheEndingAction" })
					{
						foreach (var timing in Enum.GetValues<TickerTiming>())
						{
							rows.Add(animation.ToString(), start, ending, moment, timing.ToString());
						}
					}
				}
			}
		}

		return rows;
	}

	// Keeps the app's MauiContext above the view, as Application.Current's does on a device after the page's handlers were disconnected
	sealed class ContextOnlyHandler : ViewHandler<IView, object>
	{
		public ContextOnlyHandler(IMauiContext mauiContext) : base(new PropertyMapper<IView>()) => SetMauiContext(mauiContext);

		protected override object CreatePlatformView() => new();
	}

	sealed class DoubleSource : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public double Value
		{
			get;
			set
			{
				field = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
			}
		}
	}
}