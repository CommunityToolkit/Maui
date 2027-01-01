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
	TypedEventHandler<object, DefaultAudioRenderDeviceChangedEventArgs>? defaultAudioDeviceChangedHandler;
	string defaultAudioDeviceId = string.Empty;

	bool IsAudible => MediaElement.Volume > 0 && !MediaElement.ShouldMute;

	/// <summary>
	/// Whether the device that played the media is gone, and the media goes on through something other than headphones.
	/// </summary>
	internal static bool IsAudioMovingAwayFromARemovedDevice(string previousDeviceId, string newDeviceId, IReadOnlyList<AudioOutputDevice> availableDevices)
	{
		var isPreviousDeviceAvailable = availableDevices.Any(device => string.Equals(device.Id, previousDeviceId, StringComparison.OrdinalIgnoreCase));

		// A driver may remove the speakers while headphones are plugged in: the previous device is gone then, but the user has headphones on
		var isNewDeviceHeadphones = availableDevices.Any(device => device.IsHeadphones && string.Equals(device.Id, newDeviceId, StringComparison.OrdinalIgnoreCase));

		return previousDeviceId.Length > 0 && !isPreviousDeviceAvailable && !isNewDeviceHeadphones;
	}

	// The event is static, so the delegate must not keep a manager alive that is never disposed
	internal static TypedEventHandler<object, DefaultAudioRenderDeviceChangedEventArgs> CreateDefaultAudioDeviceChangedHandler(MediaManager manager)
	{
		var weakManager = new WeakReference<MediaManager>(manager);
		return (_, args) =>
		{
			if (args.Role is AudioDeviceRole.Default && weakManager.TryGetTarget(out var target))
			{
				var newDeviceId = args.Id;
				target.Dispatcher.Dispatch(() => target.OnDefaultAudioDeviceChanged(newDeviceId, GetAvailableAudioDevicesAsync));
			}
		};
	}

	internal void FollowDefaultAudioDevice()
	{
		if (mediaPlayer is null || defaultAudioDeviceChangedHandler is not null)
		{
			return;
		}

		try
		{
			var handler = CreateDefaultAudioDeviceChangedHandler(this);
			MediaDevice.DefaultAudioRenderDeviceChanged += handler;
			defaultAudioDeviceChangedHandler = handler;
			defaultAudioDeviceId = MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default);
		}
		catch (Exception exception)
		{
			LogAudioDeviceFailure(exception);
		}
	}

	internal void OnDefaultAudioDeviceChanged(string newDeviceId, Func<Task<IReadOnlyList<AudioOutputDevice>>> getAvailableDevices) =>
		PauseIfAudioDeviceWasRemoved(newDeviceId, getAvailableDevices).SafeFireAndForget(LogAudioDeviceFailure);

	internal async Task PauseIfAudioDeviceWasRemoved(string newDeviceId, Func<Task<IReadOnlyList<AudioOutputDevice>>> getAvailableDevices)
	{
		var previousDeviceId = defaultAudioDeviceId;
		defaultAudioDeviceId = newDeviceId;

		if (previousDeviceId.Length is 0 || !IsPlayingAudibly())
		{
			return;
		}

		var isDeviceRemoved = IsAudioMovingAwayFromARemovedDevice(previousDeviceId, newDeviceId, await getAvailableDevices());
		if (!isDeviceRemoved)
		{
			// Windows doesn't document whether an unplugged device leaves the list before or after the default device changes
			await Task.Delay(deviceListDelay);
			isDeviceRemoved = IsAudioMovingAwayFromARemovedDevice(previousDeviceId, newDeviceId, await getAvailableDevices());
		}

		// The media can have been paused, muted or released while the devices were listed
		if (isDeviceRemoved && IsPlayingAudibly())
		{
			Pause();
		}
	}

	static async Task<IReadOnlyList<AudioOutputDevice>> GetAvailableAudioDevicesAsync()
	{
		// The cast: under NativeAOT, CsWinRT can't pass Windows the list type that the compiler makes for a collection expression
		var devices = await DeviceInformation.FindAllAsync(MediaDevice.GetAudioRenderSelector(), (string[])[formFactorProperty]);
		return devices.Select(static device => new AudioOutputDevice(device.Id, IsHeadphones(device))).ToArray();

		static bool IsHeadphones(DeviceInformation device) =>
			device.Properties.TryGetValue(formFactorProperty, out var formFactor) && formFactor is headphonesFormFactor or headsetFormFactor;
	}

	bool IsPlayingAudibly() => mediaPlayer is not null && IsAudible && MediaElement.CurrentState is MediaElementState.Playing or MediaElementState.Buffering;

	void StopFollowingDefaultAudioDevice()
	{
		if (defaultAudioDeviceChangedHandler is not null)
		{
			MediaDevice.DefaultAudioRenderDeviceChanged -= defaultAudioDeviceChangedHandler;
			defaultAudioDeviceChangedHandler = null;
		}
	}

	void LogAudioDeviceFailure(Exception exception) =>
		Logger.LogWarning(exception, "Unable to tell whether the audio device was removed: the media plays on");

	internal readonly record struct AudioOutputDevice(string Id, bool IsHeadphones);
}