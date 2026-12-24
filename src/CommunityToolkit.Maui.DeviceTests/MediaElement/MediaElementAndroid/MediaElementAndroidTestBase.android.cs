using System.Diagnostics;
using System.Reflection;
using Android.App;
using Android.Content;
using Android.Runtime;
using Android.Service.Notification;
using AndroidX.Media3.ExoPlayer;
using AndroidX.Media3.Session;
using AndroidX.Media3.UI;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Services;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.Logging;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using AActivity = Android.App.Activity;
using AViewGroup = Android.Views.ViewGroup;
using MauiPlatform = Microsoft.Maui.ApplicationModel.Platform;

namespace CommunityToolkit.Maui.DeviceTests;

// The media in Resources/Raw/exoplayer/ is generated with ffmpeg, bit-exact, so it is deterministic:
//   tone.wav        3 s, 8 kHz mono PCM16 sine (ffmpeg -f lavfi -i sine=frequency=440:sample_rate=8000:duration=3 -ac 1 -c:a pcm_s16le -fflags +bitexact -flags:a +bitexact -map_metadata -1)
//   tone_short.wav  0.6 s of the same, 880 Hz: short enough to be played to its end inside a test
//   video.mp4       2 s, 64x48, 10 fps H.264 baseline (testsrc pattern, no audio)
//   art.png         8x8 solid-color PNG
//   empty.png       0 bytes: an artwork asset that exists but has no content

public abstract class MediaElementAndroidTestBase : MediaElementHandlerTestBase
{
	protected const string toneAsset = "exoplayer/tone.wav";
	protected const string shortToneAsset = "exoplayer/tone_short.wav";
	protected const string videoAsset = "exoplayer/video.mp4";
	protected const string artworkAsset = "exoplayer/art.png";

	protected static readonly TimeSpan toneDuration = TimeSpan.FromSeconds(3);
	protected static readonly TimeSpan shortToneDuration = TimeSpan.FromSeconds(0.6);

	protected const int waitTimeout = 8000;

	// On a loaded emulator host the software H.264 decoder can take far longer than 8 s to start.
	protected const int videoWaitTimeout = 30000;

	// Android sheds an UPDATE of an app's notification while the app's estimated notification rate is above 5 per second
	// (NotificationManagerService logs "Package enqueue rate is ... Shedding"; seen on the API 36 emulator). A foreground-service test posts the
	// service notification and updates it at once, so back-to-back service tests push the estimate up until a later test loses the media
	// notification it waits for. After such a test the teardown pauses until the estimate is back at that of an app that posted nothing for a
	// while: the estimator has no observable state, so there is no event to wait for, only time.
	protected const int notificationRatePause = 1500;

	// The visual runner ignores TestOptions.SkipCategories, which skips this category below API 26 only in the headless runners.
	protected MediaElementAndroidTestBase() => MediaElementSupport.SkipIfUnsupported();

	readonly List<MediaElement> hostedElements = [];
	readonly List<string> temporaryFiles = [];
	bool usesForegroundService;
	// Only hosting or disconnecting an element can start the service and post again, so both reset this.
	bool isTheNotificationRateSettled;

	// The manager logs artwork that it cannot load as a warning, which is how the failure branch becomes observable
	protected void SetupProbeBuilder(CapturingLoggerFactory loggerFactory) =>
		SetupProbeBuilder(configureBuilder: builder => builder.Services.AddSingleton<ILoggerFactory>(loggerFactory));

