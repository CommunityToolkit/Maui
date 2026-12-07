using System.Diagnostics.CodeAnalysis;
using Android.Content;
using Android.OS;
using Android.Runtime;
using Android.Speech;
using CommunityToolkit.Maui.Core;
using Microsoft.Maui.ApplicationModel;

namespace CommunityToolkit.Maui.Media;

/// <inheritdoc />
public sealed partial class SpeechToTextImplementation
{
	const int maxRestartsAfterRecognizerBusy = 3;
	const int restartDelayStepInMilliseconds = 50;
	const int maxKeptStreamRecognizers = 2;
	static readonly TimeSpan stoppedSessionOutcomeTimeout = TimeSpan.FromSeconds(10);

	SpeechRecognizer? speechRecognizer;
	SpeechRecognitionListener? listener;

	// The recognizers of replaced sessions are destroyed once a newer session is in progress or ended (see SetPreviousSessionAside).
	// The recognizers of recognized streams have no listener: they are destroyed the same way, or when the instance has been idle for a while (see ScheduleIdleRelease).
	readonly List<(SpeechRecognizer Recognizer, SpeechRecognitionListener? Listener)> replacedSessions = [];

	int idleReleaseGeneration;

	// The outcome (onResults or onError) of a session also arrives after StopListening, and only the first one is reported
	enum RecognitionPhase
	{
		Starting,
		Listening,
		Stopping,
		Ended
	}

	/// <inheritdoc />
	public SpeechToTextState CurrentState
	{
		get;
		private set
		{
			if (field != value)
			{
				field = value;
				OnSpeechToTextStateChanged(field);
			}
		}
	} = SpeechToTextState.Stopped;

	// CurrentState stays Stopped until speech begins, so it cannot tell whether a session is active
	bool IsListeningSessionActive => listener?.Phase is RecognitionPhase.Starting or RecognitionPhase.Listening;

	/// <inheritdoc />
	public ValueTask DisposeAsync()
	{
		// SpeechRecognizer may only be used from the main thread, where the session's outcome also destroys the recognizer, so the session is released there.
		// On the main thread DisposeAsync does not wait for the main looper: a caller that blocks the main thread on it cannot deadlock.
		if (MainThread.IsMainThread)
		{
			ReleaseRecognizer();
			return ValueTask.CompletedTask;
		}

		return new ValueTask(MainThread.InvokeOnMainThreadAsync(ReleaseRecognizer));
	}

	internal static Intent CreateSpeechIntent(SpeechToTextOptions options)
	{
		var intent = new Intent(RecognizerIntent.ActionRecognizeSpeech);

		intent.PutExtra(RecognizerIntent.ExtraLanguageModel, RecognizerIntent.LanguageModelFreeForm);
		intent.PutExtra(RecognizerIntent.ExtraCallingPackage, Application.Context.PackageName);
		intent.PutExtra(RecognizerIntent.ExtraPartialResults, options.ShouldReportPartialResults);

		var javaLocale = Java.Util.Locale.ForLanguageTag(options.Culture.Name).ToLanguageTag();
		intent.PutExtra(RecognizerIntent.ExtraLanguage, javaLocale);
		intent.PutExtra(RecognizerIntent.ExtraLanguagePreference, javaLocale);
		intent.PutExtra(RecognizerIntent.ExtraOnlyReturnLanguagePreference, javaLocale);
		if (options.AutoStopSilenceTimeout < SpeechToTextOptionsDefaults.AutoStopSilenceTimeout)
		{
			var autoStopSilenceTimeoutInMilliseconds = SilenceTimeoutMilliseconds.From(options.AutoStopSilenceTimeout);

			intent.PutExtra(RecognizerIntent.ExtraSpeechInputCompleteSilenceLengthMillis, autoStopSilenceTimeoutInMilliseconds);
			intent.PutExtra(RecognizerIntent.ExtraSpeechInputPossiblyCompleteSilenceLengthMillis, autoStopSilenceTimeoutInMilliseconds);
		}

		return intent;
	}

	static bool IsSpeechRecognitionAvailable() => SpeechRecognizer.IsRecognitionAvailable(Application.Context);

