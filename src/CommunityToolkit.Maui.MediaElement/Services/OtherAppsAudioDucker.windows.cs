using System.Diagnostics;
using Windows.Devices.Enumeration;
using Windows.Media.Audio;
using Windows.Media.Devices;
using Windows.Media.Render;

namespace CommunityToolkit.Maui.Media.Services;

/// <summary>
/// Lowers the audio of other apps while media of this app plays.
/// </summary>
/// <remarks>
/// Windows lowers other audio while a communications stream plays, by as much as the user chose under Sound > Communications, and restores it
/// when the stream stops, also when the app ends unexpectedly. The stream is a silent one of its own, not the media with
/// <c>MediaPlayer.AudioCategory</c> set to <c>Communications</c>: every later player of the app would then lower other apps' audio too, because
/// the players of an app share one audio session, which keeps that category (Windows 11 26300). An alert stream lowers other audio as well, but it
/// also lowers the media itself, which can't opt out of that.
/// </remarks>
static class OtherAppsAudioDucker
{
	const int maximumAudioChecks = 20;
	const string containerIdProperty = "System.Devices.ContainerId";

	static readonly TimeSpan audioCheckInterval = TimeSpan.FromMilliseconds(50);

	// The devices that are built into the PC share this container, with its Bluetooth radio
	static readonly Guid pcContainerId = new("00000000-0000-0000-ffff-ffffffffffff");

	// One update at a time: each one makes the stream match the number of players that duck at that moment
	static readonly SemaphoreSlim updateSemaphore = new(1, 1);

	static int duckingPlayerCount;
	static bool isFollowingTheDefaultDevice;
	static AudioGraph? communicationsStream;

	/// <summary>
	/// Whether other apps' audio is lowered now.
	/// </summary>
	public static bool IsDucking => Volatile.Read(ref communicationsStream) is not null;

	/// <summary>
	/// Lowers other apps' audio until <see cref="StopAsync"/> is called as often as this method.
	/// </summary>
	public static Task StartAsync()
	{
		Interlocked.Increment(ref duckingPlayerCount);
		return UpdateAsync(hasDefaultDeviceChanged: false);
	}

	/// <summary>
	/// Ends one <see cref="StartAsync"/>. Other apps' audio comes back with the last one.
	/// </summary>
	public static Task StopAsync()
	{
		Interlocked.Decrement(ref duckingPlayerCount);
		return UpdateAsync(hasDefaultDeviceChanged: false);
	}

	internal static Task<DeviceInformation> GetDefaultPlaybackDeviceAsync()
	{
		// The cast: under NativeAOT, CsWinRT can't pass Windows the list type that the compiler makes for a collection expression
		return DeviceInformation.CreateFromIdAsync(MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default), (string[])[containerIdProperty]).AsTask();
	}

	/// <summary>
	/// Whether the playback device is connected with Bluetooth.
	/// </summary>
	/// <remarks>
	/// The driver doesn't tell: some PCs play Bluetooth audio through the driver of their own audio hardware.
	/// </remarks>
	internal static async Task<bool> IsBluetoothDeviceAsync(DeviceInformation playbackDevice)
	{
		if (playbackDevice.Properties[containerIdProperty] is not Guid containerId || containerId == pcContainerId)
		{
			return false;
		}

		var bluetoothNodes = await DeviceInformation.FindAllAsync(
			$"{containerIdProperty}:=\"{{{containerId}}}\" AND System.Devices.DeviceInstanceId:~<\"BTH\"", [], DeviceInformationKind.Device).AsTask().ConfigureAwait(false);
		return bluetoothNodes.Count > 0;
	}

	static async Task UpdateAsync(bool hasDefaultDeviceChanged)
	{
		await updateSemaphore.WaitAsync().ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
		try
		{
			var shouldDuck = Volatile.Read(ref duckingPlayerCount) > 0;
			if (hasDefaultDeviceChanged || !shouldDuck)
			{
				Interlocked.Exchange(ref communicationsStream, null)?.Dispose();
			}

			if (shouldDuck && !IsDucking)
			{
				FollowTheDefaultDevice();
				await StartCommunicationsStreamOnceOwnAudioPlaysAsync().ConfigureAwait(false);
			}
			else if (!shouldDuck && isFollowingTheDefaultDevice)
			{
				StopFollowingTheDefaultDevice();

				// A real call must be able to lower this app's audio again
				AudioSessionDuckingPreference.Apply(shouldKeepFullVolume: false);
			}
		}
		finally
		{
			updateSemaphore.Release();
		}
	}

	// Windows would lower the media itself too. Its audio session can start a moment after the player reports Playing, and media without audio
	// never gets one: then there is nothing to lower other apps' audio for.
	static async Task StartCommunicationsStreamOnceOwnAudioPlaysAsync()
	{
		for (var check = 0; check < maximumAudioChecks && Volatile.Read(ref duckingPlayerCount) > 0; check++)
		{
			if (AudioSessionDuckingPreference.IsOwnAudioPlaying())
			{
				AudioSessionDuckingPreference.Apply(shouldKeepFullVolume: true);
				await StartCommunicationsStreamAsync().ConfigureAwait(false);
				return;
			}

			await Task.Delay(audioCheckInterval).ConfigureAwait(false);
		}
	}

	static async Task StartCommunicationsStreamAsync()
	{
		var playbackDevice = await GetDefaultPlaybackDeviceAsync().ConfigureAwait(false);

		// Windows 11 switches a Bluetooth headset to its mono hands-free profile for a communications stream, which the media is worse off with
		// (https://learn.microsoft.com/windows-hardware/drivers/bluetooth/bluetooth-classic-audio#selection-of-a2dp-and-hfp-endpoints)
		if (await IsBluetoothDeviceAsync(playbackDevice).ConfigureAwait(false))
		{
			return;
		}

		// Without a device of its own, the stream would move to a headset that the user connects
		var settings = new AudioGraphSettings(AudioRenderCategory.Communications) { PrimaryRenderDevice = playbackDevice };
		var creation = await AudioGraph.CreateAsync(settings).AsTask().ConfigureAwait(false);
		if (creation.Graph is not AudioGraph stream)
		{
			throw new InvalidOperationException($"The communications stream could not be created: {creation.Status}.", creation.ExtendedError);
		}

		var output = await stream.CreateDeviceOutputNodeAsync().AsTask().ConfigureAwait(false);
		if (output.Status is not AudioDeviceNodeCreationStatus.Success)
		{
			stream.Dispose();
			throw new InvalidOperationException($"The communications stream could not be opened: {output.Status}.", output.ExtendedError);
		}

		stream.Start();
		Volatile.Write(ref communicationsStream, stream);
	}

	static void FollowTheDefaultDevice()
	{
		if (!isFollowingTheDefaultDevice)
		{
			isFollowingTheDefaultDevice = true;
			MediaDevice.DefaultAudioRenderDeviceChanged += OnDefaultAudioRenderDeviceChanged;
		}
	}

	static void StopFollowingTheDefaultDevice()
	{
		isFollowingTheDefaultDevice = false;
		MediaDevice.DefaultAudioRenderDeviceChanged -= OnDefaultAudioRenderDeviceChanged;
	}

	// The media moves to the new device, where its new audio session has not opted out yet
	static void OnDefaultAudioRenderDeviceChanged(object? sender, DefaultAudioRenderDeviceChangedEventArgs e)
	{
		if (e.Role is AudioDeviceRole.Default)
		{
			UpdateAsync(hasDefaultDeviceChanged: true).SafeFireAndForget(static exception => Trace.WriteLine($"Unable to lower other apps' audio on the new playback device: {exception}"));
		}
	}
}
