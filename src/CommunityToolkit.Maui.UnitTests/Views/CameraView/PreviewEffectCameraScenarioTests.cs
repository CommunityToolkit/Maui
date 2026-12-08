using System.Reflection;
using CommunityToolkit.Maui.Core;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class PreviewEffectCameraScenarioTests
{
	[Fact]
	public void InvalidatePreviewEffectRaisesPreviewEffectInvalidated()
	{
		var scenario = new TestPreviewEffectScenario();
		var invalidationCount = 0;
		scenario.PreviewEffectInvalidated += () => invalidationCount++;

		scenario.Invalidate();
		scenario.Invalidate();

		Assert.Equal(2, invalidationCount);
	}

	[Fact]
	public void InvalidatePreviewEffectWithoutSubscriberDoesNothing()
	{
		var scenario = new TestPreviewEffectScenario();

		var exception = Record.Exception(scenario.Invalidate);

		Assert.Null(exception);
	}

	[Fact]
	public void InvalidatePreviewEffectStopsRaisingAfterUnsubscribe()
	{
		var scenario = new TestPreviewEffectScenario();
		var invalidationCount = 0;
		void OnInvalidated() => invalidationCount++;
		scenario.PreviewEffectInvalidated += OnInvalidated;
		scenario.PreviewEffectInvalidated -= OnInvalidated;

		scenario.Invalidate();

		Assert.Equal(0, invalidationCount);
	}

	[Fact]
	public void PreviewEffectScenarioPairsOnAttachedWithOnDetached()
	{
		var scenario = new TestPreviewEffectScenario();

		scenario.DetachFromSession();
		Assert.Equal((0, 0), (scenario.AttachCount, scenario.DetachCount));

		scenario.AttachToSession();
		scenario.DetachFromSession();
		scenario.DetachFromSession();
		Assert.Equal((1, 1), (scenario.AttachCount, scenario.DetachCount));

		scenario.AttachToSession();
		scenario.DetachFromSession();
		Assert.Equal((2, 2), (scenario.AttachCount, scenario.DetachCount));
	}

	[Fact]
	public void PreviewEffectScenarioIsAScenarioWithAProtectedInvalidateMethod()
	{
		const BindingFlags instanceMembers = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

		Assert.True(typeof(PreviewEffectCameraScenario).IsAbstract);
		Assert.True(typeof(CameraScenario).IsAssignableFrom(typeof(PreviewEffectCameraScenario)));
		Assert.False(typeof(IDisposable).IsAssignableFrom(typeof(PreviewEffectCameraScenario)));
		Assert.True(typeof(PreviewEffectCameraScenario).GetMethod("InvalidatePreviewEffect", instanceMembers)?.IsFamily);
	}

	sealed class TestPreviewEffectScenario : PreviewEffectCameraScenario
	{
		public int AttachCount { get; private set; }

		public int DetachCount { get; private set; }

		public void Invalidate() => InvalidatePreviewEffect();

		protected override void OnAttached() => AttachCount++;

		protected override void OnDetached() => DetachCount++;
	}
}
