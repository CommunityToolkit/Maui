namespace CommunityToolkit.Maui.Media;

/// <summary>
/// Opens the first audio track of a stream with the platform codecs, so that unsupported audio fails before a recognition session starts.
/// </summary>
static class AudioFileDecoder
{
	public static async Task<PreparedAudioDecoder> PrepareAsync(System.IO.Stream stream, CancellationToken cancellationToken)
	{
		if (stream.CanSeek)
		{
			return await Task.Run(() => PreparedAudioDecoder.Create(stream, temporaryFile: null), cancellationToken).ConfigureAwait(false);
		}

		// MediaExtractor reads by position, so a stream that cannot seek is copied to a temporary file first
		var temporaryFilePath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.audio");
		var temporaryFile = new FileStream(temporaryFilePath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose | FileOptions.Asynchronous);

		try
		{
			await stream.CopyToAsync(temporaryFile, cancellationToken).ConfigureAwait(false);
			return await Task.Run(() => PreparedAudioDecoder.Create(temporaryFile, temporaryFile), cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			await temporaryFile.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}
}