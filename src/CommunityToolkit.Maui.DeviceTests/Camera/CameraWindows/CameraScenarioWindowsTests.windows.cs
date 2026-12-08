using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.DeviceTests;

// The test machines have no camera, so these tests run on WindowsScriptedMediaFoundation like CameraStartStopWindowsTests: the MediaCapture is
// real but never initialized, and the scope's frame source lookup returns null.
[Category(TestCategory.CameraWindows)]
[Collection(TestCollections.DisableParallelization)]
public class CameraScenarioWindowsTests : CameraHandlerTestBase
{
	static readonly TimeSpan timeout = TimeSpan.FromSeconds(10);

	[Fact]
	public async Task PlatformScenarioAttachesToTheMediaCaptureBeforeOnAttached()
	{
		await RunAsync(async (scope, mediaFoundation, errors) =>
		{
			var calls = new List<string>();
			var scenario = new RecordingScenario(calls);
			var camera = CameraStartStopWindowsTests.CreateCamera("scenario-device", WindowsCameraEnvironment.CreateJpegProperties(640, 480));
			scope.View.SelectedCamera = camera;

			await StartAsync(scope, mediaFoundation, scenario);
			var capture = scope.Access.MediaCapture;

			Assert.Equal(new[] { "attach-to-capture", "attached" }, calls);
			Assert.Same(capture, scenario.Session?.MediaCapture);
			Assert.Same(camera, scenario.Session?.Camera);
			Assert.Null(scenario.Session?.PreviewFrameSource);

			scope.Manager.StopCameraPreview();

			Assert.Equal(new[] { "attach-to-capture", "attached", "attachment-disposed", "detached" }, calls);
			Assert.Empty(errors.Errors);
		});
	}

	[Fact]
	public async Task ThrowingAttachToMediaCaptureReportsOnceAndRunsNoHook()
	{
		await RunAsync(async (scope, mediaFoundation, errors) =>
		{
			var scenario = new ThrowingScenario(ThrowingStep.AttachToMediaCapture);
			scope.View.SelectedCamera = CameraStartStopWindowsTests.CreateCamera("scenario-device", WindowsCameraEnvironment.CreateJpegProperties(640, 480));

			await StartAsync(scope, mediaFoundation, scenario);

			var exception = Assert.IsType<CameraScenarioException>(Assert.Single(errors.Errors));
			Assert.Same(scenario, exception.Scenario);
			Assert.Same(scenario.Failure, exception.InnerException);
			Assert.Equal(0, scenario.AttachedCount);
			Assert.Equal(0, scenario.DetachedCount);
			Assert.True(scope.Access.IsInitialized);
			Assert.NotNull(scope.Access.MediaCapture);
		});
	}

	[Fact]
	public async Task ThrowingOnAttachedOnWindowsDisposesTheAttachmentAndRunsOnDetached()
	{
		await RunAsync(async (scope, mediaFoundation, errors) =>
		{
			var scenario = new ThrowingScenario(ThrowingStep.OnAttached);
			scope.View.SelectedCamera = CameraStartStopWindowsTests.CreateCamera("scenario-device", WindowsCameraEnvironment.CreateJpegProperties(640, 480));

			await StartAsync(scope, mediaFoundation, scenario);

			var exception = Assert.IsType<CameraScenarioException>(Assert.Single(errors.Errors));
			Assert.Same(scenario, exception.Scenario);
			Assert.Same(scenario.Failure, exception.InnerException);
			Assert.Equal(1, scenario.Attachment.DisposeCount);
			Assert.Equal(1, scenario.AttachedCount);
			Assert.Equal(1, scenario.DetachedCount);

			scope.Manager.StopCameraPreview();

			Assert.Equal(1, scenario.Attachment.DisposeCount);
			Assert.Equal(1, scenario.DetachedCount);
		});
	}

	[Fact]
	public async Task ThrowingOnDetachedIsReportedOnStopButNotOnDispose()
	{
		await RunAsync(async (scope, mediaFoundation, errors) =>
		{
			var scenario = new ThrowingScenario(ThrowingStep.OnDetached);
			scope.View.SelectedCamera = CameraStartStopWindowsTests.CreateCamera("scenario-device", WindowsCameraEnvironment.CreateJpegProperties(640, 480));
			await StartAsync(scope, mediaFoundation, scenario);

			scope.Manager.StopCameraPreview();

			var exception = Assert.IsType<CameraScenarioException>(Assert.Single(errors.Errors));
			Assert.Same(scenario, exception.Scenario);
			Assert.Same(scenario.Failure, exception.InnerException);
			Assert.Equal(1, scenario.DetachedCount);

			await StartAsync(scope, mediaFoundation, scenario);
			scope.Manager.Dispose();

			Assert.Equal(2, scenario.DetachedCount);
			Assert.Single(errors.Errors);
		});
	}

