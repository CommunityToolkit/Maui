using System.Globalization;
using System.Runtime.InteropServices;
using System.Speech.AudioFormat;
using System.Speech.Recognition;
using Windows.Foundation;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;

namespace CommunityToolkit.Maui.Media;

/// <summary>
/// Recognizes speech from an audio stream with System.Speech, which reads PCM, A-law and µ-law WAV audio only.
/// Windows.Media.SpeechRecognition listens to the capture device only, so <see cref="SpeechToTextImplementation"/> uses this path too.
/// </summary>
static class WindowsFileSpeechRecognition
{
	const uint targetSampleRate = 16000;
	const uint targetChannelCount = 1;
	const uint targetBitsPerSample = 16;
	const string waveFileName = "speech.wav";

	public static async Task<SpeechToTextResult> RecognizeAsync(Stream stream, SpeechToTextOptions options, Action<string> reportPartialResult, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		OfflineSpeechToTextImplementation.ThrowIfBuiltInComInteropIsDisabled();

		if (!IsCultureSupportedByAnInstalledRecognizer(options.Culture))
		{
			return SpeechToTextResult.Failed(new NotSupportedException($"Windows has no desktop speech recognizer for culture '{options.Culture.Name}' or its language"));
		}

		var workingDirectory = Directory.CreateTempSubdirectory("CommunityToolkit.Maui.SpeechToText.").FullName;

		try
		{
			var audioFilePath = await AudioTemporaryFile.CreateFromStreamAsync(stream, workingDirectory, cancellationToken).ConfigureAwait(false);
			var waveFilePath = Path.Combine(workingDirectory, waveFileName);

			await TranscodeToSpeechWaveFileAsync(audioFilePath, workingDirectory, cancellationToken).ConfigureAwait(false);

			// Off the caller's synchronization context: System.Speech captures it for the engine's events at the engine's first use (LoadGrammar), not at RecognizeAsync
			return await Task.Run(() => RecognizeWaveFileAsync(waveFilePath, options, reportPartialResult, cancellationToken), CancellationToken.None).ConfigureAwait(false);
		}
		finally
		{
			DeleteWorkingDirectory(workingDirectory);
		}
	}

