using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui;

namespace CommunityToolkit.Maui.Core.Handlers;

/// <summary>
/// Handler class for <see cref="MediaElement"/>.
/// </summary>
public partial class MediaElementHandler
{
	/// <summary>
	/// The default property mapper for this handler.
	/// </summary>
	public static IPropertyMapper<MediaElement, MediaElementHandler> PropertyMapper = new PropertyMapper<MediaElement, MediaElementHandler>(ViewMapper)
	{
#if ANDROID || IOS || MACCATALYST
		[nameof(IView.Background)] = UpdateBackground,
#endif
		[nameof(IMediaElement.Aspect)] = MapAspect,
		[nameof(IMediaElement.AudioInterruptionMode)] = MapAudioInterruptionMode,
		[nameof(IMediaElement.ShouldShowPlaybackControls)] = MapShouldShowPlaybackControls,
		// Before Source: no media is loaded yet when the handler connects, so only the media that Source then loads reads the artwork
		[nameof(IMediaElement.MetadataArtworkSource)] = MapMetadataArtworkSource,
		[nameof(IMediaElement.Source)] = MapSource,
		[nameof(IMediaElement.Speed)] = MapSpeed,
		[nameof(IMediaElement.Volume)] = MapVolume,
		[nameof(IMediaElement.ShouldKeepScreenOn)] = MapShouldKeepScreenOn,
		[nameof(IMediaElement.ShouldMute)] = MapShouldMute,
		[nameof(IMediaElement.ShouldAllowPictureInPicture)] = MapShouldAllowPictureInPicture,
#if ANDROID || WINDOWS
		[nameof(IMediaElement.ShouldLoopPlayback)] = ShouldLoopPlayback
#endif
	};

	/// <summary>
	/// The default command mapper for this handler.
	/// </summary>
	public static CommandMapper<MediaElement, MediaElementHandler> CommandMapper = new(ViewCommandMapper)
	{
		// A released name: custom handlers map it and apps can invoke it. The toolkit no longer does
		["StatusUpdated"] = MapStatusUpdated,
		[nameof(MediaElement.PlayRequested)] = MapPlayRequested,
		[nameof(MediaElement.PauseRequested)] = MapPauseRequested,
		[nameof(MediaElement.SeekRequested)] = MapSeekRequested,
		[nameof(MediaElement.StopRequested)] = MapStopRequested
	};

	/// <summary>
	/// Initializes a new instance of the <see cref="MediaElementHandler"/> class.
	/// </summary>
	public MediaElementHandler() : base(PropertyMapper, CommandMapper)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="MediaElementHandler"/> class
	/// with custom property and command mappers.
	/// </summary>
	/// <param name="mapper">The custom property mapper to use.</param>
	/// <param name="commandMapper">The custom command mapper to use.</param>
	public MediaElementHandler(IPropertyMapper? mapper, CommandMapper? commandMapper)
		: base(mapper ?? PropertyMapper, commandMapper ?? CommandMapper)
	{

	}

#if ANDROID || IOS || MACCATALYST || WINDOWS
	/// <summary>
	/// The <see cref="Views.MediaManager"/> that is managing the <see cref="IMediaElement"/> instance.
	/// </summary>
	
	protected MediaManager? MediaManager { get; set; }
	
	/// <summary>
	/// Maps the <see cref="IMediaElement.Aspect"/> property between the abstract
	/// <see cref="MediaElement"/> and platform counterpart.
	/// </summary>
	/// <param name="handler">The associated handler.</param>
	/// <param name="mediaElement">The associated <see cref="MediaElement"/> instance.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> is <see langword="null"/>.</exception>
	public static void MapAspect(MediaElementHandler handler, MediaElement mediaElement)
	{
		ArgumentNullException.ThrowIfNull(handler);

		handler.MediaManager?.UpdateAspect();
	}

	/// <summary>
	/// Maps the <see cref="IMediaElement.AudioInterruptionMode"/> property between the abstract
	/// <see cref="MediaElement"/> and platform counterpart.
	/// </summary>
	/// <param name="handler">The associated handler.</param>
	/// <param name="mediaElement">The associated <see cref="MediaElement"/> instance.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> is <see langword="null"/>.</exception>
	public static void MapAudioInterruptionMode(MediaElementHandler handler, MediaElement mediaElement)
	{
		ArgumentNullException.ThrowIfNull(handler);

		handler.MediaManager?.UpdateAudioInterruptionMode();
	}

