using System.Globalization;

namespace CommunityToolkit.Maui.Media;

/// <inheritdoc />
public sealed partial class OfflineSpeechToTextImplementation
{
	/// <inheritdoc />
	public SpeechToTextState CurrentState { get; } = SpeechToTextState.Stopped;

	/// <inheritdoc />
	public ValueTask DisposeAsync()
	{
		return ValueTask.CompletedTask;
	}

	Task InternalStartListening(SpeechToTextOptions options, CancellationToken token = default)
	{
		throw new NotSupportedException();
	}

	void InternalStopListening()
	{
		throw new NotSupportedException();
	}

	Task<SpeechToTextResult> InternalRecognizeAsync(Stream stream, SpeechToTextOptions options, CancellationToken cancellationToken)
	{
		throw new NotSupportedException();
	}
}