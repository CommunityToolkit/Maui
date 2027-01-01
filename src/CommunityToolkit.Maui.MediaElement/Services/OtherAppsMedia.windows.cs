using System.Runtime.InteropServices;
using CommunityToolkit.Maui.Extensions;
using Windows.ApplicationModel;
using Windows.Media.Control;

namespace CommunityToolkit.Maui.Media.Services;

/// <summary>
/// Asks the other apps that play media to pause.
/// </summary>
/// <remarks>
/// Windows has no audio focus: it plays all apps together and stops none of them. What an app can do is press the pause button that Windows shows for
/// another app's media, so this reaches only apps that have one. Muting the other apps instead would leave them muted when this app is killed.
/// </remarks>
static partial class OtherAppsMedia
{
	// A late answer must not pause the user's music long after the media started
	static readonly TimeSpan sessionManagerTimeLimit = TimeSpan.FromSeconds(5);

	// Kept: each new one adds to the work of Windows' media service, also when it is no longer used
	static GlobalSystemMediaTransportControlsSessionManager? sessionManager;

	public static Task PauseAsync() => PauseAsync(static appId => !IsThisApp(appId));

	// Not on the calling thread: another process answers these calls, and the caller is the UI thread
	internal static Task PauseAsync(Func<string, bool> shouldPauseApp) => Task.Run(async () =>
	{
		IReadOnlyList<GlobalSystemMediaTransportControlsSession> sessions;
		try
		{
			// Read once: a request that fails at the same moment clears the field
			var manager = sessionManager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask().WaitAsync(sessionManagerTimeLimit);
			sessions = manager.GetSessions();
		}
		catch
		{
			// The service can have restarted: the next playback requests a new manager
			sessionManager = null;
			throw;
		}

		var pauseTasks = new List<Task>();
		foreach (var session in sessions)
		{
			pauseTasks.Add(PauseIfPlayingAsync(session, shouldPauseApp));
		}

		await Task.WhenAll(pauseTasks);
	});

	/// <summary>
	/// Whether Windows names the media of this app with <paramref name="appId"/>. This app would otherwise pause its own media.
	/// </summary>
	internal static bool IsThisApp(string appId) =>
		// Windows can list media without naming its app, which can then be this one
		appId.Length is 0
		|| (AppPackageService.IsPackagedApp && appId.StartsWith($"{Package.Current.Id.FamilyName}!", StringComparison.OrdinalIgnoreCase))
		// Windows names an app without a package after its exe, unless the app chose an id for its process
		|| string.Equals(appId, Path.GetFileName(Environment.ProcessPath), StringComparison.OrdinalIgnoreCase)
		|| (GetCurrentProcessExplicitAppUserModelID(out var explicitAppId) is 0 && string.Equals(appId, explicitAppId, StringComparison.OrdinalIgnoreCase));

	// The state is read only here, once per playback. Don't follow it with events or a timer: a read while Windows replaces the state can end this
	// process, and no catch stops that (https://github.com/microsoft/windows-rs/issues/3734)
	static async Task PauseIfPlayingAsync(GlobalSystemMediaTransportControlsSession session, Func<string, bool> shouldPauseApp)
	{
		if (shouldPauseApp(session.SourceAppUserModelId)
			&& session.GetPlaybackInfo().PlaybackStatus is GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
		{
			await session.TryPauseAsync();
		}
	}

	[LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
	private static partial int GetCurrentProcessExplicitAppUserModelID(out string? appId);
}