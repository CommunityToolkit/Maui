using System.Buffers.Binary;
using System.Globalization;
using CommunityToolkit.Maui.Media;
using FluentAssertions;
using Microsoft.Maui.ApplicationModel;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Essentials;

public class SpeechRecognitionFromStreamTests : BaseTest
{
	public static TheoryData<bool> Implementations { get; } = [false, true];

	[Theory]
	[MemberData(nameof(Implementations))]
	public void RecognizeAsyncThrowsArgumentNullExceptionAtTheCallForANullStream(bool isOffline)
	{
		var speechToText = CreateSpeechToText(isOffline);

		Action recognize = () => speechToText.RecognizeAsync(null!, new SpeechToTextOptions { Culture = CultureInfo.InvariantCulture }, TestContext.Current.CancellationToken);

		recognize.Should().ThrowExactly<ArgumentNullException>().WithParameterName("stream");
	}

	[Theory]
	[MemberData(nameof(Implementations))]
	public void RecognizeAsyncThrowsArgumentNullExceptionAtTheCallForNullOptions(bool isOffline)
	{
		var speechToText = CreateSpeechToText(isOffline);
		using var stream = new MemoryStream();

		Action recognize = () => speechToText.RecognizeAsync(stream, null!, TestContext.Current.CancellationToken);

		recognize.Should().ThrowExactly<ArgumentNullException>().WithParameterName("options");
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[MemberData(nameof(Implementations))]
	public async Task RecognizeAsyncWithACanceledTokenIsCanceled(bool isOffline)
	{
		var speechToText = CreateSpeechToText(isOffline);
		using var stream = new MemoryStream();
		using var canceledTokenSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		await canceledTokenSource.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => speechToText.RecognizeAsync(stream, new SpeechToTextOptions { Culture = CultureInfo.InvariantCulture }, canceledTokenSource.Token));
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[MemberData(nameof(Implementations))]
	public async Task RecognizeAsyncFailsOnNet(bool isOffline)
	{
		var speechToText = CreateSpeechToText(isOffline);
		using var stream = new MemoryStream();

		var result = await speechToText.RecognizeAsync(stream, new SpeechToTextOptions { Culture = CultureInfo.InvariantCulture }, TestContext.Current.CancellationToken);

		result.IsSuccessful.Should().BeFalse();
		result.Exception.Should().BeOfType<NotSupportedException>();
	}

	// A failed recognition must not leave the instance marked as recognizing a stream
	[Theory(Timeout = (int)TestDuration.Short)]
	[MemberData(nameof(Implementations))]
	public async Task RecognizeAsyncCanRunAgainAfterAFailure(bool isOffline)
	{
		var speechToText = CreateSpeechToText(isOffline);
		using var stream = new MemoryStream();
		var options = new SpeechToTextOptions { Culture = CultureInfo.InvariantCulture };

		var firstResult = await speechToText.RecognizeAsync(stream, options, TestContext.Current.CancellationToken);
		var secondResult = await speechToText.RecognizeAsync(stream, options, TestContext.Current.CancellationToken);

		firstResult.Exception.Should().BeOfType<NotSupportedException>();
		secondResult.Exception.Should().BeOfType<NotSupportedException>();
	}

	[Fact]
	public void StreamRecognitionFailureReturnsEveryFailureButTheCallersCancellationAsAResult()
	{
		using var canceledTokenSource = new CancellationTokenSource();
		canceledTokenSource.Cancel();
		Exception[] failures = [new NotSupportedException(), new FeatureNotSupportedException(), new PermissionException("permission"), new TimeoutException(), new InvalidOperationException()];

		foreach (var failure in failures)
		{
			StreamRecognitionFailure.IsReturnedAsFailedResult(failure, CancellationToken.None).Should().BeTrue();
			StreamRecognitionFailure.IsReturnedAsFailedResult(failure, canceledTokenSource.Token).Should().BeTrue();
		}

		StreamRecognitionFailure.IsReturnedAsFailedResult(new OperationCanceledException(), CancellationToken.None).Should().BeTrue();
		StreamRecognitionFailure.IsReturnedAsFailedResult(new TaskCanceledException(), CancellationToken.None).Should().BeTrue();
	}

	[Fact]
	public void StreamRecognitionFailureLetsTheCallersCancellationThrow()
	{
		using var canceledTokenSource = new CancellationTokenSource();
		canceledTokenSource.Cancel();

		StreamRecognitionFailure.IsReturnedAsFailedResult(new OperationCanceledException(), canceledTokenSource.Token).Should().BeFalse();
		StreamRecognitionFailure.IsReturnedAsFailedResult(new TaskCanceledException(), canceledTokenSource.Token).Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task SpeechToTextRecognizeAsyncForwardsToDefault()
	{
		SpeechToText.SetDefault(new Mocks.SpeechToTextImplementationMock(string.Empty, string.Empty));
		using var stream = new MemoryStream();

		var result = await SpeechToText.RecognizeAsync(stream, new SpeechToTextOptions { Culture = CultureInfo.InvariantCulture }, TestContext.Current.CancellationToken);

		result.IsSuccessful.Should().BeTrue();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task OfflineSpeechToTextRecognizeAsyncForwardsToDefault()
	{
		OfflineSpeechToText.SetDefault(new Mocks.SpeechToTextImplementationMock(string.Empty, string.Empty));
		using var stream = new MemoryStream();

		var result = await OfflineSpeechToText.RecognizeAsync(stream, new SpeechToTextOptions { Culture = CultureInfo.InvariantCulture }, TestContext.Current.CancellationToken);

		result.IsSuccessful.Should().BeTrue();
	}

	[Fact]
	public void StreamRecognitionTrackerAllowsOneRecognitionAtATime()
	{
		var tracker = new StreamRecognitionTracker();

		tracker.IsRecognizingStream.Should().BeFalse();
		tracker.TryBegin().Should().BeTrue();
		tracker.IsRecognizingStream.Should().BeTrue();
		tracker.TryBegin().Should().BeFalse();

		tracker.End();

		tracker.IsRecognizingStream.Should().BeFalse();
		tracker.TryBegin().Should().BeTrue();
	}

	[Theory]
	[InlineData("", "the quick brown fox", "the quick brown fox")]
	[InlineData("   ", "  the quick  ", "the quick")]
	[InlineData("the quick", "brown fox", "the quick brown fox")]
	[InlineData("the quick", " brown fox", "the quick brown fox")]
	[InlineData("the quick ", "brown fox", "the quick brown fox")]
	[InlineData("the quick", "", "the quick")]
	[InlineData("the quick", "   ", "the quick")]
	[InlineData("İstanbul", "ılık", "İstanbul ılık")]
	public void SpeechTranscriptJoinerAddsOneSeparatorBetweenSegments(string transcript, string text, string expectedTranscript)
	{
		SpeechTranscriptJoiner.AppendTranscript(transcript, text).Should().Be(expectedTranscript);
	}

	const string firstUtterance = "Chapter 1 of Walden this liver box recording is in the public domain Walden by Henry David throw chapter 1 economy part five";
	const string secondUtterance = "For more than five years I maintain myself and I lost my time into the bargain";
	const string thirdUtterance = "As I did not teach for the good of my fellow men what is called a good business";
	const string lastUtterance = "End of chapter 1 part five";

	[Fact]
	public void SpeechUtteranceTranscriptJoinsTheUtterancesOfAnOnDeviceRecognitionThatEndsWithAnEmptyResult()
	{
		var transcript = new SpeechUtteranceTranscript();

		transcript.AddPartialResult("Chapter 1 of Walden");
		transcript.AddFinishedUtterance(firstUtterance, TimeSpan.FromSeconds(1.08), TimeSpan.FromSeconds(12.21));
		transcript.AddPartialResult("For");
		transcript.AddFinishedUtterance(secondUtterance, TimeSpan.FromSeconds(15.12), TimeSpan.FromSeconds(35.31));
		transcript.AddPartialResult("As");
		transcript.AddFinishedUtterance(thirdUtterance, TimeSpan.FromSeconds(51.36), TimeSpan.FromSeconds(22.29));
		transcript.AddFinishedUtterance(lastUtterance, TimeSpan.FromSeconds(75.24), TimeSpan.FromSeconds(2.94));
		transcript.AddFinalResult(string.Empty);

		transcript.Text.Should().Be($"{firstUtterance} {secondUtterance} {thirdUtterance} {lastUtterance}");
	}

	[Fact]
	public void SpeechUtteranceTranscriptReturnsTheFinalResultOfARecognitionWithOneUtterance()
	{
		const string shortText = "This Liber box recording is in the public domain Walden by Henry David Theroux";
		var transcript = new SpeechUtteranceTranscript();

		transcript.AddPartialResult("This");
		transcript.AddPartialResult("This liver box");
		transcript.AddFinishedUtterance(shortText, TimeSpan.FromSeconds(0.69), TimeSpan.FromSeconds(5.88));

		transcript.Text.Should().Be(shortText);
	}

	[Fact]
	public void SpeechUtteranceTranscriptReportsTheWholeTranscriptSoFarDuringALaterUtterance()
	{
		var transcript = new SpeechUtteranceTranscript();

		transcript.AddFinishedUtterance(firstUtterance, TimeSpan.FromSeconds(1.08), TimeSpan.FromSeconds(12.21));
		transcript.AddPartialResult("For more");

		transcript.Text.Should().Be($"{firstUtterance} For more");
	}

	[Fact]
	public void SpeechUtteranceTranscriptReplacesTheUtterancesThatALaterResultCoversAgain()
	{
		var repeatedTranscript = new SpeechUtteranceTranscript();
		repeatedTranscript.AddFinishedUtterance("u1", TimeSpan.FromSeconds(1.08), TimeSpan.FromSeconds(12.21));
		repeatedTranscript.AddFinishedUtterance("u2", TimeSpan.FromSeconds(15.12), TimeSpan.FromSeconds(35.31));
		repeatedTranscript.AddFinishedUtterance("u2", TimeSpan.FromSeconds(15.12), TimeSpan.FromSeconds(35.31));

		var cumulativeTranscript = new SpeechUtteranceTranscript();
		cumulativeTranscript.AddFinishedUtterance("u1", TimeSpan.FromSeconds(1.08), TimeSpan.FromSeconds(12.21));
		cumulativeTranscript.AddFinishedUtterance("u2", TimeSpan.FromSeconds(15.12), TimeSpan.FromSeconds(35.31));
		cumulativeTranscript.AddFinishedUtterance("u1 u2 cumulative", TimeSpan.FromSeconds(1.08), TimeSpan.FromSeconds(49.35));

		repeatedTranscript.Text.Should().Be("u1 u2");
		cumulativeTranscript.Text.Should().Be("u1 u2 cumulative");
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void SpeechUtteranceTranscriptKeepsTheLastPartialResultWhenTheFinalResultIsEmpty(string finalText)
	{
		var transcript = new SpeechUtteranceTranscript();

		transcript.AddFinishedUtterance("u1", TimeSpan.FromSeconds(1.08), TimeSpan.FromSeconds(12.21));
		transcript.AddPartialResult("End of chapter");
		transcript.AddFinalResult(finalText);

		transcript.Text.Should().Be("u1 End of chapter");
	}

	[Fact]
	public void SpeechUtteranceTranscriptUsesTheTextOfAFinalResultWithoutMetadata()
	{
		var transcript = new SpeechUtteranceTranscript();

		transcript.AddPartialResult("This liver");
		transcript.AddFinalResult("This Liber box");

		transcript.Text.Should().Be("This Liber box");
	}

	[Fact]
	public void SpeechUtteranceTranscriptIsEmptyWithoutSpeech()
	{
		var transcript = new SpeechUtteranceTranscript();

		transcript.AddFinalResult(string.Empty);

		transcript.Text.Should().BeEmpty();
	}

	[Fact]
	public void SpeechUtteranceTranscriptKeepsTurkishLettersUnchanged()
	{
		var transcript = new SpeechUtteranceTranscript();

		transcript.AddFinishedUtterance("İstanbul'da", TimeSpan.Zero, TimeSpan.FromSeconds(1));
		transcript.AddFinishedUtterance("ılık bir gün", TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(1));

		transcript.Text.Should().Be("İstanbul'da ılık bir gün");
	}

	[Theory]
	[InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 0, 0, 0, 0, 0x57, 0x41, 0x56, 0x45 }, ".wav")]
	[InlineData(new byte[] { 0, 0, 0, 0x20, 0x66, 0x74, 0x79, 0x70, 0x4D, 0x34, 0x41, 0x20 }, ".m4a")]
	[InlineData(new byte[] { 0x63, 0x61, 0x66, 0x66, 0, 1, 0, 0 }, ".caf")]
	[InlineData(new byte[] { 0x46, 0x4F, 0x52, 0x4D, 0, 0, 0, 0, 0x41, 0x49, 0x46, 0x46 }, ".aiff")]
	[InlineData(new byte[] { 0x46, 0x4F, 0x52, 0x4D, 0, 0, 0, 0, 0x41, 0x49, 0x46, 0x43 }, ".aiff")]
	[InlineData(new byte[] { 0x46, 0x4F, 0x52, 0x4D, 0, 0, 0, 0, 0x49, 0x4C, 0x42, 0x4D }, ".audio")]
	[InlineData(new byte[] { 0, 0, 0, 0x18, 0x66, 0x74, 0x79, 0x70, 0x6D, 0x70, 0x34, 0x32 }, ".m4a")]
	[InlineData(new byte[] { 0xFF, 0xF9, 0x50, 0x80 }, ".aac")]
	[InlineData(new byte[] { 0xFF, 0xF3, 0x40, 0xC0 }, ".mp3")]
	[InlineData(new byte[] { 0x66, 0x4C, 0x61, 0x43 }, ".flac")]
	[InlineData(new byte[] { 0x4F, 0x67, 0x67, 0x53 }, ".ogg")]
	[InlineData(new byte[] { 0x49, 0x44, 0x33, 4, 0 }, ".mp3")]
	[InlineData(new byte[] { 0xFF, 0xFB, 0x90, 0x64 }, ".mp3")]
	[InlineData(new byte[] { 0xFF, 0xF1, 0x50, 0x80 }, ".aac")]
	[InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 0, 0, 0, 0, 0x41, 0x56, 0x49, 0x20 }, ".audio")]
	[InlineData(new byte[] { 0x68, 0x65, 0x6C, 0x6C, 0x6F }, ".audio")]
	[InlineData(new byte[] { }, ".audio")]
	public void AudioFileExtensionNamesTheContainerOfTheHeader(byte[] header, string expectedExtension)
	{
		AudioFileExtension.GetFromHeader(header).Should().Be(expectedExtension);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task AudioTemporaryFileCopiesASeekableStreamFromItsStart()
	{
		byte[] content = [0x52, 0x49, 0x46, 0x46, 1, 2, 3, 4, 0x57, 0x41, 0x56, 0x45, 5, 6, 7];
		using var stream = new MemoryStream(content) { Position = 5 };

		var path = await AudioTemporaryFile.CreateFromStreamAsync(stream, Path.GetTempPath(), TestContext.Current.CancellationToken);

		try
		{
			Path.GetExtension(path).Should().Be(".wav");
			(await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(content);
		}
		finally
		{
			AudioTemporaryFile.Delete(path);
		}

		File.Exists(path).Should().BeFalse();
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task AudioTemporaryFileNamesItsFileWithTheToolkitPrefix()
	{
		using var stream = new MemoryStream([0x52, 0x49, 0x46, 0x46, 1, 2, 3, 4, 0x57, 0x41, 0x56, 0x45]);

		var path = await AudioTemporaryFile.CreateFromStreamAsync(stream, Path.GetTempPath(), TestContext.Current.CancellationToken);

		try
		{
			Path.GetFileName(path).Should().StartWith("CommunityToolkit.Maui.SpeechToText.");
			Path.GetExtension(path).Should().Be(".wav");
		}
		finally
		{
			AudioTemporaryFile.Delete(path);
		}
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task AudioTemporaryFileCopiesAStreamShorterThanTheHeader()
	{
		byte[] content = [1, 2, 3];
		using var stream = new MemoryStream(content);

		var path = await AudioTemporaryFile.CreateFromStreamAsync(stream, Path.GetTempPath(), TestContext.Current.CancellationToken);

		try
		{
			Path.GetExtension(path).Should().Be(".audio");
			(await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(content);
		}
		finally
		{
			AudioTemporaryFile.Delete(path);
		}
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task AudioTemporaryFileCopiesANonSeekableStreamFromItsCurrentPosition()
	{
		byte[] content = [9, 9, 9, 0x52, 0x49, 0x46, 0x46, 1, 2, 3, 4, 0x57, 0x41, 0x56, 0x45, 5, 6, 7];
		var innerStream = new MemoryStream(content) { Position = 3 };
		using var stream = new NonSeekableStream(innerStream);

		var path = await AudioTemporaryFile.CreateFromStreamAsync(stream, Path.GetTempPath(), TestContext.Current.CancellationToken);

		try
		{
			Path.GetExtension(path).Should().Be(".wav");
			(await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(content[3..]);
		}
		finally
		{
			AudioTemporaryFile.Delete(path);
		}
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task AudioTemporaryFileLeavesNoFileWhenTheCopyIsCancelled()
	{
		var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
		using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		using var stream = new NonSeekableStream(new CancelAfterHeaderStream(cancellationTokenSource));

		try
		{
			var createFromStream = () => AudioTemporaryFile.CreateFromStreamAsync(stream, directory.FullName, cancellationTokenSource.Token);

			await createFromStream.Should().ThrowAsync<OperationCanceledException>();
			directory.GetFiles().Should().BeEmpty();
		}
		finally
		{
			directory.Delete(recursive: true);
		}
	}

	[Fact]
	public void SpeechPcmConverterPassesThrough16KilohertzMonoAudio()
	{
		short[] samples = [0, 1, -1, short.MaxValue, short.MinValue, 1234, -4321];

		var output = ConvertAll(new SpeechPcmConverter(SpeechPcmConverter.TargetSampleRate, 1, isFloatInput: false), ToPcm16(samples));

		ReadPcm16(output).Should().Equal(samples);
	}

	[Fact]
	public void SpeechPcmConverterAveragesTheChannels()
	{
		short[] interleavedStereo = [100, 300, -200, 200, short.MaxValue, short.MaxValue];

		var output = ConvertAll(new SpeechPcmConverter(SpeechPcmConverter.TargetSampleRate, 2, isFloatInput: false), ToPcm16(interleavedStereo));

		ReadPcm16(output).Should().Equal(200, 0, short.MaxValue);
	}

	[Fact]
	public void SpeechPcmConverterScalesAndClampsFloatAudio()
	{
		float[] samples = [0f, 1f, -1f, 2f, -2f, 0.5f];
		var input = new byte[samples.Length * sizeof(float)];
		for (var index = 0; index < samples.Length; index++)
		{
			BinaryPrimitives.WriteSingleLittleEndian(input.AsSpan(index * sizeof(float)), samples[index]);
		}

		var output = ConvertAll(new SpeechPcmConverter(SpeechPcmConverter.TargetSampleRate, 1, isFloatInput: true), input);

		ReadPcm16(output).Should().Equal(0, short.MaxValue, -short.MaxValue, short.MaxValue, -short.MaxValue, 16384);
	}

	[Theory]
	[InlineData(48000, 48000, 16000)]
	[InlineData(44100, 44100, 16000)]
	[InlineData(22050, 22050, 16000)]
	[InlineData(8000, 8000, 16000)]
	[InlineData(48000, 4800, 1600)]
	public void SpeechPcmConverterProduces16KilohertzAudio(int inputSampleRate, int inputSampleCount, int expectedOutputSampleCount)
	{
		var input = ToPcm16(Enumerable.Repeat((short)1000, inputSampleCount).ToArray());

		var output = ReadPcm16(ConvertAll(new SpeechPcmConverter(inputSampleRate, 1, isFloatInput: false), input));

		output.Should().HaveCount(expectedOutputSampleCount);

		// The filter's weights are normalized, so a constant signal stays constant, also at the edges where the window is cut
		output.Should().OnlyContain(sample => Math.Abs(sample - 1000) <= 1);
	}

	[Fact]
	public void SpeechPcmConverterKeepsTheAmplitudeOfSpeechFrequencies()
	{
		const int inputSampleRate = 48000;
		const double frequency = 1000;
		const double amplitude = 10000;
		var samples = Enumerable.Range(0, inputSampleRate).Select(index => (short)Math.Round(amplitude * Math.Sin(2 * Math.PI * frequency * index / inputSampleRate))).ToArray();

		var output = ReadPcm16(ConvertAll(new SpeechPcmConverter(inputSampleRate, 1, isFloatInput: false), ToPcm16(samples)));

		// Away from the edges, each output sample is the input signal at its time
		for (var index = 100; index < output.Length - 100; index++)
		{
			var expected = amplitude * Math.Sin(2 * Math.PI * frequency * index / SpeechPcmConverter.TargetSampleRate);
			Math.Abs(output[index] - expected).Should().BeLessThan(amplitude * 0.02);
		}
	}

	[Fact]
	public void SpeechPcmConverterRemovesFrequenciesAboveTheNewNyquistFrequency()
	{
		const int inputSampleRate = 48000;
		const double frequency = 12000;
		const double amplitude = 10000;
		var samples = Enumerable.Range(0, inputSampleRate).Select(index => (short)Math.Round(amplitude * Math.Sin(2 * Math.PI * frequency * index / inputSampleRate))).ToArray();

		var output = ReadPcm16(ConvertAll(new SpeechPcmConverter(inputSampleRate, 1, isFloatInput: false), ToPcm16(samples)));

		output.Skip(100).SkipLast(100).Should().OnlyContain(sample => Math.Abs((int)sample) < amplitude * 0.1);
	}

	[Theory]
	[InlineData(44100, 1)]
	[InlineData(48000, 2)]
	[InlineData(16000, 1)]
	[InlineData(22050, 2)]
	public void SpeechPcmConverterOutputDoesNotDependOnHowTheInputIsSplit(int inputSampleRate, int channelCount)
	{
		var random = new Random(inputSampleRate + channelCount);
		var samples = Enumerable.Range(0, inputSampleRate / 2 * channelCount).Select(_ => (short)random.Next(short.MinValue, short.MaxValue)).ToArray();
		var input = ToPcm16(samples);
		var frameLength = sizeof(short) * channelCount;

		var wholeOutput = ConvertAll(new SpeechPcmConverter(inputSampleRate, channelCount, isFloatInput: false), input);

		var splitConverter = new SpeechPcmConverter(inputSampleRate, channelCount, isFloatInput: false);
		var splitOutput = new List<byte>();
		var offset = 0;
		while (offset < input.Length)
		{
			var length = Math.Min(random.Next(1, 700) * frameLength, input.Length - offset);
			splitOutput.AddRange(splitConverter.Convert(input.AsSpan(offset, length)));
			offset += length;
		}

		splitOutput.AddRange(splitConverter.Finish());

		splitOutput.Should().Equal(wholeOutput);
	}

	[Theory]
	[InlineData(0, 1)]
	[InlineData(-16000, 1)]
	[InlineData(16000, 0)]
	public void SpeechPcmConverterRejectsAnInvalidFormat(int inputSampleRate, int channelCount)
	{
		var create = () => new SpeechPcmConverter(inputSampleRate, channelCount, isFloatInput: false);

		create.Should().Throw<ArgumentOutOfRangeException>();
	}

	static ISpeechToText CreateSpeechToText(bool isOffline) => isOffline ? new OfflineSpeechToTextImplementation() : new SpeechToTextImplementation();

	[Fact]
	public void WaveFilePcmDataFindsTheSamplesAfterOtherChunks()
	{
		byte[] samples = [1, 2, 3, 4, 5, 6];
		using var wave = CreateWave(formatTag: 1, channelCount: 1, sampleRate: 16000, bitsPerSample: 16, samples, extraChunkBeforeData: [9, 9, 9], extraChunkAfterData: [7, 7]);

		var (offset, length) = WaveFilePcmData.GetDataRange(wave, 16000, 1, 16);

		wave.ToArray().AsSpan((int)offset, (int)length).ToArray().Should().Equal(samples);
	}

	[Theory]
	[InlineData(0u)]
	[InlineData(uint.MaxValue)]
	[InlineData(1000u)]
	public void WaveFilePcmDataReadsToTheEndForAnUnknownOrTooLongDataLength(uint declaredDataLength)
	{
		byte[] samples = [1, 2, 3, 4];
		using var wave = CreateWave(formatTag: 1, channelCount: 1, sampleRate: 16000, bitsPerSample: 16, samples, declaredDataLength: declaredDataLength);

		var (offset, length) = WaveFilePcmData.GetDataRange(wave, 16000, 1, 16);

		length.Should().Be(samples.Length);
		offset.Should().Be(wave.Length - samples.Length);
	}

	[Fact]
	public void WaveFilePcmDataAcceptsTheExtensibleFormat()
	{
		using var wave = CreateWave(formatTag: 0xFFFE, channelCount: 1, sampleRate: 16000, bitsPerSample: 16, [1, 2]);

		var (_, length) = WaveFilePcmData.GetDataRange(wave, 16000, 1, 16);

		length.Should().Be(2);
	}

	[Theory]
	[InlineData(3, 1, 16000, 16)]
	[InlineData(1, 2, 16000, 16)]
	[InlineData(1, 1, 44100, 16)]
	[InlineData(1, 1, 16000, 8)]
	public void WaveFilePcmDataRejectsAnotherFormat(int formatTag, int channelCount, int sampleRate, int bitsPerSample)
	{
		using var wave = CreateWave((ushort)formatTag, (ushort)channelCount, (uint)sampleRate, (ushort)bitsPerSample, [1, 2]);

		var getDataRange = () => WaveFilePcmData.GetDataRange(wave, 16000, 1, 16);

		getDataRange.Should().Throw<NotSupportedException>();
	}

	[Fact]
	public void WaveFilePcmDataRejectsAFileThatIsNotAWave()
	{
		using var notWave = new MemoryStream("this is not audio at all"u8.ToArray());

		var getDataRange = () => WaveFilePcmData.GetDataRange(notWave, 16000, 1, 16);

		getDataRange.Should().Throw<NotSupportedException>();
	}

	[Fact]
	public void StreamSegmentReadsOnlyItsRange()
	{
		var innerStream = new MemoryStream([0, 1, 2, 3, 4, 5, 6, 7, 8, 9]);
		using var segment = new StreamSegment(innerStream, offset: 3, length: 4);
		var buffer = new byte[10];

		var bytesRead = segment.Read(buffer, 0, buffer.Length);

		bytesRead.Should().Be(4);
		buffer[..4].Should().Equal(3, 4, 5, 6);
		segment.Read(buffer, 0, buffer.Length).Should().Be(0);

		segment.Seek(-2, SeekOrigin.End).Should().Be(2);
		segment.Read(buffer, 0, 1).Should().Be(1);
		buffer[0].Should().Be(5);
		segment.Length.Should().Be(4);
		segment.CanWrite.Should().BeFalse();
	}

	[Fact]
	public void WaveFilePcmDataRejectsAFileWithoutSamples()
	{
		using var wave = CreateWaveWithChunks(CreateFormatChunk());

		var getDataRange = () => WaveFilePcmData.GetDataRange(wave, 16000, 1, 16);

		getDataRange.Should().Throw<NotSupportedException>().WithMessage("*has no samples*");
	}

	[Fact]
	public void WaveFilePcmDataRejectsSamplesThatComeBeforeTheFormat()
	{
		using var wave = CreateWaveWithChunks(CreateChunk("data"u8, [1, 2]), CreateFormatChunk());

		var getDataRange = () => WaveFilePcmData.GetDataRange(wave, 16000, 1, 16);

		getDataRange.Should().Throw<NotSupportedException>().WithMessage("*no format chunk before its samples*");
	}

	[Fact]
	public void WaveFilePcmDataRejectsAFormatChunkShorterThan16Bytes()
	{
		using var wave = CreateWaveWithChunks(CreateChunk("fmt "u8, new byte[14]), CreateChunk("data"u8, [1, 2]));

		var getDataRange = () => WaveFilePcmData.GetDataRange(wave, 16000, 1, 16);

		getDataRange.Should().Throw<NotSupportedException>().WithMessage("*format chunk*is incomplete*");
	}

	static MemoryStream CreateWave(ushort formatTag, ushort channelCount, uint sampleRate, ushort bitsPerSample, byte[] samples, byte[]? extraChunkBeforeData = null, byte[]? extraChunkAfterData = null, uint? declaredDataLength = null)
	{
		var wave = new MemoryStream();
		using (var waveBuilder = new BinaryWriter(wave, System.Text.Encoding.ASCII, leaveOpen: true))
		{
			waveBuilder.Write("RIFF"u8);
			waveBuilder.Write(0u);
			waveBuilder.Write("WAVE"u8);

			waveBuilder.Write("fmt "u8);
			waveBuilder.Write(18u);
			waveBuilder.Write(formatTag);
			waveBuilder.Write(channelCount);
			waveBuilder.Write(sampleRate);
			waveBuilder.Write(sampleRate * channelCount * bitsPerSample / 8);
			waveBuilder.Write((ushort)(channelCount * bitsPerSample / 8));
			waveBuilder.Write(bitsPerSample);
			waveBuilder.Write((ushort)0);

			if (extraChunkBeforeData is not null)
			{
				WriteChunk(waveBuilder, "LIST"u8, extraChunkBeforeData);
			}

			waveBuilder.Write("data"u8);
			waveBuilder.Write(declaredDataLength ?? (uint)samples.Length);
			waveBuilder.Write(samples);

			if (extraChunkAfterData is not null)
			{
				WriteChunk(waveBuilder, "LIST"u8, extraChunkAfterData);
			}
		}

		wave.Position = 0;
		return wave;
	}

	// An odd-length chunk is followed by a pad byte
	static void WriteChunk(BinaryWriter waveBuilder, ReadOnlySpan<byte> chunkId, byte[] content)
	{
		waveBuilder.Write(chunkId);
		waveBuilder.Write((uint)content.Length);
		waveBuilder.Write(content);
		if (content.Length % 2 is 1)
		{
			waveBuilder.Write((byte)0);
		}
	}

	static byte[] ConvertAll(SpeechPcmConverter converter, byte[] input) => [.. converter.Convert(input), .. converter.Finish()];

	static byte[] ToPcm16(short[] samples)
	{
		var bytes = new byte[samples.Length * sizeof(short)];
		for (var index = 0; index < samples.Length; index++)
		{
			BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(index * sizeof(short)), samples[index]);
		}

		return bytes;
	}

	static short[] ReadPcm16(byte[] bytes)
	{
		var samples = new short[bytes.Length / sizeof(short)];
		for (var index = 0; index < samples.Length; index++)
		{
			samples[index] = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(index * sizeof(short)));
		}

		return samples;
	}

	static byte[] CreateFormatChunk() =>
		CreateChunk("fmt "u8, [1, 0, 1, 0, 0x80, 0x3E, 0, 0, 0, 0x7D, 0, 0, 2, 0, 16, 0]);

	static byte[] CreateChunk(ReadOnlySpan<byte> chunkId, byte[] content)
	{
		var chunk = new byte[8 + content.Length];
		chunkId.CopyTo(chunk);
		BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(4), (uint)content.Length);
		content.CopyTo(chunk, 8);
		return chunk;
	}

	static MemoryStream CreateWaveWithChunks(params byte[][] chunks)
	{
		var wave = new MemoryStream();
		wave.Write("RIFF"u8);
		wave.Write(new byte[4]);
		wave.Write("WAVE"u8);
		foreach (var chunk in chunks)
		{
			wave.Write(chunk);
		}

		wave.Position = 0;
		return wave;
	}

	sealed class NonSeekableStream(Stream innerStream) : Stream
	{
		public override bool CanRead => true;
		public override bool CanSeek => false;
		public override bool CanWrite => false;
		public override long Length => throw new NotSupportedException();
		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override void Flush()
		{
		}

		public override int Read(byte[] buffer, int offset, int count) => innerStream.Read(buffer, offset, count);

		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => innerStream.ReadAsync(buffer, cancellationToken);

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				innerStream.Dispose();
			}

			base.Dispose(disposing);
		}
	}

	sealed class CancelAfterHeaderStream(CancellationTokenSource cancellationTokenSource) : Stream
	{
		bool wasHeaderRead;

		public override bool CanRead => true;
		public override bool CanSeek => false;
		public override bool CanWrite => false;
		public override long Length => throw new NotSupportedException();
		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override void Flush()
		{
		}

		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			if (wasHeaderRead)
			{
				cancellationTokenSource.Cancel();
				cancellationToken.ThrowIfCancellationRequested();
			}

			wasHeaderRead = true;
			"RIFF\0\0\0\0WAVE"u8.CopyTo(buffer.Span);
			return ValueTask.FromResult(AudioFileExtension.HeaderLength);
		}

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}
}