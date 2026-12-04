using System.Buffers.Binary;

namespace CommunityToolkit.Maui.Media;

/// <summary>
/// Finds the PCM samples of a WAV file. System.Speech's own WAV parser rejects the files that Windows' MediaTranscoder writes
/// (FormatException from SpAudioStreamWrapper.GetStreamOffsets), so Windows hands System.Speech the samples with an explicit format.
/// </summary>
static class WaveFilePcmData
{
	const ushort pcmFormatTag = 1;
	const ushort extensibleFormatTag = 0xFFFE;

	// The bytes of the 'fmt ' chunk up to and including wBitsPerSample
	const int formatFieldsLength = 16;

	// Returns where the samples of the 'data' chunk start and how many bytes they take, once the 'fmt ' chunk is the expected PCM format
	public static (long Offset, long Length) GetDataRange(Stream waveStream, int expectedSampleRate, int expectedChannelCount, int expectedBitsPerSample)
	{
		Span<byte> header = stackalloc byte[12];
		if (waveStream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length
			|| !header[..4].SequenceEqual("RIFF"u8)
			|| !header[8..12].SequenceEqual("WAVE"u8))
		{
			throw new NotSupportedException("The converted audio is not a WAV file");
		}

		var hasExpectedFormat = false;
		Span<byte> chunkHeader = stackalloc byte[8];
		Span<byte> formatFields = stackalloc byte[formatFieldsLength];

		while (waveStream.ReadAtLeast(chunkHeader, chunkHeader.Length, throwOnEndOfStream: false) == chunkHeader.Length)
		{
			var chunkId = chunkHeader[..4];
			var chunkLength = BinaryPrimitives.ReadUInt32LittleEndian(chunkHeader[4..]);
			var chunkStart = waveStream.Position;

			if (chunkId.SequenceEqual("fmt "u8))
			{
				if (chunkLength < formatFieldsLength || waveStream.ReadAtLeast(formatFields, formatFields.Length, throwOnEndOfStream: false) < formatFields.Length)
				{
					throw new NotSupportedException("The format chunk of the converted audio is incomplete");
				}

				var formatTag = BinaryPrimitives.ReadUInt16LittleEndian(formatFields);
				var channelCount = BinaryPrimitives.ReadUInt16LittleEndian(formatFields[2..]);
				var sampleRate = BinaryPrimitives.ReadUInt32LittleEndian(formatFields[4..]);
				var bitsPerSample = BinaryPrimitives.ReadUInt16LittleEndian(formatFields[14..]);

				hasExpectedFormat = formatTag is pcmFormatTag or extensibleFormatTag
									&& channelCount == expectedChannelCount
									&& sampleRate == expectedSampleRate
									&& bitsPerSample == expectedBitsPerSample;
				if (!hasExpectedFormat)
				{
					throw new NotSupportedException($"The converted audio has format {formatTag}, {channelCount} channels, {sampleRate} Hz and {bitsPerSample} bits per sample");
				}
			}
			else if (chunkId.SequenceEqual("data"u8))
			{
				if (!hasExpectedFormat)
				{
					throw new NotSupportedException("The converted audio has no format chunk before its samples");
				}

				// A writer that did not know the length when it started leaves 0 or 0xFFFFFFFF: the samples then run to the end of the file
				var availableLength = waveStream.Length - chunkStart;
				var dataLength = chunkLength is 0 or uint.MaxValue || chunkLength > availableLength ? availableLength : chunkLength;
				return (chunkStart, dataLength);
			}

			// Chunks are padded to an even length
			waveStream.Position = chunkStart + chunkLength + (chunkLength & 1);
		}

		throw new NotSupportedException("The converted audio has no samples");
	}
}