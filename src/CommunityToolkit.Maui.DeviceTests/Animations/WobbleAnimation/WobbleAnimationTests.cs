using System.ComponentModel;
using CommunityToolkit.Maui.Animations;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.WobbleAnimation)]
[Collection(TestCollections.DisableParallelization)]
public class WobbleAnimationTests : AnimationContractTestBase<WobbleAnimation>
{
	const double originalTranslationX = 5;
	const double originalRotation = 10;
	const double distance = 25;
	const double rotationAngle = 5;

	protected override IReadOnlyList<(BindableProperty Property, double Value)> OriginalValues { get; } = [(VisualElement.TranslationXProperty, originalTranslationX), (VisualElement.RotationProperty, originalRotation)];

	protected override BindableProperty PeakProperty => VisualElement.TranslationXProperty;

	protected override double PeakValue => originalTranslationX - distance;

	protected override bool DoesALaterFrameShowTheOriginalValueAfterAnExternalWrite => false;

	[Fact]
	public Task RotateAnimationStartedInTheRestoreOfABounceThatThisAnimationReplacesIsStoppedAndTheViewReturnsToItsOriginalRotation() =>
		AssertAScaleOrRotateRunStartedInTheRestoreOfAReplacedBounceIsStoppedAsync(VisualElement.RotationProperty, () => new RotateAnimation { Length = runLength });

	// Wobble writes its translation, then its rotation, in every frame, so a handler of the rotation that rounds the translation writes inside the run's write, a nested write of
	// the frame and must not move the sways (AnimationWriteContract.md, Translation frames)
	[Fact]
	public async Task HandlerOfTheRotationThatRoundsTheTranslationToWholePixelsKeepsTheSwaysWithinTheirDistance()
	{
		const double halfAPixel = 0.5;

		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);
		var translations = new List<double>();
		var roundedTranslations = 0;
		var lastRoundedValue = double.NaN;

		await RunLoadedAsync(view, async (handler, _) =>
		{
			view.PropertyChanged += RecordTheTranslationAndRoundItWhenTheRotationChanges;

			try
			{
				await CreateAnimation().Animate(view).WaitAsync(waitTimeout);
			}
			finally
			{
				view.PropertyChanged -= RecordTheTranslationAndRoundItWhenTheRotationChanges;
			}

			var lowestAllowed = originalTranslationX - distance - halfAPixel;
			var highestAllowed = originalTranslationX + distance + halfAPixel;
			var translationOutOfRange = translations.FindIndex(translation => translation < lowestAllowed || translation > highestAllowed);
			Assert.True(roundedTranslations > 0, "The handler never rounded the translation.");
			Assert.True(translationOutOfRange < 0, $"The view's TranslationX reached {(translationOutOfRange < 0 ? 0 : translations[translationOutOfRange])}, outside [{lowestAllowed}, {highestAllowed}]: the sways were added on top of the rounded values. Values: {string.Join(", ", translations)}");
			Assert.Equal(lastRoundedValue, view.TranslationX);
			Assert.Equal(originalRotation, view.Rotation, peakTolerance);

			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} (after a run whose rotation handler rounded the translation)");
		});

		void RecordTheTranslationAndRoundItWhenTheRotationChanges(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == nameof(VisualElement.TranslationX))
			{
				translations.Add(view.TranslationX);
			}
			else if (e.PropertyName == nameof(VisualElement.Rotation) && view.TranslationX != Math.Round(view.TranslationX))
			{
				roundedTranslations++;
				lastRoundedValue = Math.Round(view.TranslationX);
				view.TranslationX = lastRoundedValue;
			}
		}
	}

	protected override WobbleAnimation CreateAnimation() => new() { Distance = distance, RotationAngle = rotationAngle, Length = runLength };
}