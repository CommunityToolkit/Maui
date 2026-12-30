using System.Globalization;
using System.Runtime.Versioning;
using Microsoft.Maui.ApplicationModel;

namespace CommunityToolkit.Maui.Media;

/// <summary>
/// Converts speech to text, live from the microphone or from an audio stream.
/// </summary>
public interface ISpeechToText : IAsyncDisposable
{
	/// <summary>
	/// Triggers when SpeechToText has real time updates, also while <see cref="RecognizeAsync"/> recognizes a stream (when <see cref="SpeechToTextOptions.ShouldReportPartialResults"/> is <see langword="true"/>).
	/// </summary>
	event EventHandler<SpeechToTextRecognitionResultUpdatedEventArgs> RecognitionResultUpdated;

	/// <summary>
	/// Triggers when SpeechToText has completed. <see cref="RecognizeAsync"/> does not raise it: its final text is the result of the returned <see cref="Task"/>.
	/// </summary>
	event EventHandler<SpeechToTextRecognitionResultCompletedEventArgs> RecognitionResultCompleted;

	/// <summary>
	/// Triggers when <see cref="CurrentState"/> has changed
	/// </summary>
	event EventHandler<SpeechToTextStateChangedEventArgs> StateChanged;

	/// <summary>
	/// Current listening state
	/// </summary>
	SpeechToTextState CurrentState { get; }

	/// <summary>
	/// Starts the SpeechToText service
	/// </summary>
	/// <remarks>
	/// Real time speech recognition results will be surfaced via <see cref="RecognitionResultUpdated"/> and <see cref="RecognitionResultCompleted"/>
	/// </remarks>
	/// <param name="options">The <see cref="SpeechToTextOptions"/> used to customize how the speech will be detected and converted to text.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that provides the ability to cancel the starting process. Note that listening has started then you can only stop listening by calling <see cref="StopListenAsync"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown by the call itself, before a <see cref="Task"/> exists, when <paramref name="options"/> is null. This check comes before the check of <paramref name="cancellationToken"/>.</exception>
	/// <exception cref="InvalidOperationException">A stream is being recognized with <see cref="RecognizeAsync"/> (the <see cref="Task"/> faults).</exception>
	/// <exception cref="NotSupportedException">On Windows, for <see cref="OfflineSpeechToText"/> only: the app is trimmed and its project file does not set <c>BuiltInComInteropSupport</c> to <see langword="true"/> (the <see cref="Task"/> faults). NativeAOT does not support built-in COM.</exception>
	Task StartListenAsync(SpeechToTextOptions options, CancellationToken cancellationToken = default);

