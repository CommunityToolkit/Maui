using System.Speech.AudioFormat;
using System.Speech.Recognition;
using CommunityToolkit.Maui.Media;

namespace CommunityToolkit.Maui.DeviceTests;

// The engine hears a recording that is played at the speed of speech, so these tests need an English recognizer but neither a microphone nor a person.
// Only the audio input differs from StartListenAsync: the session starts, stops and reports through the toolkit's own code
public sealed partial class OfflineSpeechToTextTests
{
	// The recognizer mishears "in the public domain", the last words of the recording, but it hears "domain"
	const string lastWordOfTheRecording = "domain";

	static readonly TimeSpan recordingTimeout = TimeSpan.FromSeconds(30);

	// Well under the 5 seconds that a stop waits for an engine that never completes
	static readonly TimeSpan promptStopTimeout = TimeSpan.FromSeconds(4);

	// The events come on the thread of the start: the main thread through its SynchronizationContext, or else the thread pool
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task StopListenAsyncRightAfterTheLastWordReportsTheTextBeforeItCompletes(bool isOnMainThread)
	{
		// Arrange
		var speech = CreateSpeech();
		var events = new SpeechEventRecorder(speech);
		using var microphone = await StartListeningToTheRecordingAsync(speech, isOnMainThread);
		await microphone.RecordingEndedTask.WaitAsync(recordingTimeout);
		Assert.NotEqual(SpeechToTextState.Stopped, speech.CurrentState);

		// Act
		await RunAsync(isOnMainThread, () => speech.StopListenAsync());

		// Assert
		var result = Assert.Single(events.Results);
		Assert.True(result.IsSuccessful, $"The session failed: {result.Exception?.Message}");
		Assert.Contains(lastWordOfTheRecording, result.Text, StringComparison.OrdinalIgnoreCase);
		Assert.Contains(events.Entries, entry => entry.StartsWith("Updated:", StringComparison.Ordinal) && entry.Contains(lastWordOfTheRecording, StringComparison.OrdinalIgnoreCase));
		Assert.Single(events.Entries, "StateChanged:Stopped");
		Assert.Equal(SpeechToTextState.Stopped, speech.CurrentState);
		Assert.Null(GetRecognizer(speech));

		await speech.DisposeAsync();
	}

	[Fact]
	public async Task StopListenAsyncBeforeTheEngineHearsAnythingReportsAnEmptyText()
	{
		// Arrange
		var speech = CreateSpeech();
		var events = new SpeechEventRecorder(speech);
		using var microphone = await StartListeningToTheRecordingAsync(speech, isOnMainThread: true);

		// Act
		await InvokeOnMainThreadAsync(() => speech.StopListenAsync()).WaitAsync(promptStopTimeout);

		// Assert
		var result = Assert.Single(events.Results);
		Assert.True(result.IsSuccessful, $"The session failed: {result.Exception?.Message}");
		Assert.Equal(string.Empty, result.Text);
		Assert.Null(GetRecognizer(speech));

		await speech.DisposeAsync();
	}

	[Fact]
	public async Task SecondStopWhileTheEngineFinishesReportsTheResultOnce()
	{
		// Arrange
		var speech = CreateSpeech();
		var events = new SpeechEventRecorder(speech);
		using var microphone = await StartListeningToTheRecordingAsync(speech, isOnMainThread: true);
		await microphone.RecordingEndedTask.WaitAsync(recordingTimeout);

		// Act
		await InvokeOnMainThreadAsync(() => Task.WhenAll(speech.StopListenAsync(), speech.StopListenAsync()));
		await InvokeOnMainThreadAsync(() => speech.StopListenAsync());

		// Assert
		Assert.Contains(lastWordOfTheRecording, Assert.Single(events.Results).Text, StringComparison.OrdinalIgnoreCase);
		Assert.Null(GetRecognizer(speech));

		await speech.DisposeAsync();
	}

