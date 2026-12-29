using Windows.Media.Audio;
using Windows.Media.Render;

namespace CommunityToolkit.Maui.Media.Services;

/// <summary>
/// Lowers the audio of other apps while media of this app plays.
/// </summary>
/// <remarks>
/// Windows lowers other audio while a communications stream plays, by as much as the user chose under Sound > Communications, and restores it
/// when the stream stops, also when the app ends unexpectedly. The stream is a silent one of its own, not the media with
/// <c>MediaPlayer.AudioCategory</c> set to <c>Communications</c>: every later player of the app would then lower other apps' audio too, because
/// the players of an app share one audio session, which keeps that category (Windows 11 26300).
/// </remarks>
static class OtherAppsAudioDucker
{
	const int maximumAudioChecks = 20;
	static readonly TimeSpan audioCheckInterval = TimeSpan.FromMilliseconds(50);

	// One update at a time: each one makes the stream match the number of players that duck at that moment
	static readonly SemaphoreSlim updateSemaphore = new(1, 1);

	static int duckingPlayerCount;
	static bool isOwnAudioKeptAtFullVolume;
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
		return UpdateAsync();
	}

	/// <summary>
	/// Ends one <see cref="StartAsync"/>. Other apps' audio comes back with the last one.
	/// </summary>
	public static Task StopAsync()
	{
		Interlocked.Decrement(ref duckingPlayerCount);
		return UpdateAsync();
	}

	static async Task UpdateAsync()
	{
		await updateSemaphore.WaitAsync().ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
		try
		{
			if (Volatile.Read(ref duckingPlayerCount) > 0)
			{
				if (!IsDucking && await TryKeepOwnAudioAtFullVolumeAsync().ConfigureAwait(false))
				{
					Volatile.Write(ref communicationsStream, await StartCommunicationsStreamAsync().ConfigureAwait(false));
				}
			}
			else
			{
				Interlocked.Exchange(ref communicationsStream, null)?.Dispose();

				// Also after a stream that could not start: a real call must be able to lower this app's audio again
				if (isOwnAudioKeptAtFullVolume)
				{
					isOwnAudioKeptAtFullVolume = false;
					AudioSessionDuckingPreference.Apply(shouldKeepFullVolume: false);
				}
			}
		}
		finally
		{
			updateSemaphore.Release();
		}
	}

	// Windows would lower the media itself too. Its audio session can start a moment after the player reports Playing, and media without audio
	// never gets one: then there is nothing to lower other apps' audio for.
	static async Task<bool> TryKeepOwnAudioAtFullVolumeAsync()
	{
		isOwnAudioKeptAtFullVolume = true;
		for (var check = 0; check < maximumAudioChecks && Volatile.Read(ref duckingPlayerCount) > 0; check++)
		{
			if (AudioSessionDuckingPreference.Apply(shouldKeepFullVolume: true))
			{
				return true;
			}

			await Task.Delay(audioCheckInterval).ConfigureAwait(false);
		}

		return false;
	}

	static async Task<AudioGraph> StartCommunicationsStreamAsync()
	{
		var creation = await AudioGraph.CreateAsync(new AudioGraphSettings(AudioRenderCategory.Communications)).AsTask().ConfigureAwait(false);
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
		return stream;
	}
}
