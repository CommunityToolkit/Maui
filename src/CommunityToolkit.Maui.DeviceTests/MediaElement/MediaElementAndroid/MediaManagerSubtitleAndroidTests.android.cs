using System.Text;
using Android.Views;
using AndroidX.Media3.Common;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.MediaElementAndroid)]
[Collection(TestCollections.DisableParallelization)]
public class MediaManagerSubtitleAndroidTests : MediaElementAndroidTestBase
{
	const string playlistType = "application/vnd.apple.mpegurl";

	// ExoPlayer takes the tracks from the manifest, so the test needs no segments
	const string dashManifest = """
		<?xml version="1.0" encoding="UTF-8"?>
		<MPD xmlns="urn:mpeg:dash:schema:mpd:2011" type="static" mediaPresentationDuration="PT2S" minBufferTime="PT1S" profiles="urn:mpeg:dash:profile:isoff-live:2011">
			<Period>
				<AdaptationSet id="1" contentType="video" mimeType="video/mp4">
					<Accessibility schemeIdUri="urn:scte:dash:cc:cea-608:2015" />
					<SegmentTemplate initialization="init.mp4" media="$Number$.m4s" duration="2" startNumber="1" />
					<Representation id="1" bandwidth="800000" codecs="avc1.42c01e" width="320" height="180" />
				</AdaptationSet>
			</Period>
		</MPD>
		""";

	[Theory]
	[InlineData("/subtitles.m3u8", false)]
	[InlineData("/subtitles.m3u8", true)]
	[InlineData("/closed-captions.m3u8", false)]
	[InlineData("/closed-captions-without-channel.mpd", false)]
	public async Task SubtitleButtonIsShownForAStreamThatDeclaresSubtitles(string playlist, bool hasHttpHeaders)
	{
		// Arrange
		SkipWhereTheVideoDecoderIsUnreliable();
		SetupProbeBuilder();
		using var server = await StartServerAsync();
		var source = new UriMediaSource { Uri = server.GetUri(playlist) };
		if (hasHttpHeaders)
		{
			source.HttpHeaders["X-Device-Test"] = "1";
		}

		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);
		await HostAsync(mediaElement, async _ =>
		{
			// Act
			mediaElement.Source = source;

			// Assert
			await WaitUntilAsync(() => IsSubtitleButtonShown(mediaElement), () => $"The subtitle button was never shown ({DescribePlayback(mediaElement)}).", videoWaitTimeout);
		});
	}

	[Fact]
	public async Task SubtitleButtonStaysHiddenForAStreamThatDeclaresNoCaptions()
	{
		// Arrange
		SkipWhereTheVideoDecoderIsUnreliable();
		SetupProbeBuilder();
		using var server = await StartServerAsync();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);
		await HostAsync(mediaElement, async _ =>
		{
			// Act
			mediaElement.Source = MediaSource.FromUri(server.GetUri("/video.m3u8"));
			await WaitUntilAsync(() => HasTextTrack(mediaElement), () => $"The player never reported its undeclared closed captions ({DescribePlayback(mediaElement)}).", videoWaitTimeout);

			// Assert
			Assert.False(IsSubtitleButtonShown(mediaElement));
		});
	}

	[Fact]
	public async Task SubtitleButtonIsHiddenAgainWhenTheNextMediaHasNoSubtitles()
	{
		// Arrange
		SkipWhereTheVideoDecoderIsUnreliable();
		SetupProbeBuilder();
		using var server = await StartServerAsync();
		var tonePath = await CopyAssetToCacheAsync(toneAsset);
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldShowPlaybackControls = true);
		await HostAsync(mediaElement, async _ =>
		{
			mediaElement.Source = MediaSource.FromUri(server.GetUri("/subtitles.m3u8"));
			await WaitUntilAsync(() => IsSubtitleButtonShown(mediaElement), () => $"The subtitle button was never shown ({DescribePlayback(mediaElement)}).", videoWaitTimeout);
			using var recorder = new MediaElementRecorder(mediaElement);

			// Act
			mediaElement.Source = MediaSource.FromFile(tonePath);
			await WaitUntilLoadedAsync(mediaElement, recorder);

			// Assert
			Assert.False(IsSubtitleButtonShown(mediaElement));
		});
	}

	static bool IsSubtitleButtonShown(MediaElement mediaElement) =>
		GetPlayerView(mediaElement).FindViewById(Resource.Id.exo_subtitle)?.Visibility is ViewStates.Visible;

	static bool HasTextTrack(MediaElement mediaElement) => GetPlayer(mediaElement).CurrentTracks?.ContainsType(C.TrackTypeText) is true;

	static async Task<LoopbackHttpServer> StartServerAsync() => new(new Dictionary<string, (byte[], string)>
	{
		["/subtitles.m3u8"] = Playlist("#EXT-X-MEDIA:TYPE=SUBTITLES,GROUP-ID=\"subs\",NAME=\"English\",LANGUAGE=\"en\",URI=\"en.m3u8\"\n#EXT-X-STREAM-INF:BANDWIDTH=800000,SUBTITLES=\"subs\"\nvideo.m3u8\n"),
		["/closed-captions.m3u8"] = Playlist("#EXT-X-MEDIA:TYPE=CLOSED-CAPTIONS,GROUP-ID=\"cc\",NAME=\"English\",LANGUAGE=\"en\",INSTREAM-ID=\"CC1\"\n#EXT-X-STREAM-INF:BANDWIDTH=800000,CLOSED-CAPTIONS=\"cc\"\nvideo.m3u8\n"),
		["/closed-captions-without-channel.mpd"] = (Encoding.UTF8.GetBytes(dashManifest), "application/dash+xml"),
		["/video.m3u8"] = SegmentPlaylist("segment.ts"),
		["/en.m3u8"] = SegmentPlaylist("en.vtt"),
		["/en.vtt"] = (Encoding.UTF8.GetBytes("WEBVTT\n\n00:00:00.000 --> 00:00:02.000\nHello\n"), "text/vtt"),
		["/segment.ts"] = (await ReadAssetAsync("mediaplayer/segment.ts"), "video/MP2T"),
	});

	static (byte[] Body, string ContentType) SegmentPlaylist(string segment) =>
		Playlist($"#EXT-X-VERSION:3\n#EXT-X-TARGETDURATION:2\n#EXT-X-MEDIA-SEQUENCE:0\n#EXTINF:2.0,\n{segment}\n#EXT-X-ENDLIST\n");

	static (byte[] Body, string ContentType) Playlist(string content) => (Encoding.UTF8.GetBytes($"#EXTM3U\n{content}"), playlistType);
}
