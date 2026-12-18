using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using AVFoundation;
using CommunityToolkit.Maui.Media;
using Foundation;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Storage;
using Speech;

namespace CommunityToolkit.Maui.DeviceTests;

// The Speech framework decodes the file; tests that need a recognition skip when the app is not authorized (headless Mac Catalyst) or the platform cannot recognize.
// Every CI job declares OnlineSpeechRecognition missing, so CI never sends the audio to Apple's servers.
// Run only these: pwsh eng/devices/ios.ps1 -Target buildAndTest -Project Maui -TestFilter 'Category=SpeechToTextFromStream'
[Category(TestCategory.SpeechToTextFromStream)]
[Collection(TestCollections.DisableParallelization)]
public sealed class SpeechToTextFromStreamTests
{
	const string expectedPhrase = "public domain";
	const string logTag = "SpeechToTextFromStream";
	const string notAuthorizedReason = "speech recognition not authorized";

	static readonly TimeSpan recognitionTimeout = TimeSpan.FromMinutes(2);
	static readonly TimeSpan queuedCallbacksTimeout = TimeSpan.FromSeconds(10);
	static readonly CultureInfo englishUnitedStates = new("en-US");
	static readonly SpeechToTextOptions options = new() { Culture = englishUnitedStates };

	public static TheoryData<bool> OnlineAndOffline => [false, true];

	[Theory]
	[InlineData("speech/short-speech-16k-mono.wav", false)]
	[InlineData("speech/short-speech-16k-mono.wav", true)]
	[InlineData("speech/short-speech-aac.m4a", false)]
	[InlineData("speech/short-speech.mp3", false)]
	public async Task RecognizeAsyncTranscribesAFile(string assetName, bool isStreamSeekable)
	{
		RequireOnlineSpeechRecognition();
		RequireAuthorization();
		await using var speech = new SpeechToTextImplementation();
		var temporaryFilesBefore = ListTemporaryFiles();
		using var cancellation = new CancellationTokenSource(recognitionTimeout);

		var result = await RecognizeWithOneRetryOnASimulatorAsync(
			async () =>
			{
				var openedStream = await OpenAssetAsync(assetName, isStreamSeekable);
				Assert.Equal(isStreamSeekable, openedStream.CanSeek);
				return openedStream;
			},
			async stream =>
			{
				var recognitionResult = await speech.RecognizeAsync(stream, options, cancellation.Token);
				Assert.True(stream.CanRead, "The caller's stream must stay open.");
				return recognitionResult;
			});

		SkipOrFailWhenThePlatformCannotRecognize(result, isOffline: false);
		AssertContainsExpectedPhrase(result, assetName, isStreamSeekable, isOffline: false);
		Assert.Equal(temporaryFilesBefore, ListTemporaryFiles());
	}

