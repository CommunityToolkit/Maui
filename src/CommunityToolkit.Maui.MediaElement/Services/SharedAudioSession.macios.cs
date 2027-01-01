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

	// The session as MediaElement last wrote or found it. Read back, because it can hold other options than were written: some OS versions add MixWithOthers to Ambient
	static (string Category, AVAudioSessionCategoryOptions Options) lastKnownSession;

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

			if (FindDecidingParticipant(participant) != participant)
			{
				return;
			}

			if (need.IsWrittenBeforePlayback)
			{
				WriteNeed(participant, logger);
			}
			else
			{
				AcceptTheSessionAsFound();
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
			if (!decidingParticipant.IsPlaying && !decidingParticipant.Need.IsWrittenBeforePlayback)
			{
				if (isModeChange)
				{
					AcceptTheSessionAsFound();
				}

				return;
			}

			if (isModeChange || (decidingParticipant.Need != lastWrittenNeed && IsSessionUnchanged()))
			{
				WriteNeed(decidingParticipant, logger);
			}
		}
	}

	internal static void UpdateIsPlaying(AudioSessionParticipant participant, bool isPlaying, bool hasStopped, ILogger logger)
	{
		lock (sessionLock)
		{
			if (isPlaying == participant.IsPlaying)
			{
				return;
			}

			participant.IsPlaying = isPlaying;

			if (isPlaying)
			{
				TakeTheSessionForPlayback(participant, logger);
			}
			// Under a stopped media's exclusive category, music that the user starts again would interrupt the media that still plays and should mix
			else if (hasStopped)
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

	static void TakeTheSessionForPlayback(AudioSessionParticipant participant, ILogger logger)
	{
		// A need that playback activates isn't applied until the session is active, so that a refused activation is tried again
		var isNeedApplied = participant.Need.IsActivatedByPlayback
			? participant.Need == lastWrittenNeed && hasActivatedTheSession
			: participant.Need.Strength == lastWrittenNeed?.Strength;
		if (!isNeedApplied && FindDecidingParticipant(participant) == participant && IsSessionUnchanged())
		{
			WriteNeed(participant, logger);
			return;
		}

		// It plays through the session too, so closing another MediaElement mustn't deactivate the session under it. Default holds the session only
		// if its own activation succeeded, as before AudioInterruptionMode existed
		if (!participant.Need.IsActivatedBeforePlayback)
		{
			participant.IsHoldingTheSession = true;
		}
	}

	static void ApplyStrongestPlayingNeed(ILogger logger)
	{
		if (FindStrongestPlayingParticipant() is AudioSessionParticipant playing
			&& playing.Need.Strength != lastWrittenNeed?.Strength
			&& IsSessionUnchanged())
		{
			WriteNeed(playing, logger, isGivingBack: true);
		}
	}

	static bool IsSessionUnchanged() => ReadSession(AVAudioSession.SharedInstance()) == lastKnownSession;

	// Playback replaces a category that was there before, such as the one a finished recording left, but not one that something else sets until then
	static void AcceptTheSessionAsFound()
	{
		if (!IsSessionUnchanged())
		{
			lastWrittenNeed = null;
			lastKnownSession = ReadSession(AVAudioSession.SharedInstance());
		}
	}

	static (string Category, AVAudioSessionCategoryOptions Options) ReadSession(AVAudioSession session) =>
		(session.Category.ToString(), session.CategoryOptions);

	static void WriteNeed(AudioSessionParticipant decidingParticipant, ILogger logger, bool isGivingBack = false)
	{
		var session = AVAudioSession.SharedInstance();
		var need = decidingParticipant.Need;

		// SetCategory without options keeps the previous ones on Mac Catalyst, so Default clears those that MediaElement itself has set
		var options = need.Options;
		if (options is null && lastWrittenNeed?.Options is not null && IsSessionUnchanged())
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
		lastKnownSession = ReadSession(session);

		if (!decidingParticipant.IsPlaying && !need.IsActivatedBeforePlayback)
		{
			return;
		}

		// A give-back can happen during a phone call, and a session that is already activated needs no activation then
		if (need.Category is AVAudioSessionCategory.Playback && !(isGivingBack && hasActivatedTheSession))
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

sealed class AudioSessionNeed(int strength, AVAudioSessionCategory category, AVAudioSessionCategoryOptions? options, bool isActivatedBeforePlayback = false)
{
	const int exclusiveStrength = 2;

	internal static readonly AudioSessionNeed Ambient = new(0, AVAudioSessionCategory.Ambient, 0);
	internal static readonly AudioSessionNeed MixingPlayback = new(1, AVAudioSessionCategory.Playback, AVAudioSessionCategoryOptions.MixWithOthers);
	internal static readonly AudioSessionNeed ExclusivePlayback = new(exclusiveStrength, AVAudioSessionCategory.Playback, 0);

	// The calls from before AudioInterruptionMode existed: without options, those the app set itself stay on Mac Catalyst, such as MixWithOthers, and
	// the session is activated when the MediaElement is created
	internal static readonly AudioSessionNeed DefaultPlayback = new(exclusiveStrength, AVAudioSessionCategory.Playback, null, isActivatedBeforePlayback: true);

	internal int Strength { get; } = strength;

	internal AVAudioSessionCategory Category { get; } = category;

	internal AVAudioSessionCategoryOptions? Options { get; } = options;

	internal bool IsActivatedBeforePlayback { get; } = isActivatedBeforePlayback;

	// AVPlayer activates the session itself when playback starts, with the category that is there: one that lets other apps play must be in place by
	// then. One that stops them must wait, because the session can be active already
	internal bool IsWrittenBeforePlayback => IsActivatedBeforePlayback || Strength < exclusiveStrength;

	internal bool IsActivatedByPlayback => Category is AVAudioSessionCategory.Playback && !IsActivatedBeforePlayback;
}