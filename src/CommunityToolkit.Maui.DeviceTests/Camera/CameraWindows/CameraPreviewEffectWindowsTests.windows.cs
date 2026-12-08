using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.DeviceTests;

// The test machines have no camera, so these tests run on WindowsScriptedMediaFoundation like CameraScenarioWindowsTests
[Category(TestCategory.CameraWindows)]
[Collection(TestCollections.DisableParallelization)]
public class CameraPreviewEffectWindowsTests : CameraHandlerTestBase
{
	static readonly TimeSpan timeout = TimeSpan.FromSeconds(10);

	[Fact]
	public async Task PreviewEffectIsReportedAsUnsupportedOnEveryStartAndTheScenarioStillRuns()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			using var scope = new WindowsCameraManagerScope(MauiContext, new WindowsFakeCameraProvider { AvailableCameras = [CameraStartStopWindowsTests.CreateCamera("fake-preview-effect-device")] });
			using var errors = new CameraErrorRecorder(scope.View);
			scope.Manager.CreatePlatformView();
			var mediaFoundation = new WindowsScriptedMediaFoundation();
			mediaFoundation.ReplaceTheMediaFoundationOf(scope.Access);
			scope.View.SelectedCamera = CameraStartStopWindowsTests.CreateCamera("scenario-device", WindowsCameraEnvironment.CreateJpegProperties(640, 480));
			var scenario = new CountingScenario();
			scope.View.Scenario = scenario;
			// The test creates the effect that no app should create on Windows, to prove that the toolkit reports it
#pragma warning disable CA1416
			var previewEffect = new UnsupportedPreviewEffect();
#pragma warning restore CA1416
			scope.View.PreviewEffect = previewEffect;

			await StartAsync(scope, mediaFoundation);
			var firstReport = Assert.IsType<CameraPreviewEffectException>(Assert.Single(errors.Errors));
			Assert.Same(previewEffect, firstReport.PreviewEffect);
			Assert.IsType<PlatformNotSupportedException>(firstReport.InnerException);
			Assert.Equal(1, scenario.AttachCount);
			Assert.True(scope.Access.IsInitialized);

			scope.Manager.StopCameraPreview();
			await StartAsync(scope, mediaFoundation);

			Assert.Equal(2, errors.Errors.Count);
			Assert.Equal(2, scenario.AttachCount);
		});
	}

	static async Task StartAsync(WindowsCameraManagerScope scope, WindowsScriptedMediaFoundation mediaFoundation)
	{
		using var deadline = new CancellationTokenSource(timeout);
		var startTask = scope.Manager.StartCameraPreview(deadline.Token);
		var resolution = await CameraStartStopWindowsTests.OpenTheCameraOfTheLatestStartAsync(mediaFoundation);
		resolution.Answer.SetResult(true);
		await startTask.WaitAsync(deadline.Token);
	}

	sealed class CountingScenario : PlatformCameraScenario
	{
		public int AttachCount { get; private set; }

		protected override void OnAttached() => AttachCount++;
	}

	[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
	sealed class UnsupportedPreviewEffect : CameraPreviewEffect;
}
