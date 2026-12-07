using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using Android.Speech;
using CommunityToolkit.Maui.Media;
using Microsoft.Maui.Storage;

namespace CommunityToolkit.Maui.DeviceTests;

// The Google recognition service decodes nothing itself: the toolkit decodes the file and feeds the service through a pipe. These tests
// run the real service, so they skip when the device has none, and when it has no network (the default service is a network service).
// Every CI job declares OnlineSpeechRecognition missing, so CI never sends the audio to Google's service.
[Category(TestCategory.SpeechToTextFromStream)]
[Collection(TestCollections.PermanentAndroidGrants)]
public sealed partial class SpeechToTextFromStreamTests : CommunityToolkitHandlerTestBase
{
	const string shortWavAsset = "speech/short-speech-16k-mono.wav";
	const string shortAacAsset = "speech/short-speech-aac.m4a";
	const string shortMp3Asset = "speech/short-speech.mp3";
	const string longAacAsset = "speech/long-speech-aac.m4a";
	const string expectedPhrase = "public domain";

	// The on-device recognizer loses this second sentence when the audio is fed faster than the speech
	const string secondSentencePhrase = "Henry David";
	const string firstPhraseOfLongAudio = "public domain";
	// The last sentence, "End of chapter one, part five": Android 14's on-device recognizer writes its first word as "and", and "of chapter" occurs nowhere else in the clip
	const string lastPhraseOfLongAudio = "of chapter";
	const string onDeviceLanguage = "en-US";
	const string logTag = "SpeechToTextFromStream";

	static readonly TimeSpan recognitionTimeout = TimeSpan.FromMinutes(2);
	static readonly TimeSpan longRecognitionTimeout = TimeSpan.FromMinutes(4);
	static readonly TimeSpan maximumTimeFromCancelToEnd = TimeSpan.FromSeconds(10);
	static readonly TimeSpan timeBeforeTheCancelOfAnOnDeviceRecognition = TimeSpan.FromSeconds(3);
	static readonly TimeSpan queuedCallbacksTimeout = TimeSpan.FromSeconds(10);
	static readonly TimeSpan sessionRejectionWindow = TimeSpan.FromSeconds(2);
	static readonly TimeSpan listeningStartTimeout = TimeSpan.FromSeconds(30);
	static readonly TimeSpan onDeviceMicrophoneStartAllowance = TimeSpan.FromSeconds(1);
	static readonly CultureInfo englishUnitedStates = new(onDeviceLanguage);
	static readonly SpeechToTextOptions options = new() { Culture = englishUnitedStates };

	public static TheoryData<bool> OnlineAndOffline => [false, true];

	[SupportedOSPlatformGuard("android33.0")]
	static bool IsAndroid13OrNewer => OperatingSystem.IsAndroidVersionAtLeast(33);

	[SupportedOSPlatformGuard("android34.0")]
	static bool IsAndroid14OrNewer => OperatingSystem.IsAndroidVersionAtLeast(34);

	static bool IsRecognitionAvailable => SpeechRecognizer.IsRecognitionAvailable(Android.App.Application.Context);

	[Theory]
	[InlineData(shortWavAsset, false)]
	[InlineData(shortWavAsset, true)]
	[InlineData(shortAacAsset, false)]
	[InlineData(shortMp3Asset, false)]
	public async Task RecognizeAsyncTranscribesAFile(string assetName, bool isStreamSeekable)
	{
		SetupBuilder();

		if (!IsAndroid13OrNewer)
		{
			await AssertFileRecognitionIsNotSupported(SpeechToText.Default);
			return;
		}

		RequireOnlineSpeechRecognition();
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(assetName, isStreamSeekable);
		Assert.Equal(isStreamSeekable, stream.CanSeek);

		var result = await SpeechToText.Default.RecognizeAsync(stream, options, cancellation.Token);

		SkipOrFailWhenTheServiceHasNoNetwork(result, isOffline: false);
		AssertContainsExpectedPhrase(result, assetName, isStreamSeekable, isOffline: false);
	}

