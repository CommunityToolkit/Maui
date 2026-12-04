using System.Runtime.CompilerServices;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.Core;

static class MetadataArtworkLoader
{
	// Two loads can read the same artwork stream at once (a load of the media and a change of the artwork, or Now Playing and the poster on
	// iOS): each one moves the position of the stream, so the reads of one stream run one after the other. The reads of different streams do
	// not wait for each other: a slow stream must not hold up the artwork of another MediaElement.
	static readonly ConditionalWeakTable<Stream, SemaphoreSlim> streamReadLocks = new();

	static SemaphoreSlim GetReadLock(Stream stream) => streamReadLocks.GetValue(stream, static _ => new SemaphoreSlim(1, 1));

	/// <summary>
	/// Whether <paramref name="artworkStream"/> is the stream that <paramref name="source"/> plays: the player reads that stream itself, so the
	/// artwork must not move its position.
	/// </summary>
	public static bool IsStreamOfTheSource(Stream artworkStream, MediaSource? source) =>
		source is StreamMediaSource { Stream: Stream sourceStream } && ReferenceEquals(sourceStream, artworkStream);

	/// <summary>
	/// Waits until no artwork read of <paramref name="stream"/> is in progress. A source update calls it before it gives the stream to the player,
	/// so that the player and an artwork read that started before never read the stream at the same time.
	/// </summary>
	public static async Task WaitForArtworkReadsAsync(Stream stream, CancellationToken token)
	{
		var readLock = GetReadLock(stream);
		await readLock.WaitAsync(token).ConfigureAwait(false);
		readLock.Release();
	}

	/// <summary>
	/// Reads the whole artwork stream: from its start when it can seek, leaving its position as it was, else from its position to its end.
	/// </summary>
	/// <param name="stream">The artwork stream.</param>
	/// <param name="isStreamOfTheSource">
	/// Asked once no other read of the stream is in progress: a source update can have given the stream to the player while this read waited,
	/// and then the stream is not read.
	/// </param>
	/// <param name="token">Cancels the read.</param>
	/// <returns>The bytes, or <see langword="null"/> when the stream has become the one the player reads.</returns>
	public static async Task<byte[]?> ReadStreamAsync(Stream stream, Func<bool> isStreamOfTheSource, CancellationToken token)
	{
		var readLock = GetReadLock(stream);
		await readLock.WaitAsync(token).ConfigureAwait(false);
		try
		{
			if (isStreamOfTheSource())
			{
				return null;
			}

			var position = stream.CanSeek ? stream.Position : 0;
			try
			{
				if (stream.CanSeek)
				{
					stream.Position = 0;
				}

				using var memoryStream = new MemoryStream();
				await stream.CopyToAsync(memoryStream, token).ConfigureAwait(false);
				return memoryStream.ToArray();
			}
			finally
			{
				if (stream.CanSeek)
				{
					stream.Position = position;
				}
			}
		}
		finally
		{
			readLock.Release();
		}
	}

	/// <summary>
	/// Downloads the artwork with the <see cref="UriMediaSource.HttpHeaders"/> of its source, as the player sends them for <see cref="MediaElement.Source"/>.
	/// </summary>
	/// <returns>The body.</returns>
	/// <exception cref="InvalidOperationException">A header cannot be sent (its name is empty or not valid).</exception>
	/// <exception cref="HttpRequestException">The server does not answer with a success status, or its answer has no body.</exception>
	public static async Task<byte[]> DownloadAsync(HttpClient client, Uri uri, IEnumerable<KeyValuePair<string, string>> httpHeaders, CancellationToken token)
	{
		using var request = new HttpRequestMessage(HttpMethod.Get, uri);
		AddHttpHeaders(request, httpHeaders);

		// The whole body is read before this returns, so HttpClient.Timeout also ends a server that stalls halfway: the media waits for the artwork
		using var response = await client.SendAsync(request, HttpCompletionOption.ResponseContentRead, token).ConfigureAwait(false);

		// The callers log the failure, as they log artwork that cannot be loaded for any other reason
		response.EnsureSuccessStatusCode();

		var data = await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
		return data.Length > 0 ? data : throw new HttpRequestException($"The response from {uri} has no body.", null, response.StatusCode);
	}

	/// <summary>
	/// Adds the <see cref="UriMediaSource.HttpHeaders"/> of an artwork source to a request.
	/// </summary>
	/// <exception cref="InvalidOperationException">A header cannot be sent (its name is empty or not valid).</exception>
	public static void AddHttpHeaders(HttpRequestMessage request, IEnumerable<KeyValuePair<string, string>> httpHeaders)
	{
		foreach (var (name, value) in httpHeaders)
		{
			// Same message as the Windows player gives for a header of Source that it cannot send
			if (string.IsNullOrWhiteSpace(name) || !request.Headers.TryAddWithoutValidation(name, value))
			{
				throw new InvalidOperationException($"Failed to append HTTP header '{name}'. The header name may be empty or contain invalid characters.");
			}
		}
	}
}