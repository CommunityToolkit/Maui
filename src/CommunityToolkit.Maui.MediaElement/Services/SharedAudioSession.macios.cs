using AVFoundation;
using Microsoft.Extensions.Logging;

namespace CommunityToolkit.Maui.Media.Services;

// The app has one AVAudioSession for all its MediaElements, so the strongest need of the ones that play decides its category. One that only waits
// on a page doesn't decide: it would stop the user's music for a muted video.
static class SharedAudioSession
{
	// AVPlayer reports a change on the thread that made it, and an app can call Play() on any thread
	static readonly Lock sessionLock = new();

	static readonly List<AudioSessionParticipant> participants = [];

	static AudioSessionNeed? lastWrittenNeed;

	// Read back, because the session can hold other options than were written: Ambient and DuckOthers add MixWithOthers
	static (string Category, AVAudioSessionCategoryOptions Options) sessionAfterLastWrite;

	// Ambient doesn't activate the session, so MediaElements that only used Ambient leave a session that the app may have activated itself alone
	static bool hasActivatedTheSession;

	internal static int HolderCount
	{
		get
		{
			lock (sessionLock)
			{
				return participants.Count(static participant => participant.IsHoldingTheSession);
			}
		}
	}

	internal static void Join(AudioSessionParticipant participant, AudioSessionNeed need, ILogger logger)
	{
		lock (sessionLock)
		{
			if (!participants.Contains(participant))
			{
				participants.Add(participant);
			}

			participant.Need = need;
			participant.IsPlaying = false;

			if (FindDecidingParticipant(participant) == participant)
			{
				WriteNeed(participant, logger);
			}
			else
			{
				// It plays through the session too, so closing the stronger MediaElement mustn't deactivate the session under it
				participant.IsHoldingTheSession = true;
			}
		}
	}

	internal static void UpdateNeed(AudioSessionParticipant participant, AudioSessionNeed need, bool isModeChange, ILogger logger)
	{
		lock (sessionLock)
		{
			if (need == participant.Need)
			{
				return;
			}

			participant.Need = need;

			var decidingParticipant = FindDecidingParticipant(participant);
			if (decidingParticipant.Need != lastWrittenNeed && (isModeChange || IsLastWriteInPlace()))
			{
				WriteNeed(decidingParticipant, logger);
			}
		}
	}

	internal static void UpdateIsPlaying(AudioSessionParticipant participant, bool isPlaying, ILogger logger)
	{
		lock (sessionLock)
		{
			if (isPlaying == participant.IsPlaying)
			{
				return;
			}

			participant.IsPlaying = isPlaying;

			// A pause writes nothing: a looping media pauses and plays again at each end, which would switch the category twice each time
			if (isPlaying)
			{
				ApplyStrongestPlayingNeed(logger);
			}
		}
	}

	internal static void Leave(AudioSessionParticipant participant, ILogger logger)
	{
		lock (sessionLock)
		{
			participants.Remove(participant);

			if (HolderCount > 0)
			{
				ApplyStrongestPlayingNeed(logger);
				return;
			}

			if (!hasActivatedTheSession)
			{
				return;
			}

			hasActivatedTheSession = false;

			// Activating the session interrupted other apps' audio: NotifyOthersOnDeactivation lets an app that paused for it, such as a music app, resume
			var deactivationError = AVAudioSession.SharedInstance().SetActive(false, AVAudioSessionSetActiveOptions.NotifyOthersOnDeactivation);
			if (deactivationError is not null)
			{
				logger.LogWarning("{LogMessage}: {Error}", "Failed to deactivate the audio session", deactivationError.LocalizedDescription);
			}
		}
	}

	static AudioSessionParticipant? FindStrongestPlayingParticipant() =>
		participants.Where(static participant => participant.IsPlaying).MaxBy(static participant => participant.Need.Strength);

	static AudioSessionParticipant FindDecidingParticipant(AudioSessionParticipant changedParticipant) =>
		FindStrongestPlayingParticipant() is AudioSessionParticipant playing && playing.Need.Strength > changedParticipant.Need.Strength
			? playing
			: changedParticipant;

	static void ApplyStrongestPlayingNeed(ILogger logger)
	{
		if (FindStrongestPlayingParticipant() is AudioSessionParticipant playing
			&& playing.Need.Strength != lastWrittenNeed?.Strength
			&& IsLastWriteInPlace())
		{
			WriteNeed(playing, logger);
		}
	}

	static bool IsLastWriteInPlace() => ReadSession(AVAudioSession.SharedInstance()) == sessionAfterLastWrite;

	static (string Category, AVAudioSessionCategoryOptions Options) ReadSession(AVAudioSession session) =>
		(session.Category.ToString(), session.CategoryOptions);

	static void WriteNeed(AudioSessionParticipant decidingParticipant, ILogger logger)
	{
		var session = AVAudioSession.SharedInstance();
		var need = decidingParticipant.Need;

		// SetCategory without options keeps the previous ones on Mac Catalyst, so Default clears those that MediaElement itself has set
		var options = need.Options;
		if (options is null && lastWrittenNeed?.Options is not (null or 0) && IsLastWriteInPlace())
		{
			options = 0;
		}

		var categoryError = options is AVAudioSessionCategoryOptions categoryOptions
			? session.SetCategory(need.Category, categoryOptions)
			: session.SetCategory(need.Category);
		if (categoryError is not null)
		{
			logger.LogWarning("Failed to set the audio session category {Category}: {Error}", need.Category, categoryError.LocalizedDescription);
			return;
		}

		lastWrittenNeed = need;
		sessionAfterLastWrite = ReadSession(session);

		if (need.Category is AVAudioSessionCategory.Playback)
		{
			var activationError = session.SetActive(true);
			if (activationError is not null)
			{
				// The session wasn't activated, so this MediaElement interrupted no app and mustn't count as holding the session
				logger.LogWarning("{LogMessage}: {Error}", "Failed to activate the audio session", activationError.LocalizedDescription);
				return;
			}

			hasActivatedTheSession = true;
		}

		decidingParticipant.IsHoldingTheSession = true;
	}
}

// The session's static list keeps it until the MediaElement's player is gone, so it must never reference the MediaManager
sealed class AudioSessionParticipant(AudioSessionNeed need)
{
	internal AudioSessionNeed Need { get; set; } = need;

	internal bool IsPlaying { get; set; }

	internal bool IsHoldingTheSession { get; set; }
}

sealed class AudioSessionNeed(int strength, AVAudioSessionCategory category, AVAudioSessionCategoryOptions? options)
{
	internal static readonly AudioSessionNeed Ambient = new(0, AVAudioSessionCategory.Ambient, 0);
	internal static readonly AudioSessionNeed MixingPlayback = new(1, AVAudioSessionCategory.Playback, AVAudioSessionCategoryOptions.MixWithOthers);
	internal static readonly AudioSessionNeed DuckingPlayback = new(2, AVAudioSessionCategory.Playback, AVAudioSessionCategoryOptions.DuckOthers | AVAudioSessionCategoryOptions.MixWithOthers);
	internal static readonly AudioSessionNeed ExclusivePlayback = new(3, AVAudioSessionCategory.Playback, 0);

	// The call from before AudioInterruptionMode existed: without options, those the app set itself stay on Mac Catalyst, such as MixWithOthers
	internal static readonly AudioSessionNeed DefaultPlayback = new(3, AVAudioSessionCategory.Playback, null);

	internal int Strength { get; } = strength;

	internal AVAudioSessionCategory Category { get; } = category;

	internal AVAudioSessionCategoryOptions? Options { get; } = options;
}