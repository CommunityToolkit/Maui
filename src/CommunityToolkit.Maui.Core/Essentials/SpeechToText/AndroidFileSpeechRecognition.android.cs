using System.Diagnostics;
using System.Runtime.Versioning;
using Android.Content;
using Android.Media;
using Android.OS;
using Android.Runtime;
using Android.Speech;
using Android.Systems;
using Microsoft.Maui.ApplicationModel;

namespace CommunityToolkit.Maui.Media;

/// <summary>
/// Recognizes speech from an audio stream with the platform <see cref="SpeechRecognizer"/>, without a third-party library.
/// The audio is decoded to 16 kHz mono PCM and handed to the recognizer through a pipe (<see cref="RecognizerIntent.ExtraAudioSource"/>, Android 13+).
/// </summary>
static class AndroidFileSpeechRecognition
{
	const int bytesPerSecondOfAudio = SpeechPcmConverter.TargetSampleRate * sizeof(short);

	// The on-device service drops the audio it already read whenever it ends a segment at a pause, so it must not read ahead of the speech
	const double onDeviceAudioSpeedRelativeToRealTime = 1.0;

	// Google's online service fails with MICROPHONE_AUDIO_BUFFER_OVERFLOW, reported as a network error, when it is fed far faster than it uploads
	const double onlineAudioSpeedRelativeToRealTime = 4.0;

	static readonly TimeSpan watchdogInterval = TimeSpan.FromSeconds(1);

	// A write that is blocked this long means that the service does not read the pipe, for example because it ignored the audio source and opened the microphone
	static readonly TimeSpan unreadAudioTimeout = TimeSpan.FromSeconds(15);

	// The service recognizes at about twice real time after the audio ended, so the timeout grows with the length of the audio
	static readonly TimeSpan silenceAfterAllAudioWasWrittenTimeout = TimeSpan.FromSeconds(30);

	static readonly TimeSpan shutdownTimeout = TimeSpan.FromSeconds(5);
	static readonly TimeSpan supportCheckTimeout = TimeSpan.FromSeconds(30);
	static readonly TimeSpan firstCallbackTimeout = TimeSpan.FromSeconds(2);

	// Android's own idle disconnect for a bound service (ServiceConnector's DEFAULT_DISCONNECT_TIMEOUT_MS)
	static readonly TimeSpan idleReleaseDelay = TimeSpan.FromSeconds(15);

	internal static void PostAfterIdleReleaseDelay(Action release)
	{
		using var mainLooperHandler = new Handler(Looper.MainLooper ?? throw new InvalidOperationException("Android has not prepared the main looper of the app."));
		mainLooperHandler.PostDelayed(release, (long)idleReleaseDelay.TotalMilliseconds);
	}

	public static async Task<SpeechToTextResult> RecognizeAsync(System.IO.Stream stream, SpeechToTextOptions options, bool shouldRecognizeOnDevice, Action<string> reportPartialResult, Action<SpeechRecognizer> keepRecognizer, Action releaseOlderSessions, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		if (!OperatingSystem.IsAndroidVersionAtLeast(33))
		{
			throw new FeatureNotSupportedException("Recognizing speech from a file requires Android 13 (API 33) or later");
		}

		if (shouldRecognizeOnDevice)
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(34))
			{
				throw new FeatureNotSupportedException("On-device speech recognition from a stream requires Android 14 (API 34) or later");
			}

