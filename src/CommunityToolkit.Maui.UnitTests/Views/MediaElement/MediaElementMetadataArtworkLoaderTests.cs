using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class MediaElementMetadataArtworkLoaderTests : BaseTest
{
	static readonly byte[] artwork = [1, 2, 3, 4, 5, 6];

	[Fact]
	public async Task ReadStreamAsyncReadsASeekableStreamFromItsStartAndLeavesItsPosition()
	{
		// Arrange
		using var stream = new MemoryStream(artwork) { Position = 4 };

		// Act
		var data = await MetadataArtworkLoader.ReadStreamAsync(stream);

		// Assert
		data.Should().Equal(artwork);
		stream.Position.Should().Be(4);
	}

	[Fact]
	public async Task ReadStreamAsyncReadsAStreamThatCannotSeekFromItsPosition()
	{
		// Arrange
		using var inner = new MemoryStream(artwork) { Position = 2 };
		using var stream = new UnseekableStream(inner);

		// Act
		var data = await MetadataArtworkLoader.ReadStreamAsync(stream);

		// Assert
		data.Should().Equal(artwork[2..]);
	}

	[Fact]
	public async Task ReadStreamAsyncOfAStalledStreamDoesNotHoldUpTheReadOfAnotherStream()
	{
		// Arrange
		using var stalled = new StalledStream();
		using var other = new MemoryStream(artwork);

		// Act
		var stalledRead = MetadataArtworkLoader.ReadStreamAsync(stalled);
		await stalled.ReadStartedTask.WaitAsync(TestContext.Current.CancellationToken);

		var data = await MetadataArtworkLoader.ReadStreamAsync(other).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		// Assert
		data.Should().Equal(artwork);
		stalledRead.IsCompleted.Should().BeFalse();

		// Act
		stalled.Release();

		// Assert
		(await stalledRead).Should().Equal(artwork);
	}

	[Fact]
	public async Task ReadStreamAsyncLeavesThePositionOfAStreamThatFails()
	{
		// Arrange
		using var stream = new FailingReadStream(artwork) { Position = 3 };

		var read = () => MetadataArtworkLoader.ReadStreamAsync(stream);

		// Act & Assert
		await read.Should().ThrowAsync<IOException>();

		// Assert
		stream.Position.Should().Be(3);
	}

	// The documented order for the next song: MetadataArtworkSource (which the loaded media reads at once), then Source (which ends that load)
	[Theory]
	[InlineData(40_000)]
	[InlineData(300_000)]
	public async Task StreamThatCannotSeek_GivesTheWholeImageToTheNextMedia(int length)
	{
		// Arrange
		var image = new byte[length];
		Random.Shared.NextBytes(image);
		var source = MediaSource.FromStream(new UnseekableStream(new MemoryStream(image)));
		using var previousMedia = new CancellationTokenSource();

		// Act
		var updateOfThePreviousMediaTask = MetadataArtworkLoader.GetStreamBytesAsync(source, previousMedia.Token);
		await previousMedia.CancelAsync();
		var nextMedia = await MetadataArtworkLoader.GetStreamBytesAsync(source, TestContext.Current.CancellationToken);
		var mediaAfterThat = await MetadataArtworkLoader.GetStreamBytesAsync(source, TestContext.Current.CancellationToken);

		// Assert
		nextMedia.Should().Equal(image);
		mediaAfterThat.Should().Equal(image);
		_ = await Record.ExceptionAsync(() => updateOfThePreviousMediaTask);
	}

	[Fact]
	public async Task CancelledWait_LeavesTheReadRunningForTheNextLoad()
	{
		// Arrange
		using var stream = new StalledStream();
		var source = MediaSource.FromStream(stream);
		using var replacedLoad = new CancellationTokenSource();
		var replacedWaitTask = MetadataArtworkLoader.GetStreamBytesAsync(source, replacedLoad.Token);
		await stream.ReadStartedTask.WaitAsync(TestContext.Current.CancellationToken);

		// Act
		await replacedLoad.CancelAsync();
		Func<Task> awaitReplacedLoad = () => replacedWaitTask;

		// Assert
		await awaitReplacedLoad.Should().ThrowAsync<OperationCanceledException>();

		// Act
		var nextLoadTask = MetadataArtworkLoader.GetStreamBytesAsync(source, TestContext.Current.CancellationToken);
		stream.Release();

		// Assert
		(await nextLoadTask).Should().Equal(artwork);
		stream.Reads.Should().Be(1);
	}

	[Fact]
	public async Task ReadThatFailsAfterEveryLoadStoppedWaiting_IsObserved()
	{
		// Arrange
		var failure = new ObjectDisposedException("The app disposed the replaced stream.");
		var isUnobserved = false;
		void RecordUnobservedException(object? sender, UnobservedTaskExceptionEventArgs e) => isUnobserved |= e.Exception.InnerExceptions.Contains(failure);
		TaskScheduler.UnobservedTaskException += RecordUnobservedException;

		try
		{
			// Act
			await FailTheReadOfAReplacedLoad(failure);

			// The finalizer of a task that faulted reports it, so it has to be collected, which takes a few collections after the read has failed
			for (var attempt = 0; attempt < 20 && !isUnobserved; attempt++)
			{
				await Task.Delay(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);
				GC.Collect();
				GC.WaitForPendingFinalizers();
			}

			// Assert
			isUnobserved.Should().BeFalse();
		}
		finally
		{
			TaskScheduler.UnobservedTaskException -= RecordUnobservedException;
		}
	}

	[Fact]
	public async Task StreamThatTheAppDisposedAfterTheFirstLoad_StillGivesTheImage()
	{
		// Arrange
		var stream = new MemoryStream(artwork);
		var source = MediaSource.FromStream(stream);
		await MetadataArtworkLoader.GetStreamBytesAsync(source, TestContext.Current.CancellationToken);
		await stream.DisposeAsync();

		// Act
		var image = await MetadataArtworkLoader.GetStreamBytesAsync(source, TestContext.Current.CancellationToken);

		// Assert
		image.Should().Equal(artwork);
	}

	[Fact]
	public async Task NewSourceAroundAStreamWhoseContentsChanged_GivesTheNewImage()
	{
		// Arrange
		using var stream = new MemoryStream();
		stream.Write([9, 9]);
		await MetadataArtworkLoader.GetStreamBytesAsync(MediaSource.FromStream(stream), TestContext.Current.CancellationToken);
		stream.SetLength(0);
		stream.Write(artwork);

		// Act
		var image = await MetadataArtworkLoader.GetStreamBytesAsync(MediaSource.FromStream(stream), TestContext.Current.CancellationToken);

		// Assert
		image.Should().Equal(artwork);
	}

	[Fact]
	public async Task NewStreamOfTheSameSource_GivesTheNewImage()
	{
		// Arrange
		var source = MediaSource.FromStream(new MemoryStream([9, 9]));
		await MetadataArtworkLoader.GetStreamBytesAsync(source, TestContext.Current.CancellationToken);
		source.Stream = new MemoryStream(artwork);

		// Act
		var image = await MetadataArtworkLoader.GetStreamBytesAsync(source, TestContext.Current.CancellationToken);

		// Assert
		image.Should().Equal(artwork);
	}

	[Fact]
	public async Task ReadThatFailed_IsTriedAgainByTheNextLoad()
	{
		// Arrange
		var source = MediaSource.FromStream(new FailingOnceStream(artwork));
		Func<Task> loadArtwork = () => MetadataArtworkLoader.GetStreamBytesAsync(source, TestContext.Current.CancellationToken);

		// Act & Assert
		await loadArtwork.Should().ThrowAsync<IOException>();

		// Act
		var image = await MetadataArtworkLoader.GetStreamBytesAsync(source, TestContext.Current.CancellationToken);

		// Assert
		image.Should().Equal(artwork);
	}

	[Fact]
	public async Task ReadThatEndedAsCanceled_IsTriedAgainByTheNextLoad()
	{
		// Arrange
		var source = MediaSource.FromStream(new FailingOnceStream(artwork, new TaskCanceledException("The read timed out.")));
		Func<Task> loadArtwork = () => MetadataArtworkLoader.GetStreamBytesAsync(source, TestContext.Current.CancellationToken);

		// Act & Assert
		await loadArtwork.Should().ThrowAsync<OperationCanceledException>();

		// Act
		var image = await MetadataArtworkLoader.GetStreamBytesAsync(source, TestContext.Current.CancellationToken);

		// Assert
		image.Should().Equal(artwork);
	}

	[Fact]
	public async Task StreamThatCannotBeRead_GivesNoImageAndLogsOnlyTheMessage()
	{
		// Arrange
		var failure = new IOException("The stream cannot be read.", new InvalidOperationException("https://www.example.com/art.png?token=SECRET"));
		var source = MediaSource.FromStream(new FailingOnceStream(artwork, failure));
		var logger = new RecordingLogger();

		// Act
		var image = await MetadataArtworkLoader.GetStreamBytesOrLogFailureAsync(source, logger);

		// Assert
		image.Should().BeNull();
		logger.Entries.Should().ContainSingle().Which.Should().Be((LogLevel.Warning, "Unable to load the metadata artwork from a stream: The stream cannot be read.", null));
	}

	[Fact]
	public async Task StreamThatCanBeRead_GivesItsImageAndLogsNothing()
	{
		// Arrange
		var source = MediaSource.FromStream(new MemoryStream(artwork));
		var logger = new RecordingLogger();

		// Act
		var image = await MetadataArtworkLoader.GetStreamBytesOrLogFailureAsync(source, logger);

		// Assert
		image.Should().Equal(artwork);
		logger.Entries.Should().BeEmpty();
	}

	[Fact]
	public async Task SourcesThatShareAStream_ReadItOneAtATime()
	{
		// Arrange
		using var stream = new OverlapRecordingStream();
		var sources = Enumerable.Range(0, 4).Select(_ => MediaSource.FromStream(stream)).ToArray();

		// Act
		var images = await Task.WhenAll(sources.Select(source => MetadataArtworkLoader.GetStreamBytesAsync(source, TestContext.Current.CancellationToken)));

		// Assert
		stream.MostReadsAtOnce.Should().Be(1);
		images.Should().AllSatisfy(image => image.Should().Equal(artwork));
	}

	[Fact]
	public void IsStreamOfTheSourceIsTrueOnlyForTheStreamThatTheSourcePlays()
	{
		// Arrange
		using var played = new MemoryStream(artwork);
		using var other = new MemoryStream(artwork);

		// Act & Assert
		MetadataArtworkLoader.IsStreamOfTheSource(played, MediaSource.FromStream(played)).Should().BeTrue();
		MetadataArtworkLoader.IsStreamOfTheSource(other, MediaSource.FromStream(played)).Should().BeFalse();
		MetadataArtworkLoader.IsStreamOfTheSource(played, MediaSource.FromUri("https://www.example.com/video.mp4")).Should().BeFalse();
		MetadataArtworkLoader.IsStreamOfTheSource(played, null).Should().BeFalse();
	}

	[Fact]
	public async Task DownloadAsyncSendsTheHttpHeadersOfTheSource()
	{
		// Arrange
		var handler = new RecordingHandler(HttpStatusCode.OK, artwork);
		using var client = new HttpClient(handler);
		var source = (UriMediaSource)MediaSource.FromUri("https://www.example.com/art.png");
		source.HttpHeaders["Authorization"] = "Bearer token";
		source.HttpHeaders["X-Custom"] = "value";

		// Act
		var data = await MetadataArtworkLoader.DownloadAsync(client, source.Uri!, source.HttpHeaders, TestContext.Current.CancellationToken);

		// Assert
		data.Should().Equal(artwork);
		handler.Request.Should().NotBeNull();
		handler.Request!.Method.Should().Be(HttpMethod.Get);
		handler.Request.RequestUri.Should().Be(source.Uri);
		handler.Request.Headers.GetValues("Authorization").Should().Equal("Bearer token");
		handler.Request.Headers.GetValues("X-Custom").Should().Equal("value");
	}

	[Fact]
	public async Task DownloadAsyncWithoutHeadersSendsNone()
	{
		// Arrange
		var handler = new RecordingHandler(HttpStatusCode.OK, artwork);
		using var client = new HttpClient(handler);

		// Act
		await MetadataArtworkLoader.DownloadAsync(client, new Uri("https://www.example.com/art.png"), new Dictionary<string, string>(), TestContext.Current.CancellationToken);

		// Assert
		handler.Request!.Headers.Should().BeEmpty();
	}

	[Theory]
	[InlineData(HttpStatusCode.NotFound)]
	[InlineData(HttpStatusCode.Unauthorized)]
	[InlineData(HttpStatusCode.InternalServerError)]
	public async Task DownloadAsyncOfAFailedResponseThrowsSoThatTheCallerLogsIt(HttpStatusCode statusCode)
	{
		// Arrange
		using var client = new HttpClient(new RecordingHandler(statusCode, artwork));

		var download = () => MetadataArtworkLoader.DownloadAsync(client, new Uri("https://www.example.com/art.png"), new Dictionary<string, string>(), TestContext.Current.CancellationToken);

		// Act & Assert
		(await download.Should().ThrowAsync<HttpRequestException>()).Which.StatusCode.Should().Be(statusCode);
	}

	[Fact]
	public async Task DownloadAsyncOfAResponseWithoutABodyThrowsSoThatTheCallerLogsIt()
	{
		// Arrange
		using var client = new HttpClient(new RecordingHandler(HttpStatusCode.OK, []));

		var download = () => MetadataArtworkLoader.DownloadAsync(client, new Uri("https://www.example.com/art.png"), new Dictionary<string, string>(), TestContext.Current.CancellationToken);

		// Act & Assert
		await download.Should().ThrowAsync<HttpRequestException>();
	}

	[Fact]
	public async Task DownloadAsyncOfAResponseWithoutABody_KeepsTheUrlOutOfTheException()
	{
		// Arrange
		using var client = new HttpClient(new RecordingHandler(HttpStatusCode.OK, []));

		// Act
		var download = () => MetadataArtworkLoader.DownloadAsync(client, new Uri("https://www.example.com/art.png?token=SECRET"), new Dictionary<string, string>(), TestContext.Current.CancellationToken);

		// Assert
		(await download.Should().ThrowAsync<HttpRequestException>()).Which.ToString().Should().NotContain("SECRET").And.NotContain("example.com");
	}

	[Theory]
	[InlineData("Content-Type", "en-US")]
	[InlineData("content-type", "tr-TR")]
	[InlineData("CONTENT-DISPOSITION", "tr-TR")]
	[InlineData("Content-Disposition", "az-Latn-AZ")]
	public async Task DownloadAsyncWithAContentHeader_SendsTheOtherHeaders(string contentHeaderName, string cultureName)
	{
		// Arrange
		CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(cultureName);
		var handler = new RecordingHandler(HttpStatusCode.OK, artwork);
		using var client = new HttpClient(handler);
		var httpHeaders = new Dictionary<string, string> { ["Authorization"] = "Bearer token", [contentHeaderName] = "inline" };

		// Act
		var data = await MetadataArtworkLoader.DownloadAsync(client, new Uri("https://www.example.com/art.png"), httpHeaders, TestContext.Current.CancellationToken);

		// Assert
		data.Should().Equal(artwork);
		handler.Request!.Headers.Should().ContainSingle();
		handler.Request.Headers.GetValues("Authorization").Should().Equal("Bearer token");
	}

	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("Bad Header")]
	public async Task DownloadAsyncThrowsForAHeaderThatCannotBeSent(string headerName)
	{
		// Arrange
		var handler = new RecordingHandler(HttpStatusCode.OK, artwork);
		using var client = new HttpClient(handler);

		var download = () => MetadataArtworkLoader.DownloadAsync(client, new Uri("https://www.example.com/art.png"),
			new Dictionary<string, string> { [headerName] = "value" }, TestContext.Current.CancellationToken);

		// Act & Assert
		await download.Should().ThrowAsync<InvalidOperationException>();

		// Assert
		handler.Request.Should().BeNull();
	}

	// Not inlined, so that nothing keeps the source and its read reachable once this returns
	[MethodImpl(MethodImplOptions.NoInlining)]
	static async Task FailTheReadOfAReplacedLoad(Exception failure)
	{
		var stream = new StalledStream();
		var source = MediaSource.FromStream(stream);
		using var replacedLoad = new CancellationTokenSource();
		var replacedWaitTask = MetadataArtworkLoader.GetStreamBytesAsync(source, replacedLoad.Token);
		await stream.ReadStartedTask.WaitAsync(TestContext.Current.CancellationToken);
		await replacedLoad.CancelAsync();
		_ = await Record.ExceptionAsync(() => replacedWaitTask);
		stream.Fail(failure);
	}

	sealed class RecordingHandler(HttpStatusCode statusCode, byte[] body) : HttpMessageHandler
	{
		public HttpRequestMessage? Request { get; private set; }

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			Request = request;
			return Task.FromResult(new HttpResponseMessage(statusCode) { Content = new ByteArrayContent(body) });
		}
	}

	sealed class UnseekableStream(Stream inner) : Stream
	{
		public override bool CanRead => true;
		public override bool CanSeek => false;
		public override bool CanWrite => false;
		public override long Length => throw new NotSupportedException();
		public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
		public override void Flush() { }
		public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
		public override void SetLength(long value) => throw new NotSupportedException();
		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}

	// A stream whose read waits until the test releases it
	sealed class StalledStream() : MemoryStream(artwork)
	{
		readonly TaskCompletionSource readStartedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
		readonly TaskCompletionSource releaseSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task ReadStartedTask => readStartedSource.Task;

		public int Reads { get; private set; }

		public void Release() => releaseSource.TrySetResult();

		public void Fail(Exception failure) => releaseSource.TrySetException(failure);

		public override async Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
		{
			Reads++;
			readStartedSource.TrySetResult();
			await releaseSource.Task.WaitAsync(cancellationToken);
			await base.CopyToAsync(destination, bufferSize, cancellationToken);
		}
	}

	// A read that takes a while, so that reads which are not run one after the other overlap
	sealed class OverlapRecordingStream() : MemoryStream(artwork)
	{
		int readsInProgress;

		public int MostReadsAtOnce { get; private set; }

		public override async Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
		{
			var reads = Interlocked.Increment(ref readsInProgress);
			MostReadsAtOnce = Math.Max(MostReadsAtOnce, reads);
			await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
			await base.CopyToAsync(destination, bufferSize, cancellationToken);
			Interlocked.Decrement(ref readsInProgress);
		}
	}

	sealed class RecordingLogger : ILogger
	{
		public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
			Entries.Add((logLevel, formatter(state, exception), exception));
	}

	sealed class FailingOnceStream(byte[] data, Exception? failure = null) : MemoryStream(data)
	{
		bool hasFailed;

		public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
		{
			if (!hasFailed)
			{
				hasFailed = true;
				throw failure ?? new IOException("The stream cannot be read.");
			}

			return base.CopyToAsync(destination, bufferSize, cancellationToken);
		}
	}

	sealed class FailingReadStream(byte[] data) : MemoryStream(data)
	{
		public override int Read(byte[] buffer, int offset, int count) => throw new IOException("The stream cannot be read.");

		public override int Read(Span<byte> buffer) => throw new IOException("The stream cannot be read.");

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => throw new IOException("The stream cannot be read.");

		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => throw new IOException("The stream cannot be read.");

		public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken) => throw new IOException("The stream cannot be read.");
	}
}