	[Theory]
	[InlineData(shortWavAsset)]
	[InlineData(shortAacAsset)]
	public async Task OfflineRecognizeAsyncTranscribesAFile(string assetName)
	{
		SetupBuilder();

		if (!IsAndroid14OrNewer)
		{
			await AssertFileRecognitionIsNotSupported(OfflineSpeechToText.Default);
			return;
		}

		await SkipUnlessOnDeviceRecognitionIsPossibleAsync();
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(assetName, isStreamSeekable: false);

		var result = await OfflineSpeechToText.Default.RecognizeAsync(stream, options, cancellation.Token);

		AssertContainsExpectedPhrase(result, assetName, isStreamSeekable: false, isOffline: true);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RecognizeAsyncReportsPartialResultsOnlyWhenAskedAndNotAfterItReturned(bool shouldReportPartialResults)
	{
		SetupBuilder();
		Skip.IfNot(IsAndroid13OrNewer, "File recognition needs Android 13.");
		RequireOnlineSpeechRecognition();
		await using var speech = new SpeechToTextImplementation();
		var partialResultCount = 0;
		EventHandler<SpeechToTextRecognitionResultUpdatedEventArgs> countPartialResult = (_, _) => Interlocked.Increment(ref partialResultCount);
		speech.RecognitionResultUpdated += countPartialResult;
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(shortWavAsset, isStreamSeekable: false);

		var result = await speech.RecognizeAsync(stream, new SpeechToTextOptions { Culture = englishUnitedStates, ShouldReportPartialResults = shouldReportPartialResults }, cancellation.Token);

		SkipOrFailWhenTheServiceHasNoNetwork(result, isOffline: false);
		result.EnsureSuccess();
		var partialResultCountAtReturn = Volatile.Read(ref partialResultCount);
		await WaitForQueuedRecognitionCallbacksAsync();

		Log($"partialResults={partialResultCountAtReturn} requested={shouldReportPartialResults}");
		Assert.Equal(partialResultCountAtReturn, Volatile.Read(ref partialResultCount));
		Assert.Equal(shouldReportPartialResults, partialResultCountAtReturn > 0);
		GC.KeepAlive(countPartialResult);
	}

	[Fact]
	public async Task RecognizeAsyncFailsWithNotSupportedExceptionForAudioThatCannotBeDecoded()
	{
		SetupBuilder();
		Skip.IfNot(IsAndroid13OrNewer, "The audio is checked after the Android version.");
		Skip.IfNot(IsRecognitionAvailable, "Needs a speech recognition service on the device.");
		using var stream = new MemoryStream(Encoding.UTF8.GetBytes("This is text, not audio."));

		var result = await SpeechToText.Default.RecognizeAsync(stream, options);

		Assert.False(result.IsSuccessful);
		Assert.IsType<NotSupportedException>(result.Exception);
		Assert.True(stream.CanRead, "The caller's stream must stay open.");
	}

	[Fact]
	public async Task RecognizeAsyncSurvivesThePlatformClosingTheDataSourceLater()
	{
		SetupBuilder();
		Skip.IfNot(IsAndroid13OrNewer, "The audio is checked after the Android version.");
		Skip.IfNot(IsRecognitionAvailable, "Needs a speech recognition service on the device.");

		for (var attempt = 0; attempt < 3; attempt++)
		{
			using var stream = new MemoryStream(Encoding.UTF8.GetBytes("This is text, not audio."));
			var result = await SpeechToText.Default.RecognizeAsync(stream, options);

			Assert.False(result.IsSuccessful);
			Assert.IsType<NotSupportedException>(result.Exception);
		}

		Java.Lang.Runtime.GetRuntime()?.Gc();
		GC.Collect();
		GC.WaitForPendingFinalizers();
		// A window for a crash, not a wait for a callback: the platform closes the data source on a binder thread after the GC
		await Task.Delay(TimeSpan.FromSeconds(2));
	}

	[Fact]
	public async Task RecognizeAsyncFaultsWithOperationCanceledExceptionForACanceledToken()
	{
		SetupBuilder();
		using var stream = new MemoryStream();
		using var cancellation = new CancellationTokenSource();
		await cancellation.CancelAsync();

		var task = SpeechToText.Default.RecognizeAsync(stream, options, cancellation.Token);

		var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
		Assert.Equal(cancellation.Token, exception.CancellationToken);
	}

	[Fact]
	public async Task OfflineRecognizeAsyncFaultsWithOperationCanceledExceptionForACanceledToken()
	{
		SetupBuilder();
		using var stream = new MemoryStream();
		using var cancellation = new CancellationTokenSource();
		await cancellation.CancelAsync();

		var task = OfflineSpeechToText.Default.RecognizeAsync(stream, options, cancellation.Token);

		var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
		Assert.Equal(cancellation.Token, exception.CancellationToken);
	}

	[Fact]
	public async Task RecognizeAsyncFaultsWithInvalidOperationExceptionWhileAnotherStreamIsRecognized()
	{
		SetupBuilder();
		Skip.IfNot(IsAndroid13OrNewer, "File recognition needs Android 13.");
		RequireOnlineSpeechRecognition();
		await using var speech = new SpeechToTextImplementation();

		// A non-seekable stream is copied in managed code that observes the token, so the first call can be canceled while it waits for the gate
		await using var gatedStream = new GatedStream(await OpenAssetAsync(shortWavAsset, isStreamSeekable: false));
		using var firstCallCancellation = new CancellationTokenSource(recognitionTimeout);
		Task<SpeechToTextResult>? firstCallTask = null;
		try
		{
			firstCallTask = speech.RecognizeAsync(gatedStream, options, firstCallCancellation.Token);
			await gatedStream.ReadStartedTask.WaitAsync(TimeSpan.FromSeconds(30));
			using var secondStream = new MemoryStream();

			var secondCallTask = speech.RecognizeAsync(secondStream, options);
			await Assert.ThrowsAsync<InvalidOperationException>(() => secondCallTask);
			await Assert.ThrowsAsync<InvalidOperationException>(() => InvokeOnMainThreadAsync(() => speech.StartListenAsync(options)));

			gatedStream.Release();
			var firstCallResult = await firstCallTask;
			SkipOrFailWhenTheServiceHasNoNetwork(firstCallResult, isOffline: false);
			AssertContainsExpectedPhrase(firstCallResult, shortWavAsset, isStreamSeekable: false, isOffline: false);

			await using var thirdStream = await OpenAssetAsync(shortWavAsset, isStreamSeekable: false);
			var thirdCallResult = await speech.RecognizeAsync(thirdStream, options, firstCallCancellation.Token);
			AssertContainsExpectedPhrase(thirdCallResult, shortWavAsset, isStreamSeekable: false, isOffline: false);
		}
		finally
		{
			gatedStream.Release();
			await firstCallCancellation.CancelAsync();
			if (firstCallTask is not null)
			{
				await Record.ExceptionAsync(() => firstCallTask);
			}
		}
	}

	// The first call waits inside its copy of the stream, before any recognizer exists, and is canceled there: this row needs no network, so it runs on CI
	[Fact]
	public async Task RecognizeAsyncFaultsWithInvalidOperationExceptionWhileAnotherStreamIsCopied()
	{
		SetupBuilder();
		Skip.IfNot(IsAndroid13OrNewer, "The stream is read after the Android version check.");
		Skip.IfNot(IsRecognitionAvailable, "Needs a speech recognition service on the device.");
		await using var speech = new SpeechToTextImplementation();
		var temporaryFilesBefore = ListTemporaryAudioFiles();

		await using var gatedStream = new GatedStream(await OpenAssetAsync(shortWavAsset, isStreamSeekable: false));
		using var firstCallCancellation = new CancellationTokenSource(recognitionTimeout);
		Task<SpeechToTextResult>? firstCallTask = null;
		try
		{
			firstCallTask = speech.RecognizeAsync(gatedStream, options, firstCallCancellation.Token);
			await gatedStream.ReadStartedTask.WaitAsync(TimeSpan.FromSeconds(30));
			using var secondStream = new MemoryStream();

			await Assert.ThrowsAsync<InvalidOperationException>(() => speech.RecognizeAsync(secondStream, options));
			await Assert.ThrowsAsync<InvalidOperationException>(() => InvokeOnMainThreadAsync(() => speech.StartListenAsync(options)));

			await firstCallCancellation.CancelAsync();
			var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => firstCallTask);
			Assert.Equal(firstCallCancellation.Token, exception.CancellationToken);
			Assert.Equal(temporaryFilesBefore, ListTemporaryAudioFiles());
		}
		finally
		{
			await firstCallCancellation.CancelAsync();
			if (firstCallTask is not null)
			{
				await Record.ExceptionAsync(() => firstCallTask);
			}
		}
	}

