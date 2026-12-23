using Android.Media;

namespace CommunityToolkit.Maui.Media;

// The platform calls close() on a binder thread after MediaExtractor.release(), so the managed peer must outlive the extractor and is never disposed.
sealed class StreamMediaDataSource : MediaDataSource
{
	// MediaExtractor may call ReadAt from different threads, and a Stream has one position
	readonly Lock readLock = new();

	System.IO.Stream? stream;

	public StreamMediaDataSource(System.IO.Stream stream) => this.stream = stream;

	public override long Size
	{
		get
		{
			lock (readLock)
			{
				return stream?.Length ?? -1;
			}
		}
	}

	public void ReleaseStream()
	{
		lock (readLock)
		{
			stream = null;
		}
	}

	public override int ReadAt(long position, byte[]? buffer, int offset, int size)
	{
		ArgumentNullException.ThrowIfNull(buffer);

		if (size == 0)
		{
			return 0;
		}

		lock (readLock)
		{
			if (stream is null || position >= stream.Length)
			{
				return -1;
			}

			stream.Position = position;
			var bytesRead = stream.Read(buffer, offset, size);
			return bytesRead > 0 ? bytesRead : -1;
		}
	}

	// The caller owns the stream, so it stays open
	public override void Close()
	{
	}
}