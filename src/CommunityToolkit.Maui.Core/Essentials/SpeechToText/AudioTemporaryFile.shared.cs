namespace CommunityToolkit.Maui.Media;

/// <summary>
/// Copies an audio stream to a file for the platform recognizers that read files only (iOS, Mac Catalyst and Windows).
/// </summary>
static class AudioTemporaryFile
{
	// On a Mac Catalyst app without the App Sandbox the cache folder is the user's shared ~/Library/Caches, so the toolkit's files carry a fixed prefix
	internal const string FileNamePrefix = "CommunityToolkit.Maui.SpeechToText.";

	// A seekable stream is copied from its start, as Android reads it
	public static async Task<string> CreateFromStreamAsync(Stream stream, string directory, CancellationToken cancellationToken)
	{
		if (stream.CanSeek)
		{
			stream.Position = 0;
		}

		var header = new byte[AudioFileExtension.HeaderLength];
		var headerLength = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);

		var path = Path.Combine(directory, $"{FileNamePrefix}{Guid.NewGuid():N}{AudioFileExtension.GetFromHeader(header.AsSpan(0, headerLength))}");
		var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous);

		try
		{
			await file.WriteAsync(header.AsMemory(0, headerLength), cancellationToken).ConfigureAwait(false);
			await stream.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
			await file.DisposeAsync().ConfigureAwait(false);
			return path;
		}
		catch
		{
			await file.DisposeAsync().ConfigureAwait(false);
			Delete(path);
			throw;
		}
	}

	public static void Delete(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch (IOException)
		{
			// Cleanup is best effort: a file that another handle still holds cannot be deleted yet, and that must not replace the recognition's result or exception
		}
		catch (UnauthorizedAccessException)
		{
		}
	}
}