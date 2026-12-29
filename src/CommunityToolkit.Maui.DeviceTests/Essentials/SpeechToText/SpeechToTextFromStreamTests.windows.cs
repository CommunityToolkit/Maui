using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Speech.Recognition;
using System.Text;
using CommunityToolkit.Maui.Media;
using Microsoft.Maui.Storage;

namespace CommunityToolkit.Maui.DeviceTests;

// Windows recognizes a file locally with System.Speech for both classes: the toolkit transcodes it to 16 kHz mono PCM WAV with Media Foundation
// and feeds it to an installed recognizer. No microphone and no permission is involved, so these tests skip only when
// the machine lacks the desktop recognizer they need. Run only these: pwsh eng/devices/windows.ps1 -TestFilter 'Category=SpeechToTextFromStream'
[Category(TestCategory.SpeechToTextFromStream)]
[Collection(TestCollections.DisableParallelization)]
public sealed class SpeechToTextFromStreamTests : CommunityToolkitHandlerTestBase
{
	// The Windows desktop recognizer hears "in the public domain" as "Asian Republic domain", so check a word it hears in every format
	const string expectedPhrase = "recording";
	// The preamble's "public domain" is misheard too, so the first check is a phrase from the first sentence after the preamble
	const string longRecordingFirstPhrase = "labor of my hands";
	// It mishears the closing "End of chapter one, part five." as "band of Schachter", so the last sentence shows as words after the one before it
	const string longRecordingSecondToLastPhrase = "good business";
	const int minimumWordsAfterSecondToLastPhrase = 3;
	const string installedLanguage = "en-US";
	const string wavAssetName = "speech/short-speech-16k-mono.wav";
	const string m4aAssetName = "speech/short-speech-aac.m4a";
	const string mp3AssetName = "speech/short-speech.mp3";
	const string longRecordingAssetName = "speech/long-speech-aac.m4a";

	static readonly TimeSpan recognitionTimeout = TimeSpan.FromMinutes(2);
	static readonly TimeSpan longRecognitionTimeout = TimeSpan.FromMinutes(4);
	static readonly TimeSpan garbageCollectionTimeout = TimeSpan.FromSeconds(30);
	static readonly SpeechToTextOptions options = new() { Culture = new CultureInfo(installedLanguage) };

	[Theory]
	[InlineData(wavAssetName, false)]
	[InlineData(wavAssetName, true)]
	[InlineData(m4aAssetName, false)]
	[InlineData(mp3AssetName, false)]
	public async Task RecognizeAsyncTranscribesAFile(string assetName, bool isStreamSeekable)
	{
		SetupBuilder();
		Skip.IfNot(HasInstalledRecognizer(installedLanguage), $"Needs a System.Speech recognizer for {installedLanguage} (a Windows desktop recognizer; the speech language packs in Settings are not used by System.Speech).");
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(assetName, isStreamSeekable);
		Assert.Equal(isStreamSeekable, stream.CanSeek);

		var result = await SpeechToText.Default.RecognizeAsync(stream, options, cancellation.Token);

		AssertContainsExpectedPhrase(result, assetName, isStreamSeekable);
	}

	[Theory]
	[InlineData(wavAssetName)]
	[InlineData(m4aAssetName)]
	[InlineData(mp3AssetName)]
	public async Task OfflineRecognizeAsyncTranscribesAFile(string assetName)
	{
		SetupBuilder();
		Skip.IfNot(HasInstalledRecognizer(installedLanguage), $"Needs a System.Speech recognizer for {installedLanguage} (a Windows desktop recognizer; the speech language packs in Settings are not used by System.Speech).");
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(assetName, isStreamSeekable: false);

		var result = await OfflineSpeechToText.Default.RecognizeAsync(stream, options, cancellation.Token);

		AssertContainsExpectedPhrase(result, assetName, isStreamSeekable: false);
	}

