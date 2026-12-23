namespace CommunityToolkit.Maui.Media;

/// <summary>
/// Names the file extension of an audio container from the first bytes of its data.
/// A stream has no file name, so the extension of the temporary file is a hint for the platform decoders on iOS and Mac Catalyst.
/// </summary>
static class AudioFileExtension
{
	// The longest signature below ends at byte 12 ("ftyp" at 4..7, "WAVE" at 8..11)
	public const int HeaderLength = 12;

	public static string GetFromHeader(ReadOnlySpan<byte> header)
	{
		if (StartsWith(header, 0, "RIFF"u8) && StartsWith(header, 8, "WAVE"u8))
		{
			return ".wav";
		}

		if (StartsWith(header, 4, "ftyp"u8))
		{
			return ".m4a";
		}

		if (StartsWith(header, 0, "caff"u8))
		{
			return ".caf";
		}

		if (StartsWith(header, 0, "FORM"u8) && (StartsWith(header, 8, "AIFF"u8) || StartsWith(header, 8, "AIFC"u8)))
		{
			return ".aiff";
		}

		if (StartsWith(header, 0, "fLaC"u8))
		{
			return ".flac";
		}

		if (StartsWith(header, 0, "OggS"u8))
		{
			return ".ogg";
		}

		// An ID3 tag, or the 11-bit frame sync of an MPEG audio frame without a tag (an ADTS AAC frame has layer bits 00, so it is checked first)
		if (StartsWith(header, 0, "ID3"u8))
		{
			return ".mp3";
		}

		if (header.Length >= 2 && header[0] is 0xFF && (header[1] & 0xF6) is 0xF0)
		{
			return ".aac";
		}

		if (header.Length >= 2 && header[0] is 0xFF && (header[1] & 0xE0) is 0xE0)
		{
			return ".mp3";
		}

		return ".audio";
	}

	static bool StartsWith(ReadOnlySpan<byte> header, int offset, ReadOnlySpan<byte> signature) =>
		header.Length >= offset + signature.Length && header.Slice(offset, signature.Length).SequenceEqual(signature);
}