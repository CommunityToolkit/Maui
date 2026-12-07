namespace CommunityToolkit.Maui.Media;

/// <summary>
/// A read-only, seekable view of a range of another stream, so that a reader stops at the end of a WAV file's samples instead of reading the chunks after them as audio.
/// </summary>
// CsWinRT requires partial on Windows (CsWinRT1028).
sealed partial class StreamSegment(Stream innerStream, long offset, long length) : Stream
{
	long position;

	public override bool CanRead => true;

	public override bool CanSeek => true;

	public override bool CanWrite => false;

	public override long Length => length;

	public override long Position
	{
		get => position;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			position = value;
		}
	}

	public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

	public override int Read(Span<byte> buffer)
	{
		var remainingLength = length - position;
		if (remainingLength <= 0 || buffer.IsEmpty)
		{
			return 0;
		}

		innerStream.Position = offset + position;
		var bytesRead = innerStream.Read(buffer[..(int)Math.Min(buffer.Length, remainingLength)]);
		position += bytesRead;
		return bytesRead;
	}

	public override long Seek(long offset, SeekOrigin origin)
	{
		Position = origin switch
		{
			SeekOrigin.Begin => offset,
			SeekOrigin.Current => position + offset,
			SeekOrigin.End => length + offset,
			_ => throw new ArgumentOutOfRangeException(nameof(origin))
		};

		return position;
	}

	public override void Flush()
	{
	}

	public override void SetLength(long value) => throw new NotSupportedException();

	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			innerStream.Dispose();
		}

		base.Dispose(disposing);
	}
}