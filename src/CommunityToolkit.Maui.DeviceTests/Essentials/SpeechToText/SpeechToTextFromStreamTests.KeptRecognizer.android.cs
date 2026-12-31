using System.Diagnostics;
using System.Globalization;
using System.Text;
using Android.Speech;
using CommunityToolkit.Maui.Media;

namespace CommunityToolkit.Maui.DeviceTests;

// RecognizeAsync keeps its recognizer until a newer session is in progress, so that Android does not unbind the connection to the recognition service
// under the session that the caller starts next. The tests count the kept recognizers; every count and flag goes through SpeechKeptRecognizerSupport.AssertObservedValue.
public sealed partial class SpeechToTextFromStreamTests
{
	const int maxListeningStartAttempts = 3;

	// A late first callback is not an error and cannot be observed, so the row waits a fixed time for it and then checks that nothing is left
	static readonly TimeSpan nextSessionCallbackWait = TimeSpan.FromSeconds(8);

	static readonly TimeSpan keptRecognizerReleaseTimeout = TimeSpan.FromSeconds(30);

	static long lastRecognizeAsyncReturnedTimestamp;

	[Theory]
	[MemberData(nameof(OnlineAndOffline))]
	public async Task RecognizeAsyncKeepsItsRecognizerUntilTheNextSessionIsInProgress(bool isOffline)
	{
		SetupBuilder();
		await SkipUnlessRecognitionIsPossibleAsync(isOffline);
		await SpeechKeptRecognizerSupport.ReleaseRecognizersOfEarlierTestsAsync();
		await using var speech = CreateImplementation(isOffline);

		await RecognizeShortAudioAsync(speech, isOffline);
		var recognizersKeptAfterFirstCall = await GetKeptStreamRecognizersAsync(speech);
		SpeechKeptRecognizerSupport.AssertObservedValue("stream entries after the first call", recognizersKeptAfterFirstCall.Length, 1, Stopwatch.GetElapsedTime(lastRecognizeAsyncReturnedTimestamp));

		await RecognizeShortAudioAsync(speech, isOffline);
		var recognizersKeptAfterSecondCall = await GetKeptStreamRecognizersAsync(speech);
		var isFirstCallsRecognizerStillKept = recognizersKeptAfterSecondCall.Any(kept => recognizersKeptAfterFirstCall.Any(first => ReferenceEquals(first, kept)));
		SpeechKeptRecognizerSupport.AssertObservedValue("stream entries after the second call", recognizersKeptAfterSecondCall.Length, 1, Stopwatch.GetElapsedTime(lastRecognizeAsyncReturnedTimestamp));
		SpeechKeptRecognizerSupport.AssertObservedValue("the first call's recognizer is still kept", isFirstCallsRecognizerStillKept, false);

		var timestampOfLastRecognizeAsync = lastRecognizeAsyncReturnedTimestamp;
		try
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				await speech.StartListenAsync(options);

				// The online start completes synchronously, so no platform callback can have released the recognizer yet: this tells a release at the start from one at its first callback
				if (!isOffline)
				{
					SpeechKeptRecognizerSupport.AssertObservedValue("stream entries right after the online start", SpeechKeptRecognizerSupport.CountKeptRecognizers(speech), 1, Stopwatch.GetElapsedTime(timestampOfLastRecognizeAsync));
					SpeechKeptRecognizerSupport.AssertObservedValue("the online session knows that a recognizer came before it", SpeechKeptRecognizerSupport.GetHadPreviousRecognizer(speech), true);
				}
			}).WaitAsync(listeningStartTimeout, CancellationToken.None);
		}
		catch (TimeoutException)
		{
			Assert.Fail("StartListenAsync did not complete within 30 s: the recognition service did not reply to the start.");
			throw;
		}

		var keptCountAfterTheSessionProgressed = await WaitForKeptStreamRecognizerCountAsync(speech, expected: 0, keptRecognizerReleaseTimeout);
		SpeechKeptRecognizerSupport.AssertObservedValue("stream entries after the listening session's first callback", keptCountAfterTheSessionProgressed, 0);
		await InvokeOnMainThreadAsync(() => speech.StopListenAsync());
	}

	[Theory]
	[MemberData(nameof(OnlineAndOffline))]
	public async Task RecognizeAsyncKeepsItsRecognizerWhenItFollowsStopListenAsyncInTheSameMainThreadTurn(bool isOffline)
	{
		SetupBuilder();
		await SkipUnlessRecognitionIsPossibleAsync(isOffline);
		await SpeechKeptRecognizerSupport.ReleaseRecognizersOfEarlierTestsAsync();
		List<ISpeechToText> speechesWithoutStoppedSession = [];

		try
		{
			for (var attempt = 1; attempt <= maxListeningStartAttempts; attempt++)
			{
				await using var stream = await OpenAssetAsync(shortWavAsset, isStreamSeekable: true);
				var (speech, recognizeTask) = await StartStopAndRecognizeAsync(isOffline, stream, speechesWithoutStoppedSession);
				if (recognizeTask is null)
				{
					continue;
				}

				var result = await recognizeTask;
				SkipOrFailWhenTheServiceHasNoNetwork(result, isOffline);
				result.EnsureSuccess();
				var timestampOfLastRecognizeAsync = Stopwatch.GetTimestamp();

				var entryCount = (await GetKeptStreamRecognizersAsync(speech)).Length;
				SpeechKeptRecognizerSupport.AssertObservedValue("entries after the stream released the stopped session", entryCount, 1, Stopwatch.GetElapsedTime(timestampOfLastRecognizeAsync));
				await speech.DisposeAsync();
				return;
			}

			Assert.Fail($"The stopped session was not in the Stopping phase in any of {maxListeningStartAttempts} attempts.");
		}
		finally
		{
			await DisposeSpeechesAsync(speechesWithoutStoppedSession);
		}
	}

	[Fact]
	public async Task DisposeAsyncKeepsTheRecognizerOfTheLastStreamForTheSessionOfAnotherInstance()
	{
		SetupBuilder();
		await SkipUnlessRecognitionIsPossibleAsync(isOffline: false);
		await SpeechKeptRecognizerSupport.ReleaseRecognizersOfEarlierTestsAsync();
		var speech = new SpeechToTextImplementation();

		await RecognizeShortAudioAsync(speech, isOffline: false);
		SpeechKeptRecognizerSupport.AssertObservedValue("stream entries before DisposeAsync", (await GetKeptStreamRecognizersAsync(speech)).Length, 1, Stopwatch.GetElapsedTime(lastRecognizeAsyncReturnedTimestamp));

		await speech.DisposeAsync();

		SpeechKeptRecognizerSupport.AssertObservedValue("stream entries after DisposeAsync", (await GetKeptStreamRecognizersAsync(speech)).Length, 1, Stopwatch.GetElapsedTime(lastRecognizeAsyncReturnedTimestamp));

		await using var nextSpeech = new SpeechToTextImplementation();
		await InvokeOnMainThreadAsync(() => nextSpeech.StartListenAsync(options)).WaitAsync(listeningStartTimeout, CancellationToken.None);
		var keptCountAfterTheSessionProgressed = await WaitForKeptStreamRecognizerCountAsync(nextSpeech, expected: 0, keptRecognizerReleaseTimeout);
		SpeechKeptRecognizerSupport.AssertObservedValue("stream entries after the first callback of the other instance's session", keptCountAfterTheSessionProgressed, 0);
		await InvokeOnMainThreadAsync(() => nextSpeech.StopListenAsync());
	}

	[Fact]
	public async Task RecognizeAsyncKeepsTheSuccessfulRecognizerWhenTwoLaterStreamsFailBeforeAnyCallback()
	{
		SetupBuilder();
		await SkipUnlessRecognitionIsPossibleAsync(isOffline: true);
		await SpeechKeptRecognizerSupport.ReleaseRecognizersOfEarlierTestsAsync();
		await using var speech = new OfflineSpeechToTextImplementation();

		await RecognizeShortAudioAsync(speech, isOffline: true);
		var successfulRecognizers = await GetKeptStreamRecognizersAsync(speech);

		await RecognizeWithAnUnsupportedCultureAsync(speech);
		await RecognizeWithAnUnsupportedCultureAsync(speech);
		var keptRecognizers = await GetKeptStreamRecognizersAsync(speech);

		var timestampOfLastRecognizeAsync = lastRecognizeAsyncReturnedTimestamp;
		SpeechKeptRecognizerSupport.AssertObservedValue("stream entries after a success and two failures", keptRecognizers.Length, 3, Stopwatch.GetElapsedTime(timestampOfLastRecognizeAsync));
		SpeechKeptRecognizerSupport.AssertObservedValue("the successful stream's recognizer is kept", keptRecognizers.Any(kept => successfulRecognizers.Any(successful => ReferenceEquals(successful, kept))), true);
	}

	[Fact]
	public async Task RecognizeAsyncReleasesItsRecognizerWhenNoSessionStartsWithinTheIdleDelay()
	{
		SetupBuilder();
		await SkipUnlessRecognitionIsPossibleAsync(isOffline: false);
		await SpeechKeptRecognizerSupport.ReleaseRecognizersOfEarlierTestsAsync();
		await using var speech = new SpeechToTextImplementation();

		await RecognizeShortAudioAsync(speech, isOffline: false);
		SpeechKeptRecognizerSupport.AssertObservedValue("stream entries after RecognizeAsync", (await GetKeptStreamRecognizersAsync(speech)).Length, 1, Stopwatch.GetElapsedTime(lastRecognizeAsyncReturnedTimestamp));

		var keptCountAfterTheIdleDelay = await WaitForKeptStreamRecognizerCountAsync(speech, expected: 0, SpeechKeptRecognizerSupport.IdleReleaseTimeout);
		SpeechKeptRecognizerSupport.AssertObservedValue("stream entries after the idle delay", keptCountAfterTheIdleDelay, 0);

		await AssertNextSessionRunsWithoutExceptionAndKeepsNothingAsync(speech);
	}

	// A stream that fails before any recognizer exists hands nothing over, but the session that StopListenAsync stopped is set aside during the stream
	[Fact]
	public async Task RecognizeAsyncReleasesTheStoppedSessionWhenNoSessionStartsWithinTheIdleDelay()
	{
		SetupBuilder();
		await SkipUnlessRecognitionIsPossibleAsync(isOffline: false);
		await SpeechKeptRecognizerSupport.ReleaseRecognizersOfEarlierTestsAsync();
		List<ISpeechToText> speechesWithoutStoppedSession = [];

		try
		{
			for (var attempt = 1; attempt <= maxListeningStartAttempts; attempt++)
			{
				using var undecodableStream = new MemoryStream(Encoding.UTF8.GetBytes("This is text, not audio."));
				var (speech, recognizeTask) = await StartStopAndRecognizeAsync(isOffline: false, undecodableStream, speechesWithoutStoppedSession);
				if (recognizeTask is null)
				{
					continue;
				}

				var result = await recognizeTask;
				var timestampOfLastRecognizeAsync = Stopwatch.GetTimestamp();
				Assert.False(result.IsSuccessful);
				var listeningEntryCount = await InvokeOnMainThreadAsync(() => SpeechKeptRecognizerSupport.CountKeptRecognizers(speech));
				SpeechKeptRecognizerSupport.AssertObservedValue("listening entries after a stream that failed before its recognizer", listeningEntryCount, 1, Stopwatch.GetElapsedTime(timestampOfLastRecognizeAsync));

				var listeningCountAfterTheIdleDelay = await SpeechKeptRecognizerSupport.WaitForCountAsync(() => InvokeOnMainThreadAsync(() => SpeechKeptRecognizerSupport.CountKeptRecognizers(speech)), expected: 0, SpeechKeptRecognizerSupport.IdleReleaseTimeout);
				SpeechKeptRecognizerSupport.AssertObservedValue("listening entries after the idle delay", listeningCountAfterTheIdleDelay, 0);

				await AssertNextSessionRunsWithoutExceptionAndKeepsNothingAsync(speech);
				await speech.DisposeAsync();
				return;
			}

			Assert.Fail($"The stopped session was not in the Stopping phase in any of {maxListeningStartAttempts} attempts.");
		}
		finally
		{
			await DisposeSpeechesAsync(speechesWithoutStoppedSession);
		}
	}

	[Fact]
	public async Task RecognizeAsyncReleasesItsRecognizerAfterTheIdleDelayWhenDisposeAsyncRanDuringTheStream()
	{
		SetupBuilder();
		await SkipUnlessRecognitionIsPossibleAsync(isOffline: false);
		await SpeechKeptRecognizerSupport.ReleaseRecognizersOfEarlierTestsAsync();

		var implementationReference = await RecognizeWhileDisposingAndGetImplementationReferenceAsync();

		var keptCountAfterTheIdleDelay = await SpeechKeptRecognizerSupport.WaitForCountAsync(() => CountKeptStreamRecognizersAsync(), expected: 0, SpeechKeptRecognizerSupport.IdleReleaseTimeout);
		SpeechKeptRecognizerSupport.AssertObservedValue("stream entries after the idle delay", keptCountAfterTheIdleDelay, 0);

		var collectStartTimestamp = Stopwatch.GetTimestamp();
		var wasCollected = await AssertionExtensions.WaitForCollect(new[] { implementationReference });
		Log($"collected={wasCollected} elapsed={Stopwatch.GetElapsedTime(collectStartTimestamp).TotalSeconds:F1}s");
		SpeechKeptRecognizerSupport.AssertObservedValue("the implementation was collected after the idle release", wasCollected, true);
	}

	static async Task<SpeechToTextResult> RecognizeShortAudioAsync(ISpeechToText speech, bool isOffline)
	{
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(shortWavAsset, isStreamSeekable: true);

		var result = await speech.RecognizeAsync(stream, options, cancellation.Token);
		lastRecognizeAsyncReturnedTimestamp = Stopwatch.GetTimestamp();

		SkipOrFailWhenTheServiceHasNoNetwork(result, isOffline);
		result.EnsureSuccess();
		return result;
	}

	static async Task RecognizeWithAnUnsupportedCultureAsync(ISpeechToText speech)
	{
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(shortWavAsset, isStreamSeekable: true);

		var result = await speech.RecognizeAsync(stream, new SpeechToTextOptions { Culture = new CultureInfo("fo-FO") }, cancellation.Token);
		lastRecognizeAsyncReturnedTimestamp = Stopwatch.GetTimestamp();

		Assert.False(result.IsSuccessful);
		Assert.IsType<NotSupportedException>(result.Exception);
	}

	// One main-thread turn, so that RecognizeAsync reads the session as stopped before its outcome can arrive. A session that is not stopped stays undisposed until the row ends, because destroying its recognizer could unbind the connection under the next attempt.
	static async Task<(ISpeechToText Speech, Task<SpeechToTextResult>? RecognizeTask)> StartStopAndRecognizeAsync(bool isOffline, Stream stream, List<ISpeechToText> speechesWithoutStoppedSession)
	{
		var speech = CreateImplementation(isOffline);
		try
		{
			await InvokeOnMainThreadAsync(() => speech.StartListenAsync(new SpeechToTextOptions { Culture = englishUnitedStates, ShouldReportPartialResults = false })).WaitAsync(listeningStartTimeout, CancellationToken.None);
		}
		catch (TimeoutException)
		{
			speechesWithoutStoppedSession.Add(speech);
			return (speech, null);
		}

		await GiveTheOnDeviceMicrophoneTimeToStartAsync(isOffline);

		Task<SpeechToTextResult>? recognizeTask = null;
		await InvokeOnMainThreadAsync(async () =>
		{
			await speech.StopListenAsync();
			if (SpeechKeptRecognizerSupport.GetListenerPhase(speech) is "Stopping")
			{
				recognizeTask = speech.RecognizeAsync(stream, new SpeechToTextOptions { Culture = englishUnitedStates, ShouldReportPartialResults = true });
			}
		});

		if (recognizeTask is null)
		{
			speechesWithoutStoppedSession.Add(speech);
		}

		return (speech, recognizeTask);
	}

	// The on-device service starts its microphone on a worker thread after the start; a stop that gets there first leaves the microphone running, and the next on-device session hears nothing
	static Task GiveTheOnDeviceMicrophoneTimeToStartAsync(bool isOffline) => isOffline ? Task.Delay(onDeviceMicrophoneStartAllowance) : Task.CompletedTask;

	static async Task DisposeSpeechesAsync(List<ISpeechToText> speeches)
	{
		foreach (var speech in speeches)
		{
			await InvokeOnMainThreadAsync(() => speech.StopListenAsync());
			await speech.DisposeAsync();
		}
	}

	// Created in a method of its own, so that nothing of the test keeps the implementation alive once the call returned
	static async Task<WeakReference> RecognizeWhileDisposingAndGetImplementationReferenceAsync()
	{
		var speech = new SpeechToTextImplementation();
		var disposeStartedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var disposeTask = Task.CompletedTask;
		EventHandler<SpeechToTextRecognitionResultUpdatedEventArgs> disposeOnTheFirstPartialResult = (_, _) =>
		{
			if (disposeStartedSource.TrySetResult())
			{
				disposeTask = Task.Run(async () => await speech.DisposeAsync());
			}
		};
		speech.RecognitionResultUpdated += disposeOnTheFirstPartialResult;
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(shortWavAsset, isStreamSeekable: false);

		var result = await speech.RecognizeAsync(stream, new SpeechToTextOptions { Culture = englishUnitedStates, ShouldReportPartialResults = true }, cancellation.Token);
		lastRecognizeAsyncReturnedTimestamp = Stopwatch.GetTimestamp();

		speech.RecognitionResultUpdated -= disposeOnTheFirstPartialResult;
		SkipOrFailWhenTheServiceHasNoNetwork(result, isOffline: false);
		result.EnsureSuccess();
		SpeechKeptRecognizerSupport.AssertObservedValue("DisposeAsync ran during the stream", disposeStartedSource.Task.IsCompleted, true);
		await disposeTask;
		SpeechKeptRecognizerSupport.AssertObservedValue("stream entries after RecognizeAsync", await CountKeptStreamRecognizersAsync(), 1, Stopwatch.GetElapsedTime(lastRecognizeAsyncReturnedTimestamp));
		return new WeakReference(speech);
	}

	static Task<int> CountKeptStreamRecognizersAsync() => InvokeOnMainThreadAsync(() => EndedSpeechRecognizers.GetRecognizers(isOnDevice: false).Length);

	static Task<SpeechRecognizer[]> GetKeptStreamRecognizersAsync(ISpeechToText speech) =>
		InvokeOnMainThreadAsync(() => SpeechKeptRecognizerSupport.GetKeptRecognizers(speech));

	static Task<int> WaitForKeptStreamRecognizerCountAsync(ISpeechToText speech, int expected, TimeSpan timeout) =>
		SpeechKeptRecognizerSupport.WaitForCountAsync(async () => (await GetKeptStreamRecognizersAsync(speech)).Length, expected, timeout);

	// An idle release that left its entries in the list would release them again at the next session's callback and end the app with an ObjectDisposedException
	static async Task AssertNextSessionRunsWithoutExceptionAndKeepsNothingAsync(ISpeechToText speech)
	{
		await InvokeOnMainThreadAsync(() => speech.StartListenAsync(options)).WaitAsync(listeningStartTimeout, CancellationToken.None);
		var startTimestamp = Stopwatch.GetTimestamp();
		while (Stopwatch.GetElapsedTime(startTimestamp) < nextSessionCallbackWait && await InvokeOnMainThreadAsync(() => SpeechKeptRecognizerSupport.GetListenerPhase(speech)) is "Listening")
		{
			await Task.Delay(100);
		}

		// A session that ended by itself while the row waited keeps its own recognizer
		var (keptCount, expectedCount) = await InvokeOnMainThreadAsync(() => (SpeechKeptRecognizerSupport.CountKeptRecognizers(speech), SpeechKeptRecognizerSupport.GetListenerPhase(speech) is null ? 1 : 0));
		SpeechKeptRecognizerSupport.AssertObservedValue("entries after the next session's first callback", keptCount, expectedCount);
		await InvokeOnMainThreadAsync(() => speech.StopListenAsync());
	}
}