	// The service falls back to another language and reports no error for a culture it does not know (measured on API 33 and 35)
	[Theory]
	[InlineData("fo-FO")]
	[InlineData("kl-GL")]
	public async Task RecognizeAsyncFallsBackToAnotherLanguageForAnUnsupportedCulture(string cultureName)
	{
		SetupBuilder();
		Skip.IfNot(IsAndroid13OrNewer, "File recognition needs Android 13.");
		RequireOnlineSpeechRecognition();
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(shortWavAsset, isStreamSeekable: false);

		var result = await SpeechToText.Default.RecognizeAsync(stream, new SpeechToTextOptions { Culture = new CultureInfo(cultureName) }, cancellation.Token);

		SkipOrFailWhenTheServiceHasNoNetwork(result, isOffline: false);
		AssertContainsExpectedPhrase(result, shortWavAsset, isStreamSeekable: false, isOffline: false);
	}

	[Fact]
	public async Task OfflineRecognizeAsyncFailsWithNotSupportedExceptionForAnUnsupportedCulture()
	{
		SetupBuilder();
		Skip.IfNot(IsAndroid14OrNewer, "On-device file recognition needs Android 14.");
		Skip.IfNot(SpeechRecognizer.IsOnDeviceRecognitionAvailable(Android.App.Application.Context), "Needs an on-device recognition service.");
		AndroidRuntimePermissions.EnsureGranted(Android.Manifest.Permission.RecordAudio);
		var (_, supportedLanguages) = await OfflineSpeechToTextTests.GetOnDeviceLanguagesAsync();
		var unsupportedCultureName = new[] { "fo-FO", "kl-GL", "gv-IM" }.FirstOrDefault(cultureName => !supportedLanguages.Contains(cultureName, StringComparer.OrdinalIgnoreCase));
		Skip.If(unsupportedCultureName is null, "The on-device recognizer supports every culture that the test tries.");
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(shortWavAsset, isStreamSeekable: false);

		var result = await OfflineSpeechToText.Default.RecognizeAsync(stream, new SpeechToTextOptions { Culture = new CultureInfo(unsupportedCultureName) }, cancellation.Token);

		Assert.False(result.IsSuccessful);
		Assert.IsType<NotSupportedException>(result.Exception);
	}

	[Fact]
	public async Task OfflineRecognizeAsyncRecognizesTwiceInARow()
	{
		SetupBuilder();
		Skip.IfNot(IsAndroid14OrNewer, "On-device file recognition needs Android 14.");
		await SkipUnlessOnDeviceRecognitionIsPossibleAsync();
		const int roundCount = 5;

		for (var round = 1; round <= roundCount; round++)
		{
			using var cancellation = new CancellationTokenSource(recognitionTimeout);
			await using var stream = await OpenAssetAsync(shortWavAsset, isStreamSeekable: false);

			var result = await OfflineSpeechToText.Default.RecognizeAsync(stream, options, cancellation.Token);

			Log($"round={round}");
			AssertContainsExpectedPhrase(result, shortWavAsset, isStreamSeekable: false, isOffline: true);
		}
	}

