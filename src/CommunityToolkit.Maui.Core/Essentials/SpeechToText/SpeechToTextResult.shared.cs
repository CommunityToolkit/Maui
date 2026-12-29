using System.Diagnostics.CodeAnalysis;

namespace CommunityToolkit.Maui.Media;

/// <summary>
/// Result of the <see cref="ISpeechToText"/>
/// </summary>
public record SpeechToTextResult
{
	/// <summary>
	/// Creates the result of the <see cref="ISpeechToText"/>
	/// </summary>
	/// <param name="text">Recognition result</param>
	/// <param name="exception">Exception if operation failed</param>
	public SpeechToTextResult(string? text, Exception? exception)
	{
		if (exception is null && text is null)
		{
			throw new ArgumentNullException(nameof(text), $"{nameof(text)} cannot be null when {nameof(exception)} is null");
		}

		Text = text;
		Exception = exception;
	}

	/// <summary>
	/// Check if operation was successful.
	/// </summary>
	[MemberNotNullWhen(true, nameof(Text))]
	[MemberNotNullWhen(false, nameof(Exception))]
	public bool IsSuccessful => Exception is null;

	/// <summary>
	/// Text result from <see cref="ISpeechToText"/>
	/// </summary>
	public string? Text { get; }

	/// <summary>
	/// Exception thrown during <see cref="ISpeechToText"/>
	/// </summary>
	public Exception? Exception { get; }

	/// <summary>
	/// Throws the <see cref="Exception"/> of a failed result; does nothing when the operation was successful.
	/// </summary>
	/// <exception cref="System.Exception">The operation failed: <see cref="Exception"/> is thrown.</exception>
	[MemberNotNull(nameof(Text))]
	public void EnsureSuccess()
	{
		if (!IsSuccessful)
		{
			throw Exception;
		}
	}

	internal static SpeechToTextResult Failed(Exception exception) => new(null, exception);

	internal static SpeechToTextResult Success(string text) => new(text, null);
}