using System.Reflection;
using System.Text;
using Android.App;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using AndroidX.Core.App;
using AndroidX.Media3.UI;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Media.Services;
using CommunityToolkit.Maui.Services;
using CommunityToolkit.Maui.Views;
using AColor = Android.Graphics.Color;
using ABitmap = Android.Graphics.Bitmap;
using AMediaController = Android.Media.Session.MediaController;
using AMediaMetadata = Android.Media.MediaMetadata;
using PlayerConsts = AndroidX.Media3.Common.BasePlayer.InterfaceConsts;

namespace CommunityToolkit.Maui.DeviceTests;

// A change of the artwork of loaded media: what the player view, the media session and the notification show, and what a replaced load does
[Category(TestCategory.MediaElementAndroid)]
[Collection(TestCollections.DisableParallelization)]
public class MediaManagerArtworkUpdateAndroidTests : MediaElementAndroidTestBase
{
	// Longer than any of these tests: a loop or an end of the media could redraw the poster by itself
	const int longAudioSeconds = 60;

	static readonly FieldInfo notificationBuilderField = typeof(MediaControlsService).GetField("notificationBuilder", BindingFlags.Instance | BindingFlags.NonPublic)!;
	static readonly FieldInfo notificationSessionField = typeof(MediaControlsService).GetField("notificationSession", BindingFlags.Instance | BindingFlags.NonPublic)!;

	[Fact]
	public async Task TheAudioPosterFollowsEveryChangeOfTheArtwork()
	{
		// Arrange
		var red = CreatePng(16, 16, AColor.Red);
		var blue = CreatePng(24, 12, AColor.Blue);
		var audioPath = await WriteToCacheAsync(CreateSilentWav(longAudioSeconds), "silence.wav");
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldAutoPlay = true;
			element.Source = MediaSource.FromFile(audioPath);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);
			var player = GetPlayer(mediaElement);
			await WaitUntilAsync(() => !player.CurrentTracks!.IsEmpty, "The tracks of the media were never known.");
			var artworkView = GetArtworkView(GetPlayerView(mediaElement));
			Assert.Equal(ViewStates.Invisible, artworkView.Visibility);
			var transitionCount = recorder.Transitions.Count;

			// Act
			mediaElement.MetadataArtworkSource = MediaSource.FromStream(new MemoryStream(red));

			// Assert
			await WaitUntilPosterShowsAsync(artworkView, AColor.Red, 16, 16);

			// Act
			mediaElement.MetadataArtworkSource = MediaSource.FromStream(new MemoryStream(blue));

			// Assert
			await WaitUntilPosterShowsAsync(artworkView, AColor.Blue, 24, 12);

			// Act
			mediaElement.MetadataArtworkSource = null;