	[Theory]
	[MemberData(nameof(OnlineAndOffline))]
	public async Task RecognizeAsyncEndsPromptlyWhenTheTokenIsCanceledWhileItRecognizes(bool isOffline)
	{
		SetupBuilder();

		if (isOffline)
		{
			Skip.IfNot(IsAndroid14OrNewer, "On-device file recognition needs Android 14.");
			await SkipUnlessOnDeviceRecognitionIsPossibleAsync();
		}
		else
		{
			Skip.IfNot(IsAndroid13OrNewer, "File recognition needs Android 13.");
			RequireOnlineSpeechRecognition();
		}

		await using ISpeechToText speech = isOffline ? new OfflineSpeechToTextImplementation() : new SpeechToTextImplementation();

		// The on-device recognizer gets paced audio and its partial results are unproven, so its cancel comes from a timer inside the paced writes
		await CancelDuringRecognitionAsync(speech, isOffline ? timeBeforeTheCancelOfAnOnDeviceRecognition : null);

		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(shortWavAsset, isStreamSeekable: false);
		var result = await speech.RecognizeAsync(stream, options, cancellation.Token);
		SkipOrFailWhenTheServiceHasNoNetwork(result, isOffline: isOffline);
		AssertContainsExpectedPhrase(result, shortWavAsset, isStreamSeekable: false, isOffline);
	}

	[Fact]
	public async Task RecognizeAsyncDeletesItsTemporaryFile()
	{
		SetupBuilder();
		Skip.IfNot(IsAndroid13OrNewer, "File recognition needs Android 13.");
		RequireOnlineSpeechRecognition();
		await using var speech = new SpeechToTextImplementation();
		var temporaryFilesBefore = ListTemporaryAudioFiles();

		using (var cancellation = new CancellationTokenSource(recognitionTimeout))
		{
			await using var stream = await OpenAssetAsync(shortWavAsset, isStreamSeekable: false);
			var result = await speech.RecognizeAsync(stream, options, cancellation.Token);
			SkipOrFailWhenTheServiceHasNoNetwork(result, isOffline: false);
			result.EnsureSuccess();
		}

		Assert.Equal(temporaryFilesBefore, ListTemporaryAudioFiles());

		await CancelOnTheFirstPartialResultAsync(speech);

		Assert.Equal(temporaryFilesBefore, ListTemporaryAudioFiles());
	}

	[Fact]
	public async Task RecognizeAsyncDeletesItsTemporaryFileForAudioThatCannotBeDecoded()
	{
		SetupBuilder();
		Skip.IfNot(IsAndroid13OrNewer, "The audio is checked after the Android version.");
		Skip.IfNot(IsRecognitionAvailable, "Needs a speech recognition service on the device.");
		await using var speech = new SpeechToTextImplementation();
		var temporaryFilesBefore = ListTemporaryAudioFiles();

		await using (var undecodableStream = new NonSeekableStream(Encoding.UTF8.GetBytes("This is text, not audio.")))
		{
			var result = await speech.RecognizeAsync(undecodableStream, options);

			Assert.False(result.IsSuccessful);
			Assert.IsType<NotSupportedException>(result.Exception);
		}

		Assert.Equal(temporaryFilesBefore, ListTemporaryAudioFiles());
	}

	[Fact]
	public async Task RecognizeAsyncReadsASeekableStreamFromItsBeginningAndLeavesItOpen()
	{
		SetupBuilder();
		Skip.IfNot(IsAndroid13OrNewer, "File recognition needs Android 13.");
		RequireOnlineSpeechRecognition();
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(shortWavAsset, isStreamSeekable: true);
		stream.Position = stream.Length / 2;

		var result = await SpeechToText.Default.RecognizeAsync(stream, options, cancellation.Token);

		SkipOrFailWhenTheServiceHasNoNetwork(result, isOffline: false);
		AssertContainsExpectedPhrase(result, shortWavAsset, isStreamSeekable: true, isOffline: false);
		Assert.True(stream.CanRead, "The caller's stream must stay open.");
	}