	protected void SetupProbeBuilder(bool isAndroidForegroundServiceEnabled = false, Action<MediaElementOptions>? configureMediaElementOptions = null, Action<MauiAppBuilder>? configureBuilder = null)
	{
		usesForegroundService = isAndroidForegroundServiceEnabled || configureMediaElementOptions is not null;
		SetupBuilder(builder =>
		{
			builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<MediaElement, AndroidMediaElementProbeHandler>());
			configureBuilder?.Invoke(builder);
		}, isAndroidForegroundServiceEnabled, configureMediaElementOptions);
	}

	protected async Task HostAsync(MediaElement mediaElement, Func<AndroidMediaElementProbeHandler, Task> test)
	{
		isTheNotificationRateSettled = false;
		hostedElements.Add(mediaElement);
		try
		{
			await AttachAndRun(mediaElement, async _ =>
			{
				await mediaElement.OnLoadedAsync();
				await test((AndroidMediaElementProbeHandler)mediaElement.Handler!);
			});
		}
		finally
		{
			await DisconnectAsync(mediaElement);
			isTheNotificationRateSettled = false;
		}
	}

	protected Task HostAsync(MediaElement mediaElement, Action<AndroidMediaElementProbeHandler> test) =>
		HostAsync(mediaElement, handler =>
		{
			test(handler);
			return Task.CompletedTask;
		});

	/// <summary>The lightest host: the view is not put into a window, which property mapping and player behavior do not need.</summary>
	protected async Task WithHandlerAsync(MediaElement mediaElement, Func<AndroidMediaElementProbeHandler, Task> test)
	{
		isTheNotificationRateSettled = false;
		hostedElements.Add(mediaElement);
		try
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler<AndroidMediaElementProbeHandler>(mediaElement);
				await test(handler);
			});
		}
		finally
		{
			await DisconnectAsync(mediaElement);
			isTheNotificationRateSettled = false;
		}
	}

	protected Task WithHandlerAsync(MediaElement mediaElement, Action<AndroidMediaElementProbeHandler> test) =>
		WithHandlerAsync(mediaElement, handler =>
		{
			test(handler);
			return Task.CompletedTask;
		});

	protected async Task PauseForTheNotificationRateAsync()
	{
		await Task.Delay(notificationRatePause);
		isTheNotificationRateSettled = true;
	}

	/// <summary>Creates the element on the UI thread, which its properties belong to.</summary>
	protected static Task<MediaElement> CreateMediaElementAsync(Action<MediaElement>? configure = null) =>
		CreateMediaElementAsync(() => new MediaElement { WidthRequest = 200, HeightRequest = 100 }, configure);

	/// <summary>For options that are init-only (AndroidViewType), which can only be set while the element is created.</summary>
	protected static Task<MediaElement> CreateMediaElementAsync(Func<MediaElement> create, Action<MediaElement>? configure = null) =>
		InvokeOnMainThreadAsync(() =>
		{
			var mediaElement = create();
			configure?.Invoke(mediaElement);
			return mediaElement;
		});

	protected static Task DisconnectAsync(MediaElement mediaElement) =>
		InvokeOnMainThreadAsync(() => mediaElement.Handler?.DisconnectHandler());

	/// <summary>
	/// For an element that is used without HostAsync/WithHandlerAsync: its handler is disconnected and the element is disposed when the
	/// test ends, also when the test fails.
	/// </summary>
	protected void DisposeWhenTheTestEnds(MediaElement mediaElement) => hostedElements.Add(mediaElement);

	protected static void SetCurrentState(MediaElement mediaElement, MediaElementState state) =>
		((IMediaElement)mediaElement).CurrentStateChanged(state);

	/// <summary>
	/// On the API 28 emulator (and, by the same skip, API 27) the media codec service (omx@1.0-service) crashes now and then while it decodes (SIGSEGV,
	/// "&gt;&gt;&gt; media.codec &lt;&lt;&lt;" in logcat) and ExoPlayer fails the load with ERROR_CODE_DECODING_FAILED: 1 of 30 loads of the
	/// 2 s test video, and it was seen in full runs too. None of the code these tests cover depends on the Android version
	/// (OnVideoSizeChanged, the resize modes, the TextureView), so they run on API 29 and later and on devices, and skip visibly on the old
	/// emulator instead of failing CI at random.
	/// </summary>
	protected static void SkipWhereTheVideoDecoderIsUnreliable() =>
		Skip.If(!OperatingSystem.IsAndroidVersionAtLeast(29) && IsEmulator(),
			"The API 28 emulator's media codec service crashes intermittently while decoding H.264 (ERROR_CODE_DECODING_FAILED), and the older emulators (API 27 in CI) are skipped with it; the video tests cover no version-specific code and run on API 29+ and on devices.");

	static bool IsEmulator() => Android.OS.Build.Hardware is "ranchu" or "goldfish";

	/// <summary>
	/// For tests of the platform view without a handler: it shows the video in the view type that the handler uses by default on this Android version.
	/// MauiMediaElement.Dispose releases the player and disposes the PlayerView.
	/// </summary>
	protected static MauiMediaElement CreateMauiMediaElementWithAPlayer(AActivity activity, out PlayerView playerView)
	{
		playerView = MediaElementOptions.DefaultAndroidViewType is AndroidViewType.TextureView ? InflateTextureViewPlayerView(activity) : new PlayerView(activity);
		playerView.Player = new ExoPlayerBuilder(activity).Build();

		return new MauiMediaElement(activity, playerView);
	}

	static PlayerView InflateTextureViewPlayerView(AActivity activity)
	{
		var layoutId = activity.Resources?.GetIdentifier("textureview", "layout", activity.PackageName) ?? throw new InvalidOperationException("The activity has no resources.");
		return Assert.IsType<PlayerView>(activity.LayoutInflater.Inflate(layoutId, null));
	}

	protected static MauiMediaElement GetMauiMediaElement(MediaElement mediaElement) =>
		(MauiMediaElement)(mediaElement.Handler?.PlatformView ?? throw new InvalidOperationException("The MediaElement has no handler."));

	// MauiMediaElement (CoordinatorLayout) > RelativeLayout > PlayerView
	protected static PlayerView GetPlayerView(MauiMediaElement platformView) =>
		(PlayerView)((AViewGroup)platformView.GetChildAt(0)!).GetChildAt(0)!;

	protected static PlayerView GetPlayerView(MediaElement mediaElement) => GetPlayerView(GetMauiMediaElement(mediaElement));

	protected static IExoPlayer GetPlayer(MediaElement mediaElement) => (IExoPlayer)GetPlayerView(mediaElement).Player!;

	/// <summary>The class name that the manifest gives the service ([Service(Name = ...)] on MediaControlsService).</summary>
	protected const string mediaControlsServiceName = "communityToolkit.maui.media.services";

	/// <summary>The id that MediaControlsService gives its notification (foreground service and media notification share it).</summary>
	protected const int serviceNotificationId = 1;

	const string mediaStyleTemplate = "android.app.Notification$MediaStyle";

	protected static ActivityManager.RunningServiceInfo? FindMediaControlsService()
	{
		var context = MauiPlatform.AppContext;
		var activityManager = (ActivityManager)context.GetSystemService(Context.ActivityService)!;
#pragma warning disable CS0618, CA1422 // Deprecated for other apps' services: it still lists the caller's own, which is all that is asked here.
		var services = activityManager.GetRunningServices(200);
#pragma warning restore CS0618, CA1422
		return services?.FirstOrDefault(info => info.Service?.PackageName == context.PackageName && info.Service?.ClassName == mediaControlsServiceName);
	}

	protected static StatusBarNotification[] GetActiveNotifications()
	{
		var notificationManager = (NotificationManager)MauiPlatform.AppContext.GetSystemService(Context.NotificationService)!;
		return notificationManager.GetActiveNotifications() ?? [];
	}

	protected static Notification? FindServiceNotification() =>
		GetActiveNotifications().FirstOrDefault(activeNotification => activeNotification.Id == serviceNotificationId)?.Notification;

	protected static void CancelAllNotifications() =>
		((NotificationManager)MauiPlatform.AppContext.GetSystemService(Context.NotificationService)!).CancelAll();

	protected static bool IsMediaStyle(Notification? notification) => notification?.Extras?.GetString(Notification.ExtraTemplate) == mediaStyleTemplate;

	protected static Task WaitForMediaControlsServiceToStopAsync(int timeout = waitTimeout) =>
		WaitUntilAsync(() => FindMediaControlsService() is null && GetActiveNotifications().Length == 0, "MediaControlsService was never stopped (or its notification stayed).", timeout);

	private protected static BoundServiceConnection? GetServiceConnection(MediaManager manager) =>
		(BoundServiceConnection?)typeof(MediaManager).GetField("connection", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(manager);

	protected static MediaSession? GetMediaSession(MediaManager manager) =>
		(MediaSession?)typeof(MediaManager).GetField("session", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(manager);

	protected static async Task<byte[]> ReadAssetAsync(string asset)
	{
		await using var input = await FileSystem.OpenAppPackageFileAsync(asset);
		using var output = new MemoryStream();
		await input.CopyToAsync(output);
		return output.ToArray();
	}

	protected async Task<string> CopyAssetToCacheAsync(string asset, string? fileNamePrefix = null) =>
		await WriteToCacheAsync(await ReadAssetAsync(asset), Path.GetFileName(asset), fileNamePrefix);

	protected async Task<string> WriteToCacheAsync(byte[] content, string fileName, string? fileNamePrefix = null)
	{
		var path = Path.Combine(FileSystem.CacheDirectory, $"{fileNamePrefix ?? Guid.NewGuid().ToString("N")}_{fileName}");
		await File.WriteAllBytesAsync(path, content);
		temporaryFiles.Add(path);
		return path;
	}

	protected const string unableToLoadArtwork = "Unable to load the metadata artwork";

	protected static string[] GetArtworkWarnings(CapturingLoggerFactory log) =>
		[.. log.Entries.Where(entry => entry is { Level: LogLevel.Warning, Category: nameof(MediaManager) }).Select(entry => entry.Message)];

	protected static string[] GetOpenFileTargets() =>
		Directory.GetFiles("/proc/self/fd")
			.Select(descriptor =>
			{
				try
				{
					return new FileInfo(descriptor).LinkTarget;
				}
				catch (IOException)
				{
					// The descriptor was closed while the directory was read.
					return null;
				}
			})
			.OfType<string>()
			.ToArray();

	protected static byte[] GetArtwork(MediaElement mediaElement) =>
		GetPlayer(mediaElement).CurrentMediaItem!.MediaMetadata!.ArtworkData?.ToArray() ?? [];


	/// <summary>
	/// Names the survivors itself because AssertionExtensions.WaitForGC describes a survivor with its ToString(), which throws
	/// ObjectDisposedException for a Java peer that was disposed (a leaked platform view).
	/// </summary>
	protected static async Task AssertCollectedAsync(params (string Name, WeakReference Reference)[] references)
	{
		var collected = await AssertionExtensions.WaitForCollect(references.Select(reference => reference.Reference).ToArray());

		Assert.True(collected, $"Still alive after the forced collections: {string.Join(", ", references.Where(reference => reference.Reference.IsAlive).Select(reference => reference.Name))}.");
	}

	// A view that was in a window is collected later than one that never was. On the API 36 emulator the view and its player view were collected
	// about 1.9 s after their removal, whether or not they had been in full screen, and the shared collection loop gives up before that. The
	// window listener was collected after about 150 ms. A listener the window still referenced would keep the view alive as long as the window.
	protected static async Task AssertCollectedWithinAsync(TimeSpan timeout, params (string Name, WeakReference Reference)[] references)
	{
		var stopwatch = Stopwatch.StartNew();
		while (stopwatch.Elapsed < timeout && references.Any(reference => reference.Reference.IsAlive))
		{
			await AssertionExtensions.Collect();
			await Task.Delay(100);
		}

		await AssertCollectedAsync(references);
	}

	protected static Task WaitUntilAsync(Func<bool> condition, string message, int timeout = waitTimeout) =>
		AssertEventually(condition, timeout, 25, message);

	protected static async Task WaitUntilAsync(Func<bool> condition, Func<string> failureMessage, int timeout = waitTimeout)
	{
		if (!await Wait(condition, timeout, 25))
		{
			Assert.Fail(failureMessage());
		}
	}

	protected static string DescribeServiceNotification()
	{
		var statusBarNotification = GetActiveNotifications().FirstOrDefault(activeNotification => activeNotification.Id == serviceNotificationId);
		var notification = statusBarNotification?.Notification;
		return FormattableString.Invariant($"title: '{GetNotificationExtra(notification, Notification.ExtraTitle)}', text: '{GetNotificationExtra(notification, Notification.ExtraText)}', IsMediaStyle: {IsMediaStyle(notification)}, Flags: {notification?.Flags}, PostTime: {statusBarNotification?.PostTime}");
	}

	static string? GetNotificationExtra(Notification? notification, string key) => notification?.Extras?.GetCharSequence(key)?.ToString();

	// IsPlaying, because media that ends reports its end position even when the position never followed the playback. The media has to loop, so that
	// a stalled UI thread cannot let the short tone end before the wait is met.
	protected static Task WaitUntilPlayingPositionPassesAsync(MediaElement mediaElement, TimeSpan position) =>
		WaitUntilAsync(() => GetPlayer(mediaElement).IsPlaying && mediaElement.Position > position,
			() => FormattableString.Invariant($"MediaElement.Position did not pass {position} while the media played: it is {mediaElement.Position} ({DescribePlayback(mediaElement)})."));

	protected static Task WaitForStateAsync(MediaElement mediaElement, MediaElementState state, int timeout = waitTimeout) =>
		WaitUntilAsync(() => mediaElement.CurrentState == state, $"The MediaElement never reached {state}.", timeout);

	/// <summary>
	/// A MediaFailed ends the wait at once and fails with the player's error, instead of waiting for the timeout and reporting a missing
	/// duration.
	/// </summary>
	protected static async Task WaitUntilLoadedAsync(MediaElement mediaElement, MediaElementRecorder recorder, int timeout = waitTimeout)
	{
		var loaded = await Wait(() => recorder.FailureMessages.Count > 0 || (recorder.OpenedCount > 0 && mediaElement.Duration > TimeSpan.Zero), timeout, 25);

		AssertNoMediaFailure(recorder);
		if (!loaded)
		{
			Assert.Fail($"{(recorder.OpenedCount == 0 ? "MediaOpened was never raised" : "The duration was never reported")} ({DescribePlayback(mediaElement)}).");
		}
	}

	protected static async Task WaitUntilVideoSizeIsKnownAsync(MediaElement mediaElement, MediaElementRecorder recorder)
	{
		var known = await Wait(() => recorder.FailureMessages.Count > 0 || mediaElement.MediaWidth > 0, videoWaitTimeout, 25);

		AssertNoMediaFailure(recorder);
		if (!known)
		{
			Assert.Fail($"The video size was never reported ({DescribePlayback(mediaElement)}).");
		}
	}

	// Player.STATE_IDLE, STATE_BUFFERING, STATE_READY and STATE_ENDED, as MediaManager names them
	protected static string DescribePlaybackState(int playbackState)
	{
		const int idleState = 1;
		const int bufferingState = 2;
		const int readyState = 3;
		const int endedState = 4;

		return playbackState switch
		{
			idleState => "idle",
			bufferingState => "buffering",
			readyState => "ready",
			endedState => "ended",
			var other => other.ToString(System.Globalization.CultureInfo.InvariantCulture),
		};
	}

	/// <summary>
	/// The state of the player, for a failure message. MediaManager reports the duration only once the player is ready, and a source without
	/// audio is ready only once the video decoder has produced a frame: a decoder that never does (the emulator's goldfish decoder on some
	/// hosts, see eng/devices/LOCAL.md) leaves the player buffering, which the message then says.
	/// </summary>
	protected static string DescribePlayback(MediaElement mediaElement)
	{
		if (mediaElement.Handler?.PlatformView is not MauiMediaElement)
		{
			return "the element has no handler";
		}

		try
		{
			var player = GetPlayer(mediaElement);
			var playbackState = DescribePlaybackState(player.PlaybackState);
			var description = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"player {playbackState}, position {player.CurrentPosition} ms, MediaElement {mediaElement.CurrentState}");

			// The video renderer knows the format of its input once a decoder has been set up, and the size of its output from the first frame.
			if (player.PlaybackState == AndroidX.Media3.Common.BasePlayer.InterfaceConsts.StateBuffering && player.VideoFormat is AndroidX.Media3.Common.Format videoFormat && player.VideoSize is not { Width: > 0 })
			{
				return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{description}; the video decoder never produced a frame: its input is {videoFormat.SampleMimeType} {videoFormat.Width}x{videoFormat.Height} and its output has no size yet");
			}

			return description;
		}
		catch (Exception exception)
		{
			return $"the player state could not be read: {exception.GetType().Name}: {exception.Message}";
		}
	}

	static void AssertNoMediaFailure(MediaElementRecorder recorder) =>
		Assert.True(recorder.FailureMessages.Count == 0, $"The media failed to load: {string.Join(" | ", recorder.FailureMessages)}");

	// Handlers are disconnected before the base class disposes the MauiApp, so a test that failed half way never leaves a player or
	// the foreground service running for the next test.
	protected override async ValueTask DisposeAsyncCore()
	{
		try
		{
			// The pause that ended the test came after the service stopped and nothing was hosted since, so the teardown would only repeat it.
			var mustPauseForTheNotificationRate = usesForegroundService
				&& !(isTheNotificationRateSettled && FindMediaControlsService() is null && GetActiveNotifications().Length is 0);

			foreach (var mediaElement in hostedElements)
			{
				try
				{
					await DisconnectAsync(mediaElement);
				}
				catch (Exception ex) when (ex is ObjectDisposedException or Java.Lang.Throwable)
				{
					// Already released by the test itself.
				}

				await InvokeOnMainThreadAsync(() => mediaElement.Dispose());
			}

			// Disconnecting stops MediaControlsService asynchronously: the next test must not start in the middle of that.
			try
			{
				await WaitForMediaControlsServiceToStopAsync();
			}
			catch (Exception ex)
			{
				var leftovers = string.Join(", ", GetActiveNotifications().Select(notification => $"id {notification.Id} flags {notification.Notification?.Flags}"));
				var serviceState = FindMediaControlsService() is null ? "gone" : "listed";
				// A notification that stayed would otherwise fail every later test's teardown too.
				CancelAllNotifications();
				throw new InvalidOperationException($"{ex.Message} Service {serviceState}; notifications: [{leftovers}].", ex);
			}

			if (mustPauseForTheNotificationRate)
			{
				await Task.Delay(notificationRatePause);
			}
		}
		finally
		{
			try
			{
				await base.DisposeAsyncCore();
			}
			finally
			{
				foreach (var file in temporaryFiles)
				{
					File.Delete(file);
				}
			}
		}
	}
}

