#if ANDROID
using AndroidX.Camera.Core;
using AndroidX.Camera.Lifecycle;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
#elif IOS || MACCATALYST
using AVFoundation;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
#elif WINDOWS
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using Windows.Media.Capture;
#endif

namespace CommunityToolkit.Maui.DeviceTests;

#if ANDROID
[Category(TestCategory.CameraManagerAndroid)]
[Collection(TestCollections.PermanentAndroidGrants)]
public class CameraPlatformScenarioAndroidTests : CameraAndroidTestBase
{
	[Fact]
	public async Task ThrowingCreateUseCaseReportsOnceAndRunsNoHook()
	{
		SetupBuilder();
		var scenario = new UseCaseScenario { ThrowInCreateUseCase = true };

		await RunWithStreamingSessionAsync(async session =>
		{
			var report = Assert.Single(session.Errors.Errors);
			var scenarioException = Assert.IsType<CameraScenarioException>(report);
			Assert.Same(scenario, scenarioException.Scenario);
			Assert.Equal("Test CreateUseCase failure.", Assert.IsType<InvalidOperationException>(scenarioException.InnerException).Message);
			Assert.Equal(0, scenario.AttachCount);
			Assert.Equal(0, scenario.DetachCount);
			Assert.True(await IsNativelyBoundAsync(session.CameraPreview), "The preview did not keep running without the scenario.");
		}, createView: () => new CameraView { Scenario = scenario });
	}

	[Fact]
	public async Task PlatformScenarioIsBoundBeforeOnAttachedAndUnboundBeforeOnDetached()
	{
		SetupBuilder();
		var provider = await GetNativeCameraProviderAsync();
		var scenario = new UseCaseScenario { Provider = provider };

		await RunWithStreamingSessionAsync(async session =>
		{
			Assert.Equal(1, scenario.CreateCount);
			Assert.Equal(1, scenario.AttachCount);
			Assert.True(scenario.WasBoundInOnAttached);
			Assert.Equal(session.View.SelectedCamera?.DeviceId, scenario.SessionCameraDeviceId);
			Assert.Equal(0, scenario.DetachCount);

			session.Manager.StopCameraPreview();

			Assert.Equal(1, scenario.DetachCount);
			Assert.False(scenario.WasBoundInOnDetached);
			Assert.Empty(session.Errors.Errors);
			await Task.CompletedTask;
		}, createView: () => new CameraView { Scenario = scenario });
	}

	[Fact]
	public async Task PlatformScenarioAttachesAgainAfterACameraSwitch()
	{
		SetupBuilder();
		var cameras = await GetRealCamerasAsync();
		DeviceTestCapabilities.Require(DeviceTestCapabilities.SecondCamera, cameras.Count >= 2, "Needs two cameras to switch between; this device has one.");
		var scenario = new UseCaseScenario();

		await RunWithStreamingSessionAsync(async session =>
		{
			var first = session.View.SelectedCamera ?? throw new InvalidOperationException("The connected session has no selected camera.");
			var other = cameras.First(camera => camera.DeviceId != first.DeviceId);

			session.View.SelectedCamera = other;
			await session.Manager.UpdateCurrentCamera(other, CancellationToken.None).AsTask().WaitAsync(CameraTimeout);

			Assert.Equal(2, scenario.CreateCount);
			Assert.Equal(2, scenario.AttachCount);
			Assert.Equal(1, scenario.DetachCount);
			Assert.Equal(other.DeviceId, scenario.SessionCameraDeviceId);
			Assert.Empty(session.Errors.Errors);
		}, createView: () => new CameraView { Scenario = scenario });
	}

	sealed class UseCaseScenario : PlatformCameraScenario
	{
		ImageAnalysis? useCase;

		public ProcessCameraProvider? Provider { get; init; }
		public bool ThrowInCreateUseCase { get; init; }
		public int CreateCount { get; private set; }
		public int AttachCount { get; private set; }
		public int DetachCount { get; private set; }
		public bool? WasBoundInOnAttached { get; private set; }
		public bool? WasBoundInOnDetached { get; private set; }
		public string? SessionCameraDeviceId { get; private set; }

		bool? IsBound() => useCase is UseCase boundUseCase ? Provider?.IsBound(boundUseCase) : null;

		protected override UseCase CreateUseCase(PlatformCameraSession session)
		{
			CreateCount++;
			SessionCameraDeviceId = session.Camera.DeviceId;
			if (ThrowInCreateUseCase)
			{
				throw new InvalidOperationException("Test CreateUseCase failure.");
			}

			var builder = new ImageAnalysis.Builder();
			useCase = builder.Build() ?? throw new InvalidOperationException("CameraX did not build image analysis.");
			return useCase;
		}

		protected override void OnAttached()
		{
			AttachCount++;
			WasBoundInOnAttached = IsBound();
		}

		protected override void OnDetached()
		{
			DetachCount++;
			WasBoundInOnDetached = IsBound();
			useCase?.Dispose();
			useCase = null;
		}
	}
}
#elif IOS || MACCATALYST
[Category(TestCategory.CameraApple)]
[Collection(TestCollections.DisableParallelization)]
public class CameraPlatformScenarioTests : CameraHandlerTestBase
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
			Assert.Equal(0, scenario.ConnectionCountInOnDetached);
			return Task.CompletedTask;
		});
	}

	[Fact]
	public async Task PlatformScenarioAttachesAgainAfterACameraSwitch()
	{
		using var scenario = new OutputScenario();

		await RunWithScenarioAsync(scenario, async (manager, view, token) =>
		{
			var cameras = await AppleCameraEnvironment.DiscoverCamerasAsync();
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
#elif WINDOWS
[Category(TestCategory.CameraWindows)]
[Collection(TestCollections.DisableParallelization)]
public class CameraPlatformScenarioTests : CameraHandlerTestBase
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
#endif