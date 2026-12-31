using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Speech.Recognition;
using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Media;

/// <inheritdoc />
public sealed partial class OfflineSpeechToTextImplementation
{
	// System.Threading.Timer takes a due time of at most 4294967294 ms (about 49.7 days)
	static readonly TimeSpan maximumSilenceTimeout = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

	// System.Speech raises RecognizeCompleted within milliseconds once RecognizeAsyncStop has returned: the limit only keeps an engine that never raises it from blocking the stop
	static readonly TimeSpan maximumCompletionDelay = TimeSpan.FromSeconds(5);

	readonly Lock silenceTimerLock = new();

	string recognitionText = string.Empty;
	SpeechRecognitionEngine? offlineSpeechRecognizer;
	SpeechToTextOptions? speechToTextOptions;
	Timer? silenceTimer;
	TimeSpan silenceTimeout;
	bool isSilenceTimeoutReached;

	// A session that ends by itself leaves its engine stored until the next start or stop releases it
	bool didListeningSessionComplete;

	// System.Speech still finishes the audio it has buffered after the stop, but for the app the session has ended
	bool isStopRequested;

	// Null until the engine starts to recognize: an engine that never started raises no RecognizeCompleted to wait for
	TaskCompletionSource? sessionCompletedSource;

	/// <inheritdoc/>
	public SpeechToTextState CurrentState
	{
		get
		{
			if (Volatile.Read(ref isStopRequested))
			{
				return SpeechToTextState.Stopped;
			}

			return offlineSpeechRecognizer?.AudioState switch
			{
				AudioState.Speech => SpeechToTextState.Listening,
				AudioState.Silence => SpeechToTextState.Silence,
				_ => SpeechToTextState.Stopped
			};
		}
	}

	// CurrentState follows AudioState, which stays Stopped after StartListenAsync until the engine has loaded its grammar and its audio stream starts
	bool HasUnfinishedListeningSession => offlineSpeechRecognizer is not null && !Volatile.Read(ref didListeningSessionComplete);

	/// <inheritdoc />
	public async ValueTask DisposeAsync()
	{
		await InternalStopListeningAsync(CancellationToken.None).ConfigureAwait(false);
	}

	// Trimmed apps default BuiltInComInteropSupport to false, and System.Speech needs built-in COM; the runtime's error names neither the property nor this feature
	internal static void ThrowIfBuiltInComInteropIsDisabled()
	{
		if (AppContext.TryGetSwitch("System.Runtime.InteropServices.BuiltInComInterop.IsSupported", out var isSupported) && !isSupported)
		{
			throw new NotSupportedException("Offline speech-to-text and speech recognition from a stream on Windows use System.Speech, which needs built-in COM interop. Set <BuiltInComInteropSupport>true</BuiltInComInteropSupport> in the app's project file when publishing trimmed. NativeAOT does not support it.");
		}
	}

	// Built-in COM calls a [ComImport] interface method through the vtable slot of its position in the interface. The trimmer removes the
	// methods no managed code calls (IL2050), which shifts the slots of the rest, so every COM interface of System.Speech stays whole.
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.ObjectTokens.ObjectToken.ISpObjectWithToken", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.IEnumSpObjectTokens", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpDataKey", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpDisplayAlternates", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpEventSource", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpEventSource2", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpGrammarBuilder", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpGrammarResourceLoader", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpNotifySink", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpNotifySource", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpObjectToken", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpObjectTokenCategory", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpObjectWithToken", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpPhoneticAlphabetSelection", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpPhrase", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpPhraseAlt", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpPhraseBuilder", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpPhraseEx", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpProperties", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpRecoContext", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpRecoContext2", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpRecoGrammar", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpRecoGrammar2", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpRecoResult", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpRecoResult2", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpRecognizer", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpRecognizer2", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpRegDataKey", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpStream", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpStreamFormat", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpXMLRecoResult", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.SapiInterop.ISpeechRecognizer", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Internal.Synthesis.ISpEngineSite", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Recognition.IEnumSpObjectTokens", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Recognition.ISpObjectTokenCategory", "System.Speech")]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, "System.Speech.Synthesis.TtsEngine.ITtsEngine", "System.Speech")]
	internal static SpeechRecognitionEngine CreateSpeechRecognitionEngine(CultureInfo culture) => new(culture);

