using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Media.Services;
using CommunityToolkit.Maui.Views;
using Windows.Devices.Enumeration;
using Windows.Media.Devices;

namespace CommunityToolkit.Maui.DeviceTests;

// A test cannot run a second app to hear it get quieter, so the tests check the state that makes Windows lower other apps' audio:
// OtherAppsAudioDucker.IsDucking is true exactly while its communications stream runs. The tone plays at a low volume, which Windows still counts
// as playing audio.
[Category(TestCategory.MediaManagerWindows)]
[Collection(TestCollections.DisableParallelization)]
public class MediaManagerAudioInterruptionWindowsTests : WinMediaTestBase
{
	const double quietVolume = 0.02;

	[Fact]
	public async Task DuckOthersLowersOtherAppsAudioOnlyWhileTheMediaPlays()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireAudioOutputAsync();
		var fixture = await OpenToneAsync(AudioInterruptionMode.DuckOthers);
		Assert.False(OtherAppsAudioDucker.IsDucking);

		// Act
		await InvokeOnMainThreadAsync(fixture.Manager.Play);

		// Assert
		await WaitUntilDuckingAsync(true);

		// Act
		await InvokeOnMainThreadAsync(fixture.Manager.Pause);

		// Assert
		await WaitUntilDuckingAsync(false);

		// Act
		await InvokeOnMainThreadAsync(fixture.Manager.Play);

		// Assert
		await WaitUntilDuckingAsync(true);

		// Act
		await InvokeOnMainThreadAsync(fixture.Manager.Stop);

