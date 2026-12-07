namespace CommunityToolkit.Maui.Core;

/// <summary>
/// <see cref="Exception"/> that can be thrown when the <see cref="ICameraView"/> implementation
/// experiences a critical error.
/// </summary>
public class CameraException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="CameraException"/> class with a message that describes the error.</summary>
	/// <param name="message">The specific error message indicating what error has occurred.</param>
	public CameraException(string message) : base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="CameraException"/> class with a message and the exception that caused the error.</summary>
	/// <param name="message">The specific error message indicating what error has occurred.</param>
	/// <param name="innerException">The exception that caused this error, or <see langword="null"/>. Available as <see cref="Exception.InnerException"/>.</param>
	public CameraException(string message, Exception? innerException) : base(message, innerException)
	{
	}
}
