using System.Diagnostics;
using System.Globalization;
using Android.Speech;
using CommunityToolkit.Maui.Media;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Storage;

namespace CommunityToolkit.Maui.DeviceTests;

// Without RECORD_AUDIO every stream and every listening session ends at once with InsufficientPermissions, so these rows need no network and run on CI.
// RecognizeAsync keeps its recognizer until a newer session is in progress or ends, or until the instance has been idle for the idle release delay.
public sealed partial class SpeechToTextFromStreamPermissionTests
{
	const string shortWavAsset = "speech/short-speech-16k-mono.wav";
	const string unsupportedOnDeviceCulture = "fo-FO";

	static readonly TimeSpan sessionOutcomeTimeout = TimeSpan.FromSeconds(30);
	static readonly SpeechToTextOptions englishOptions = new() { Culture = new CultureInfo("en-US") };

	static long lastRecognizeAsyncReturnedTimestamp;

	[Fact]
	public async Task RecognizeAsyncWithoutRecordAudioKeepsItsRecognizerUntilTheNextSessionEnds()
	{
		SetupBuilder();
		SkipUnlessStreamsFailWithoutRecordAudio();
		await using var speech = new SpeechToTextImplementation();
		var events = new SpeechEventRecorder(speech);

		await RecognizeWithoutRecordAudioAsync(speech);
		SpeechKeptRecognizerSupport.AssertObservedValue("entries after the failed stream", await CountEntriesAsync(speech), 1, Stopwatch.GetElapsedTime(lastRecognizeAsyncReturnedTimestamp));

		await InvokeOnMainThreadAsync(() => speech.StartListenAsync(englishOptions)).WaitAsync(sessionOutcomeTimeout, CancellationToken.None);
		await WaitForSessionOutcomeAsync(events);

		SpeechKeptRecognizerSupport.AssertObservedValue("entries after the listening session's outcome", await CountEntriesAsync(speech), 0);
		GC.KeepAlive(events);
	}

	[Fact]
	public async Task RecognizeAsyncKeepsTheRecognizerOfAStreamThatFailedBeforeItsSessionStarted()
	{
		SetupBuilder();
		await SkipUnlessOfflineStreamsFailForAnUnsupportedCultureAsync();
		await using var speech = new OfflineSpeechToTextImplementation();

		await RecognizeWithAnUnsupportedCultureAsync(speech);

		SpeechKeptRecognizerSupport.AssertObservedValue("entries after the failed stream", await CountEntriesAsync(speech), 1, Stopwatch.GetElapsedTime(lastRecognizeAsyncReturnedTimestamp));
	}

	[Fact]
	public async Task RecognizeAsyncKeepsAtMostTwoRecognizersOfFailedStreams()
	{
		SetupBuilder();
		await SkipUnlessOfflineStreamsFailForAnUnsupportedCultureAsync();
		await using var speech = new OfflineSpeechToTextImplementation();

		await RecognizeWithAnUnsupportedCultureAsync(speech);
		await RecognizeWithAnUnsupportedCultureAsync(speech);
		await RecognizeWithAnUnsupportedCultureAsync(speech);

		SpeechKeptRecognizerSupport.AssertObservedValue("entries after three failed streams", await CountEntriesAsync(speech), 2, Stopwatch.GetElapsedTime(lastRecognizeAsyncReturnedTimestamp));
	}

	[Fact]
	public async Task RecognizeAsyncWithoutRecordAudioReleasesItsRecognizerWhenNoSessionStartsWithinTheIdleDelay()
	{
		SetupBuilder();
		SkipUnlessStreamsFailWithoutRecordAudio();
		await using var speech = new SpeechToTextImplementation();
		var events = new SpeechEventRecorder(speech);

		await RecognizeWithoutRecordAudioAsync(speech);
		SpeechKeptRecognizerSupport.AssertObservedValue("entries after the failed stream", await CountEntriesAsync(speech), 1, Stopwatch.GetElapsedTime(lastRecognizeAsyncReturnedTimestamp));

		var entryCountAfterTheIdleDelay = await SpeechKeptRecognizerSupport.WaitForCountAsync(() => CountEntriesAsync(speech), expected: 0, SpeechKeptRecognizerSupport.IdleReleaseTimeout);
		SpeechKeptRecognizerSupport.AssertObservedValue("entries after the idle delay", entryCountAfterTheIdleDelay, 0);

		// An idle release that left its entries in the list would release them again when this session ends, and end the app with an ObjectDisposedException
		await InvokeOnMainThreadAsync(() => speech.StartListenAsync(englishOptions)).WaitAsync(sessionOutcomeTimeout, CancellationToken.None);
		await WaitForSessionOutcomeAsync(events);
		SpeechKeptRecognizerSupport.AssertObservedValue("entries after the next session's outcome", await CountEntriesAsync(speech), 0);
		GC.KeepAlive(events);
	}