	[Fact]
	public async Task DisposeAsyncWhileListeningReportsTheTextBeforeItCompletes()
	{
		// Arrange
		var speech = CreateSpeech();
		var events = new SpeechEventRecorder(speech);
		using var microphone = await StartListeningToTheRecordingAsync(speech, isOnMainThread: true);
		await microphone.RecordingEndedTask.WaitAsync(recordingTimeout);

		// Act
		await InvokeOnMainThreadAsync(() => speech.DisposeAsync().AsTask());

		// Assert
		Assert.Contains(lastWordOfTheRecording, Assert.Single(events.Results).Text, StringComparison.OrdinalIgnoreCase);
		Assert.Null(GetRecognizer(speech));
	}

	// RecognizeAsyncStop blocks its thread until the phrase ends, which would freeze the app while someone still speaks
	[Fact]
	public async Task StopListenAsyncInTheMiddleOfAPhraseReportsThePhraseWithoutBlockingTheMainThread()
	{
		// Arrange
		var speech = CreateSpeech();
		var events = new SpeechEventRecorder(speech);
		using var microphone = await StartListeningToTheRecordingAsync(speech, isOnMainThread: true);
		await AssertionExtensions.AssertEventually(() => speech.CurrentState is SpeechToTextState.Listening, (int)recordingTimeout.TotalMilliseconds, 10, "The engine did not hear the recording.");

		// Act
		var (stopTask, stopCallDuration) = await InvokeOnMainThreadAsync(() =>
		{
			var stopwatch = System.Diagnostics.Stopwatch.StartNew();
			var task = speech.StopListenAsync();
			return (task, stopwatch.Elapsed);
		});
		var stateAfterTheStopCall = speech.CurrentState;
		await stopTask;

		// Assert
		Assert.True(stopCallDuration < TimeSpan.FromSeconds(1), $"StopListenAsync blocked the main thread for {stopCallDuration}.");
		Assert.Equal(SpeechToTextState.Stopped, stateAfterTheStopCall);
		Assert.Contains(lastWordOfTheRecording, Assert.Single(events.Results).Text, StringComparison.OrdinalIgnoreCase);
		Assert.Single(events.Entries, "StateChanged:Stopped");

		await speech.DisposeAsync();
	}

	// An engine that never started to recognize stands for one that never raises RecognizeCompleted
	[Fact]
	public async Task StopListenAsyncReleasesAnEngineThatNeverCompletes()
	{
		// Arrange
		var speech = CreateSpeech();
		var events = new SpeechEventRecorder(speech);
		SpeechInternals.SetField(speech, "offlineSpeechRecognizer", CreateIdleEngineOrSkip());
		SpeechInternals.SetField(speech, "sessionCompletedSource", new TaskCompletionSource());

		// Act
		await InvokeOnMainThreadAsync(() => speech.StopListenAsync()).WaitAsync(TimeSpan.FromSeconds(15));

		// Assert
		Assert.Null(GetRecognizer(speech));
		Assert.Empty(events.Entries);

		await speech.DisposeAsync();
	}

	[Fact]
	public async Task StopListenAsyncCanceledWhileItWaitsReleasesTheEngineAndThrows()
	{
		// Arrange
		var speech = CreateSpeech();
		SpeechInternals.SetField(speech, "offlineSpeechRecognizer", CreateIdleEngineOrSkip());
		SpeechInternals.SetField(speech, "sessionCompletedSource", new TaskCompletionSource());
		using var cancellation = new CancellationTokenSource();

		// Act
		var stopTask = speech.StopListenAsync(cancellation.Token);
		await cancellation.CancelAsync();
		var exception = await Record.ExceptionAsync(() => stopTask.WaitAsync(promptStopTimeout));

		// Assert
		Assert.IsType<OperationCanceledException>(exception, exactMatch: false);
		Assert.Null(GetRecognizer(speech));
		Assert.Equal(SpeechToTextState.Stopped, speech.CurrentState);

		await speech.DisposeAsync();
	}