	Task InternalStartListening(SpeechToTextOptions options, CancellationToken token = default)
	{
		// The engine of a recognition that ended by itself (after AutoStopSilenceTimeout or an error) is still there, and so is one that a stop still waits
		// for. As on Android, iOS and Mac Catalyst, a recognition that a new one replaces reports nothing more
		ReleaseSilenceTimer();
		ReleaseEngine(offlineSpeechRecognizer);
		Initialize(options);

		// System.Speech applies InitialSilenceTimeout and BabbleTimeout only in RecognizeMode.Single: the toolkit ends a RecognizeMode.Multiple recognition after AutoStopSilenceTimeout of silence with its own timer
		if (options.AutoStopSilenceTimeout < SpeechToTextOptionsDefaults.AutoStopSilenceTimeout)
		{
			silenceTimeout = options.AutoStopSilenceTimeout < maximumSilenceTimeout ? options.AutoStopSilenceTimeout : maximumSilenceTimeout;

			lock (silenceTimerLock)
			{
				// Timer(TimerCallback) hands the timer itself to the callback as its state
				silenceTimer = new Timer(OnSilenceTimerElapsed);
			}
		}

		offlineSpeechRecognizer.SetInputToDefaultAudioDevice();
		StartRecognition(offlineSpeechRecognizer);

		return Task.CompletedTask;
	}

	void StartRecognition(SpeechRecognitionEngine engine)
	{
		engine.AudioStateChanged += OfflineSpeechRecognizer_StateChanged;
		engine.RecognizeCompleted += OnRecognizeCompleted;
		engine.SpeechRecognized += OnSpeechRecognized;

		sessionCompletedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		engine.RecognizeAsync(RecognizeMode.Multiple);
	}

	Task<SpeechToTextResult> InternalRecognizeAsync(Stream stream, SpeechToTextOptions options, CancellationToken cancellationToken) =>
		WindowsFileSpeechRecognition.RecognizeAsync(stream, options, OnRecognitionResultUpdated, cancellationToken);

	void OnRecognizeCompleted(object? sender, RecognizeCompletedEventArgs args)
	{
		// A handler of RecognitionResultCompleted can start the next session, which stores its own source
		var completedSource = sessionCompletedSource;
		Volatile.Write(ref didListeningSessionComplete, true);

		bool isEndedBySilenceTimer;
		lock (silenceTimerLock)
		{
			isEndedBySilenceTimer = isSilenceTimeoutReached;
		}

		// RecognizeAsyncStop marks the recognition that it ends as cancelled, but the user finished speaking (StopListenAsync or the silence timer), so what was recognized is the result
		if (args.Cancelled && !isEndedBySilenceTimer && !Volatile.Read(ref isStopRequested))
		{
			OnRecognitionResultCompleted(new SpeechToTextResult(recognitionText, new TaskCanceledException("Operation cancelled")));
		}
		else if (args.Error is not null)
		{
			OnRecognitionResultCompleted(SpeechToTextResult.Failed(new Exception(args.Error.ToString())));
		}
		else
		{
			OnRecognitionResultCompleted(SpeechToTextResult.Success(recognitionText));
		}

		completedSource?.TrySetResult();
	}

	void OnSpeechRecognized(object? sender, SpeechRecognizedEventArgs args)
	{
		recognitionText += args.Result.Text;
		if (speechToTextOptions?.ShouldReportPartialResults == true)
		{
			OnRecognitionResultUpdated(args.Result.Text);
		}
	}

