using CommunityToolkit.Maui.Media.Services;
using Microsoft.Extensions.Logging;
using Windows.Devices.Enumeration;
using Windows.Foundation;
using Windows.Media.Devices;

namespace CommunityToolkit.Maui.Core.Views;

partial class MediaManager
{
	// PKEY_AudioEndpoint_FormFactor, in the form that DeviceInformation takes: "{GUID} PID"
	const string formFactorProperty = "{1DA5D803-D492-4EDD-8C23-E0C0FFEE7F0E} 0";
	const uint headphonesFormFactor = 3;
	const uint headsetFormFactor = 5;

	static readonly TimeSpan deviceListDelay = TimeSpan.FromSeconds(1);

	// Kept, because only the delegate that was added can be removed. UI thread only, like defaultAudioDeviceId
	TypedEventHandler<object, DefaultAudioRenderDeviceChangedEventArgs>? handleDefaultAudioDeviceChange;
	string defaultAudioDeviceId = string.Empty;
	int removedDevicePauseCount;

	/// <summary>
	/// Whether the device that played the media is gone, and the media goes on through something other than headphones.
	/// </summary>
	internal static bool IsAudioMovingAwayFromARemovedDevice(string previousDeviceId, string newDeviceId, IReadOnlyList<AudioOutputDevice> availableDevices)
	{
		// No loudspeaker takes over then: one headset can replace another, and a driver may remove the speakers while headphones are plugged in
		var isNewDeviceHeadphones = availableDevices.Any(device => device.IsHeadphones && string.Equals(device.Id, newDeviceId, StringComparison.OrdinalIgnoreCase));

		return previousDeviceId.Length > 0 && !IsListed(previousDeviceId, availableDevices) && !isNewDeviceHeadphones;
	}

	// The event is static, so the delegate must not keep a manager alive that is never disposed
	internal static TypedEventHandler<object, DefaultAudioRenderDeviceChangedEventArgs> CreateDefaultAudioDeviceChangedHandler(MediaManager manager)
	{
		var weakManager = new WeakReference<MediaManager>(manager);
		return (_, args) =>
		{
			if (weakManager.TryGetTarget(out var target))
			{
				target.OnDefaultAudioDeviceChanged(args.Role, args.Id, GetAvailableAudioDevicesAsync);
			}
		};
	}

	internal void FollowDefaultAudioDevice()
	{
		if (mediaPlayer is null || handleDefaultAudioDeviceChange is not null)
		{
			return;
		}

		try
		{
			var handleDeviceChange = CreateDefaultAudioDeviceChangedHandler(this);
			MediaDevice.DefaultAudioRenderDeviceChanged += handleDeviceChange;
			handleDefaultAudioDeviceChange = handleDeviceChange;
			defaultAudioDeviceId = MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default);
		}
		catch (Exception exception)
		{
			LogAudioDeviceFailure(exception);
		}
	}

	internal void OnDefaultAudioDeviceChanged(AudioDeviceRole role, string newDeviceId, Func<Task<IReadOnlyList<AudioOutputDevice>>> getAvailableDevices)
	{
		if (role is AudioDeviceRole.Default)
		{
			Dispatcher.Dispatch(() => PauseIfAudioDeviceWasRemoved(newDeviceId, getAvailableDevices).SafeFireAndForget(LogAudioDeviceFailure));
		}
	}

	internal async Task PauseIfAudioDeviceWasRemoved(string newDeviceId, Func<Task<IReadOnlyList<AudioOutputDevice>>> getAvailableDevices)
	{
		var previousDeviceId = defaultAudioDeviceId;
		defaultAudioDeviceId = newDeviceId;

		if (previousDeviceId.Length is 0 || !IsPlayingAudibly())
		{
			return;
		}

		var removedDevicePauseCountBeforeListing = removedDevicePauseCount;
		var availableDevices = await getAvailableDevices();
		if (IsListed(previousDeviceId, availableDevices) || !IsListed(defaultAudioDeviceId, availableDevices))
		{
			// Windows doesn't document in which order it updates its device list and the default device: the list can be a moment behind
			await Task.Delay(deviceListDelay);
			availableDevices = await getAvailableDevices();
		}

		// While the devices were listed, headphones can have taken over, or the media can have been paused, muted or released
		// If another check paused the media since this one began, media that plays again is the user's choice
		if (removedDevicePauseCount == removedDevicePauseCountBeforeListing
			&& IsAudioMovingAwayFromARemovedDevice(previousDeviceId, defaultAudioDeviceId, availableDevices)
			&& IsPlayingAudibly())
		{
			removedDevicePauseCount++;
			Pause();
		}
	}

	internal static async Task<IReadOnlyList<AudioOutputDevice>> GetAvailableAudioDevicesAsync()
	{
		// The cast: under NativeAOT, CsWinRT can't pass Windows the list type that the compiler makes for a collection expression
		var devices = await DeviceInformation.FindAllAsync(MediaDevice.GetAudioRenderSelector(), (string[])[formFactorProperty]);
		return devices.Select(static device => new AudioOutputDevice(device.Id, IsHeadphones(device))).ToArray();

		static bool IsHeadphones(DeviceInformation device) =>
			device.Properties.TryGetValue(formFactorProperty, out var formFactor) && formFactor is headphonesFormFactor or headsetFormFactor;
	}

	static bool IsListed(string deviceId, IReadOnlyList<AudioOutputDevice> availableDevices) =>
		availableDevices.Any(device => string.Equals(device.Id, deviceId, StringComparison.OrdinalIgnoreCase));

	bool IsPlayingAudibly() => mediaPlayer is not null && IsAudible && MediaElement.CurrentState is MediaElementState.Playing or MediaElementState.Buffering;

	void StopFollowingDefaultAudioDevice()
	{
		if (handleDefaultAudioDeviceChange is not null)
		{
			MediaDevice.DefaultAudioRenderDeviceChanged -= handleDefaultAudioDeviceChange;
			handleDefaultAudioDeviceChange = null;
		}
	}

	void LogAudioDeviceFailure(Exception exception) =>
		Logger.LogWarning(exception, "Unable to tell whether the audio device was removed: the media plays on");

	internal readonly record struct AudioOutputDevice(string Id, bool IsHeadphones);
}