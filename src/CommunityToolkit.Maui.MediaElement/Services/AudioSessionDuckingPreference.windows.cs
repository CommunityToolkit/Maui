using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace CommunityToolkit.Maui.Media.Services;

/// <summary>
/// Chooses whether Windows lowers the audio of this app's own sessions while a communications stream plays. WinRT has no API for it, so this
/// calls Core Audio (https://learn.microsoft.com/windows/win32/coreaudio/disabling-the-ducking-experience).
/// </summary>
static partial class AudioSessionDuckingPreference
{
	const int renderDataFlow = 0;
	const int multimediaRole = 1;
	const int activeSessionState = 1;
	const uint allClassContexts = 23;

	static readonly Guid deviceEnumeratorClassId = new("BCDE0395-E52F-467C-8E3D-C4579291692E");

	/// <summary>
	/// Whether an audio session of this process plays audio now on the default playback device.
	/// </summary>
	public static bool IsOwnAudioPlaying()
	{
		foreach (var session in GetOwnSessions())
		{
			session.GetState(out var state);
			if (state is activeSessionState)
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>
	/// Sets the preference of every audio session of this process on the default playback device.
	/// </summary>
	/// <param name="shouldKeepFullVolume"><see langword="true"/> to keep the sessions at their volume; <see langword="false"/> to let Windows lower them, its default.</param>
	public static void Apply(bool shouldKeepFullVolume)
	{
		foreach (var session in GetOwnSessions())
		{
			session.SetDuckingPreference(shouldKeepFullVolume);
		}
	}

	static List<IAudioSessionControl2> GetOwnSessions()
	{
		Marshal.ThrowExceptionForHR(CoCreateInstance(deviceEnumeratorClassId, IntPtr.Zero, allClassContexts, typeof(IMMDeviceEnumerator).GUID, out var deviceEnumerator));
		deviceEnumerator.GetDefaultAudioEndpoint(renderDataFlow, multimediaRole, out var device);
		device.Activate(typeof(IAudioSessionManager2).GUID, allClassContexts, IntPtr.Zero, out var sessionManager);
		sessionManager.GetSessionEnumerator(out var sessions);
		sessions.GetCount(out var sessionCount);

		List<IAudioSessionControl2> ownSessions = [];
		for (var index = 0; index < sessionCount; index++)
		{
			sessions.GetSession(index, out var session);

			// GetProcessId succeeds with AUDCLNT_S_NO_SINGLE_PROCESS for a session that several processes share, and names the one that made it
			session.GetProcessId(out var processId);
			if (processId == Environment.ProcessId)
			{
				ownSessions.Add(session);
			}
		}

		return ownSessions;
	}

	[LibraryImport("ole32.dll")]
	private static partial int CoCreateInstance(in Guid classId, IntPtr outer, uint classContext, in Guid interfaceId, out IMMDeviceEnumerator instance);

	// Only the methods that are called have their real signature. The others keep the order of the native interface.
	[GeneratedComInterface]
	[Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
	internal partial interface IMMDeviceEnumerator
	{
		void EnumAudioEndpoints();
		void GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
	}

	[GeneratedComInterface]
	[Guid("D666063F-1587-4E43-81F1-B948E807363F")]
	internal partial interface IMMDevice
	{
		void Activate(in Guid interfaceId, uint classContext, IntPtr activationParameters, out IAudioSessionManager2 sessionManager);
	}

	[GeneratedComInterface]
	[Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
	internal partial interface IAudioSessionManager2
	{
		void GetAudioSessionControl();
		void GetSimpleAudioVolume();
		void GetSessionEnumerator(out IAudioSessionEnumerator sessions);
	}

	[GeneratedComInterface]
	[Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
	internal partial interface IAudioSessionEnumerator
	{
		void GetCount(out int sessionCount);
		void GetSession(int index, out IAudioSessionControl2 session);
	}

	[GeneratedComInterface]
	[Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
	internal partial interface IAudioSessionControl2
	{
		void GetState(out int state);
		void GetDisplayName();
		void SetDisplayName();
		void GetIconPath();
		void SetIconPath();
		void GetGroupingParam();
		void SetGroupingParam();
		void RegisterAudioSessionNotification();
		void UnregisterAudioSessionNotification();
		void GetSessionIdentifier();
		void GetSessionInstanceIdentifier();
		void GetProcessId(out uint processId);
		void IsSystemSoundsSession();
		void SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool shouldOptOut);
	}
}