	[Fact]
	public async Task StartListenAsyncWhileTheStoppedEngineFinishesReplacesItsSession()
	{
		// Arrange
		Skip.IfNot(CanListenInEnglish(), "Needs a System.Speech recognizer for English (the toolkit's en-US engine) and a default audio input (a microphone).");
		SkipWhenListeningWouldAskForMicrophoneAccess();
		var speech = CreateSpeech();
		var events = new SpeechEventRecorder(speech);
		using var microphone = await StartListeningToTheRecordingAsync(speech, isOnMainThread: true);
		await microphone.RecordingEndedTask.WaitAsync(recordingTimeout);
		var stoppedEngine = GetRecognizer(speech);

		// Act
		await InvokeOnMainThreadAsync(async () =>
		{
			var stopTask = speech.StopListenAsync();
			await speech.StartListenAsync(DefaultOptions);
			await stopTask;
		}).WaitAsync(promptStopTimeout);

		// Assert
		var newEngine = Assert.IsType<SpeechRecognitionEngine>(GetRecognizer(speech));
		Assert.NotSame(stoppedEngine, newEngine);
		Assert.Empty(events.Results);

		// Act
		await InvokeOnMainThreadAsync(() => speech.StopListenAsync());

		// Assert
		Assert.DoesNotContain(lastWordOfTheRecording, Assert.Single(events.Results).Text, StringComparison.OrdinalIgnoreCase);
		Assert.Null(GetRecognizer(speech));

		await speech.DisposeAsync();
	}

	// Disposing the replaced engine waits until its phrase ends, which would freeze the app when the start does it on the main thread
	[Fact]
	public async Task StartListenAsyncInTheMiddleOfAStoppedPhraseDoesNotBlockTheMainThread()
	{
		// Arrange
		Skip.IfNot(CanListenInEnglish(), "Needs a System.Speech recognizer for English (the toolkit's en-US engine) and a default audio input (a microphone).");
		SkipWhenListeningWouldAskForMicrophoneAccess();
		var speech = CreateSpeech();
		var events = new SpeechEventRecorder(speech);
		using var microphone = await StartListeningToTheRecordingAsync(speech, isOnMainThread: true);
		await AssertionExtensions.AssertEventually(() => speech.CurrentState is SpeechToTextState.Listening, (int)recordingTimeout.TotalMilliseconds, 10, "The engine did not hear the recording.");
		var stoppedEngine = Assert.IsType<SpeechRecognitionEngine>(GetRecognizer(speech));

		// Act
		var (stopTask, didTheStopStillWait, startTask, startCallDuration) = await InvokeOnMainThreadAsync(async () =>
		{
			var stop = speech.StopListenAsync();
			await Task.Delay(100);
			var isStopWaiting = !stop.IsCompleted;
			var stopwatch = System.Diagnostics.Stopwatch.StartNew();
			var start = speech.StartListenAsync(DefaultOptions);
			return (stop, isStopWaiting, start, stopwatch.Elapsed);
		});
		await startTask;
		await stopTask.WaitAsync(recordingTimeout);

		// Assert
		Assert.True(didTheStopStillWait, "The phrase ended before the start, so nothing could have blocked it.");
		Assert.True(startCallDuration < TimeSpan.FromSeconds(1), $"StartListenAsync blocked the main thread for {startCallDuration}.");
		Assert.IsType<SpeechRecognitionEngine>(GetRecognizer(speech));
		Assert.NotSame(stoppedEngine, GetRecognizer(speech));
		Assert.Empty(events.Results);
		Assert.Throws<ObjectDisposedException>(() => stoppedEngine.RecognizeAsyncStop());

		await speech.DisposeAsync();
	}

