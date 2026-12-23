#pragma warning disable CS0618 // These tests pin the obsolete MetadataArtworkUrl, which keeps working
using System.Reflection;
using AndroidX.Media3.Common;
using AndroidX.Media3.ExoPlayer;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MauiPlatform = Microsoft.Maui.ApplicationModel.Platform;
using PlayerConsts = AndroidX.Media3.Common.BasePlayer.InterfaceConsts;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.MediaElementAndroid)]
[Collection(TestCollections.DisableParallelization)]
public class MediaManagerSourceAndroidTests : MediaElementAndroidTestBase
{
	public enum EmptySourceKind
	{
		UriWithoutUri,
		FileWithoutPath,
		FileWithWhitespacePath,
		ResourceWithoutPath,
		StreamWithoutStream,
	}

	// MediaElement builds asset URIs from the player's Context.PackageName, so the expected URI uses the running app's package name.
	static string Package => MauiPlatform.AppContext.PackageName ?? throw new InvalidOperationException("The app context has no package name.");

	[Fact]
	public async Task ResourceSourcePlaysTheAssetFromTheApk()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldAutoPlay = true;
			element.Source = MediaSource.FromResource(shortToneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilAsync(() => recorder.EndedCount > 0, "The 0.6 s asset never played to its end.");
			var player = GetPlayer(mediaElement);

			Assert.Equal(1, recorder.OpenedCount);
			Assert.Equal(1, recorder.EndedCount);
			Assert.Empty(recorder.FailureMessages);
			AotSafeAssert.Equal((MediaElementState.None, MediaElementState.Opening), recorder.Transitions[0]);
			AotSafeAssert.Contains(MediaElementState.Playing, recorder.States);
			Assert.Equal(MediaElementState.Stopped, mediaElement.CurrentState);
			Assert.Equal(shortToneDuration, mediaElement.Duration);
			Assert.Equal(PlayerConsts.StateEnded, player.PlaybackState);
			Assert.Equal(1, player.MediaItemCount);
			Assert.Equal($"asset://{Package}:Assets/{shortToneAsset}", player.CurrentMediaItem!.MediaId);
			Assert.Equal($"asset://{Package}:Assets/{shortToneAsset}", player.CurrentMediaItem.PlaybackProperties!.Uri!.ToString());
		});
	}

	[Fact]
	public async Task ResourceSourceThatDoesNotExistRaisesMediaFailed()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource("exoplayer/does_not_exist.wav"));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilAsync(() => recorder.FailureMessages.Count > 0, "MediaFailed was never raised.");
			var player = GetPlayer(mediaElement);

			Assert.Equal(MediaElementState.Failed, mediaElement.CurrentState);
			Assert.Contains("Error code:", recorder.FailureMessages[0]);
			Assert.Equal(TimeSpan.Zero, mediaElement.Duration);
			Assert.Equal(TimeSpan.Zero, mediaElement.Position);
			Assert.NotNull(player.PlayerError);

			// Media that never loads never opens, as on iOS, Mac Catalyst and Windows
			Assert.Equal(0, recorder.OpenedCount);
		});
	}

	[Fact]
	public async Task ValidSourceAfterAFailedSourcePlaysAgain()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource("exoplayer/does_not_exist.wav"));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitForStateAsync(mediaElement, MediaElementState.Failed);
			var openedBefore = recorder.OpenedCount;
			var player = GetPlayer(mediaElement);

			mediaElement.Source = MediaSource.FromResource(toneAsset);

			await WaitUntilAsync(() => mediaElement.Duration == toneDuration, "The valid source was never loaded.");
			Assert.Equal(openedBefore + 1, recorder.OpenedCount);
			Assert.Null(player.PlayerError);
			Assert.Equal(MediaElementState.Paused, mediaElement.CurrentState);
			Assert.Equal(1, player.MediaItemCount);
		});
	}

	[Fact]
	public async Task FileSourceLoadsAVideoAndReportsItsSize()
	{
		SkipWhereTheVideoDecoderIsUnreliable();
		SetupProbeBuilder();
		var path = await CopyAssetToCacheAsync(videoAsset);
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromFile(path));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder, videoWaitTimeout);
			var player = GetPlayer(mediaElement);
			await WaitUntilVideoSizeIsKnownAsync(mediaElement, recorder);

			Assert.Equal(TimeSpan.FromSeconds(2), mediaElement.Duration);
			AotSafeAssert.Equal((64, 48), (mediaElement.MediaWidth, mediaElement.MediaHeight));
			AotSafeAssert.Equal((64, 48), (player.VideoSize!.Width, player.VideoSize.Height));
			Assert.Equal(path, player.CurrentMediaItem!.MediaId);
			Assert.Equal(path, player.CurrentMediaItem.PlaybackProperties!.Uri!.ToString());
		});
	}

	[Fact]
	public async Task UriSourceIsDownloadedFromAnHttpServer()
	{
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/tone.wav"] = (await ReadAssetAsync(toneAsset), "audio/wav") });
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromUri(server.GetUri("/tone.wav")));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var player = GetPlayer(mediaElement);

			Assert.Equal(toneDuration, mediaElement.Duration);
			Assert.True(server.HasRequest("GET", "/tone.wav"));
			Assert.Null(server.GetRequestHeader("GET", "/tone.wav", "X-Device-Test"));
			Assert.Equal(server.GetUri("/tone.wav").ToString(), player.CurrentMediaItem!.PlaybackProperties!.Uri!.ToString());
		});
	}

	[Fact]
	public async Task UriSourceWithHeadersSendsThemWithTheRequest()
	{
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/tone.wav"] = (await ReadAssetAsync(toneAsset), "audio/wav") });
		SetupProbeBuilder();
		var headers = new Dictionary<string, string> { ["X-Device-Test"] = "42", ["Authorization"] = "Bearer abc" };
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromUri(server.GetUri("/tone.wav"), headers));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			Assert.Equal(toneDuration, mediaElement.Duration);
			Assert.Equal("42", server.GetRequestHeader("GET", "/tone.wav", "X-Device-Test"));
			Assert.Equal("Bearer abc", server.GetRequestHeader("GET", "/tone.wav", "Authorization"));
		});
	}

	// UriMediaSource reports a change of its HttpHeaders as a source change, so the source mapping runs again.
	[Fact]
	public async Task ChangingTheHeadersOfAUriSourceLoadsTheMediaAgainWithTheNewValues()
	{
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/tone.wav"] = (await ReadAssetAsync(toneAsset), "audio/wav") });
		SetupProbeBuilder();
		var source = (UriMediaSource)MediaSource.FromUri(server.GetUri("/tone.wav"), new Dictionary<string, string> { ["X-Device-Test"] = "first" });
		var mediaElement = await CreateMediaElementAsync(element => element.Source = source);
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			Assert.Equal("first", server.GetRequestHeader("GET", "/tone.wav", "X-Device-Test"));

			source.HttpHeaders["X-Device-Test"] = "second";

			await WaitUntilAsync(() => server.Requests.Any(request => request.Contains("X-Device-Test: second", StringComparison.OrdinalIgnoreCase)), "The media was never requested again with the new header.");
			await WaitUntilAsync(() => recorder.OpenedCount == 2, $"The media loaded with the new header never opened: MediaOpened was raised {recorder.OpenedCount} time(s).");
		});
	}

	[Fact]
	public async Task FileSourceAcceptsAFileUri()
	{
		SetupProbeBuilder();
		var path = await CopyAssetToCacheAsync(shortToneAsset);
		var fileUri = new Uri(path).AbsoluteUri;
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromFile(fileUri));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			Assert.StartsWith("file:///", fileUri);
			Assert.Equal(shortToneDuration, mediaElement.Duration);
			Assert.Equal(fileUri, GetPlayer(mediaElement).CurrentMediaItem!.MediaId);
		});
	}

	[Fact]
	public async Task UriSourceThatTheServerDoesNotHaveRaisesMediaFailed()
	{
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)>());
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromUri(server.GetUri("/missing.wav")));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilAsync(() => recorder.FailureMessages.Count > 0, "MediaFailed was never raised.");

			Assert.Contains("ERROR_CODE_IO_BAD_HTTP_STATUS", recorder.FailureMessages[0]);
			Assert.Equal(MediaElementState.Failed, mediaElement.CurrentState);
			Assert.True(server.HasRequest("GET", "/missing.wav"));
			Assert.Equal(0, recorder.OpenedCount);
		});
	}

	[Fact]
	public async Task StreamSourcePlaysFromTheStream()
	{
		var tone = await ReadAssetAsync(toneAsset);
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromStream(new MemoryStream(tone)));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var player = GetPlayer(mediaElement);

			Assert.Equal(toneDuration, mediaElement.Duration);
			Assert.Equal(MediaElementState.Paused, mediaElement.CurrentState);
			Assert.Equal("stream://media", player.CurrentMediaItem!.MediaId);
			Assert.Equal("stream://media", player.CurrentMediaItem.PlaybackProperties!.Uri!.ToString());

			mediaElement.Play();

			await WaitUntilAsync(() => player.IsPlaying, "The stream never played.");
			// Seeking makes ExoPlayer open the data source again at the new position.
			await mediaElement.SeekTo(TimeSpan.FromSeconds(2));
			Assert.True(player.CurrentPosition >= 2000);
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);
		});
	}

	// A stream that cannot seek is read once, from its start, so a seek back to a part of the media that the player no longer holds (to 0.2 s
	// while it plays at 1.5 s) fails the source (MediaFailed) and the app goes on. The data source used to throw a managed exception there, on
	// ExoPlayer's loading thread, which ended the app.
	[Fact]
	public async Task SeekBackInAStreamThatCannotSeekRaisesMediaFailed()
	{
		var tone = await ReadAssetAsync(toneAsset);
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldMute = true;
			element.Source = MediaSource.FromStream(new NonSeekableStream(tone));
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async handler =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var player = GetPlayer(mediaElement);
			mediaElement.Play();
			await WaitUntilAsync(() => player.CurrentPosition > 1500, "The stream never played past 1.5 s.");

			// Not awaited: what is tested is the failure of the source.
			_ = mediaElement.SeekTo(TimeSpan.FromSeconds(0.2));

			await WaitUntilAsync(() => recorder.FailureMessages.Count > 0, "The seek that the stream cannot serve was never reported.");
			var failure = Assert.Single(recorder.FailureMessages);
			Assert.Contains("ERROR_CODE_IO_READ_POSITION_OUT_OF_RANGE", failure);
			Assert.Equal(MediaElementState.Failed, mediaElement.CurrentState);
		});
	}

	// The managed exception of a stream that fails to read used to reach ExoPlayer's loading thread, which ended the app.
	[Fact]
	public async Task StreamThatFailsToReadIsReportedAsFailed()
	{
		var tone = await ReadAssetAsync(toneAsset);
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			mediaElement.Source = MediaSource.FromStream(new FailingStream(tone));

			// ExoPlayer retries a failed load three times, the last one 2 s after the previous failure, before it reports the error.
			await WaitUntilAsync(() => recorder.FailureMessages.Count > 0, "The stream that fails to read was never reported.", timeout: 15000);
			var failure = Assert.Single(recorder.FailureMessages);
			Assert.Contains("ERROR_CODE_IO_UNSPECIFIED", failure);
			Assert.Equal(MediaElementState.Failed, mediaElement.CurrentState);
		});
	}

	[Fact]
	public async Task ReplacingAStreamSourceWithAnotherSourceDisposesTheStreamDataSourceFactory()
	{
		var tone = await ReadAssetAsync(toneAsset);
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromStream(new MemoryStream(tone)));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async handler =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var factory = GetStreamDataSourceFactory(handler.Manager!);
			Assert.NotNull(factory);
			Assert.NotEqual(IntPtr.Zero, factory.Handle);

			mediaElement.Source = MediaSource.FromResource(shortToneAsset);

			await WaitUntilAsync(() => mediaElement.Duration == shortToneDuration, "The replacing source was never loaded.");
			Assert.Null(GetStreamDataSourceFactory(handler.Manager!));
			Assert.Equal(IntPtr.Zero, factory.Handle);
		});
	}

	[Fact]
	public async Task ReplacingAStreamSourceWithAnotherStreamDisposesThePreviousFactory()
	{
		var tone = await ReadAssetAsync(toneAsset);
		var shortTone = await ReadAssetAsync(shortToneAsset);
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromStream(new MemoryStream(tone)));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async handler =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var first = GetStreamDataSourceFactory(handler.Manager!);
			Assert.NotNull(first);

			mediaElement.Source = MediaSource.FromStream(new MemoryStream(shortTone));

			await WaitUntilAsync(() => mediaElement.Duration == shortToneDuration, "The second stream was never loaded.");
			var second = GetStreamDataSourceFactory(handler.Manager!);
			Assert.NotNull(second);
			Assert.NotSame(first, second);
			Assert.Equal(IntPtr.Zero, first.Handle);
			Assert.NotEqual(IntPtr.Zero, second.Handle);
		});
	}

	[Fact]
	public async Task ClearingAStreamSourceDisposesTheStreamDataSourceFactoryAndEmptiesThePlayer()
	{
		var tone = await ReadAssetAsync(toneAsset);
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromStream(new MemoryStream(tone)));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async handler =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var factory = GetStreamDataSourceFactory(handler.Manager!);
			Assert.NotNull(factory);

			mediaElement.Source = null;

			await WaitUntilAsync(() => mediaElement.CurrentState == MediaElementState.None, "The state never went back to None.");
			Assert.Null(GetStreamDataSourceFactory(handler.Manager!));
			Assert.Equal(IntPtr.Zero, factory.Handle);
			Assert.Equal(0, GetPlayer(mediaElement).MediaItemCount);
		});
	}

	[Fact]
	public async Task ClearingTheSourceEmptiesThePlayerAndResetsDurationAndState()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var player = GetPlayer(mediaElement);
			Assert.Equal(1, player.MediaItemCount);
			await mediaElement.SeekTo(TimeSpan.FromSeconds(1));

			// Act
			mediaElement.Source = null;

			// Assert
			Assert.Equal(0, player.MediaItemCount);
			Assert.Equal(TimeSpan.Zero, mediaElement.Duration);
			Assert.Equal(TimeSpan.Zero, mediaElement.Position);
			Assert.Equal(MediaElementState.None, mediaElement.CurrentState);
		});
	}

	[Fact]
	public async Task SourceAfterPlayWithoutASourceWaitsForPlay()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			mediaElement.Source = null;

			// Act
			mediaElement.Play();
			mediaElement.Source = MediaSource.FromResource(toneAsset);

			// Assert
			await WaitForStateAsync(mediaElement, MediaElementState.Paused);
			Assert.False(GetPlayer(mediaElement).PlayWhenReady);

			// Act
			mediaElement.Play();

			// Assert
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);
			Assert.Empty(recorder.FailureMessages);
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SourceThatReplacesPlayingMediaStartsOnlyWithShouldAutoPlay(bool shouldAutoPlay)
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldAutoPlay = shouldAutoPlay;
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			mediaElement.Play();
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);

			// Act
			mediaElement.Source = MediaSource.FromResource(toneAsset);

			// Assert
			await WaitUntilAsync(() => recorder.OpenedCount is 2, "The new source never opened.");
			Assert.Equal(shouldAutoPlay, GetPlayer(mediaElement).PlayWhenReady);
			Assert.Empty(recorder.FailureMessages);
		});
	}

	[Fact]
	public async Task PlayRightAfterASourceReplacesPlayingMediaStartsIt()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			mediaElement.Play();
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);

			// Act
			mediaElement.Source = MediaSource.FromResource(toneAsset);
			mediaElement.Play();

			// Assert
			await WaitUntilAsync(() => recorder.OpenedCount is 2, "The new source never opened.");
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);
			Assert.Empty(recorder.FailureMessages);
		});
	}

	// The manager ignores the position of an emptied player, so only its own reset takes the position back to the start, also when Media3 holds back
	// the callbacks of a change that a listener callback makes.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ClearingTheSourceFromAMediaEndedHandlerResetsDurationAndPosition(bool isClearedByASourceWithoutData)
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(shortToneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			await mediaElement.SeekTo(TimeSpan.FromSeconds(0.4));
			var positionWhenEndedSource = new TaskCompletionSource<TimeSpan>(TaskCreationOptions.RunContinuationsAsynchronously);
			mediaElement.MediaEnded += (_, _) =>
			{
				var positionWhenEnded = mediaElement.Position;
				mediaElement.Source = isClearedByASourceWithoutData ? new UriMediaSource() : null;
				positionWhenEndedSource.TrySetResult(positionWhenEnded);
			};

			// Act
			mediaElement.Play();
			var positionWhenEnded = await positionWhenEndedSource.Task.WaitAsync(TimeSpan.FromMilliseconds(waitTimeout));

			// Assert
			Assert.True(positionWhenEnded > TimeSpan.Zero, "Precondition: the media ended at position zero.");
			Assert.Equal(TimeSpan.Zero, mediaElement.Duration);
			Assert.Equal(TimeSpan.Zero, mediaElement.Position);
		});
	}

	[Fact]
	public async Task ChangingTheSourceReplacesTheMediaItem()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async handler =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var player = GetPlayer(mediaElement);
			var tokenSource = (CancellationTokenSource?)GetPrivateField(handler.Manager!, "cancellationTokenSource");
			Assert.NotNull(tokenSource);

			mediaElement.Source = MediaSource.FromResource(shortToneAsset);

			await WaitUntilAsync(() => mediaElement.Duration == shortToneDuration, "The new source was never loaded.");
			Assert.Equal(1, player.MediaItemCount);
			Assert.EndsWith(shortToneAsset, player.CurrentMediaItem!.MediaId);
			Assert.Equal(2, recorder.OpenedCount);
			Assert.NotSame(tokenSource, GetPrivateField(handler.Manager!, "cancellationTokenSource"));
			Assert.True(tokenSource.IsCancellationRequested);
		});
	}

	[Fact]
	public async Task ShouldAutoPlayStartsPlaybackWhenTheSourceIsSet()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldAutoPlay = true;
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			Assert.True(player.PlayWhenReady);

			await WaitForStateAsync(mediaElement, MediaElementState.Playing);
			await WaitUntilAsync(() => player.IsPlaying, "The player never started to play.");
		});
	}

	[Fact]
	public async Task WithoutShouldAutoPlayTheLoadedMediaWaitsPaused()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			Assert.False(player.PlayWhenReady);

			await WaitUntilLoadedAsync(mediaElement, recorder);
			await WaitForStateAsync(mediaElement, MediaElementState.Paused);
			Assert.False(player.IsPlaying);
			Assert.Equal(0, player.CurrentPosition);
		});
	}

	[Theory]
	[InlineData(EmptySourceKind.UriWithoutUri)]
	[InlineData(EmptySourceKind.FileWithoutPath)]
	[InlineData(EmptySourceKind.FileWithWhitespacePath)]
	[InlineData(EmptySourceKind.ResourceWithoutPath)]
	[InlineData(EmptySourceKind.StreamWithoutStream)]
	public async Task SourceWithoutDataLoadsNothing(EmptySourceKind kind)
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = CreateEmptySource(kind));
		using var recorder = new MediaElementRecorder(mediaElement);

		await WithHandlerAsync(mediaElement, handler =>
		{
			var player = GetPlayer(mediaElement);

			Assert.Equal(0, player.MediaItemCount);
			Assert.Equal(PlayerConsts.StateIdle, player.PlaybackState);
			Assert.Equal(0, recorder.OpenedCount);
			Assert.Empty(recorder.FailureMessages);
		});
	}

	// The state is set to Opening before the player data is built, so a source without data has to report None again, like a null Source (and
	// like iOS for a source without data, MediaManager.macios.cs).
	[Theory]
	[InlineData(EmptySourceKind.UriWithoutUri)]
	[InlineData(EmptySourceKind.FileWithoutPath)]
	[InlineData(EmptySourceKind.ResourceWithoutPath)]
	[InlineData(EmptySourceKind.StreamWithoutStream)]
	public async Task SourceWithoutDataReportsStateNone(EmptySourceKind kind)
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = CreateEmptySource(kind));

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilAsync(() => mediaElement.CurrentState is not MediaElementState.Opening, $"The MediaElement still reports {mediaElement.CurrentState} for a source without data.", 2000);

			Assert.Equal(MediaElementState.None, mediaElement.CurrentState);
		});
	}

	// Like a null Source, a source without data takes the previous media out of the player without playing it to its end. It is not a failure, on
	// every platform.
	[Theory]
	[InlineData(EmptySourceKind.UriWithoutUri)]
	[InlineData(EmptySourceKind.FileWithoutPath)]
	[InlineData(EmptySourceKind.FileWithWhitespacePath)]
	[InlineData(EmptySourceKind.ResourceWithoutPath)]
	[InlineData(EmptySourceKind.StreamWithoutStream)]
	public async Task SourceWithoutDataAfterAValidSourceEmptiesThePlayer(EmptySourceKind kind)
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var player = GetPlayer(mediaElement);
			await mediaElement.SeekTo(TimeSpan.FromSeconds(1));

			// Act
			mediaElement.Source = CreateEmptySource(kind);

			// Assert
			Assert.Equal(0, player.MediaItemCount);
			Assert.Equal(PlayerConsts.StateIdle, player.PlaybackState);
			Assert.Equal(TimeSpan.Zero, mediaElement.Duration);
			Assert.Equal(TimeSpan.Zero, mediaElement.Position);
			Assert.Equal(MediaElementState.None, mediaElement.CurrentState);
			Assert.Equal(0, recorder.EndedCount);
			Assert.Empty(recorder.FailureMessages);
		});
	}

	[Fact]
	public async Task SourceWithoutDataAfterAStreamSourceDisposesTheStreamDataSourceFactory()
	{
		var tone = await ReadAssetAsync(toneAsset);
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromStream(new MemoryStream(tone)));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async handler =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var factory = GetStreamDataSourceFactory(handler.Manager!);
			Assert.NotNull(factory);

			mediaElement.Source = new StreamMediaSource();

			Assert.Equal(MediaElementState.None, mediaElement.CurrentState);
			Assert.Null(GetStreamDataSourceFactory(handler.Manager!));
			Assert.Equal(IntPtr.Zero, factory.Handle);
			Assert.Equal(0, GetPlayer(mediaElement).MediaItemCount);
		});
	}

	// UpdateSource returns before it asks for the player data when the Source is null, so the null guard of the private SetPlayerData can only be
	// reached by calling it. Without the guard the null Source would end in the "not yet supported" arm.
	[Fact]
	public async Task PlayerDataOfAMediaElementWithoutASourceIsNothing()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();

		await WithHandlerAsync(mediaElement, async handler =>
		{
			var setPlayerData = typeof(MediaManager).GetMethod("SetPlayerData", BindingFlags.Instance | BindingFlags.NonPublic)!;
			Assert.Null(mediaElement.Source);

			var result = await (Task<MediaItem.Builder?>)setPlayerData.Invoke(handler.Manager, [CancellationToken.None])!;

			Assert.Null(result);
			Assert.Equal(0, GetPlayer(mediaElement).MediaItemCount);
		});
	}

	// The asset path of a resource source starts with the package name of the PlayerView's context, so a manager that has a player but no
	// PlayerView (a subclass can give it one) has no package name to put there.
	[Fact]
	public async Task ResourceSourceOfAManagerWithoutAPlayerViewUsesAnEmptyPackageName()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		DisposeWhenTheTestEnds(mediaElement);

		await InvokeOnMainThreadAsync(async () =>
		{
			var player = new ExoPlayerBuilder(MauiContext.Context!).Build()!;
			try
			{
				using var manager = new AndroidMediaManagerProbe(MauiContext, mediaElement, TestDispatcher.Current);
				manager.AttachPlayer(player);
				Assert.Null(manager.ExposedPlayerView);

				await manager.UpdateSource();

				Assert.Equal(1, player.MediaItemCount);
				Assert.Equal($"asset://{Path.PathSeparator}Assets/{toneAsset}", player.CurrentMediaItem!.MediaId);
			}
			finally
			{
				// The manager is not the player's listener here (it did not create the player), so the player can simply be released.
				player.Release();
			}
		});
	}

	// Every load has a token source of its own, which the next source cancels, and a load that was replaced applies nothing: a source that
	// waits for a slow artwork cannot replace the source that replaced it.
	[Fact]
	public async Task ChangingTheSourceWhilePreviousArtworkDownloadsKeepsTheNewSource()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/art.png"] = (artwork, "image/png") });
		var heldArtworkResponse = server.HoldResponses("/art.png");
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkUrl = server.GetUri("/art.png").ToString();
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilAsync(() => server.HasRequest("GET", "/art.png"), "The artwork of the first source was never requested.");
			Assert.False(server.HasRequest("HEAD", "/art.png"));
			Assert.Equal(0, recorder.OpenedCount);

			// Act
			// The second source has no artwork, so it loads at once.
			mediaElement.MetadataArtworkUrl = string.Empty;
			mediaElement.Source = MediaSource.FromResource(shortToneAsset);
			await WaitUntilLoadedAsync(mediaElement, recorder);

			// Assert
			Assert.EndsWith(shortToneAsset, GetPlayer(mediaElement).CurrentMediaItem!.MediaId);

			// Act
			heldArtworkResponse.SetResult();
			await AssertHelpers.Wait(() => recorder.OpenedCount >= 2, timeout: 3000);

			// Assert
			Assert.EndsWith(shortToneAsset, GetPlayer(mediaElement).CurrentMediaItem!.MediaId);
			Assert.Equal(1, recorder.OpenedCount);
		});
	}

	// Once the new source is Opening the previous media is out of the player: it does not keep playing while the artwork of the new source
	// downloads, and a Play() in the meantime plays the new source once it is loaded instead of starting the previous media again.
	[Fact]
	public async Task PreviousMediaStopsWhileTheNewSourceLoadsAndPlayWaitsForTheNewSource()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/art.png"] = (artwork, "image/png") });
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldAutoPlay = true;
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			await WaitUntilAsync(() => player.IsPlaying, "The first source never played.");
			var heldArtworkResponse = server.HoldResponses("/art.png");

			// Act
			mediaElement.ShouldAutoPlay = false;
			mediaElement.MetadataArtworkUrl = server.GetUri("/art.png").ToString();
			mediaElement.Source = MediaSource.FromResource(shortToneAsset);
			await WaitUntilAsync(() => server.HasRequest("GET", "/art.png"), "The artwork of the new source was never requested.");
			Assert.False(server.HasRequest("HEAD", "/art.png"));

			// Assert
			Assert.Equal(MediaElementState.Opening, mediaElement.CurrentState);
			Assert.False(player.IsPlaying, $"The previous media still plays while the new source loads: {player.CurrentMediaItem?.MediaId}");
			Assert.Equal(0, player.MediaItemCount);

			// Act
			mediaElement.Play();

			// Assert
			Assert.False(player.IsPlaying, $"Play() started the previous media again: {player.CurrentMediaItem?.MediaId}");
			Assert.Equal(0, recorder.EndedCount);

			// Act
			heldArtworkResponse.SetResult();
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);

			// Assert
			Assert.EndsWith(shortToneAsset, player.CurrentMediaItem!.MediaId);
			Assert.Empty(recorder.FailureMessages);
		});
	}

	// CreateMediaItemFromStream sets the manager's StreamDataSourceFactory once the artwork is there, so the source that was replaced while its
	// artwork downloaded must not put its stream behind the data source of the stream that replaced it.
	[Fact]
	public async Task ChangingTheStreamSourceWhilePreviousArtworkDownloadsKeepsTheDataSourceOfTheNewStream()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		var tone = await ReadAssetAsync(toneAsset);
		var shortTone = new MemoryStream(await ReadAssetAsync(shortToneAsset));
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/art.png"] = (artwork, "image/png") });
		var heldArtworkResponse = server.HoldResponses("/art.png");
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkUrl = server.GetUri("/art.png").ToString();
			element.Source = MediaSource.FromStream(new MemoryStream(tone));
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async handler =>
		{
			await WaitUntilAsync(() => server.HasRequest("GET", "/art.png"), "The artwork of the first source was never requested.");
			Assert.False(server.HasRequest("HEAD", "/art.png"));

			// Act
			mediaElement.MetadataArtworkUrl = string.Empty;
			mediaElement.Source = MediaSource.FromStream(shortTone);
			await WaitUntilLoadedAsync(mediaElement, recorder);

			heldArtworkResponse.SetResult();
			await AssertHelpers.Wait(() => recorder.OpenedCount >= 2, timeout: 3000);

			// Assert
			var factory = GetStreamDataSourceFactory(handler.Manager!);
			Assert.NotNull(factory);
			Assert.NotEqual(IntPtr.Zero, factory.Handle);
			Assert.Same(shortTone, typeof(StreamDataSourceFactory).GetField("stream", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(factory));
			Assert.Equal(shortToneDuration, mediaElement.Duration);
			Assert.Equal(1, recorder.OpenedCount);
		});
	}

	// During the handler's initial mapping MAUI applies at once a Source that a StateChanged handler sets while Opening is raised, inside the
	// update that raised Opening (a Source set later waits for the running update instead): that update was replaced and loads nothing, and a
	// Source set after both cancels the load of the one that replaced it.
	[Fact]
	public async Task SourceSetWhileOpeningIsRaisedDuringTheInitialMappingCannotReplaceALaterSource()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/art.png"] = (artwork, "image/png") });
		var heldArtworkResponse = server.HoldResponses("/art.png");
		SetupProbeBuilder();
		var isSourceReplaced = false;
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkUrl = server.GetUri("/art.png").ToString();
			element.Source = MediaSource.FromResource(videoAsset);

			// MAUI's WeakEventManager, which raises StateChanged, holds the target of a handler weakly. A handler that captured `element` would be
			// the only reference to its closure, which a collection before the handler connects removes (and the handler with it): this one
			// captures only the test's own state, which the running test keeps, and sets the Source through the sender.
			element.StateChanged += (sender, e) =>
			{
				if (e.NewState is MediaElementState.Opening && !isSourceReplaced)
				{
					isSourceReplaced = true;
					((MediaElement)sender!).Source = MediaSource.FromResource(shortToneAsset);
				}
			};
		});

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilAsync(() => isSourceReplaced && server.HasRequest("GET", "/art.png"), "The source set while Opening was raised never requested its artwork.");
			Assert.False(server.HasRequest("HEAD", "/art.png"));

			// Act
			// The latest source has no artwork, so it loads at once.
			mediaElement.MetadataArtworkUrl = string.Empty;
			mediaElement.Source = MediaSource.FromResource(toneAsset);
			await WaitUntilAsync(() => GetPlayer(mediaElement).CurrentMediaItem?.MediaId?.EndsWith(toneAsset, StringComparison.Ordinal) == true, "The latest source was never loaded.");
			heldArtworkResponse.SetResult();
			await AssertHelpers.Wait(() => GetPlayer(mediaElement).CurrentMediaItem?.MediaId?.EndsWith(toneAsset, StringComparison.Ordinal) != true, timeout: 3000);

			// Assert
			Assert.EndsWith(toneAsset, GetPlayer(mediaElement).CurrentMediaItem!.MediaId);
		});
	}

	// An exception of UpdateSource is not a failure of the source (the source mapping lets it propagate), so the manager reports a source that
	// it cannot apply through MediaFailed, with the message of the NotSupportedException, instead of throwing it.
	[Fact]
	public async Task UnsupportedKindOfMediaSourceIsReportedByTheManagerWithoutThrowing()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await WithHandlerAsync(mediaElement, async handler =>
		{
			mediaElement.Source = new UnsupportedMediaSource();
			Assert.Single(recorder.FailureMessages);

			await handler.Manager!.UpdateSource();

			Assert.Equal(2, recorder.FailureMessages.Count);
			Assert.All(recorder.FailureMessages, failure =>
			{
				Assert.Contains(typeof(UnsupportedMediaSource).FullName!, failure);
				Assert.Contains("is not yet supported", failure);
			});
		});
	}

	[Fact]
	public async Task UnsupportedKindOfMediaSourceRaisesMediaFailed()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await WithHandlerAsync(mediaElement, handler =>
		{
			mediaElement.Source = new UnsupportedMediaSource();

			var failure = Assert.Single(recorder.FailureMessages);
			Assert.Contains(typeof(UnsupportedMediaSource).FullName!, failure);
			Assert.Contains("is not yet supported", failure);
			Assert.Equal(MediaElementState.Failed, mediaElement.CurrentState);
		});
	}

	// Like a source that cannot be played, a source that the manager cannot apply takes the previous media out of the player, so nothing is
	// reported for it afterwards (its MediaEnded, or a state that overwrites Failed).
	[Fact]
	public async Task SourceThatCannotBeAppliedStopsThePreviousMedia()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldAutoPlay = true;
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			await WaitUntilAsync(() => player.IsPlaying, "The first source never played.");

			mediaElement.Source = new UnsupportedMediaSource();

			Assert.Single(recorder.FailureMessages);
			Assert.Equal(MediaElementState.Failed, mediaElement.CurrentState);
			Assert.False(player.IsPlaying, $"The previous media still plays after MediaFailed: {player.CurrentMediaItem?.MediaId}");
			Assert.Equal(0, player.MediaItemCount);

			// Had the previous media kept playing, it would have ended within its duration.
			var statesAtTheFailure = recorder.States.Count;
			var isReported = await AssertHelpers.Wait(() => recorder.EndedCount > 0 || mediaElement.CurrentState is not MediaElementState.Failed, timeout: (int)toneDuration.TotalMilliseconds + 1000);
			Assert.False(isReported, $"After MediaFailed: MediaEnded raised {recorder.EndedCount} time(s), states [{string.Join(", ", recorder.States.Skip(statesAtTheFailure))}].");
		});
	}

	// Opening is raised before the source is applied. Paused shows that the set of CurrentState whose handler threw has ended: MAUI applies no
	// later change of a property whose setting threw.
	[Fact]
	public async Task ExceptionOfAnOpeningHandlerIsReportedThroughMediaFailedAndTheSourceIsApplied()
	{
		var logger = new CapturingLoggerFactory();
		SetupProbeBuilder(configureBuilder: builder => builder.Services.AddSingleton<ILoggerFactory>(logger));
		var mediaElement = await CreateMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);
		var handlerException = new InvalidOperationException("The StateChanged handler of the app failed.");

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			mediaElement.StateChanged += (_, e) =>
			{
				if (e.NewState is MediaElementState.Opening)
				{
					throw handlerException;
				}
			};

			var setterException = Record.Exception(() => mediaElement.Source = MediaSource.FromResource(toneAsset));

			Assert.Null(setterException);
			AssertReportsTheExceptionOfTheHandler(recorder, handlerException);
			AotSafeAssert.Contains((LogLevel.Error, "MediaManager", recorder.FailureMessages[0]), logger.Entries);
			Assert.EndsWith(toneAsset, player.CurrentMediaItem?.MediaId);
			await WaitForStateAsync(mediaElement, MediaElementState.Paused);
			Assert.Equal(1, recorder.OpenedCount);
			Assert.Single(recorder.FailureMessages);
		});
	}

	// MAUI raises PropertyChanging before it stores the value: StateChanged for Opening shows that the value was stored all the same, and Paused
	// that the set whose handler threw has ended (MAUI applies no later change of a property whose setting threw).
	[Fact]
	public async Task ExceptionOfAPropertyChangingHandlerIsReportedThroughMediaFailedAndTheSourceIsApplied()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);
		var handlerException = new InvalidOperationException("The PropertyChanging handler of the app failed.");

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			var isSettingTheSource = false;
			mediaElement.PropertyChanging += (_, e) =>
			{
				// Only while the source is set: an exception of a handler that ExoPlayer raises from its looper would end the app.
				if (isSettingTheSource && e.PropertyName is nameof(MediaElement.CurrentState))
				{
					throw handlerException;
				}
			};

			var statesBeforeTheSource = recorder.States.Count;
			isSettingTheSource = true;
			var setterException = Record.Exception(() => mediaElement.Source = MediaSource.FromResource(toneAsset));
			isSettingTheSource = false;

			Assert.Null(setterException);
			AssertReportsTheExceptionOfTheHandler(recorder, handlerException);
			AotSafeAssert.Contains(MediaElementState.Opening, recorder.States.Skip(statesBeforeTheSource));
			Assert.EndsWith(toneAsset, player.CurrentMediaItem?.MediaId);
			await WaitForStateAsync(mediaElement, MediaElementState.Paused);
			Assert.Equal(1, recorder.OpenedCount);
			Assert.Single(recorder.FailureMessages);
		});
	}

	// The player raises MediaOpened from its looper once the change of the source has ended, so its handler's exception is not part of the change
	// (no MediaFailed). Thrown through ExoPlayer it would end the app: like iOS and Mac Catalyst, the manager logs it, and the media stays open.
	[Fact]
	public async Task ExceptionOfAMediaOpenedHandlerIsLoggedAndTheMediaStaysOpen()
	{
		var logger = new CapturingLoggerFactory();
		SetupProbeBuilder(configureBuilder: builder => builder.Services.AddSingleton<ILoggerFactory>(logger));
		var mediaElement = await CreateMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);
		var handlerException = new InvalidOperationException("The MediaOpened handler of the app failed.");

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			mediaElement.MediaOpened += (_, _) => throw handlerException;

			// An exception that escaped through ExoPlayer would end the test app, and the run would report the crash.
			var setterException = Record.Exception(() => mediaElement.Source = MediaSource.FromResource(toneAsset));
			await WaitUntilAsync(() => recorder.OpenedCount == 1, "MediaOpened was never raised.");

			Assert.Null(setterException);
			Assert.Empty(recorder.FailureMessages);
			Assert.Equal(MediaElementState.Paused, mediaElement.CurrentState);
			Assert.Equal(toneDuration, mediaElement.Duration);
			Assert.EndsWith(toneAsset, player.CurrentMediaItem?.MediaId);

			var errors = logger.Entries.Zip(logger.Exceptions, (entry, exception) => (entry, exception)).Where(e => e.entry.Level is LogLevel.Error).ToArray();
			var error = Assert.Single(errors);
			Assert.Equal("MediaManager", error.entry.Category);
			Assert.Equal("A MediaOpened handler threw an exception", error.entry.Message);
			Assert.Same(handlerException, error.exception);
		});
	}

	// ExoPlayer raises its events synchronously while it takes the source (SetMediaItem and Prepare), here StateChanged for Buffering, so the
	// exception of the handler has to be caught before it unwinds through ExoPlayer. There, only a Java exception is a failure of the source.
	[Fact]
	public async Task ExceptionOfABufferingHandlerWhileThePlayerTakesTheSourceIsReportedThroughMediaFailed()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);
		var handlerException = new InvalidOperationException("The StateChanged handler of the app failed.");

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			var isSettingTheSource = false;
			mediaElement.StateChanged += (_, e) =>
			{
				// Only while the source is set: an exception of a handler that ExoPlayer raises from its looper would end the app.
				if (isSettingTheSource && e.NewState is MediaElementState.Buffering)
				{
					throw handlerException;
				}
			};

			Exception? setterException;
			using (var capture = new AsyncVoidExceptionCapture())
			{
				isSettingTheSource = true;
				setterException = Record.Exception(() => mediaElement.Source = MediaSource.FromResource(toneAsset));
				isSettingTheSource = false;
				Assert.Null(capture.Exception);
			}

			Assert.Null(setterException);
			AssertReportsTheExceptionOfTheHandler(recorder, handlerException);
			Assert.Equal(1, player.MediaItemCount);
			Assert.EndsWith(toneAsset, player.CurrentMediaItem?.MediaId);
			await WaitUntilAsync(() => recorder.OpenedCount == 1, "The applied source never opened.");
		});
	}

	// None is raised after the part of the update whose failures are failures of the source, once a source without data has emptied the player.
	[Fact]
	public async Task ExceptionOfANoneHandlerAfterTheSourceIsAppliedIsReportedThroughMediaFailed()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);
		var handlerException = new InvalidOperationException("The StateChanged handler of the app failed.");

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var player = GetPlayer(mediaElement);
			var isSettingTheSource = false;
			mediaElement.StateChanged += (_, e) =>
			{
				if (isSettingTheSource && e.NewState is MediaElementState.None)
				{
					throw handlerException;
				}
			};

			isSettingTheSource = true;
			var setterException = Record.Exception(() => mediaElement.Source = new UriMediaSource());
			isSettingTheSource = false;

			Assert.Null(setterException);
			AssertReportsTheExceptionOfTheHandler(recorder, handlerException);
			Assert.Equal(0, player.MediaItemCount);
			Assert.Equal(MediaElementState.None, mediaElement.CurrentState);
		});
	}

	// Like iOS, Mac Catalyst and Windows, Android opens the media once the player has loaded it and can play it, not while the source is applied:
	// MediaOpened comes after Playing or Paused, with the duration known, and the player ready.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task MediaOpenedIsRaisedOnceThePlayerIsReadyWithTheStateAndTheDuration(bool shouldAutoPlay)
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldAutoPlay = shouldAutoPlay);
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			(MediaElementState State, TimeSpan Duration, int PlaybackState)? stateAtMediaOpened = null;
			mediaElement.MediaOpened += (_, _) => stateAtMediaOpened = (mediaElement.CurrentState, mediaElement.Duration, player.PlaybackState);

			mediaElement.Source = MediaSource.FromResource(toneAsset);

			// The source is applied, and the player has started to load the media: it is not ready yet.
			Assert.Equal(0, recorder.OpenedCount);
			Assert.Equal(MediaElementState.Buffering, mediaElement.CurrentState);

			await WaitUntilAsync(() => recorder.OpenedCount > 0, "MediaOpened was never raised.");

			var expectedState = shouldAutoPlay ? MediaElementState.Playing : MediaElementState.Paused;
			Assert.NotNull(stateAtMediaOpened);
			AotSafeAssert.Equal((expectedState, toneDuration, PlayerConsts.StateReady), stateAtMediaOpened.Value);
			Assert.Equal(1, recorder.OpenedCount);
		});
	}

	// The player is ready again after every seek, and after Play() prepares a stopped player: the media opened once, when it was loaded.
	[Fact]
	public async Task MediaOpenedIsRaisedOncePerSource()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			await WaitForStateAsync(mediaElement, MediaElementState.Paused);

			mediaElement.Play();
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);
			mediaElement.Pause();
			await WaitForStateAsync(mediaElement, MediaElementState.Paused);
			await mediaElement.SeekTo(TimeSpan.FromSeconds(1));
			mediaElement.Stop();
			await WaitForStateAsync(mediaElement, MediaElementState.Stopped);
			mediaElement.Play();
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);

			Assert.Equal(1, recorder.OpenedCount);

			mediaElement.Source = MediaSource.FromResource(shortToneAsset);

			await WaitUntilAsync(() => recorder.OpenedCount == 2, "The second source never opened.");
			Assert.Equal(shortToneDuration, mediaElement.Duration);
		});
	}

	// A playlist: a MediaEnded handler sets the next Source. That media opens once, when the player is ready with it, in the state it plays in
	// and with its own duration.
	// Catches: MediaOpened raised while the update applies the next source, in Opening and with the duration of the media that ended.
	[Fact]
	public async Task SourceSetByAMediaEndedHandlerOpensOnceThePlayerIsReadyWithItsMedia()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldAutoPlay = true);
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			var hasSetTheNextSource = false;
			List<(MediaElementState State, TimeSpan Duration, int PlaybackState)> statesAtMediaOpened = [];
			mediaElement.MediaOpened += (_, _) => statesAtMediaOpened.Add((mediaElement.CurrentState, mediaElement.Duration, player.PlaybackState));
			mediaElement.MediaEnded += (_, _) =>
			{
				if (!hasSetTheNextSource)
				{
					hasSetTheNextSource = true;
					mediaElement.Source = MediaSource.FromResource(toneAsset);
				}
			};

			mediaElement.Source = MediaSource.FromResource(shortToneAsset);

			await WaitUntilAsync(() => recorder.OpenedCount > 1, "The source that the MediaEnded handler set never opened.");

			Assert.True(hasSetTheNextSource);
			Assert.Equal(2, statesAtMediaOpened.Count);
			AotSafeAssert.Equal((MediaElementState.Playing, toneDuration, PlayerConsts.StateReady), statesAtMediaOpened[1]);
			Assert.EndsWith(toneAsset, player.CurrentMediaItem?.MediaId);
			Assert.Equal(2, recorder.OpenedCount);
		});
	}

	// Without artwork the update applies the next source inside the MediaEnded handler, so the ended state must not be applied after it.
	// Catches: Stopped applied over the Opening of the source that the handler set (#3491).
	[Fact]
	public async Task SourceSetByAMediaEndedHandlerIsNotReportedAsStopped()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldAutoPlay = true);
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var hasSetTheNextSource = false;
			EventHandler setTheNextSource = (_, _) =>
			{
				if (!hasSetTheNextSource)
				{
					hasSetTheNextSource = true;
					mediaElement.Source = MediaSource.FromResource(toneAsset);
				}
			};
			mediaElement.MediaEnded += setTheNextSource;

			// Act
			mediaElement.Source = MediaSource.FromResource(shortToneAsset);
			await WaitUntilAsync(() => recorder.OpenedCount > 1, "The source that the MediaEnded handler set never opened.");

			// Assert
			Assert.DoesNotContain((MediaElementState.Opening, MediaElementState.Stopped), recorder.Transitions);

			// MediaElement holds its handlers weakly, so a garbage collection before the media ends would take this one
			GC.KeepAlive(setTheNextSource);
		});
	}

	// Catches: Stopped applied over the None of a Source that the handler removed.
	[Fact]
	public async Task SourceRemovedByAMediaEndedHandlerLeavesTheStateNone()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldAutoPlay = true);
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			mediaElement.MediaEnded += (_, _) => mediaElement.Source = null;

			// Act
			mediaElement.Source = MediaSource.FromResource(shortToneAsset);
			await WaitUntilAsync(() => recorder.EndedCount > 0, "The media never ended.");
			var isStateChanged = await AssertHelpers.Wait(() => mediaElement.CurrentState is not MediaElementState.None, timeout: 1000);

			// Assert
			Assert.False(isStateChanged, $"State after the Source was removed: {mediaElement.CurrentState}.");
		});
	}

	// Media that a newer source replaces before it is ready never opens, and the newer source opens once.
	[Fact]
	public async Task MediaReplacedBeforeItIsReadyNeverOpens()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);

			// Same main-thread turn: the player is still loading the first source when the second replaces it.
			mediaElement.Source = MediaSource.FromResource(videoAsset);
			Assert.Equal(PlayerConsts.StateBuffering, player.PlaybackState);
			mediaElement.Source = MediaSource.FromResource(shortToneAsset);

			await WaitUntilAsync(() => recorder.OpenedCount > 0, "The second source never opened.");

			Assert.Equal(1, recorder.OpenedCount);
			Assert.Equal(shortToneDuration, mediaElement.Duration);
			Assert.EndsWith(shortToneAsset, player.CurrentMediaItem!.MediaId);
		});
	}

	// With artwork the update has awaited its download by the time ExoPlayer takes the source, so the Source that the Buffering handler sets is
	// applied at once (MAUI defers only a Source that is set while the Source is being set).
	[Fact]
	public async Task SourceSetByABufferingHandlerWhileThePlayerTakesTheSourceReplacesIt()
	{
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/art.png"] = (await ReadAssetAsync(artworkAsset), "image/png") });
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.MetadataArtworkUrl = server.GetUri("/art.png").ToString());
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			var hasReplacedTheSource = false;
			mediaElement.StateChanged += (_, e) =>
			{
				if (!hasReplacedTheSource && e.NewState is MediaElementState.Buffering)
				{
					hasReplacedTheSource = true;
					mediaElement.Source = MediaSource.FromResource(shortToneAsset);
				}
			};

			mediaElement.Source = MediaSource.FromResource(toneAsset);

			// Only the source that the Buffering handler set opens: the player replaced the first one before it was ready.
			await WaitUntilAsync(() => player.CurrentMediaItem?.MediaId?.EndsWith(shortToneAsset, StringComparison.Ordinal) is true, "The source that the Buffering handler set never reached the player.");
			await WaitForStateAsync(mediaElement, MediaElementState.Paused);
			await WaitUntilAsync(() => recorder.OpenedCount > 0, "The source that the Buffering handler set never opened.");
			Assert.True(hasReplacedTheSource);
			Assert.Equal(1, recorder.OpenedCount);
			Assert.Empty(recorder.FailureMessages);
		});
	}

	// ExoPlayer delivers OnPlayerStateChanged and OnPlaybackStateChanged of the ready state one after the other. A Paused handler, raised from the
	// first, sets a source without artwork, whose update hands its media to the player at once: the ready state that the second callback then
	// reports is that of the replaced media. It must not open the new media while the player is still loading it.
	// Catches: MediaOpened raised for the ready state of the replaced media, which also left the new media to never open.
	[Fact]
	public async Task SourceSetByAPausedHandlerOpensOnlyWhenThePlayerIsReadyWithItsMedia()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			var hasReplacedTheSource = false;
			(int PlaybackState, string? MediaId)? stateAtMediaOpened = null;
			mediaElement.MediaOpened += (_, _) => stateAtMediaOpened ??= (player.PlaybackState, player.CurrentMediaItem?.MediaId);
			mediaElement.StateChanged += (_, e) =>
			{
				if (!hasReplacedTheSource && e.NewState is MediaElementState.Paused)
				{
					hasReplacedTheSource = true;
					mediaElement.Source = MediaSource.FromResource(shortToneAsset);
				}
			};

			mediaElement.Source = MediaSource.FromResource(toneAsset);

			await WaitUntilAsync(() => hasReplacedTheSource && recorder.OpenedCount > 0, "The source that the Paused handler set never opened.");
			Assert.Equal(1, recorder.OpenedCount);
			Assert.NotNull(stateAtMediaOpened);
			Assert.Equal(PlayerConsts.StateReady, stateAtMediaOpened.Value.PlaybackState);
			Assert.EndsWith(shortToneAsset, stateAtMediaOpened.Value.MediaId);
			Assert.Equal(shortToneDuration, mediaElement.Duration);
		});
	}

	// "A failed load keeps waiting": the player keeps the media of a source that failed to load, and a Play() prepares it again. Once the media
	// can be loaded, it opens, once, when the player is ready with it.
	// Catches: a failed load that stopped waiting for its media to open, or that opened it before the player was ready.
	[Fact]
	public async Task SourceThatFailedOpensOnceWhenPlayRetriesItAndThePlayerIsReady()
	{
		var tone = await ReadAssetAsync(toneAsset);
		var routes = new System.Collections.Concurrent.ConcurrentDictionary<string, (byte[] Body, string ContentType)>();
		using var server = new LoopbackHttpServer(routes);
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromUri(server.GetUri("/late.wav")));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			int? playbackStateAtMediaOpened = null;
			mediaElement.MediaOpened += (_, _) => playbackStateAtMediaOpened ??= player.PlaybackState;

			await WaitUntilAsync(() => recorder.FailureMessages.Count > 0, "MediaFailed was never raised.");
			Assert.Equal(MediaElementState.Failed, mediaElement.CurrentState);
			Assert.Equal(0, recorder.OpenedCount);

			// The server has the media now, and Play() retries the source that failed.
			routes["/late.wav"] = (tone, "audio/wav");
			mediaElement.Play();

			await WaitUntilAsync(() => recorder.OpenedCount > 0, "The source never opened after Play() retried it.");
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);
			Assert.Equal(1, recorder.OpenedCount);
			AotSafeAssert.Equal<int?>(PlayerConsts.StateReady, playbackStateAtMediaOpened);
			Assert.Equal(toneDuration, mediaElement.Duration);
			Assert.Single(recorder.FailureMessages);
		});
	}

	// A seek made before the media opens completes on the ready state that opens it, and its SeekCompleted handler can run while ExoPlayer still
	// delivers that state. An app can disconnect the MediaElement from that handler; the disconnection releases the player. The media then no
	// longer opens, and the rest of the ready state must not touch the released player.
	// Catches: the ready state reading the state of the released player, which throws through ExoPlayer and ends the app.
	[Fact]
	public async Task DisconnectingFromASeekCompletedHandlerBeforeTheMediaOpensLeavesItUnopened()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			var hasDisconnected = false;
			mediaElement.SeekCompleted += (_, _) =>
			{
				if (!hasDisconnected)
				{
					hasDisconnected = true;
					mediaElement.Handler?.DisconnectHandler();
				}
			};

			// Same main-thread turn: the seek is made while the player is still loading the media.
			mediaElement.Source = MediaSource.FromResource(toneAsset);
			Assert.Equal(PlayerConsts.StateBuffering, player.PlaybackState);
			var seekTask = mediaElement.SeekTo(TimeSpan.FromSeconds(1));

			await seekTask.WaitAsync(TimeSpan.FromSeconds(10));
			await AssertHelpers.Wait(() => recorder.OpenedCount > 0, timeout: 2000);

			Assert.True(hasDisconnected, "SeekCompleted was never raised.");
			Assert.Null(mediaElement.Handler);
			Assert.Equal(0, recorder.OpenedCount);
		});
	}

	// A seek made before the media opens completes on the ready state that opens it. A SeekCompleted handler that pauses the player changes
	// PlayWhenReady, which ExoPlayer reports only after that ready state: MediaOpened must report the state the media opens in.
	// Catches: the ready state applying the state of before the handler, so that MediaOpened reported Playing for a paused player.
	[Fact]
	public async Task PausingFromASeekCompletedHandlerBeforeTheMediaOpensOpensItPaused()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldAutoPlay = true);
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			var hasPaused = false;
			(MediaElementState State, bool PlayWhenReady)? stateAtMediaOpened = null;
			mediaElement.MediaOpened += (_, _) => stateAtMediaOpened ??= (mediaElement.CurrentState, player.PlayWhenReady);
			mediaElement.SeekCompleted += (_, _) =>
			{
				if (!hasPaused)
				{
					hasPaused = true;
					mediaElement.Pause();
				}
			};

			// Same main-thread turn: the seek is made while the player is still loading the media.
			mediaElement.Source = MediaSource.FromResource(toneAsset);
			Assert.Equal(PlayerConsts.StateBuffering, player.PlaybackState);
			var seekTask = mediaElement.SeekTo(TimeSpan.FromSeconds(1));

			await seekTask.WaitAsync(TimeSpan.FromSeconds(10));
			await WaitUntilAsync(() => recorder.OpenedCount > 0, "The media never opened.");

			Assert.True(hasPaused, "SeekCompleted was never raised.");
			Assert.NotNull(stateAtMediaOpened);
			AotSafeAssert.Equal((MediaElementState.Paused, false), stateAtMediaOpened.Value);
			await WaitForStateAsync(mediaElement, MediaElementState.Paused);
			Assert.Equal(1, recorder.OpenedCount);
		});
	}

	// Stop() while the media loads idles the player before it is ready: the media has not opened then, and opens once Play() has made the
	// player ready again.
	// Catches: MediaOpened raised for the stopped player, or a pending open that the stop lost, so that the media never opened on Play().
	[Fact]
	public async Task StoppingBeforeTheMediaOpensOpensItOnPlay()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			(MediaElementState State, TimeSpan Duration, int PlaybackState)? stateAtMediaOpened = null;
			mediaElement.MediaOpened += (_, _) => stateAtMediaOpened ??= (mediaElement.CurrentState, mediaElement.Duration, player.PlaybackState);

			// Same main-thread turn: the player is still loading the media when it stops.
			mediaElement.Source = MediaSource.FromResource(toneAsset);
			Assert.Equal(PlayerConsts.StateBuffering, player.PlaybackState);
			mediaElement.Stop();

			await WaitForStateAsync(mediaElement, MediaElementState.Stopped);
			await AssertHelpers.Wait(() => recorder.OpenedCount > 0, timeout: 1000);
			Assert.Equal(0, recorder.OpenedCount);
			Assert.Equal(PlayerConsts.StateIdle, player.PlaybackState);

			mediaElement.Play();

			await WaitUntilAsync(() => recorder.OpenedCount > 0, "The media never opened after Play() prepared the stopped player again.");
			Assert.NotNull(stateAtMediaOpened);
			AotSafeAssert.Equal((MediaElementState.Playing, toneDuration, PlayerConsts.StateReady), stateAtMediaOpened.Value);
			Assert.Equal(1, recorder.OpenedCount);
		});
	}

	// The ready state that opens the media raises Paused when a SeekCompleted handler paused an autoplaying player. A handler of that Paused
	// that stops the player leaves it idle: the media has not opened then, and opens once Play() has made the player ready again.
	// Catches: MediaOpened raised for a stopped player, after which the pending open was lost and the media never opened on Play().
	[Fact]
	public async Task StoppingFromAPausedHandlerBeforeTheMediaOpensOpensItOnPlay()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldAutoPlay = true);
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			var hasPaused = false;
			var hasStopped = false;
			int? playbackStateAtMediaOpened = null;
			mediaElement.MediaOpened += (_, _) => playbackStateAtMediaOpened ??= player.PlaybackState;
			mediaElement.StateChanged += (_, e) =>
			{
				if (hasPaused && !hasStopped && e.NewState is MediaElementState.Paused)
				{
					hasStopped = true;
					mediaElement.Stop();
				}
			};
			mediaElement.SeekCompleted += (_, _) =>
			{
				if (!hasPaused)
				{
					hasPaused = true;
					mediaElement.Pause();
				}
			};

			// Same main-thread turn: the seek is made while the player is still loading the media.
			mediaElement.Source = MediaSource.FromResource(toneAsset);
			Assert.Equal(PlayerConsts.StateBuffering, player.PlaybackState);
			var seekTask = mediaElement.SeekTo(TimeSpan.FromSeconds(1));

			await seekTask.WaitAsync(TimeSpan.FromSeconds(10));
			await WaitUntilAsync(() => hasStopped, "The Paused handler never stopped the player.");
			await WaitForStateAsync(mediaElement, MediaElementState.Stopped);
			await AssertHelpers.Wait(() => recorder.OpenedCount > 0, timeout: 1000);
			Assert.Equal(0, recorder.OpenedCount);
			Assert.Equal(PlayerConsts.StateIdle, player.PlaybackState);

			mediaElement.Play();

			await WaitUntilAsync(() => recorder.OpenedCount > 0, "The media never opened after Play() prepared the stopped player again.");
			AotSafeAssert.Equal<int?>(PlayerConsts.StateReady, playbackStateAtMediaOpened);
			Assert.Equal(1, recorder.OpenedCount);
			Assert.Equal(toneDuration, mediaElement.Duration);
		});
	}

	// The counterpart of the test above: the handler of that Paused plays the player again. ExoPlayer reports that change of PlayWhenReady only
	// after the callback that opens the media, which must then open in the state the media opens in.
	// Catches: MediaOpened reporting Paused while the player plays, because it was raised before ExoPlayer reported the change.
	[Fact]
	public async Task PlayingFromAPausedHandlerBeforeTheMediaOpensOpensItPlaying()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldAutoPlay = true);
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			var hasPaused = false;
			var hasPlayed = false;
			(MediaElementState State, bool PlayWhenReady)? stateAtMediaOpened = null;
			mediaElement.MediaOpened += (_, _) => stateAtMediaOpened ??= (mediaElement.CurrentState, player.PlayWhenReady);
			mediaElement.StateChanged += (_, e) =>
			{
				if (hasPaused && !hasPlayed && e.NewState is MediaElementState.Paused)
				{
					hasPlayed = true;
					mediaElement.Play();
				}
			};
			mediaElement.SeekCompleted += (_, _) =>
			{
				if (!hasPaused)
				{
					hasPaused = true;
					mediaElement.Pause();
				}
			};

			// Same main-thread turn: the seek is made while the player is still loading the media.
			mediaElement.Source = MediaSource.FromResource(toneAsset);
			Assert.Equal(PlayerConsts.StateBuffering, player.PlaybackState);
			var seekTask = mediaElement.SeekTo(TimeSpan.FromSeconds(1));

			await seekTask.WaitAsync(TimeSpan.FromSeconds(10));
			await WaitUntilAsync(() => recorder.OpenedCount > 0, "The media never opened.");

			Assert.True(hasPlayed, "The Paused handler never played the player.");
			Assert.NotNull(stateAtMediaOpened);
			AotSafeAssert.Equal((MediaElementState.Playing, true), stateAtMediaOpened.Value);
			await WaitUntilAsync(() => player.IsPlaying, "The player never played.");
			Assert.Equal(1, recorder.OpenedCount);
		});
	}

	// The media opens after it sets the duration and the position, whose PropertyChanged handlers can stop the player too: a SeekCompleted
	// handler that resets the duration makes the opening set it again. The stopped player keeps its source, and the media opens on Play().
	// Catches: MediaOpened raised for a stopped player after those assignments, after which the media never opened on Play().
	[Fact]
	public async Task StoppingFromADurationHandlerBeforeTheMediaOpensOpensItOnPlay()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			var hasResetTheDuration = false;
			var hasStopped = false;
			int? playbackStateAtMediaOpened = null;
			mediaElement.MediaOpened += (_, _) => playbackStateAtMediaOpened ??= player.PlaybackState;
			mediaElement.PropertyChanged += (_, e) =>
			{
				if (hasResetTheDuration && !hasStopped && e.PropertyName == nameof(MediaElement.Duration) && mediaElement.Duration > TimeSpan.Zero)
				{
					hasStopped = true;
					mediaElement.Stop();
				}
			};
			mediaElement.SeekCompleted += (_, _) =>
			{
				if (!hasResetTheDuration)
				{
					((IMediaElement)mediaElement).Duration = TimeSpan.Zero;
					hasResetTheDuration = true;
				}
			};

			// Same main-thread turn: the seek is made while the player is still loading the media.
			mediaElement.Source = MediaSource.FromResource(toneAsset);
			Assert.Equal(PlayerConsts.StateBuffering, player.PlaybackState);
			var seekTask = mediaElement.SeekTo(TimeSpan.FromSeconds(1));

			await seekTask.WaitAsync(TimeSpan.FromSeconds(10));
			await WaitUntilAsync(() => hasStopped, "The Duration handler never stopped the player.");
			await WaitForStateAsync(mediaElement, MediaElementState.Stopped);
			await AssertHelpers.Wait(() => recorder.OpenedCount > 0, timeout: 1000);
			Assert.Equal(0, recorder.OpenedCount);
			Assert.Equal(PlayerConsts.StateIdle, player.PlaybackState);

			mediaElement.Play();

			await WaitUntilAsync(() => recorder.OpenedCount > 0, "The media never opened after Play() prepared the stopped player again.");
			AotSafeAssert.Equal<int?>(PlayerConsts.StateReady, playbackStateAtMediaOpened);
			Assert.Equal(1, recorder.OpenedCount);
			Assert.Equal(toneDuration, mediaElement.Duration);
		});
	}

	// MediaOpened is raised from ExoPlayer's callback of the ready state. Its handler plays the media right there.
	// Catches: a Play() made from inside the callback that ExoPlayer ignores or that leaves the MediaElement in another state than the player.
	[Fact]
	public async Task PlayingFromAMediaOpenedHandlerPlaysTheMedia()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			int? playbackStateAtMediaOpened = null;
			mediaElement.MediaOpened += (_, _) =>
			{
				playbackStateAtMediaOpened ??= player.PlaybackState;
				mediaElement.Play();
			};

			mediaElement.Source = MediaSource.FromResource(toneAsset);

			await WaitUntilAsync(() => recorder.OpenedCount > 0, "The media never opened.");
			AotSafeAssert.Equal<int?>(PlayerConsts.StateReady, playbackStateAtMediaOpened);
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);
			await WaitUntilAsync(() => player.IsPlaying, "The player never played.");
			await WaitUntilAsync(() => player.CurrentPosition > 500, "The playback never advanced.");
			Assert.Equal(MediaElementState.Playing, mediaElement.CurrentState);
			Assert.Equal(1, recorder.OpenedCount);
		});
	}

	// MediaOpened is raised from ExoPlayer's callback of the ready state, after the seek that this ready state completes. Its handler seeks
	// right there: that seek completes on a later ready state.
	// Catches: a SeekTo() made from inside the callback that never completes, or that the ready state of the opening completes before the seek.
	[Fact]
	public async Task SeekingFromAMediaOpenedHandlerCompletesTheSeek()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			Task? seekTask = null;
			int? playbackStateAtMediaOpened = null;
			(int PlaybackState, long Position)? playerStateAtSeekCompleted = null;
			mediaElement.MediaOpened += (_, _) =>
			{
				playbackStateAtMediaOpened ??= player.PlaybackState;
				seekTask ??= mediaElement.SeekTo(TimeSpan.FromMilliseconds(1500));
			};
			mediaElement.SeekCompleted += (_, _) => playerStateAtSeekCompleted ??= (player.PlaybackState, player.CurrentPosition);

			mediaElement.Source = MediaSource.FromResource(toneAsset);

			await WaitUntilAsync(() => seekTask is not null, "The media never opened.");
			await seekTask!.WaitAsync(TimeSpan.FromSeconds(10));

			AotSafeAssert.Equal<int?>(PlayerConsts.StateReady, playbackStateAtMediaOpened);
			Assert.Equal(1, recorder.SeekCompletedCount);
			Assert.NotNull(playerStateAtSeekCompleted);
			Assert.Equal(PlayerConsts.StateReady, playerStateAtSeekCompleted.Value.PlaybackState);
			Assert.InRange(playerStateAtSeekCompleted.Value.Position, 1300, 1700);
			Assert.Equal(1, recorder.OpenedCount);
		});
	}

	// The seek above, after the media waited for a change of PlayWhenReady that never opened it: a Duration handler of the opening plays the
	// player, and the Playing handler of that change stops it. The stopped player keeps its source, and the media opens once Play() made the
	// player ready again. Its MediaOpened handler seeks, and only the ready state that ends that seek completes it.
	// Catches: the media waiting for PlayWhenReady through the stop, so that the next ready state opened it in OnPlayerStateChanged, before
	// OnPlaybackStateChanged completed the seek that its MediaOpened handler had just started, while that seek still buffered.
	[Fact]
	public async Task SeekingFromAMediaOpenedHandlerAfterAStopThatInterruptedTheOpeningCompletesTheSeek()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			var hasResetTheDuration = false;
			var hasPlayed = false;
			var hasStopped = false;
			Task? seekTask = null;
			(int PlaybackState, long Position)? playerStateAtSeekCompleted = null;
			mediaElement.MediaOpened += (_, _) => seekTask ??= mediaElement.SeekTo(TimeSpan.FromMilliseconds(1500));
			mediaElement.PropertyChanged += (_, e) =>
			{
				if (hasResetTheDuration && !hasPlayed && e.PropertyName == nameof(MediaElement.Duration) && mediaElement.Duration > TimeSpan.Zero)
				{
					hasPlayed = true;
					mediaElement.Play();
				}
			};
			mediaElement.StateChanged += (_, e) =>
			{
				if (hasPlayed && !hasStopped && e.NewState is MediaElementState.Playing)
				{
					hasStopped = true;
					mediaElement.Stop();
				}
			};
			mediaElement.SeekCompleted += (_, _) =>
			{
				if (!hasResetTheDuration)
				{
					((IMediaElement)mediaElement).Duration = TimeSpan.Zero;
					hasResetTheDuration = true;
				}
				else if (seekTask is not null)
				{
					playerStateAtSeekCompleted ??= (player.PlaybackState, player.CurrentPosition);
				}
			};

			// Same main-thread turn: the seek is made while the player is still loading the media.
			mediaElement.Source = MediaSource.FromResource(toneAsset);
			Assert.Equal(PlayerConsts.StateBuffering, player.PlaybackState);
			var firstSeekTask = mediaElement.SeekTo(TimeSpan.FromSeconds(1));

			await firstSeekTask.WaitAsync(TimeSpan.FromSeconds(10));
			await WaitUntilAsync(() => hasStopped, "The Playing handler never stopped the player.");
			await WaitForStateAsync(mediaElement, MediaElementState.Stopped);
			Assert.Equal(PlayerConsts.StateIdle, player.PlaybackState);
			Assert.Equal(0, recorder.OpenedCount);

			mediaElement.Play();

			await WaitUntilAsync(() => seekTask is not null, "The media never opened after Play() prepared the stopped player again.");
			await seekTask!.WaitAsync(TimeSpan.FromSeconds(10));

			Assert.NotNull(playerStateAtSeekCompleted);
			Assert.Equal(PlayerConsts.StateReady, playerStateAtSeekCompleted.Value.PlaybackState);
			Assert.InRange(playerStateAtSeekCompleted.Value.Position, 1300, 1800);
			Assert.Equal(2, recorder.SeekCompletedCount);
			Assert.Equal(1, recorder.OpenedCount);
		});
	}

	// The update of a source with artwork waits for the artwork before it hands the media to the player, and the media of the previous source
	// must not open meanwhile. The update empties the player once Opening is raised, so that media never becomes ready; the reset of the pending
	// open in PlatformUpdateSource only matters if the player kept it. The test waits for either before it checks that nothing opened.
	// Catches: the media of the previous source opening while the artwork downloads, or the new source not opening once the artwork arrives.
	[Fact]
	public async Task PreviousMediaDoesNotOpenWhileTheArtworkOfTheNewSourceDownloads()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/art.png"] = (artwork, "image/png") });
		var heldArtworkResponse = server.HoldResponses("/art.png");
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);

			// Act
			// Same main-thread turn: the player is still loading the first media when the second source replaces it.
			mediaElement.Source = MediaSource.FromResource(toneAsset);
			Assert.Equal(PlayerConsts.StateBuffering, player.PlaybackState);
			mediaElement.MetadataArtworkUrl = server.GetUri("/art.png").ToString();
			mediaElement.Source = MediaSource.FromResource(shortToneAsset);

			await WaitUntilAsync(() => server.HasRequest("GET", "/art.png"), "The artwork of the second source was never requested.");
			Assert.False(server.HasRequest("HEAD", "/art.png"));
			await WaitUntilAsync(() => player.PlaybackState == PlayerConsts.StateReady || player.MediaItemCount == 0, "The first media never became ready.");
			await AssertHelpers.Wait(() => recorder.OpenedCount > 0, timeout: 1000);

			// Assert
			Assert.Equal(0, recorder.OpenedCount);

			// Act
			heldArtworkResponse.SetResult();

			// Assert
			await WaitUntilAsync(() => recorder.OpenedCount > 0, "The second source never opened.");
			Assert.Equal(1, recorder.OpenedCount);
			Assert.Equal(shortToneDuration, mediaElement.Duration);
			Assert.EndsWith(shortToneAsset, player.CurrentMediaItem!.MediaId);
		});
	}

	static void AssertReportsTheExceptionOfTheHandler(MediaElementRecorder recorder, Exception handlerException)
	{
		var failure = Assert.Single(recorder.FailureMessages);
		Assert.EndsWith($": {handlerException.GetType().FullName}: {handlerException.Message}", failure);
		AotSafeAssert.DoesNotContain(MediaElementState.Failed, recorder.States);
	}

	static MediaSource CreateEmptySource(EmptySourceKind kind) => kind switch
	{
		EmptySourceKind.UriWithoutUri => new UriMediaSource(),
		EmptySourceKind.FileWithoutPath => new FileMediaSource(),
		EmptySourceKind.FileWithWhitespacePath => new FileMediaSource { Path = "   " },
		EmptySourceKind.ResourceWithoutPath => new ResourceMediaSource(),
		EmptySourceKind.StreamWithoutStream => new StreamMediaSource(),
		_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
	};

	// The factory is private state of the manager; it is a Java peer, so its Handle going to zero shows that it was disposed.
	static StreamDataSourceFactory? GetStreamDataSourceFactory(MediaManager manager) =>
		(StreamDataSourceFactory?)GetPrivateField(manager, "currentStreamDataSourceFactory");

	static object? GetPrivateField(MediaManager manager, string name) =>
		typeof(MediaManager).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(manager);

	sealed class UnsupportedMediaSource : MediaSource;
}