	[Theory]
	[MemberData(nameof(OnlineAndOffline))]
	public async Task RecognizeAsyncTranscribesAFileLongerThanAMinute(bool isOffline)
	{
		SetupBuilder();
		await SkipUnlessRecognitionIsPossibleAsync(isOffline);
		ISpeechToText speech = isOffline ? OfflineSpeechToText.Default : SpeechToText.Default;
		string? lastPartialResult = null;
		EventHandler<SpeechToTextRecognitionResultUpdatedEventArgs> storeLastPartialResult = (_, e) => Volatile.Write(ref lastPartialResult, e.RecognitionResult);
		using var cancellation = new CancellationTokenSource(longRecognitionTimeout);
		await using var stream = await OpenAssetAsync(longAacAsset, isStreamSeekable: false);
		var startTimestamp = Stopwatch.GetTimestamp();
		speech.RecognitionResultUpdated += storeLastPartialResult;

		try
		{
			var result = await speech.RecognizeAsync(stream, new SpeechToTextOptions { Culture = englishUnitedStates, ShouldReportPartialResults = true }, cancellation.Token);

			Log($"long audio offline={isOffline} outcome={(result.IsSuccessful ? "success" : "failed")} elapsed={Stopwatch.GetElapsedTime(startTimestamp).TotalSeconds:F1}s words={(result.IsSuccessful ? result.Text.Split(' ').Length : 0)} text='{(result.IsSuccessful ? result.Text : result.Exception.Message)}'");
			SkipOrFailWhenTheServiceHasNoNetwork(result, isOffline: isOffline);
			result.EnsureSuccess();
			Assert.Contains(firstPhraseOfLongAudio, result.Text, StringComparison.OrdinalIgnoreCase);
			Assert.Contains(lastPhraseOfLongAudio, result.Text, StringComparison.OrdinalIgnoreCase);

			var lastPartialResultAtReturn = Volatile.Read(ref lastPartialResult);
			Log($"long audio offline={isOffline} lastPartialResult='{lastPartialResultAtReturn}'");
			// The last partial result is from the final sentence, so the first sentence in it proves that partial results carry the text so far
			Assert.NotNull(lastPartialResultAtReturn);
			Assert.Contains(firstPhraseOfLongAudio, lastPartialResultAtReturn, StringComparison.OrdinalIgnoreCase);
		}
		finally
		{
			speech.RecognitionResultUpdated -= storeLastPartialResult;
			GC.KeepAlive(storeLastPartialResult);
		}
	}

	[Theory]
	[MemberData(nameof(OnlineAndOffline))]
	public async Task RecognizeAsyncTranscribesAFileRightAfterStopListenAsync(bool isOffline)
	{
		SetupBuilder();
		await SkipUnlessRecognitionIsPossibleAsync(isOffline);

		for (var round = 1; round <= 3; round++)
		{
			await using var speech = CreateImplementation(isOffline);
			var events = new SpeechEventRecorder(speech);
			using var cancellation = new CancellationTokenSource(recognitionTimeout);
			await using var stream = await OpenAssetAsync(shortWavAsset, isStreamSeekable: true);
			var stoppedSessionOutcomeTimestamp = 0L;
			var firstStreamPartialResultTimestamp = 0L;
			EventHandler<SpeechToTextRecognitionResultCompletedEventArgs> recordCompletedOutcome = (_, _) => Interlocked.CompareExchange(ref stoppedSessionOutcomeTimestamp, Stopwatch.GetTimestamp(), 0);
			EventHandler<SpeechToTextRecognitionResultUpdatedEventArgs> recordFirstStreamPartialResult = (_, e) =>
			{
				if (!string.IsNullOrEmpty(e.RecognitionResult))
				{
					Interlocked.CompareExchange(ref firstStreamPartialResultTimestamp, Stopwatch.GetTimestamp(), 0);
				}
			};
			var stopTimestamp = 0L;

			try
			{
				// The on-device start waits for the service's reply to CheckRecognitionSupport, which the unbinding of a destroyed recognizer can lose; the dispose below then ends the pending start
				// No partial results from the listening session, so every RecognitionResultUpdated after the stop is the stream's
				await InvokeOnMainThreadAsync(() => speech.StartListenAsync(new SpeechToTextOptions { Culture = englishUnitedStates, ShouldReportPartialResults = false })).WaitAsync(listeningStartTimeout, CancellationToken.None);
				await GiveTheOnDeviceMicrophoneTimeToStartAsync(isOffline);
				await InvokeOnMainThreadAsync(async () =>
				{
					await speech.StopListenAsync();
					stopTimestamp = Stopwatch.GetTimestamp();
					speech.RecognitionResultCompleted += recordCompletedOutcome;
					speech.RecognitionResultUpdated += recordFirstStreamPartialResult;
				}).WaitAsync(listeningStartTimeout, CancellationToken.None);
			}
			catch (TimeoutException)
			{
				Assert.Fail("StartListenAsync did not complete within 30 s: the recognition service did not reply to the start.");
				throw;
			}

			var recognizeCallTimestamp = Stopwatch.GetTimestamp();

			try
			{
				var result = await speech.RecognizeAsync(stream, new SpeechToTextOptions { Culture = englishUnitedStates, ShouldReportPartialResults = true }, cancellation.Token);

				SkipOrFailWhenTheServiceHasNoNetwork(result, isOffline: isOffline);
				await WaitForQueuedRecognitionCallbacksAsync();
				var outcomeTimestamp = Interlocked.Read(ref stoppedSessionOutcomeTimestamp);
				var firstPartialResultTimestamp = Interlocked.Read(ref firstStreamPartialResultTimestamp);
				var millisecondsToOutcome = outcomeTimestamp == 0 ? "none" : Stopwatch.GetElapsedTime(stopTimestamp, outcomeTimestamp).TotalMilliseconds.ToString("F0", CultureInfo.InvariantCulture);
				var millisecondsToFirstPartialResult = firstPartialResultTimestamp == 0 ? "none" : Stopwatch.GetElapsedTime(stopTimestamp, firstPartialResultTimestamp).TotalMilliseconds.ToString("F0", CultureInfo.InvariantCulture);
				Log($"round={round} offline={isOffline} successful={result.IsSuccessful} entries={events.Entries.Length} msStopToStoppedSessionOutcome={millisecondsToOutcome} msStopToFirstStreamPartialResult={millisecondsToFirstPartialResult} msStopToRecognizeCall={Stopwatch.GetElapsedTime(stopTimestamp, recognizeCallTimestamp).TotalMilliseconds:F0} text='{(result.IsSuccessful ? result.Text : result.Exception.Message)}'");
				result.EnsureSuccess();
				Assert.Contains(expectedPhrase, result.Text, StringComparison.OrdinalIgnoreCase);
				Assert.DoesNotContain(GetFailureMessages(events), message => message.Contains(nameof(SpeechRecognizerError.RecognizerBusy), StringComparison.Ordinal));
			}
			finally
			{
				speech.RecognitionResultCompleted -= recordCompletedOutcome;
				speech.RecognitionResultUpdated -= recordFirstStreamPartialResult;
				GC.KeepAlive(events);
			}
		}
	}