	[Fact]
	public async Task StartListenAsyncFromTheCompletedHandlerOfAStopKeepsTheNewSession()
	{
		// Arrange
		Skip.IfNot(CanListenInEnglish(), "Needs a System.Speech recognizer for English (the toolkit's en-US engine) and a default audio input (a microphone).");
		SkipWhenListeningWouldAskForMicrophoneAccess();
		var speech = CreateSpeech();
		var restartedSource = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
		EventHandler<SpeechToTextRecognitionResultCompletedEventArgs> restart = (_, _) => restartedSource.TrySetResult(speech.StartListenAsync(DefaultOptions));
		using var microphone = await StartListeningToTheRecordingAsync(speech, isOnMainThread: true);
		var stoppedEngine = GetRecognizer(speech);
		speech.RecognitionResultCompleted += restart;

		// Act
		await InvokeOnMainThreadAsync(() => speech.StopListenAsync()).WaitAsync(promptStopTimeout);
		await await restartedSource.Task.WaitAsync(promptStopTimeout);

		// Assert
		var newEngine = Assert.IsType<SpeechRecognitionEngine>(GetRecognizer(speech));
		Assert.NotSame(stoppedEngine, newEngine);

		speech.RecognitionResultCompleted -= restart;
		await speech.DisposeAsync();
		Assert.Null(GetRecognizer(speech));
	}

	static async Task<RecordedMicrophoneStream> StartListeningToTheRecordingAsync(ISpeechToText speech, bool isOnMainThread)
	{
		CreateIdleEngineOrSkip().Dispose();
		await using var recording = await FileSystem.OpenAppPackageFileAsync("speech/short-speech-16k-mono.wav");
		using var recordingCopy = new MemoryStream();
		await recording.CopyToAsync(recordingCopy);
		var microphone = new RecordedMicrophoneStream(recordingCopy.ToArray());

		await RunAsync(isOnMainThread, () =>
		{
			SpeechInternals.Invoke(speech, "Initialize", new SpeechToTextOptions { Culture = EnglishUnitedStates, ShouldReportPartialResults = true });
			var engine = Assert.IsType<SpeechRecognitionEngine>(SpeechInternals.GetField<object>(speech, "offlineSpeechRecognizer"));
			engine.SetInputToAudioStream(microphone, new SpeechAudioFormatInfo(RecordedMicrophoneStream.SamplesPerSecond, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
			SpeechInternals.Invoke(speech, "StartRecognition", engine);
			return Task.CompletedTask;
		});

		return microphone;
	}

	static Task RunAsync(bool isOnMainThread, Func<Task> run) => isOnMainThread ? MainThread.InvokeOnMainThreadAsync(run) : Task.Run(run);

	// A microphone never ends and delivers its audio no faster than it is spoken
	sealed class RecordedMicrophoneStream(byte[] waveFile) : Stream
	{
		public const int SamplesPerSecond = 16_000;
		const int bytesPerSecond = SamplesPerSecond * 2;
		const int waveHeaderLength = 44;

		readonly System.Diagnostics.Stopwatch clock = new();
		readonly TaskCompletionSource recordingEndedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
		long position;

		public Task RecordingEndedTask => recordingEndedSource.Task;

		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => false;

		public override long Length => -1;

		public override long Position
		{
			get => 0;
			set { }
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			clock.Start();
			var recorded = waveFile.AsSpan(waveHeaderLength);
			var recordedCount = (int)Math.Clamp(recorded.Length - position, 0, count);
			buffer.AsSpan(offset, count).Clear();
			recorded.Slice((int)Math.Min(position, recorded.Length), recordedCount).CopyTo(buffer.AsSpan(offset));
			position += count;

			var delay = TimeSpan.FromSeconds((double)position / bytesPerSecond) - clock.Elapsed;
			if (delay > TimeSpan.Zero)
			{
				Thread.Sleep(delay);
			}

			if (position >= recorded.Length)
			{
				recordingEndedSource.TrySetResult();
			}

			return count;
		}

		public override long Seek(long offset, SeekOrigin origin) => 0;

		public override void Flush()
		{
		}

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}
}