	/// <summary>
	/// Maps the <see cref="IMediaElement.ShouldShowPlaybackControls"/> property between the abstract
	/// <see cref="MediaElement"/> and platform counterpart.
	/// </summary>
	/// <param name="handler">The associated handler.</param>
	/// <param name="mediaElement">The associated <see cref="MediaElement"/> instance.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> or <paramref name="mediaElement"/> is <see langword="null"/>.</exception>
	public static void MapShouldShowPlaybackControls(MediaElementHandler handler, MediaElement mediaElement)
	{
		ArgumentNullException.ThrowIfNull(handler);
		ArgumentNullException.ThrowIfNull(mediaElement);

		handler.MediaManager?.UpdateShouldShowPlaybackControls();
		handler.PlatformRefreshPlaybackControlsVisibility(mediaElement.ShouldShowPlaybackControls);
	}

	/// <summary>
	/// Maps the <see cref="IMediaElement.Source"/> property between the abstract
	/// <see cref="MediaElement"/> and platform counterpart.
	/// </summary>
	/// <param name="handler">The associated handler.</param>
	/// <param name="mediaElement">The associated <see cref="MediaElement"/> instance.</param>
	/// <remarks>
	/// The platform's <see cref="Views.MediaManager"/> reports a source that it cannot apply through <see cref="MediaElement.MediaFailed"/>, and so
	/// does its <see cref="Views.MediaManager.UpdateSource"/> for an exception of an event handler that the update raises or, on Android,
	/// a refusal to start the foreground service of the media notification while a source is applied
	/// (see <see cref="MediaElement.Source"/>). Any other exception of the update propagates: to the caller while the update runs
	/// synchronously, and on the dispatcher once the update continues asynchronously.
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> is <see langword="null"/>.</exception>
	public static void MapSource(MediaElementHandler handler, MediaElement mediaElement)
	{
		ArgumentNullException.ThrowIfNull(handler);

		if (handler.MediaManager is not null)
		{
			AwaitUpdate(handler.MediaManager.UpdateSource());
		}
	}

	/// <summary>
	/// Maps the <see cref="Core.IMediaElement.Speed"/> property between the abstract
	/// <see cref="MediaElement"/> and platform counterpart.
	/// </summary>
	/// <param name="handler">The associated handler.</param>
	/// <param name="mediaElement">The associated <see cref="MediaElement"/> instance.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> is <see langword="null"/>.</exception>
	public static void MapSpeed(MediaElementHandler handler, MediaElement mediaElement)
	{
		ArgumentNullException.ThrowIfNull(handler);

		handler.MediaManager?.UpdateSpeed();
	}

	/// <summary>
	/// Copies the current position of the platform's player into the <see cref="MediaElement"/> (<see cref="Views.MediaManager.UpdateStatus"/>).
	/// </summary>
	/// <param name="handler">The associated handler.</param>
	/// <param name="mediaElement">The associated <see cref="MediaElement"/> instance.</param>
	/// <param name="args">The associated event arguments for this request.</param>
	/// <remarks>
	/// <paramref name="args"/> is not used. The toolkit does not invoke this command. To follow the position, handle <see cref="MediaElement.PositionChanged"/>.
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> is <see langword="null"/>.</exception>
	public static void MapStatusUpdated(MediaElementHandler handler, MediaElement mediaElement, object? args)
	{
		ArgumentNullException.ThrowIfNull(handler);

		handler.MediaManager?.UpdateStatus();
	}

	/// <summary>
	/// Maps the <see cref="Core.IMediaElement.Volume"/> property between the abstract
	/// <see cref="MediaElement"/> and platform counterpart.
	/// </summary>
	/// <param name="handler">The associated handler.</param>
	/// <param name="mediaElement">The associated <see cref="MediaElement"/> instance.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> is <see langword="null"/>.</exception>
	public static void MapVolume(MediaElementHandler handler, MediaElement mediaElement)
	{
		ArgumentNullException.ThrowIfNull(handler);

		handler.MediaManager?.UpdateVolume();
	}

	/// <summary>
	/// Maps the <see cref="Core.IMediaElement.ShouldKeepScreenOn"/> property between the abstract
	/// <see cref="MediaElement"/> and platform counterpart.
	/// </summary>
	/// <param name="handler">The associated handler.</param>
	/// <param name="mediaElement">The associated <see cref="MediaElement"/> instance.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> is <see langword="null"/>.</exception>
	public static void MapShouldKeepScreenOn(MediaElementHandler handler, MediaElement mediaElement)
	{
		ArgumentNullException.ThrowIfNull(handler);

		handler.MediaManager?.UpdateShouldKeepScreenOn();
	}

