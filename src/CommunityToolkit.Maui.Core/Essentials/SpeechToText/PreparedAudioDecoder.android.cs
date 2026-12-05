using Android.Media;

namespace CommunityToolkit.Maui.Media;

/// <summary>
/// A started decoder for the first audio track of a stream. Decodes it into 16 kHz mono 16-bit PCM.
/// </summary>
sealed class PreparedAudioDecoder : IDisposable
{
	static readonly long dequeueTimeoutInMicroseconds = (long)TimeSpan.FromMilliseconds(10).TotalMicroseconds;

	readonly MediaExtractor extractor;
	readonly StreamMediaDataSource dataSource;
	readonly MediaCodec codec;
	readonly FileStream? temporaryFile;

	byte[] decodedPcmBuffer = new byte[16 * 1024];
	bool isDisposed;

	PreparedAudioDecoder(MediaExtractor extractor, StreamMediaDataSource dataSource, MediaCodec codec, FileStream? temporaryFile)
	{
		this.extractor = extractor;
		this.dataSource = dataSource;
		this.codec = codec;
		this.temporaryFile = temporaryFile;
	}

	// The caller owns a seekable stream. The decoder owns the temporary file that it was given.
	public static PreparedAudioDecoder Create(System.IO.Stream seekableStream, FileStream? temporaryFile)
	{
		var extractor = new MediaExtractor();
		var dataSource = new StreamMediaDataSource(seekableStream);
		MediaCodec? codec = null;

		try
		{
			extractor.SetDataSource(dataSource);
			using var trackFormat = SelectAudioTrack(extractor);
			var mimeType = trackFormat.GetString(MediaFormat.KeyMime) ?? throw new NotSupportedException("The audio track has no MIME type");

			codec = MediaCodec.CreateDecoderByType(mimeType) ?? throw new NotSupportedException($"No decoder is available for '{mimeType}'");
			codec.Configure(trackFormat, null, null, MediaCodecConfigFlags.None);
			codec.Start();

			return new PreparedAudioDecoder(extractor, dataSource, codec, temporaryFile);
		}
		catch (Exception exception) when (IsUnsupportedAudioException(exception))
		{
			ReleaseResources(codec, extractor, dataSource);
			throw new NotSupportedException("The audio format of the stream is not supported", exception);
		}
		catch
		{
			ReleaseResources(codec, extractor, dataSource);
			throw;
		}
	}

	public void Decode(Action<byte[]> handlePcm, CancellationToken cancellationToken)
	{
		try
		{
			DecodeTrack(handlePcm, cancellationToken);
		}
		catch (Exception exception) when (IsUnsupportedAudioException(exception))
		{
			throw new NotSupportedException("The audio of the stream could not be decoded", exception);
		}
	}

	public void Dispose()
	{
		if (isDisposed)
		{
			return;
		}

		isDisposed = true;
		ReleaseResources(codec, extractor, dataSource);
		temporaryFile?.Dispose();
	}

	static bool IsUnsupportedAudioException(Exception exception) =>
		exception is Java.IO.IOException or Java.Lang.IllegalArgumentException or Java.Lang.IllegalStateException;

	// Dispose() only releases the .NET reference to the Java object, so Release() frees the native resources. The data source is not disposed:
	// its peer must stay alive for the platform's late close().
	static void ReleaseResources(MediaCodec? codec, MediaExtractor extractor, StreamMediaDataSource dataSource)
	{
		if (codec is not null)
		{
			ReleaseCodec(codec);
		}

		extractor.Release();
		extractor.Dispose();
		dataSource.ReleaseStream();
	}

	static void ReleaseCodec(MediaCodec codec)
	{
		try
		{
			codec.Stop();
		}
		catch (Java.Lang.IllegalStateException)
		{
			// A codec that failed is already in the error state, where Stop is not allowed but Release is
		}

		codec.Release();
		codec.Dispose();
	}

	static MediaFormat SelectAudioTrack(MediaExtractor extractor)
	{
		for (var trackIndex = 0; trackIndex < extractor.TrackCount; trackIndex++)
		{
			var format = extractor.GetTrackFormat(trackIndex);
			var mimeType = format.GetString(MediaFormat.KeyMime);
			if (mimeType is not null && mimeType.StartsWith("audio/", StringComparison.Ordinal))
			{
				extractor.SelectTrack(trackIndex);
				return format;
			}

			format.Dispose();
		}

		throw new NotSupportedException("The audio file has no audio track");
	}