public sealed class MediaElementRecorder : IDisposable
{
	readonly MediaElement mediaElement;
	readonly object gate = new();
	readonly List<(MediaElementState Previous, MediaElementState Current)> transitions = [];
	readonly List<string> failureMessages = [];
	int openedCount, endedCount, seekCompletedCount;

	public MediaElementRecorder(MediaElement mediaElement)
	{
		this.mediaElement = mediaElement;
		mediaElement.StateChanged += OnStateChanged;
		mediaElement.MediaOpened += OnMediaOpened;
		mediaElement.MediaEnded += OnMediaEnded;
		mediaElement.MediaFailed += OnMediaFailed;
		mediaElement.SeekCompleted += OnSeekCompleted;
	}

	public int OpenedCount => Read(() => openedCount);

	public int EndedCount => Read(() => endedCount);

	public int SeekCompletedCount => Read(() => seekCompletedCount);

	public IReadOnlyList<string> FailureMessages => Read(() => failureMessages.ToArray());

	public IReadOnlyList<(MediaElementState Previous, MediaElementState Current)> Transitions => Read(() => transitions.ToArray());

	public IReadOnlyList<MediaElementState> States => Read(() => transitions.Select(t => t.Current).ToArray());

	public void Dispose()
	{
		mediaElement.StateChanged -= OnStateChanged;
		mediaElement.MediaOpened -= OnMediaOpened;
		mediaElement.MediaEnded -= OnMediaEnded;
		mediaElement.MediaFailed -= OnMediaFailed;
		mediaElement.SeekCompleted -= OnSeekCompleted;
	}

