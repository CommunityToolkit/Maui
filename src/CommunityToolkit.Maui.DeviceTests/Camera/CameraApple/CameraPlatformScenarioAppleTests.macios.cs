using AVFoundation;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.CameraApple)]
[Collection(TestCollections.DisableParallelization)]
public class CameraPlatformScenarioAppleTests : CameraHandlerTestBase
{
	[Fact]
	public async Task PlatformScenarioIsReadyBeforeOnAttachedAndRemovedBeforeOnDetached()
	{
		using var scenario = new OutputScenario();

		await RunWithScenarioAsync(scenario, (manager, view, _) =>
		{
			Assert.Equal(1, scenario.CreateCount);
			Assert.Equal(1, scenario.AttachCount);
			Assert.True(scenario.ConnectionCountInOnAttached > 0, "The output had no connection in OnAttached.");
			Assert.Equal(view.SelectedCamera?.DeviceId, scenario.SessionCameraDeviceId);

			manager.StopCameraPreview();

			Assert.Equal(1, scenario.DetachCount);
			AotSafeAssert.Equal<int?>(0, scenario.ConnectionCountInOnDetached);
			return Task.CompletedTask;
		});
	}

	[Fact]
	public async Task PlatformScenarioAttachesAgainAfterACameraSwitch()
	{
		using var scenario = new OutputScenario();

		await RunWithScenarioAsync(scenario, async (manager, view, token) =>
		{
			var cameras = await AppleCameraEnvironment.DiscoverCamerasThatCanRunAsync();
			DeviceTestCapabilities.Require(DeviceTestCapabilities.SecondCamera, cameras.Count >= 2, $"Needs two cameras (found {cameras.Count}).");
			var other = cameras.First(camera => camera.DeviceId != view.SelectedCamera?.DeviceId);

			view.SelectedCamera = other;
			await manager.UpdateCurrentCamera(other, token);

			Assert.Equal(2, scenario.CreateCount);
			Assert.Equal(2, scenario.AttachCount);
			Assert.Equal(other.DeviceId, scenario.SessionCameraDeviceId);
			Assert.Empty(scenario.ReportedErrors);
			manager.StopCameraPreview();
		});
	}

	async Task RunWithScenarioAsync(OutputScenario scenario, Func<CameraManager, CameraView, CancellationToken, Task> verify)
	{
		await RunWithConnectedManagerAsync(scenario, scenario.ReportedErrors, verify);
	}

	sealed class OutputScenario : PlatformCameraScenario, IDisposable
	{
		AVCaptureVideoDataOutput? output;

		public List<Exception> ReportedErrors { get; } = [];
		public int CreateCount { get; private set; }
		public int AttachCount { get; private set; }
		public int DetachCount { get; private set; }
		public int? ConnectionCountInOnAttached { get; private set; }
		public int? ConnectionCountInOnDetached { get; private set; }
		public string? SessionCameraDeviceId { get; private set; }

		protected override AVCaptureOutput CreateCaptureOutput(PlatformCameraSession session)
		{
			CreateCount++;
			SessionCameraDeviceId = session.Camera.DeviceId;
			return output = new AVCaptureVideoDataOutput();
		}

		protected override void OnAttached()
		{
			AttachCount++;
			ConnectionCountInOnAttached = output?.Connections.Length;
		}

		protected override void OnDetached()
		{
			DetachCount++;
			ConnectionCountInOnDetached = output?.Connections.Length;
			Dispose();
		}

		public void Dispose()
		{
			output?.Dispose();
			output = null;
		}
	}
}