	static void FinishConverter(SpeechPcmConverter? converter, Action<byte[]> handlePcm)
	{
		if (converter is not null)
		{
			EmitIfNotEmpty(converter.Finish(), handlePcm);
		}
	}

	static void EmitIfNotEmpty(byte[] pcm, Action<byte[]> handlePcm)
	{
		if (pcm.Length > 0)
		{
			handlePcm(pcm);
		}
	}

	// Decoders produce 16-bit PCM unless the format says otherwise (KEY_PCM_ENCODING, Android 7.0+)
	static SpeechPcmConverter CreateConverter(MediaFormat format)
	{
		var sampleRate = format.GetInteger(MediaFormat.KeySampleRate);
		var channelCount = format.GetInteger(MediaFormat.KeyChannelCount);
		var encoding = format.ContainsKey(MediaFormat.KeyPcmEncoding) ? (Encoding)format.GetInteger(MediaFormat.KeyPcmEncoding) : Encoding.Pcm16bit;

		if (encoding is not (Encoding.Pcm16bit or Encoding.PcmFloat))
		{
			throw new NotSupportedException($"The decoder produced {encoding} audio, which is not supported");
		}

		return new SpeechPcmConverter(sampleRate, channelCount, isFloatInput: encoding is Encoding.PcmFloat);
	}

	void DecodeTrack(Action<byte[]> handlePcm, CancellationToken cancellationToken)
	{
		using var bufferInfo = new MediaCodec.BufferInfo();
		SpeechPcmConverter? converter = null;
		var isInputDone = false;
		var isOutputDone = false;

		while (!isOutputDone)
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (!isInputDone)
			{
				isInputDone = QueueNextInputAndReportEndOfStream();
			}

			var outputIndex = codec.DequeueOutputBuffer(bufferInfo, dequeueTimeoutInMicroseconds);
			if (outputIndex >= 0)
			{
				if (bufferInfo.Size > 0)
				{
					converter ??= CreateConverterForOutputOfCodec();
					EmitConvertedOutput(outputIndex, bufferInfo, converter, handlePcm);
				}

				codec.ReleaseOutputBuffer(outputIndex, false);
				isOutputDone = (bufferInfo.Flags & MediaCodecBufferFlags.EndOfStream) != 0;
			}
			else if (outputIndex == (int)MediaCodecInfoState.OutputFormatChanged)
			{
				FinishConverter(converter, handlePcm);
				converter = CreateConverterForOutputOfCodec();
			}
		}

		FinishConverter(converter, handlePcm);
	}

	bool QueueNextInputAndReportEndOfStream()
	{
		var inputIndex = codec.DequeueInputBuffer(dequeueTimeoutInMicroseconds);
		if (inputIndex < 0)
		{
			return false;
		}

		using var inputBuffer = codec.GetInputBuffer(inputIndex) ?? throw new InvalidOperationException("The decoder returned no input buffer");
		var sampleSize = extractor.ReadSampleData(inputBuffer, 0);
		if (sampleSize < 0)
		{
			codec.QueueInputBuffer(inputIndex, 0, 0, 0, MediaCodecBufferFlags.EndOfStream);
			return true;
		}

		codec.QueueInputBuffer(inputIndex, 0, sampleSize, extractor.SampleTime, MediaCodecBufferFlags.None);
		extractor.Advance();
		return false;
	}

	void EmitConvertedOutput(int outputIndex, MediaCodec.BufferInfo bufferInfo, SpeechPcmConverter converter, Action<byte[]> handlePcm)
	{
		using var outputBuffer = codec.GetOutputBuffer(outputIndex) ?? throw new InvalidOperationException("The decoder returned no output buffer");
		outputBuffer.Position(bufferInfo.Offset);
		outputBuffer.Limit(bufferInfo.Offset + bufferInfo.Size);

		if (decodedPcmBuffer.Length < bufferInfo.Size)
		{
			decodedPcmBuffer = new byte[bufferInfo.Size];
		}

		outputBuffer.Get(decodedPcmBuffer, 0, bufferInfo.Size);
		EmitIfNotEmpty(converter.Convert(decodedPcmBuffer.AsSpan(0, bufferInfo.Size)), handlePcm);
	}

	SpeechPcmConverter CreateConverterForOutputOfCodec()
	{
		using var outputFormat = codec.OutputFormat;
		return CreateConverter(outputFormat);
	}

}