			// Assert
			await WaitUntilAsync(() => artworkView.Visibility is ViewStates.Invisible, "The player view kept the poster of the artwork that was cleared.");
			Assert.True(player.IsPlaying);
			Assert.Equal(MediaElementState.Playing, mediaElement.CurrentState);
			Assert.Equal(transitionCount, recorder.Transitions.Count);
			Assert.Equal(1, recorder.OpenedCount);
		});
	}

	[Fact]
	public async Task ThePosterFollowsAnArtworkChangeInFullScreen()
	{
		// Arrange
		var audioPath = await WriteToCacheAsync(CreateSilentWav(longAudioSeconds), "silence.wav");
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldShowPlaybackControls = true;
			element.MetadataArtworkSource = MediaSource.FromStream(new MemoryStream(CreatePng(16, 16, AColor.Red)));
			element.Source = MediaSource.FromFile(audioPath);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var platformView = GetMauiMediaElement(mediaElement);
			var playerView = GetPlayerView(platformView);
			var artworkView = GetArtworkView(playerView);
			await WaitUntilPosterShowsAsync(artworkView, AColor.Red, 16, 16);
			var fullScreenButton = playerView.FindViewById(GetViewId(playerView, "exo_fullscreen"))!;
			fullScreenButton.PerformClick();
			Assert.Equal(0, platformView.ChildCount);

			// Act
			mediaElement.MetadataArtworkSource = MediaSource.FromStream(new MemoryStream(CreatePng(24, 12, AColor.Blue)));

			// Assert
			await WaitUntilPosterShowsAsync(artworkView, AColor.Blue, 24, 12);
			Assert.Equal(0, platformView.ChildCount);

			fullScreenButton.PerformClick();
		});
	}

	[Fact]
	public async Task AnArtworkChangeKeepsTheArtworkViewOfAVideoHidden()
	{
		SkipWhereTheVideoDecoderIsUnreliable();

		// Arrange
		var artwork = CreatePng(16, 16, AColor.Red);
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(videoAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async handler =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder, videoWaitTimeout);
			var playerView = GetPlayerView(mediaElement);
			var shutter = playerView.FindViewById(GetViewId(playerView, "exo_shutter"))!;
			await WaitUntilAsync(() => shutter.Visibility is ViewStates.Invisible, "The first frame of the video was never shown.", videoWaitTimeout);

			// Act
			mediaElement.MetadataArtworkSource = MediaSource.FromStream(new MemoryStream(artwork));
			await WaitUntilAsync(() => GetArtwork(mediaElement).SequenceEqual(artwork), "The loaded media never got the artwork.");
			await handler.Manager!.MetadataArtworkUpdateTask.WaitAsync(TimeSpan.FromSeconds(30));

			// Assert
			Assert.Equal(ViewStates.Invisible, GetArtworkView(playerView).Visibility);
			Assert.Equal(ViewStates.Invisible, shutter.Visibility);
			Assert.Equal(ViewStates.Visible, playerView.VideoSurfaceView!.Visibility);
		});
	}

	[Fact]
	public async Task AnArtworkChangeAlsoUpdatesTheTitleAndArtist()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataTitle = "First title";
			element.MetadataArtist = "First artist";
			element.MetadataArtworkSource = MediaSource.FromStream(new MemoryStream(CreatePng(16, 16, AColor.Red)));
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async handler =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			using var controller = new AMediaController(MauiContext.Context!, GetMediaSession(handler.Manager!)!.PlatformToken!);
			var newArtwork = CreatePng(24, 12, AColor.Blue);

			// Act
			mediaElement.MetadataTitle = "Second title";
			mediaElement.MetadataArtist = "Second artist";
			mediaElement.MetadataArtworkSource = MediaSource.FromStream(new MemoryStream(newArtwork));
			await WaitUntilAsync(() => GetArtwork(mediaElement).SequenceEqual(newArtwork), "The loaded media never got the new artwork.");

			// Assert
			var metadata = GetPlayer(mediaElement).CurrentMediaItem!.MediaMetadata!;
			Assert.Equal("Second title", metadata.Title?.ToString());
			Assert.Equal("Second artist", metadata.Artist?.ToString());
			await WaitUntilAsync(() => controller.Metadata is AMediaMetadata systemMetadata
					&& systemMetadata.GetString(AMediaMetadata.MetadataKeyTitle) == "Second title"
					&& systemMetadata.GetString(AMediaMetadata.MetadataKeyArtist) == "Second artist"
					&& HasColor(systemMetadata.GetBitmap(AMediaMetadata.MetadataKeyAlbumArt), AColor.Blue),
				"The media session never showed the new title, artist and artwork.");
			Assert.Equal(1, recorder.OpenedCount);
		});
	}

	[Fact]
	public async Task TheMediaNotificationFollowsAnArtworkChange()
	{
		// Arrange
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataTitle = "First title";
			element.MetadataArtist = "First artist";
			element.MetadataArtworkSource = MediaSource.FromStream(new MemoryStream(CreatePng(16, 16, AColor.Red)));
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			await WaitUntilAsync(() => IsNotificationShowing("First title", "First artist", AColor.Red),
				() => $"The notification never showed the media ({DescribeServiceNotification()}).");
			await PauseForTheNotificationRateAsync();

			// Act
			mediaElement.MetadataTitle = "Second title";
			mediaElement.MetadataArtist = "Second artist";
			mediaElement.MetadataArtworkSource = MediaSource.FromStream(new MemoryStream(CreatePng(16, 16, AColor.Blue)));

			// Assert
			await WaitUntilAsync(() => IsNotificationShowing("Second title", "Second artist", AColor.Blue),
				() => $"The notification never showed the change ({DescribeServiceNotification()}).");
		});
	}

	[Fact]
	public async Task AnArtworkChangeOfAnIdleElementLeavesTheNotificationOnThePlayingElement()
	{
		// Arrange
		var audioPath = await WriteToCacheAsync(CreateSilentWav(longAudioSeconds), "silence.wav");
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var idleElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataTitle = "Idle title";
			element.Source = MediaSource.FromResource(toneAsset);
		});
		var playingElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldAutoPlay = true;
			element.MetadataTitle = "Playing title";
			element.MetadataArtworkSource = MediaSource.FromStream(new MemoryStream(CreatePng(16, 16, AColor.Red)));
			element.Source = MediaSource.FromFile(audioPath);
		});
		using var idleRecorder = new MediaElementRecorder(idleElement);
		using var playingRecorder = new MediaElementRecorder(playingElement);

		await WithHandlerAsync(idleElement, async idleHandler =>
		{
			var idleConnection = GetServiceConnection(idleHandler.Manager!)!;
			await WaitUntilAsync(() => idleConnection.IsConnected, "The idle MediaManager never connected to MediaControlsService.");
			await WaitUntilLoadedAsync(idleElement, idleRecorder);

			await WithHandlerAsync(playingElement, async playingHandler =>
			{
				var playingConnection = GetServiceConnection(playingHandler.Manager!)!;
				await WaitUntilAsync(() => playingConnection.IsConnected, "The playing MediaManager never connected to MediaControlsService.");
				await WaitUntilLoadedAsync(playingElement, playingRecorder);
				await WaitForStateAsync(playingElement, MediaElementState.Playing);
				var newArtwork = CreatePng(16, 16, AColor.Blue);

				// Act
				idleElement.MetadataArtworkSource = MediaSource.FromStream(new MemoryStream(newArtwork));
				await WaitUntilAsync(() => GetArtwork(idleElement).SequenceEqual(newArtwork), "The idle media never got the artwork.");
				await idleHandler.Manager!.MetadataArtworkUpdateTask.WaitAsync(TimeSpan.FromSeconds(30));

				// Assert
				// What the service built is read, as Android shows a post later, or sheds it
				var service = playingConnection.Binder!.Service;
				Assert.Same(GetMediaSession(playingHandler.Manager!), notificationSessionField.GetValue(service));
				var notification = ((NotificationCompat.Builder)notificationBuilderField.GetValue(service)!).Build()!;
				Assert.Equal("Playing title", notification.Extras!.GetCharSequence(Notification.ExtraTitle)?.ToString());
				Assert.True(HasColor(GetLargeIconBitmap(notification), AColor.Red), "The notification lost the artwork of the playing media.");
			});
		});
	}

	// Media3 reports the tags of the media while the player still buffers: the element that connected to the service last must not keep the
	// notification from the one whose media then plays
	[Fact]
	public async Task TheTagsOfLoadingMediaTakeTheNotificationFromAnIdleElement()
	{
		// Arrange
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var loadingElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		var idleElement = await CreateMediaElementAsync();

		await WithHandlerAsync(loadingElement, async loadingHandler =>
		{
			var loadingConnection = GetServiceConnection(loadingHandler.Manager!)!;
			await WaitUntilAsync(() => loadingConnection.IsConnected, "The loading MediaManager never connected to MediaControlsService.");

			// Nothing of the loading itself may post a notification after the idle element has connected
			var loadingPlayer = GetPlayer(loadingElement);
			await WaitUntilAsync(() => loadingPlayer.PlaybackState == PlayerConsts.StateReady, "The tone never became ready.");

			await WithHandlerAsync(idleElement, async idleHandler =>
			{
				var idleConnection = GetServiceConnection(idleHandler.Manager!)!;
				await WaitUntilAsync(() => idleConnection.IsConnected, "The idle MediaManager never connected to MediaControlsService.");
				var service = idleConnection.Binder!.Service;
				Assert.Same(GetMediaSession(idleHandler.Manager!), notificationSessionField.GetValue(service));

				// Act
				loadingHandler.Manager!.OnMediaMetadataChanged(null);

				// Assert
				Assert.Same(GetMediaSession(loadingHandler.Manager!), notificationSessionField.GetValue(service));
			});
		});
	}

	// Both downloads are held, so nothing but the replaced update can change the artwork while the test checks it
	[Fact]
	public async Task AnArtworkReplacedByANewerArtworkWhileItDownloadsIsNotApplied()
	{
		// Arrange
		var firstArtwork = CreatePng(16, 16, AColor.Red);
		var newerArtwork = CreatePng(16, 16, AColor.Blue);
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)>
		{
			["/replaced.png"] = (CreatePng(16, 16, AColor.Green), "image/png"),
			["/newer.png"] = (newerArtwork, "image/png")
		});
		var heldReplacedArtwork = server.HoldResponses("/replaced.png");
		var heldNewerArtwork = server.HoldResponses("/newer.png");
		var log = new CapturingLoggerFactory();
		SetupProbeBuilder(log);
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkSource = MediaSource.FromStream(new MemoryStream(firstArtwork));
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async handler =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			mediaElement.MetadataArtworkSource = MediaSource.FromUri(server.GetUri("/replaced.png"));
			await WaitUntilAsync(() => server.HasRequest("GET", "/replaced.png"), "The replaced artwork was never requested.");
			var replacedUpdateTask = handler.Manager!.MetadataArtworkUpdateTask;

			// Act
			mediaElement.MetadataArtworkSource = MediaSource.FromUri(server.GetUri("/newer.png"));
			await WaitUntilAsync(() => server.HasRequest("GET", "/newer.png"), "The newer artwork was never requested.");
			await replacedUpdateTask.WaitAsync(TimeSpan.FromSeconds(10));

			// Assert
			AotSafeAssert.SequenceEqual(firstArtwork, GetArtwork(mediaElement));

			// Act
			heldReplacedArtwork.SetResult();
			heldNewerArtwork.SetResult();

			// Assert
			await WaitUntilAsync(() => GetArtwork(mediaElement).SequenceEqual(newerArtwork), "The newer artwork was never applied.");
			Assert.Empty(GetArtworkWarnings(log));
		});
	}

	[Fact]
	public async Task AnArtworkThatStillDownloadsWhenTheHandlerDisconnectsIsDroppedSilently()
	{
		// Arrange
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/art.png"] = (CreatePng(16, 16, AColor.Red), "image/png") });
		server.HoldResponses("/art.png");
		var log = new CapturingLoggerFactory();
		SetupProbeBuilder(log);
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async handler =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			mediaElement.MetadataArtworkSource = MediaSource.FromUri(server.GetUri("/art.png"));
			await WaitUntilAsync(() => server.HasRequest("GET", "/art.png"), "The artwork was never requested.");
			var updateTask = handler.Manager!.MetadataArtworkUpdateTask;

			// Act
			mediaElement.Handler!.DisconnectHandler();
			await updateTask.WaitAsync(TimeSpan.FromSeconds(10));

			// Assert
			Assert.Empty(GetArtworkWarnings(log));
		});
	}

	// A stream that cannot seek gives its image once: neither the media it replaces nor the next song may use it up
	[Fact]
	public async Task AOneTimeArtworkStreamSetWithANewSourceIsShownByThatSourceAndTheNextOne()
	{
		// Arrange
		var artwork = CreatePng(64, 64, AColor.Red);
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			// Act
			mediaElement.MetadataArtworkSource = MediaSource.FromStream(new NonSeekableStream(artwork));
			mediaElement.Source = MediaSource.FromResource(shortToneAsset);
			await WaitUntilAsync(() => recorder.OpenedCount is 2, "The second source never opened.");

			// Assert
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));

			// Act
			mediaElement.Source = MediaSource.FromResource(toneAsset);
			await WaitUntilAsync(() => recorder.OpenedCount is 3, "The third source never opened.");

			// Assert
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
		});
	}

	static int GetViewId(PlayerView playerView, string name) =>
		playerView.Context!.Resources!.GetIdentifier(name, "id", playerView.Context.PackageName);

	static ImageView GetArtworkView(PlayerView playerView) =>
		(ImageView)playerView.FindViewById(GetViewId(playerView, "exo_artwork"))!;

	static bool HasColor(ABitmap? bitmap, AColor color) =>
		bitmap is not null && bitmap.GetPixel(bitmap.Width / 2, bitmap.Height / 2) == color.ToArgb();

	static Task WaitUntilPosterShowsAsync(ImageView artworkView, AColor color, int width, int height) =>
		WaitUntilAsync(() => artworkView.Visibility is ViewStates.Visible
				&& artworkView.Drawable is BitmapDrawable { Bitmap: ABitmap bitmap }
				&& bitmap.Width == width
				&& bitmap.Height == height
				&& HasColor(bitmap, color),
			FormattableString.Invariant($"The player view never showed the {width}x{height} poster."));

	static bool IsNotificationShowing(string title, string artist, AColor artworkColor)
	{
		var notification = FindServiceNotification();
		return notification?.Extras?.GetCharSequence(Notification.ExtraTitle)?.ToString() == title
			&& notification.Extras.GetCharSequence(Notification.ExtraText)?.ToString() == artist
			&& HasColor(GetLargeIconBitmap(notification), artworkColor);
	}

	static ABitmap? GetLargeIconBitmap(Notification notification) =>
		(notification.GetLargeIcon()?.LoadDrawable(Microsoft.Maui.ApplicationModel.Platform.AppContext) as BitmapDrawable)?.Bitmap;

	static byte[] CreatePng(int width, int height, AColor color)
	{
		using var bitmap = ABitmap.CreateBitmap(width, height, ABitmap.Config.Argb8888!)!;
		bitmap.EraseColor(color);
		using var stream = new MemoryStream();
		bitmap.Compress(ABitmap.CompressFormat.Png!, 100, stream);
		return stream.ToArray();
	}

	// 8 kHz, mono, 8-bit PCM, where 128 is silence
	static byte[] CreateSilentWav(int seconds)
	{
		const int sampleRate = 8000;
		var samples = new byte[sampleRate * seconds];
		Array.Fill(samples, (byte)128);

		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream, Encoding.ASCII);
		writer.Write("RIFF"u8);
		writer.Write(36 + samples.Length);
		writer.Write("WAVEfmt "u8);
		writer.Write(16);
		writer.Write((short)1);
		writer.Write((short)1);
		writer.Write(sampleRate);
		writer.Write(sampleRate);
		writer.Write((short)1);
		writer.Write((short)8);
		writer.Write("data"u8);
		writer.Write(samples.Length);
		writer.Write(samples);
		writer.Flush();
		return stream.ToArray();
	}
}