using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.Versioning;
using Android.Content;
using Android.OS;
using Android.Runtime;
using Android.Speech;
using CommunityToolkit.Maui.Core;
using Java.Lang;
using Java.Util.Concurrent;
using Microsoft.Maui.ApplicationModel;
using Exception = System.Exception;

namespace CommunityToolkit.Maui.Media;

/// <inheritdoc />
public sealed partial class OfflineSpeechToTextImplementation
{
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

	[SupportedOSPlatformGuard("android34.0")]
	static bool IsSpeechRecognitionAvailable() => OperatingSystem.IsAndroidVersionAtLeast(34) && SpeechRecognizer.IsOnDeviceRecognitionAvailable(Application.Context);

	[MemberNotNull(nameof(speechRecognizer), nameof(listener))]
	async Task InternalStartListening(SpeechToTextOptions options, CancellationToken token = default)
	{
		if (!IsSpeechRecognitionAvailable())
		{
			throw new FeatureNotSupportedException("Speech Recognition is not available on this device");
		}

		var recognizerIntent = CreateSpeechIntent(options);

		// CreateOnDeviceSpeechRecognizer throws on any thread but the main thread, before the session of a previous start is set aside
		var recognizer = SpeechRecognizer.CreateOnDeviceSpeechRecognizer(Application.Context);
		SetPreviousSessionAside();
		speechRecognizer = recognizer;

		// StopListenAsync and DisposeAsync end the session while the start waits for the recognition service, and with it the wait
		using var startCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
		var recognitionListener = listener = new SpeechRecognitionListener(this)
		{
			Error = HandleListenerError,
			PartialResults = HandleListenerPartialResults,
			Results = HandleListenerResults,
			StartCancellation = startCancellation
		};

		try
		{
			var recognitionSupportSource = new TaskCompletionSource<RecognitionSupport>();
			recognizer.CheckRecognitionSupport(recognizerIntent, new Executor(), new RecognitionSupportCallback(recognitionSupportSource));
			var recognitionSupportResult = await recognitionSupportSource.Task.WaitAsync(startCancellation.Token);

			// The model download is not triggered for a session that ended while the start waited
			if (recognitionListener.Phase is RecognitionPhase.Starting && !recognitionSupportResult.InstalledOnDeviceLanguages.Contains(options.Culture.Name))
			{
				if (!recognitionSupportResult.SupportedOnDeviceLanguages.Contains(options.Culture.Name))
				{
					throw new NotSupportedException($"Culture '{options.Culture.Name}' is not supported");
				}

				var downloadLanguageSource = new TaskCompletionSource();
				recognizer.TriggerModelDownload(recognizerIntent, new Executor(), new ModelDownloadListener(downloadLanguageSource));
				await downloadLanguageSource.Task.WaitAsync(startCancellation.Token);
			}
		}
		catch (System.OperationCanceledException) when (recognitionListener.Phase is RecognitionPhase.Ended && !token.IsCancellationRequested)
		{
			// The session ended while the start waited: nothing to report
		}
		finally
		{
			recognitionListener.StartCancellation = null;
		}

		// StopListenAsync or DisposeAsync ended the session while the start waited for the recognition service
		if (recognitionListener.Phase is not RecognitionPhase.Starting)
		{
			return;
		}

		recognizer.SetRecognitionListener(recognitionListener);
		recognizer.StartListening(recognizerIntent);
		recognitionListener.Phase = RecognitionPhase.Listening;
	}