	[Theory]
	[InlineData("en-GB")]
	[InlineData("en")]
	public async Task RecognizeAsyncTranscribesAFileForACultureThatSharesTheLanguageOfAnInstalledRecognizer(string cultureName)
	{
		SetupBuilder();
		Skip.IfNot(HasInstalledRecognizerForLanguage("en"), "Needs a System.Speech recognizer for an English culture (a Windows desktop recognizer; the speech language packs in Settings are not used by System.Speech).");
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(wavAssetName, isStreamSeekable: true);

		var result = await SpeechToText.Default.RecognizeAsync(stream, new SpeechToTextOptions { Culture = new CultureInfo(cultureName) }, cancellation.Token);

		AssertContainsExpectedPhrase(result, wavAssetName, isStreamSeekable: true);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RecognizeAsyncTranscribesAFileLongerThanAMinute(bool isOffline)
	{
		SetupBuilder();
		Skip.IfNot(HasInstalledRecognizer(installedLanguage), $"Needs a System.Speech recognizer for {installedLanguage} (a Windows desktop recognizer; the speech language packs in Settings are not used by System.Speech).");
		using var cancellation = new CancellationTokenSource(longRecognitionTimeout);
		await using var stream = await OpenAssetAsync(longRecordingAssetName, isStreamSeekable: false);

		var speech = GetSpeech(isOffline);
		var partialResultGate = new object();
		string? lastPartialResult = null;
		speech.RecognitionResultUpdated += StoreLastPartialResult;

		try
		{
			var result = await speech.RecognizeAsync(stream, new SpeechToTextOptions { Culture = options.Culture, ShouldReportPartialResults = true }, cancellation.Token);

			AssertContainsFirstAndLastSentenceOfLongRecording(result);
			string? lastPartialResultAtReturn;
			lock (partialResultGate)
			{
				lastPartialResultAtReturn = lastPartialResult;
			}

			// The last partial result is from the final sentence, so the first sentence in it proves that partial results carry the text so far
			Assert.NotNull(lastPartialResultAtReturn);
			Assert.Contains(longRecordingFirstPhrase, lastPartialResultAtReturn, StringComparison.OrdinalIgnoreCase);
		}
		finally
		{
			speech.RecognitionResultUpdated -= StoreLastPartialResult;
		}

		void StoreLastPartialResult(object? sender, SpeechToTextRecognitionResultUpdatedEventArgs args)
		{
			lock (partialResultGate)
			{
				lastPartialResult = args.RecognitionResult;
			}
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task StaticRecognizeAsyncTranscribesAFile(bool isOffline)
	{
		SetupBuilder();
		Skip.IfNot(HasInstalledRecognizer(installedLanguage), $"Needs a System.Speech recognizer for {installedLanguage} (a Windows desktop recognizer; the speech language packs in Settings are not used by System.Speech).");
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(wavAssetName, isStreamSeekable: true);

		var result = isOffline
			? await OfflineSpeechToText.RecognizeAsync(stream, options, cancellation.Token)
			: await SpeechToText.RecognizeAsync(stream, options, cancellation.Token);

		AssertContainsExpectedPhrase(result, wavAssetName, isStreamSeekable: true);
	}

	// A token with a timeout keeps the recognition reachable through its timer, so only a call without one shows whether the toolkit does
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RecognizeAsyncWithoutACancellationTokenCompletesWhenGarbageIsCollected(bool isOffline)
	{
		// Arrange
		SetupBuilder();
		Skip.IfNot(HasInstalledRecognizer(installedLanguage), $"Needs a System.Speech recognizer for {installedLanguage} (a Windows desktop recognizer; the speech language packs in Settings are not used by System.Speech).");
		await using var stream = await OpenAssetAsync(wavAssetName, isStreamSeekable: true);
		var resultSource = new TaskCompletionSource<SpeechToTextResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		var startTimestamp = Stopwatch.GetTimestamp();

		// Act
		StartRecognition(GetSpeech(isOffline), stream, resultSource);
		while (!resultSource.Task.IsCompleted && Stopwatch.GetElapsedTime(startTimestamp) < garbageCollectionTimeout)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
			await Task.Delay(20);
		}

		// Assert
		Assert.True(resultSource.Task.IsCompleted, $"RecognizeAsync did not complete within {garbageCollectionTimeout.TotalSeconds} s.");
		AssertContainsExpectedPhrase(await resultSource.Task, wavAssetName, isStreamSeekable: true);
	}

	[Fact]
	public async Task RecognizeAsyncReadsASeekableStreamFromItsBeginningAndLeavesItOpen()
	{
		SetupBuilder();
		Skip.IfNot(HasInstalledRecognizer(installedLanguage), $"Needs a System.Speech recognizer for {installedLanguage} (a Windows desktop recognizer; the speech language packs in Settings are not used by System.Speech).");
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(wavAssetName, isStreamSeekable: true);
		stream.Position = stream.Length / 2;

		var result = await SpeechToText.Default.RecognizeAsync(stream, options, cancellation.Token);

		AssertContainsExpectedPhrase(result, wavAssetName, isStreamSeekable: true);
		Assert.True(stream.CanRead);
	}

	[Fact]
	public async Task RecognizeAsyncReportsPartialResultsOnlyWhenAskedAndNotAfterItReturned()
	{
		const int sentencesOfTheClip = 2;
		SetupBuilder();
		Skip.IfNot(HasInstalledRecognizer(installedLanguage), $"Needs a System.Speech recognizer for {installedLanguage} (a Windows desktop recognizer; the speech language packs in Settings are not used by System.Speech).");
		var partialOptions = new SpeechToTextOptions { Culture = options.Culture, ShouldReportPartialResults = true };
		var withoutPartialOptions = new SpeechToTextOptions { Culture = options.Culture, ShouldReportPartialResults = false };
		var partialResults = new List<string>();
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(wavAssetName, isStreamSeekable: true);
		var speech = SpeechToText.Default;
		speech.RecognitionResultUpdated += OnRecognitionResultUpdated;

		try
		{
			var withPartialResults = await speech.RecognizeAsync(stream, partialOptions, cancellation.Token);
			var countWhenReturned = partialResults.Count;

			stream.Position = 0;
			var withoutPartialResults = await speech.RecognizeAsync(stream, withoutPartialOptions, cancellation.Token);

			AssertContainsExpectedPhrase(withPartialResults, wavAssetName, isStreamSeekable: true);
			AssertContainsExpectedPhrase(withoutPartialResults, wavAssetName, isStreamSeekable: true);
			// One event per finished sentence gives exactly the sentence count; hypotheses of the phrase being recognized give more
			Assert.True(countWhenReturned > sentencesOfTheClip, $"Only {countWhenReturned} partial results for a clip of {sentencesOfTheClip} sentences");
			// System.Speech raises RecognizeCompleted after every other event of a recognition, and each call disposes its engine before it returns, so there is nothing to wait for
			Assert.Equal(countWhenReturned, partialResults.Count);
		}
		finally
		{
			speech.RecognitionResultUpdated -= OnRecognitionResultUpdated;
		}

		void OnRecognitionResultUpdated(object? sender, SpeechToTextRecognitionResultUpdatedEventArgs args)
		{
			lock (partialResults)
			{
				partialResults.Add(args.RecognitionResult);
			}
		}
	}

	[Theory]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public async Task RecognizeAsyncIgnoresTheCurrentCulture(string cultureName)
	{
		SetupBuilder();
		Skip.IfNot(HasInstalledRecognizer(installedLanguage), $"Needs a System.Speech recognizer for {installedLanguage} (a Windows desktop recognizer; the speech language packs in Settings are not used by System.Speech).");
		var originalCulture = CultureInfo.CurrentCulture;
		var originalUiCulture = CultureInfo.CurrentUICulture;
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(wavAssetName, isStreamSeekable: true);

		try
		{
			CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(cultureName);

			var result = await SpeechToText.Default.RecognizeAsync(stream, options, cancellation.Token);

			AssertContainsExpectedPhrase(result, wavAssetName, isStreamSeekable: true);
		}
		finally
		{
			CultureInfo.CurrentCulture = originalCulture;
			CultureInfo.CurrentUICulture = originalUiCulture;
		}
	}

	[Theory]
	[InlineData(wavAssetName, false)]
	[InlineData(wavAssetName, true)]
	[InlineData(m4aAssetName, false)]
	[InlineData(m4aAssetName, true)]
	[InlineData(mp3AssetName, false)]
	[InlineData(mp3AssetName, true)]
	public async Task RecognizeAsyncDeletesItsTemporaryFiles(string assetName, bool isOffline)
	{
		SetupBuilder();
		Skip.IfNot(HasInstalledRecognizer(installedLanguage), $"Needs a System.Speech recognizer for {installedLanguage} (a Windows desktop recognizer; the speech language packs in Settings are not used by System.Speech).");
		var filesBefore = GetTemporaryAudioFiles();
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(assetName, isStreamSeekable: true);

		var result = await GetSpeech(isOffline).RecognizeAsync(stream, options, cancellation.Token);

		AssertContainsExpectedPhrase(result, assetName, isStreamSeekable: true);
		Assert.Empty(GetTemporaryAudioFiles().Except(filesBefore, StringComparer.OrdinalIgnoreCase));
	}

	[Fact]
	public async Task RecognizeAsyncFailsWithNotSupportedExceptionForAudioThatCannotBeDecoded()
	{
		SetupBuilder();
		Skip.IfNot(HasInstalledRecognizer(installedLanguage), $"Needs a System.Speech recognizer for {installedLanguage} (a Windows desktop recognizer; the speech language packs in Settings are not used by System.Speech).");
		var filesBefore = GetTemporaryAudioFiles();
		using var stream = new MemoryStream(Encoding.UTF8.GetBytes("This is text, not audio."));

		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		var result = await SpeechToText.Default.RecognizeAsync(stream, options, cancellation.Token);

		Assert.False(result.IsSuccessful);
		Assert.IsType<NotSupportedException>(result.Exception);

		Assert.Empty(GetTemporaryAudioFiles().Except(filesBefore, StringComparer.OrdinalIgnoreCase));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RecognizeAsyncFailsWithNotSupportedExceptionForATruncatedAudioFile(bool isOffline)
	{
		const int truncatedLength = 4096;
		SetupBuilder();
		Skip.IfNot(HasInstalledRecognizer(installedLanguage), $"Needs a System.Speech recognizer for {installedLanguage} (a Windows desktop recognizer; the speech language packs in Settings are not used by System.Speech).");
		var filesBefore = GetTemporaryAudioFiles();
		await using var completeStream = await OpenAssetAsync(m4aAssetName, isStreamSeekable: true);
		var truncatedBytes = new byte[truncatedLength];
		await completeStream.ReadExactlyAsync(truncatedBytes);
		using var truncatedStream = new MemoryStream(truncatedBytes);

		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		var result = await GetSpeech(isOffline).RecognizeAsync(truncatedStream, options, cancellation.Token);

		Assert.False(result.IsSuccessful);
		Assert.IsType<NotSupportedException>(result.Exception);

		Assert.Empty(GetTemporaryAudioFiles().Except(filesBefore, StringComparer.OrdinalIgnoreCase));
	}

	[Fact]
	public async Task RecognizeAsyncFailsWithNotSupportedExceptionForACultureWithoutAnInstalledRecognizer()
	{
		const string languageWithoutRecognizer = "sw-KE";
		SetupBuilder();
		Skip.If(HasInstalledRecognizerForLanguage("sw"), $"This machine has a recognizer for the language of {languageWithoutRecognizer}, so the culture is supported here.");
		using var stream = new MemoryStream();

		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		var result = await SpeechToText.Default.RecognizeAsync(stream, new SpeechToTextOptions { Culture = new CultureInfo(languageWithoutRecognizer) }, cancellation.Token);

		Assert.False(result.IsSuccessful);
		var exception = Assert.IsType<NotSupportedException>(result.Exception);
		Assert.Contains(languageWithoutRecognizer, exception.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RecognizeAsyncFaultsWithOperationCanceledExceptionForACanceledToken(bool isOffline)
	{
		SetupBuilder();
		using var stream = new MemoryStream();
		using var cancellation = new CancellationTokenSource();
		await cancellation.CancelAsync();

		var recognitionTask = GetSpeech(isOffline).RecognizeAsync(stream, options, cancellation.Token);

		var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recognitionTask);
		Assert.Equal(cancellation.Token, exception.CancellationToken);
	}

	[Fact]
	public async Task RecognizeAsyncEndsPromptlyWhenTheTokenIsCanceledWhileItRecognizes()
	{
		SetupBuilder();
		Skip.IfNot(HasInstalledRecognizer(installedLanguage), $"Needs a System.Speech recognizer for {installedLanguage} (a Windows desktop recognizer; the speech language packs in Settings are not used by System.Speech).");
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(wavAssetName, isStreamSeekable: true);
		var speech = SpeechToText.Default;
		var partialOptions = new SpeechToTextOptions { Culture = options.Culture, ShouldReportPartialResults = true };
		var firstPartialResultSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		void OnRecognitionResultUpdated(object? sender, SpeechToTextRecognitionResultUpdatedEventArgs args) => firstPartialResultSource.TrySetResult();

		// A partial result is raised only while the engine recognizes, so this cancels the RecognizeAsyncCancel -> RecognizeCompleted -> Dispose path
		speech.RecognitionResultUpdated += OnRecognitionResultUpdated;
		try
		{
			var recognitionTask = speech.RecognizeAsync(stream, partialOptions, cancellation.Token);
			await firstPartialResultSource.Task.WaitAsync(recognitionTimeout);
			var stopwatch = Stopwatch.StartNew();
			await cancellation.CancelAsync();

			var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recognitionTask);
			Assert.Equal(cancellation.Token, exception.CancellationToken);
			Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"Cancellation took {stopwatch.Elapsed}");
		}
		finally
		{
			speech.RecognitionResultUpdated -= OnRecognitionResultUpdated;
		}

		stream.Position = 0;
		using var nextRecognitionCancellation = new CancellationTokenSource(recognitionTimeout);
		var result = await speech.RecognizeAsync(stream, options, nextRecognitionCancellation.Token);
		AssertContainsExpectedPhrase(result, wavAssetName, isStreamSeekable: true);
	}

	[Fact]
	public async Task RecognizeAsyncEndsPromptlyWhenTheTokenIsCanceledBeforeRecognitionStarts()
	{
		SetupBuilder();
		Skip.IfNot(HasInstalledRecognizer(installedLanguage), $"Needs a System.Speech recognizer for {installedLanguage} (a Windows desktop recognizer; the speech language packs in Settings are not used by System.Speech).");
		var filesBefore = GetTemporaryAudioFiles();
		using var cancellation = new CancellationTokenSource();
		await using var stream = await OpenAssetAsync(wavAssetName, isStreamSeekable: true);
		var speech = SpeechToText.Default;
		var stopwatch = Stopwatch.StartNew();

		var recognitionTask = speech.RecognizeAsync(stream, options, cancellation.Token);
		cancellation.CancelAfter(TimeSpan.FromMilliseconds(50));

		var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recognitionTask);
		Assert.Equal(cancellation.Token, exception.CancellationToken);
		Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(30), $"Cancellation took {stopwatch.Elapsed}");
		Assert.Empty(GetTemporaryAudioFiles().Except(filesBefore, StringComparer.OrdinalIgnoreCase));

		stream.Position = 0;
		using var nextRecognitionCancellation = new CancellationTokenSource(recognitionTimeout);
		var result = await speech.RecognizeAsync(stream, options, nextRecognitionCancellation.Token);
		AssertContainsExpectedPhrase(result, wavAssetName, isStreamSeekable: true);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RecognizeAsyncFaultsWithInvalidOperationExceptionWhileAnotherStreamIsRecognized(bool isOffline)
	{
		SetupBuilder();
		Skip.IfNot(HasInstalledRecognizer(installedLanguage), $"Needs a System.Speech recognizer for {installedLanguage} (a Windows desktop recognizer; the speech language packs in Settings are not used by System.Speech).");
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var firstStream = await OpenAssetAsync(wavAssetName, isStreamSeekable: true);
		await using var secondStream = await OpenAssetAsync(wavAssetName, isStreamSeekable: true);
		var speech = GetSpeech(isOffline);
		var firstRecognitionTask = speech.RecognizeAsync(firstStream, options, cancellation.Token);

		try
		{
			await Assert.ThrowsAsync<InvalidOperationException>(() => speech.RecognizeAsync(secondStream, options, cancellation.Token));
		}
		finally
		{
			await cancellation.CancelAsync();
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => firstRecognitionTask);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task StartListenAsyncFaultsWithInvalidOperationExceptionWhileAStreamIsRecognized(bool isOffline)
	{
		SetupBuilder();
		Skip.IfNot(HasInstalledRecognizer(installedLanguage), $"Needs a System.Speech recognizer for {installedLanguage} (a Windows desktop recognizer; the speech language packs in Settings are not used by System.Speech).");
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = await OpenAssetAsync(wavAssetName, isStreamSeekable: true);
		var speech = GetSpeech(isOffline);
		var recognitionTask = speech.RecognizeAsync(stream, options, cancellation.Token);

		try
		{
			await Assert.ThrowsAsync<InvalidOperationException>(() => speech.StartListenAsync(options));
		}
		finally
		{
			await cancellation.CancelAsync();
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recognitionTask);
		}
	}

	[Fact]
	public async Task RecognizeAsyncDeletesItsTemporaryFilesWhenTheTokenIsCanceledWhileItTranscodes()
	{
		SetupBuilder();
		Skip.IfNot(HasInstalledRecognizer(installedLanguage), $"Needs a System.Speech recognizer for {installedLanguage} (a Windows desktop recognizer; the speech language packs in Settings are not used by System.Speech).");
		var filesBefore = GetTemporaryAudioFiles();
		var foldersBefore = GetTemporaryWorkingFolders();
		using var cancellation = new CancellationTokenSource(recognitionTimeout);
		await using var stream = new LongStereoWaveStream();
		var speech = SpeechToText.Default;

		var recognitionTask = speech.RecognizeAsync(stream, options, cancellation.Token);
		await AssertionExtensions.AssertEventually(() => HasTranscoderStartedWritingSpeechWaveFile(foldersBefore), (int)recognitionTimeout.TotalMilliseconds, 10, "The transcoder never started writing speech.wav");
		var stopwatch = Stopwatch.StartNew();
		await cancellation.CancelAsync();

		var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recognitionTask);
		Assert.Equal(cancellation.Token, exception.CancellationToken);
		Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"Cancellation took {stopwatch.Elapsed}");
		Assert.Empty(GetTemporaryAudioFiles().Except(filesBefore, StringComparer.OrdinalIgnoreCase));

