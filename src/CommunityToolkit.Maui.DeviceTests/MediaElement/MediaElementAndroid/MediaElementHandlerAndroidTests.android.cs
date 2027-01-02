using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Android.Graphics.Drawables;
using Android.Views;
using AndroidX.Media3.Common;
using AndroidX.Media3.UI;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Views;
using AColor = Android.Graphics.Color;
using ARelativeLayout = Android.Widget.RelativeLayout;
using AView = Android.Views.View;
using PlayerConsts = AndroidX.Media3.Common.BasePlayer.InterfaceConsts;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.MediaElementAndroid)]
[Collection(TestCollections.DisableParallelization)]
public class MediaElementHandlerAndroidTests : MediaElementAndroidTestBase
{
	[Fact]
	public async Task HandlerBuildsPlayerViewInsideRelativeLayoutInsideMauiMediaElement()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();

		await HostAsync(mediaElement, handler =>
		{
			var platformView = Assert.IsType<MauiMediaElement>(handler.PlatformView);
			Assert.Equal(1, platformView.ChildCount);
			var relativeLayout = Assert.IsType<ARelativeLayout>(platformView.GetChildAt(0));
			AotSafeAssert.Equal((ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent), (relativeLayout.LayoutParameters!.Width, relativeLayout.LayoutParameters.Height));
			Assert.Equal(1, relativeLayout.ChildCount);

			var playerView = Assert.IsType<PlayerView>(relativeLayout.GetChildAt(0));
			AotSafeAssert.Equal((ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent), (playerView.LayoutParameters!.Width, playerView.LayoutParameters.Height));
			var background = Assert.IsType<ColorDrawable>(playerView.Background);
			Assert.Equal(AColor.Black, background.Color);
			Assert.False(playerView.UseController);
			Assert.False(playerView.ControllerAutoShow);

			var player = Assert.IsType<AndroidX.Media3.ExoPlayer.IExoPlayer>(playerView.Player, exactMatch: false);
			Assert.False(player.IsReleased);
			Assert.False(player.PlayWhenReady);
			Assert.Equal(PlayerConsts.StateIdle, player.PlaybackState);
			Assert.Equal(0, player.MediaItemCount);
		});
	}

	// Catches: the black player view covering the background of the MediaElement around the video (#1655).
	[Fact]
	public async Task PlayerViewIsTransparentOnlyWhileTheMediaElementHasABackground()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.BackgroundColor = Colors.Red);

		await HostAsync(mediaElement, handler =>
		{
			var platformView = GetMauiMediaElement(mediaElement);
			var playerView = GetPlayerView(mediaElement);

			// Assert
			AotSafeAssert.Equal(AColor.Transparent, GetBackgroundColor(playerView));
			AotSafeAssert.Equal(AColor.Red, GetBackgroundColor(platformView));

			// Act
			mediaElement.BackgroundColor = null;

			// Assert
			AotSafeAssert.Equal(AColor.Black, GetBackgroundColor(playerView));

			// Act
			mediaElement.Background = new LinearGradientBrush([new GradientStop(Colors.Red, 0), new GradientStop(Colors.Blue, 1)]);

			// Assert
			AotSafeAssert.Equal(AColor.Transparent, GetBackgroundColor(playerView));

			// Act
			mediaElement.Background = null;

			// Assert
			AotSafeAssert.Equal(AColor.Black, GetBackgroundColor(playerView));
		});
	}

	// Catches: a SurfaceView by default on Android 8.0 through 10, where removing it can crash the app natively (#3591).
	[Fact]
	public async Task HandlerUsesATextureViewByDefaultOnlyOnAndroid8Through10()
	{
		// Arrange
		SetupProbeBuilder();
		var isAndroid8Through10 = OperatingSystem.IsAndroidVersionAtLeast(26) && !OperatingSystem.IsAndroidVersionAtLeast(30);
		var expectedViewType = isAndroid8Through10 ? AndroidViewType.TextureView : AndroidViewType.SurfaceView;

		// Act
		var mediaElement = await CreateMediaElementAsync();

		// Assert
		await WithHandlerAsync(mediaElement, _ =>
		{
			Assert.Equal(expectedViewType, mediaElement.AndroidViewType);
			AssertShowsTheVideoIn(expectedViewType, GetPlayerView(mediaElement));
		});
	}

	[Fact]
	public async Task HandlerUsesASurfaceViewWhenAndroidViewTypeIsSurfaceView()
	{
		// Arrange
		SetupProbeBuilder();

		// Act
		var mediaElement = await CreateMediaElementAsync(() => new MediaElement { AndroidViewType = AndroidViewType.SurfaceView, WidthRequest = 200, HeightRequest = 100 });

		// Assert
		await WithHandlerAsync(mediaElement, _ =>
		{
			var playerView = GetPlayerView(mediaElement);

			Assert.IsType<SurfaceView>(playerView.VideoSurfaceView);
			Assert.NotEqual(GetResourceId(playerView, "texture_view_media_element"), playerView.Id);
			Assert.Equal(AColor.Black, GetShutterColor(playerView));
		});
	}

	// The shutter color and the id come from Platforms/Android/Resources/layout/textureview.xml, which the handler inflates for a TextureView.
	// The shutter, shown until the first frame, is black like SurfaceView's.
	[Fact]
	public async Task HandlerInflatesTextureViewLayoutWhenAndroidViewTypeIsTextureView()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(() => new MediaElement { AndroidViewType = AndroidViewType.TextureView, WidthRequest = 200, HeightRequest = 100 });

		await HostAsync(mediaElement, handler =>
		{
			var playerView = GetPlayerView(mediaElement);

			Assert.IsType<TextureView>(playerView.VideoSurfaceView);
			Assert.Equal(GetResourceId(playerView, "texture_view_media_element"), playerView.Id);
			Assert.Equal(AColor.Black, GetShutterColor(playerView));
			Assert.False(playerView.UseController);
			Assert.False(playerView.ControllerAutoShow);
			AotSafeAssert.Equal((ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent), (playerView.LayoutParameters!.Width, playerView.LayoutParameters.Height));
			Assert.IsType<AndroidX.Media3.ExoPlayer.IExoPlayer>(playerView.Player, exactMatch: false);
		});
	}

	[Theory]
	[InlineData(AndroidViewType.SurfaceView)]
	[InlineData(AndroidViewType.TextureView)]
	public async Task ConfiguredDefaultAndroidViewTypeDecidesTheViewTypeOfNewMediaElements(AndroidViewType configuredViewType)
	{
		// Arrange
		SetupProbeBuilder(configureMediaElementOptions: options => options.SetDefaultAndroidViewType(configuredViewType));

		// Act
		var mediaElement = await CreateMediaElementAsync();

		// Assert
		await WithHandlerAsync(mediaElement, _ =>
		{
			Assert.Equal(configuredViewType, mediaElement.AndroidViewType);
			AssertShowsTheVideoIn(configuredViewType, GetPlayerView(mediaElement));
		});
	}

	[Fact]
	public async Task AndroidViewTypeSetWhileAHandlerExists_IsUsedByTheNextHandler()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(() => new MediaElement { AndroidViewType = AndroidViewType.SurfaceView, WidthRequest = 200, HeightRequest = 100 });

		await WithHandlerAsync(mediaElement, _ =>
		{
			// Act
			mediaElement.SetValue(MediaElement.AndroidViewTypeProperty, AndroidViewType.TextureView);

			// Assert
			AssertShowsTheVideoIn(AndroidViewType.SurfaceView, GetPlayerView(mediaElement));
		});

		// Act & Assert
		await WithHandlerAsync(mediaElement, _ => AssertShowsTheVideoIn(AndroidViewType.TextureView, GetPlayerView(mediaElement)));
	}

	[Fact]
	public async Task HandlerCreationThrowsNotSupportedForUnknownAndroidViewType()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(() => new MediaElement { AndroidViewType = (AndroidViewType)42, WidthRequest = 200, HeightRequest = 100 });

		var exception = await Assert.ThrowsAsync<NotSupportedException>(() => InvokeOnMainThreadAsync(() => CreateHandler<AndroidMediaElementProbeHandler>(mediaElement)));

		Assert.Contains("42", exception.Message);
		Assert.Contains("is not yet supported", exception.Message);
	}

	[Fact]
	public async Task CreatePlatformViewThrowsWithoutMauiContext()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();

		var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => InvokeOnMainThreadAsync(() => new AndroidMediaElementProbeHandler().CreatePlatformViewDirectly()));

		Assert.Contains("MauiContext", exception.Message);
		GC.KeepAlive(mediaElement);
	}

	[Fact]
	public async Task HandlerCreationOffTheUiThreadThrowsBecauseThereIsNoDispatcher()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();

		var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(() =>
		{
			var handler = new AndroidMediaElementProbeHandler();
			handler.SetMauiContext(MauiContext);
			handler.SetVirtualView(mediaElement);
		}));

		Assert.Contains("IDispatcher", exception.Message);
	}

	[Fact]
	public async Task CreatingThePlatformViewAgainReusesTheMediaManager()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			var manager = handler.Manager;
			var firstPlatformView = (MauiMediaElement)handler.PlatformView!;

			var secondPlatformView = handler.CreatePlatformViewDirectly();
			try
			{
				Assert.NotNull(manager);
				Assert.Same(manager, handler.Manager);
				Assert.NotSame(firstPlatformView, secondPlatformView);
				Assert.NotSame(GetPlayerView(firstPlatformView).Player, GetPlayerView(secondPlatformView).Player);
			}
			finally
			{
				// The second player has the manager as its listener: it is released while the manager still exists. A player event that reaches
				// a manager disposed by the handler crashes the process ("Unable to activate instance of type MediaManager").
				secondPlatformView.Dispose();
			}
		});
	}

	[Fact]
	public async Task ShouldLoopPlaybackMapsToTheRepeatModeOfThePlayer()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldLoopPlayback = true);

		await WithHandlerAsync(mediaElement, handler =>
		{
			var player = GetPlayer(mediaElement);
			Assert.Equal(PlayerConsts.RepeatModeOne, player.RepeatMode);

			mediaElement.ShouldLoopPlayback = false;
			Assert.Equal(PlayerConsts.RepeatModeOff, player.RepeatMode);

			mediaElement.ShouldLoopPlayback = true;
			Assert.Equal(PlayerConsts.RepeatModeOne, player.RepeatMode);
		});
	}

	[Fact]
	public async Task ShouldLoopPlaybackMapperDoesNothingAfterTheHandlerWasDisposed()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldLoopPlayback = true);

		await WithHandlerAsync(mediaElement, handler =>
		{
			DisposePlatformViewThenHandler(mediaElement, handler);
			Assert.Null(handler.Manager);

			var exception = Record.Exception(() => MediaElementHandler.ShouldLoopPlayback(handler, mediaElement));

			Assert.Null(exception);
		});
	}

	// Every mapper is "handler.MediaManager?.X()": a handler that was disposed has no manager and the property mapper (or a command) can still
	// reach it, because the MediaElement keeps its handler. A "!" or a missing "?" would throw NullReferenceException.
	[Fact]
	public async Task MappersDoNothingAfterTheHandlerWasDisposed()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = new UriMediaSource());

		await WithHandlerAsync(mediaElement, handler =>
		{
			DisposePlatformViewThenHandler(mediaElement, handler);
			Assert.Null(handler.Manager);
			var mappers = new Dictionary<string, Action>
			{
				[nameof(MediaElementHandler.MapAspect)] = () => MediaElementHandler.MapAspect(handler, mediaElement),
				[nameof(MediaElementHandler.MapAudioInterruptionMode)] = () => MediaElementHandler.MapAudioInterruptionMode(handler, mediaElement),
				[nameof(MediaElementHandler.MapShouldShowPlaybackControls)] = () => MediaElementHandler.MapShouldShowPlaybackControls(handler, mediaElement),
				[nameof(MediaElementHandler.MapSource)] = () => MediaElementHandler.MapSource(handler, mediaElement),
				[nameof(MediaElementHandler.MapSpeed)] = () => MediaElementHandler.MapSpeed(handler, mediaElement),
				[nameof(MediaElementHandler.MapStatusUpdated)] = () => MediaElementHandler.MapStatusUpdated(handler, mediaElement, null),
				[nameof(MediaElementHandler.MapVolume)] = () => MediaElementHandler.MapVolume(handler, mediaElement),
				[nameof(MediaElementHandler.MapShouldKeepScreenOn)] = () => MediaElementHandler.MapShouldKeepScreenOn(handler, mediaElement),
				[nameof(MediaElementHandler.MapShouldAllowPictureInPicture)] = () => MediaElementHandler.MapShouldAllowPictureInPicture(handler, mediaElement),
				[nameof(MediaElementHandler.MapShouldMute)] = () => MediaElementHandler.MapShouldMute(handler, mediaElement),
				[nameof(MediaElementHandler.MapPlayRequested)] = () => MediaElementHandler.MapPlayRequested(handler, mediaElement, null),
				[nameof(MediaElementHandler.MapPauseRequested)] = () => MediaElementHandler.MapPauseRequested(handler, mediaElement, null),
				[nameof(MediaElementHandler.MapStopRequested)] = () => MediaElementHandler.MapStopRequested(handler, mediaElement, null),
				[nameof(MediaElementHandler.ShouldLoopPlayback)] = () => MediaElementHandler.ShouldLoopPlayback(handler, mediaElement),
			};

			// Act
			var failures = mappers
				.Select(mapper => (mapper.Key, Exception: Record.Exception(mapper.Value)))
				.Where(result => result.Exception is not null)
				.Select(result => $"{result.Key}: {result.Exception!.GetType().Name}")
				.ToArray();

			// Assert
			Assert.Empty(failures);
		});
	}

	[Fact]
	public async Task PropertyChangesAndCommandsAfterTheHandlerWasDisconnectedDoNotThrow()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();
		AndroidMediaElementProbeHandler? disconnectedHandler = null;
		await WithHandlerAsync(mediaElement, handler => disconnectedHandler = handler);

		var exception = await Record.ExceptionAsync(() => InvokeOnMainThreadAsync(() =>
		{
			mediaElement.Aspect = Aspect.Fill;
			mediaElement.ShouldShowPlaybackControls = true;
			mediaElement.ShouldKeepScreenOn = true;
			mediaElement.ShouldMute = true;
			mediaElement.ShouldLoopPlayback = true;
			mediaElement.Speed = 2;
			mediaElement.Volume = 0.5;
			mediaElement.Source = MediaSource.FromResource(toneAsset);
			mediaElement.Play();
			mediaElement.Pause();
			mediaElement.Stop();
		}));

		Assert.Null(exception);
		Assert.Null(disconnectedHandler!.Manager);
	}

	[Fact]
	public async Task DisconnectHandlerReleasesThePlayerAndDisposesThePlatformView()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();
		AndroidMediaElementProbeHandler? probeHandler = null;
		MauiMediaElement? platformView = null;
		JavaObjectReference? playerReference = null;

		try
		{
			await HostAsync(mediaElement, handler =>
			{
				probeHandler = handler;
				platformView = GetMauiMediaElement(mediaElement);
				var player = GetPlayer(mediaElement);
				playerReference = new JavaObjectReference((Java.Lang.Object)player);
				Assert.False(player.IsReleased);
				Assert.NotEqual(IntPtr.Zero, platformView.Handle);
			});
			// HostAsync disconnected the handler.

			Assert.NotNull(probeHandler);
			Assert.Equal(IntPtr.Zero, platformView!.Handle);
			Assert.Null(probeHandler.Manager);
			// The managed peer was disposed with the view, so the player's state is read through a new peer of the same Java object.
			Assert.True(await InvokeOnMainThreadAsync(() => playerReference!.GetPeer<AndroidX.Media3.ExoPlayer.IExoPlayer>().IsReleased));
		}
		finally
		{
			playerReference?.Dispose();
		}
	}

	// A handler that is disconnected while its view is shown full screen is not told when the view leaves it: without the reset the
	// MediaElement would stay in FullScreen, and the first full screen of its next handler would raise no FullScreenStateChanged.
	[Fact]
	public async Task DisconnectHandlerSetsTheFullScreenStateOfTheMediaElementBackToDefault()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();
		List<FullScreenStateChangedEventArgs> fullScreenStateChanges = [];
		mediaElement.FullScreenStateChanged += (_, e) => fullScreenStateChanges.Add(e);

		await HostAsync(mediaElement, _ =>
		{
			((IMediaElement)mediaElement).ReportFullScreenState(MediaElementScreenState.FullScreen);
			Assert.Equal(MediaElementScreenState.FullScreen, mediaElement.FullScreenState);
		});
		// HostAsync disconnected the handler.

		Assert.Equal(MediaElementScreenState.Default, await InvokeOnMainThreadAsync(() => mediaElement.FullScreenState));
		Assert.Equal(2, fullScreenStateChanges.Count);
		Assert.Equal(MediaElementScreenState.FullScreen, fullScreenStateChanges[1].PreviousState);
		Assert.Equal(MediaElementScreenState.Default, fullScreenStateChanges[1].NewState);
	}

	// MAUI's IElementHandler.DisconnectHandler calls the toolkit's DisconnectHandler(platformView) only while the handler has a platform view,
	// so it never runs twice through MAUI: the test calls it twice directly.
	[Fact]
	public async Task DisconnectHandlerCalledTwiceDoesNotThrow()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			var platformView = GetMauiMediaElement(mediaElement);
			handler.DisconnectPlatformView(platformView);
			Assert.Null(handler.Manager);
			Assert.Equal(IntPtr.Zero, platformView.Handle);

			var exception = Record.Exception(() => handler.DisconnectPlatformView(platformView));

			Assert.Null(exception);
			Assert.Null(handler.Manager);
		});
	}

	[Fact]
	public async Task DisposingWithDisposingFalseKeepsTheMediaManagerAndDisposingWithTrueReleasesIt()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			var player = GetPlayer(mediaElement);

			handler.InvokeDispose(false);

			// The finalizer path releases nothing: it must not touch managed objects that may already be finalized.
			Assert.NotNull(handler.Manager);
			Assert.False(player.IsReleased);

			DisposePlatformViewThenHandler(mediaElement, handler);

			Assert.Null(handler.Manager);
		});
	}

	[Fact]
	public async Task HostingTheMediaElementAgainLoadsItsSourceIntoANewPlayer()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);
		MediaManager? firstManager = null;

		await HostAsync(mediaElement, async handler =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			firstManager = handler.Manager;
		});
		// HostAsync disconnected the handler.

		await HostAsync(mediaElement, async handler =>
		{
			await WaitUntilAsync(() => recorder.OpenedCount == 2, "The source was never loaded into the new player.");
			var player = GetPlayer(mediaElement);

			Assert.NotNull(handler.Manager);
			Assert.NotSame(firstManager, handler.Manager);
			Assert.False(player.IsReleased);
			Assert.Equal(1, player.MediaItemCount);
			await WaitUntilAsync(() => player.Duration == toneDuration.TotalMilliseconds, "The new player never reported the duration.");
		});
	}

	[Fact]
	public async Task HandlerAndPlayerDoNotLeak()
	{
		SetupProbeBuilder();
		WeakReference viewReference = null!, handlerReference = null!, platformViewReference = null!, playerViewReference = null!, managerReference = null!, playerReference = null!;

		await InvokeOnMainThreadAsync(() =>
		{
			var mediaElement = new MediaElement { WidthRequest = 200, HeightRequest = 100 };
			var handler = CreateHandler<AndroidMediaElementProbeHandler>(mediaElement);
			var platformView = (MauiMediaElement)handler.PlatformView!;
			var playerView = GetPlayerView(platformView);

			viewReference = new(mediaElement);
			handlerReference = new(handler);
			platformViewReference = new(platformView);
			playerViewReference = new(playerView);
			managerReference = new(handler.Manager);
			playerReference = new(playerView.Player);

			((IElementHandler)handler).DisconnectHandler();
			mediaElement.Handler = null;
		});

		await AssertionExtensions.WaitForGC(viewReference, handlerReference, platformViewReference, playerViewReference, managerReference, playerReference);
	}

	[Fact]
	public async Task MediaElementWithOpenedMediaIsCollectedAfterItsHandlerDisconnectsWithoutDisposingIt()
	{
		SetupProbeBuilder();

		var references = await OpenAndDisconnectWithoutDisposingAsync();

		// Nothing disposes the MediaElement here (a page only disconnects its handler), so only the disconnect releasing what the platform holds of
		// the manager lets it be collected.
		await AssertionExtensions.WaitForGC(references);
	}

	// An update left on the main Looper would keep the manager, and through it the MediaElement, alive. Nothing disposes the MediaElement here: a page
	// only disconnects its handler.
	[Fact]
	public async Task MediaElementWithPlayingMediaIsCollectedAfterItsHandlerDisconnectsWithoutDisposingIt()
	{
		// Arrange
		SetupProbeBuilder();

		// Act
		var references = await OpenAndDisconnectWithoutDisposingAsync(shouldPlay: true);

		// Assert
		await AssertionExtensions.WaitForGC(references);
	}

	[Fact]
	public async Task PlayRequestStartsPlaybackAndPauseRequestPausesIt()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var player = GetPlayer(mediaElement);
			Assert.False(player.PlayWhenReady);

			mediaElement.Play();
			Assert.True(player.PlayWhenReady);
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);
			await WaitUntilAsync(() => player.IsPlaying, "The player never started to play.");

			mediaElement.Pause();
			Assert.False(player.PlayWhenReady);
			await WaitForStateAsync(mediaElement, MediaElementState.Paused);
			Assert.False(player.IsPlaying);
		});
	}

	[Fact]
	public async Task StopRequestStopsThePlayerAndRewindsToTheStart()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var player = GetPlayer(mediaElement);
			await mediaElement.SeekTo(TimeSpan.FromSeconds(1));
			Assert.Equal(1000, player.CurrentPosition);
			await WaitUntilAsync(() => mediaElement.Position == TimeSpan.FromSeconds(1), "MediaElement.Position did not follow the seek.");

			mediaElement.Stop();

			Assert.Equal(PlayerConsts.StateIdle, player.PlaybackState);
			Assert.Equal(0, player.CurrentPosition);
			Assert.Equal(TimeSpan.Zero, mediaElement.Position);
			// The MediaElement stops when ExoPlayer reports the idle player through OnPlayerStateChanged.
			await WaitForStateAsync(mediaElement, MediaElementState.Stopped);
		});
	}

	[Fact]
	public async Task PlayPauseAndStopRequestsAreIgnoredWithoutASource()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			var player = GetPlayer(mediaElement);

			mediaElement.Play();
			Assert.False(player.PlayWhenReady);
			Assert.Equal(PlayerConsts.StateIdle, player.PlaybackState);

			// State that Pause (PlayWhenReady = false) and Stop (SeekTo(0), Position = 0) would change if they reached the player.
			player.PlayWhenReady = true;
			((IMediaElement)mediaElement).Position = TimeSpan.FromSeconds(1);

			mediaElement.Pause();
			mediaElement.Stop();

			Assert.True(player.PlayWhenReady);
			Assert.Equal(TimeSpan.FromSeconds(1), mediaElement.Position);
			Assert.Equal(PlayerConsts.StateIdle, player.PlaybackState);
			Assert.Equal(MediaElementState.None, mediaElement.CurrentState);
		});
	}

	[Fact]
	public async Task SeekRequestMovesThePlayerAndRaisesSeekCompleted()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var player = GetPlayer(mediaElement);

			await mediaElement.SeekTo(TimeSpan.FromSeconds(1.5));

			Assert.Equal(1500, player.CurrentPosition);
			Assert.Equal(1, recorder.SeekCompletedCount);
		});
	}

	// A seek that does not go through MediaElement.SeekTo, as a media-session controller makes one. ExoPlayer reports the jump of the position
	// (OnPositionDiscontinuity) before SeekTo returns on the player's looper.
	[Fact]
	public async Task SeekOfThePlayerItselfUpdatesThePositionAtOnce()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var player = GetPlayer(mediaElement);

			// Act
			player.SeekTo(1200);

			// Assert
			Assert.Equal(TimeSpan.FromMilliseconds(1200), mediaElement.Position);
		});
	}

	// Media3 raises no event while the position advances, so the manager reads it while the media plays. ExoPlayer reports that the player
	// stopped playing (OnIsPlayingChanged) before Pause() returns, and the position is read once more where it stopped.
	[Fact]
	public async Task PositionFollowsThePlayingMediaAndStopsWherePauseStopsIt()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var player = GetPlayer(mediaElement);

			// Act
			mediaElement.Play();
			await WaitUntilAsync(() => mediaElement.Position > TimeSpan.FromSeconds(0.3), "MediaElement.Position did not follow the playing media.");

			mediaElement.Pause();

			// Assert
			Assert.False(player.IsPlaying);
			Assert.Equal(TimeSpan.FromMilliseconds(player.CurrentPosition), mediaElement.Position);
		});
	}

	// Pause() stops the manager's position updates, and Play() has to start them again.
	[Fact]
	public async Task PositionFollowsTheMediaAgainAfterPauseAndPlay()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldLoopPlayback = true;
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			mediaElement.Play();
			await WaitUntilPlayingPositionPassesAsync(mediaElement, TimeSpan.FromSeconds(0.3));
			mediaElement.Pause();
			// The paused position must not use up the short tone
			await mediaElement.SeekTo(TimeSpan.Zero);
			var pausedPosition = mediaElement.Position;
			var positionChangedCount = 0;
			mediaElement.PositionChanged += (_, _) => positionChangedCount++;

			// Act
			mediaElement.Play();

			// Assert
			await WaitUntilPlayingPositionPassesAsync(mediaElement, pausedPosition + TimeSpan.FromSeconds(0.3));
			Assert.True(positionChangedCount > 0, "PositionChanged was not raised after Play().");
		});
	}

	[Fact]
	public async Task SeekRequestWithoutArgumentsThrowsArgumentNull()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			Exception? raised;
			using (var capture = new AsyncVoidExceptionCapture())
			{
				MediaElementHandler.MapSeekRequested(handler, mediaElement, null);
				raised = capture.Exception;
			}

			Assert.IsType<ArgumentNullException>(raised);
		});
	}

	[Fact]
	public async Task SeekRequestWithWrongArgumentsDoesNothing()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			Exception? raised;
			using (var capture = new AsyncVoidExceptionCapture())
			{
				MediaElementHandler.MapSeekRequested(handler, mediaElement, EventArgs.Empty);
				raised = capture.Exception;
			}

			Assert.Null(raised);
			Assert.False(((IMediaElement)mediaElement).SeekCompletedTCS.Task.IsCompleted);
		});
	}

	[Fact]
	public async Task SeekRequestOnADisposedHandlerStillCompletesTheSeek()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();

		await WithHandlerAsync(mediaElement, async handler =>
		{
			DisposePlatformViewThenHandler(mediaElement, handler);
			var seekCompleted = ((IMediaElement)mediaElement).SeekCompletedTCS;
			Assert.False(seekCompleted.Task.IsCompleted);

			MediaElementHandler.MapSeekRequested(handler, mediaElement, new MediaSeekRequestedEventArgs(TimeSpan.FromSeconds(1)));

			await seekCompleted.Task.WaitAsync(TimeSpan.FromSeconds(5));
		});
	}

	// MapSeekRequested takes the task of the SeekTo that requested the seek before it waits for the seek, so the late answer to a cancelled
	// SeekTo does not complete the next one.
	[Fact]
	public async Task SeekToCancelledByItsTokenDoesNotCompleteTheNextSeekTo()
	{
		SetupProbeBuilder();
		// A source without data: ExoPlayer never answers a seek by itself, the test answers it through the player listener.
		var mediaElement = await CreateMediaElementAsync(element => element.Source = new UriMediaSource());

		await WithHandlerAsync(mediaElement, async handler =>
		{
			using (var cancellation = new CancellationTokenSource())
			{
				var first = mediaElement.SeekTo(TimeSpan.FromSeconds(1), cancellation.Token);
				Assert.False(first.IsCompleted);
				cancellation.Cancel();
				await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
			}

			var second = mediaElement.SeekTo(TimeSpan.FromSeconds(2));
			Assert.False(second.IsCompleted);

			handler.Manager!.OnPlaybackStateChanged(PlayerConsts.StateReady);

			Assert.False(await AssertHelpers.Wait(() => second.IsCompleted, timeout: 1000), "The answer to the first seek completed the second SeekTo, whose own seek had not been answered.");

			handler.Manager.OnPlaybackStateChanged(PlayerConsts.StateReady);
			await second.WaitAsync(TimeSpan.FromSeconds(5));
		});
	}

	// SeekTo stops waiting when its token is cancelled, and the seek goes on. When that seek fails later (here the SeekCompleted handler of the app
	// throws, which fails the platform seek), nothing awaits the task of the seek request any more: the failure must not fault it, which would
	// raise TaskScheduler.UnobservedTaskException (apps log it, or crash on it) once the task is collected.
	[Fact]
	public async Task FailureOfASeekAfterItsTokenWasCancelledLeavesNoUnobservedTaskException()
	{
		SetupProbeBuilder();
		// A source without data: ExoPlayer never answers a seek by itself, the test answers it through the player listener.
		var mediaElement = await CreateMediaElementAsync(element => element.Source = new UriMediaSource());
		var failureMessage = $"The SeekCompleted handler of the app failed ({Guid.NewGuid():N}).";
		var unobservedFailures = new ConcurrentQueue<AggregateException>();
		void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
		{
			// The handler's exception comes wrapped (MAUI's WeakEventManager invokes handlers through reflection): the text of the whole exception
			// holds the unique message.
			if (e.Exception.ToString().Contains(failureMessage, StringComparison.Ordinal))
			{
				unobservedFailures.Enqueue(e.Exception);
				e.SetObserved();
			}
		}

		TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
		try
		{
			WeakReference? seekRequestTask = null;
			await WithHandlerAsync(mediaElement, async handler =>
			{
				var seekEnded = false;
				mediaElement.SeekCompleted += (_, _) =>
				{
					seekEnded = true;
					throw new InvalidOperationException(failureMessage);
				};

				using (var cancellation = new CancellationTokenSource())
				{
					var seek = mediaElement.SeekTo(TimeSpan.FromSeconds(1), cancellation.Token);
					seekRequestTask = GetSeekRequestTask(mediaElement);
					cancellation.Cancel();
					await Assert.ThrowsAnyAsync<OperationCanceledException>(() => seek);
				}

				handler.Manager!.OnPlaybackStateChanged(PlayerConsts.StateReady);
				await AssertionExtensions.AssertEventually(() => seekEnded, timeout: 5000, message: "The seek never ended.");
			});

			// Collecting the task of the seek request runs the finalizer that reports an exception nothing observed.
			await AssertionExtensions.WaitForGC(seekRequestTask!);
			GC.WaitForPendingFinalizers();

			Assert.Empty(unobservedFailures);
		}
		finally
		{
			TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
		}
	}

	static void AssertShowsTheVideoIn(AndroidViewType viewType, PlayerView playerView)
	{
		if (viewType is AndroidViewType.TextureView)
		{
			Assert.IsType<TextureView>(playerView.VideoSurfaceView);
		}
		else
		{
			Assert.IsType<SurfaceView>(playerView.VideoSurfaceView);
		}
	}

	// A separate method, so that no local of the test keeps the task alive.
	[MethodImpl(MethodImplOptions.NoInlining)]
	static WeakReference GetSeekRequestTask(MediaElement mediaElement) => new(((IAsynchronousMediaElementHandler)mediaElement).SeekCompletedTCS.Task);

	// The MediaManager is the ExoPlayer's listener and never removes itself: disposing the handler (hence the manager) while the player
	// is alive crashes the process on the player's next event ("Unable to activate instance of type MediaManager"). DisconnectHandler
	// releases the player first, and so do these tests before they dispose the handler.
	static void DisposePlatformViewThenHandler(MediaElement mediaElement, AndroidMediaElementProbeHandler handler)
	{
		GetMauiMediaElement(mediaElement).Dispose();
		handler.InvokeDispose(true);
	}

	static int GetResourceId(PlayerView playerView, string name) =>
		playerView.Context!.Resources!.GetIdentifier(name, "id", playerView.Context.PackageName);

	static AColor GetBackgroundColor(AView view) => Assert.IsType<ColorDrawable>(view.Background, exactMatch: false).Color;

	static AColor GetShutterColor(PlayerView playerView)
	{
		var shutter = playerView.FindViewById(GetResourceId(playerView, "exo_shutter"));
		Assert.NotNull(shutter);
		return Assert.IsType<ColorDrawable>(shutter.Background).Color;
	}

	// Its own method, so that no local of the test keeps the MediaElement alive while the garbage collector runs, and without HostAsync, which keeps the element in a field until the teardown.
	[MethodImpl(MethodImplOptions.NoInlining)]
	async Task<WeakReference[]> OpenAndDisconnectWithoutDisposingAsync(bool shouldPlay = false)
	{
		var mediaElement = await CreateMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);
		var handler = await InvokeOnMainThreadAsync(() => CreateHandler<AndroidMediaElementProbeHandler>(mediaElement));
		await InvokeOnMainThreadAsync(() => mediaElement.Source = MediaSource.FromResource(toneAsset));
		await WaitUntilLoadedAsync(mediaElement, recorder);

		if (shouldPlay)
		{
			await InvokeOnMainThreadAsync(mediaElement.Play);
			await WaitUntilAsync(() => mediaElement.Position > TimeSpan.Zero, "Precondition: the media did not start to play.");
		}

		return await InvokeOnMainThreadAsync(() =>
		{
			var platformView = handler.PlatformView;
			var playerView = GetPlayerView(platformView);
			WeakReference[] references = [new(mediaElement), new(handler), new(platformView), new(playerView), new(handler.Manager), new(playerView.Player)];

			((IElementHandler)handler).DisconnectHandler();
			mediaElement.Handler = null;
			return references;
		});
	}
}