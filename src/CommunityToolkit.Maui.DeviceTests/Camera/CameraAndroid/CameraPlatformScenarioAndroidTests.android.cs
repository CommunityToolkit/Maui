using AndroidX.Camera.Core;
using AndroidX.Camera.Lifecycle;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.CameraManagerAndroid)]
[Collection(TestCollections.PermanentAndroidGrants)]
public class CameraPlatformScenarioAndroidTests : CameraAndroidTestBase
{
	[Fact]
	public async Task ThrowingCreateUseCaseReportsOnceAndRunsNoHook()
	{
		SetupBuilder();

		await RunWithScenarioAsync(() => new UseCaseScenario { ThrowInCreateUseCase = true }, async (session, scenario) =>
		{
			var report = Assert.Single(session.Errors.Errors);
			var scenarioException = Assert.IsType<CameraScenarioException>(report);
			Assert.Same(scenario, scenarioException.Scenario);
			Assert.Equal("Test CreateUseCase failure.", Assert.IsType<InvalidOperationException>(scenarioException.InnerException).Message);
			Assert.Equal(0, scenario.AttachCount);
			Assert.Equal(0, scenario.DetachCount);
			Assert.True(await IsNativelyBoundAsync(session.CameraPreview), "The preview did not keep running without the scenario.");
		});
	}

	[Fact]
	public async Task ScenarioThatAnotherViewOwnsIsReportedAndRunsNoHook()
	{
		SetupBuilder();

		await RunWithScenarioAsync(() =>
		{
			var scenario = new UseCaseScenario();
			scenario.ClaimFor(new object());
			return scenario;
		}, async (session, scenario) =>
		{
			var report = Assert.Single(session.Errors.Errors);
			var scenarioException = Assert.IsType<CameraScenarioException>(report);
			Assert.Same(scenario, scenarioException.Scenario);
			Assert.Equal(0, scenario.CreateCount);
			Assert.Equal(0, scenario.AttachCount);
			Assert.Equal(0, scenario.DetachCount);
			Assert.True(await IsNativelyBoundAsync(session.CameraPreview), "The preview did not keep running without the scenario.");
		});
	}

	[Fact]
	public async Task PlatformScenarioIsBoundBeforeOnAttachedAndUnboundBeforeOnDetached()
	{
		SetupBuilder();
		var provider = await GetNativeCameraProviderAsync();

		await RunWithScenarioAsync(() => new UseCaseScenario { Provider = provider }, (session, scenario) =>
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
			return Task.CompletedTask;
		});
	}

	[Fact]
	public async Task PlatformScenarioAttachesAgainAfterACameraSwitch()
	{
		SetupBuilder();
		var cameras = await GetRealCamerasAsync();
		DeviceTestCapabilities.Require(DeviceTestCapabilities.SecondCamera, cameras.Count >= 2, "Needs two cameras to switch between; this device has one.");

		await RunWithScenarioAsync(() => new UseCaseScenario(), async (session, scenario) =>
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
		});
	}

	[Fact]
	public async Task ThrowingOnDetachedIsReportedOnStopButNotOnDispose()
	{
		SetupBuilder();

		await RunWithScenarioAsync(() => new UseCaseScenario { ThrowInOnDetached = true }, async (session, scenario) =>
		{
			session.Manager.StopCameraPreview();

			var report = Assert.IsType<CameraScenarioException>(Assert.Single(session.Errors.Errors));
			Assert.Same(scenario, report.Scenario);
			Assert.Equal("Test OnDetached failure.", Assert.IsType<InvalidOperationException>(report.InnerException).Message);

			await session.Manager.StartCameraPreview(CancellationToken.None).WaitAsync(CameraTimeout);
			Assert.Equal(2, scenario.AttachCount);
			session.Manager.Dispose();

			Assert.Equal(2, scenario.DetachCount);
			Assert.Single(session.Errors.Errors);
		});
	}

	// The failure is reported after the fallback bind, so a handler that stops the preview is not undone by the bind, the load and the initialization that follow the attach.
	[Fact]
	public async Task ScenarioAttachFailureRaisedByAStartCanStopThePreview()
	{
		SetupBuilder();
		EnsureCameraPermissions(includeRecordAudio: false);

		await RunWithSessionAsync(async session =>
		{
			// The connection starts the preview and reports the failure too, so the handler joins only for the start under test
			await session.ConnectAsync().WaitAsync(CameraTimeout);
			session.Manager.StopCameraPreview();
			var loadedCountBeforeTheStart = session.LoadedCount;
			var stopsThePreview = new EventHandler<ErrorOccurredEventArgs>((_, _) => session.Manager.StopCameraPreview());
			session.View.ErrorOccurred += stopsThePreview;

			try
			{
				await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.Manager.StartCameraPreview(CancellationToken.None).WaitAsync(CameraTimeout));
			}
			finally
			{
				session.View.ErrorOccurred -= stopsThePreview;
			}

			Assert.Equal(2, session.Errors.Errors.Count);
			Assert.All(session.Errors.Errors, error => Assert.IsType<CameraScenarioException>(error));
			Assert.False(GetPrivateField<bool>(session.Manager, "isInitialized"), "The start initialized the manager after a handler stopped the preview.");
			Assert.Equal(loadedCountBeforeTheStart, session.LoadedCount);
			Assert.False(await IsNativelyBoundAsync(session.CameraPreview), "The preview is still bound after a handler stopped it.");
		}, createView: () => new CameraView { Scenario = new UseCaseScenario { ThrowInCreateUseCase = true } });
	}

	// The scenario is created for every attempt: Android reruns the body in a new activity with a new view when it recreated the runner's activity.
	Task RunWithScenarioAsync(Func<UseCaseScenario> createScenario, Func<ManagerSession, UseCaseScenario, Task> verifyScenario) =>
		RunWithStreamingSessionAsync(session => verifyScenario(session, Assert.IsType<UseCaseScenario>(session.View.Scenario)),
			createView: () => new CameraView { Scenario = createScenario() });

	sealed class UseCaseScenario : PlatformCameraScenario
	{
		ImageAnalysis? useCase;

		public ProcessCameraProvider? Provider { get; init; }
		public bool ThrowInCreateUseCase { get; init; }
		public bool ThrowInOnDetached { get; init; }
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

			if (ThrowInOnDetached)
			{
				throw new InvalidOperationException("Test OnDetached failure.");
			}
		}
	}
}