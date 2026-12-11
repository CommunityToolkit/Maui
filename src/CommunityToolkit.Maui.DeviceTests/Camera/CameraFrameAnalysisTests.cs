using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Handlers;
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
public partial class CameraFrameAnalysisTests : CameraAndroidTestBase
#else
[Collection(TestCollections.DisableParallelization)]
public partial class CameraFrameAnalysisTests : CameraHandlerTestBase
#endif
{
	[Theory]
	[InlineData(CameraFrameFormat.Gray8)]
	[InlineData(CameraFrameFormat.Bgra8888)]
	public async Task DeliversFramesWithValidRowsAfterStopAndRestart(CameraFrameFormat format)
	{
		await RunWithScenarioAsync(format, async run =>
		{
			var (manager, scenario, token) = (run.Manager, run.Scenario, run.Token);
			await run.PreviewStartedTask.WaitAsync(token);
			AssertFrame(await scenario.FrameTask.WaitAsync(token), format);
			AssertTimestampsAndRotation(await scenario.WaitForFramesAsync(5, token));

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
	public async Task ThrowingOnAttachedReportsOneErrorAndKeepsThePreview()
	{
		await RunWithScenarioAsync(CameraFrameFormat.Gray8, async run =>
		{
			var (manager, scenario, token) = (run.Manager, run.Scenario, run.Token);
			await run.PreviewStartedTask.WaitAsync(token);
			await Task.Delay(500, token);

			var report = Assert.Single(run.Reports.Snapshot());
			var scenarioException = Assert.IsType<CameraScenarioException>(report.Exception);
			Assert.Same(scenario, scenarioException.Scenario);
			Assert.Equal("Test OnAttached failure.", Assert.IsType<InvalidOperationException>(scenarioException.InnerException).Message);
			Assert.Equal(1, scenario.DetachCount);
			Assert.False(scenario.FrameTask.IsCompleted);
			manager.StopCameraPreview();
		}, configureScenario: scenario => scenario.ThrowOnAttached = true);
	}

	[Fact]
	public async Task ThrowingAnalyzeFrameReportsOneErrorPerSession()
	{
		await RunWithScenarioAsync(CameraFrameFormat.Gray8, async run =>
		{
			var (manager, scenario, token) = (run.Manager, run.Scenario, run.Token);
			await WaitUntilAsync(() => run.Reports.Snapshot().Count == 1, "The first frame failure was not reported.", token);
			var firstReport = run.Reports.Snapshot()[0];
			Assert.True(firstReport.IsMainThread);
			Assert.Same(scenario, Assert.IsType<CameraScenarioException>(firstReport.Exception).Scenario);

			await Task.Delay(1000, token);
			Assert.Single(run.Reports.Snapshot());

			manager.StopCameraPreview();
			await manager.StartCameraPreview(token);
			await WaitUntilAsync(() => run.Reports.Snapshot().Count == 2, "The next session did not report its frame failure.", token);
			manager.StopCameraPreview();
		}, configureScenario: scenario => scenario.ThrowOnEveryFrame = true, needsHandler: true);
	}

	[Fact]
	public async Task NoFrameIsAnalyzedDuringOrAfterOnDetached()
	{
		await RunWithScenarioAsync(CameraFrameFormat.Gray8, async run =>
		{
			var (manager, scenario, token) = (run.Manager, run.Scenario, run.Token);
			await run.PreviewStartedTask.WaitAsync(token);
			await scenario.FrameTask.WaitAsync(token);

			manager.StopCameraPreview();

			Assert.Equal(1, scenario.DetachCount);
			Assert.False(scenario.WasAnalyzingDuringDetach);
			var countAfterStop = scenario.AnalyzedFrameCount;
			await Task.Delay(500, token);
			Assert.Equal(countAfterStop, scenario.AnalyzedFrameCount);
		}, configureScenario: scenario => scenario.AnalysisDuration = TimeSpan.FromMilliseconds(200));
	}

	[Fact]
	public async Task ChangingTheScenarioBetweenSessionsAttachesOnlyTheNewOne()
	{
		await RunWithScenarioAsync(CameraFrameFormat.Gray8, async run =>
		{
			var (manager, firstScenario, token) = (run.Manager, run.Scenario, run.Token);
			await run.PreviewStartedTask.WaitAsync(token);
			await firstScenario.FrameTask.WaitAsync(token);
			manager.StopCameraPreview();

			var secondScenario = new RecordingScenario { FrameFormat = CameraFrameFormat.Gray8 };
			run.View.Scenario = secondScenario;
			await manager.StartCameraPreview(token);
			AssertFrame(await secondScenario.FrameTask.WaitAsync(token), CameraFrameFormat.Gray8);
			manager.StopCameraPreview();

			Assert.Equal(1, firstScenario.AttachCount);
			Assert.Equal(1, firstScenario.DetachCount);
			Assert.Equal(1, secondScenario.AttachCount);
			Assert.Equal(1, secondScenario.DetachCount);

			run.View.Scenario = null;
			await manager.StartCameraPreview(token);
			var countsWithoutScenario = (firstScenario.AnalyzedFrameCount, secondScenario.AnalyzedFrameCount);
			await Task.Delay(500, token);
			manager.StopCameraPreview();

			Assert.Equal(1, firstScenario.AttachCount);
			Assert.Equal(1, secondScenario.AttachCount);
			AotSafeAssert.Equal(countsWithoutScenario, (firstScenario.AnalyzedFrameCount, secondScenario.AnalyzedFrameCount));
			Assert.Empty(run.Reports.Snapshot());
		});
	}

	[Fact]
	public async Task CapturingWhileScanningDeliversAPhotoAndKeepsAnalyzing()
	{
#if ANDROID
		RequireStillCapture();
#endif
		await RunWithScenarioAsync(CameraFrameFormat.Gray8, async run =>
		{
			var (manager, scenario, token) = (run.Manager, run.Scenario, run.Token);
			await run.PreviewStartedTask.WaitAsync(token);
			await scenario.FrameTask.WaitAsync(token);

			using var photo = await run.View.CaptureImage(token);

			Assert.True(photo.Length > 0, "The capture returned an empty photo.");
			var countAfterCapture = scenario.AnalyzedFrameCount;
			await WaitUntilAsync(() => scenario.AnalyzedFrameCount > countAfterCapture, "No frame was analyzed after the capture.", token);
			Assert.Empty(run.Reports.Snapshot());
			manager.StopCameraPreview();
		}, needsHandler: true);
	}

#if ANDROID
	[Fact]
	public async Task DisposingWhileScanningDetachesOnceAndAnalyzesNoMoreFrames()
	{
		await RunWithScenarioAsync(CameraFrameFormat.Gray8, async run =>
		{
			var (manager, scenario, token) = (run.Manager, run.Scenario, run.Token);
			await scenario.FrameTask.WaitAsync(token);

			var executor = GetPrivateField<Java.Lang.Object>(manager, "frameAnalysisExecutor")!;
			// A global reference of the test keeps the Java executor reachable after Dispose released the managed peer.
			var reference = Android.Runtime.JNIEnv.NewGlobalRef(executor.Handle);
			try
			{
				Assert.False(IsExecutorShutdown(reference));

				manager.Dispose();

				Assert.True(IsExecutorShutdown(reference), "Dispose left the frame analysis executor running: its Java thread lives on.");
			}
			finally
			{
				Android.Runtime.JNIEnv.DeleteGlobalRef(reference);
			}

			Assert.Equal(1, scenario.DetachCount);
			Assert.Null(GetPrivateField<Java.Util.Concurrent.IExecutorService>(manager, "frameAnalysisExecutor"));
			var countAfterDispose = scenario.AnalyzedFrameCount;
			await Task.Delay(500, token);
			Assert.Equal(countAfterDispose, scenario.AnalyzedFrameCount);
			Assert.Empty(run.Reports.Snapshot());
		});
	}

	[Fact]
	public async Task RecordingDetachesAnalysisAndStoppingRecordingRestoresIt()
	{
		RequireVideoRecording();
		await RunWithScenarioAsync(CameraFrameFormat.Gray8, async run =>
		{
			var (manager, scenario, token) = (run.Manager, run.Scenario, run.Token);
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

#if IOS || MACCATALYST
	[Fact]
	public async Task RecordingPausesAnalysisOnlyOnOlderIOS()
	{
		await AppleCameraEnvironment.SkipUnlessCaptureSessionsStartPromptlyAsync();
		var microphoneStatus = AVFoundation.AVCaptureDevice.GetAuthorizationStatus(AVFoundation.AVAuthorizationMediaType.Audio);
		DeviceTestCapabilities.Require(DeviceTestCapabilities.MicrophonePermission, microphoneStatus is AVFoundation.AVAuthorizationStatus.Authorized,
			"Needs microphone permission to record without a prompt.");

		await RunWithScenarioAsync(CameraFrameFormat.Gray8, async run =>
		{
			var (manager, scenario, token) = (run.Manager, run.Scenario, run.Token);
			AssertFrame(await scenario.FrameTask.WaitAsync(token), CameraFrameFormat.Gray8);
			using var recording = new MemoryStream();
			await manager.StartVideoRecording(recording, token);

			var pausesAnalysis = OperatingSystem.IsIOS() && !OperatingSystem.IsIOSVersionAtLeast(16);
			Assert.Equal(pausesAnalysis ? 1 : 0, scenario.DetachCount);
			if (!pausesAnalysis)
			{
				AssertFrame(await scenario.WaitForNextFrameAsync(token), CameraFrameFormat.Gray8);
			}

			var movieOutput = new CameraManagerAccessor(manager).VideoOutput ?? throw new InvalidOperationException("No movie output.");
			await AssertHelpers.AssertEventually(() => movieOutput.Recording && movieOutput.RecordedDuration.Seconds > 0.3,
				timeout: 10000, message: "The movie output did not start recording.");
			await manager.StopVideoRecording(token);
			Assert.Equal(pausesAnalysis ? 2 : 1, scenario.AttachCount);
			AssertFrame(await scenario.WaitForNextFrameAsync(token), CameraFrameFormat.Gray8);
			manager.StopCameraPreview();
		});
	}
#endif

	// CameraView drops a report it dispatched to the main thread when the view has no handler, and frame failures arrive on the analysis thread.
	async Task RunWithScenarioAsync(CameraFrameFormat format, Func<ScenarioRun, Task> verifyScenario,
		bool includeRecordAudio = false, Action<RecordingScenario>? configureScenario = null, bool needsHandler = false)
	{
		SetupBuilder();
		RecordingScenario CreateScenario()
		{
			var scenario = new RecordingScenario { FrameFormat = format };
			configureScenario?.Invoke(scenario);
			return scenario;
		}

#if ANDROID
		EnsureCameraPermissions(includeRecordAudio);

		if (needsHandler)
		{
			using var handlerTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
			var handlerScenario = CreateScenario();
			var handlerReports = new ScenarioReports();
			using var provider = new CameraProvider();
			await RequireCameraAsync(provider, handlerTimeout.Token);
			var viewWithHandler = new CameraView { Scenario = handlerScenario };
			viewWithHandler.ErrorOccurred += handlerReports.Record;
			await RunWithCameraViewAsync(host => verifyScenario(new(host.Manager, host.View, handlerScenario, Task.CompletedTask, handlerReports, handlerTimeout.Token)), viewWithHandler, includeRecordAudio);
			return;
		}

		// Android reruns the body in a new activity with a new view when it recreated the runner's activity, so every attempt gets its own reports.
		var reports = new ScenarioReports();
		await RunWithSessionAsync(async session =>
		{
			using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
			await RequireCameraAsync(session.Provider, timeout.Token);
			await session.ConnectAsync(timeout.Token).WaitAsync(timeout.Token);
			Assert.True(session.LoadedCount > 0, "The camera preview did not start.");
			var scenario = Assert.IsType<RecordingScenario>(session.View.Scenario);
			await verifyScenario(new(session.Manager, session.View, scenario, Task.CompletedTask, reports, timeout.Token));
		}, createView: () =>
		{
			reports = new ScenarioReports();
			var view = new CameraView { Scenario = CreateScenario() };
			view.ErrorOccurred += reports.Record;
			return view;
		});
#else
		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
		var scenario = CreateScenario();
		var reports = new ScenarioReports();
		await InvokeOnMainThreadAsync(async () =>
		{
			using var view = new CameraView { Scenario = scenario };
			view.ErrorOccurred += reports.Record;
			using var provider = new CameraProvider();
			await RequireCameraAsync(provider, timeout.Token);

			if (needsHandler)
			{
				var handler = CreateHandler<CameraViewHandler>(view);
				try
				{
					// The handler starts the camera after ConnectHandler returns, and OnAttached replaces the source behind FrameTask
					await WaitUntilAsync(() => scenario.AttachCount > 0, "The handler did not attach the scenario.", timeout.Token);
					await verifyScenario(new(handler.CameraManager, view, scenario, Task.CompletedTask, reports, timeout.Token));
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}

				return;
			}

			var previewStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			using var manager = new CameraManager(MauiContext, view, provider, () => previewStarted.TrySetResult());
			manager.CreatePlatformView();
			await manager.ConnectCamera(timeout.Token);
			await verifyScenario(new(manager, view, scenario, previewStarted.Task, reports, timeout.Token));
		});
#endif
	}

	static async Task WaitUntilAsync(Func<bool> condition, string message, CancellationToken token)
	{
		while (!condition())
		{
			try
			{
				await Task.Delay(50, token);
			}
			catch (OperationCanceledException)
			{
				throw new Xunit.Sdk.XunitException(message);
			}
		}
	}

	static void AssertTimestampsAndRotation(IReadOnlyList<FrameDetails> frames)
	{
		var gaps = frames.Zip(frames.Skip(1), static (previous, next) => next.Timestamp - previous.Timestamp).Order().ToArray();
		var medianGap = gaps[gaps.Length / 2];
		Assert.InRange(medianGap, TimeSpan.FromMilliseconds(5), TimeSpan.FromSeconds(2));
		AotSafeAssert.All(frames, static frame => Assert.True(Enum.IsDefined(frame.Rotation)));
#if MACCATALYST || WINDOWS
		AotSafeAssert.All(frames, static frame => AotSafeAssert.Equal(CameraFrameRotation.None, frame.Rotation));
#endif
	}

	internal static async Task RequireCameraAsync(ICameraProvider provider, CancellationToken token)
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

	sealed record ScenarioRun(CameraManager Manager, CameraView View, RecordingScenario Scenario, Task PreviewStartedTask, ScenarioReports Reports, CancellationToken Token);

	sealed class ScenarioReports
	{
		readonly List<ScenarioReport> reports = [];

		public IReadOnlyList<ScenarioReport> Snapshot()
		{
			lock (reports)
			{
				return [.. reports];
			}
		}

		public void Record(object? sender, ErrorOccurredEventArgs e)
		{
			lock (reports)
			{
				reports.Add(new(e.Exception, MainThread.IsMainThread));
			}
		}
	}

	readonly record struct ScenarioReport(Exception Exception, bool IsMainThread);

	sealed partial class RecordingScenario : FrameAnalysisCameraScenario
	{
		readonly List<FrameDetails> frames = [];
		TaskCompletionSource<FrameDetails> frameSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
		int isAnalyzingFrame;
		int analyzedFrameCount;

		public Task<FrameDetails> FrameTask => Volatile.Read(ref frameSource).Task;
		public int AttachCount { get; private set; }
		public int DetachCount { get; private set; }
		public int AnalyzedFrameCount => Volatile.Read(ref analyzedFrameCount);
		public bool ThrowOnAttached { get; set; }
		public bool ThrowOnEveryFrame { get; set; }
		public TimeSpan AnalysisDuration { get; set; }
		public bool WasAnalyzingDuringDetach { get; private set; }

		public async Task<IReadOnlyList<FrameDetails>> WaitForFramesAsync(int count, CancellationToken token)
		{
			while (true)
			{
				lock (frames)
				{
					if (frames.Count >= count)
					{
						return [.. frames];
					}
				}

				await Task.Delay(50, token);
			}
		}

#if IOS || MACCATALYST
		public Task<FrameDetails> WaitForNextFrameAsync(CancellationToken token)
		{
			var nextFrameSource = new TaskCompletionSource<FrameDetails>(TaskCreationOptions.RunContinuationsAsynchronously);
			Volatile.Write(ref frameSource, nextFrameSource);
			return nextFrameSource.Task.WaitAsync(token);
		}
#endif

		protected override void OnAttached()
		{
			AttachCount++;
			Volatile.Write(ref frameSource, new(TaskCreationOptions.RunContinuationsAsynchronously));
			lock (frames)
			{
				frames.Clear();
			}

			if (ThrowOnAttached)
			{
				throw new InvalidOperationException("Test OnAttached failure.");
			}
		}

		protected override void OnDetached()
		{
			WasAnalyzingDuringDetach = Volatile.Read(ref isAnalyzingFrame) != 0;
			DetachCount++;
		}

		public override void AnalyzeFrame(CameraFrame frame)
		{
			Volatile.Write(ref isAnalyzingFrame, 1);
			try
			{
				if (ThrowOnEveryFrame)
				{
					throw new InvalidOperationException("Test AnalyzeFrame failure.");
				}

				var details = new FrameDetails(frame.Format, frame.Width, frame.Height, frame.RowStride,
					frame.GetRow(frame.Height - 1).Length, frame.Pixels.Length, frame.Rotation, frame.Timestamp);
				lock (frames)
				{
					frames.Add(details);
				}

				Volatile.Read(ref frameSource).TrySetResult(details);
				if (AnalysisDuration > TimeSpan.Zero)
				{
					Thread.Sleep(AnalysisDuration);
				}

				Interlocked.Increment(ref analyzedFrameCount);
			}
			finally
			{
				Volatile.Write(ref isAnalyzingFrame, 0);
			}
		}
	}

	readonly record struct FrameDetails(CameraFrameFormat Format, int Width, int Height, int RowStride, int RowLength, int PixelLength,
		CameraFrameRotation Rotation, TimeSpan Timestamp);
}