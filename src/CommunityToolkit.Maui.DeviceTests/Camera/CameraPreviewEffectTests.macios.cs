using System.Diagnostics;
using AVFoundation;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Views;
using CoreFoundation;
using CoreGraphics;
using CoreImage;
using CoreMedia;
using Metal;
using MetalKit;
using UIKit;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class CameraPreviewEffectTests
{
	[Fact]
	public async Task SlowAnalysisDoesNotSlowThePreviewEffect()
	{
		await RunAsync(async run =>
		{
			await WaitUntilAsync(() => run.Effect.HookCallCount > 0, "The preview effect never ran.", TimeSpan.FromSeconds(10), run.Token);
			var callsBefore = run.Effect.HookCallCount;
			var analyzedBefore = run.Scenario.AnalyzedFrameCount;

			await Task.Delay(3000, run.Token);

			var calls = run.Effect.HookCallCount - callsBefore;
			var analyzed = run.Scenario.AnalyzedFrameCount - analyzedBefore;
			Assert.True(calls >= 30, $"The preview effect ran {calls} times in 3 s next to a slow analysis.");
			Assert.True(calls >= 3 * analyzed, $"The preview effect ran {calls} times, frame analysis {analyzed} times.");
		}, configureScenario: scenario => scenario.AnalysisDuration = TimeSpan.FromMilliseconds(300));
	}

	[Fact]
	public async Task PreviewEffectFramesMatchTheViewfinder()
	{
		await RunAsync(async run =>
		{
			await WaitUntilAsync(() => run.Effect.HookCallCount > 0, "The preview effect never ran.", TimeSpan.FromSeconds(10), run.Token);

			var size = run.Effect.LastFrameSize;
			Trace.TraceInformation($"Preview effect frame size: {size}");
#if MACCATALYST
			Assert.True(size.Width > size.Height, $"The Mac's camera frames are landscape, not {size}.");
#endif
			Assert.True(size.Width > 0 && size.Height > 0);
		});
	}

	[Fact]
	public async Task PlatformScenarioWithItsOwnVideoDataOutputRunsNextToAPreviewEffect()
	{
		var platformScenario = new VideoDataPlatformScenario();
		await RunAsync(async run =>
		{
			var isOlderIos = OperatingSystem.IsIOS() && !OperatingSystem.IsIOSVersionAtLeast(16);
			if (isOlderIos)
			{
				await WaitUntilAsync(() => run.Reports.Snapshot().Count is 1, "iOS 15 reported no preview effect failure.", TimeSpan.FromSeconds(10), run.Token);
				Assert.IsType<CameraPreviewEffectException>(run.Reports.Snapshot()[0].Exception);
				await WaitUntilAsync(() => platformScenario.FrameCount >= 10, "The scenario received no frames.", TimeSpan.FromSeconds(10), run.Token);
				return;
			}

			await WaitUntilAsync(() => platformScenario.FrameCount >= 10 && run.Effect.HookCallCount >= 10,
				$"The scenario got {platformScenario.FrameCount} frames and the preview effect {run.Effect.HookCallCount}.", TimeSpan.FromSeconds(10), run.Token);
			var session = new CameraManagerAccessor(run.Manager).CaptureSession;
			Trace.TraceInformation($"hardwareCost with two video data outputs: {session?.HardwareCost}");
			Assert.Empty(run.Reports.Snapshot());
		}, platformScenario: platformScenario);
	}

	[Fact]
	public async Task PreviewEffectKeepsRunningWhileRecording()
	{
		var microphoneStatus = AVCaptureDevice.GetAuthorizationStatus(AVAuthorizationMediaType.Audio);
		DeviceTestCapabilities.Require(DeviceTestCapabilities.MicrophonePermission, microphoneStatus is AVAuthorizationStatus.Authorized,
			"Needs microphone permission to record without a prompt.");
		var pausesTheEffect = OperatingSystem.IsIOS() && !OperatingSystem.IsIOSVersionAtLeast(16);
		Skip.If(pausesTheEffect, "iOS 15 pauses the preview effect while a video records.");

		await RunAsync(async run =>
		{
			await WaitUntilAsync(() => run.Effect.HookCallCount >= 10, "The preview effect never ran.", TimeSpan.FromSeconds(10), run.Token);
			using var recording = new MemoryStream();
			await run.Manager.StartVideoRecording(recording, run.Token);
			var callsAtTheStart = run.Effect.HookCallCount;

			await Task.Delay(2000, run.Token);

			Assert.True(run.Effect.HookCallCount - callsAtTheStart >= 10, "The preview effect stopped while the video recorded.");
			await run.Manager.StopVideoRecording(run.Token);
			run.Manager.StopCameraPreview();
		});
	}

	[Fact]
	public async Task ChangingThePreviewEffectWithoutAScenarioWhileRecordingTakesEffectWhenTheRecordingEnds()
	{
		var microphoneStatus = AVCaptureDevice.GetAuthorizationStatus(AVAuthorizationMediaType.Audio);
		DeviceTestCapabilities.Require(DeviceTestCapabilities.MicrophonePermission, microphoneStatus is AVAuthorizationStatus.Authorized,
			"Needs microphone permission to record without a prompt.");
		var pausesTheEffect = OperatingSystem.IsIOS() && !OperatingSystem.IsIOSVersionAtLeast(16);
		Skip.If(pausesTheEffect, "iOS 15 pauses the preview effect while a video records.");

		await RunAsync(async run =>
		{
			var access = new CameraManagerAccessor(run.Manager);
			bool HasEffectOutput() => access.CaptureSession?.Outputs.OfType<AVCaptureVideoDataOutput>().Any() is true;

			using var firstRecording = new MemoryStream();
			await StartVideoRecordingAsync(run, firstRecording);
			var firstMovieOutput = access.VideoOutput ?? throw new InvalidOperationException("No movie output.");
			await AssertHelpers.AssertEventually(() => firstMovieOutput.Recording && firstMovieOutput.RecordedDuration.Seconds > 0.3, timeout: 10000, message: "The movie output did not start recording.");

			var effect = new RecordingPreviewEffect();
			await SetPreviewEffectAsync(run, effect);
			await Task.Delay(1000, run.Token);
			Assert.False(HasEffectOutput(), "Setting the preview effect added its output to the session while a video recorded.");
			Assert.Equal(0, effect.HookCallCount);
			await AssertTheRecordingKeepsRunningAsync(firstMovieOutput, "the preview effect was set");

			await run.Manager.StopVideoRecording(run.Token);
			await WaitUntilAsync(() => effect.HookCallCount > 0, "The preview effect did not start when the recording ended.", TimeSpan.FromSeconds(10), run.Token);
			Assert.True(HasEffectOutput());
			Assert.True(firstRecording.Length > 100);
			AotSafeAssert.SequenceEqual("ftyp"u8.ToArray(), firstRecording.ToArray().AsSpan(4, 4).ToArray());

			using var secondRecording = new MemoryStream();
			await StartVideoRecordingAsync(run, secondRecording);
			var secondMovieOutput = access.VideoOutput ?? throw new InvalidOperationException("No movie output.");
			await AssertHelpers.AssertEventually(() => secondMovieOutput.Recording && secondMovieOutput.RecordedDuration.Seconds > 0.3, timeout: 10000, message: "The second movie output did not start recording.");

			await SetPreviewEffectAsync(run, null);
			var hookCallsAfterRemoval = effect.HookCallCount;
			await Task.Delay(500, run.Token);
			Assert.True(HasEffectOutput(), "Removing the preview effect took its output out of the session while a video recorded.");
			await AssertTheRecordingKeepsRunningAsync(secondMovieOutput, "the preview effect was removed");
			Assert.Equal(hookCallsAfterRemoval, effect.HookCallCount);

			await run.Manager.StopVideoRecording(run.Token);
			await AssertHelpers.AssertEventually(() => !HasEffectOutput(), timeout: 5000, message: "The preview effect's output stayed in the session after the recording ended.");

			Assert.Empty(run.Reports.Snapshot());
			Assert.True(secondRecording.Length > 100);
			AotSafeAssert.SequenceEqual("ftyp"u8.ToArray(), secondRecording.ToArray().AsSpan(4, 4).ToArray());
		}, startsWithEffectAndScenario: false);
	}

	static async Task AssertTheRecordingKeepsRunningAsync(AVCaptureMovieFileOutput movieOutput, string cause)
	{
		var durationBefore = movieOutput.RecordedDuration.Seconds;
		await Task.Delay(500);

		Assert.True(movieOutput.Recording, $"AVFoundation finished the recording after {cause}.");
		Assert.True(movieOutput.RecordedDuration.Seconds > durationBefore, $"The recording stopped growing after {cause}.");
	}

	async Task RunAsync(Func<EffectRun, Task> verifyEffect, Action<RecordingPreviewEffect>? configureEffect = null, Action<AnalyzingScenario>? configureScenario = null, PlatformCameraScenario? platformScenario = null, bool startsWithEffectAndScenario = true)
	{
		await AppleCameraEnvironment.SkipUnlessCaptureSessionsStartPromptlyAsync();
		DeviceTestCapabilities.Require(DeviceTestCapabilities.Camera, AppleCameraEnvironment.HasVideoCaptureDevice, $"Needs a camera ({AppleCameraEnvironment.DescribeCameraAccess()}).");
		DeviceTestCapabilities.Require(DeviceTestCapabilities.CameraPermission, AppleCameraEnvironment.IsCameraAuthorized, $"Needs the camera permission ({AppleCameraEnvironment.DescribeCameraAccess()}).");
		DeviceTestCapabilities.Require(DeviceTestCapabilities.Metal, MTLDevice.SystemDefault is not null, "Needs Metal.");
		SetupBuilder();

		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
		var reports = new EffectReports();
		var effect = new RecordingPreviewEffect();
		configureEffect?.Invoke(effect);
		CameraScenario scenario;
		if (platformScenario is not null)
		{
			scenario = platformScenario;
		}
		else
		{
			var analyzingScenario = new AnalyzingScenario();
			configureScenario?.Invoke(analyzingScenario);
			scenario = analyzingScenario;
		}

		var view = new CameraView { WidthRequest = 320, HeightRequest = 240 };
		if (startsWithEffectAndScenario)
		{
			view.Scenario = scenario;
			view.PreviewEffect = effect;
		}

		view.ErrorOccurred += reports.Record;

		await AttachAndRun<CameraViewHandler>(view, async handler =>
		{
			try
			{
				await view.OnLoadedAsync();
				var access = new CameraManagerAccessor(handler.CameraManager);
				// Running turns true before startRunning returns, and AVFoundation drops a configuration committed while it still starts the session
				await AssertHelpers.AssertEventually(() => access.IsInitialized && access.CaptureSession?.Running is true, timeout: 20000, message: "The handler did not start the camera session.");
				await verifyEffect(new EffectRun(handler.CameraManager, view, reports, timeout.Token) { PlatformView = handler.PlatformView });
			}
			finally
			{
				// AttachAndRun doesn't disconnect the handler, and a session left running takes the camera back from the next test's session
				await InvokeOnMainThreadAsync(() => ((IElementHandler)handler).DisconnectHandler());
			}
		});
	}

	static async Task StartVideoRecordingAsync(EffectRun run, Stream recording)
	{
		using var startTimeout = CancellationTokenSource.CreateLinkedTokenSource(run.Token);
		startTimeout.CancelAfter(TimeSpan.FromSeconds(15));
		try
		{
			await run.Manager.StartVideoRecording(recording, startTimeout.Token);
		}
		catch (OperationCanceledException) when (!run.Token.IsCancellationRequested)
		{
			throw new Xunit.Sdk.XunitException("AVFoundation never reported the start of the recording.");
		}
	}

	// The handler's mapper starts the new effect as soon as the property changes
	static Task SetPreviewEffectAsync(EffectRun run, CameraPreviewEffect? previewEffect) =>
		InvokeOnMainThreadAsync(() => run.View.PreviewEffect = previewEffect);

	static async Task AssertPreviewEffectIsRunningAsync(EffectRun run)
	{
		await WaitUntilAsync(() => run.Effect.HookCallCount >= 10, "The preview effect ran fewer than 10 times.", TimeSpan.FromSeconds(10), run.Token);
		Assert.Equal(0, run.Effect.OffMainThreadCallCount);
		await AssertHelpers.AssertEventually(async () => await IsMetalViewVisibleAsync(run), timeout: 10000, message: "The Metal view never showed a frame.");
	}

	static async Task AssertInvalidationFromABackgroundThreadAsync(EffectRun run)
	{
		var effect = run.Effect;
		await WaitUntilAsync(() => effect.HookCallCount > 0, "The preview effect never ran.", TimeSpan.FromSeconds(10), run.Token);
		effect.Throws = true;
		await WaitUntilAsync(() => run.Reports.Snapshot().Count is 1, "The failing preview effect was not reported.", TimeSpan.FromSeconds(10), run.Token);
		await AssertHelpers.AssertEventually(async () => !await IsMetalViewVisibleAsync(run), timeout: 5000, message: "The Metal view stayed visible after the failure.");

		effect.Throws = false;
		var callsBefore = effect.HookCallCount;
		await Task.Run(effect.Invalidate, run.Token);

		await WaitUntilAsync(() => effect.HookCallCount > callsBefore, "The invalidation did not make the effect run again.", TimeSpan.FromSeconds(10), run.Token);
		await AssertHelpers.AssertEventually(async () => await IsMetalViewVisibleAsync(run), timeout: 5000, message: "The Metal view did not show again.");
	}

	static Task<bool> IsMetalViewVisibleAsync(EffectRun run) =>
		InvokeOnMainThreadAsync(() => (run.PlatformView as UIView)?.Subviews.OfType<MTKView>().SingleOrDefault() is MTKView metalView && !metalView.Hidden);

	sealed partial class RecordingPreviewEffect
	{
		CGSize lastFrameSize;

		public CGSize LastFrameSize
		{
			get
			{
				lock (this)
				{
					return lastFrameSize;
				}
			}
		}

		public override CIImage? ApplyPreviewEffect(CIImage frame)
		{
			RecordHookCall();
			lock (this)
			{
				lastFrameSize = frame.Extent.Size;
			}

			return frame;
		}
	}

	sealed class VideoDataPlatformScenario : PlatformCameraScenario, IDisposable
	{
		readonly AVCaptureVideoDataOutput output = new();
		readonly FrameCounter frameCounter = new();
		readonly DispatchQueue queue = new("CommunityToolkit.Maui.DeviceTests.PlatformScenario");

		public int FrameCount => frameCounter.Count;

		public void Dispose()
		{
			output.Dispose();
			frameCounter.Dispose();
			queue.Dispose();
		}

		protected override AVCaptureOutput CreateCaptureOutput(PlatformCameraSession session) => output;

		protected override void OnAttached() => output.SetSampleBufferDelegate(frameCounter, queue);

		protected override void OnDetached() => output.SetSampleBufferDelegate(null, null);

		sealed class FrameCounter : AVCaptureVideoDataOutputSampleBufferDelegate
		{
			int count;

			public int Count => Volatile.Read(ref count);

			public override void DidOutputSampleBuffer(AVCaptureOutput captureOutput, CMSampleBuffer sampleBuffer, AVCaptureConnection connection)
			{
				using (sampleBuffer)
				{
					Interlocked.Increment(ref count);
				}
			}
		}
	}
}