	async Task InternalStopListeningAsync(CancellationToken cancellationToken)
	{
		ReleaseSilenceTimer();

		if (offlineSpeechRecognizer is not SpeechRecognitionEngine engine)
		{
			return;
		}

		var isFirstStop = false;

		try
		{
			// A handler of RecognitionResultCompleted can stop the session that has just completed: it must not wait for itself
			if (sessionCompletedSource is TaskCompletionSource completedSource && HasUnfinishedListeningSession)
			{
				isFirstStop = !Interlocked.Exchange(ref isStopRequested, true);

				// RecognizeAsyncStop blocks until the phrase that the engine hears has ended, which takes seconds while someone still speaks: on the main thread it would freeze the app
				await Task.Run(engine.RecognizeAsyncStop, CancellationToken.None).ConfigureAwait(false);

				// The engine posts RecognizeCompleted, so it comes later: a release before that would lose the event and with it the text
				await completedSource.Task.WaitAsync(maximumCompletionDelay, cancellationToken).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			// ignored. Recording may be already stopped
		}
		finally
		{
			if (isFirstStop)
			{
				// A start or a second stop can have detached the engine meanwhile, but it left the disposal to this stop
				TryDetachEngine(engine);
				engine.Dispose();
			}
			else
			{
				ReleaseEngine(engine);
			}
		}
	}

	void ReleaseSilenceTimer()
	{
		lock (silenceTimerLock)
		{
			silenceTimer?.Dispose();
			silenceTimer = null;
		}
	}

	// Dispose waits for the RecognizeAsyncStop that a stop still runs, until the phrase ends: on the main thread that would freeze the app, so that stop disposes the engine
	void ReleaseEngine(SpeechRecognitionEngine? engine)
	{
		var isAStopRunning = Volatile.Read(ref isStopRequested);

		if (TryDetachEngine(engine) && !isAStopRunning)
		{
			engine?.Dispose();
		}
	}

	// While a stop waits, a second stop or a new start can detach its engine first, and a new start stores another one
	bool TryDetachEngine(SpeechRecognitionEngine? engine)
	{
		// Read first: once the engine is detached, a new start can store its own source
		var completedSource = sessionCompletedSource;

		if (engine is null || !ReferenceEquals(Interlocked.CompareExchange(ref offlineSpeechRecognizer, null, engine), engine))
		{
			return false;
		}

		engine.AudioStateChanged -= OfflineSpeechRecognizer_StateChanged;
		engine.RecognizeCompleted -= OnRecognizeCompleted;
		engine.SpeechRecognized -= OnSpeechRecognized;

		// A stop that still waits for this engine has nothing left to wait for
		completedSource?.TrySetResult();
		return true;
	}

	[MemberNotNull(nameof(recognitionText), nameof(offlineSpeechRecognizer), nameof(speechToTextOptions))]
	void Initialize(SpeechToTextOptions options)
	{
		ThrowIfBuiltInComInteropIsDisabled();

		speechToTextOptions = options;
		recognitionText = string.Empty;
		sessionCompletedSource = null;
		isSilenceTimeoutReached = false;
		Volatile.Write(ref isStopRequested, false);
		Volatile.Write(ref didListeningSessionComplete, false);
		offlineSpeechRecognizer = CreateSpeechRecognitionEngine(options.Culture);
		offlineSpeechRecognizer.LoadGrammarAsync(new DictationGrammar());
	}

	void OfflineSpeechRecognizer_StateChanged(object? sender, AudioStateChangedEventArgs e)
	{
		// CurrentState is Stopped from the stop on, so the changes while the engine finishes would each report Stopped before the engine has stopped
		if (Volatile.Read(ref isStopRequested) && e.AudioState is not AudioState.Stopped)
		{
			return;
		}

		var currentState = CurrentState;

		lock (silenceTimerLock)
		{
			silenceTimer?.Change(currentState is SpeechToTextState.Silence ? silenceTimeout : Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
		}

		OnSpeechToTextStateChanged(currentState);
	}

	void OnSilenceTimerElapsed(object? state)
	{
		SpeechRecognitionEngine? engine;

		lock (silenceTimerLock)
		{
			// Timer.Dispose does not wait for a callback that already runs: a tick of the timer that a stop released must not end the next recognition
			if (!ReferenceEquals(state, silenceTimer))
			{
				return;
			}

			isSilenceTimeoutReached = true;
			engine = offlineSpeechRecognizer;
		}

		try
		{
			engine?.RecognizeAsyncStop();
		}
		catch
		{
			// ignored. Recording may be already stopped
		}
	}
}