	static bool IsCultureSupportedByAnInstalledRecognizer(CultureInfo culture)
	{
		var installedRecognizers = SpeechRecognitionEngine.InstalledRecognizers();
		try
		{
			return InstalledRecognizerCultureMatcher.IsSupported(culture, [.. installedRecognizers.Select(static recognizer => recognizer.Culture)]);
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

	static async Task TranscodeToSpeechWaveFileAsync(string audioFilePath, string workingDirectory, CancellationToken cancellationToken)
	{
		var workingFolder = await RunToEndAsync(StorageFolder.GetFolderFromPathAsync(workingDirectory), cancellationToken).ConfigureAwait(false);
		var waveFile = await RunToEndAsync(workingFolder.CreateFileAsync(waveFileName, CreationCollisionOption.ReplaceExisting), cancellationToken).ConfigureAwait(false);

		var profile = MediaEncodingProfile.CreateWav(AudioEncodingQuality.Low);
		profile.Audio = AudioEncodingProperties.CreatePcm(targetSampleRate, targetChannelCount, targetBitsPerSample);

		// Media Foundation kept the copied MP3 open after the transcode when it read it through a StorageFile stream, so it reads the copy only through this stream
		using var audioFileStream = new FileStream(audioFilePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
		using var waveStream = await RunToEndAsync(waveFile.OpenAsync(FileAccessMode.ReadWrite), cancellationToken).ConfigureAwait(false);

		try
		{
			var transcoder = new MediaTranscoder();
			var preparedTranscode = await RunToEndAsync(transcoder.PrepareStreamTranscodeAsync(audioFileStream.AsRandomAccessStream(), waveStream, profile), cancellationToken).ConfigureAwait(false);
			if (!preparedTranscode.CanTranscode)
			{
				throw new NotSupportedException($"The audio format of the stream is not supported ({preparedTranscode.FailureReason})");
			}

			await RunToEndAsync(preparedTranscode.TranscodeAsync(), cancellationToken).ConfigureAwait(false);
		}
		catch (COMException exception)
		{
			// Media Foundation reports a file that no installed decoder opens (text, for example) as a failed HRESULT, not as CanTranscode == false
			throw new NotSupportedException("The audio format of the stream is not supported", exception);
		}
	}

	// AsTask(cancellationToken) ends its task as soon as the token is cancelled, while the operation still uses the working directory that the finally block deletes
	static async Task<TResult> RunToEndAsync<TResult>(IAsyncOperation<TResult> operation, CancellationToken cancellationToken)
	{
		using (cancellationToken.Register(operation.Cancel))
		{
			try
			{
				return await operation.AsTask().ConfigureAwait(false);
			}
			catch (Exception exception) when (cancellationToken.IsCancellationRequested)
			{
				// A cancelled operation ends as Canceled with a token of its own, or with an error HRESULT; either way the caller asked to cancel
				throw new OperationCanceledException(exception.Message, exception, cancellationToken);
			}
		}
	}

	static async Task RunToEndAsync(IAsyncActionWithProgress<double> operation, CancellationToken cancellationToken)
	{
		using (cancellationToken.Register(operation.Cancel))
		{
			try
			{
				await operation.AsTask().ConfigureAwait(false);
			}
			catch (Exception exception) when (cancellationToken.IsCancellationRequested)
			{
				throw new OperationCanceledException(exception.Message, exception, cancellationToken);
			}
		}
	}

	static async Task<SpeechToTextResult> RecognizeWaveFileAsync(string waveFilePath, SpeechToTextOptions options, Action<string> reportPartialResult, CancellationToken cancellationToken)
	{
		// Declared before the engine, so that it is disposed after the engine stopped reading it
		using var samples = OpenSamples(waveFilePath);

		using var engine = OfflineSpeechToTextImplementation.CreateSpeechRecognitionEngine(options.Culture);

		// SAPI reaches the engine only through a weak reference, and this method is reachable only from the engine's own event handlers while it awaits RecognizeCompleted:
		// without this handle a garbage collection ends the recognition without any event, and the returned task never completes
		using var engineHandle = new GCHandle<SpeechRecognitionEngine>(engine);

		engine.LoadGrammar(new DictationGrammar());
		engine.SetInputToAudioStream(samples, new SpeechAudioFormatInfo((int)targetSampleRate, AudioBitsPerSample.Sixteen, AudioChannel.Mono));

		var transcript = string.Empty;
		var completedSource = new TaskCompletionSource<RecognizeCompletedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);

		// System.Speech raises the events of one recognition one after another, so the hypothesis handler never reads the transcript while SpeechRecognized writes it, and RecognizeCompleted comes last
		engine.SpeechRecognized += (_, e) => transcript = SpeechTranscriptJoiner.AppendTranscript(transcript, e.Result.Text);
		if (options.ShouldReportPartialResults)
		{
			engine.SpeechHypothesized += (_, e) => reportPartialResult(SpeechTranscriptJoiner.AppendTranscript(transcript, e.Result.Text));
		}
		engine.RecognizeCompleted += (_, e) => completedSource.TrySetResult(e);

		engine.RecognizeAsync(RecognizeMode.Multiple);

		// The engine is disposed only after RecognizeCompleted: disposing it while it recognizes leaves the recognition running on a released engine
		RecognizeCompletedEventArgs completed;
		await using (cancellationToken.Register(engine.RecognizeAsyncCancel))
		{
			completed = await completedSource.Task.ConfigureAwait(false);
		}

		if (completed.Cancelled)
		{
			cancellationToken.ThrowIfCancellationRequested();
			throw new OperationCanceledException("The recognition was canceled");
		}

		return completed.Error is null
			? SpeechToTextResult.Success(transcript.Trim())
			: SpeechToTextResult.Failed(completed.Error);
	}

	// SetInputToWaveFile fails with a FormatException on the WAV files that MediaTranscoder writes, so System.Speech gets their samples only
	static StreamSegment OpenSamples(string waveFilePath)
	{
		var waveFile = new FileStream(waveFilePath, FileMode.Open, FileAccess.Read, FileShare.Read);

		try
		{
			var (offset, length) = WaveFilePcmData.GetDataRange(waveFile, (int)targetSampleRate, (int)targetChannelCount, (int)targetBitsPerSample);
			return new StreamSegment(waveFile, offset, length);
		}
		catch
		{
			waveFile.Dispose();
			throw;
		}
	}

	static void DeleteWorkingDirectory(string workingDirectory)
	{
		try
		{
			Directory.Delete(workingDirectory, recursive: true);
		}
		catch (IOException)
		{
			// A file that is still open stays in the temporary folder, which the system cleans up
		}
		catch (UnauthorizedAccessException)
		{
		}
	}
}