	T Read<T>(Func<T> read)
	{
		lock (gate)
		{
			return read();
		}
	}

	void OnStateChanged(object? sender, MediaStateChangedEventArgs e) => Write(() => transitions.Add((e.PreviousState, e.NewState)));

	void OnMediaOpened(object? sender, EventArgs e) => Write(() => openedCount++);

	void OnMediaEnded(object? sender, EventArgs e) => Write(() => endedCount++);

	void OnMediaFailed(object? sender, MediaFailedEventArgs e) => Write(() => failureMessages.Add(e.ErrorMessage));

	void OnSeekCompleted(object? sender, EventArgs e) => Write(() => seekCompletedCount++);

	void Write(Action write)
	{
		lock (gate)
		{
			write();
		}
	}
}

/// <summary>
/// Disposing a managed peer (what <c>Dispose()</c> on a view or player does) invalidates the peer, so the state of a Java object that was
/// released can only be read through a new peer that wraps the same object. A JNI global reference keeps the Java object reachable for that.
/// </summary>
public sealed class JavaObjectReference : IDisposable
{
	nint globalReference;

	public JavaObjectReference(Java.Lang.Object javaObject) => globalReference = JNIEnv.NewGlobalRef(javaObject.Handle);

	public T GetPeer<T>() where T : class, IJavaObject =>
		Java.Lang.Object.GetObject<T>(globalReference, JniHandleOwnership.DoNotTransfer) ?? throw new InvalidOperationException("The Java object is gone.");

