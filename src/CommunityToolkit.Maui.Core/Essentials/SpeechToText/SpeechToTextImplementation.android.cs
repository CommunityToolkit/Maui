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
	const bool isOnDevice = false;
	static readonly TimeSpan stoppedSessionOutcomeTimeout = TimeSpan.FromSeconds(10);

	SpeechRecognizer? speechRecognizer;
	SpeechRecognitionListener? listener;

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
			EndCurrentSession();
			return ValueTask.CompletedTask;
		}

		return new ValueTask(MainThread.InvokeOnMainThreadAsync(EndCurrentSession));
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
		var startingStream = new object();
		await MainThread.InvokeOnMainThreadAsync(() => EndedSpeechRecognizers.AddStartingSession(startingStream)).ConfigureAwait(false);

		try
		{
			await WaitForTheStoppedSessionToEndAsync(cancellationToken).ConfigureAwait(false);
			return await AndroidFileSpeechRecognition.RecognizeAsync(stream, options, shouldRecognizeOnDevice: false, OnRecognitionResultUpdated, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			await MainThread.InvokeOnMainThreadAsync(() => EndedSpeechRecognizers.RemoveStartingSession(startingStream)).ConfigureAwait(false);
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
					EndCurrentSession();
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

		// CreateSpeechRecognizer throws on any thread but the main thread, before the session of a previous start is ended
		var recognizer = SpeechRecognizer.CreateSpeechRecognizer(Application.Context);
		EndCurrentSession();
		speechRecognizer = recognizer;

		if (speechRecognizer is null)
		{
			throw new FeatureNotSupportedException("Speech recognizer is not available on this device");
		}

		listener = new SpeechRecognitionListener(this)
		{
			Error = HandleListenerError,
			PartialResults = HandleListenerPartialResults,
			Results = HandleListenerResults,
			StartIntent = recognizerIntent,
			HadPreviousRecognizer = EndedSpeechRecognizers.HasRecognizer(isOnDevice)
		};
		EndedSpeechRecognizers.AddStartingSession(listener);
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
			// The stopped session still reports its outcome (onResults or onError); the recognizer is handed over once it did
			case RecognitionPhase.Listening:
				speechRecognizer?.StopListening();
				listener.Phase = RecognitionPhase.Stopping;
				break;

			// A start that failed or was canceled has nothing to report
			case RecognitionPhase.Starting:
				EndCurrentSession();
				break;
		}

		CurrentState = SpeechToTextState.Stopped;
	}

	// Android 12 and 13 allow one session at the recognition service, and the start of a replaced recognizer can reach it before that recognizer's cancel,
	// so the new session is answered busy by the app's own replaced session: starting it again once the cancel arrived succeeds.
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
		// A session that the app started from the outcome has already ended this one
		if (ReferenceEquals(endedListener, listener))
		{
			EndCurrentSession();
		}
	}

	// The recognizer is not destroyed here: that could disconnect the session that this or another instance starts next (see EndedSpeechRecognizers)
	void EndCurrentSession()
	{
		var recognizer = speechRecognizer;
		var recognitionListener = listener;
		speechRecognizer = null;
		listener = null;

		var didSessionReportItsOutcome = recognitionListener?.Phase is RecognitionPhase.Ended;

		// A session that is ended before its outcome reports nothing
		recognitionListener?.Phase = RecognitionPhase.Ended;

		if (recognizer is not null)
		{
			if (!didSessionReportItsOutcome)
			{
				recognizer.Cancel();
			}

			EndedSpeechRecognizers.Keep(recognizer, isOnDevice);
		}

		if (recognitionListener is not null)
		{
			EndedSpeechRecognizers.RemoveStartingSession(recognitionListener);
		}
	}

	void OnRecognitionSessionInProgress(SpeechRecognitionListener listenerInProgress)
	{
		if (ReferenceEquals(listenerInProgress, listener))
		{
			EndedSpeechRecognizers.RemoveStartingSession(listenerInProgress);
			EndedSpeechRecognizers.ReleaseRecognizers(isOnDevice);
		}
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
		// recognizers of the sessions that ended before it.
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