	[Theory]
	[MemberData(nameof(OnlineAndOffline))]
	public async Task StartListenAsyncStartsRightAfterRecognizeAsync(bool isOffline)
	{
		SetupBuilder();
		await SkipUnlessRecognitionIsPossibleAsync(isOffline);
		await using var speech = CreateImplementation(isOffline);
		var events = new SpeechEventRecorder(speech);
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(shortWavAsset, isStreamSeekable: true);
		var result = await speech.RecognizeAsync(stream, options, cancellation.Token);
		SkipOrFailWhenTheServiceHasNoNetwork(result, isOffline: isOffline);
		result.EnsureSuccess();

		try
		{
			// The on-device start waits for the service's reply to CheckRecognitionSupport, which a destroyed stream recognizer could lose (the reason RecognizeAsync keeps it); the dispose then ends the pending start
			await InvokeOnMainThreadAsync(() => speech.StartListenAsync(options)).WaitAsync(listeningStartTimeout, CancellationToken.None);

			var didPlatformReportBusyOrDisconnected = await AssertHelpers.Wait(() => GetFailureMessages(events).Any(IsBusyOrDisconnectedMessage), (int)sessionRejectionWindow.TotalMilliseconds, 25);
			Assert.False(didPlatformReportBusyOrDisconnected, $"The recognition service rejected the session: {string.Join(", ", GetFailureMessages(events))}");
		}
		catch (TimeoutException)
		{
			Assert.Fail("StartListenAsync did not complete within 30 s: the recognition service did not reply to the start.");
			throw;
		}
		finally
		{
			await InvokeOnMainThreadAsync(() => speech.StopListenAsync());
			GC.KeepAlive(events);
		}
	}

	[Theory]
	[MemberData(nameof(OnlineAndOffline))]
	public async Task StaticRecognizeAsyncTranscribesAFile(bool isOffline)
	{
		SetupBuilder();

		if (isOffline)
		{
			Skip.IfNot(IsAndroid14OrNewer, "On-device file recognition needs Android 14.");
			await SkipUnlessOnDeviceRecognitionIsPossibleAsync();
		}
		else
		{
			Skip.IfNot(IsAndroid13OrNewer, "File recognition needs Android 13.");
			RequireOnlineSpeechRecognition();
		}

		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(shortWavAsset, isStreamSeekable: true);

		var result = isOffline
			? await OfflineSpeechToText.RecognizeAsync(stream, options, cancellation.Token)
			: await SpeechToText.RecognizeAsync(stream, options, cancellation.Token);

		SkipOrFailWhenTheServiceHasNoNetwork(result, isOffline: isOffline);
		AssertContainsExpectedPhrase(result, shortWavAsset, isStreamSeekable: true, isOffline);
	}

	[Theory]
	[MemberData(nameof(OnlineAndOffline))]
	public Task RecognizeAsyncThrowsArgumentNullExceptionAtTheCall(bool isOffline)
	{
		SetupBuilder();
		ISpeechToText speech = isOffline ? OfflineSpeechToText.Default : SpeechToText.Default;
		using var stream = new MemoryStream();

		Assert.Throws<ArgumentNullException>(() => { _ = speech.RecognizeAsync(null!, options); });
		Assert.Throws<ArgumentNullException>(() => { _ = speech.RecognizeAsync(stream, null!); });

		return Task.CompletedTask;
	}

	[Theory]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public async Task RecognizeAsyncIgnoresTheCurrentCulture(string cultureName)
	{
		SetupBuilder();
		Skip.IfNot(IsAndroid13OrNewer, "File recognition needs Android 13.");
		RequireOnlineSpeechRecognition();
		var originalCulture = CultureInfo.CurrentCulture;
		var originalUiCulture = CultureInfo.CurrentUICulture;
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(shortWavAsset, isStreamSeekable: true);
		try
		{
			CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(cultureName);

			var result = await SpeechToText.Default.RecognizeAsync(stream, options, cancellation.Token);

			SkipOrFailWhenTheServiceHasNoNetwork(result, isOffline: false);
			AssertContainsExpectedPhrase(result, shortWavAsset, isStreamSeekable: true, isOffline: false);
		}
		finally
		{
			CultureInfo.CurrentCulture = originalCulture;
			CultureInfo.CurrentUICulture = originalUiCulture;
		}
	}

