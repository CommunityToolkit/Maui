namespace CommunityToolkit.Maui.Media;

/// <summary>
/// Tracks whether an <see cref="ISpeechToText"/> instance is recognizing a stream, so that a second stream or a listening session cannot start meanwhile.
/// Android 12 and 13 run one recognition session at a time, and a listening session would receive the partial results of the stream.
/// </summary>
sealed class StreamRecognitionTracker
{
	int isRecognizingStream;

	public bool IsRecognizingStream => Volatile.Read(ref isRecognizingStream) is not 0;

	public bool TryBegin() => Interlocked.CompareExchange(ref isRecognizingStream, 1, 0) is 0;

	public void End() => Volatile.Write(ref isRecognizingStream, 0);
}