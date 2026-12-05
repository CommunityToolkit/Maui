using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

#if ANDROID
[Category(TestCategory.CameraManagerAndroid)]
#elif IOS || MACCATALYST
[Category(TestCategory.CameraApple)]
#elif WINDOWS
[Category(TestCategory.CameraWindows)]
#endif
#if ANDROID
[Collection(TestCollections.PermanentAndroidGrants)]
public class CameraFrameAnalysisTests : CameraAndroidTestBase
#else
[Collection(TestCollections.DisableParallelization)]
public class CameraFrameAnalysisTests : CameraHandlerTestBase
#endif
{
	[Theory]
	[InlineData(CameraFrameFormat.Gray8)]
	[InlineData(CameraFrameFormat.Bgra8888)]
	public async Task DeliversFramesWithValidRowsAfterStopAndRestart(CameraFrameFormat format)
	{
		await RunWithScenarioAsync(format, async (manager, scenario, previewStartedTask, token) =>
		{
			await previewStartedTask.WaitAsync(token);
			AssertFrame(await scenario.FrameTask.WaitAsync(token), format);

			manager.StopCameraPreview();
			Assert.Equal(1, scenario.DetachCount);

			await manager.StartCameraPreview(token);
			AssertFrame(await scenario.FrameTask.WaitAsync(token), format);
			manager.StopCameraPreview();
			Assert.Equal(2, scenario.AttachCount);
			Assert.Equal(2, scenario.DetachCount);
		});
	}

	[Fact]
	public async Task UnsupportedFormatLeavesPreviewAvailable()
	{
		await RunWithScenarioAsync(CameraFrameFormat.Unknown, async (manager, scenario, previewStartedTask, token) =>
		{
			await previewStartedTask.WaitAsync(token);
			Assert.False(scenario.FrameTask.IsCompleted);
			manager.StopCameraPreview();
			Assert.Equal(scenario.AttachCount, scenario.DetachCount);
		});
	}

#if ANDROID
	[Fact]
	public async Task RecordingDetachesAnalysisAndStoppingRecordingRestoresIt()
	{
		RequireVideoRecording();
		await RunWithScenarioAsync(CameraFrameFormat.Gray8, async (manager, scenario, _, token) =>
		{
			AssertFrame(await scenario.FrameTask.WaitAsync(token), CameraFrameFormat.Gray8);

			using var recording = new MemoryStream();
			var previousFiles = ListRecordingFiles();
			await manager.StartVideoRecording(recording, token);
			Assert.Equal(1, scenario.DetachCount);
			await WaitForRecordedVideoAsync(previousFiles);
			await manager.StopVideoRecording(token);
			Assert.Equal(2, scenario.AttachCount);
			AssertFrame(await scenario.FrameTask.WaitAsync(token), CameraFrameFormat.Gray8);
			manager.StopCameraPreview();
		}, includeRecordAudio: true);
	}
#endif

	async Task RunWithScenarioAsync(CameraFrameFormat format, Func<CameraManager, RecordingScenario, Task, CancellationToken, Task> verifyScenario,
		bool includeRecordAudio = false)
	{
		SetupBuilder();
		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
#if ANDROID
		EnsureCameraPermissions(includeRecordAudio);
		await RunWithSessionAsync(async session =>
		{
			await RequireCameraAsync(session.Provider, timeout.Token);
			await session.ConnectAsync(timeout.Token).WaitAsync(timeout.Token);
			Assert.True(session.LoadedCount > 0, "The camera preview did not start.");
			var scenario = Assert.IsType<RecordingScenario>(session.View.Scenario);
			await verifyScenario(session.Manager, scenario, Task.CompletedTask, timeout.Token);
		}, createView: () => new CameraView { Scenario = new RecordingScenario { PreferredFormat = format } });
#else
		await InvokeOnMainThreadAsync(async () =>
		{
			var scenario = new RecordingScenario { PreferredFormat = format };
			using var view = new CameraView { Scenario = scenario };
			using var provider = new CameraProvider();
			await RequireCameraAsync(provider, timeout.Token);
			var previewStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			using var manager = new CameraManager(MauiContext, view, provider, () => previewStarted.TrySetResult());
			manager.CreatePlatformView();
			await manager.ConnectCamera(timeout.Token);
			await verifyScenario(manager, scenario, previewStarted.Task, timeout.Token);
		});
#endif
	}

	static async Task RequireCameraAsync(ICameraProvider provider, CancellationToken token)
	{
		await provider.RefreshAvailableCameras(token);
		DeviceTestCapabilities.Require(DeviceTestCapabilities.Camera, provider.AvailableCameras?.Count > 0, "Needs a camera to deliver frames.");
#if IOS || MACCATALYST
		var permission = await Permissions.CheckStatusAsync<Permissions.Camera>();
		DeviceTestCapabilities.Require(DeviceTestCapabilities.CameraPermission, permission is PermissionStatus.Granted, "Needs camera permission.");
#endif
	}

	static void AssertFrame(FrameDetails frame, CameraFrameFormat format)
	{
		AotSafeAssert.Equal(format, frame.Format);
		Assert.True(frame.Width > 0 && frame.Height > 0);
		Assert.Equal(frame.Width * (format is CameraFrameFormat.Gray8 ? 1 : 4), frame.RowLength);
		Assert.True(frame.RowStride >= frame.RowLength);
		Assert.Equal((frame.Height - 1) * frame.RowStride + frame.RowLength, frame.PixelLength);
	}

	sealed class RecordingScenario : FrameAnalysisCameraScenario
	{
		TaskCompletionSource<FrameDetails> frameSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task<FrameDetails> FrameTask => Volatile.Read(ref frameSource).Task;
		public int AttachCount { get; private set; }
		public int DetachCount { get; private set; }

		public override void OnAttached()
		{
			AttachCount++;
			Volatile.Write(ref frameSource, new(TaskCreationOptions.RunContinuationsAsynchronously));
		}

		public override void OnDetached() => DetachCount++;

		public override void OnFrameReceived(CameraFrame frame)
		{
			Volatile.Read(ref frameSource).TrySetResult(new(frame.Format, frame.Width, frame.Height, frame.RowStride,
				frame.GetRow(frame.Height - 1).Length, frame.Pixels.Length));
		}
	}

	readonly record struct FrameDetails(CameraFrameFormat Format, int Width, int Height, int RowStride, int RowLength, int PixelLength);
}
