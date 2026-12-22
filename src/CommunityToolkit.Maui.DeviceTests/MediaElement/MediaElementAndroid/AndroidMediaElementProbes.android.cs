using AndroidX.Media3.ExoPlayer;
using AndroidX.Media3.UI;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

public sealed class AndroidMediaElementProbeHandler : MediaElementHandler
{
	public AndroidMediaManagerProbe? Manager => (AndroidMediaManagerProbe?)MediaManager;

	protected override MauiMediaElement CreatePlatformView()
	{
		// Without a MauiContext the toolkit's own CreatePlatformView reports it
		if (MauiContext is not null)
		{
			MediaManager ??= new AndroidMediaManagerProbe(MauiContext, VirtualView,
				Dispatcher.GetForCurrentThread() ?? throw new InvalidOperationException($"{nameof(IDispatcher)} cannot be null"));
		}

		return base.CreatePlatformView();
	}

	// Reaches CreatePlatformView again, or for the first time on a handler that has no MauiContext.
	public MauiMediaElement CreatePlatformViewDirectly() => CreatePlatformView();

	// Reaches the toolkit's DisconnectHandler directly, without MAUI's guard around it.
	public void DisconnectPlatformView(MauiMediaElement platformView) => DisconnectHandler(platformView);

	// How a test reaches the finalizer path (disposing: false).
	public void InvokeDispose(bool disposing) => Dispose(disposing);
}

public sealed class AndroidMediaManagerProbe(IMauiContext context, IMediaElement mediaElement, IDispatcher dispatcher) : MediaManager(context, mediaElement, dispatcher)
{
	public PlayerView? ExposedPlayerView => PlayerView;

	public IExoPlayer? ExposedPlayer => Player;

	/// <summary>The update of the source that started last.</summary>
	public Task SourceUpdateTask { get; private set; } = Task.CompletedTask;

	/// <summary>The update of the artwork of loaded media that started last.</summary>
	public Task MetadataArtworkUpdateTask { get; private set; } = Task.CompletedTask;

	protected override ValueTask PlatformUpdateSource()
	{
		SourceUpdateTask = base.PlatformUpdateSource().AsTask();
		return new(SourceUpdateTask);
	}

	private protected override ValueTask PlatformUpdateMetadataArtwork()
	{
		MetadataArtworkUpdateTask = base.PlatformUpdateMetadataArtwork().AsTask();
		return new(MetadataArtworkUpdateTask);
	}

	// A subclass can set Player without CreatePlatformView ever running: the manager then has a player but no PlayerView.
	public void AttachPlayer(IExoPlayer player) => Player = player;

	public void InvokeDispose(bool disposing) => Dispose(disposing);
}