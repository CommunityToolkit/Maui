using System.Diagnostics;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Media.Services;

namespace CommunityToolkit.Maui.Views;

/// <summary>
/// Represents a source, loaded from a <see cref="System.IO.Stream"/>, that can be played by <see cref="MediaElement"/>.
/// </summary>
public sealed partial class StreamMediaSource : MediaSource
{
	readonly Lock bytesLock = new();

	// The artwork of every media that uses this source is read once: a stream that cannot seek gives its contents only once
	Task<byte[]>? bytesTask;

	/// <summary>
	/// Backing store for the <see cref="Stream"/> property.
	/// </summary>
	public static readonly BindableProperty StreamProperty
		= BindableProperty.Create(nameof(Stream), typeof(Stream), typeof(StreamMediaSource), propertyChanged: OnStreamMediaSourceChanged);

	/// <summary>
	/// Gets or sets the stream to use as a media source.
	/// This is a bindable property.
	/// </summary>
	/// <remarks>
	/// <para>
	/// On iOS, Mac Catalyst and Windows the stream must support seeking (<see cref="System.IO.Stream.CanSeek"/>): a stream that cannot seek is not
	/// supported there, and the media fails to open (<see cref="MediaElement.MediaFailed"/>).
	/// </para>
	/// <para>
	/// On Android a stream that cannot seek is read once, from its start: the media cannot be sought outside of what the player holds, looped or
	/// played again after <see cref="MediaElement.Stop"/>, and a seek that needs another part of the stream raises
	/// <see cref="MediaElement.MediaFailed"/>.
	/// </para>
	/// </remarks>
	public Stream? Stream
	{
		get => (Stream?)GetValue(StreamProperty);
		set => SetValue(StreamProperty, value);
	}

	/// <summary>
	/// An implicit operator to convert a <see cref="System.IO.Stream"/> value into a <see cref="StreamMediaSource"/>.
	/// </summary>
	/// <param name="stream">The stream to use as a media source.</param>
	public static implicit operator StreamMediaSource?(Stream? stream) => stream is not null ? FromStream(stream) : null;

	/// <summary>
	/// An implicit operator to convert a <see cref="StreamMediaSource"/> into a <see cref="System.IO.Stream"/> value.
	/// </summary>
	/// <param name="streamMediaSource">A <see cref="StreamMediaSource"/> instance to convert to a <see cref="System.IO.Stream"/> value.</param>
	public static implicit operator Stream?(StreamMediaSource? streamMediaSource) => streamMediaSource?.Stream;


	/// <inheritdoc/>
	public override string ToString() => $"Stream: {Stream?.GetType().Name ?? "null"}";

	/// <summary>
	/// Gets the whole contents of <see cref="Stream"/>, for the artwork of a <see cref="MediaElement"/>. A read that failed is tried again.
	/// </summary>
	internal Task<byte[]> GetOrReadBytesAsync()
	{
		lock (bytesLock)
		{
			if (bytesTask is null or { IsCompleted: true, IsCompletedSuccessfully: false })
			{
				// Off the UI thread, which loads artwork: a file or a download can be behind the stream
				bytesTask = Stream is Stream stream ? Task.Run(() => MetadataArtworkLoader.ReadStreamAsync(stream)) : Task.FromResult<byte[]>([]);

				WaitForReadToEndAsync(bytesTask).SafeFireAndForget(static exception => Trace.WriteLine(exception));
			}

			return bytesTask;
		}
	}

	static async Task WaitForReadToEndAsync(Task readTask)
	{
		try
		{
			await readTask.ConfigureAwait(false);
		}
		catch (Exception)
		{
			// Every load can stop waiting before the read fails; a load that still waits reports the failure.
			// Not left to SafeFireAndForget, which can't catch it on iOS when this library is built in Debug (dotnet/runtime#137632)
		}
	}

	static void OnStreamMediaSourceChanged(BindableObject bindable, object oldValue, object newValue)
	{
		var streamMediaSource = (StreamMediaSource)bindable;
		lock (streamMediaSource.bytesLock)
		{
			streamMediaSource.bytesTask = null;
		}

		streamMediaSource.OnSourceChanged();
	}
}