	static ISpeechToText CreateImplementation(bool isOffline) => isOffline ? new OfflineSpeechToTextImplementation() : new SpeechToTextImplementation();

	static async Task SkipUnlessRecognitionIsPossibleAsync(bool isOffline)
	{
		if (isOffline)
		{
			Skip.IfNot(IsAndroid14OrNewer, "On-device file recognition needs Android 14.");
			await SkipUnlessOnDeviceRecognitionIsPossibleAsync();
		}
		else
		{
			Skip.IfNot(IsAndroid13OrNewer, "File recognition needs Android 13.");
			RequireOnlineSpeechRecognition();
		}
	}

	static string[] GetFailureMessages(SpeechEventRecorder events)
	{
		List<string> failureMessages = [];
		foreach (var result in events.Results)
		{
			if (!result.IsSuccessful)
			{
				failureMessages.Add(result.Exception.Message);
			}
		}

		return [.. failureMessages];
	}

	// The platform reports a rejected session as error 8 (RecognizerBusy) or 11 (ServerDisconnected)
	static bool IsBusyOrDisconnectedMessage(string message) =>
		message.Contains(nameof(SpeechRecognizerError.RecognizerBusy), StringComparison.Ordinal)
		|| message.Contains(nameof(SpeechRecognizerError.ServerDisconnected), StringComparison.Ordinal)
		|| message.EndsWith($"- {(int)SpeechRecognizerError.ServerDisconnected}", StringComparison.Ordinal);

	static async Task AssertFileRecognitionIsNotSupported(ISpeechToText speech)
	{
		using var stream = new MemoryStream();

		var result = await speech.RecognizeAsync(stream, options);

		Assert.False(result.IsSuccessful);
		Assert.IsType<FeatureNotSupportedException>(result.Exception);
	}

	// The online service sends the audio to Google's servers: every CI job declares OnlineSpeechRecognition missing, because device tests on CI use no network (device-tests.instructions.md rule 12)
	static void RequireOnlineSpeechRecognition()
	{
		DeviceTestCapabilities.Require(DeviceTestCapabilities.OnlineSpeechRecognition, IsRecognitionAvailable, "Needs a speech recognition service on the device.");
		AndroidRuntimePermissions.EnsureGranted(Android.Manifest.Permission.RecordAudio);
	}

	// Going through GetOnDeviceLanguagesAsync also skips on CI images that declare the on-device service missing, which would otherwise make every call wait 30 s
	static async Task SkipUnlessOnDeviceRecognitionIsPossibleAsync()
	{
		Skip.IfNot(SpeechRecognizer.IsOnDeviceRecognitionAvailable(Android.App.Application.Context), "Needs an on-device recognition service.");
		AndroidRuntimePermissions.EnsureGranted(Android.Manifest.Permission.RecordAudio);
		var (installedLanguages, _) = await OfflineSpeechToTextTests.GetOnDeviceLanguagesAsync();
		Skip.IfNot(installedLanguages.Contains(onDeviceLanguage, StringComparer.OrdinalIgnoreCase), $"Needs the {onDeviceLanguage} on-device language pack: recognizing without it waits for a download that nobody confirms.");
	}

	static Task CancelOnTheFirstPartialResultAsync(ISpeechToText speech) => CancelDuringRecognitionAsync(speech, timeBeforeCancel: null);

	// A null timeBeforeCancel cancels on the first partial result
	static async Task CancelDuringRecognitionAsync(ISpeechToText speech, TimeSpan? timeBeforeCancel)
	{
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		var canceledAtSource = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
		var partialResultCount = 0;
		EventHandler<SpeechToTextRecognitionResultUpdatedEventArgs> countPartialResult = (_, _) =>
		{
			Interlocked.Increment(ref partialResultCount);
			if (timeBeforeCancel is null && canceledAtSource.TrySetResult(Stopwatch.GetTimestamp()))
			{
				// Off the callback thread, so the cancel does not run inside the recognizer's own callback
				_ = Task.Run(cancellation.Cancel);
			}
		};
		speech.RecognitionResultUpdated += countPartialResult;
		await using var stream = await OpenAssetAsync(shortWavAsset, isStreamSeekable: false);

		var recognitionTask = speech.RecognizeAsync(stream, new SpeechToTextOptions { Culture = englishUnitedStates, ShouldReportPartialResults = true }, cancellation.Token);
		if (timeBeforeCancel is TimeSpan delay)
		{
			await Task.WhenAny(recognitionTask, Task.Delay(delay));
			if (!recognitionTask.IsCompleted)
			{
				Log($"cancel after {delay.TotalSeconds:F1}s with {Volatile.Read(ref partialResultCount)} partial results");
				canceledAtSource.SetResult(Stopwatch.GetTimestamp());
				await cancellation.CancelAsync();
			}
		}
		else
		{
			await Task.WhenAny(recognitionTask, canceledAtSource.Task);
		}

		if (!canceledAtSource.Task.IsCompleted)
		{
			SkipOrFailWhenTheServiceHasNoNetwork(await recognitionTask, isOffline: speech is OfflineSpeechToTextImplementation);
		}

		Assert.True(canceledAtSource.Task.IsCompleted, "The recognition ended before the cancel, so there was nothing to cancel during recognition.");

		var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recognitionTask);
		Assert.Equal(cancellation.Token, exception.CancellationToken);
		var timeFromCancelToEnd = Stopwatch.GetElapsedTime(await canceledAtSource.Task);
		Log($"cancel during recognition: {timeFromCancelToEnd.TotalSeconds:F2}s from the cancel to the end of the call");
		Assert.True(timeFromCancelToEnd < maximumTimeFromCancelToEnd, $"The call took {timeFromCancelToEnd.TotalSeconds:F2}s to end after the cancel.");