	[Fact]
	public async Task PreviewEffectScenarioIsReportedAsUnsupported()
	{
		await RunAsync(async (scope, mediaFoundation, errors) =>
		{
			var scenario = new UnsupportedPreviewEffectScenario();
			scope.View.SelectedCamera = CameraStartStopWindowsTests.CreateCamera("scenario-device", WindowsCameraEnvironment.CreateJpegProperties(640, 480));

			await StartAsync(scope, mediaFoundation, scenario);

			var exception = Assert.IsType<CameraScenarioException>(Assert.Single(errors.Errors));
			Assert.Same(scenario, exception.Scenario);
			Assert.IsType<PlatformNotSupportedException>(exception.InnerException);
			Assert.Equal((0, 0), (scenario.AttachedCount, scenario.DetachedCount));
			Assert.True(scope.Access.IsInitialized);
		});
	}

	static async Task StartAsync(WindowsCameraManagerScope scope, WindowsScriptedMediaFoundation mediaFoundation, CameraScenario scenario)
	{
		using var deadline = new CancellationTokenSource(timeout);
		scope.View.Scenario = scenario;
		var startTask = scope.Manager.StartCameraPreview(deadline.Token);
		var resolution = await CameraStartStopWindowsTests.OpenTheCameraOfTheLatestStartAsync(mediaFoundation);
		resolution.Answer.SetResult(true);
		await startTask.WaitAsync(deadline.Token);
	}

	async Task RunAsync(Func<WindowsCameraManagerScope, WindowsScriptedMediaFoundation, CameraErrorRecorder, Task> test)
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			using var scope = new WindowsCameraManagerScope(MauiContext, new WindowsFakeCameraProvider { AvailableCameras = [CameraStartStopWindowsTests.CreateCamera("fake-scenario-device")] });
			using var errors = new CameraErrorRecorder(scope.View);
			scope.Manager.CreatePlatformView();
			var mediaFoundation = new WindowsScriptedMediaFoundation();
			mediaFoundation.ReplaceTheMediaFoundationOf(scope.Access);

			await test(scope, mediaFoundation, errors);
		});
	}

	enum ThrowingStep
	{
		AttachToMediaCapture,
		OnAttached,
		OnDetached
	}

	sealed class RecordedAttachment(List<string> calls) : IDisposable
	{
		public int DisposeCount { get; private set; }

		public void Dispose()
		{
			DisposeCount++;
			calls.Add("attachment-disposed");
		}
	}

	sealed class UnsupportedPreviewEffectScenario : PreviewEffectCameraScenario
	{
		public int AttachedCount { get; private set; }
		public int DetachedCount { get; private set; }

		protected override void OnAttached() => AttachedCount++;

		protected override void OnDetached() => DetachedCount++;
	}

	sealed class RecordingScenario(List<string> calls) : PlatformCameraScenario
	{
		public PlatformCameraSession? Session { get; private set; }

		protected override Task<IDisposable?> AttachToMediaCapture(PlatformCameraSession session, CancellationToken token)
		{
			Session = session;
			calls.Add("attach-to-capture");
			return Task.FromResult<IDisposable?>(new RecordedAttachment(calls));
		}

		protected override void OnAttached() => calls.Add("attached");

		protected override void OnDetached() => calls.Add("detached");
	}

	sealed class ThrowingScenario(ThrowingStep throwingStep) : PlatformCameraScenario
	{
		public InvalidOperationException Failure { get; } = new("The scenario failed on purpose.");
		public RecordedAttachment Attachment { get; } = new([]);
		public int AttachedCount { get; private set; }
		public int DetachedCount { get; private set; }

		protected override Task<IDisposable?> AttachToMediaCapture(PlatformCameraSession session, CancellationToken token) =>
			throwingStep is ThrowingStep.AttachToMediaCapture
				? throw Failure
				: Task.FromResult<IDisposable?>(Attachment);

		protected override void OnAttached()
		{
			AttachedCount++;
			if (throwingStep is ThrowingStep.OnAttached)
			{
				throw Failure;
			}
		}

		protected override void OnDetached()
		{
			DetachedCount++;
			if (throwingStep is ThrowingStep.OnDetached)
			{
				throw Failure;
			}
		}
	}
}