	[Theory]
	[InlineData("speech/short-speech-16k-mono.wav")]
	[InlineData("speech/short-speech-aac.m4a")]
	public async Task OfflineRecognizeAsyncTranscribesAFileOrReportsThatTheDeviceCannotRecognizeOnDevice(string assetName)
	{
		await using var speech = new OfflineSpeechToTextImplementation();
		SkipWhenRecognizerIsUnavailable();
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(assetName, isStreamSeekable: false);

		if (!SupportsOnDeviceRecognition())
		{
			// An assertion, not a skip: offline recognition must refuse instead of sending the audio to a server
			Log($"on-device recognition for {englishUnitedStates.Name} is not supported here, asserting a failed result with FeatureNotSupportedException");
			var unsupportedResult = await speech.RecognizeAsync(stream, options, cancellation.Token);
			Assert.False(unsupportedResult.IsSuccessful);
			Assert.IsType<FeatureNotSupportedException>(unsupportedResult.Exception);
			return;
		}

		RequireAuthorization();

		var result = await speech.RecognizeAsync(stream, options, cancellation.Token);

		SkipOrFailWhenThePlatformCannotRecognize(result, isOffline: true);
		AssertContainsExpectedPhrase(result, assetName, isStreamSeekable: false, isOffline: true);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RecognizeAsyncReportsPartialResultsOnlyWhenAskedFor(bool shouldReportPartialResults)
	{
		RequireOnlineSpeechRecognition();
		RequireAuthorization();
		await using var speech = CreateSpeech(isOffline: false);
		var partialResults = new List<string>();
		speech.RecognitionResultUpdated += (_, args) =>
		{
			lock (partialResults)
			{
				partialResults.Add(args.RecognitionResult);
			}
		};
		using var cancellation = new CancellationTokenSource(recognitionTimeout);

		var result = await RecognizeWithOneRetryOnASimulatorAsync(
			async () =>
			{
				lock (partialResults)
				{
					partialResults.Clear();
				}

				return await OpenAssetAsync("speech/short-speech-16k-mono.wav", isStreamSeekable: true);
			},
			stream => speech.RecognizeAsync(stream, new SpeechToTextOptions { Culture = englishUnitedStates, ShouldReportPartialResults = shouldReportPartialResults }, cancellation.Token));

		SkipOrFailWhenThePlatformCannotRecognize(result, isOffline: false);
		result.EnsureSuccess();
		string[] partialResultsAtReturn;
		lock (partialResults)
		{
			partialResultsAtReturn = [.. partialResults];
		}

		await WaitForQueuedRecognitionCallbacksAsync();
		lock (partialResults)
		{
			Assert.Equal(partialResultsAtReturn.Length, partialResults.Count);
		}

		Log($"partialResults={partialResultsAtReturn.Length} requested={shouldReportPartialResults}");
		Assert.Equal(shouldReportPartialResults, partialResultsAtReturn.Length > 0);
	}

	[Fact]
	public async Task RecognizeAsyncFailsWithFeatureNotSupportedExceptionForAudioLongerThanAMinute()
	{
		await using var speech = new SpeechToTextImplementation();
		SkipWhenRecognizerIsUnavailable();
		var temporaryFilesBefore = ListTemporaryFiles();
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync("speech/long-speech-aac.m4a", isStreamSeekable: false);
		var stopwatch = Stopwatch.StartNew();

		var result = await speech.RecognizeAsync(stream, options, cancellation.Token);

		SkipWhenTheRecognizerBecameUnavailable(result);
		Assert.False(result.IsSuccessful);
		Assert.IsType<FeatureNotSupportedException>(result.Exception);

		// A fast refusal proves that no request reached Apple's servers
		Log($"long audio refused after {stopwatch.Elapsed.TotalSeconds:F1}s");
		Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"The refusal took {stopwatch.Elapsed.TotalSeconds:F1}s.");
		Assert.Equal(temporaryFilesBefore, ListTemporaryFiles());
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task OfflineRecognizeAsyncTranscribesAFileLongerThanAMinuteOrReportsThatTheDeviceCannotRecognizeOnDevice(bool shouldReportPartialResults)
	{
		await using var speech = new OfflineSpeechToTextImplementation();
		var recognitionOptions = new SpeechToTextOptions { Culture = englishUnitedStates, ShouldReportPartialResults = shouldReportPartialResults };
		var partialResults = new List<string>();
		speech.RecognitionResultUpdated += (_, args) =>
		{
			lock (partialResults)
			{
				partialResults.Add(args.RecognitionResult);
			}
		};
		using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(4));
		await using var stream = await OpenAssetAsync("speech/long-speech-aac.m4a", isStreamSeekable: false);

		if (!SupportsOnDeviceRecognition())
		{
			// An assertion, not a skip: offline recognition must refuse instead of sending the audio to a server
			Log($"on-device recognition for {englishUnitedStates.Name} is not supported here, asserting a failed result with FeatureNotSupportedException");
			var unsupportedResult = await speech.RecognizeAsync(stream, recognitionOptions, cancellation.Token);
			Assert.False(unsupportedResult.IsSuccessful);
			Assert.IsType<FeatureNotSupportedException>(unsupportedResult.Exception);
			return;
		}

		RequireAuthorization();
		SkipWhenRecognizerIsUnavailable();
		var stopwatch = Stopwatch.StartNew();

		var result = await speech.RecognizeAsync(stream, recognitionOptions, cancellation.Token);

		SkipOrFailWhenThePlatformCannotRecognize(result, isOffline: true);
		string[] partialResultsAtReturn;
		lock (partialResults)
		{
			partialResultsAtReturn = [.. partialResults];
		}

		Log($"offline long audio (about 80 s) partialResults={shouldReportPartialResults} partialEvents={partialResultsAtReturn.Length} lastPartialResult='{(partialResultsAtReturn.Length > 0 ? partialResultsAtReturn[^1] : string.Empty)}' elapsed={stopwatch.Elapsed.TotalSeconds:F1}s successful={result.IsSuccessful} text='{(result.IsSuccessful ? result.Text : result.Exception.Message)}'");
		result.EnsureSuccess();

		await WaitForQueuedRecognitionCallbacksAsync();
		lock (partialResults)
		{
			Assert.Equal(partialResultsAtReturn.Length, partialResults.Count);
		}

		if (shouldReportPartialResults)
		{
			Assert.NotEmpty(partialResultsAtReturn);

			// The last utterance starts at 75 s, so the first sentence in the last partial result proves that partial results carry the whole transcript so far
			Assert.Contains("public domain", partialResultsAtReturn[^1], StringComparison.OrdinalIgnoreCase);
		}
		else
		{
			Assert.Empty(partialResultsAtReturn);
		}

		Assert.Contains("public domain", result.Text, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("end of chapter", result.Text, StringComparison.OrdinalIgnoreCase);

		// Each phrase occurs once in the audio, so a second occurrence means that an utterance was added twice
		Assert.Equal(1, CountOccurrences(result.Text, "public domain"));
		Assert.Equal(1, CountOccurrences(result.Text, "end of chapter"));
		Assert.DoesNotContain("  ", result.Text, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RecognizeAsyncStopsPromptlyAndRemovesItsTemporaryFileWhenCanceledDuringRecognition()
	{
		RequireOnlineSpeechRecognition();
		RequireAuthorization();
		await using var speech = new SpeechToTextImplementation();
		var temporaryFilesBefore = ListTemporaryFiles();
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		var cancelTimestampSource = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
		var partialResultCountAfterCancel = 0;
		EventHandler<SpeechToTextRecognitionResultUpdatedEventArgs> cancelOnTheFirstPartialResult = (_, _) =>
		{
			if (cancellation.IsCancellationRequested)
			{
				Interlocked.Increment(ref partialResultCountAfterCancel);
			}

			if (cancelTimestampSource.TrySetResult(Stopwatch.GetTimestamp()))
			{
				// A separate main-queue operation, like a Cancel button, not inside the framework's own callback
				NSOperationQueue.MainQueue.AddOperation(cancellation.Cancel);
			}
		};
		speech.RecognitionResultUpdated += cancelOnTheFirstPartialResult;

		var recognitionTask = RecognizeWithOneRetryOnASimulatorAsync(
			() => OpenAssetAsync("speech/short-speech-16k-mono.wav", isStreamSeekable: true),
			stream => speech.RecognizeAsync(stream, new SpeechToTextOptions { Culture = englishUnitedStates, ShouldReportPartialResults = true }, cancellation.Token));
		await Task.WhenAny(recognitionTask, cancelTimestampSource.Task);
		if (!cancelTimestampSource.Task.IsCompleted)
		{
			SkipOrFailWhenThePlatformCannotRecognize(await recognitionTask, isOffline: false);
		}

		Skip.IfNot(cancelTimestampSource.Task.IsCompleted, "No partial result arrived before the recognition ended, so there was nothing to cancel during recognition.");

		var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recognitionTask);
		Assert.Equal(cancellation.Token, exception.CancellationToken);
		var secondsFromCancelToCompletion = Stopwatch.GetElapsedTime(await cancelTimestampSource.Task).TotalSeconds;
		Log($"cancel during recognition: {secondsFromCancelToCompletion:F2}s from the cancel to the end of the call");
		Assert.True(secondsFromCancelToCompletion < 4, $"The call took {secondsFromCancelToCompletion:F2}s to end after the cancel.");
		Assert.Equal(temporaryFilesBefore, ListTemporaryFiles());
		await WaitForQueuedRecognitionCallbacksAsync();
		Assert.Equal(0, Volatile.Read(ref partialResultCountAfterCancel));
		GC.KeepAlive(cancelOnTheFirstPartialResult);
	}

	[Fact]
	public async Task RecognizeAsyncFailsWithoutAskingWhenSpeechRecognitionIsNotAuthorized()
	{
		var status = SFSpeechRecognizer.AuthorizationStatus;
		Skip.If(status is SFSpeechRecognizerAuthorizationStatus.Authorized, "Speech recognition is authorized here, so the unauthorized path cannot be reached.");
		await using var speech = new SpeechToTextImplementation();
		SkipWhenRecognizerIsUnavailable();
		await using var stream = await OpenAssetAsync("speech/short-speech-16k-mono.wav", isStreamSeekable: true);

		var result = await speech.RecognizeAsync(stream, options);

		Assert.Equal(status, SFSpeechRecognizer.AuthorizationStatus);
		Assert.False(result.IsSuccessful);
		Assert.IsType<PermissionException>(result.Exception);
	}

	[Theory]
	[MemberData(nameof(OnlineAndOffline))]
	public async Task RecognizeAsyncThrowsArgumentNullExceptionAtTheCall(bool isOffline)
	{
		await using var speech = CreateSpeech(isOffline);
		using var stream = new MemoryStream();

		Assert.Throws<ArgumentNullException>(() => { _ = speech.RecognizeAsync(null!, options); });
		Assert.Throws<ArgumentNullException>(() => { _ = speech.RecognizeAsync(stream, null!); });
	}

	[Theory]
	[MemberData(nameof(OnlineAndOffline))]
	public async Task RecognizeAsyncFaultsWithOperationCanceledExceptionForACanceledToken(bool isOffline)
	{
		await using var speech = CreateSpeech(isOffline);
		using var stream = new MemoryStream();
		using var cancellation = new CancellationTokenSource();
		await cancellation.CancelAsync();

		var recognitionTask = speech.RecognizeAsync(stream, options, cancellation.Token);

		var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recognitionTask);
		Assert.Equal(cancellation.Token, exception.CancellationToken);
	}

	[Theory]
	[MemberData(nameof(OnlineAndOffline))]
	public async Task RecognizeAsyncFailsWithNotSupportedExceptionForACultureThatTheFrameworkDoesNotSupport(bool isOffline)
	{
		var unsupportedCulture = new CultureInfo("fo-FO");
		Skip.If(SFSpeechRecognizer.SupportedLocales.ToArray().Any(locale => string.Equals(locale.LanguageCode, "fo", StringComparison.OrdinalIgnoreCase)), "The framework supports Faroese here, so it is not an unsupported culture.");
		await using var speech = CreateSpeech(isOffline);
		using var stream = new MemoryStream();

		var result = await speech.RecognizeAsync(stream, new SpeechToTextOptions { Culture = unsupportedCulture });

		Assert.False(result.IsSuccessful);
		Assert.IsType<NotSupportedException>(result.Exception);
	}

	[Theory]
	[MemberData(nameof(OnlineAndOffline))]
	public async Task RecognizeAsyncFailsWithNotSupportedExceptionForAudioThatCannotBeDecoded(bool isOffline)
	{
		await using var speech = CreateSpeech(isOffline);
		SkipWhenRecognizerIsUnavailable();
		if (isOffline)
		{
			Skip.IfNot(SupportsOnDeviceRecognition(), $"On-device recognition for {englishUnitedStates.Name} is not supported here, so the call fails before the audio is checked.");
		}

		var temporaryFilesBefore = ListTemporaryFiles();
		using var stream = new MemoryStream(Encoding.UTF8.GetBytes("This is text, not audio."));

		var result = await speech.RecognizeAsync(stream, options);

		SkipWhenTheRecognizerBecameUnavailable(result);
		Assert.False(result.IsSuccessful);
		Assert.IsType<NotSupportedException>(result.Exception);

		Assert.Equal(temporaryFilesBefore, ListTemporaryFiles());
	}

	[Theory]
	[MemberData(nameof(OnlineAndOffline))]
	public async Task RecognizeAsyncFaultsWithInvalidOperationExceptionWhileTheInstanceIsListening(bool isOffline)
	{
		await using var speech = CreateSpeech(isOffline);
		using var stream = new MemoryStream();
		using var listeningRecognizer = new SFSpeechRecognizer(NSLocale.FromLocaleIdentifier(englishUnitedStates.Name));

		// Starting a real listening session needs the microphone, so the instance is put into the state that StartListenAsync leaves it in
		SpeechInternals.SetField(speech, "speechRecognizer", listeningRecognizer);
		try
		{
			await Assert.ThrowsAsync<InvalidOperationException>(() => speech.RecognizeAsync(stream, options));
		}
		finally
		{
			SpeechInternals.SetField(speech, "speechRecognizer", null);
		}
	}

	[Theory]
	[MemberData(nameof(OnlineAndOffline))]
	public async Task RecognizeAsyncFaultsWithInvalidOperationExceptionWhileAnotherStreamIsRecognized(bool isOffline)
	{
		await using var speech = CreateSpeech(isOffline);
		SkipWhenRecognizerIsUnavailable();
		if (isOffline)
		{
			Skip.IfNot(SupportsOnDeviceRecognition(), $"On-device recognition for {englishUnitedStates.Name} is not supported here, so the first call fails before it waits for the stream.");
		}

		await using var blockedStream = new BlockedStream();
		using var firstCallCancellation = new CancellationTokenSource(recognitionTimeout);
		using var secondStream = new MemoryStream();
		var firstCallTask = speech.RecognizeAsync(blockedStream, options, firstCallCancellation.Token);
		await Task.WhenAny(blockedStream.ReadStartedTask, firstCallTask).WaitAsync(TimeSpan.FromSeconds(30));
		if (!blockedStream.ReadStartedTask.IsCompleted)
		{
			var firstCallResult = await firstCallTask;
			SkipWhenTheRecognizerBecameUnavailable(firstCallResult);
			Assert.Fail($"The first call ended before it read the stream: {(firstCallResult.IsSuccessful ? "success" : firstCallResult.Exception.GetType().Name)}.");
		}

		await Assert.ThrowsAsync<InvalidOperationException>(() => speech.RecognizeAsync(secondStream, options));

		await firstCallCancellation.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => firstCallTask);
		using var undecodableStream = new MemoryStream(Encoding.UTF8.GetBytes("This is text, not audio."));
		var undecodableResult = await speech.RecognizeAsync(undecodableStream, options);
		SkipWhenTheRecognizerBecameUnavailable(undecodableResult);
		Assert.False(undecodableResult.IsSuccessful);
		Assert.IsType<NotSupportedException>(undecodableResult.Exception);
	}