	/// <summary>
	/// Maps the <see cref="Core.IMediaElement.ShouldAllowPictureInPicture"/> property between the abstract
	/// <see cref="MediaElement"/> and platform counterpart.
	/// </summary>
	/// <param name="handler">The associated handler.</param>
	/// <param name="mediaElement">The associated <see cref="MediaElement"/> instance.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> is <see langword="null"/>.</exception>
	public static void MapShouldAllowPictureInPicture(MediaElementHandler handler, MediaElement mediaElement)
	{
		ArgumentNullException.ThrowIfNull(handler);

		handler.MediaManager?.UpdateShouldAllowPictureInPicture();
	}

	/// <summary>
	/// Maps the <see cref="Core.IMediaElement.ShouldMute"/> property between the abstract
	/// <see cref="MediaElement"/> and platform counterpart.
	/// </summary>
	/// <param name="handler">The associated handler.</param>
	/// <param name="mediaElement">The associated <see cref="MediaElement"/> instance.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> is <see langword="null"/>.</exception>
	public static void MapShouldMute(MediaElementHandler handler, MediaElement mediaElement)
	{
		ArgumentNullException.ThrowIfNull(handler);

		handler.MediaManager?.UpdateShouldMute();
	}

	/// <summary>
	/// Maps the play operation request between the abstract <see cref="MediaElement"/> and platform counterpart.
	/// </summary>
	/// <param name="handler">The associated handler.</param>
	/// <param name="mediaElement">The associated <see cref="MediaElement"/> instance.</param>
	/// <param name="args">The associated event arguments for this request.</param>
	/// <remarks><paramref name="args"/> is not used.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> is <see langword="null"/>.</exception>
	public static void MapPlayRequested(MediaElementHandler handler, MediaElement mediaElement, object? args)
	{
		ArgumentNullException.ThrowIfNull(handler);

		handler.MediaManager?.Play();
	}

	/// <summary>
	/// Maps the pause operation request between the abstract <see cref="MediaElement"/> and platform counterpart.
	/// </summary>
	/// <param name="handler">The associated handler.</param>
	/// <param name="mediaElement">The associated <see cref="MediaElement"/> instance.</param>
	/// <param name="args">The associated event arguments for this request.</param>
	/// <remarks><paramref name="args"/> is not used.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> is <see langword="null"/>.</exception>
	public static void MapPauseRequested(MediaElementHandler handler, MediaElement mediaElement, object? args)
	{
		ArgumentNullException.ThrowIfNull(handler);

		handler.MediaManager?.Pause();
	}

	/// <summary>
	/// Maps the seek operation request between the abstract <see cref="MediaElement"/> and platform counterpart.
	/// </summary>
	/// <param name="handler">The associated handler.</param>
	/// <param name="mediaElement">The associated <see cref="MediaElement"/> instance.</param>
	/// <param name="args">The associated event arguments for this request.</param>
	/// <remarks><paramref name="args"/> should be of type <see cref="MediaSeekRequestedEventArgs"/>, otherwise nothing happens.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="mediaElement"/> or <paramref name="args"/> is <see langword="null"/>. The method is <see langword="async"/> <see langword="void"/>, so the exception is raised on the <see cref="System.Threading.SynchronizationContext"/> of the caller, not thrown to it.</exception>
	public static async void MapSeekRequested(MediaElementHandler handler, MediaElement mediaElement, object? args)
	{
		ArgumentNullException.ThrowIfNull(args);

		if (args is not MediaSeekRequestedEventArgs positionArgs)
		{
			return;
		}

		ArgumentNullException.ThrowIfNull(mediaElement);

		// Captured before the await: a SeekTo whose token ends its wait cancels this task (so the later result or failure of this seek changes
		// nothing) and replaces it for the next request
		var seekCompletedTaskCompletionSource = ((IMediaElement)mediaElement).SeekCompletedTCS;

		try
		{
			await (handler.MediaManager?.Seek(positionArgs.RequestedPosition, CancellationToken.None) ?? Task.CompletedTask);
			seekCompletedTaskCompletionSource.TrySetResult();
		}
		catch (Exception ex)
		{
			// A seek that fails (for example before the player is ready) fails SeekTo: thrown from this async void method it would crash the app,
			// and SeekTo would wait for this seek forever
			seekCompletedTaskCompletionSource.TrySetException(ex);
		}
	}