	/// <summary>
	/// Stops the SpeechToText service
	/// </summary>
	/// <remarks>
	/// Speech recognition results will be surfaced via <see cref="RecognitionResultCompleted"/>.
	/// The event can be raised before or after the returned <see cref="Task"/> completes, so keep its handler attached, and start no new session, until it is raised: the result of a session that a new one replaces is not reported.
	/// On Windows, <see cref="OfflineSpeechToText"/> raises it before the <see cref="Task"/> completes. If someone is still speaking, it listens until the phrase ends, which can take several seconds, and canceling <paramref name="cancellationToken"/> does not shorten this. A session that was started on the main thread raises it there, so do not block the main thread on the <see cref="Task"/>.
	/// </remarks>
	/// <param name="cancellationToken"><see cref="CancellationToken"/></param>
	Task StopListenAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Recognizes the speech in an audio stream, such as an audio file, and returns the recognized text.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The stream holds an audio file, for example WAV, M4A (AAC) or MP3: each platform decodes it with its own codecs.
	/// A seekable stream is read from its start, and the stream is not disposed.
	/// </para>
	/// <para>
	/// When <see cref="SpeechToTextOptions.ShouldReportPartialResults"/> is <see langword="true"/>, <see cref="RecognitionResultUpdated"/> reports the text recognized so far.
	/// The final text is the result of the returned <see cref="Task"/>; <see cref="RecognitionResultCompleted"/> is not raised.
	/// <see cref="RecognitionResultUpdated"/> can be raised on a background thread (on Windows, a thread-pool thread), so update the UI through <see cref="MainThread"/>.
	/// <see cref="SpeechToTextOptions.AutoStopSilenceTimeout"/> applies to <see cref="StartListenAsync"/> only: the whole stream is recognized.
	/// <see cref="CurrentState"/> stays <see cref="SpeechToTextState.Stopped"/> and <see cref="StateChanged"/> is not raised.
	/// <see cref="StopListenAsync"/> does not stop the recognition; cancel <paramref name="cancellationToken"/> instead.
	/// </para>
	/// <para>
	/// Android requires Android 13 (API 33) or later, and Android 14 (API 34) or later for offline recognition.
	/// Called through <see cref="ISpeechToText"/>, the platform compatibility analyzer (CA1416) checks Android 13 only, also for <see cref="OfflineSpeechToText.Default"/>, so guard an offline call with <c>OperatingSystem.IsAndroidVersionAtLeast(34)</c>.
	/// The app must hold the <c>RECORD_AUDIO</c> permission although no microphone is used, and list the <c>android.speech.RecognitionService</c> intent in the <c>&lt;queries&gt;</c> of its manifest.
	/// Called right after <see cref="StopListenAsync"/>, this method first waits up to 10 seconds for the stopped session's result.
	/// The default Android recognizer can send the audio to a server; use the offline implementation to keep it on the device.
	/// On Android the implementation keeps the recognizers of its recent calls (at most two), and with them the system's connection to the recognition service, until its next session is in progress, <see cref="IAsyncDisposable.DisposeAsync"/>, or about 15 seconds after the call when no session or stream of the instance is active then. A <see cref="IAsyncDisposable.DisposeAsync"/> that runs during the call releases the recognizer up to that long after the call ends.
	/// Offline recognition needs a culture that the device lists as an on-device language, for example en-US, as <see cref="StartListenAsync"/> does; online recognition passes the culture to the recognition service, which can fall back to another language instead of failing for an unsupported culture.
	/// Online recognition feeds the audio at about four times real time, so it takes at least a quarter as long as the audio. Offline recognition feeds the audio to the on-device service at about real time, so it takes about as long as the audio, because the service drops audio it has already read when it ends a segment at a pause.
	/// The download of an offline language can wait for the user's consent: only <paramref name="cancellationToken"/> limits it.
	/// </para>
	/// <para>
	/// iOS and Mac Catalyst require the speech recognition authorization (<c>NSSpeechRecognitionUsageDescription</c>).
	/// No microphone permission is needed.
	/// The recognizer maps a culture to a supported locale, for example en to en-US; a culture it cannot map fails with <see cref="NotSupportedException"/>.
	/// <see cref="SpeechToText"/> may send the audio to Apple's servers, which limit the requests per device and per app and stop after one minute of audio while still reporting the shortened transcript as complete.
	/// So <see cref="SpeechToText"/> returns a failed result with <see cref="FeatureNotSupportedException"/> for audio longer than one minute, before any request: split longer audio, or use <see cref="OfflineSpeechToText"/>.
	/// </para>
	/// <para>
	/// Windows recognizes the stream with System.Speech for both implementations. It needs no microphone permission.
	/// System.Speech uses only the desktop speech recognizers installed on the PC, which exist for a few languages (en-US, en-GB, de-DE, es-ES, fr-FR, ja-JP, zh-CN and zh-TW), not the recognizers of the Windows speech language packs.
	/// A <see cref="SpeechToTextOptions.Culture"/> with the same language as an installed recognizer falls back to it (en-AU to en-US).
	/// Desktop dictation is less accurate than speech recognition on Android, iOS and Mac Catalyst, and the desktop recognizers belong to Windows Speech Recognition, which Microsoft has deprecated.
	/// Trimmed apps must set <c>BuiltInComInteropSupport</c> to <see langword="true"/>, otherwise the result fails with <see cref="NotSupportedException"/>; NativeAOT does not support it.
	/// </para>
	/// <para>
	/// The <see cref="SpeechToTextResult.Exception"/> of a failed result is:
	/// <list type="bullet">
	/// <item><description><see cref="FeatureNotSupportedException"/> when the device or its operating system cannot recognize speech from a stream: below Android 13, or an Android device without a speech recognition service; for <see cref="OfflineSpeechToText"/>, below Android 14 or without on-device recognition (on iOS and Mac Catalyst, for the culture); for <see cref="SpeechToText"/> on iOS and Mac Catalyst, audio longer than one minute; or an Android recognition service that did not read or recognize the whole stream.</description></item>
	/// <item><description><see cref="NotSupportedException"/> when the audio format or the culture is not supported (online recognition on Android can fall back to another language instead), the platform does not support speech recognition, built-in COM interop is off on Windows, or the <see cref="ISpeechToText"/> implementation does not implement <see cref="RecognizeAsync"/>.</description></item>
	/// <item><description><see cref="PermissionException"/> for a missing permission (Android <c>RECORD_AUDIO</c>, the iOS and Mac Catalyst speech recognition authorization).</description></item>
	/// <item><description><see cref="TimeoutException"/> when the Android recognition service stops responding.</description></item>
	/// <item><description><see cref="InvalidOperationException"/>, for example when the iOS or Mac Catalyst recognizer is not available right now (such as without a network).</description></item>
	/// <item><description>Otherwise, the exception of the failure, for example an <see cref="System.IO.IOException"/> while reading the stream, or the platform's error from the recognition service.</description></item>
	/// </list>
	/// </para>
	/// </remarks>
	/// <param name="stream">The audio stream to recognize.</param>
	/// <param name="options">The <see cref="SpeechToTextOptions"/> used to customize how the speech will be detected and converted to text.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the recognition.</param>
	/// <returns>
	/// A <see cref="SpeechToTextResult"/> with the recognized text, or a failed result whose <see cref="SpeechToTextResult.Exception"/> says why: the method throws only <see cref="ArgumentNullException"/> for a null argument, <see cref="InvalidOperationException"/> while the instance is listening or already recognizing another stream, and <see cref="OperationCanceledException"/> when <paramref name="cancellationToken"/> is canceled; every other failure is a failed result.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown by the call itself, before a <see cref="Task"/> exists, when <paramref name="stream"/> or <paramref name="options"/> is null.</exception>
	/// <exception cref="InvalidOperationException">The instance is listening, or it is already recognizing another stream (the returned <see cref="Task"/> faults). <see cref="StartListenAsync"/> also throws it while a stream is being recognized.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled (the returned <see cref="Task"/> is canceled).</exception>
#if ANDROID
	[SupportedOSPlatform("android33.0")]
#endif
	Task<SpeechToTextResult> RecognizeAsync(Stream stream, SpeechToTextOptions options, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(stream);
		ArgumentNullException.ThrowIfNull(options);

		if (cancellationToken.IsCancellationRequested)
		{
			return Task.FromCanceled<SpeechToTextResult>(cancellationToken);
		}

		// A default implementation keeps the implementations of ISpeechToText written before RecognizeAsync existed compiling
		return Task.FromResult(SpeechToTextResult.Failed(new NotSupportedException($"{GetType().FullName} does not implement {nameof(RecognizeAsync)}")));
	}

	/// <summary>
	/// Asks the user for the permissions that speech to text needs.
	/// </summary>
	/// <remarks>
	/// Call this before <see cref="StartListenAsync"/>, and before <see cref="RecognizeAsync"/>, which never asks for a permission itself.
	/// On Android it asks for the microphone permission (<c>RECORD_AUDIO</c>), which <see cref="RecognizeAsync"/> also needs although it uses no microphone.
	/// On iOS and Mac Catalyst it asks only for the speech recognition authorization, not for the microphone permission: before <see cref="StartListenAsync"/>, also request <see cref="Permissions.Microphone"/>.
	/// On Windows, <see cref="RecognizeAsync"/> needs no permission.
	/// </remarks>
	/// <param name="cancellationToken"><see cref="CancellationToken"/></param>
	/// <returns><see langword="true"/> if the permissions were granted.</returns>
	Task<bool> RequestPermissions(CancellationToken cancellationToken = default);
}