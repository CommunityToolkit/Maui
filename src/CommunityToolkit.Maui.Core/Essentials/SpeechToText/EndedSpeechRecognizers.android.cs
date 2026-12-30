using Android.OS;
using Android.Speech;

namespace CommunityToolkit.Maui.Media;

/// <summary>
/// Keeps the recognizers of ended sessions until it is safe to destroy them.
/// The recognizers of an app share one connection to a recognition service, whichever instance created them. Android unbinds that connection when a recognizer
/// is destroyed while no session is in progress on it, also under a session that has just connected to it: that session then ends with ERROR_SERVER_DISCONNECTED,
/// or waits forever for the answer to CheckRecognitionSupport. So a recognizer is destroyed only when a newer session is in progress, which holds the connection,
/// or when no session has started for a while. Use this class from the main thread only, like <see cref="SpeechRecognizer"/>.
/// </summary>
static class EndedSpeechRecognizers
{
	// Every session that is in progress releases the recognizers, so only an app that starts one failing session after another reaches this limit.
	// It is high and releases all of them at once, because each release can disconnect the session that starts next.
	internal const int MaxRecognizersPerService = 50;

	// Android's own idle disconnect for a bound service (ServiceConnector's DEFAULT_DISCONNECT_TIMEOUT_MS)
	internal static readonly TimeSpan IdleReleaseDelay = TimeSpan.FromSeconds(15);

	static readonly List<(SpeechRecognizer Recognizer, bool IsOnDevice)> recognizers = [];

	// The recognition service may not know these sessions yet, so they do not hold the connection
	static readonly HashSet<object> startingSessions = new(ReferenceEqualityComparer.Instance);

	internal static int IdleReleaseGeneration { get; private set; }

	public static bool HasRecognizer(bool isOnDevice) => recognizers.Exists(kept => kept.IsOnDevice == isOnDevice);

	public static void AddStartingSession(object session) => startingSessions.Add(session);

	/// <summary>Removes a session that is in progress or that has ended. Does nothing for a session that was removed before.</summary>
	public static void RemoveStartingSession(object session)
	{
		if (startingSessions.Remove(session))
		{
			ScheduleIdleRelease();
		}
	}

	public static void Keep(SpeechRecognizer recognizer, bool isOnDevice)
	{
		if (recognizers.Count(kept => kept.IsOnDevice == isOnDevice) >= MaxRecognizersPerService)
		{
			ReleaseRecognizers(isOnDevice);
		}

		recognizers.Add((recognizer, isOnDevice));
		ScheduleIdleRelease();
	}

	/// <summary>Destroys the kept recognizers of a recognition service, which is safe while a session is in progress at that service.</summary>
	public static void ReleaseRecognizers(bool isOnDevice)
	{
		foreach (var (recognizer, _) in recognizers.Where(kept => kept.IsOnDevice == isOnDevice))
		{
			Destroy(recognizer);
		}

		recognizers.RemoveAll(kept => kept.IsOnDevice == isOnDevice);
	}

	internal static SpeechRecognizer[] GetRecognizers(bool isOnDevice) => [.. recognizers.Where(kept => kept.IsOnDevice == isOnDevice).Select(static kept => kept.Recognizer)];

	internal static void ReleaseRecognizersWhenIdle(int generation)
	{
		// A session that is still starting schedules the release again when it is in progress or ends
		if (generation != IdleReleaseGeneration || startingSessions.Count > 0)
		{
			return;
		}

		ReleaseRecognizers(isOnDevice: false);
		ReleaseRecognizers(isOnDevice: true);
	}

	static void ScheduleIdleRelease()
	{
		if (recognizers.Count is 0)
		{
			return;
		}

		var generation = ++IdleReleaseGeneration;
		using var mainLooperHandler = new Handler(Looper.MainLooper ?? throw new InvalidOperationException("Android has not prepared the main looper of the app."));
		mainLooperHandler.PostDelayed(() => ReleaseRecognizersWhenIdle(generation), (long)IdleReleaseDelay.TotalMilliseconds);
	}

	static void Destroy(SpeechRecognizer recognizer)
	{
		// The listener's Java peer is not disposed: before Android 15 Destroy() keeps messages already queued on the main looper, which
		// attach the listener again and answer it with ERROR_CLIENT, and a callback to a disposed peer ends the app. The GC frees the listener.
		recognizer.Destroy();
		recognizer.Dispose();
	}
}