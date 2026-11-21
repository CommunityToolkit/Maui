using CommunityToolkit.Maui.Animations;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.ScaleAnimation)]
[Collection(TestCollections.DisableParallelization)]
public class ScaleAnimationTests : ToAnimationTestBase<ScaleAnimation>
{
	const double originalScale = 0.8;
	const double targetScale = 1.2;

	protected override IReadOnlyList<(BindableProperty Property, double Value)> OriginalValues { get; } = [(VisualElement.ScaleProperty, originalScale)];

	protected override BindableProperty PeakProperty => VisualElement.ScaleProperty;

	protected override double PeakValue => targetScale;

	protected override ScaleAnimation CreateAnimation() => new() { Scale = targetScale, Length = runLength };

	protected override string MauiAnimationHandle => nameof(Microsoft.Maui.Controls.ViewExtensions.ScaleToAsync);

	protected override Task<bool> StartAppsToAnimation(VisualElement view, double target) => view.ScaleToAsync(target, runLength, Easing.Linear);
}