	/// <summary>
	/// Maps the stop operation request between the abstract <see cref="MediaElement"/> and platform counterpart.
	/// </summary>
	/// <param name="handler">The associated handler.</param>
	/// <param name="mediaElement">The associated <see cref="MediaElement"/> instance.</param>
	/// <param name="args">The associated event arguments for this request.</param>
	/// <remarks><paramref name="args"/> is not used.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> is <see langword="null"/>.</exception>
	public static void MapStopRequested(MediaElementHandler handler, MediaElement mediaElement, object? args)
	{
		ArgumentNullException.ThrowIfNull(handler);

		handler.MediaManager?.Stop();
	}

	/// <summary>
	/// Maps a change of <see cref="MediaElement.MetadataArtworkSource"/>, or of a property of its <see cref="MediaSource"/>, between the abstract
	/// <see cref="MediaElement"/> and platform counterpart: the loaded media shows the new artwork.
	/// </summary>
	/// <param name="handler">The associated handler.</param>
	/// <param name="mediaElement">The associated <see cref="MediaElement"/> instance.</param>
	/// <remarks>Artwork that cannot be loaded is logged and left out, so the update throws nothing.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> is <see langword="null"/>.</exception>
	public static void MapMetadataArtworkSource(MediaElementHandler handler, MediaElement mediaElement)
	{
		ArgumentNullException.ThrowIfNull(handler);

		if (handler.MediaManager is not null)
		{
			AwaitUpdate(handler.MediaManager.UpdateMetadataArtwork());
		}
	}

	/// <summary>
	/// Releases the managed and unmanaged resources used by the <see cref="MediaElement"/>.
	/// </summary>
	public void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Releases the unmanaged resources used by the <see cref="MediaElement"/> and optionally releases the managed resources.
	/// </summary>
	/// <param name="disposing"><see langword="true"/> to release both managed and unmanaged resources; <see langword="false"/> to release only unmanaged resources.</param>
	protected virtual void Dispose(bool disposing)
	{
		if (disposing)
		{
			// The manager stops reporting the position of the media (its player's events, or the update it posts while the media plays), which the
			// platform holds and which references the MediaElement: a MediaElement that is not disposed (a page only disconnects its handler) is then
			// not kept alive after it is left
			MediaManager?.Dispose();
			MediaManager = null;
			PlatformDispose();

			// The typed VirtualView throws once DisconnectHandler has cleared it, and Dispose can run again after that
			if (((IElementHandler)this).VirtualView is MediaElement mediaElement)
			{
				// The platform view is released while it is shown full screen (the page is left, or the app disconnects the handler): it reports
				// nothing more, so the state it left behind would stay, and the next handler's first full screen would raise no event
				((IMediaElement)mediaElement).ReportFullScreenState(MediaElementScreenState.Default);
			}
		}
	}

	// A property mapper cannot await an update of the MediaManager. UpdateMetadataArtwork logs its own failures. UpdateSource reports a source that it
	// cannot apply, and the exceptions of the event handlers that it raises, through MediaFailed, so any other exception propagates: to the code that
	// set the Source while the update runs synchronously (the whole update on iOS and Mac Catalyst), and on the dispatcher once the update has awaited.
	// An update that a newer one replaced (OperationCanceledException) has nothing left to report.
	static void AwaitUpdate(ValueTask update)
	{
		if (update.IsCompleted)
		{
			update.GetAwaiter().GetResult();
			return;
		}

		AwaitRunningUpdate(update);

		static async void AwaitRunningUpdate(ValueTask update)
		{
			try
			{
				await update;
			}
			catch (OperationCanceledException)
			{
			}
		}
	}

	partial void PlatformRefreshPlaybackControlsVisibility(bool shouldShowPlaybackControls);

	partial void PlatformDispose();
#endif

#if ANDROID || IOS || MACCATALYST
	static void UpdateBackground(MediaElementHandler handler, MediaElement mediaElement)
	{
		// .NET MAUI paints the background on the platform view, which the player view covers
		ViewMapper.UpdateProperty(handler, mediaElement, nameof(IView.Background));

		// The mapper also runs while the handler has no platform view (after DisconnectHandler), and the PlatformView property throws then
		if (((IElementHandler)handler).PlatformView is MauiMediaElement platformView)
		{
			platformView.UpdatePlayerBackground(((IView)mediaElement).Background is not null);
		}
	}
#endif
}