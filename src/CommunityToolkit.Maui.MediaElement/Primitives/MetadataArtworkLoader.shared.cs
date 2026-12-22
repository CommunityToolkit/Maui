using System.Runtime.CompilerServices;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.Logging;

namespace CommunityToolkit.Maui.Core;

static class MetadataArtworkLoader
{
	// The media can wait for its artwork, so a stream that stalls is given up on after as long as a download is (HttpClient.Timeout)
	static readonly TimeSpan streamReadTimeout = TimeSpan.FromSeconds(100);

	// Several sources can hold the same stream (one default cover for every song): each read moves its position, so they run one after the other
	static readonly ConditionalWeakTable<Stream, SemaphoreSlim> streamReadLocks = new();

	// Shared and never disposed, as an HttpClient is meant to be used: the headers go with each request
	static readonly Lazy<HttpClient> singletonHttpClientHolder = new();

	/// <summary>
	/// Whether <paramref name="artworkStream"/> is the stream that <paramref name="source"/> plays: the player reads that stream itself, so the
	/// artwork must not move its position.
	/// </summary>
	public static bool IsStreamOfTheSource(Stream artworkStream, MediaSource? source) =>
		source is StreamMediaSource { Stream: Stream sourceStream } && ReferenceEquals(sourceStream, artworkStream);

	/// <summary>
	/// Gets the image that <paramref name="source"/> holds, which is read from its stream the first time only.
	/// </summary>
	/// <param name="source">The artwork.</param>
	/// <param name="token">Ends the wait, not the read: a later load needs the image, and a stream that cannot seek gives it once.</param>
	public static Task<byte[]> GetStreamBytesAsync(StreamMediaSource source, CancellationToken token) =>
		source.GetOrReadBytesAsync().WaitAsync(streamReadTimeout, token);

	/// <summary>
	/// Gets the image that <paramref name="source"/> holds, as <see cref="GetStreamBytesAsync"/> does, and logs why when it cannot.
	/// </summary>
	/// <returns>The image, or <see langword="null"/> when the stream cannot be read.</returns>
	public static async Task<byte[]?> GetStreamBytesOrLogFailureAsync(StreamMediaSource source, ILogger? logger)
	{
		try
		{
			// The caller can block the main thread until this ends, so no continuation may need that thread
			return await GetStreamBytesAsync(source, CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			// The exception of an app's network stream can hold its URL, secrets included, so only its message is logged
			logger?.LogWarning("Unable to load the metadata artwork from a stream: {ErrorMessage}", ex.Message);
			return null;
		}
	}

	/// <summary>
	/// Reads the whole stream: from its start when it can seek, leaving its position as it was, else from its position to its end.
	/// </summary>
	public static async Task<byte[]> ReadStreamAsync(Stream stream)
	{
		var readLock = streamReadLocks.GetValue(stream, static _ => new SemaphoreSlim(1, 1));
		await readLock.WaitAsync().ConfigureAwait(false);
		try
		{
			var position = stream.CanSeek ? stream.Position : 0;
			try
			{
				if (stream.CanSeek)
				{
					stream.Position = 0;
				}

				using var memoryStream = new MemoryStream();
				await stream.CopyToAsync(memoryStream).ConfigureAwait(false);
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

	/// <inheritdoc cref="DownloadAsync(HttpClient, Uri, IEnumerable{KeyValuePair{string, string}}, CancellationToken)"/>
	public static Task<byte[]> DownloadAsync(Uri uri, IEnumerable<KeyValuePair<string, string>> httpHeaders, CancellationToken token) =>
		DownloadAsync(singletonHttpClientHolder.Value, uri, httpHeaders, token);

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
		return data.Length > 0 ? data : throw new HttpRequestException("The response has no body.", null, response.StatusCode);
	}

	/// <summary>
	/// Adds the <see cref="UriMediaSource.HttpHeaders"/> of an artwork source to a request. A header of content, such as Content-Type, is left out.
	/// </summary>
	/// <exception cref="InvalidOperationException">A header cannot be sent (its name is empty or not valid).</exception>
	public static void AddHttpHeaders(HttpRequestMessage request, IEnumerable<KeyValuePair<string, string>> httpHeaders)
	{
		foreach (var (name, value) in httpHeaders)
		{
			// Same message as the Windows player gives for a header of Source that it cannot send
			if (string.IsNullOrWhiteSpace(name) || !(request.Headers.TryAddWithoutValidation(name, value) || IsContentHeader(name, value)))
			{
				throw new InvalidOperationException($"Failed to append HTTP header '{name}'. The header name may be empty or contain invalid characters.");
			}
		}
	}

	// A GET has no content to carry such a header, and apps that send one with Source must not lose the artwork for it
	static bool IsContentHeader(string name, string value)
	{
		using var content = new ByteArrayContent([]);
		return content.Headers.TryAddWithoutValidation(name, value);
	}
}