	[Theory]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public async Task RecognizeAsyncIgnoresTheCurrentCulture(string cultureName)
	{
		RequireOnlineSpeechRecognition();
		RequireAuthorization();
		await using var speech = new SpeechToTextImplementation();
		var originalCulture = CultureInfo.CurrentCulture;
		var originalUiCulture = CultureInfo.CurrentUICulture;
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		try
		{
			CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(cultureName);

			var result = await RecognizeWithOneRetryOnASimulatorAsync(
				() => OpenAssetAsync("speech/short-speech-16k-mono.wav", isStreamSeekable: true),
				stream => speech.RecognizeAsync(stream, options, cancellation.Token));

			SkipOrFailWhenThePlatformCannotRecognize(result, isOffline: false);
			AssertContainsExpectedPhrase(result, "speech/short-speech-16k-mono.wav", isStreamSeekable: true, isOffline: false);
		}
		finally
		{
			CultureInfo.CurrentCulture = originalCulture;
			CultureInfo.CurrentUICulture = originalUiCulture;
		}
	}

	[Theory]
	[MemberData(nameof(OnlineAndOffline))]
	public async Task StartListenAsyncFaultsWithInvalidOperationExceptionWhileAStreamIsRecognized(bool isOffline)
	{
		await using var speech = CreateSpeech(isOffline);
		SkipWhenRecognizerIsUnavailable();
		if (isOffline)
		{
			Skip.IfNot(SupportsOnDeviceRecognition(), $"On-device recognition for {englishUnitedStates.Name} is not supported here, so the recognition fails before it waits for the stream.");
		}

		await using var blockedStream = new BlockedStream();
		using var recognitionCancellation = new CancellationTokenSource(recognitionTimeout);
		var recognitionTask = speech.RecognizeAsync(blockedStream, options, recognitionCancellation.Token);
		await Task.WhenAny(blockedStream.ReadStartedTask, recognitionTask).WaitAsync(TimeSpan.FromSeconds(30));
		if (!blockedStream.ReadStartedTask.IsCompleted)
		{
			var recognitionResult = await recognitionTask;
			SkipWhenTheRecognizerBecameUnavailable(recognitionResult);
			Assert.Fail($"The recognition ended before it read the stream: {(recognitionResult.IsSuccessful ? "success" : recognitionResult.Exception.GetType().Name)}.");
		}

		await Assert.ThrowsAsync<InvalidOperationException>(() => speech.StartListenAsync(options));

		await recognitionCancellation.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recognitionTask);
	}

	[Theory]
	[InlineData("en")]
	[InlineData("en-DE")]
	public async Task RecognizeAsyncTranscribesAFileForACultureThatAppleMapsToASupportedLocale(string cultureName)
	{
		RequireOnlineSpeechRecognition();
		RequireAuthorization();
		await using var speech = new SpeechToTextImplementation();
		using var cancellation = new CancellationTokenSource(recognitionTimeout);

		var result = await RecognizeWithOneRetryOnASimulatorAsync(
			() => OpenAssetAsync("speech/short-speech-16k-mono.wav", isStreamSeekable: true),
			stream => speech.RecognizeAsync(stream, new SpeechToTextOptions { Culture = new CultureInfo(cultureName) }, cancellation.Token));

		SkipOrFailWhenThePlatformCannotRecognize(result, isOffline: false);
		AssertContainsExpectedPhrase(result, "speech/short-speech-16k-mono.wav", isStreamSeekable: true, isOffline: false);
	}

	[Fact]
	public async Task RecognizeAsyncReadsASeekableStreamFromItsBeginningAndLeavesItOpen()
	{
		RequireOnlineSpeechRecognition();
		RequireAuthorization();
		await using var speech = new SpeechToTextImplementation();
		using var cancellation = new CancellationTokenSource(recognitionTimeout);

		var result = await RecognizeWithOneRetryOnASimulatorAsync(
			async () =>
			{
				var openedStream = await OpenAssetAsync("speech/short-speech-16k-mono.wav", isStreamSeekable: true);
				openedStream.Position = openedStream.Length / 2;
				return openedStream;
			},
			async stream =>
			{
				var recognitionResult = await speech.RecognizeAsync(stream, options, cancellation.Token);
				Assert.True(stream.CanRead, "The caller's stream must stay open.");
				return recognitionResult;
			});

		SkipOrFailWhenThePlatformCannotRecognize(result, isOffline: false);
		AssertContainsExpectedPhrase(result, "speech/short-speech-16k-mono.wav", isStreamSeekable: true, isOffline: false);
	}

	[Theory]
	[MemberData(nameof(OnlineAndOffline))]
	public async Task StaticRecognizeAsyncTranscribesAFile(bool isOffline)
	{
		if (isOffline)
		{
			SkipWhenRecognizerIsUnavailable();
		}
		else
		{
			RequireOnlineSpeechRecognition();
		}

		using var cancellation = new CancellationTokenSource(recognitionTimeout);

		if (isOffline && !SupportsOnDeviceRecognition())
		{
			await using var unsupportedStream = await OpenAssetAsync("speech/short-speech-16k-mono.wav", isStreamSeekable: false);
			// An assertion, not a skip: offline recognition must refuse instead of sending the audio to a server
			Log($"on-device recognition for {englishUnitedStates.Name} is not supported here, asserting a failed result with FeatureNotSupportedException");
			var unsupportedResult = await OfflineSpeechToText.RecognizeAsync(unsupportedStream, options, cancellation.Token);
			Assert.False(unsupportedResult.IsSuccessful);
			Assert.IsType<FeatureNotSupportedException>(unsupportedResult.Exception);
			return;
		}

		RequireAuthorization();

		SpeechToTextResult result;
		if (isOffline)
		{
			await using var offlineStream = await OpenAssetAsync("speech/short-speech-16k-mono.wav", isStreamSeekable: false);
			result = await OfflineSpeechToText.RecognizeAsync(offlineStream, options, cancellation.Token);
		}
		else
		{
			result = await RecognizeWithOneRetryOnASimulatorAsync(
				() => OpenAssetAsync("speech/short-speech-16k-mono.wav", isStreamSeekable: false),
				stream => SpeechToText.RecognizeAsync(stream, options, cancellation.Token));
		}

		SkipOrFailWhenThePlatformCannotRecognize(result, isOffline: isOffline);
		AssertContainsExpectedPhrase(result, "speech/short-speech-16k-mono.wav", isStreamSeekable: false, isOffline);
	}

	// SFSpeechRecognizer runs its result handlers on its queue, the main operation queue by default, which runs its operations in order
	static Task WaitForQueuedRecognitionCallbacksAsync()
	{
		var queuedCallbacksRanSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		NSOperationQueue.MainQueue.AddOperation(() => queuedCallbacksRanSource.TrySetResult());
		return queuedCallbacksRanSource.Task.WaitAsync(queuedCallbacksTimeout);
	}

	static ISpeechToText CreateSpeech(bool isOffline) => isOffline ? new OfflineSpeechToTextImplementation() : new SpeechToTextImplementation();

	static void RequireAuthorization()
	{
		var status = SFSpeechRecognizer.AuthorizationStatus;
		DeviceTestCapabilities.Require(DeviceTestCapabilities.SpeechRecognitionPermission, status is SFSpeechRecognizerAuthorizationStatus.Authorized,
			$"{notAuthorizedReason} (status is {status}); the test never asks, because nobody can respond to a prompt in a headless run.");
	}

	// The online rows send the speech fixtures to Apple's servers: every CI job declares OnlineSpeechRecognition missing, because device tests on CI use no network (device-tests.instructions.md rule 12)
	static void RequireOnlineSpeechRecognition()
	{
		DeviceTestCapabilities.SkipIfDeclaredMissing(DeviceTestCapabilities.OnlineSpeechRecognition);
		using var recognizer = new SFSpeechRecognizer(NSLocale.FromLocaleIdentifier(englishUnitedStates.Name));
		DeviceTestCapabilities.Require(DeviceTestCapabilities.OnlineSpeechRecognition, recognizer.Available, $"The {englishUnitedStates.Name} speech recognizer is unavailable on this device (SFSpeechRecognizer.Available is false).");
	}

	static void SkipWhenRecognizerIsUnavailable()
	{
		using var recognizer = new SFSpeechRecognizer(NSLocale.FromLocaleIdentifier(englishUnitedStates.Name));
		Skip.IfNot(recognizer.Available, $"The {englishUnitedStates.Name} speech recognizer is unavailable on this device (SFSpeechRecognizer.Available is false).");
	}

	// The recognizer can become unavailable between the test's check and the implementation's own check, as on the iOS 26.5 CI simulator
	static void SkipWhenTheRecognizerBecameUnavailable(SpeechToTextResult result) =>
		Skip.If(!result.IsSuccessful && result.Exception?.GetType() == typeof(InvalidOperationException),
			$"The {englishUnitedStates.Name} speech recognizer became unavailable after the test checked it ({result.Exception?.Message}).");

	static bool SupportsOnDeviceRecognition()
	{
		using var recognizer = new SFSpeechRecognizer(NSLocale.FromLocaleIdentifier(englishUnitedStates.Name));
		return recognizer.SupportsOnDeviceRecognition;
	}

	// On a Mac Catalyst app without the App Sandbox the cache folder is the user's shared ~/Library/Caches, where system daemons write during a test, so only the toolkit's files are compared
	static string[] ListTemporaryFiles() =>
		[.. Directory.GetFiles(FileSystem.CacheDirectory)
			.Where(static path => Path.GetFileName(path).StartsWith(AudioTemporaryFile.FileNamePrefix, StringComparison.Ordinal))
			.Order(StringComparer.Ordinal)];

	// A fresh simulator's assistantd blocks its queue for about a minute after its first dictation request, and a request in that window fails with kAFAssistantErrorDomain 1; a real device never retries
	static async Task<SpeechToTextResult> RecognizeWithOneRetryOnASimulatorAsync(Func<Task<Stream>> openStreamAsync, Func<Stream, Task<SpeechToTextResult>> recognizeAsync, [CallerMemberName] string testName = "")
	{
		SpeechToTextResult result;
		await using (var stream = await openStreamAsync())
		{
			result = await recognizeAsync(stream);
		}

		if (!IsBlockedAssistantFailureOnASimulator(result))
		{
			return result;
		}

		Log($"{testName}: retrying once after kAFAssistantErrorDomain 1 on the simulator");
		await using var retryStream = await openStreamAsync();
		return await recognizeAsync(retryStream);
	}

	static bool IsBlockedAssistantFailureOnASimulator(SpeechToTextResult result) =>
		DeviceInfo.Current.DeviceType is DeviceType.Virtual
		&& !result.IsSuccessful
		&& result.Exception is NSErrorException exception
		&& string.Equals(exception.Error.Domain, "kAFAssistantErrorDomain", StringComparison.Ordinal)
		&& exception.Error.Code == 1;

	static async Task<Stream> OpenAssetAsync(string assetName, bool isStreamSeekable)
	{
		var assetStream = await FileSystem.OpenAppPackageFileAsync(assetName);
		if (!isStreamSeekable)
		{
			return new NonSeekableStream(assetStream);
		}

		await using (assetStream)
		{
			var copy = new MemoryStream();
			await assetStream.CopyToAsync(copy);
			copy.Position = 0;
			return copy;
		}
	}

	// Errors of the platform that mean that this device cannot recognize right now, not that the toolkit is wrong. Any other error fails the test;
	// a run that requires OnlineSpeechRecognition also fails an online row without a network
	static void SkipOrFailWhenThePlatformCannotRecognize(SpeechToTextResult result, bool isOffline)
	{
		if (result.IsSuccessful || result.Exception is not NSErrorException { Error: var error })
		{
			return;
		}

		Log($"platform error domain={error.Domain} code={error.Code} description='{error.LocalizedDescription}'");

		var isNotConnected = string.Equals(error.Domain, "NSURLErrorDomain", StringComparison.Ordinal) && error.Code == -1009;
		var isSimulatorModelAssetMissing = DeviceInfo.Current.DeviceType is DeviceType.Virtual && string.Equals(error.Domain, "kLSRErrorDomain", StringComparison.Ordinal) && error.Code == 300;
		var notConnectedReason = $"The recognition service has no network on this device (NSURLErrorDomain {error.Code}).";
		if (isOffline)
		{
			Skip.If(isNotConnected, notConnectedReason);
		}
		else
		{
			DeviceTestCapabilities.Require(DeviceTestCapabilities.OnlineSpeechRecognition, !isNotConnected, notConnectedReason);
		}

		Skip.If(isSimulatorModelAssetMissing, "The simulator could not load its on-device speech model asset (kLSRErrorDomain 300), which the framework uses for online requests too once the simulator reports on-device support; a real device must not fail on it.");
	}

	static void AssertContainsExpectedPhrase(SpeechToTextResult result, string assetName, bool isStreamSeekable, bool isOffline)
	{
		Log($"asset={assetName} seekable={isStreamSeekable} offline={isOffline} speech={SFSpeechRecognizer.AuthorizationStatus} microphone={AVCaptureDevice.GetAuthorizationStatus(AVAuthorizationMediaType.Audio)} successful={result.IsSuccessful} text='{(result.IsSuccessful ? result.Text : result.Exception.Message)}'");
		result.EnsureSuccess();
		Assert.Contains(expectedPhrase, result.Text, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("  ", result.Text, StringComparison.Ordinal);
	}

	static void Log(string message) => Console.WriteLine($"{logTag}: {message}");

	// A stream that cannot seek and whose first read waits for the test to cancel it, so a call stays inside its stream copy
	sealed class BlockedStream : Stream
	{
		readonly TaskCompletionSource readStartedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task ReadStartedTask => readStartedSource.Task;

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
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
			return 0;
		}

		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public override void Flush()
		{
		}

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}

	// OpenAppPackageFileAsync returns a FileStream on iOS and Mac Catalyst, so the non-seekable case needs a wrapper
	sealed class NonSeekableStream(Stream inner) : Stream
	{
		public override bool CanRead => inner.CanRead;
		public override bool CanSeek => false;
		public override bool CanWrite => false;
		public override long Length => throw new NotSupportedException();
		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override void Flush() => inner.Flush();
		public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => inner.ReadAsync(buffer, cancellationToken);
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

	static int CountOccurrences(string text, string phrase)
	{
		var count = 0;
		var index = text.IndexOf(phrase, StringComparison.OrdinalIgnoreCase);
		while (index >= 0)
		{
			count++;
			index = text.IndexOf(phrase, index + phrase.Length, StringComparison.OrdinalIgnoreCase);
		}

		return count;
	}
}