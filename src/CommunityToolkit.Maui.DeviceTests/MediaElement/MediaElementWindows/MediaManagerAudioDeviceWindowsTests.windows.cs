using System.Runtime.CompilerServices;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.Logging;
using Windows.Foundation;
using Windows.Media.Devices;
using Windows.Media.Playback;

namespace CommunityToolkit.Maui.DeviceTests;

// No test needs an audio device: most name and list the devices in place of Windows, and the one that asks Windows passes without any.
[Category(TestCategory.MediaManagerWindows)]
[Collection(TestCollections.DisableParallelization)]
public class MediaManagerAudioDeviceWindowsTests : WinMediaTestBase
{
	static readonly MediaManager.AudioOutputDevice speakers = new("speakers", IsHeadphones: false);
	static readonly MediaManager.AudioOutputDevice display = new("display", IsHeadphones: false);
	static readonly MediaManager.AudioOutputDevice headphones = new("headphones", IsHeadphones: true);
	static readonly MediaManager.AudioOutputDevice headset = new("headset", IsHeadphones: true);

	[Theory]
	[InlineData("headphones", "speakers", "speakers", true)]
	[InlineData("headphones", "speakers", "speakers,headphones", false)]
	[InlineData("headphones", "", "", true)]
	[InlineData("speakers", "headphones", "headphones", false)]
	[InlineData("speakers", "headphones", "speakers,headphones", false)]
	[InlineData("speakers", "HEADPHONES", "headphones", false)]
	[InlineData("headphones", "headset", "headset,speakers", false)]
	[InlineData("display", "speakers", "speakers", true)]
	[InlineData("", "speakers", "speakers", false)]
	[InlineData("HEADPHONES", "speakers", "headphones,speakers", false)]
	public void AudioMovesAwayFromARemovedDeviceOnlyWhenItIsGoneAndNoHeadphonesTakeOver(string previousDeviceId, string newDeviceId, string listedDeviceIds, bool expected)
	{
		// Arrange
		MediaManager.AudioOutputDevice[] availableDevices = [.. new[] { speakers, display, headphones, headset }.Where(device => listedDeviceIds.Split(',').Contains(device.Id))];

		// Act
		var isMovingAway = MediaManager.IsAudioMovingAwayFromARemovedDevice(previousDeviceId, newDeviceId, availableDevices);

		// Assert
		Assert.Equal(expected, isMovingAway);
	}