	async Task<SpeechToTextResult> InternalRecognizeAsync(System.IO.Stream stream, SpeechToTextOptions options, CancellationToken cancellationToken)
	{
		try
		{
			await WaitForTheStoppedSessionToEndAsync(cancellationToken).ConfigureAwait(false);
			return await AndroidFileSpeechRecognition.RecognizeAsync(stream, options, shouldRecognizeOnDevice: true, OnRecognitionResultUpdated, KeepStreamRecognizer, ReleaseReplacedSessions, cancellationToken).ConfigureAwait(false);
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
		catch (System.TimeoutException)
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

	void InternalStopListening()
	{
		switch (listener?.Phase)
		{
			// The stopped session still reports its outcome (onResults or onError); the recognizer is destroyed once it did
			case RecognitionPhase.Listening:
				speechRecognizer?.StopListening();
				listener.Phase = RecognitionPhase.Stopping;
				break;

			// A start that failed, was canceled or still waits for the recognition service has nothing to report, and no session needs the recognizers
			// of the sessions that it replaced any longer
			case RecognitionPhase.Starting:
				speechRecognizer?.StopListening();
				speechRecognizer?.Destroy();
				listener.End();
				ReleaseReplacedSessions();
				break;
		}

		CurrentState = SpeechToTextState.Stopped;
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
	// unbinds when a recognizer is destroyed while no session is in progress on it, also under a recognizer that has just connected to it: a start right
	// after the previous recognizer was destroyed then failed with ERROR_SERVER_DISCONNECTED, waited forever for the answer to CheckRecognitionSupport, or
	// its session ended with ERROR_SERVER_DISCONNECTED.
	void SetPreviousSessionAside()
	{
		var recognizer = speechRecognizer;
		var recognitionListener = listener;
		speechRecognizer = null;
		listener = null;

		// A replaced session reports nothing
		recognitionListener?.End();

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
		recognitionListener?.End();

		// The listener's Java peer is not disposed: before Android 15 Destroy() keeps messages already queued on the main looper, which
		// attach the listener again and reply to it with ERROR_CLIENT, and a callback to a disposed peer ends the app. The GC frees the listener.
		recognizer?.Destroy();
		recognizer?.Dispose();
	}

	class SpeechRecognitionListener(OfflineSpeechToTextImplementation speechToText) : Java.Lang.Object, IRecognitionListener
	{
		readonly TaskCompletionSource sessionEndedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public required Action<SpeechRecognizerError> Error { get; init; }
		public required Action<string> PartialResults { get; init; }
		public required Action<string> Results { get; init; }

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

		// Set while the start waits for the recognition service: ending the session ends the wait
		public CancellationTokenSource? StartCancellation { get; set; }

		// After StopListenAsync the session can still report speech boundaries, but CurrentState stays Stopped
		bool ReportsSpeechBoundaries => Phase is RecognitionPhase.Starting or RecognitionPhase.Listening;

		public void End()
		{
			Phase = RecognitionPhase.Ended;
			StartCancellation?.Cancel();
		}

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

[SupportedOSPlatform("android33.0")]
class RecognitionSupportCallback(TaskCompletionSource<RecognitionSupport> recognitionSupportSource) : Java.Lang.Object, IRecognitionSupportCallback
{
	public void OnError(int error)
	{
		recognitionSupportSource.TrySetException(new Exception(error.ToString(CultureInfo.InvariantCulture)));
	}

	public void OnSupportResult(RecognitionSupport recognitionSupport)
	{
		recognitionSupportSource.TrySetResult(recognitionSupport);
	}
}

class Executor : Java.Lang.Object, IExecutor
{
	public void Execute(IRunnable? command)
	{
		command?.Run();
	}
}

[SupportedOSPlatform("android34.0")]
class ModelDownloadListener(TaskCompletionSource downloadLanguageSource) : Java.Lang.Object, IModelDownloadListener
{
	public void OnError(SpeechRecognizerError error)
	{
		downloadLanguageSource.TrySetException(new Exception(error.ToString()));
	}

	public void OnProgress(int completedPercent)
	{
	}

	// The download will happen later and this listener gets no further updates: the language is supported but not available now
	public void OnScheduled()
	{
		downloadLanguageSource.TrySetException(new Exception(SpeechRecognizerError.LanguageUnavailable.ToString()));
	}

	public void OnSuccess()
	{
		downloadLanguageSource.TrySetResult();
	}
}