	public void Dispose()
	{
		if (globalReference != 0)
		{
			JNIEnv.DeleteGlobalRef(globalReference);
			globalReference = 0;
		}
	}
}

public sealed class CapturingLoggerFactory : ILoggerFactory
{
	readonly object gate = new();
	readonly List<(LogLevel Level, string Category, string Message)> entries = [];
	readonly List<Exception?> exceptions = [];

	public IReadOnlyList<(LogLevel Level, string Category, string Message)> Entries
	{
		get
		{
			lock (gate)
			{
				return entries.ToArray();
			}
		}
	}

	public IReadOnlyList<string> Messages => [.. Entries.Select(entry => entry.Message)];

	/// <summary>The exception of each entry of <see cref="Entries"/>, at the same index.</summary>
	public IReadOnlyList<Exception?> Exceptions
	{
		get
		{
			lock (gate)
			{
				return exceptions.ToArray();
			}
		}
	}

	public ILogger CreateLogger(string categoryName) => new CapturingLogger(this, categoryName);

	public void AddProvider(ILoggerProvider provider)
	{
	}

	public void Dispose()
	{
	}

	sealed class CapturingLogger(CapturingLoggerFactory factory, string category) : ILogger
	{
		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			lock (factory.gate)
			{
				factory.entries.Add((logLevel, category, formatter(state, exception)));
				factory.exceptions.Add(exception);
			}
		}
	}
}