		// Assert
		await WaitUntilDuckingAsync(false);
	}

	[Fact]
	public async Task DuckOthersStopsLoweringOtherAppsAudioWhenTheMediaEnds()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireAudioOutputAsync();
		var fixture = await OpenToneAsync(AudioInterruptionMode.DuckOthers, shouldLoopPlayback: false);

		// Act
		await InvokeOnMainThreadAsync(fixture.Manager.Play);
		await WaitUntilDuckingAsync(true);

		// Assert
		await WaitUntilDuckingAsync(false);
		Assert.Equal(MediaElementState.Stopped, fixture.View.CurrentState);
	}

	// Switching to DuckOthers at the end proves that the test would have seen the other mode lower the audio
	[Theory]
	[InlineData(AudioInterruptionMode.Default)]
	[InlineData(AudioInterruptionMode.MixWithOthers)]
	[InlineData(AudioInterruptionMode.NonInterrupting)]
	public async Task OtherModesLeaveOtherAppsAudioAloneUntilDuckOthersIsSet(AudioInterruptionMode mode)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireAudioOutputAsync();
		var fixture = await OpenToneAsync(mode);

		// Act
		await PlayForAMomentAsync(fixture);

		// Assert
		Assert.False(OtherAppsAudioDucker.IsDucking);

		// Act
		await SetModeAsync(fixture, AudioInterruptionMode.DuckOthers);

		// Assert
		await WaitUntilDuckingAsync(true);

		// Act
		await SetModeAsync(fixture, mode);

		// Assert
		await WaitUntilDuckingAsync(false);
	}

	[Fact]
	public async Task OtherAppsAudioComesBackWithTheLastPlayerThatDucks()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireAudioOutputAsync();
		var first = await OpenToneAsync(AudioInterruptionMode.DuckOthers);
		var second = await OpenToneAsync(AudioInterruptionMode.DuckOthers);
		await InvokeOnMainThreadAsync(first.Manager.Play);
		await InvokeOnMainThreadAsync(second.Manager.Play);
		await WaitUntilDuckingAsync(true);

		// Act
		await InvokeOnMainThreadAsync(first.Manager.Pause);
		await PlayForAMomentAsync(second);

		// Assert
		Assert.True(OtherAppsAudioDucker.IsDucking);

		// Act
		await InvokeOnMainThreadAsync(second.Manager.Dispose);

		// Assert
		await WaitUntilDuckingAsync(false);
	}

	[Fact]
	public async Task DuckOthersStopsLoweringOtherAppsAudioWhenTheSourceIsRemoved()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireAudioOutputAsync();
		var fixture = await OpenToneAsync(AudioInterruptionMode.DuckOthers);
		await InvokeOnMainThreadAsync(fixture.Manager.Play);
		await WaitUntilDuckingAsync(true);

		// Act
		await SetSourceAsync(fixture.View, null, fixture.Manager);

		// Assert
		await WaitUntilDuckingAsync(false);
	}

	[Fact]
	public async Task DuckOthersLeavesOtherAppsAudioAloneForMediaWithoutAudio()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireAudioOutputAsync();
		await RequireVideoRenderingAsync();
		var fixture = await CreateManagerAsync(view =>
		{
			view.AudioInterruptionMode = AudioInterruptionMode.DuckOthers;
			view.ShouldLoopPlayback = true;
		});
		await InvokeOnMainThreadAsync(fixture.Manager.UpdateShouldLoopPlayback);
		await OpenAsync(fixture.View, MediaSource.FromFile(WinMediaAssets.VideoPath), fixture.Manager);

		// Act
		await PlayForAMomentAsync(fixture);

		// Assert
		Assert.False(OtherAppsAudioDucker.IsDucking);
	}

	// A wrong answer would turn ducking off for the speakers of every laptop: they share a device container with the PC's Bluetooth radio
	[Fact]
	public async Task PlaybackDeviceOfThePcItselfIsNotABluetoothDevice()
	{
		// Arrange
		await RequireAudioOutputAsync();
		var playbackDevices = await DeviceInformation.FindAllAsync(MediaDevice.GetAudioRenderSelector(), ["System.Devices.ContainerId"]);
		var pcContainerId = new Guid("00000000-0000-0000-ffff-ffffffffffff");
		var pcDevice = playbackDevices.FirstOrDefault(device => device.Properties["System.Devices.ContainerId"] is Guid containerId && containerId == pcContainerId);
		SkipFor(pcDevice is null ? "every playback device is an external one" : null, "This PC has no playback device of its own");

		// Act
		var isBluetoothDevice = await OtherAppsAudioDucker.IsBluetoothDeviceAsync(Assert.IsType<DeviceInformation>(pcDevice));

		// Assert
		Assert.False(isBluetoothDevice);
	}

	async Task<WinMediaManagerFixture> OpenToneAsync(AudioInterruptionMode mode, bool shouldLoopPlayback = true)
	{
		var fixture = await CreateManagerAsync(view =>
		{
			view.AudioInterruptionMode = mode;
			view.ShouldLoopPlayback = shouldLoopPlayback;
			view.Volume = quietVolume;
		});

		// Without a handler, nothing applies the properties of the view
		await InvokeOnMainThreadAsync(() =>
		{
			fixture.Manager.UpdateVolume();
			fixture.Manager.UpdateShouldLoopPlayback();
			fixture.Manager.UpdateAudioInterruptionMode();
		});
		await OpenAsync(fixture.View, MediaSource.FromFile(WinMediaAssets.TonePath), fixture.Manager);
		return fixture;
	}

	static Task SetModeAsync(WinMediaManagerFixture fixture, AudioInterruptionMode mode) => InvokeOnMainThreadAsync(() =>
	{
		fixture.View.AudioInterruptionMode = mode;
		fixture.Manager.UpdateAudioInterruptionMode();
	});

	// Longer than the ducker waits for the audio session of media that has just started to play
	static async Task PlayForAMomentAsync(WinMediaManagerFixture fixture)
	{
		await InvokeOnMainThreadAsync(fixture.Manager.Play);
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Playing, "The media did not play.");
		var played = System.Diagnostics.Stopwatch.StartNew();
		await WaitUntilAsync(() => played.Elapsed > TimeSpan.FromSeconds(1.5), "The clock stopped.");
		Assert.Equal(MediaElementState.Playing, fixture.View.CurrentState);
	}

	static Task WaitUntilDuckingAsync(bool isDucking) =>
		WaitUntilAsync(() => OtherAppsAudioDucker.IsDucking == isDucking, $"{nameof(OtherAppsAudioDucker.IsDucking)} did not become {isDucking}.");
}
