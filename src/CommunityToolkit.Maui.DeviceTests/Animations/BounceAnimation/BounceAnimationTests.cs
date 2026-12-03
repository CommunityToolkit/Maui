using CommunityToolkit.Maui.Animations;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.BounceAnimation)]
[Collection(TestCollections.DisableParallelization)]
public class BounceAnimationTests : AnimationContractTestBase<BounceAnimation>
{
	const double originalTranslationY = 5;
	const double distance = 30;

	protected override IReadOnlyList<(BindableProperty Property, double Value)> OriginalValues { get; } = [(VisualElement.TranslationYProperty, originalTranslationY)];

	protected override BindableProperty PeakProperty => VisualElement.TranslationYProperty;

	protected override double PeakValue => originalTranslationY - distance;

	protected override bool DoesALaterFrameShowTheOriginalValueAfterAnExternalWrite => false;

	// With SinIn, Ease(1) is just below 1, so the last fall stops a step short of rest, which .NET MAUI's finished step would play while it still holds the handle;
	// a keyframe animation started from that PropertyChanged would lose its animation (AnimationWriteContract.md M10)
	[Fact]
	public async Task HeartbeatStartedWhereABounceWithSinInIsBackAtRestPlaysAndEnds()
	{
		// Each of the three falls ends exactly at rest, and the third one only once the run reached its end
		const int fallsToRest = 3;

		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var restingScale = view.Scale;
		var returnsToRest = 0;
		var hasTheHeartbeatMovedTheView = false;
		Task? heartbeatTask = null;

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			view.PropertyChanged += StartAHeartbeatWhereTheBounceIsBackAtRestForGood;

			try
			{
				var bounce = CreateAnimation();
				bounce.Easing = Easing.SinIn;
				await bounce.Animate(view).WaitAsync(waitTimeout);

				Assert.NotNull(heartbeatTask);
				await heartbeatTask.WaitAsync(waitTimeout);
			}
			finally
			{
				view.PropertyChanged -= StartAHeartbeatWhereTheBounceIsBackAtRestForGood;
			}

			Assert.True(hasTheHeartbeatMovedTheView, "The Heartbeat started where the Bounce was back at rest never moved the view's Scale.");
			Assert.True(heartbeatTask.IsCompletedSuccessfully, $"The Heartbeat ended {heartbeatTask.Status}, expected it to complete.");
			await AssertStaysAtOriginalValuesAsync(handler, view, OriginalValues, nativeStateAtRest, "after a Heartbeat started where the Bounce was back at rest");
			Assert.Equal(restingScale, view.Scale);
		});

		void StartAHeartbeatWhereTheBounceIsBackAtRestForGood(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			if (e.PropertyName == nameof(VisualElement.Scale) && heartbeatTask is not null)
			{
				hasTheHeartbeatMovedTheView |= view.Scale != restingScale;
			}
			else if (e.PropertyName == nameof(VisualElement.TranslationY) && heartbeatTask is null && view.TranslationY == originalTranslationY && ++returnsToRest == fallsToRest)
			{
				heartbeatTask = new HeartbeatAnimation { Length = runLength }.Animate(view);
			}
		}
	}

	protected override BounceAnimation CreateAnimation() => new() { Distance = distance, Length = runLength };
}