namespace CommunityToolkit.Maui.Media;

/// <summary>
/// The failure rule of <see cref="ISpeechToText.RecognizeAsync"/>: only a usage error and the caller's cancellation end it with an exception.
/// </summary>
static class StreamRecognitionFailure
{
	public static bool IsReturnedAsFailedResult(Exception exception, CancellationToken cancellationToken) =>
		exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested;
}