			if (!SpeechRecognizer.IsOnDeviceRecognitionAvailable(Application.Context))
			{
				throw new FeatureNotSupportedException("On-device speech recognition is not available on this device");
			}
		}
		else if (!SpeechRecognizer.IsRecognitionAvailable(Application.Context))
		{
			throw new FeatureNotSupportedException("Speech Recognition is not available on this device");
		}

		return await RecognizeCoreAsync(stream, options, shouldRecognizeOnDevice, reportPartialResult, keepRecognizer, releaseOlderSessions, cancellationToken).ConfigureAwait(false);
	}

	[SupportedOSPlatform("android33.0")]
	static async Task<SpeechToTextResult> RecognizeCoreAsync(System.IO.Stream stream, SpeechToTextOptions options, bool shouldRecognizeOnDevice, Action<string> reportPartialResult, Action<SpeechRecognizer> keepRecognizer, Action releaseOlderSessions, CancellationToken cancellationToken)
	{
		var languageTag = Java.Util.Locale.ForLanguageTag(options.Culture.Name).ToLanguageTag();

		// Unsupported audio must fail before a recognizer exists: its start is queued on the main looper and must not be torn down under it
		var preparedDecoder = await AudioFileDecoder.PrepareAsync(stream, cancellationToken).ConfigureAwait(false);

		using var sessionCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		var outcomeSource = new TaskCompletionSource<SpeechToTextResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		var audioWriteProgress = new AudioWriteProgress();
		var listener = new FileRecognitionListener(outcomeSource, languageTag, options.ShouldReportPartialResults ? reportPartialResult : null, releaseOlderSessions);
		ParcelFileDescriptor? readSide = null;
		ParcelFileDescriptor? writeSide = null;
		SpeechRecognizer? recognizer = null;
		Task? decoderTask = null;

		try
		{
			var pipe = ParcelFileDescriptor.CreatePipe() ?? throw new IOException("The audio pipe could not be created");
			(readSide, writeSide) = (pipe[0], pipe[1]);

			using var cancellationRegistration = cancellationToken.Register(() => outcomeSource.TrySetCanceled(cancellationToken));

			try
			{
				recognizer = await MainThread.InvokeOnMainThreadAsync(() => StartRecognizerAsync(readSide, languageTag, options, shouldRecognizeOnDevice, listener, keepRecognizer, cancellationToken)).ConfigureAwait(false);
			}
			catch (OnDeviceLanguageException exception)
			{
				// An unsupported culture or a declined language download is an outcome of the recognition, as on the other platforms
				return SpeechToTextResult.Failed(exception.Failure);
			}

			var writeSideToFill = writeSide;
			decoderTask = Task.Factory.StartNew(() => DecodeAndWriteAudio(preparedDecoder, writeSideToFill, audioWriteProgress, shouldRecognizeOnDevice ? onDeviceAudioSpeedRelativeToRealTime : onlineAudioSpeedRelativeToRealTime, outcomeSource, sessionCancellation.Token), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

			SpeechToTextResult result;
			try
			{
				result = await WaitForOutcomeAsync(outcomeSource, listener, audioWriteProgress).ConfigureAwait(false);
			}
			catch (TimeoutException exception)
			{
				// A faulted outcome is not a session that the service ended, so the finally block still cancels the recognizer
				return SpeechToTextResult.Failed(exception);
			}

			EnsureWholeAudioWasRecognized(result, readSide, audioWriteProgress);
			return result;
		}
		finally
		{
			await sessionCancellation.CancelAsync().ConfigureAwait(false);

			// A start that the service has not responded to yet is still queued on the main looper and holds the read side; the release hands the recognizer over, and a later Destroy waits behind that start from Android 15
			if (recognizer is not null)
			{
				await WaitForFirstCallbackAsync(listener).ConfigureAwait(false);
			}

			var hasServiceEndedSession = outcomeSource.Task.IsCompletedSuccessfully;
			await MainThread.InvokeOnMainThreadAsync(() => ReleaseRecognizer(recognizer, listener, hasServiceEndedSession, keepRecognizer)).ConfigureAwait(false);

			if (decoderTask is null)
			{
				writeSide?.Close();
				preparedDecoder.Dispose();
			}

			await WaitForShutdownAsync(decoderTask, readSide).ConfigureAwait(false);

			readSide?.Dispose();
			writeSide?.Dispose();
		}
	}

	[SupportedOSPlatform("android33.0")]
	static async Task<SpeechRecognizer> StartRecognizerAsync(ParcelFileDescriptor readSide, string languageTag, SpeechToTextOptions options, bool shouldRecognizeOnDevice, FileRecognitionListener listener, Action<SpeechRecognizer> keepRecognizer, CancellationToken cancellationToken)
	{
		// SpeechRecognizer may only be created and used on the main thread
		var recognizer = shouldRecognizeOnDevice && OperatingSystem.IsAndroidVersionAtLeast(34)
			? SpeechRecognizer.CreateOnDeviceSpeechRecognizer(Application.Context)
			: SpeechRecognizer.CreateSpeechRecognizer(Application.Context);
		if (recognizer is null)
		{
			throw new FeatureNotSupportedException("Speech recognizer is not available on this device");
		}

		try
		{
			if (shouldRecognizeOnDevice && OperatingSystem.IsAndroidVersionAtLeast(34))
			{
				// The service keeps a copy of every pipe it is handed, so the audio pipe stays out of these two calls
				using var languageIntent = CreateLanguageIntent(languageTag);
				await EnsureOnDeviceLanguageIsInstalledAsync(recognizer, languageIntent, languageTag, cancellationToken);
			}

			using var sessionIntent = CreateSessionIntent(readSide, languageTag);
			recognizer.SetRecognitionListener(listener);
			recognizer.StartListening(sessionIntent);
			return recognizer;
		}
		catch
		{
			// No start reached the service, so the recognizer is kept like the one of a finished stream: destroying it could unbind the connection under the caller's next session
			listener.End();
			keepRecognizer(recognizer);
			throw;
		}
	}

	static Intent CreateLanguageIntent(string languageTag)
	{
		var intent = new Intent(RecognizerIntent.ActionRecognizeSpeech);
		intent.PutExtra(RecognizerIntent.ExtraLanguageModel, RecognizerIntent.LanguageModelFreeForm);
		intent.PutExtra(RecognizerIntent.ExtraCallingPackage, Application.Context.PackageName);
		intent.PutExtra(RecognizerIntent.ExtraLanguage, languageTag);
		intent.PutExtra(RecognizerIntent.ExtraLanguagePreference, languageTag);
		return intent;
	}

	[SupportedOSPlatform("android33.0")]
	static Intent CreateSessionIntent(ParcelFileDescriptor readSide, string languageTag)
	{
		var intent = CreateLanguageIntent(languageTag);

		// Partial results are always requested: the last one is the transcript when a service does not segment the session
		intent.PutExtra(RecognizerIntent.ExtraPartialResults, true);

		intent.PutExtra(RecognizerIntent.ExtraAudioSource, readSide);
		intent.PutExtra(RecognizerIntent.ExtraAudioSourceEncoding, (int)Encoding.Pcm16bit);
		intent.PutExtra(RecognizerIntent.ExtraAudioSourceChannelCount, 1);
		intent.PutExtra(RecognizerIntent.ExtraAudioSourceSamplingRate, SpeechPcmConverter.TargetSampleRate);

		// A session that is not segmented returns an empty final result on the tested Android 13 and 15 images; the text then arrives in segments.
		// The value is a String that names the segmentation mode: the service ignores a Boolean.
		intent.PutExtra(RecognizerIntent.ExtraSegmentedSession, RecognizerIntent.ExtraAudioSource);

		return intent;
	}

	[SupportedOSPlatform("android34.0")]
	static async Task EnsureOnDeviceLanguageIsInstalledAsync(SpeechRecognizer recognizer, Intent languageIntent, string languageTag, CancellationToken cancellationToken)
	{
		// The callbacks arrive later: their Java peers are not disposed, because a callback to a disposed peer ends the app
		var supportSource = new TaskCompletionSource<RecognitionSupport>(TaskCreationOptions.RunContinuationsAsynchronously);
		recognizer.CheckRecognitionSupport(languageIntent, new Executor(), new RecognitionSupportCallback(supportSource));

		RecognitionSupport support;
		try
		{
			// Bounded: a service that was disconnected by an earlier session never responds to the support check
			support = await supportSource.Task.WaitAsync(supportCheckTimeout, cancellationToken);
		}
		catch (TimeoutException exception)
		{
			throw new OnDeviceLanguageException(new TimeoutException("The on-device speech recognition service did not respond", exception));
		}
		catch (Exception exception) when (exception is not System.OperationCanceledException)
		{
			throw new OnDeviceLanguageException(new Exception($"The on-device speech recognition service could not check its languages (error {exception.Message})", exception));
		}

		if (ContainsLanguage(support.InstalledOnDeviceLanguages, languageTag))
		{
			return;
		}

		if (!ContainsLanguage(support.SupportedOnDeviceLanguages, languageTag))
		{
			throw new OnDeviceLanguageException(new NotSupportedException($"Culture '{languageTag}' is not supported by on-device speech recognition"));
		}

		// Not bounded by a timeout: the download can wait for the user's consent
		var downloadSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		recognizer.TriggerModelDownload(languageIntent, new Executor(), new ModelDownloadListener(downloadSource));

		try
		{
			await downloadSource.Task.WaitAsync(cancellationToken);
		}
		catch (Exception exception) when (exception is not System.OperationCanceledException)
		{
			// ModelDownloadListener names only the platform's error, for example 'Client' when the user declined the download
			throw new OnDeviceLanguageException(new Exception($"The on-device speech recognition language '{languageTag}' could not be downloaded ({exception.Message})", exception));
		}
	}

	static bool ContainsLanguage(IEnumerable<string>? languageTags, string languageTag) =>
		languageTags?.Any(installedTag => string.Equals(installedTag, languageTag, StringComparison.OrdinalIgnoreCase)) ?? false;

	// Runs on its own thread: it blocks while the pipe is full, and the recognizer must be free to read it
	static void DecodeAndWriteAudio(PreparedAudioDecoder preparedDecoder, ParcelFileDescriptor writeSide, AudioWriteProgress audioWriteProgress, double audioSpeedRelativeToRealTime, TaskCompletionSource<SpeechToTextResult> outcomeSource, CancellationToken cancellationToken)
	{
		var output = new ParcelFileDescriptor.AutoCloseOutputStream(writeSide);
		var pacingStartTimestamp = Stopwatch.GetTimestamp();
		long pacedByteCount = 0;

		try
		{
			preparedDecoder.Decode(pcm =>
			{
				audioWriteProgress.MarkWriteStarted();
				output.Write(pcm, 0, pcm.Length);
				audioWriteProgress.MarkWriteEnded(pcm.Length);

				pacedByteCount += pcm.Length;
				WaitUntilAudioIsDue(pacingStartTimestamp, pacedByteCount, audioSpeedRelativeToRealTime, cancellationToken);
			}, cancellationToken);

			output.Flush();
			audioWriteProgress.MarkAllAudioWritten();
		}
		catch (Exception) when (cancellationToken.IsCancellationRequested)
		{
			// The session ended first, and its outcome is already set
		}
		catch (Exception exception)
		{
			outcomeSource.TrySetException(exception);
		}
		finally
		{
			// Closing the write side is what tells the service that the audio ended
			output.Close();
			output.Dispose();
			preparedDecoder.Dispose();
		}
	}

	static void WaitUntilAudioIsDue(long pacingStartTimestamp, long writtenByteCount, double audioSpeedRelativeToRealTime, CancellationToken cancellationToken)
	{
		var dueTime = TimeSpan.FromSeconds(writtenByteCount / (bytesPerSecondOfAudio * audioSpeedRelativeToRealTime));
		var remainingTime = dueTime - Stopwatch.GetElapsedTime(pacingStartTimestamp);

		if (remainingTime > TimeSpan.Zero && cancellationToken.WaitHandle.WaitOne(remainingTime))
		{
			cancellationToken.ThrowIfCancellationRequested();
		}
	}

	static async Task<SpeechToTextResult> WaitForOutcomeAsync(TaskCompletionSource<SpeechToTextResult> outcomeSource, FileRecognitionListener listener, AudioWriteProgress audioWriteProgress)
	{
		var outcomeTask = outcomeSource.Task;

		while (!outcomeTask.IsCompleted)
		{
			await Task.WhenAny(outcomeTask, Task.Delay(watchdogInterval, CancellationToken.None)).ConfigureAwait(false);

			if (audioWriteProgress.IsWriteBlockedFor(unreadAudioTimeout))
			{
				outcomeSource.TrySetException(new FeatureNotSupportedException("The speech recognition service did not read the audio, so it cannot recognize speech from a file"));
			}
			else if (audioWriteProgress.HasBeenSilentSinceAllAudioWasWritten(listener.LastCallbackTimestamp, silenceAfterAllAudioWasWrittenTimeout))
			{
				outcomeSource.TrySetException(new TimeoutException("The speech recognition service did not report a result after it received all the audio"));
			}
		}

		return await outcomeTask.ConfigureAwait(false);
	}

	// The docs of RecognizerIntent.EXTRA_AUDIO_SOURCE say that a service that does not support it opens the microphone instead. A session over
	// our audio can only end after all of it was written and read, so any earlier result is not the transcript of this stream.
	static void EnsureWholeAudioWasRecognized(SpeechToTextResult result, ParcelFileDescriptor readSide, AudioWriteProgress audioWriteProgress)
	{
		if (!result.IsSuccessful || (audioWriteProgress.IsAllAudioWritten && !HasUnreadAudio(readSide)))
		{
			return;
		}

		throw new FeatureNotSupportedException("The speech recognition service did not recognize the whole audio stream");
	}

	static bool HasUnreadAudio(ParcelFileDescriptor readSide)
	{
		var pollDescriptor = new StructPollfd { Fd = readSide.FileDescriptor, Events = (short)OsConstants.Pollin };
		var readyDescriptorCount = Os.Poll([pollDescriptor], 0);
		return readyDescriptorCount > 0 && (pollDescriptor.Revents & (short)OsConstants.Pollin) != 0;
	}

	static async Task WaitForFirstCallbackAsync(FileRecognitionListener listener)
	{
		try
		{
			await listener.FirstCallbackTask.WaitAsync(firstCallbackTimeout).ConfigureAwait(false);
		}
		catch (TimeoutException)
		{
			// A service that never responds must not hang the caller
		}
	}

	static async Task WaitForShutdownAsync(Task? decoderTask, ParcelFileDescriptor? readSide)
	{
		var shutdownTasks = new List<Task>(2);
		if (decoderTask is not null)
		{
			shutdownTasks.Add(decoderTask);
		}

		if (readSide is not null)
		{
			shutdownTasks.Add(Task.Factory.StartNew(() => DrainAudioPipe(readSide), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default));
		}

		try
		{
			await Task.WhenAll(shutdownTasks).WaitAsync(shutdownTimeout).ConfigureAwait(false);
		}
		catch (TimeoutException)
		{
			// A caller must not wait for a thread that ends on its own once the write side is closed
		}
	}

	// A write to a full pipe resumes only when the pipe is read, and the service may keep its copy of the read side open without reading it.
	// DecodeAndWriteAudio then sees the canceled token and closes the write side, which ends this read with end of file.
	static void DrainAudioPipe(ParcelFileDescriptor readSide)
	{
		var drain = new ParcelFileDescriptor.AutoCloseInputStream(readSide);
		try
		{
			var buffer = new byte[16 * 1024];
			while (drain.Read(buffer, 0, buffer.Length) > 0)
			{
			}
		}
		catch (Java.IO.IOException)
		{
			// The descriptor was closed under the read, which is what this method is for
		}
		finally
		{
			drain.Close();
			drain.Dispose();
		}
	}

	static void ReleaseRecognizer(SpeechRecognizer? recognizer, FileRecognitionListener listener, bool hasServiceEndedSession, Action<SpeechRecognizer> keepRecognizer)
	{
		if (recognizer is null)
		{
			return;
		}

		listener.End();

		if (!hasServiceEndedSession)
		{
			recognizer.Cancel();
		}

		// Destroying it now would unbind the connection to the recognition service under the session that the caller starts next
		keepRecognizer(recognizer);
	}

	sealed class OnDeviceLanguageException(Exception failure) : Exception(failure.Message, failure)
	{
		public Exception Failure { get; } = failure;
	}

	sealed class AudioWriteProgress
	{
		long writeStartedTimestamp;
		long allAudioWrittenTimestamp;
		long bytesWritten;

		public bool IsAllAudioWritten => Volatile.Read(ref allAudioWrittenTimestamp) != 0;

		public void MarkWriteStarted() => Volatile.Write(ref writeStartedTimestamp, Stopwatch.GetTimestamp());

		public void MarkWriteEnded(int writtenByteCount)
		{
			Volatile.Write(ref bytesWritten, Volatile.Read(ref bytesWritten) + writtenByteCount);
			Volatile.Write(ref writeStartedTimestamp, 0);
		}

		public void MarkAllAudioWritten() => Volatile.Write(ref allAudioWrittenTimestamp, Stopwatch.GetTimestamp());

		public bool IsWriteBlockedFor(TimeSpan timeout)
		{
			var started = Volatile.Read(ref writeStartedTimestamp);
			return started != 0 && Stopwatch.GetElapsedTime(started) > timeout;
		}

		public bool HasBeenSilentSinceAllAudioWasWritten(long lastCallbackTimestamp, TimeSpan timeout)
		{
			var written = Volatile.Read(ref allAudioWrittenTimestamp);
			if (written == 0)
			{
				return false;
			}

			var audioDuration = TimeSpan.FromSeconds((double)Volatile.Read(ref bytesWritten) / bytesPerSecondOfAudio);
			return Stopwatch.GetElapsedTime(Math.Max(written, lastCallbackTimestamp)) > timeout + audioDuration;
		}
	}

	sealed class FileRecognitionListener(TaskCompletionSource<SpeechToTextResult> outcomeSource, string languageTag, Action<string>? reportPartialResult, Action releaseOlderSessions) : Java.Lang.Object, IRecognitionListener
	{
		readonly TaskCompletionSource firstCallbackSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

		string transcript = string.Empty;
		string lastPartialResult = string.Empty;
		bool hasReceivedSegment;
		volatile bool hasEnded;
		long lastCallbackTimestamp = Stopwatch.GetTimestamp();

		public long LastCallbackTimestamp => Volatile.Read(ref lastCallbackTimestamp);

		public Task FirstCallbackTask => firstCallbackSource.Task;

		// Callbacks still arrive after the call returned, mainly because the recognizer is kept with its listener until it is released
		public void End() => hasEnded = true;

		public void OnReadyForSpeech(Bundle? @params) => MarkProgressCallbackReceived();

		public void OnBeginningOfSpeech() => MarkProgressCallbackReceived();

		public void OnRmsChanged(float rmsdB) => MarkProgressCallbackReceived();

		public void OnBufferReceived(byte[]? buffer) => MarkProgressCallbackReceived();

		public void OnEndOfSpeech() => MarkProgressCallbackReceived();

		public void OnEvent(int eventType, Bundle? @params) => MarkProgressCallbackReceived();

		public void OnLanguageDetection(Bundle? results) => MarkProgressCallbackReceived();

		public void OnError([GeneratedEnum] SpeechRecognizerError error)
		{
			MarkCallbackReceived();
			End();
			outcomeSource.TrySetResult(SpeechToTextResult.Failed(CreateFailure(error)));
		}

		public void OnPartialResults(Bundle? partialResults)
		{
			MarkProgressCallbackReceived();

			var partialResult = GetTopCandidate(partialResults);
			if (hasEnded || partialResult is null)
			{
				return;
			}

			lastPartialResult = partialResult;
			reportPartialResult?.Invoke(SpeechTranscriptJoiner.AppendTranscript(transcript, partialResult).Trim());
		}

		public void OnSegmentResults(Bundle? segmentResults)
		{
			MarkProgressCallbackReceived();

			var segment = GetTopCandidate(segmentResults);
			if (hasEnded || segment is null)
			{
				return;
			}

			hasReceivedSegment = true;
			transcript = SpeechTranscriptJoiner.AppendTranscript(transcript, segment);
		}

		public void OnEndOfSegmentedSession()
		{
			MarkProgressCallbackReceived();
			End();
			outcomeSource.TrySetResult(SpeechToTextResult.Success(transcript.Trim()));
		}

		// A segmented session ends with OnEndOfSegmentedSession: its OnResults, when it comes, has no text. A service that ignores
		// segmentation puts the whole transcript in the last partial result and ends with OnResults.
		public void OnResults(Bundle? results)
		{
			MarkProgressCallbackReceived();

			if (hasReceivedSegment)
			{
				return;
			}

			End();
			outcomeSource.TrySetResult(SpeechToTextResult.Success((GetTopCandidate(results) ?? lastPartialResult).Trim()));
		}

		static string? GetTopCandidate(Bundle? bundle)
		{
			var candidates = bundle?.GetStringArrayList(SpeechRecognizer.ResultsRecognition);
			return candidates is { Count: > 0 } ? candidates[0] : null;
		}

		Exception CreateFailure(SpeechRecognizerError error)
		{
			if (OperatingSystem.IsAndroidVersionAtLeast(31) && error == SpeechRecognizerError.LanguageNotSupported)
			{
				return new NotSupportedException($"Culture '{languageTag}' is not supported by speech recognition");
			}

			if (error == SpeechRecognizerError.InsufficientPermissions)
			{
				return new PermissionException($"Recognizing speech from a stream needs the RECORD_AUDIO permission on Android; call {nameof(ISpeechToText.RequestPermissions)} first");
			}

			return new Exception($"Failure in speech engine - {error}");
		}

		// The service has processed the stream's start by now, so the sessions that were set aside before it can be destroyed without unbinding the connection
		// under it. A failure removes the stream's client first, and a late callback of a kept recognizer must not release anything.
		void MarkProgressCallbackReceived()
		{
			MarkCallbackReceived();

			if (!hasEnded)
			{
				releaseOlderSessions();
			}
		}

		void MarkCallbackReceived()
		{
			Volatile.Write(ref lastCallbackTimestamp, Stopwatch.GetTimestamp());
			firstCallbackSource.TrySetResult();
		}
	}
}