	async Task<SpeechToTextResult> InternalRecognizeAsync(System.IO.Stream stream, SpeechToTextOptions options, CancellationToken cancellationToken)
	{
		try
		{
			await WaitForTheStoppedSessionToEndAsync(cancellationToken).ConfigureAwait(false);
			return await AndroidFileSpeechRecognition.RecognizeAsync(stream, options, shouldRecognizeOnDevice: false, OnRecognitionResultUpdated, KeepStreamRecognizer, ReleaseReplacedSessions, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			await MainThread.InvokeOnMainThreadAsync(ScheduleIdleRelease).ConfigureAwait(false);
		}
	}

	// The recognition service runs one session per app (Android 13: the system's RemoteSpeechRecognitionService; Android 14+: the service's capacity),
	// and a stopped session holds it until its outcome: a stream's session started before that is rejected as busy.
	async Task WaitForTheStoppedSessionToEndAsync(CancellationToken cancellationToken)
	{
		var stoppedListener = await MainThread.InvokeOnMainThreadAsync(() => listener?.Phase is RecognitionPhase.Stopping ? listener : null).ConfigureAwait(false);
		if (stoppedListener is null)
		{
			return;
		}

		try
		{
			await stoppedListener.SessionEndedTask.WaitAsync(stoppedSessionOutcomeTimeout, cancellationToken).ConfigureAwait(false);
		}
		catch (TimeoutException)
		{
			// A stopped session whose outcome never arrives is replaced, as StartListenAsync replaces it
			await MainThread.InvokeOnMainThreadAsync(() =>
			{
				if (ReferenceEquals(stoppedListener, listener) && stoppedListener.Phase is RecognitionPhase.Stopping)
				{
					SetPreviousSessionAside();
				}
			}).ConfigureAwait(false);
		}
	}

	[MemberNotNull(nameof(speechRecognizer), nameof(listener))]
	Task InternalStartListeningAsync(SpeechToTextOptions options, CancellationToken cancellationToken)
	{
		var isSpeechRecognitionAvailable = IsSpeechRecognitionAvailable();
		if (!isSpeechRecognitionAvailable)
		{
			throw new FeatureNotSupportedException("Speech Recognition is not available on this device");
		}

		var recognizerIntent = CreateSpeechIntent(options);

		// CreateSpeechRecognizer throws on any thread but the main thread, before the session of a previous start is set aside
		var recognizer = SpeechRecognizer.CreateSpeechRecognizer(Application.Context);
		var hadPreviousRecognizer = speechRecognizer is not null || replacedSessions.Count > 0;
		SetPreviousSessionAside();
		speechRecognizer = recognizer;

		if (speechRecognizer is null)
		{
			// No session needs the recognizers of the sessions that this start set aside
			ReleaseReplacedSessions();
			throw new FeatureNotSupportedException("Speech recognizer is not available on this device");
		}

		listener = new SpeechRecognitionListener(this)
		{
			Error = HandleListenerError,
			PartialResults = HandleListenerPartialResults,
			Results = HandleListenerResults,
			StartIntent = recognizerIntent,
			HadPreviousRecognizer = hadPreviousRecognizer
		};
		speechRecognizer.SetRecognitionListener(listener);
		speechRecognizer.StartListening(recognizerIntent);

		cancellationToken.ThrowIfCancellationRequested();
		listener.Phase = RecognitionPhase.Listening;

		return Task.CompletedTask;
	}

	Task InternalStopListeningAsync(CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		StopRecording();
		return Task.CompletedTask;
	}

	void HandleListenerError(SpeechRecognizerError error)
	{
		OnRecognitionResultCompleted(SpeechToTextResult.Failed(new Exception($"Failure in speech engine - {error}")));
	}

	void HandleListenerPartialResults(string sentence)
	{
		OnRecognitionResultUpdated(sentence);
	}

	void HandleListenerResults(string result)
	{
		OnRecognitionResultCompleted(SpeechToTextResult.Success(result));
	}

	void StopRecording()
	{
		switch (listener?.Phase)
		{
			// The stopped session still reports its outcome (onResults or onError); the recognizer is destroyed once it did
			case RecognitionPhase.Listening:
				speechRecognizer?.StopListening();
				listener.Phase = RecognitionPhase.Stopping;
				break;

			// A start that failed or was canceled has nothing to report, and no session needs the recognizers of the sessions that it replaced any longer
			case RecognitionPhase.Starting:
				speechRecognizer?.StopListening();
				speechRecognizer?.Destroy();
				listener.Phase = RecognitionPhase.Ended;
				ReleaseReplacedSessions();
				break;
		}

		CurrentState = SpeechToTextState.Stopped;
	}

	// Android 12 and 13 allow one session at the recognition service, and the start of a replaced recognizer can reach it before that recognizer's cancel,
	// so the new session is reported busy by the app's own replaced session: starting it again once the cancel arrived succeeds.
	bool TryRestartAfterRecognizerBusy(SpeechRecognitionListener busyListener)
	{
		var recognizer = speechRecognizer;
		if (recognizer is null
			|| !OperatingSystem.IsAndroidVersionAtLeast(31)
			|| OperatingSystem.IsAndroidVersionAtLeast(34)
			|| !busyListener.HadPreviousRecognizer
			|| !ReferenceEquals(busyListener, listener)
			|| busyListener.Phase is not RecognitionPhase.Listening
			|| busyListener.RestartsAfterRecognizerBusy >= maxRestartsAfterRecognizerBusy)
		{
			return false;
		}

		busyListener.RestartsAfterRecognizerBusy++;
		var restartDelayInMilliseconds = restartDelayStepInMilliseconds * busyListener.RestartsAfterRecognizerBusy;
		using var mainLooperHandler = new Handler(Looper.MainLooper ?? throw new InvalidOperationException("Android has not prepared the main looper of the app."));
		mainLooperHandler.PostDelayed(() =>
		{
			if (ReferenceEquals(busyListener, listener) && ReferenceEquals(recognizer, speechRecognizer) && busyListener.Phase is RecognitionPhase.Listening)
			{
				recognizer.StartListening(busyListener.StartIntent);
			}
		}, restartDelayInMilliseconds);

		return true;
	}

	void OnRecognitionSessionEnded(SpeechRecognitionListener endedListener)
	{
		// When the session that reported its outcome is still the current session (the app did not start a new one from the outcome), no session needs
		// the connection to the recognition service any longer: its recognizer and those of the sessions that it replaced are released (the peers of
		// its recognizer are released with the next session or by DisposeAsync). A session started from the outcome has set this one aside instead.
		if (ReferenceEquals(endedListener, listener))
		{
			// A stream's session that starts right after the last recognizer was destroyed is unbound by Android 14 and later (see SetPreviousSessionAside),
			// so the ended session is released with the stream's recognizers instead
			if (streamRecognitionTracker.IsRecognizingStream && speechRecognizer is not null)
			{
				replacedSessions.Add((speechRecognizer, endedListener));
				speechRecognizer = null;
				listener = null;
				return;
			}

			speechRecognizer?.Destroy();
			ReleaseReplacedSessions();
		}
	}

	// The recognizer of the previous session is destroyed only once the new session is in progress, or ended while it was the current session
	// (OnRecognitionSessionInProgress, OnRecognitionSessionEnded). An app's recognizers share one connection to the recognition service, which Android
	// unbinds when a recognizer is destroyed while no session is in progress on it, also under a recognizer that has just connected to it: a session started
	// right after the previous recognizer was destroyed then ended with ERROR_SERVER_DISCONNECTED.
	void SetPreviousSessionAside()
	{
		var recognizer = speechRecognizer;
		var recognitionListener = listener;
		speechRecognizer = null;
		listener = null;

		// A replaced session reports nothing
		recognitionListener?.Phase = RecognitionPhase.Ended;

		if (recognizer is not null)
		{
			recognizer.Cancel();
			replacedSessions.Add((recognizer, recognitionListener));
		}
	}

	// A session that is in progress at the recognition service holds the connection that the sessions share: when it is the current session, the
	// recognizers of the sessions that it replaced are released without unbinding that connection under it
	void OnRecognitionSessionInProgress(SpeechRecognitionListener listenerInProgress)
	{
		if (ReferenceEquals(listenerInProgress, listener))
		{
			ReleaseReplacedSessions();
		}
	}

	// A stream's recognizer is kept instead of destroyed: Android unbinds the connection to the recognition service when the last recognizer is destroyed,
	// also under a session that has just connected to it, so the next session releases it once it is in progress (see OnRecognitionSessionInProgress)
	void KeepStreamRecognizer(SpeechRecognizer recognizer)
	{
		// A recognizer that reaches this limit had no callback other than an error, so the service no longer holds it: destroying it is what the end of its stream would have done
		if (replacedSessions.Count(session => session.Listener is null) >= maxKeptStreamRecognizers)
		{
			ReleaseSession(recognizer, null);
			return;
		}

		replacedSessions.Add((recognizer, null));
	}

	void ScheduleIdleRelease()
	{
		if (replacedSessions.Count is 0)
		{
			return;
		}

		var generation = ++idleReleaseGeneration;
		AndroidFileSpeechRecognition.PostAfterIdleReleaseDelay(() => ReleaseReplacedSessionsWhenIdle(generation));
	}

	// A session or a stream that is starting may not be registered with the recognition service yet: releasing the kept recognizers then could
	// unbind the connection under it (see SetPreviousSessionAside), so they stay until that session releases them
	void ReleaseReplacedSessionsWhenIdle(int generation)
	{
		if (generation != idleReleaseGeneration
			|| streamRecognitionTracker.IsRecognizingStream
			|| listener?.Phase is RecognitionPhase.Starting or RecognitionPhase.Listening or RecognitionPhase.Stopping)
		{
			return;
		}

		ReleaseReplacedSessions();
	}

	void ReleaseReplacedSessions()
	{
		foreach (var (recognizer, recognitionListener) in replacedSessions)
		{
			ReleaseSession(recognizer, recognitionListener);
		}

		replacedSessions.Clear();
	}

	void ReleaseRecognizer()
	{
		var recognizer = speechRecognizer;
		var recognitionListener = listener;
		speechRecognizer = null;
		listener = null;

		ReleaseSession(recognizer, recognitionListener);
		ReleaseReplacedSessions();
	}

	static void ReleaseSession(SpeechRecognizer? recognizer, SpeechRecognitionListener? recognitionListener)
	{
		// A released session reports nothing
		recognitionListener?.Phase = RecognitionPhase.Ended;

		// The listener's Java peer is not disposed: before Android 15 Destroy() keeps messages already queued on the main looper, which
		// attach the listener again and reply to it with ERROR_CLIENT, and a callback to a disposed peer ends the app. The GC frees the listener.
		recognizer?.Destroy();
		recognizer?.Dispose();
	}

	class SpeechRecognitionListener(SpeechToTextImplementation speechToText) : Java.Lang.Object, IRecognitionListener
	{
		readonly TaskCompletionSource sessionEndedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public required Action<SpeechRecognizerError> Error { get; init; }
		public required Action<string> PartialResults { get; init; }
		public required Action<string> Results { get; init; }
		public required Intent StartIntent { get; init; }
		public required bool HadPreviousRecognizer { get; init; }

		public RecognitionPhase Phase
		{
			get;
			set
			{
				field = value;
				if (value is RecognitionPhase.Ended)
				{
					sessionEndedSource.TrySetResult();
				}
			}
		}

		public Task SessionEndedTask => sessionEndedSource.Task;

		public int RestartsAfterRecognizerBusy { get; set; }

		// After StopListenAsync the session can still report speech boundaries, but CurrentState stays Stopped
		bool ReportsSpeechBoundaries => Phase is RecognitionPhase.Starting or RecognitionPhase.Listening;

		// The progress callbacks come while the session is in progress at the recognition service: the first one of the current session releases the
		// recognizers of the sessions that it replaced. The outcome (OnError, OnResults) releases them through OnRecognitionSessionEnded.
		public void OnBeginningOfSpeech()
		{
			speechToText.OnRecognitionSessionInProgress(this);

			if (ReportsSpeechBoundaries)
			{
				speechToText.CurrentState = SpeechToTextState.Listening;
			}
		}

		public void OnBufferReceived(byte[]? buffer)
		{
			speechToText.OnRecognitionSessionInProgress(this);
		}

		public void OnEndOfSpeech()
		{
			speechToText.OnRecognitionSessionInProgress(this);

			if (ReportsSpeechBoundaries)
			{
				speechToText.CurrentState = SpeechToTextState.Silence;
			}
		}

		public void OnError([GeneratedEnum] SpeechRecognizerError error)
		{
			// Only the first outcome of a session is reported: a stopListening that reaches the service after the session ended is answered with ERROR_CLIENT
			if (Phase is RecognitionPhase.Ended)
			{
				return;
			}

			if (error is SpeechRecognizerError.RecognizerBusy && speechToText.TryRestartAfterRecognizerBusy(this))
			{
				return;
			}

			Phase = RecognitionPhase.Ended;
			Error.Invoke(error);
			speechToText.CurrentState = SpeechToTextState.Stopped;
			speechToText.OnRecognitionSessionEnded(this);
		}

		public void OnEvent(int eventType, Bundle? @params)
		{
			speechToText.OnRecognitionSessionInProgress(this);
		}

		public void OnPartialResults(Bundle? partialResults)
		{
			speechToText.OnRecognitionSessionInProgress(this);

			if (Phase is not RecognitionPhase.Ended)
			{
				SendResults(partialResults, PartialResults);
			}
		}

		public void OnReadyForSpeech(Bundle? @params)
		{
			speechToText.OnRecognitionSessionInProgress(this);
		}

		public void OnResults(Bundle? results)
		{
			if (Phase is RecognitionPhase.Ended)
			{
				return;
			}

			Phase = RecognitionPhase.Ended;
			SendResults(results, Results);
			speechToText.CurrentState = SpeechToTextState.Stopped;
			speechToText.OnRecognitionSessionEnded(this);
		}

		public void OnRmsChanged(float rmsdB)
		{
			speechToText.OnRecognitionSessionInProgress(this);
		}

		static void SendResults(Bundle? bundle, Action<string> action)
		{
			var matches = bundle?.GetStringArrayList(SpeechRecognizer.ResultsRecognition);
			if (matches is null || matches.Count == 0)
			{
				return;
			}

			action.Invoke(matches[0]);
		}
	}
}