	[Fact]
	public async Task OfflineRecognizeAsyncReleasesTheRecognizerOfAFailedStreamWhenNoSessionStartsWithinTheIdleDelay()
	{
		SetupBuilder();
		await SkipUnlessOfflineStreamsFailForAnUnsupportedCultureAsync();
		await using var speech = new OfflineSpeechToTextImplementation();

		await RecognizeWithAnUnsupportedCultureAsync(speech);
		SpeechKeptRecognizerSupport.AssertObservedValue("entries after the failed stream", await CountEntriesAsync(speech), 1, Stopwatch.GetElapsedTime(lastRecognizeAsyncReturnedTimestamp));

		var entryCountAfterTheIdleDelay = await SpeechKeptRecognizerSupport.WaitForCountAsync(() => CountEntriesAsync(speech), expected: 0, SpeechKeptRecognizerSupport.IdleReleaseTimeout);
		SpeechKeptRecognizerSupport.AssertObservedValue("entries after the idle delay", entryCountAfterTheIdleDelay, 0);
	}

	[Fact]
	public async Task FileRecognitionListenerReleasesOlderSessionsOnlyWhileItsStreamIsInProgress()
	{
		SetupBuilder();
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(33), "File recognition needs Android 13.");

		await InvokeOnMainThreadAsync(() =>
		{
			var releaseCount = 0;
			var listener = (IRecognitionListener)SpeechKeptRecognizerSupport.CreateFileRecognitionListener(() => releaseCount++);

			listener.OnRmsChanged(0);
			SpeechKeptRecognizerSupport.AssertObservedValue("releases after a progress callback", releaseCount, 1);

			listener.OnError(SpeechRecognizerError.NoMatch);
			SpeechKeptRecognizerSupport.AssertObservedValue("releases after the error", releaseCount, 1);

			listener.OnRmsChanged(0);
			listener.OnPartialResults(null);
			listener.OnResults(null);
			SpeechKeptRecognizerSupport.AssertObservedValue("releases after callbacks of an ended listener", releaseCount, 1);

			var releaseCountOfHandedOverListener = 0;
			var handedOverListener = (IRecognitionListener)SpeechKeptRecognizerSupport.CreateFileRecognitionListener(() => releaseCountOfHandedOverListener++);
			SpeechKeptRecognizerSupport.EndFileRecognitionListener(handedOverListener);
			handedOverListener.OnReadyForSpeech(null);
			SpeechKeptRecognizerSupport.AssertObservedValue("releases of a listener that was ended by the handover", releaseCountOfHandedOverListener, 0);
		});
	}

	[Fact]
	public async Task IdleReleaseKeepsTheRecognizersWhileAListeningSessionIsListening()
	{
		SetupBuilder();
		SkipUnlessStreamsFailWithoutRecordAudio();
		await using var speech = new SpeechToTextImplementation();
		await RecognizeWithoutRecordAudioAsync(speech);
		var timestampOfLastRecognizeAsync = lastRecognizeAsyncReturnedTimestamp;

		var countWhileListening = await InvokeOnMainThreadAsync(async () =>
		{
			await speech.StartListenAsync(englishOptions);
			SpeechKeptRecognizerSupport.ReleaseWhenIdle(speech, SpeechKeptRecognizerSupport.GetIdleReleaseGeneration(speech));
			return SpeechKeptRecognizerSupport.CountReplacedSessions(speech);
		});

		SpeechKeptRecognizerSupport.AssertObservedValue("entries after an idle release while listening", countWhileListening, 1, Stopwatch.GetElapsedTime(timestampOfLastRecognizeAsync));
	}

	[Fact]
	public async Task IdleReleaseKeepsTheRecognizersWhileAStoppedSessionHasNotReportedYet()
	{
		SetupBuilder();
		SkipUnlessStreamsFailWithoutRecordAudio();
		await using var speech = new SpeechToTextImplementation();
		var events = new SpeechEventRecorder(speech);
		await RecognizeWithoutRecordAudioAsync(speech);
		var timestampOfLastRecognizeAsync = lastRecognizeAsyncReturnedTimestamp;

		var stateWhileStopping = await InvokeOnMainThreadAsync(async () =>
		{
			await speech.StartListenAsync(englishOptions);
			await speech.StopListenAsync();
			SpeechKeptRecognizerSupport.ReleaseWhenIdle(speech, SpeechKeptRecognizerSupport.GetIdleReleaseGeneration(speech));
			return (Phase: SpeechKeptRecognizerSupport.GetListenerPhase(speech), Count: SpeechKeptRecognizerSupport.CountReplacedSessions(speech));
		});

		SpeechKeptRecognizerSupport.AssertObservedValue("phase of the stopped session", stateWhileStopping.Phase, "Stopping");
		SpeechKeptRecognizerSupport.AssertObservedValue("entries after an idle release while stopping", stateWhileStopping.Count, 1, Stopwatch.GetElapsedTime(timestampOfLastRecognizeAsync));
		await WaitForSessionOutcomeAsync(events);
		SpeechKeptRecognizerSupport.AssertObservedValue("entries after the stopped session's outcome", await CountEntriesAsync(speech), 0);
		GC.KeepAlive(events);
	}

	[Fact]
	public async Task IdleReleaseKeepsTheRecognizersWhileAListeningSessionStarts()
	{
		SetupBuilder();
		await SkipUnlessOfflineStreamsFailForAnUnsupportedCultureAsync();
		await using var speech = new OfflineSpeechToTextImplementation();
		await RecognizeWithAnUnsupportedCultureAsync(speech);
		var timestampOfLastRecognizeAsync = lastRecognizeAsyncReturnedTimestamp;
		Task? startTask = null;

		var stateWhileStarting = await InvokeOnMainThreadAsync(async () =>
		{
			startTask = speech.StartListenAsync(englishOptions);
			SpeechKeptRecognizerSupport.ReleaseWhenIdle(speech, SpeechKeptRecognizerSupport.GetIdleReleaseGeneration(speech));
			var startingState = (Phase: SpeechKeptRecognizerSupport.GetListenerPhase(speech), Count: SpeechKeptRecognizerSupport.CountReplacedSessions(speech));
			await speech.StopListenAsync();
			return startingState;
		});

		SpeechKeptRecognizerSupport.AssertObservedValue("phase of the starting session", stateWhileStarting.Phase, "Starting");
		SpeechKeptRecognizerSupport.AssertObservedValue("entries after an idle release while starting", stateWhileStarting.Count, 1, Stopwatch.GetElapsedTime(timestampOfLastRecognizeAsync));
		await startTask!.WaitAsync(sessionOutcomeTimeout);
	}

	[Fact]
	public async Task IdleReleaseKeepsTheRecognizersWhileAStreamIsRecognized()
	{
		SetupBuilder();
		SkipUnlessStreamsFailWithoutRecordAudio();
		await using var speech = new SpeechToTextImplementation();
		await RecognizeWithoutRecordAudioAsync(speech);
		var timestampOfLastRecognizeAsync = lastRecognizeAsyncReturnedTimestamp;
		await using var gatedStream = new SpeechToTextFromStreamTests.GatedStream(await FileSystem.OpenAppPackageFileAsync(shortWavAsset));
		using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(2));
		Task<SpeechToTextResult>? recognizeTask = null;

		try
		{
			recognizeTask = speech.RecognizeAsync(gatedStream, englishOptions, cancellation.Token);
			await gatedStream.ReadStartedTask.WaitAsync(sessionOutcomeTimeout);

			var countWhileRecognizing = await InvokeOnMainThreadAsync(() =>
			{
				SpeechKeptRecognizerSupport.ReleaseWhenIdle(speech, SpeechKeptRecognizerSupport.GetIdleReleaseGeneration(speech));
				return SpeechKeptRecognizerSupport.CountReplacedSessions(speech);
			});

			SpeechKeptRecognizerSupport.AssertObservedValue("entries after an idle release while a stream is recognized", countWhileRecognizing, 1, Stopwatch.GetElapsedTime(timestampOfLastRecognizeAsync));
		}
		finally
		{
			await cancellation.CancelAsync();
			if (recognizeTask is not null)
			{
				await Record.ExceptionAsync(() => recognizeTask);
			}
		}
	}

	[Fact]
	public async Task IdleReleaseOfAnEarlierStreamLeavesTheRecognizersOfTheLatestStream()
	{
		SetupBuilder();
		SkipUnlessStreamsFailWithoutRecordAudio();
		await using var speech = new SpeechToTextImplementation();
		await RecognizeWithoutRecordAudioAsync(speech);
		var generationOfFirstStream = SpeechKeptRecognizerSupport.GetIdleReleaseGeneration(speech);
		await RecognizeWithoutRecordAudioAsync(speech);
		var timestampOfLastRecognizeAsync = lastRecognizeAsyncReturnedTimestamp;
		var countBefore = await CountEntriesAsync(speech);

		var (countAfterStaleGeneration, countAfterCurrentGeneration) = await InvokeOnMainThreadAsync(() =>
		{
			SpeechKeptRecognizerSupport.ReleaseWhenIdle(speech, generationOfFirstStream);
			var countAfterStale = SpeechKeptRecognizerSupport.CountReplacedSessions(speech);
			SpeechKeptRecognizerSupport.ReleaseWhenIdle(speech, SpeechKeptRecognizerSupport.GetIdleReleaseGeneration(speech));
			return (countAfterStale, SpeechKeptRecognizerSupport.CountReplacedSessions(speech));
		});

		SpeechKeptRecognizerSupport.AssertObservedValue("entries after an idle release of an earlier stream", countAfterStaleGeneration, countBefore, Stopwatch.GetElapsedTime(timestampOfLastRecognizeAsync));
		SpeechKeptRecognizerSupport.AssertObservedValue("entries after the idle release of the latest stream", countAfterCurrentGeneration, 0);
	}

	// A session that ended by itself stays the current listener, so an idle release that tested for any listener would never release after "dictate, then transcribe a file"
	[Fact]
	public async Task IdleReleaseReleasesTheRecognizersWhenTheCurrentListenerHasEnded()
	{
		SetupBuilder();
		SkipUnlessStreamsFailWithoutRecordAudio();
		await using var speech = new SpeechToTextImplementation();
		var events = new SpeechEventRecorder(speech);
		await InvokeOnMainThreadAsync(() => speech.StartListenAsync(englishOptions)).WaitAsync(sessionOutcomeTimeout, CancellationToken.None);
		await WaitForSessionOutcomeAsync(events);
		await RecognizeWithoutRecordAudioAsync(speech);
		var timestampOfLastRecognizeAsync = lastRecognizeAsyncReturnedTimestamp;

		var (phase, countAfterRelease) = await InvokeOnMainThreadAsync(() =>
		{
			var currentPhase = SpeechKeptRecognizerSupport.GetListenerPhase(speech);
			SpeechKeptRecognizerSupport.ReleaseWhenIdle(speech, SpeechKeptRecognizerSupport.GetIdleReleaseGeneration(speech));
			return (currentPhase, SpeechKeptRecognizerSupport.CountReplacedSessions(speech));
		});

		SpeechKeptRecognizerSupport.AssertObservedValue("phase of the ended listener", phase, "Ended");
		SpeechKeptRecognizerSupport.AssertObservedValue("entries after an idle release when the listener has ended", countAfterRelease, 0, Stopwatch.GetElapsedTime(timestampOfLastRecognizeAsync));
		GC.KeepAlive(events);
	}

	static void SkipUnlessStreamsFailWithoutRecordAudio()
	{
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(33), "File recognition needs Android 13.");
		Skip.IfNot(SpeechRecognizer.IsRecognitionAvailable(Android.App.Application.Context), "Needs a speech recognition service on the device.");
		Skip.If(AndroidRuntimePermissions.IsGranted(Android.Manifest.Permission.RecordAudio), "RECORD_AUDIO is already granted.");
	}

	// An unsupported culture fails before the service gets a start, so these rows need on-device recognition, but neither a language pack nor the network
	static async Task SkipUnlessOfflineStreamsFailForAnUnsupportedCultureAsync()
	{
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(34), "On-device file recognition needs Android 14.");
		Skip.IfNot(SpeechRecognizer.IsOnDeviceRecognitionAvailable(Android.App.Application.Context), "Needs an on-device recognition service.");
		var (_, supportedLanguages) = await OfflineSpeechToTextTests.GetOnDeviceLanguagesAsync();
		Skip.If(supportedLanguages.Contains(unsupportedOnDeviceCulture, StringComparer.OrdinalIgnoreCase), $"The on-device recognizer supports {unsupportedOnDeviceCulture}.");
	}

	static async Task RecognizeWithoutRecordAudioAsync(ISpeechToText speech)
	{
		using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(2));
		await using var stream = await FileSystem.OpenAppPackageFileAsync(shortWavAsset);

		var result = await speech.RecognizeAsync(stream, englishOptions, cancellation.Token);
		lastRecognizeAsyncReturnedTimestamp = Stopwatch.GetTimestamp();

		Assert.False(result.IsSuccessful);
		Assert.IsType<PermissionException>(result.Exception);
	}

	static async Task RecognizeWithAnUnsupportedCultureAsync(ISpeechToText speech)
	{
		using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(2));
		await using var stream = await FileSystem.OpenAppPackageFileAsync(shortWavAsset);

		var result = await speech.RecognizeAsync(stream, new SpeechToTextOptions { Culture = new CultureInfo(unsupportedOnDeviceCulture) }, cancellation.Token);
		lastRecognizeAsyncReturnedTimestamp = Stopwatch.GetTimestamp();

		Assert.False(result.IsSuccessful);
		Assert.IsType<NotSupportedException>(result.Exception);
	}

	static Task<int> CountEntriesAsync(ISpeechToText speech) => InvokeOnMainThreadAsync(() => SpeechKeptRecognizerSupport.CountReplacedSessions(speech));

	static Task WaitForSessionOutcomeAsync(SpeechEventRecorder events) =>
		AssertionExtensions.AssertEventually(() => events.Results.Count > 0, (int)sessionOutcomeTimeout.TotalMilliseconds, 25, "The listening session reported no outcome.");
}