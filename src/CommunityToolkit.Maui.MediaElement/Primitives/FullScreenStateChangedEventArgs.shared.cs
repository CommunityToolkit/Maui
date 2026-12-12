namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Provides data for the <see cref="IMediaElement.FullScreenStateChanged"/> event.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="FullScreenStateChangedEventArgs"/> class.
/// </remarks>
/// <param name="previousState">The value of <see cref="IMediaElement.FullScreenState"/> before the change.</param>
/// <param name="newState">The value of <see cref="IMediaElement.FullScreenState"/> after the change.</param>
public sealed class FullScreenStateChangedEventArgs(MediaElementScreenState previousState, MediaElementScreenState newState) : EventArgs
{
	/// <summary>
	/// Gets the value of <see cref="IMediaElement.FullScreenState"/> before the change.
	/// </summary>
	public MediaElementScreenState PreviousState { get; } = previousState;

	/// <summary>
	/// Gets the value of <see cref="IMediaElement.FullScreenState"/> after the change. <see cref="IMediaElement.FullScreenState"/> already has this
	/// value when the event is raised.
	/// </summary>
	public MediaElementScreenState NewState { get; } = newState;
}