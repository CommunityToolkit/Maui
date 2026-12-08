using Android.Graphics;
using AndroidX.Camera.View;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.CameraManagerAndroid)]
[Collection(TestCollections.PermanentAndroidGrants)]
public class CameraPreviewEffectAndroidTests : CameraAndroidTestBase
{
	[Fact]
	public async Task PreviewEffectUsesACompatibleViewfinderAndRestoresIt()
	{
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(31), "Preview effects need Android 12 (API 31) or later.");
		SetupBuilder();

		await RunWithScenarioAsync(() => new RecordingPreviewEffectScenario(), (session, scenario) =>
		{
			var previewView = GetPrivateField<PreviewView>(session.Manager, "previewView")!;
			var originalMode = PreviewView.ImplementationMode.Performance;
			Assert.Equal(PreviewView.ImplementationMode.Compatible, previewView.GetImplementationMode());
			Assert.Equal(1, scenario.CreateEffectCount);
			Assert.Equal(1, scenario.AttachCount);
			Assert.Empty(session.Errors.Errors);

			session.Manager.StopCameraPreview();

			Assert.Equal(originalMode, previewView.GetImplementationMode());
			Assert.Equal(1, scenario.DetachCount);
			return Task.CompletedTask;
		});
	}

	[Fact]
	public async Task InvalidatePreviewEffectCreatesTheEffectAgain()
	{
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(31), "Preview effects need Android 12 (API 31) or later.");
		SetupBuilder();

		await RunWithScenarioAsync(() => new RecordingPreviewEffectScenario(), async (session, scenario) =>
		{
			await InvokeOnMainThreadAsync(scenario.Invalidate);

			Assert.Equal(2, scenario.CreateEffectCount);
			Assert.Empty(session.Errors.Errors);
		});
	}

	[Fact]
	public async Task ThrowingCreatePreviewEffectReportsOnceAndRestoresTheViewfinder()
	{
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(31), "Preview effects need Android 12 (API 31) or later.");
		SetupBuilder();

		await RunWithScenarioAsync(() => new RecordingPreviewEffectScenario { ThrowsInCreateEffect = true }, async (session, scenario) =>
		{
			var report = Assert.IsType<CameraScenarioException>(Assert.Single(session.Errors.Errors));
			Assert.Same(scenario, report.Scenario);
			Assert.Equal((0, 0), (scenario.AttachCount, scenario.DetachCount));
			Assert.NotEqual(PreviewView.ImplementationMode.Compatible, GetPrivateField<PreviewView>(session.Manager, "previewView")!.GetImplementationMode());
			Assert.True(await IsNativelyBoundAsync(session.CameraPreview), "The preview did not keep running without the effect.");
		});
	}

	[Fact]
	public async Task ThrowingInvalidationReportsOncePerSession()
	{
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(31), "Preview effects need Android 12 (API 31) or later.");
		SetupBuilder();

		await RunWithScenarioAsync(() => new RecordingPreviewEffectScenario(), async (session, scenario) =>
		{
			scenario.ThrowsInCreateEffect = true;
			await InvokeOnMainThreadAsync(scenario.Invalidate);
			await InvokeOnMainThreadAsync(scenario.Invalidate);
			await InvokeOnMainThreadAsync(() => { });

			Assert.IsType<CameraScenarioException>(Assert.Single(session.Errors.Errors));
		});
	}

	[Fact]
	public async Task PreviewEffectBelowAndroid12IsReportedAndThePreviewKeepsRunning()
	{
		Skip.If(OperatingSystem.IsAndroidVersionAtLeast(31), "Needs Android 11 (API 30) or earlier.");
		SetupBuilder();

		await RunWithScenarioAsync(() => new RecordingPreviewEffectScenario(), async (session, scenario) =>
		{
			var report = Assert.IsType<CameraScenarioException>(Assert.Single(session.Errors.Errors));
			Assert.IsType<PlatformNotSupportedException>(report.InnerException);
			Assert.Equal((0, 0), (scenario.AttachCount, scenario.DetachCount));
			Assert.True(await IsNativelyBoundAsync(session.CameraPreview), "The preview did not keep running without the effect.");
		});
	}

	// The scenario is created for every attempt: Android reruns the body in a new activity with a new view when it recreated the runner's activity.
	Task RunWithScenarioAsync(Func<RecordingPreviewEffectScenario> createScenario, Func<ManagerSession, RecordingPreviewEffectScenario, Task> verifyScenario) =>
		RunWithStreamingSessionAsync(session => verifyScenario(session, Assert.IsType<RecordingPreviewEffectScenario>(session.View.Scenario)),
			createView: () => new CameraView { Scenario = createScenario() });

	[System.Runtime.Versioning.SupportedOSPlatform("android31.0")]
	sealed class RecordingPreviewEffectScenario : PreviewEffectCameraScenario
	{
		public bool ThrowsInCreateEffect { get; set; }
		public int CreateEffectCount { get; private set; }
		public int AttachCount { get; private set; }
		public int DetachCount { get; private set; }

		public void Invalidate() => InvalidatePreviewEffect();

		protected override RenderEffect? CreatePreviewEffect()
		{
			CreateEffectCount++;
			if (ThrowsInCreateEffect)
			{
				throw new InvalidOperationException("Test CreatePreviewEffect failure.");
			}

			return null;
		}

		protected override void OnAttached() => AttachCount++;

		protected override void OnDetached() => DetachCount++;
	}
}