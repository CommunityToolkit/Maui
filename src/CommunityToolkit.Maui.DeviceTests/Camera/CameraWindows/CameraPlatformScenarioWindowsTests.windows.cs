using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using Windows.Media.Capture;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.CameraWindows)]
[Collection(TestCollections.DisableParallelization)]
public class CameraPlatformScenarioWindowsTests : CameraHandlerTestBase
{
	[Fact]
	public async Task PlatformScenarioIsReadyBeforeOnAttachedAndRemovedBeforeOnDetached()
	{
		var scenario = new MediaCaptureScenario();

		await RunWithScenarioAsync(scenario, (manager, view, _) =>
		{
			AssertCalls(scenario, "attach-to-capture", "attached");
			Assert.True(scenario.HadMediaCapture);
			Assert.Equal(view.SelectedCamera?.DeviceId, scenario.SessionCameraDeviceId);

			manager.StopCameraPreview();

			AssertCalls(scenario, "attach-to-capture", "attached", "attachment-disposed", "detached");
			return Task.CompletedTask;
		});
	}

	[Fact]
	public async Task PlatformScenarioAttachesAgainAfterACameraSwitch()
	{
		var scenario = new MediaCaptureScenario();

		await RunWithScenarioAsync(scenario, async (manager, view, token) =>
		{
			using var provider = new CameraProvider();
			await provider.RefreshAvailableCameras(token);
			var cameras = provider.AvailableCameras ?? [];
			DeviceTestCapabilities.Require(DeviceTestCapabilities.SecondCamera, cameras.Count >= 2, $"Needs two cameras (found {cameras.Count}).");
			var other = cameras.First(camera => camera.DeviceId != view.SelectedCamera?.DeviceId);

			view.SelectedCamera = other;
			await manager.UpdateCurrentCamera(other, token);

			Assert.Equal(2, scenario.Calls.Count(call => call is "attach-to-capture"));
			Assert.Equal(2, scenario.Calls.Count(call => call is "attached"));
			Assert.Equal(other.DeviceId, scenario.SessionCameraDeviceId);
			Assert.Empty(scenario.ReportedErrors);
			manager.StopCameraPreview();
		});
	}

	[Fact]
	public async Task ScenarioThatAnotherViewHasAttachedIsReportedAndKeepsItsSession()
	{
		var scenario = new MediaCaptureScenario();
		scenario.ClaimFor(new object());
		scenario.AttachToSession();

		await RunWithScenarioAsync(scenario, (manager, _, _) =>
		{
			Assert.IsType<CameraScenarioException>(Assert.Single(scenario.ReportedErrors));
			manager.StopCameraPreview();
			AssertCalls(scenario, "attached");
			return Task.CompletedTask;
		});
	}

	static void AssertCalls(MediaCaptureScenario scenario, params string[] expectedCalls) => Assert.Equal(expectedCalls, scenario.Calls);

	async Task RunWithScenarioAsync(MediaCaptureScenario scenario, Func<CameraManager, CameraView, CancellationToken, Task> verify)
	{
		await RunWithConnectedManagerAsync(scenario, scenario.ReportedErrors, verify);
	}

	sealed class MediaCaptureScenario : PlatformCameraScenario
	{
		public List<Exception> ReportedErrors { get; } = [];
		public List<string> Calls { get; } = [];
		public bool HadMediaCapture { get; private set; }
		public string? SessionCameraDeviceId { get; private set; }

		protected override Task<IDisposable?> AttachToMediaCapture(PlatformCameraSession session, CancellationToken token)
		{
			Calls.Add("attach-to-capture");
			HadMediaCapture = session.MediaCapture is MediaCapture;
			SessionCameraDeviceId = session.Camera.DeviceId;
			return Task.FromResult<IDisposable?>(new Attachment(this));
		}

		protected override void OnAttached() => Calls.Add("attached");

		protected override void OnDetached() => Calls.Add("detached");

		sealed class Attachment(MediaCaptureScenario scenario) : IDisposable
		{
			public void Dispose() => scenario.Calls.Add("attachment-disposed");
		}
	}
}