		await using var shortSpeechStream = await OpenAssetAsync(wavAssetName, isStreamSeekable: true);
		using var nextRecognitionCancellation = new CancellationTokenSource(recognitionTimeout);
		var result = await speech.RecognizeAsync(shortSpeechStream, options, nextRecognitionCancellation.Token);
		AssertContainsExpectedPhrase(result, wavAssetName, isStreamSeekable: true);
	}

	[Fact]
	public void RecognizeAsyncThrowsArgumentNullExceptionAtTheCall()
	{
		SetupBuilder();
		using var stream = new MemoryStream();

		Assert.Throws<ArgumentNullException>(() => { _ = SpeechToText.Default.RecognizeAsync(null!, options); });
		Assert.Throws<ArgumentNullException>(() => { _ = SpeechToText.Default.RecognizeAsync(stream, null!); });
		Assert.Throws<ArgumentNullException>(() => { _ = OfflineSpeechToText.Default.RecognizeAsync(null!, options); });
		Assert.Throws<ArgumentNullException>(() => { _ = OfflineSpeechToText.Default.RecognizeAsync(stream, null!); });
	}

	static bool HasInstalledRecognizer(string languageName) =>
		GetInstalledRecognizerCultures().Any(culture => string.Equals(culture.Name, languageName, StringComparison.OrdinalIgnoreCase));

	static bool HasInstalledRecognizerForLanguage(string twoLetterLanguageName) =>
		GetInstalledRecognizerCultures().Any(culture => string.Equals(culture.TwoLetterISOLanguageName, twoLetterLanguageName, StringComparison.Ordinal));

	static CultureInfo[] GetInstalledRecognizerCultures()
	{
		var installedRecognizers = SpeechRecognitionEngine.InstalledRecognizers();
		try
		{
			return [.. installedRecognizers.Select(static recognizer => recognizer.Culture)];
		}
		finally
		{
			// Each RecognizerInfo holds a SAPI object token and its registry key until it is disposed
			foreach (var recognizer in installedRecognizers)
			{
				recognizer.Dispose();
			}
		}
	}

	// An app that awaits RecognizeAsync in an event handler keeps no reference to the task, and a task that the test kept would keep the recognition reachable: so this is async void, and resultSource gets every fault
	static async void StartRecognition(ISpeechToText speech, Stream stream, TaskCompletionSource<SpeechToTextResult> resultSource)
	{
		try
		{
			resultSource.TrySetResult(await speech.RecognizeAsync(stream, options));
		}
		catch (Exception exception)
		{
			resultSource.TrySetException(exception);
		}
	}

	static ISpeechToText GetSpeech(bool isOffline) => isOffline ? OfflineSpeechToText.Default : SpeechToText.Default;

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

	// The toolkit keeps the audio in a CommunityToolkit.Maui.SpeechToText.* folder under the system temporary folder, and a leftover folder counts as a leftover file
	static string[] GetTemporaryAudioFiles() =>
	[
		.. Directory.EnumerateFiles(FileSystem.CacheDirectory, "*.audio"),
		.. Directory.EnumerateFiles(FileSystem.CacheDirectory, "*.wav"),
		.. GetTemporaryWorkingFolders()
	];

	static string[] GetTemporaryWorkingFolders() =>
		Directory.GetDirectories(Path.GetTempPath(), "CommunityToolkit.Maui.SpeechToText.*");

	static bool HasTranscoderStartedWritingSpeechWaveFile(string[] foldersBefore) =>
		GetTemporaryWorkingFolders()
			.Except(foldersBefore, StringComparer.OrdinalIgnoreCase)
			.Select(folder => new FileInfo(Path.Combine(folder, "speech.wav")))
			.Any(waveFile => waveFile.Exists && waveFile.Length > 0);

	static void AssertContainsExpectedPhrase(SpeechToTextResult result, string assetName, bool isStreamSeekable)
	{
		result.EnsureSuccess();
		Assert.True(result.Text.Contains(expectedPhrase, StringComparison.OrdinalIgnoreCase), $"{assetName} (seekable: {isStreamSeekable}) was transcribed as '{result.Text}'");
		Assert.DoesNotContain("  ", result.Text, StringComparison.Ordinal);
	}

	static void AssertContainsFirstAndLastSentenceOfLongRecording(SpeechToTextResult result)
	{
		result.EnsureSuccess();
		Assert.True(result.Text.Contains(longRecordingFirstPhrase, StringComparison.OrdinalIgnoreCase), $"The long recording was transcribed as '{result.Text}'");

		var secondToLastPhraseIndex = result.Text.LastIndexOf(longRecordingSecondToLastPhrase, StringComparison.OrdinalIgnoreCase);
		Assert.True(secondToLastPhraseIndex >= 0, $"The long recording was transcribed as '{result.Text}'");
		var wordsAfterSecondToLastPhrase = result.Text[(secondToLastPhraseIndex + longRecordingSecondToLastPhrase.Length)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
		Assert.True(wordsAfterSecondToLastPhrase.Length >= minimumWordsAfterSecondToLastPhrase, $"No last sentence follows '{longRecordingSecondToLastPhrase}' in '{result.Text}'");
	}

	// 48 kHz stereo forces Media Foundation to resample, and ten minutes of it keeps the transcode running long enough to cancel it
	sealed class LongStereoWaveStream : Stream
	{
		const int sampleRate = 48000;
		const short channelCount = 2;
		const short bitsPerSample = 16;
		const short blockAlign = channelCount * bitsPerSample / 8;
		const int headerLength = 44;
		const int dataLength = sampleRate * blockAlign * 600;

		readonly byte[] header = CreateHeader();
		long position;

		public override bool CanRead => true;
		public override bool CanSeek => false;
		public override bool CanWrite => false;
		public override long Length => throw new NotSupportedException();
		public override long Position { get => position; set => throw new NotSupportedException(); }

		public override int Read(byte[] buffer, int offset, int count)
		{
			var remaining = headerLength + (long)dataLength - position;
			var toRead = (int)Math.Min(count, remaining);
			for (var index = 0; index < toRead; index++, position++)
			{
				buffer[offset + index] = position < headerLength ? header[position] : CreateSampleByte(position - headerLength);
			}

			return toRead;
		}

		public override void Flush() { }
		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
		public override void SetLength(long value) => throw new NotSupportedException();
		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		static byte CreateSampleByte(long dataPosition)
		{
			var frame = dataPosition / blockAlign;
			var sample = (short)(Math.Sin(2 * Math.PI * 440 * frame / sampleRate) * 8000);
			return (dataPosition % 2) == 0 ? (byte)(sample & 0xFF) : (byte)(sample >> 8);
		}

		static byte[] CreateHeader()
		{
			var bytes = new byte[headerLength];
			"RIFF"u8.CopyTo(bytes);
			BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), headerLength - 8 + dataLength);
			"WAVEfmt "u8.CopyTo(bytes.AsSpan(8));
			BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(16), 16);
			BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(20), 1);
			BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(22), channelCount);
			BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(24), sampleRate);
			BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(28), sampleRate * blockAlign);
			BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(32), blockAlign);
			BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(34), bitsPerSample);
			"data"u8.CopyTo(bytes.AsSpan(36));
			BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(40), dataLength);
			return bytes;
		}
	}

	// An app package stream may seek, so the non-seekable case needs a wrapper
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
}