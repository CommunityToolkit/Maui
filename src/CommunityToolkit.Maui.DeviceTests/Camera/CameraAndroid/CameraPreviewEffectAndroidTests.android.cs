using Android.Views;
using AndroidX.Camera.Core;
using AndroidX.Camera.View;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class CameraPreviewEffectTests
{
	[Fact]
	public async Task PreviewEffectIsVisibleOnTheViewfinder()
	{
		await RunAsync(async run =>
		{
			var previewView = Assert.IsType<PreviewView>(run.PlatformView);

			Assert.Equal(PreviewView.ImplementationMode.Compatible, await InvokeOnMainThreadAsync(previewView.GetImplementationMode));
			await AssertViewfinderUsesATextureViewAsync(previewView);
			Assert.Equal(1, run.Effect.HookCallCount);
			await AssertPreviewEffectIsRunningAsync(run);
			Assert.Empty(run.Reports.Snapshot());
		});
	}

	[Fact]
	public async Task ViewfinderWithAPreviewEffectFollowsTheScreenWhenOnlyTheDeviceTurns()
	{
		await RunAsync(async run =>
		{
			var session = run.Session ?? throw new InvalidOperationException("No session.");
			var previewView = Assert.IsType<PreviewView>(run.PlatformView);
			var orientationListener = session.Native<OrientationEventListener>("orientationListener") ?? throw new InvalidOperationException("The manager has no orientation listener.");

			// One main-thread block, so that the sensor's next real reading can't overwrite the turn before it is read
			var (screenRotation, previewRotation, captureRotation) = await InvokeOnMainThreadAsync(() =>
			{
				var screen = previewView.Display ?? throw new InvalidOperationException("The viewfinder is not on a screen.");
				var rotationOfScreen = (int)screen.Rotation;
				orientationListener.OnOrientationChanged(rotationOfScreen == (int)SurfaceOrientation.Rotation270 ? 180 : 90);
				return (rotationOfScreen, session.CameraPreview.TargetRotation, session.ImageCapture.TargetRotation);
			});

			Assert.Equal(screenRotation, previewRotation);
			Assert.NotEqual(screenRotation, captureRotation);
		});
	}

	[Fact]
	public async Task ViewfinderWithAPreviewEffectFollowsTheScreenWhenOnlyTheScreenTurns()
	{
		await RunAsync(async run =>
		{
			var session = run.Session ?? throw new InvalidOperationException("No session.");
			var previewView = Assert.IsType<PreviewView>(run.PlatformView);
			var screenListener = session.Native<Android.Hardware.Display.DisplayManager.IDisplayListener>("screenRotationListener") ?? throw new InvalidOperationException("The manager has no screen listener.");

			var (screenRotation, previewRotation) = await InvokeOnMainThreadAsync(() =>
			{
				var screen = previewView.Display ?? throw new InvalidOperationException("The viewfinder is not on a screen.");
				var rotationOfScreen = (int)screen.Rotation;
				// As if the screen turned after the device's last report, which left the Preview at the old rotation
				session.CameraPreview.TargetRotation = (rotationOfScreen + 1) % 4;
				screenListener.OnDisplayChanged(screen.DisplayId);
				return (rotationOfScreen, session.CameraPreview.TargetRotation);
			});

			Assert.Equal(screenRotation, previewRotation);
		});
	}

	[Fact]
	public async Task RemovingThePreviewEffectShowsTheCameraAgainAndRestoresTheModeAtTheEnd()
	{
		await RunAsync(async run =>
		{
			var previewView = Assert.IsType<PreviewView>(run.PlatformView);
			await AssertPreviewEffectIsRunningAsync(run);

			await SetPreviewEffectAsync(run, null);

			await AssertHelpers.AssertEventually(async () => !await IsPreviewMagentaAsync(previewView), timeout: 10000, message: "The viewfinder still showed the removed effect.");
			Assert.Equal(PreviewView.ImplementationMode.Compatible, await InvokeOnMainThreadAsync(previewView.GetImplementationMode));

			await InvokeOnMainThreadAsync(run.Manager.StopCameraPreview);
			Assert.Equal(PreviewView.ImplementationMode.Performance, await InvokeOnMainThreadAsync(previewView.GetImplementationMode));
		});
	}

	[Fact]
	public async Task SettingAPreviewEffectWhileRunningSwitchesTheViewfinderWithoutARebind()
	{
		await RunAsync(async run =>
		{
			var session = run.Session ?? throw new InvalidOperationException("No session.");
			var previewView = Assert.IsType<PreviewView>(run.PlatformView);
			Assert.Equal(PreviewView.ImplementationMode.Performance, await InvokeOnMainThreadAsync(previewView.GetImplementationMode));
			var (surfaceViewCountBefore, _) = await GetViewfinderSurfaceCountsAsync(previewView);
			Skip.If(surfaceViewCountBefore is 0, "This device already uses a TextureView in Performance mode, so it can't show the switch. Cover it with hardware check H1.");
			Assert.False(await IsPreviewMagentaAsync(previewView));
			var cameraBefore = session.Native<ICamera>("camera");

			var effect = new RecordingPreviewEffect();
			await SetPreviewEffectAsync(run, effect);

			Assert.Equal(PreviewView.ImplementationMode.Compatible, await InvokeOnMainThreadAsync(previewView.GetImplementationMode));
			await AssertHelpers.AssertEventually(async () => (await GetViewfinderSurfaceCountsAsync(previewView)) == (0, 1), timeout: 10000, message: "The viewfinder never switched to a TextureView.");
			await AssertHelpers.AssertEventually(async () => await IsPreviewMagentaAsync(previewView), timeout: 10000, message: "The viewfinder never showed the effect that was set while it ran.");
			Assert.Same(cameraBefore, session.Native<ICamera>("camera"));
			AotSafeAssert.Equal((1, 0), (run.Scenario.AttachCount, run.Scenario.DetachCount));
			Assert.Empty(run.Reports.Snapshot());
		}, withPreviewEffect: false);
	}

	[Fact]
	public async Task ThrowingCreateRenderEffectReportsAndRetriesOnInvalidation()
	{
		await RunAsync(async run =>
		{
			var session = run.Session ?? throw new InvalidOperationException("No session.");
			var previewView = Assert.IsType<PreviewView>(run.PlatformView);
			var effect = run.Effect;
			await WaitUntilAsync(() => run.Reports.Snapshot().Count is 1, "The failing effect was not reported.", TimeSpan.FromSeconds(10), run.Token);
			Assert.Same(effect, Assert.IsType<CameraPreviewEffectException>(run.Reports.Snapshot()[0].Exception).PreviewEffect);
			Assert.False(await IsPreviewMagentaAsync(previewView));
			Assert.True(await IsNativelyBoundAsync(session.CameraPreview), "The preview did not keep running without the effect.");

			effect.Throws = false;
			await InvokeOnMainThreadAsync(effect.Invalidate);

			await AssertHelpers.AssertEventually(async () => await IsPreviewMagentaAsync(previewView), timeout: 10000, message: "The invalidation did not bring the effect back.");
			Assert.Single(run.Reports.Snapshot());
		}, configureEffect: effect => effect.Throws = true);
	}

	[Fact]
	public async Task PreviewEffectBelowAndroid12IsReportedOnEveryStart()
	{
		Skip.If(OperatingSystem.IsAndroidVersionAtLeast(31), "Needs Android 11 (API 30) or earlier.");

		await RunAsync(async run =>
		{
			var session = run.Session ?? throw new InvalidOperationException("No session.");
			await WaitUntilAsync(() => run.Reports.Snapshot().Count is 1, "The preview effect was not reported at the start.", TimeSpan.FromSeconds(10), run.Token);
			Assert.IsType<PlatformNotSupportedException>(Assert.IsType<CameraPreviewEffectException>(run.Reports.Snapshot()[0].Exception).InnerException);
			Assert.True(await IsNativelyBoundAsync(session.CameraPreview), "The preview did not keep running without the effect.");

			run.Manager.StopCameraPreview();
			await run.Manager.StartCameraPreview(run.Token);
			await WaitUntilAsync(() => run.Reports.Snapshot().Count is 2, "The next start did not report the preview effect.", TimeSpan.FromSeconds(10), run.Token);

			await SetPreviewEffectAsync(run, new RecordingPreviewEffect());
			await WaitUntilAsync(() => run.Reports.Snapshot().Count is 3, "Setting an effect while the preview ran was not reported.", TimeSpan.FromSeconds(10), run.Token);
		}, allowsOlderAndroid: true);
	}

	[Fact]
	public async Task PreviewEffectOnAnAppViewfinderRestoresItsMode()
	{
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(31), "Preview effects need Android 12 (API 31) or later.");
		SetupBuilder();
		EnsureCameraPermissions();
		var view = CreateViewWithEffect(null, null);
		var session = await CreateSessionAsync(createPlatformView: false, view: view);
		PreviewView? previewViewOfTheApp = null;

		await InvokeOnMainThreadAsync(() =>
		{
			previewViewOfTheApp = new PreviewView(AppContext);
			previewViewOfTheApp.SetImplementationMode(PreviewView.ImplementationMode.Performance ?? throw new InvalidOperationException("AndroidX has no Performance mode."));
			session.Manager.AdoptPlatformView(previewViewOfTheApp);
		});
		session.PreviewView = previewViewOfTheApp;

		await HostAsync(async () =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);
			await WaitUntilCameraIsStreamingAsync(session);

			Assert.Equal(PreviewView.ImplementationMode.Compatible, await InvokeOnMainThreadAsync(previewViewOfTheApp!.GetImplementationMode));
			await AssertViewfinderUsesATextureViewAsync(previewViewOfTheApp!);
			await AssertHelpers.AssertEventually(async () => await IsPreviewMagentaAsync(previewViewOfTheApp!), timeout: 10000, message: "The app's viewfinder never showed the effect.");

			await InvokeOnMainThreadAsync(session.Manager.StopCameraPreview);
			Assert.Equal(PreviewView.ImplementationMode.Performance, await InvokeOnMainThreadAsync(previewViewOfTheApp!.GetImplementationMode));
		}, previewViewOfTheApp!);
	}

	[Fact]
	public async Task PreviewEffectStaysOnWhileRecording()
	{
		RequireVideoRecording();
		var before = ListRecordingFiles();

		await RunAsync(async run =>
		{
			var previewView = Assert.IsType<PreviewView>(run.PlatformView);
			var effect = run.Effect;
			await AssertPreviewEffectIsRunningAsync(run);
			var callsBeforeTheRecording = effect.HookCallCount;
			using var recording = new MemoryStream();

			await run.Manager.StartVideoRecording(recording, run.Token);
			await WaitForRecordedVideoAsync(before);

			Assert.Equal(PreviewView.ImplementationMode.Compatible, await InvokeOnMainThreadAsync(previewView.GetImplementationMode));
			await AssertHelpers.AssertEventually(async () => await IsPreviewMagentaAsync(previewView), timeout: 10000, message: "The effect was not shown while recording.");
			Assert.Equal(callsBeforeTheRecording + 1, effect.HookCallCount);

			await run.Manager.StopVideoRecording(run.Token);

			Assert.Equal(callsBeforeTheRecording + 2, effect.HookCallCount);
		}, includeRecordAudio: true);
	}

	[Fact]
	public async Task SettingAPreviewEffectDuringARecordingKeepsTheRecording()
	{
		RequireVideoRecording();
		var before = ListRecordingFiles();

		await RunAsync(async run =>
		{
			var previewView = Assert.IsType<PreviewView>(run.PlatformView);
			var session = run.Session ?? throw new InvalidOperationException("No session.");
			using var recording = new MemoryStream();
			await run.Manager.StartVideoRecording(recording, run.Token);
			await WaitForRecordedVideoAsync(before);

			await SetPreviewEffectAsync(run, new RecordingPreviewEffect());

			var recordingState = session.Native<VideoRecordingState>("videoRecordingState") ?? throw new InvalidOperationException("No recording state.");
			await CameraManagerVideoAndroidTests.AssertTheRecordingKeepsRunningAsync(recordingState, "the preview effect was set");
			await AssertViewfinderUsesATextureViewAsync(previewView);
			await AssertHelpers.AssertEventually(async () => await IsPreviewMagentaAsync(previewView), timeout: 10000, message: "The effect was not shown after it was set during the recording.");
			await run.Manager.StopVideoRecording(run.Token);

			Assert.True(recording.Length > 0, "The recording that was running when the effect was set delivered no video.");
			Assert.Empty(run.Reports.Snapshot());
		}, withPreviewEffect: false, includeRecordAudio: true);
	}
}