		var partialResultCountAtReturn = Volatile.Read(ref partialResultCount);
		await WaitForQueuedRecognitionCallbacksAsync();
		Assert.Equal(partialResultCountAtReturn, Volatile.Read(ref partialResultCount));
		speech.RecognitionResultUpdated -= countPartialResult;
	}

	// SpeechRecognizer posts every RecognitionListener callback to the main looper, which runs its messages in order
	static Task WaitForQueuedRecognitionCallbacksAsync()
	{
		var queuedCallbacksRanSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		new Android.OS.Handler(Android.OS.Looper.MainLooper!).Post(() => queuedCallbacksRanSource.TrySetResult());
		return queuedCallbacksRanSource.Task.WaitAsync(queuedCallbacksTimeout);
	}

	// AudioFileDecoder copies a non-seekable stream to "<guid>.audio" in the temporary folder
	static string[] ListTemporaryAudioFiles() => [.. Directory.GetFiles(Path.GetTempPath(), "*.audio").Order(StringComparer.Ordinal)];

	static async Task<Stream> OpenAssetAsync(string assetName, bool isStreamSeekable)
	{
		var assetStream = await FileSystem.OpenAppPackageFileAsync(assetName);
		if (!isStreamSeekable)
		{
			return assetStream;
		}

		await using (assetStream)
		{
			var copy = new MemoryStream();
			await assetStream.CopyToAsync(copy);
			copy.Position = 0;
			return copy;
		}
	}

	// The Google service needs the network, and the emulators of this repository need -dns-server to have it. A network error on a validated network
	// is the service failing, so the test must fail then; a run that requires OnlineSpeechRecognition also fails an online row without a network
	static void SkipOrFailWhenTheServiceHasNoNetwork(SpeechToTextResult result, bool isOffline)
	{
		const string noNetworkReason = "The recognition service has no network on this device.";
		var hasNoNetwork = !result.IsSuccessful && result.Exception.Message.Contains("Network", StringComparison.Ordinal) && !HasValidatedInternet();
		if (isOffline)
		{
			Skip.If(hasNoNetwork, noNetworkReason);
			return;
		}

		DeviceTestCapabilities.Require(DeviceTestCapabilities.OnlineSpeechRecognition, !hasNoNetwork, noNetworkReason);
	}

	// MAUI's Connectivity reports Internet for any connected network; only Android's validation tells that DNS and the internet work
	static bool HasValidatedInternet()
	{
		var connectivityManager = Android.App.Application.Context.GetSystemService(Android.Content.Context.ConnectivityService) as Android.Net.ConnectivityManager;
		var activeNetworkCapabilities = connectivityManager?.GetNetworkCapabilities(connectivityManager.ActiveNetwork);
		return activeNetworkCapabilities?.HasCapability(Android.Net.NetCapability.Validated) is true;
	}

	static void AssertContainsExpectedPhrase(SpeechToTextResult result, string assetName, bool isStreamSeekable, bool isOffline)
	{
		Log($"asset={assetName} seekable={isStreamSeekable} offline={isOffline} successful={result.IsSuccessful} text='{(result.IsSuccessful ? result.Text : result.Exception.Message)}'");
		result.EnsureSuccess();
		Assert.Contains(expectedPhrase, result.Text, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("  ", result.Text, StringComparison.Ordinal);

		if (isOffline)
		{
			Assert.Contains(secondSentencePhrase, result.Text, StringComparison.OrdinalIgnoreCase);
		}
	}

	static void Log(string message) => Android.Util.Log.Info(logTag, message);

	sealed class NonSeekableStream(byte[] content) : MemoryStream(content)
	{
		public override bool CanSeek => false;
	}

	// Reads nothing until the test releases it, so a call stays inside its copy of the stream
	internal sealed class GatedStream(Stream inner) : Stream
	{
		readonly TaskCompletionSource readStartedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
		readonly TaskCompletionSource releaseSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task ReadStartedTask => readStartedSource.Task;

		public void Release() => releaseSource.TrySetResult();

		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => false;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			readStartedSource.TrySetResult();
			await releaseSource.Task.WaitAsync(cancellationToken);
			return await inner.ReadAsync(buffer, cancellationToken);
		}

		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public override void Flush()
		{
		}

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				inner.Dispose();
			}

			base.Dispose(disposing);
		}
	}
}