	[Theory]
	[InlineData(AudioInterruptionMode.DoNotMix)]
	[InlineData(AudioInterruptionMode.MixWithOthers)]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible)]
	public async Task RemovedAudioDevicePausesAudibleMedia(AudioInterruptionMode mode)
	{
		// Arrange
		SetupWindowsBuilder();
		var fixture = await PlayThroughHeadphonesAsync(view => view.AudioInterruptionMode = mode);

		// Act
		await ChangeDefaultDeviceAsync(fixture, speakers, ListDevices(speakers));

		// Assert
		await WaitUntilPausedAsync(fixture);
	}

	[Fact]
	public async Task NewDefaultAudioDeviceLeavesMediaPlayingWhileThePreviousOneExists()
	{
		// Arrange
		SetupWindowsBuilder();
		var fixture = await PlayThroughHeadphonesAsync();

		// Act
		await ChangeDefaultDeviceAsync(fixture, speakers, ListDevices(speakers, headphones));

		// Assert
		AssertNotPausedByTheManager(fixture);

		// Act
		// The headphones, which nothing plays through any more, leave in the meantime
		await ChangeDefaultDeviceAsync(fixture, display, ListDevices(speakers, display));

		// Assert
		AssertNotPausedByTheManager(fixture);

		// Act
		// Shows that the same media does pause once the device that plays it leaves
		await ChangeDefaultDeviceAsync(fixture, speakers, ListDevices(speakers));

		// Assert
		await WaitUntilPausedAsync(fixture);
	}

	[Fact]
	public async Task PluggingInHeadphonesLeavesMediaPlayingWhenTheDriverRemovesTheSpeakers()
	{
		// Arrange
		SetupWindowsBuilder();
		var fixture = await PlayThroughHeadphonesAsync();
		await ChangeDefaultDeviceAsync(fixture, speakers, ListDevices(speakers, headphones));

		// Act
		await ChangeDefaultDeviceAsync(fixture, headphones, ListDevices(headphones));

		// Assert
		AssertNotPausedByTheManager(fixture);
	}

	[Fact]
	public async Task HeadphonesThatTakeOverWhileTheAudioDevicesAreListedLeaveTheMediaPlaying()
	{
		// Arrange
		SetupWindowsBuilder();
		var fixture = await PlayThroughHeadphonesAsync();
		await ChangeDefaultDeviceAsync(fixture, speakers, ListDevices(speakers, headphones));
		var listCount = 0;

		// Act
		await ChangeDefaultDeviceAsync(fixture, display, async () =>
		{
			if (++listCount > 1)
			{
				return [display, headphones];
			}

			// The headphones take over before the first list is back, and that list doesn't have them yet
			await fixture.Manager.PauseIfAudioDeviceWasRemoved(headphones.Id, ListDevices(display, headphones));
			return [display];
		});

		// Assert
		AotSafeAssert.Equal(2, listCount);
		AssertNotPausedByTheManager(fixture);
	}

	[Fact]
	public async Task MediaPlayedAgainRightAfterTheNewHeadsetLeftTooIsNotPausedAgain()
	{
		// Arrange
		SetupWindowsBuilder();
		var fixture = await PlayThroughHeadphonesAsync();
		var listCount = 0;
		var listHeadset = ListDevices(speakers, headset);
		var listSpeakers = ListDevices(speakers);

		// Act
		// The headset takes over from the headphones, which are gone, and leaves a moment later
		var headsetTakeOverTask = ChangeDefaultDeviceAsync(fixture, headset, () => ++listCount is 1 ? listHeadset() : listSpeakers());
		await ChangeDefaultDeviceAsync(fixture, speakers, listSpeakers);

		// Assert
		await WaitUntilPausedAsync(fixture);

		// Act
		await InvokeOnMainThreadAsync(() => fixture.Manager.Play());
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Playing, () => $"MediaElement.CurrentState is {fixture.View.CurrentState}, not Playing.");
		await headsetTakeOverTask;

		// Assert
		AotSafeAssert.Equal(1, listCount);
		AssertNotPausedByTheManager(fixture);
	}

	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public async Task OlderDeviceCheckThatEndsAfterTheMediaIsPlayedAgainDoesNotPauseItAgain(int pendingListing)
	{
		// Arrange
		SetupWindowsBuilder();
		var fixture = await PlayThroughHeadphonesAsync();
		var pendingDevicesSource = new TaskCompletionSource<IReadOnlyList<MediaManager.AudioOutputDevice>>(TaskCreationOptions.RunContinuationsAsynchronously);
		var listCount = 0;
		var listSpeakers = ListDevices(speakers);

		// Act
		// The older check doesn't find the new headset in its first list, so it lists the devices a second time
		var olderCheckTask = ChangeDefaultDeviceAsync(fixture, headset, () => ++listCount == pendingListing ? pendingDevicesSource.Task : listSpeakers());
		await ChangeDefaultDeviceAsync(fixture, speakers, listSpeakers);

		// Assert
		await WaitUntilPausedAsync(fixture);

		// Act
		await InvokeOnMainThreadAsync(() => fixture.Manager.Play());
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Playing, () => $"MediaElement.CurrentState is {fixture.View.CurrentState}, not Playing.");
		pendingDevicesSource.SetResult([speakers]);
		await olderCheckTask;

		// Assert
		AotSafeAssert.Equal(pendingListing, listCount);
		AssertNotPausedByTheManager(fixture);
	}

	[Fact]
	public async Task RemovalThatOnlyTheOlderDeviceCheckCanSeeStillPausesTheMedia()
	{
		// Arrange
		SetupWindowsBuilder();
		var fixture = await PlayThroughHeadphonesAsync();
		var pendingDevicesSource = new TaskCompletionSource<IReadOnlyList<MediaManager.AudioOutputDevice>>(TaskCreationOptions.RunContinuationsAsynchronously);

		// Act
		// The display takes over from the headphones, which are gone, and the user picks the speakers before the devices are listed
		var olderCheckTask = ChangeDefaultDeviceAsync(fixture, display, () => pendingDevicesSource.Task);
		await ChangeDefaultDeviceAsync(fixture, speakers, ListDevices(speakers, display));

		// Assert
		AssertNotPausedByTheManager(fixture);

		// Act
		pendingDevicesSource.SetResult([speakers, display]);
		await olderCheckTask;

		// Assert
		await WaitUntilPausedAsync(fixture);
	}

	[Fact]
	public async Task ListedAudioOutputsContainTheDefaultOutputThatWindowsNames()
	{
		// Act
		var (defaultDeviceId, availableDevices) = await InvokeOnMainThreadAsync(async () =>
		{
			var devices = await MediaManager.GetAvailableAudioDevicesAsync();
			return (MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default), devices);
		});

		// Assert
		// A machine without an audio output names none and lists none
		AotSafeAssert.Equal(defaultDeviceId.Length > 0, availableDevices.Any(device => string.Equals(device.Id, defaultDeviceId, StringComparison.OrdinalIgnoreCase)));
	}

	[Fact]
	public async Task OnlyADefaultDeviceChangeRaisedOnAnotherThreadPausesTheMedia()
	{
		// Arrange
		SetupWindowsBuilder();
		var fixture = await PlayThroughHeadphonesAsync();

		// Act
		// Windows raises the event on a thread of its own
		await Task.Run(() => fixture.Manager.OnDefaultAudioDeviceChanged(AudioDeviceRole.Communications, speakers.Id, ListDevices(speakers)));
		await FlushDispatcherAsync();

		// Assert
		AssertNotPausedByTheManager(fixture);

		// Act
		await Task.Run(() => fixture.Manager.OnDefaultAudioDeviceChanged(AudioDeviceRole.Default, speakers.Id, ListDevices(speakers)));

		// Assert
		await WaitUntilPausedAsync(fixture);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task RemovedAudioDevicePausesSilentMediaOnlyOnceAudible(bool isMuted)
	{
		// Arrange
		SetupWindowsBuilder();
		var fixture = await PlayThroughHeadphonesAsync(view =>
		{
			if (isMuted)
			{
				view.ShouldMute = true;
			}
			else
			{
				view.Volume = 0;
			}
		});

		// Act
		await ChangeDefaultDeviceAsync(fixture, speakers, ListDevices(speakers));

		// Assert
		AssertNotPausedByTheManager(fixture);

		// Arrange
		await InvokeOnMainThreadAsync(() =>
		{
			if (isMuted)
			{
				fixture.View.ShouldMute = false;
				fixture.Manager.UpdateShouldMute();
			}
			else
			{
				fixture.View.Volume = 0.02;
				fixture.Manager.UpdateVolume();
			}
		});

		// Act
		await ChangeDefaultDeviceAsync(fixture, display, ListDevices(display));

		// Assert
		await WaitUntilPausedAsync(fixture);
	}

	[Fact]
	public async Task AudioDeviceThatLeavesTheListLatePausesTheMedia()
	{
		// Arrange
		SetupWindowsBuilder();
		var fixture = await PlayThroughHeadphonesAsync();
		var listCount = 0;
		var listBothDevices = ListDevices(speakers, headphones);
		var listSpeakers = ListDevices(speakers);

		// Act
		await ChangeDefaultDeviceAsync(fixture, speakers, () => ++listCount is 1 ? listBothDevices() : listSpeakers());

		// Assert
		Assert.Equal(2, listCount);
		await WaitUntilPausedAsync(fixture);
	}

	[Fact]
	public async Task MediaMutedWhileTheAudioDevicesAreListedIsNotPaused()
	{
		// Arrange
		SetupWindowsBuilder();
		var fixture = await PlayThroughHeadphonesAsync();
		var listSpeakers = ListDevices(speakers);

		// Act
		await ChangeDefaultDeviceAsync(fixture, speakers, () =>
		{
			fixture.View.ShouldMute = true;
			return listSpeakers();
		});

		// Assert
		AssertNotPausedByTheManager(fixture);
	}

	[Fact]
	public async Task AudioDevicesAreNotListedWhileTheMediaIsPaused()
	{
		// Arrange
		SetupWindowsBuilder();
		var fixture = await PlayThroughHeadphonesAsync();
		await InvokeOnMainThreadAsync(() => fixture.Manager.Pause());
		await WaitUntilPausedAsync(fixture);
		var listCount = 0;
		var listSpeakers = ListDevices(speakers);

		// Act
		await ChangeDefaultDeviceAsync(fixture, speakers, () =>
		{
			listCount++;
			return listSpeakers();
		});

		// Assert
		Assert.Equal(0, listCount);
		Assert.Equal(MediaPlaybackState.Paused, fixture.Player!.PlaybackSession.PlaybackState);
	}

	[Fact]
	public async Task FailureToListTheAudioDevicesIsLoggedAndTheMediaPlaysOn()
	{
		// Arrange
		var loggerFactory = new WinMediaLoggerFactory();
		SetupWindowsBuilder(loggerFactory);
		var fixture = await PlayThroughHeadphonesAsync();
		var failure = new InvalidOperationException("No devices");

		// Act
		await InvokeOnMainThreadAsync(() => fixture.Manager.OnDefaultAudioDeviceChanged(AudioDeviceRole.Default, speakers.Id,
			() => Task.FromException<IReadOnlyList<MediaManager.AudioOutputDevice>>(failure)));

		// Assert
		await WaitUntilAsync(() => loggerFactory.Entries.Any(entry => ReferenceEquals(entry.Exception, failure)), "The failure to list the audio devices was not logged.");
		Assert.Equal(LogLevel.Warning, Assert.Single(loggerFactory.Entries, entry => ReferenceEquals(entry.Exception, failure)).Level);
		AssertNotPausedByTheManager(fixture);
	}

	[Fact]
	public async Task FirstPlaybackFollowsTheDefaultAudioDeviceAndDisposeStopsIt()
	{
		// Arrange
		SetupWindowsBuilder();
		var clip = await FindClipThatPlaysAsync();
		var fixture = await CreateFrameServerManagerAsync(view => view.Volume = 0.02);
		await InvokeOnMainThreadAsync(() => fixture.Manager.UpdateVolume());
		await OpenAsync(fixture.View, MediaSource.FromFile(clip), fixture.Manager);
		Assert.Null(await InvokeOnMainThreadAsync(() => GetDeviceChangedHandler(fixture)));

		// Act
		await InvokeOnMainThreadAsync(() => fixture.Manager.Play());

		// Assert
		await WaitUntilOnUiAsync(() => GetDeviceChangedHandler(fixture) is not null, "The first playback did not follow the default audio device.");

		// Act
		await InvokeOnMainThreadAsync(() =>
		{
			fixture.Manager.Dispose();

			// As a follow that a Playing state queued before Dispose runs after it
			fixture.Manager.FollowDefaultAudioDevice();
		});

		// Assert
		Assert.Null(await InvokeOnMainThreadAsync(() => GetDeviceChangedHandler(fixture)));
	}

	[Fact]
	public async Task DefaultAudioDeviceEventDoesNotKeepAManagerAlive()
	{
		// Arrange
		SetupWindowsBuilder();

		// Act
		var (handleDeviceChange, managerReference) = await InvokeOnMainThreadAsync(() => SubscribeNewManager());

		// Assert
		try
		{
			await AssertionExtensions.WaitForGC(managerReference);
		}
		finally
		{
			MediaDevice.DefaultAudioRenderDeviceChanged -= handleDeviceChange;
		}
	}

	static Func<Task<IReadOnlyList<MediaManager.AudioOutputDevice>>> ListDevices(params MediaManager.AudioOutputDevice[] devices) =>
		() => Task.FromResult<IReadOnlyList<MediaManager.AudioOutputDevice>>(devices);

	static Task ChangeDefaultDeviceAsync(WinMediaManagerFixture fixture, MediaManager.AudioOutputDevice newDevice, Func<Task<IReadOnlyList<MediaManager.AudioOutputDevice>>> listDevices) =>
		InvokeOnMainThreadAsync(() => fixture.Manager.PauseIfAudioDeviceWasRemoved(newDevice.Id, listDevices));

	// The native player pauses after Pause() returns, so its state right after a device change would pass either way. Pause() ends the request to
	// keep the screen on before it returns.
	static void AssertNotPausedByTheManager(WinMediaManagerFixture fixture) =>
		Assert.True(fixture.Manager.IsDisplayRequestActive, "The manager paused the media.");

	static async Task WaitUntilPausedAsync(WinMediaManagerFixture fixture)
	{
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Paused, () => $"MediaElement.CurrentState is {fixture.View.CurrentState}, not Paused.");
		Assert.Equal(MediaPlaybackState.Paused, fixture.Player!.PlaybackSession.PlaybackState);
	}

	static object? GetDeviceChangedHandler(WinMediaManagerFixture fixture) =>
		WinMediaReflection.GetField<object?>(fixture.Manager, "handleDefaultAudioDeviceChange");

	// Plays a looping clip quietly, with headphones as the default device whatever devices the machine has
	async Task<WinMediaManagerFixture> PlayThroughHeadphonesAsync(Action<MediaElement>? configure = null)
	{
		var clip = await FindClipThatPlaysAsync();
		var fixture = await CreateFrameServerManagerAsync(view =>
		{
			view.ShouldKeepScreenOn = true;
			view.Volume = 0.02;
			configure?.Invoke(view);
		});

		// The DoNotMix and InterruptWhenAudible rows would otherwise pause the music of a developer who runs the tests
		fixture.Manager.PauseOtherAppsAsync = static () => Task.CompletedTask;

		await InvokeOnMainThreadAsync(() =>
		{
			fixture.Manager.UpdateVolume();
			fixture.Manager.UpdateShouldMute();
		});
		await OpenAsync(fixture.View, MediaSource.FromFile(clip), fixture.Manager);
		await InvokeOnMainThreadAsync(() => fixture.Manager.Play());
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Playing, () => $"MediaElement.CurrentState is {fixture.View.CurrentState}, not Playing.");

		await InvokeOnMainThreadAsync(async () =>
		{
			// Follows now, so that the follow that the Playing state queued can't read the machine's device later and replace the test's one
			fixture.Manager.FollowDefaultAudioDevice();

			// A move to headphones never pauses, whatever the machine's own device was
			await fixture.Manager.PauseIfAudioDeviceWasRemoved(headphones.Id, ListDevices(headphones));
		});

		return fixture;
	}

	// Not inlined into the test body: the manager must be unreachable when the collection starts.
	[MethodImpl(MethodImplOptions.NoInlining)]
	(TypedEventHandler<object, DefaultAudioRenderDeviceChangedEventArgs> HandleDeviceChange, WeakReference ManagerReference) SubscribeNewManager()
	{
		var manager = new WinMediaManager(MauiContext, new MediaElement(), TestDispatcher.Current);
		var handleDeviceChange = MediaManager.CreateDefaultAudioDeviceChangedHandler(manager);
		MediaDevice.DefaultAudioRenderDeviceChanged += handleDeviceChange;
		return (handleDeviceChange, new WeakReference(manager));
	}
}