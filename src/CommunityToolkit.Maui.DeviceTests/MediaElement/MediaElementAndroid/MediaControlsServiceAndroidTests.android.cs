using System.Reflection;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Service.Notification;
using AndroidX.Core.App;
using AndroidX.Media3.ExoPlayer;
using AndroidX.Media3.Session;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.DeviceTests.Runners.HeadlessRunner;
using CommunityToolkit.Maui.Media.Services;
using CommunityToolkit.Maui.Services;
using CommunityToolkit.Maui.Views;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using IBinder = Android.OS.IBinder;
using PlayerConsts = AndroidX.Media3.Common.BasePlayer.InterfaceConsts;

namespace CommunityToolkit.Maui.DeviceTests;

// The notification and foreground-type branches depend on the Android version: each device checks the branch that its version takes (the CI
// legs from API 27 to 37.0 run these tests: the MediaElementAndroid category skips below API 26).
[Category(TestCategory.MediaElementAndroid)]
[Collection(TestCollections.DisableParallelization)]
public class MediaControlsServiceAndroidTests : MediaElementAndroidTestBase
{
	static readonly FieldInfo playerNotificationManagerField = typeof(MediaControlsService).GetField("playerNotificationManager", BindingFlags.Instance | BindingFlags.NonPublic)!;
	static readonly FieldInfo cancelStragglerHandlerField = typeof(MediaControlsService).GetField("cancelStragglerHandler", BindingFlags.Instance | BindingFlags.NonPublic)!;
	static readonly FieldInfo notificationBuilderField = typeof(MediaControlsService).GetField("notificationBuilder", BindingFlags.Instance | BindingFlags.NonPublic)!;
	static readonly FieldInfo notificationSessionField = typeof(MediaControlsService).GetField("notificationSession", BindingFlags.Instance | BindingFlags.NonPublic)!;

	async Task HostBoundAsync(MediaElement mediaElement, Func<AndroidMediaElementProbeHandler, BoundServiceConnection, Task> test)
	{
		await HostAsync(mediaElement, async handler =>
		{
			var connection = GetServiceConnection(handler.Manager!) ?? throw new InvalidOperationException("The MediaManager has no service connection.");
			// The system connects the manager to the service on a later turn of the UI thread.
			await WaitUntilAsync(() => connection.IsConnected, "The MediaManager never connected to MediaControlsService.");
			await test(handler, connection);
		});
	}

	static async Task WaitForForegroundNotificationAsync(BoundServiceConnection connection)
	{
		if (!await Wait(() => FindMediaControlsService()?.Foreground == true && FindServiceNotification() is not null, waitTimeout, 25))
		{
			Assert.Fail($"MediaControlsService never showed its foreground notification.{Environment.NewLine}{await DescribeNotificationStateAsync(connection)}");
		}
	}

	// The failure of this wait is rare and only seen in CI, so its message has to say which layer lost the notification: the service, the
	// permission, the app's own notification, or Android's view of it.
	static async Task<string> DescribeNotificationStateAsync(BoundServiceConnection connection) => string.Join(Environment.NewLine,
	[
		DescribeSafely("service", DescribeForegroundService),
		DescribeSafely("notification permission", DescribeNotificationPermission),
		DescribeSafely("active notifications", DescribeActiveNotifications),
		DescribeSafely("connection", () => DescribeConnection(connection)),
		await DescribeSafelyAsync("dumpsys activity services", () => DescribeAndroidDumpAsync($"dumpsys activity services {PackageName}", maxCharacters: 4096)),
		await DescribeSafelyAsync("dumpsys notification", () => DescribeAndroidDumpAsync($"dumpsys notification --noredact --package {PackageName}", maxCharacters: 16384)),
	]);

	static string PackageName => Microsoft.Maui.ApplicationModel.Platform.AppContext.PackageName!;

	// A diagnostic must never replace the failure that it describes.
	static string DescribeSafely(string name, Func<string> describe)
	{
		try
		{
			return FormattableString.Invariant($"{name}: {describe()}");
		}
		catch (Exception exception)
		{
			return FormattableString.Invariant($"{name}: unavailable: {exception.GetType().Name}: {exception.Message}");
		}
	}

	static async Task<string> DescribeSafelyAsync(string name, Func<Task<string>> describe)
	{
		try
		{
			return FormattableString.Invariant($"{name}: {await describe()}");
		}
		catch (Exception exception)
		{
			return FormattableString.Invariant($"{name}: unavailable: {exception.GetType().Name}: {exception.Message}");
		}
	}

	static string DescribeForegroundService()
	{
		var service = FindMediaControlsService();
		return service is null
			? "not listed as running"
			: FormattableString.Invariant($"listed, Started: {service.Started}, Foreground: {service.Foreground}, ClientCount: {service.ClientCount}, Restarting: {service.Restarting}");
	}

	static string DescribeNotificationPermission()
	{
		var context = Microsoft.Maui.ApplicationModel.Platform.AppContext;
		var areNotificationsEnabled = NotificationManagerCompat.From(context)!.AreNotificationsEnabled();
		var permission = OperatingSystem.IsAndroidVersionAtLeast(33)
			? $"POST_NOTIFICATIONS granted: {AndroidRuntimePermissions.IsGranted("android.permission.POST_NOTIFICATIONS")}"
			: "POST_NOTIFICATIONS does not exist before Android 13";
		return FormattableString.Invariant($"AreNotificationsEnabled: {areNotificationsEnabled}, {permission}");
	}

	static string DescribeActiveNotifications()
	{
		var now = Java.Lang.JavaSystem.CurrentTimeMillis();
		var notifications = GetActiveNotifications();
		return notifications.Length is 0
			? "none"
			: string.Join("; ", notifications.Select(notification => FormattableString.Invariant(
				$"[id {notification.Id}, tag '{notification.Tag}', IsMediaStyle: {IsMediaStyle(notification.Notification)}, Flags: {notification.Notification?.Flags}, PostTime: {notification.PostTime}, posted {now - notification.PostTime} ms ago]")));
	}

	static string DescribeConnection(BoundServiceConnection connection)
	{
		var description = new List<string> { FormattableString.Invariant($"IsConnected: {connection.IsConnected}") };
		description.Add(DescribeSafely("player", () => DescribePlayerOf(connection)));
		description.Add(DescribeSafely("service notification", () => DescribeNotificationOfTheServiceOf(connection)));
		return string.Join(", ", description);
	}

	static string DescribePlayerOf(BoundServiceConnection connection)
	{
		var manager = connection.Activity ?? throw new InvalidOperationException("The connection has no MediaManager");
		var session = GetMediaSession(manager);
		var player = (IExoPlayer?)typeof(MediaManager).GetProperty("Player", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(manager);
		return player is null
			? FormattableString.Invariant($"no player, session set: {session is not null}")
			: FormattableString.Invariant($"{DescribePlaybackState(player.PlaybackState)}, session set: {session is not null}");
	}

	static string DescribeNotificationOfTheServiceOf(BoundServiceConnection connection)
	{
		var service = connection.Binder?.Service ?? throw new InvalidOperationException("the service never connected, so its state cannot be read");
		var didReachUpdateNotifications = notificationSessionField.GetValue(service) is not null;
		var builder = (NotificationCompat.Builder?)notificationBuilderField.GetValue(service);
		var isBuiltAsMediaStyle = IsMediaStyle(builder?.Build());
		return FormattableString.Invariant($"UpdateNotifications reached: {didReachUpdateNotifications}, builder exists: {builder is not null}, builder builds a MediaStyle notification: {isBuiltAsMediaStyle}, ForegroundServiceType: {DescribeForegroundServiceType(service)}");
	}

	static string DescribeForegroundServiceType(MediaControlsService service) => OperatingSystem.IsAndroidVersionAtLeast(29)
		? service.ForegroundServiceType.ToString()
		: "not available before Android 10";

	// The shell runs on the instrumentation's UiAutomation: a visual runner has none. Reading it can reconnect it, which must not happen on
	// the UI thread, where this description runs.
	static async Task<string> DescribeAndroidDumpAsync(string command, int maxCharacters)
	{
		var shellTimeout = TimeSpan.FromSeconds(15);
		if (MauiTestInstrumentation.Current is null)
		{
			return "unavailable: the app was not started by an instrumentation";
		}

		var shellTask = Task.Run(() => AndroidRuntimePermissions.RunShellCommand(command));
		if (await Task.WhenAny(shellTask, Task.Delay(shellTimeout)) != shellTask)
		{
			// Only a task that can't be awaited any more is left to a continuation: it logs the fault the way a catch block would.
			_ = shellTask.ContinueWith(
				finishedShellTask => Android.Util.Log.Warn(nameof(MediaControlsServiceAndroidTests), $"A late shell command failed: {finishedShellTask.Exception?.GetBaseException().Message}"),
				CancellationToken.None,
				TaskContinuationOptions.OnlyOnFaulted,
				TaskScheduler.Default);
			return FormattableString.Invariant($"unavailable: the shell command did not finish within {shellTimeout.TotalSeconds} seconds");
		}

		var text = await shellTask;
		return text.Length <= maxCharacters ? text : text[..maxCharacters] + "...(cut)";
	}

	[Fact]
	public async Task EnabledForegroundServiceRunsMediaControlsServiceInTheForegroundWithItsChannel()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		Assert.True(mediaElement.IsAndroidForegroundServiceEnabled);
		Assert.Null(FindMediaControlsService());

		await HostBoundAsync(mediaElement, async (handler, connection) =>
		{
			await WaitUntilAsync(() => FindMediaControlsService()?.Foreground == true, "MediaControlsService never entered the foreground.");

			Assert.True(FindMediaControlsService()!.Started);
			var service = connection.Binder!.Service;
			if (OperatingSystem.IsAndroidVersionAtLeast(29))
			{
				Assert.Equal(ForegroundService.TypeMediaPlayback, service.ForegroundServiceType);
			}

			var channel = service.NotificationManager!.GetNotificationChannel("1");
			Assert.NotNull(channel);
			Assert.Equal("1", channel.Name);
			Assert.Equal(NotificationImportance.Low, channel.Importance);
		});
	}

	[Fact]
	public async Task StoppingTheServiceRightAfterItConnectedLeavesNoNotificationBehind()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);

		// Android 11 delays a post by 200 ms and defers an app's cancel behind it, so the notification of a service that stops this soon
		// used to stay: the race only shows in some of the repetitions.
		for (var repetition = 0; repetition < 5; repetition++)
		{
			var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));

			await HostBoundAsync(mediaElement, (_, _) => Task.CompletedTask);

			await WaitForMediaControlsServiceToStopAsync();
			await PauseForTheNotificationRateAsync();
			Assert.Empty(GetActiveNotifications());
		}
	}

	[Fact]
	public async Task StoppingTheServiceBeforeItConnectedLeavesNoNotificationBehind()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);

		// The service cannot be created in the UI turn that started it, so the disconnect is always before it was created: Android kills the
		// app when a service that was started for the foreground is brought down before it called startForeground.
		for (var repetition = 0; repetition < 5; repetition++)
		{
			var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
			BoundServiceConnection? connection = null;

			await WithHandlerAsync(mediaElement, handler =>
			{
				connection = GetServiceConnection(handler.Manager!) ?? throw new InvalidOperationException("The MediaManager has no service connection.");
				Assert.False(connection.IsConnected);

				((IElementHandler)handler).DisconnectHandler();
			});

			await WaitUntilAsync(() => connection!.Handle == IntPtr.Zero, "The connection was never stopped and disposed.");
			await WaitForMediaControlsServiceToStopAsync();
			await PauseForTheNotificationRateAsync();
			Assert.Empty(GetActiveNotifications());
		}
	}

	[Fact]
	public async Task StoppingTheLastManagerBeforeItConnectedLeavesNoNotificationBehind()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);

		// The first manager posted the notification: the second one is the last to stop, before its own connection landed.
		for (var repetition = 0; repetition < 5; repetition++)
		{
			var firstElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
			var secondElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
			BoundServiceConnection? secondConnection = null;

			await HostBoundAsync(firstElement, async (firstHandler, firstConnection) =>
			{
				await WaitForForegroundNotificationAsync(firstConnection);

				await WithHandlerAsync(secondElement, secondHandler =>
				{
					secondConnection = GetServiceConnection(secondHandler.Manager!) ?? throw new InvalidOperationException("The MediaManager has no service connection.");
					Assert.False(secondConnection.IsConnected);

					((IElementHandler)firstHandler).DisconnectHandler();
					((IElementHandler)secondHandler).DisconnectHandler();
				});
			});

			await WaitUntilAsync(() => secondConnection!.Handle == IntPtr.Zero, "The connection was never stopped and disposed.");
			await WaitForMediaControlsServiceToStopAsync();
			await PauseForTheNotificationRateAsync();
			Assert.Empty(GetActiveNotifications());
		}
	}

	// A first start can load its media before the manager connects. CI runs this test after POST_NOTIFICATIONS is granted, so CI covers
	// only that state, not the state without the permission in which the flaky foreground-notification wait failed.
	[Fact]
	public async Task ServiceShowsTheMediaNotificationWhenTheMediaIsReadyBeforeItsManagerConnected()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		var context = new ContextThatHoldsBackTheConnection(Microsoft.Maui.ApplicationModel.Platform.AppContext);
		MediaManager.ServiceContextOverride = context;

		try
		{
			await HostAsync(mediaElement, async handler =>
			{
				var connection = GetServiceConnection(handler.Manager!) ?? throw new InvalidOperationException("The MediaManager has no service connection.");
				var player = GetPlayer(mediaElement);

				await WaitUntilAsync(() => player.PlaybackState == PlayerConsts.StateReady, () => $"The player never became ready ({DescribePlayback(mediaElement)}).");
				Assert.False(connection.IsConnected);

				await InvokeOnMainThreadAsync(context.ReleaseHeldConnections);
				await WaitUntilAsync(() => connection.IsConnected, "The MediaManager never connected to MediaControlsService after its connection was released.");

				await WaitForForegroundNotificationAsync(connection);
				if (!await Wait(() => IsMediaStyle(FindServiceNotification()), waitTimeout, 25))
				{
					Assert.Fail($"The service notification never became the media notification.{Environment.NewLine}{await DescribeNotificationStateAsync(connection)}");
				}

				// A passing run reads the field that the failure message relies on, so renaming it fails here instead of blanking that message
				Assert.NotNull(notificationSessionField.GetValue(connection.Binder!.Service));
			});
		}
		finally
		{
			// The manager unbinds through whichever context is set when it stops, so the held connections are released while it is still set.
			await InvokeOnMainThreadAsync(context.ReleaseHeldConnections);
			MediaManager.ServiceContextOverride = null;
		}
	}

	[Fact]
	public async Task ForegroundServiceCanBeEnabledWithTheMediaElementOptions()
	{
		// A variable, not the literal true: the MediaElement source generator turns a literal into assembly-level manifest permissions and into a
		// CommunityToolkit.Maui.Android namespace that would hide every Android.* name of this app. The manifest of the test app declares them.
		var enableForegroundService = true;
		SetupProbeBuilder(configureMediaElementOptions: options => options.SetIsAndroidForegroundServiceEnabled(enableForegroundService));
		var mediaElement = await CreateMediaElementAsync();
		Assert.True(mediaElement.IsAndroidForegroundServiceEnabled);

		await HostBoundAsync(mediaElement, async (handler, connection) =>
		{
			// No Source is needed: the service starts when the handler connects.
			await WaitUntilAsync(() => FindMediaControlsService()?.Foreground == true, "MediaControlsService never entered the foreground.");
		});
	}

	[Fact]
	public async Task DefaultOptionsNeverStartMediaControlsService()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);
		Assert.False(mediaElement.IsAndroidForegroundServiceEnabled);

		await HostAsync(mediaElement, async handler =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			// Without the foreground service there is no notification to update either.
			handler.Manager!.UpdateNotifications();

			Assert.Null(GetServiceConnection(handler.Manager));
			Assert.Null(FindMediaControlsService());
			Assert.Empty(GetActiveNotifications());
		});
	}

	[Fact]
	public async Task ServiceNotificationIsTheMediaNotificationOfTheMediaSession()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));

		await HostBoundAsync(mediaElement, async (handler, connection) =>
		{
			// The connection refreshes the notification when it connects (UpdateNotifications found no service while the source was loaded).
			// Before Android 13 the PlayerNotificationManager then posts its own version under the same id, which the system marks as the
			// foreground notification again some milliseconds later (the flags are missing in between): wait for the settled notification.
			// GetActiveNotifications also returns records that are still queued; Android 13 gives those the foreground flag at once
			// but adds NoClear only when it posts them, so NoClear is part of the settled state.
			await WaitUntilAsync(() => FindServiceNotification() is Notification posted && IsMediaStyle(posted) && posted.Flags.HasFlag(NotificationFlags.ForegroundService) && posted.Flags.HasFlag(NotificationFlags.NoClear),
				"The service never showed a media notification that is its foreground notification and cannot be swiped away.");
			var notification = FindServiceNotification()!;
			var session = GetMediaSession(handler.Manager!)!;

			Assert.Equal("1", notification.ChannelId);
			Assert.Equal(NotificationVisibility.Public, notification.Visibility);
			Assert.NotNull(notification.SmallIcon);
			Assert.True(session.PlatformToken!.Equals(notification.Extras!.Get(Notification.ExtraMediaSession)), "The notification is not bound to the MediaSession of the manager.");
		});
	}

	// Android 13 and later render the transport controls of a MediaStyle notification themselves; before that the service lets a
	// PlayerNotificationManager add the actions (SetLegacyNotifications).
	[Fact]
	public async Task NotificationHasTransportActionsOnlyBeforeAndroid13()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));

		await HostBoundAsync(mediaElement, async (handler, connection) =>
		{
			await WaitUntilAsync(() => IsMediaStyle(FindServiceNotification()), "The service never posted a media notification.");

			if (OperatingSystem.IsAndroidVersionAtLeast(33))
			{
				Assert.Empty(FindServiceNotification()!.Actions ?? []);
				Assert.Null(playerNotificationManagerField.GetValue(connection.Binder!.Service));
			}
			else
			{
				await WaitUntilAsync(() => FindServiceNotification()?.Actions?.Count > 0, "The PlayerNotificationManager never added the transport actions.");
				AotSafeAssert.NotEmpty(FindServiceNotification()!.Extras!.GetIntArray(Notification.ExtraCompactActions)!);
				Assert.NotNull(playerNotificationManagerField.GetValue(connection.Binder!.Service));
			}
		});
	}

	// Before Android 13 the PlayerNotificationManager replaces the notification that StartForegroundServices built with its own, under the same
	// id: both have the content intent (CreateActivityPendingIntent), so whichever one the test reads opens the app.
	[Fact]
	public async Task NotificationOpensTheAppWhenTapped()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));

		await HostBoundAsync(mediaElement, async (handler, connection) =>
		{
			await WaitUntilAsync(() => IsMediaStyle(FindServiceNotification()), "The service never posted a media notification.");

			var contentIntent = FindServiceNotification()!.ContentIntent;

			Assert.NotNull(contentIntent);
			Assert.Equal(Microsoft.Maui.ApplicationModel.Platform.AppContext.PackageName, contentIntent.CreatorPackage);
		});
	}

	[Fact]
	public async Task UpdatingNotificationsPostsTheNotificationAgain()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));

		await HostBoundAsync(mediaElement, async (handler, connection) =>
		{
			await WaitUntilAsync(() => IsMediaStyle(FindServiceNotification()), "The service never posted a media notification.");
			var postedBefore = GetActiveNotifications().Single(n => n.Id == serviceNotificationId).PostTime;

			handler.Manager!.UpdateNotifications();

			await WaitUntilAsync(() => GetActiveNotifications().Single(n => n.Id == serviceNotificationId).PostTime > postedBefore, "UpdateNotifications did not post the notification again.");
			Assert.True(IsMediaStyle(FindServiceNotification()));
		});
	}

	static string? GetServiceNotificationTitle() => FindServiceNotification()?.Extras?.GetCharSequence(Notification.ExtraTitle)?.ToString();

	static string? GetServiceNotificationText() => FindServiceNotification()?.Extras?.GetCharSequence(Notification.ExtraText)?.ToString();

	// SystemUI shows "<app> is running..." on its media card when the notification has no title and the session had none yet when it read it.
	[Fact]
	public async Task ServiceNotificationShowsTheTitleAndArtistOfTheMedia()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataTitle = "A notification title";
			element.MetadataArtist = "A notification artist";
			element.Source = MediaSource.FromResource(toneAsset);
		});

		await HostBoundAsync(mediaElement, async (handler, connection) =>
		{
			await WaitUntilAsync(() => GetServiceNotificationTitle() == "A notification title" && GetServiceNotificationText() == "A notification artist",
				() => $"The notification never showed the media's title and artist ({DescribeServiceNotification()}).");

			Assert.True(IsMediaStyle(FindServiceNotification()));
		});
	}

	[Fact]
	public async Task ServiceNotificationShowsTheArtworkOfTheMediaAsItsLargeIcon()
	{
		// Arrange
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataTitle = "A notification title";
#pragma warning disable CS0618 // The obsolete MetadataArtworkUrl still loads through the artwork pipeline; this test is about the notification
			element.MetadataArtworkUrl = "exoplayer/art.png";
#pragma warning restore CS0618
			element.Source = MediaSource.FromResource(toneAsset);
		});

		await HostBoundAsync(mediaElement, async (handler, connection) =>
		{
			// Act
			await WaitUntilAsync(() => GetServiceNotificationTitle() == "A notification title" && FindServiceNotification()?.GetLargeIcon() is not null,
				() => $"The notification never showed the media's artwork as its large icon ({DescribeServiceNotification()}).");

			// Assert
			Assert.True(IsMediaStyle(FindServiceNotification()));
		});
	}

	[Fact]
	public async Task MetadataChangePostsTheNotificationAgain()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataTitle = "A notification title";
			element.Source = MediaSource.FromResource(toneAsset);
		});

		await HostBoundAsync(mediaElement, async (handler, connection) =>
		{
			await WaitUntilAsync(() => GetServiceNotificationTitle() == "A notification title", "The notification never showed the media's title.");
			var postedBefore = GetActiveNotifications().Single(n => n.Id == serviceNotificationId).PostTime;

			handler.Manager!.OnMediaMetadataChanged(null);

			await WaitUntilAsync(() => GetActiveNotifications().Single(n => n.Id == serviceNotificationId).PostTime > postedBefore, "A metadata change did not post the notification again.");
			Assert.Equal("A notification title", GetServiceNotificationTitle());
		});
	}

	[Fact]
	public async Task UpdatingNotificationsBeforeTheServiceIsConnectedDoesNothing()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync();

		await WithHandlerAsync(mediaElement, async handler =>
		{
			// The source mapping started the service when the handler connected; the system connects the manager on a later turn of this thread.
			var connection = GetServiceConnection(handler.Manager!);
			Assert.NotNull(connection);
			Assert.False(connection.IsConnected);

			var exception = Record.Exception(() => handler.Manager!.UpdateNotifications());

			Assert.Null(exception);
			Assert.Null(FindServiceNotification());
			await WaitUntilAsync(() => connection.IsConnected, "The MediaManager never connected to MediaControlsService.");
		});
	}

	[Fact]
	public async Task LaterSourcesReuseTheServiceConnection()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));

		await HostBoundAsync(mediaElement, async (handler, connection) =>
		{
			var service = connection.Binder!.Service;
			await WaitUntilAsync(() => IsMediaStyle(FindServiceNotification()), "The service never posted a media notification.");
			var postedBefore = GetServiceNotificationPostTime();

			mediaElement.Source = MediaSource.FromResource(shortToneAsset);
			await WaitUntilAsync(() => mediaElement.Duration == shortToneDuration, "The second source was never loaded.");

			Assert.Same(connection, GetServiceConnection(handler.Manager!));
			Assert.Same(handler.Manager, connection.Activity);
			Assert.Same(service, connection.Binder.Service);
			Assert.True(FindMediaControlsService()!.Foreground);
			await WaitUntilAsync(() => GetServiceNotificationPostTime() > postedBefore, "Loading the second source did not post the notification again.");
		});
	}

	[Fact]
	public async Task DisposingTheHandlerStopsTheServiceAndRemovesItsNotification()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		MediaManager? manager = null;
		BoundServiceConnection? connection = null;

		await HostBoundAsync(mediaElement, async (handler, serviceConnection) =>
		{
			manager = handler.Manager;
			connection = serviceConnection;
			await WaitForForegroundNotificationAsync(serviceConnection);
		});
		// HostAsync disconnected the handler, which disposed the manager.

		await WaitForMediaControlsServiceToStopAsync();

		Assert.Null(FindMediaControlsService());
		Assert.Empty(GetActiveNotifications());
		Assert.Null(GetServiceConnection(manager!));
		Assert.Equal(IntPtr.Zero, connection!.Handle);
	}

	[Fact]
	public async Task TaskRemovedStopsThePlayerAndIsForwardedToTheConnection()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostBoundAsync(mediaElement, async (handler, connection) =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var player = GetPlayer(mediaElement);
			mediaElement.Play();
			await WaitUntilAsync(() => player.IsPlaying, "The player never started to play.");
			var subscriber = new TaskRemovedSubscriber();
			connection.MediaControlsServiceTaskRemoved += subscriber.Handle;

			// What the system does when the user swipes the app away from the recent apps.
			connection.Binder!.Service.OnTaskRemoved(null);

			Assert.Equal(1, subscriber.Count);
			Assert.Equal(PlayerConsts.StateIdle, player.PlaybackState);
			Assert.False(player.IsPlaying);
			GC.KeepAlive(subscriber);
		});
	}

	// The Play action of the legacy PlayerNotificationManager (a broadcast to that manager's receiver) controls the player while the manager is
	// attached to it, so sending it shows whether OnTaskRemoved detached the manager (SetPlayer(null)).
	[Fact]
	public async Task TaskRemovedDetachesTheLegacyNotificationFromThePlayer()
	{
		Skip.If(OperatingSystem.IsAndroidVersionAtLeast(33), "The legacy PlayerNotificationManager is only set up before Android 13.");
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostBoundAsync(mediaElement, async (handler, connection) =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var player = GetPlayer(mediaElement);
			var play = await GetLegacyPlayActionAsync();
			play.Send();
			await WaitUntilAsync(() => player.PlayWhenReady, "The Play action of the legacy notification never reached the player.");
			mediaElement.Pause();
			Assert.False(player.PlayWhenReady);

			connection.Binder!.Service.OnTaskRemoved(null);

			play.Send();
			Assert.False(await Wait(() => player.PlayWhenReady, timeout: 1500), "The Play action of the legacy notification still controls the player after the task was removed.");
		});
	}

	[Fact]
	public async Task TaskRemovedCancelsEveryNotificationOfTheApp()
	{
		EnsureNotificationPermission();
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));

		try
		{
			await HostBoundAsync(mediaElement, async (handler, connection) =>
			{
				await WaitForForegroundNotificationAsync(connection);
				await PostSentinelNotificationAsync();

				connection.Binder!.Service.OnTaskRemoved(null);

				await WaitUntilAsync(() => FindSentinelNotification() is null, "OnTaskRemoved did not cancel the notification of the app.");
			});
		}
		finally
		{
			// A regression must not leave the notification behind for the teardown checks of every later test.
			CancelSentinelNotification();
		}
	}

	[Fact]
	public async Task DestroyingTheServiceCancelsEveryNotificationOfTheApp()
	{
		EnsureNotificationPermission();
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));

		try
		{
			await HostBoundAsync(mediaElement, async (handler, connection) =>
			{
				await WaitForForegroundNotificationAsync(connection);
				await PostSentinelNotificationAsync();
			});
			// HostAsync disconnected the handler: the manager stopped the service, and the system destroys it.

			await WaitUntilAsync(() => FindMediaControlsService() is null, "MediaControlsService was never stopped.");
			await WaitUntilAsync(() => FindSentinelNotification() is null, "Destroying the service did not cancel the notification of the app.");
		}
		finally
		{
			CancelSentinelNotification();
		}
	}

	// The system calls OnDestroy (which leaves the foreground and detaches the legacy PlayerNotificationManager) only after it stopped the service,
	// when neither effect can be seen any more, so the test calls it on the running service, which the manager is still bound to: the binding
	// keeps the service alive through OnDestroy's StopSelf.
	[Fact]
	public async Task DestroyingTheServiceEndsItsForegroundAndDetachesTheLegacyNotification()
	{
		Skip.If(OperatingSystem.IsAndroidVersionAtLeast(33), "From Android 13 OnDestroy neither calls StopForeground nor has a legacy PlayerNotificationManager to detach.");
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostBoundAsync(mediaElement, async (handler, connection) =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var service = connection.Binder!.Service;
			var player = GetPlayer(mediaElement);
			await WaitForForegroundNotificationAsync(connection);
			var play = await GetLegacyPlayActionAsync();
			play.Send();
			await WaitUntilAsync(() => player.PlayWhenReady, "The Play action of the legacy notification never reached the player.");
			mediaElement.Pause();

			// StopSelf, which OnDestroy calls too, is a synchronous call to the ActivityManager; it does not end the foreground of a service that a
			// client is bound to. Only StopForeground can.
			service.StopSelf();
			Assert.True(FindMediaControlsService()?.Foreground, "StopSelf alone took the bound service out of the foreground.");

			service.OnDestroy();

			var runningService = FindMediaControlsService();
			Assert.NotNull(runningService);
			Assert.False(runningService.Foreground, "OnDestroy left the service in the foreground.");
			await WaitUntilAsync(() => FindServiceNotification() is null, "OnDestroy did not remove the service notification.");
			play.Send();
			Assert.False(await Wait(() => player.PlayWhenReady, timeout: 1500), "The Play action of the legacy notification still controls the player after OnDestroy.");
		});
	}

	[Fact]
	public void ServiceWhoseContextHasNoNotificationManagerFailsToStart()
	{
		var service = new MediaControlsService();
		var attachBaseContext = typeof(ContextWrapper).GetMethod("AttachBaseContext", BindingFlags.Instance | BindingFlags.NonPublic)!;
		attachBaseContext.Invoke(service, [new ContextWithoutNotificationManager(Microsoft.Maui.ApplicationModel.Platform.AppContext)]);

		var exception = Assert.Throws<InvalidOperationException>(service.OnCreate);

		Assert.Equal("NotificationManager cannot be null", exception.Message);
		Assert.Null(service.NotificationManager);
	}

	public enum MissingPiece
	{
		ForegroundServiceFlag,
		Session,
		Player,
	}

	// The notification is taken away first (a plain StopForeground), so that only a post by the update under test could bring it back; the same
	// update with everything in place afterwards shows that the wait for "nothing" is not vacuous. The source is loaded first and the legacy
	// manager is detached for the wait: before Android 13 it posts the notification on every playback event of the player.
	[Theory]
	[InlineData(MissingPiece.ForegroundServiceFlag)]
	[InlineData(MissingPiece.Session)]
	[InlineData(MissingPiece.Player)]
	public async Task UpdatingNotificationsDoesNothingWithoutTheForegroundServiceFlagTheSessionOrThePlayer(MissingPiece missing)
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostBoundAsync(mediaElement, async (handler, connection) =>
		{
			var manager = handler.Manager!;
			var service = connection.Binder!.Service;
			await WaitUntilLoadedAsync(mediaElement, recorder);
			await WaitForForegroundNotificationAsync(connection);
			DetachLegacyNotificationManager(service);
			service.StopForeground(StopForegroundFlags.Remove);
			await WaitUntilAsync(() => FindServiceNotification() is null, "The service never took its notification away.");

			// UpdateNotifications decides synchronously whether to post: the missing piece is put back right after the call, so the manager's position
			// updates and ExoPlayer's callbacks (which also run on this thread) never see the manager without its player or session.
			var restore = TakeAway(manager, missing);
			Exception? exception;
			try
			{
				exception = Record.Exception(manager.UpdateNotifications);
			}
			finally
			{
				restore();
			}

			Assert.Null(exception);
			Assert.False(await Wait(() => FindServiceNotification() is not null, timeout: 700), $"The notification was posted although the manager had no {missing}.");

			manager.UpdateNotifications();

			await WaitUntilAsync(() => FindServiceNotification() is not null, "The update with everything in place never posted the notification.");
		});
	}

	// The system only ever hands the manager the binder that MediaControlsService.OnBind created with the service itself, so only internal misuse
	// reaches the guard for a binder without a service: a BoundServiceBinder made without one and given to the connection's OnServiceConnected,
	// which keeps it and then fails at Binder.Service.TaskRemoved. The manager has everything else that UpdateNotifications needs, so without the
	// guard the call would go to the missing service and throw.
	[Fact]
	public async Task UpdatingNotificationsDoesNothingWhenTheConnectedBinderHasNoService()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));

		await HostBoundAsync(mediaElement, (handler, connection) =>
		{
			const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
			var manager = handler.Manager!;
			var systemBinder = connection.Binder!;
			Assert.True((bool)typeof(MediaManager).GetField("isAndroidForegroundServiceEnabled", instance)!.GetValue(manager)!);
			Assert.NotNull(GetMediaSession(manager));
			Assert.NotNull(typeof(MediaManager).GetProperty("Player", instance)!.GetValue(manager));
			try
			{
				var connecting = Record.Exception(() => ((IServiceConnection)connection).OnServiceConnected(null, new BoundServiceBinder(null!)));
				Assert.IsType<NullReferenceException>(connecting);
				Assert.NotNull(connection.Binder);
				Assert.Null(connection.Binder.Service);

				var exception = Record.Exception(manager.UpdateNotifications);

				Assert.Null(exception);
			}
			finally
			{
				// The teardown unbinds the connection: give it back the binder the system connected it with.
				typeof(BoundServiceConnection).GetProperty(nameof(BoundServiceConnection.Binder))!.SetValue(connection, systemBinder);
			}

			return Task.CompletedTask;
		});
	}

	// StartService and StopService are only called with the foreground service switched on (the source mapping and Dispose check first), but
	// they guard themselves too. Without the guard, StartService would create a connection and start the real service, and StopService would
	// unbind a connection that was never bound, which Android refuses (IllegalArgumentException).
	[Fact]
	public async Task StartingOrStoppingTheServiceDoesNothingWhileTheForegroundServiceIsDisabled()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			var manager = handler.Manager!;
			Assert.False(mediaElement.IsAndroidForegroundServiceEnabled);
			var startService = typeof(MediaManager).GetMethod("StartService", BindingFlags.Instance | BindingFlags.NonPublic)!;
			var stopService = typeof(MediaManager).GetMethod("StopService", BindingFlags.Instance | BindingFlags.NonPublic)!;
			using var neverBound = new BoundServiceConnection(manager);

			var exception = Record.Exception(() =>
			{
				startService.Invoke(manager, null);
				stopService.Invoke(manager, [neverBound]);
			});

			Assert.Null(exception);
			Assert.Null(GetServiceConnection(manager));
			Assert.Null(FindMediaControlsService());
		});
	}

	static int ManagersBoundToTheService => (int)typeof(MediaManager).GetField("managersBoundToTheService", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;

	// The failing context must be in place before the handler connects, because that maps the null Source and starts the service.
	// A failed bind must be unbound and not counted, or nothing would ever decrement the count again.
	[Fact]
	public async Task ServiceThatCannotBeBoundLeavesNoConnectionAndKeepsTheManagerCountUnchanged()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync();
		var baseline = ManagersBoundToTheService;
		var context = new ContextWithoutTheService(Microsoft.Maui.ApplicationModel.Platform.AppContext);
		MediaManager.ServiceContextOverride = context;

		try
		{
			await WithHandlerAsync(mediaElement, handler =>
			{
				Assert.Null(GetServiceConnection(handler.Manager!));
				Assert.Equal(baseline, ManagersBoundToTheService);
				Assert.NotNull(context.BoundConnection);
				Assert.Same(context.BoundConnection, context.UnboundConnection);
				Assert.Null(FindMediaControlsService());

				var exception = Record.Exception(() => mediaElement.Source = MediaSource.FromResource(toneAsset));

				Assert.Null(exception);
				Assert.Null(GetServiceConnection(handler.Manager!));
				Assert.Equal(baseline, ManagersBoundToTheService);
				Assert.Null(FindMediaControlsService());
			});
		}
		finally
		{
			MediaManager.ServiceContextOverride = null;
		}

		Assert.Equal(baseline, ManagersBoundToTheService);
	}

	[Fact]
	public async Task ServiceThatAndroidRefusesToStartIsReportedOnceAndTheMediaPlaysWithoutIt()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);
		var baseline = ManagersBoundToTheService;
		var startFailure = new Java.Lang.SecurityException("Not allowed to start the service.");
		var unboundContext = new ContextWithoutTheService(Microsoft.Maui.ApplicationModel.Platform.AppContext);
		var failingContext = new ContextThatCannotStartTheService(Microsoft.Maui.ApplicationModel.Platform.AppContext, startFailure);

		// The handler maps the null Source while it connects, and that must neither start the service nor report a failure.
		MediaManager.ServiceContextOverride = unboundContext;

		try
		{
			await WithHandlerAsync(mediaElement, async handler =>
			{
				Assert.Empty(recorder.FailureMessages);
				MediaManager.ServiceContextOverride = failingContext;

				var source = MediaSource.FromResource(toneAsset);
				Assert.Null(Record.Exception(() => mediaElement.Source = source));
				Assert.Same(source, mediaElement.Source);

				await WaitUntilAsync(() => recorder.FailureMessages.Count >= 1 && recorder.OpenedCount >= 1 && mediaElement.Duration > TimeSpan.Zero, "The refused start was never reported or the media never opened.");
				var failure = Assert.Single(recorder.FailureMessages);
				Assert.Contains(typeof(Java.Lang.SecurityException).FullName!, failure, StringComparison.Ordinal);
				Assert.Contains(startFailure.Message!, failure, StringComparison.Ordinal);
				AotSafeAssert.DoesNotContain(MediaElementState.Failed, recorder.States);
				Assert.NotEqual(MediaElementState.Failed, mediaElement.CurrentState);
				Assert.Equal(toneDuration, mediaElement.Duration);

				var player = GetPlayer(mediaElement);
				mediaElement.Play();
				await WaitUntilAsync(() => player.IsPlaying, "The player never started to play.");

				Assert.Null(GetServiceConnection(handler.Manager!));
				Assert.Equal(baseline, ManagersBoundToTheService);
				Assert.Equal(1, failingContext.StartCount);
				Assert.Equal(0, failingContext.BindCount);
				Assert.Null(FindMediaControlsService());

				var laterSource = MediaSource.FromResource(shortToneAsset);
				Assert.Null(Record.Exception(() => mediaElement.Source = laterSource));
				Assert.Same(laterSource, mediaElement.Source);

				await WaitUntilAsync(() => recorder.FailureMessages.Count >= 2 && recorder.OpenedCount >= 2 && mediaElement.Duration == shortToneDuration, "The later source never retried the service or never opened.");
				Assert.Equal(2, failingContext.StartCount);
				Assert.EndsWith(shortToneAsset, player.CurrentMediaItem!.MediaId, StringComparison.Ordinal);
				AotSafeAssert.DoesNotContain(MediaElementState.Failed, recorder.States);

				MediaManager.ServiceContextOverride = null;
				mediaElement.Source = MediaSource.FromResource(toneAsset);

				var connection = GetServiceConnection(handler.Manager!) ?? throw new InvalidOperationException("The MediaManager has no service connection.");
				await WaitUntilAsync(() => connection.IsConnected, "The MediaManager never connected to MediaControlsService.");
				await WaitUntilAsync(() => recorder.OpenedCount >= 3, "The third source never opened.");
				Assert.Equal(2, recorder.FailureMessages.Count);
			});
		}
		finally
		{
			MediaManager.ServiceContextOverride = null;
		}

		await WaitForMediaControlsServiceToStopAsync();
		await WaitUntilAsync(() => ManagersBoundToTheService == baseline, "The manager count never returned to its baseline.");
	}

	// The handler connects with no Source and tries to start the service: there is no media to report on, so the refusal stays silent.
	[Fact]
	public async Task ServiceThatAndroidRefusesWhileTheHandlerConnectsWithNoSourceIsNotReportedAndTheNextSourceReportsItOnce()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);
		var baseline = ManagersBoundToTheService;
		var startFailure = new Java.Lang.SecurityException("Not allowed to start the service.");
		var failingContext = new ContextThatCannotStartTheService(Microsoft.Maui.ApplicationModel.Platform.AppContext, startFailure);
		MediaManager.ServiceContextOverride = failingContext;

		try
		{
			await WithHandlerAsync(mediaElement, async handler =>
			{
				Assert.Equal(1, failingContext.StartCount);
				Assert.Empty(recorder.FailureMessages);
				AotSafeAssert.DoesNotContain(MediaElementState.Failed, recorder.States);
				Assert.NotEqual(MediaElementState.Failed, mediaElement.CurrentState);
				Assert.Null(GetServiceConnection(handler.Manager!));
				Assert.Equal(baseline, ManagersBoundToTheService);

				mediaElement.Source = MediaSource.FromResource(toneAsset);

				await WaitUntilAsync(() => recorder.FailureMessages.Count >= 1 && recorder.OpenedCount >= 1 && mediaElement.Duration > TimeSpan.Zero, "The refused start was never reported or the media never opened.");
				var failure = Assert.Single(recorder.FailureMessages);
				Assert.Contains(typeof(Java.Lang.SecurityException).FullName!, failure, StringComparison.Ordinal);
				Assert.Contains(startFailure.Message!, failure, StringComparison.Ordinal);
				AotSafeAssert.DoesNotContain(MediaElementState.Failed, recorder.States);
				Assert.Equal(2, failingContext.StartCount);
				Assert.Null(GetServiceConnection(handler.Manager!));

				MediaManager.ServiceContextOverride = null;
				mediaElement.Source = MediaSource.FromResource(shortToneAsset);

				var connection = GetServiceConnection(handler.Manager!) ?? throw new InvalidOperationException("The MediaManager has no service connection.");
				await WaitUntilAsync(() => connection.IsConnected, "The MediaManager never connected to MediaControlsService.");
				await WaitUntilAsync(() => recorder.OpenedCount >= 2, "The next source never opened.");
				Assert.Single(recorder.FailureMessages);
				AotSafeAssert.DoesNotContain(MediaElementState.Failed, recorder.States);
			});
		}
		finally
		{
			MediaManager.ServiceContextOverride = null;
		}

		await WaitForMediaControlsServiceToStopAsync();
		await WaitUntilAsync(() => ManagersBoundToTheService == baseline, "The manager count never returned to its baseline.");
	}

	// From XAML the start runs while MAUI connects the handler, where no app code can catch it.
	[Fact]
	public async Task ServiceThatAndroidRefusesWhileTheHandlerConnectsIsReportedOnceAndTheMediaPlays()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldAutoPlay = true;
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);
		var baseline = ManagersBoundToTheService;
		Java.Lang.Throwable startFailure = OperatingSystem.IsAndroidVersionAtLeast(31)
			? new ForegroundServiceStartNotAllowedException("The app is in the background.")
			: new Java.Lang.IllegalStateException("The app is in the background.");
		var failingContext = new ContextThatCannotStartTheService(Microsoft.Maui.ApplicationModel.Platform.AppContext, startFailure);
		MediaManager.ServiceContextOverride = failingContext;

		try
		{
			await WithHandlerAsync(mediaElement, async handler =>
			{
				await WaitUntilAsync(() => recorder.FailureMessages.Count >= 1 && recorder.OpenedCount >= 1 && mediaElement.Duration > TimeSpan.Zero, "The refused start was never reported or the media never opened.");
				var failure = Assert.Single(recorder.FailureMessages);
				Assert.Contains(startFailure.GetType().FullName!, failure, StringComparison.Ordinal);
				Assert.Contains(startFailure.Message!, failure, StringComparison.Ordinal);

				await WaitForStateAsync(mediaElement, MediaElementState.Playing);
				AotSafeAssert.DoesNotContain(MediaElementState.Failed, recorder.States);
				Assert.Null(GetServiceConnection(handler.Manager!));
				Assert.Equal(baseline, ManagersBoundToTheService);
				Assert.Equal(1, failingContext.StartCount);
				Assert.Equal(0, failingContext.BindCount);
			});
		}
		finally
		{
			MediaManager.ServiceContextOverride = null;
		}
	}

	// The manager unsubscribes from TaskRemoved when it is disposed, so the handler cannot normally run without a player; its null-conditional
	// keeps a late TaskRemoved from touching a player that does not exist.
	[Fact]
	public async Task TaskRemovedOfAManagerWithoutAPlayerDoesNothing()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();

		await InvokeOnMainThreadAsync(() =>
		{
			using var manager = new AndroidMediaManagerProbe(MauiContext, mediaElement, TestDispatcher.Current);
			var handleTaskRemoved = typeof(MediaManager).GetMethod("HandleMediaControlsServiceTaskRemoved", BindingFlags.Instance | BindingFlags.NonPublic)!;
			Assert.Null(manager.ExposedPlayer);

			var exception = Record.Exception(() => handleTaskRemoved.Invoke(manager, [null, EventArgs.Empty]));

			Assert.Null(exception);
		});
	}

	[Fact]
	public async Task ManagerStopsListeningForTaskRemovedWhenItIsDisposed()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync();
		MediaManager? manager = null;
		BoundServiceConnection? connection = null;
		await HostBoundAsync(mediaElement, (handler, serviceConnection) =>
		{
			manager = handler.Manager;
			connection = serviceConnection;
			return Task.CompletedTask;
		});
		await WaitForMediaControlsServiceToStopAsync();
		var raiseTaskRemoved = typeof(BoundServiceConnection).GetMethod("HandleTaskRemoved", BindingFlags.Instance | BindingFlags.NonPublic)!;

		// The manager's player was released: a manager that still listened would try to stop it and fail.
		var exception = Record.Exception(() => raiseTaskRemoved.Invoke(connection, [null, EventArgs.Empty]));

		Assert.Null(exception);
		GC.KeepAlive(manager);
	}

	// With the foreground service the system keeps the destroyed service's binder (BoundServiceBinder.Service is a strong reference). OnDestroy
	// takes the MediaStyle out of the notification builder, which would otherwise hold the MediaSession and, through its released player, the
	// PlayerView and its full-screen listener. HandlerAndPlayerDoNotLeak (MediaElementHandlerAndroidTests) is the same test without the service.
	[Fact]
	public async Task ElementWithTheForegroundServiceDoesNotLeak()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		WeakReference viewReference = null!, handlerReference = null!, platformViewReference = null!, managerReference = null!, connectionReference = null!, playerReference = null!;

		await InvokeOnMainThreadAsync(() =>
		{
			var mediaElement = new MediaElement { WidthRequest = 200, HeightRequest = 100 };
			var handler = CreateHandler<AndroidMediaElementProbeHandler>(mediaElement);
			var platformView = (MauiMediaElement)handler.PlatformView!;
			viewReference = new(mediaElement);
			handlerReference = new(handler);
			platformViewReference = new(platformView);
			managerReference = new(handler.Manager);
			connectionReference = new(GetServiceConnection(handler.Manager!));
			playerReference = new(GetPlayerView(platformView).Player);
		});
		// The system binds the manager to the service on a later turn of the UI thread: stopping it earlier would stop a service that is still starting.
		await WaitUntilAsync(() => ((BoundServiceConnection?)connectionReference.Target)?.IsConnected == true, "The MediaManager never connected to MediaControlsService.");
		await InvokeOnMainThreadAsync(() =>
		{
			((IElementHandler)handlerReference.Target!).DisconnectHandler();
			((MediaElement)viewReference.Target!).Handler = null;
		});
		await WaitForMediaControlsServiceToStopAsync();

		await AssertCollectedAsync(("MediaElement", viewReference), ("handler", handlerReference), ("MauiMediaElement", platformViewReference), ("MediaManager", managerReference),
			("BoundServiceConnection", connectionReference), ("ExoPlayer", playerReference));
	}

	// The service keeps running while another element is bound to it, so OnDestroy does not run when an element disconnects: the MediaManager of
	// the element tells the service to forget its session, which the notification would otherwise hold (its MediaStyle, and before Android 13
	// the PlayerNotificationManager's player). This happens when a page with a MediaElement is pushed over a page with another one and popped.
	[Fact]
	public async Task ElementDisconnectedWhileAnotherKeepsTheForegroundServiceRunningDoesNotLeak()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var remainingElement = await CreateMediaElementAsync();
		DisposeWhenTheTestEnds(remainingElement);
		var remainingConnection = await ConnectToTheServiceAsync(remainingElement);
		WeakReference viewReference = null!, handlerReference = null!, platformViewReference = null!, managerReference = null!, connectionReference = null!, playerReference = null!;

		await InvokeOnMainThreadAsync(() =>
		{
			var mediaElement = new MediaElement { WidthRequest = 200, HeightRequest = 100 };
			var handler = CreateHandler<AndroidMediaElementProbeHandler>(mediaElement);
			var platformView = (MauiMediaElement)handler.PlatformView!;
			viewReference = new(mediaElement);
			handlerReference = new(handler);
			platformViewReference = new(platformView);
			managerReference = new(handler.Manager);
			connectionReference = new(GetServiceConnection(handler.Manager!));
			playerReference = new(GetPlayerView(platformView).Player);
		});
		// The element that connects last posts the notification: it is built for this element's session.
		await WaitUntilAsync(() => ((BoundServiceConnection?)connectionReference.Target)?.IsConnected == true, "The second MediaManager never connected to MediaControlsService.");
		await InvokeOnMainThreadAsync(() =>
		{
			((IElementHandler)handlerReference.Target!).DisconnectHandler();
			((MediaElement)viewReference.Target!).Handler = null;
		});
		Assert.NotNull(FindMediaControlsService());
		Assert.True(remainingConnection.IsConnected);

		await AssertCollectedAsync(("MediaElement", viewReference), ("handler", handlerReference), ("MauiMediaElement", platformViewReference), ("MediaManager", managerReference),
			("BoundServiceConnection", connectionReference), ("ExoPlayer", playerReference));
	}

	// The service builds its next foreground notification from the same builder (for example when a client binds again), so the builder has to
	// keep the media style of the element that posted the notification.
	[Fact]
	public async Task ElementDisconnectingKeepsTheMediaStyleOfTheElementThatPostedTheNotification()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var disconnectingElement = await CreateMediaElementAsync();
		DisposeWhenTheTestEnds(disconnectingElement);
		await ConnectToTheServiceAsync(disconnectingElement);
		var remainingElement = await CreateMediaElementAsync();
		DisposeWhenTheTestEnds(remainingElement);
		var remainingConnection = await ConnectToTheServiceAsync(remainingElement);

		await DisconnectAsync(disconnectingElement);

		await InvokeOnMainThreadAsync(() =>
		{
			var builder = (NotificationCompat.Builder)notificationBuilderField.GetValue(remainingConnection.Binder!.Service)!;
			Assert.True(IsMediaStyle(builder.Build()), "The notification of the element that is still bound lost its media style.");
		});
	}

	// OnRebind builds the next foreground notification from the same builder, so it must not show the media of an element that went away.
	[Fact]
	public async Task ElementDisconnectingClearsTheTitleArtistAndArtworkItPosted()
	{
		// Arrange
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var remainingElement = await CreateMediaElementAsync();
		DisposeWhenTheTestEnds(remainingElement);
		var remainingConnection = await ConnectToTheServiceAsync(remainingElement);
		var disconnectingElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataTitle = "A notification title";
			element.MetadataArtist = "A notification artist";
#pragma warning disable CS0618 // The obsolete MetadataArtworkUrl still loads through the artwork pipeline; this test is about the notification
			element.MetadataArtworkUrl = "exoplayer/art.png";
#pragma warning restore CS0618
			element.Source = MediaSource.FromResource(toneAsset);
		});
		DisposeWhenTheTestEnds(disconnectingElement);
		await ConnectToTheServiceAsync(disconnectingElement);
		await WaitUntilAsync(() => GetServiceNotificationTitle() == "A notification title" && FindServiceNotification()?.GetLargeIcon() is not null,
			"The notification never showed the media's title and artwork.");

		// Act
		await DisconnectAsync(disconnectingElement);

		// Assert
		await InvokeOnMainThreadAsync(() =>
		{
			var notification = ((NotificationCompat.Builder)notificationBuilderField.GetValue(remainingConnection.Binder!.Service)!).Build();
			Assert.NotNull(notification);
			Assert.Null(notification.Extras?.GetCharSequence(Notification.ExtraTitle));
			Assert.Null(notification.Extras?.GetCharSequence(Notification.ExtraText));
			Assert.Null(notification.GetLargeIcon());
		});
	}

	// Before Android 13 the notification is the legacy PlayerNotificationManager's, which controls the player of the element that updated the
	// notifications last: ForgetSession of another element must not detach it from that player.
	[Fact]
	public async Task ElementDisconnectingLeavesTheLegacyNotificationOnThePlayerOfTheElementThatPostedIt()
	{
		Skip.If(OperatingSystem.IsAndroidVersionAtLeast(33), "The legacy PlayerNotificationManager is only set up before Android 13.");
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var disconnectingElement = await CreateMediaElementAsync();
		DisposeWhenTheTestEnds(disconnectingElement);
		await ConnectToTheServiceAsync(disconnectingElement);
		var remainingElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		DisposeWhenTheTestEnds(remainingElement);
		using var recorder = new MediaElementRecorder(remainingElement);
		await ConnectToTheServiceAsync(remainingElement);
		await WaitUntilLoadedAsync(remainingElement, recorder);

		await DisconnectAsync(disconnectingElement);

		// ExoPlayer may only be used on the main thread.
		await InvokeOnMainThreadAsync(async () =>
		{
			var remainingPlayer = GetPlayer(remainingElement);
			var play = await GetLegacyPlayActionAsync();
			play.Send();
			await WaitUntilAsync(() => remainingPlayer.PlayWhenReady, "The Play action of the legacy notification no longer reaches the player of the element that is still bound.");
		});
	}

	async Task<BoundServiceConnection> ConnectToTheServiceAsync(MediaElement mediaElement)
	{
		var connection = await InvokeOnMainThreadAsync(() =>
		{
			var handler = CreateHandler<AndroidMediaElementProbeHandler>(mediaElement);
			return GetServiceConnection(handler.Manager!) ?? throw new InvalidOperationException("The MediaManager has no service connection.");
		});
		await WaitUntilAsync(() => connection.IsConnected, "The MediaManager never connected to MediaControlsService.");

		return connection;
	}

	[Fact]
	public async Task RebindingTheServiceStartsItInTheForegroundAgain()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));

		await HostBoundAsync(mediaElement, async (handler, connection) =>
		{
			var service = connection.Binder!.Service;
			await WaitForForegroundNotificationAsync(connection);
			// Before Android 13 the PlayerNotificationManager posts again as the player loads, and Android 11 delays each post by 200 ms:
			// a post that is still on its way would show the notification again after the service left the foreground.
			await Task.Delay(notificationRatePause);
			service.StopForeground(StopForegroundFlags.Remove);
			await WaitUntilAsync(() => FindMediaControlsService()?.Foreground == false && FindServiceNotification() is null, "The service never left the foreground.");

			// The system calls it when a client binds again (and the service's onUnbind returned true).
			service.OnRebind(null);

			await WaitForForegroundNotificationAsync(connection);
		});
	}

	[Fact]
	public async Task LegacyNotificationManagerIsCreatedOnceAndReused()
	{
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));

		await HostBoundAsync(mediaElement, async (handler, connection) =>
		{
			var service = connection.Binder!.Service;
			var session = GetMediaSession(handler.Manager!)!;
			var player = GetPlayer(mediaElement);

			service.SetLegacyNotifications(session, player);
			var first = playerNotificationManagerField.GetValue(service);
			service.SetLegacyNotifications(session, player);

			Assert.NotNull(first);
			Assert.Same(first, playerNotificationManagerField.GetValue(service));
			await WaitUntilAsync(() => FindServiceNotification()?.Actions?.Count > 0, "The PlayerNotificationManager never posted its transport actions.");
		});
	}

	[Fact]
	public async Task ServiceKeepsItsObjectsUntilItIsDisposedAndDisposingAfterTheSystemDestroyedItIsSafe()
	{
		EnsureNotificationPermission();
		SetupProbeBuilder(isAndroidForegroundServiceEnabled: true);
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		MediaControlsService? service = null;
		try
		{
			await HostBoundAsync(mediaElement, async (handler, connection) =>
			{
				service = connection.Binder!.Service;
				// The legacy notification manager exists on every Android version after this.
				service.SetLegacyNotifications(GetMediaSession(handler.Manager!)!, GetPlayer(mediaElement));
				await WaitForForegroundNotificationAsync(connection);
				Assert.NotNull(service.NotificationManager);
				Assert.NotNull(playerNotificationManagerField.GetValue(service));
				// OnDestroy cancels every notification of the app: once this one is gone, the system has called OnDestroy.
				await PostSentinelNotificationAsync();
			});
			// HostAsync disconnected the handler: the manager stopped the service. The ActivityManager stops listing the service before the
			// app's UI thread runs OnDestroy, so the service's absence alone does not show that OnDestroy ran.
			await WaitUntilAsync(() => FindMediaControlsService() is null && FindSentinelNotification() is null, "The system never destroyed MediaControlsService.");
		}
		finally
		{
			CancelSentinelNotification();
		}

		// OnDestroy runs on the UI thread and was running when the notification disappeared, so a Dispose posted to the UI thread runs after it
		// returned. Disposing earlier crashes the app: OnDestroy's StopSelf then throws ObjectDisposedException.
		Assert.NotNull(service);
		// Dispose drops the NotificationManager that the Android 11 straggler cancel needs.
		await WaitForStragglerCancelAsync(service);
		await WaitUntilAsync(() => GetActiveNotifications().Length == 0, "The straggler cancel left a notification behind.");

		await InvokeOnMainThreadAsync(service.Dispose);

		Assert.Null(service.NotificationManager);
		Assert.Null(playerNotificationManagerField.GetValue(service));
		Assert.Equal(IntPtr.Zero, service.Handle);
		var again = Record.Exception(service.Dispose);
		Assert.Null(again);

		MediaSession session = null!;
		IExoPlayer player = null!;
		var exception = Assert.Throws<ArgumentNullException>(() => service.UpdateNotifications(session, player));
		Assert.Equal("NotificationManager", exception.ParamName);
	}

	[Fact]
	public void OnBindCreatesABinderThatExposesTheService()
	{
		var service = new MediaControlsService();
		Assert.Null(service.Binder);

		var binder = service.OnBind(null);

		var boundServiceBinder = Assert.IsType<BoundServiceBinder>(binder);
		Assert.Same(service, boundServiceBinder.Service);
		Assert.Same(boundServiceBinder, service.Binder);
	}

	[Fact]
	public void StartCommandIsNotSticky()
	{
		var service = new MediaControlsService();

		var result = service.OnStartCommand(null, 0, 1);

		Assert.Equal(Android.App.StartCommandResult.NotSticky, result);
	}

	[Fact]
	public void TaskRemovedOfAServiceWithoutNotificationsOnlyRaisesTheEvent()
	{
		var service = new MediaControlsService();
		var subscriber = new TaskRemovedSubscriber();
		service.TaskRemoved += subscriber.Handle;

		var exception = Record.Exception(() => service.OnTaskRemoved(null));

		Assert.Null(exception);
		Assert.Equal(1, subscriber.Count);
		Assert.Same(service, subscriber.Sender);
		GC.KeepAlive(subscriber);
	}

	[Fact]
	public void UpdatingNotificationsOfAServiceThatNeverStartedThrows()
	{
		var service = new MediaControlsService();
		MediaSession session = null!;
		IExoPlayer player = null!;

		var exception = Assert.Throws<ArgumentNullException>(() => service.UpdateNotifications(session, player));

		Assert.Equal("notificationBuilder", exception.ParamName);
	}

	[Fact]
	public void SettingUpLegacyNotificationsWithoutASessionThrows()
	{
		var service = new MediaControlsService();
		MediaSession session = null!;
		IExoPlayer player = null!;

		var exception = Assert.Throws<ArgumentNullException>(() => service.SetLegacyNotifications(session, player));

		Assert.Equal("session", exception.ParamName);
		Assert.Null(playerNotificationManagerField.GetValue(service));
	}

	// Before Android 13 OnDestroy and Dispose call StopForeground, which throws a NullPointerException on a service object that the system never
	// attached: it has no ActivityManager. The real service covers that branch (DisposingTheHandlerStopsTheServiceAndRemovesItsNotification and
	// ServiceKeepsItsObjectsUntilItIsDisposedAndDisposingAfterTheSystemDestroyedItIsSafe).
	[Fact]
	public void DestroyingAServiceThatNeverStartedDoesNothingOnAndroid13AndLater()
	{
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(33), "Before Android 13 OnDestroy calls StopForeground, which needs the ActivityManager that only the system gives a service.");
		var service = new MediaControlsService();

		var exception = Record.Exception(() => service.OnDestroy());

		Assert.Null(exception);
		Assert.Null(service.NotificationManager);
	}

	[Fact]
	public void DisposingAServiceThatNeverStartedWorksOnAndroid13AndLater()
	{
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(33), "Before Android 13 Dispose calls StopForeground, which needs the ActivityManager that only the system gives a service.");
		var service = new MediaControlsService();

		var exception = Record.Exception(service.Dispose);

		Assert.Null(exception);
		Assert.Equal(IntPtr.Zero, service.Handle);
	}

	[Fact]
	public void DisposeWithoutDisposingOnlyMarksTheServiceDisposed()
	{
		var service = new MediaControlsService();
		var disposeCore = typeof(MediaControlsService).GetMethod("Dispose", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, [typeof(bool)])!;

		// The finalizer path: no cleanup that talks to the system, and later calls are ignored (the "isDisposed" guard).
		disposeCore.Invoke(service, [false]);
		Assert.NotEqual(IntPtr.Zero, service.Handle);

		var exception = Record.Exception(service.Dispose);

		Assert.Null(exception);
		Assert.Equal(IntPtr.Zero, service.Handle);
	}

	const int sentinelNotificationId = 777;
	const string sentinelChannelId = "sentinel";

	// Android 13 and later need the POST_NOTIFICATIONS runtime permission for a notification that is not the foreground service's. The headless
	// runner (XHarness instrumentation) grants it through UiAutomation; the visual runner has no instrumentation and skips when it is missing.
	static void EnsureNotificationPermission()
	{
		var context = Microsoft.Maui.ApplicationModel.Platform.AppContext;
		if (OperatingSystem.IsAndroidVersionAtLeast(33) && !NotificationManagerCompat.From(context)!.AreNotificationsEnabled())
		{
			MauiTestInstrumentation.Current?.UiAutomation?.GrantRuntimePermission(context.PackageName!, "android.permission.POST_NOTIFICATIONS");
		}

		Skip.IfNot(NotificationManagerCompat.From(context)!.AreNotificationsEnabled(),
			"Needs the POST_NOTIFICATIONS permission, which only the headless runner can grant without a person (Android 13 and later).");
	}

	// The foreground service's own notification cannot be cancelled by the app while the service runs, so a notification of the test shows
	// whether CancelAll was called.
	static async Task PostSentinelNotificationAsync()
	{
		var context = Microsoft.Maui.ApplicationModel.Platform.AppContext;
		var manager = (NotificationManager)context.GetSystemService(Context.NotificationService)!;
		manager.CreateNotificationChannel(new NotificationChannel(sentinelChannelId, sentinelChannelId, NotificationImportance.Low));
		var notification = new NotificationCompat.Builder(context, sentinelChannelId)
			.SetSmallIcon(Android.Resource.Drawable.IcDialogInfo)!
			.SetContentTitle("Device test sentinel")!
			.Build()!;
		NotificationManagerCompat.From(context)!.Notify(sentinelNotificationId, notification);
		await WaitUntilAsync(() => FindSentinelNotification() is not null, "The notification of the test was never posted.");
	}

	static long GetServiceNotificationPostTime() => GetActiveNotifications().FirstOrDefault(notification => notification.Id == serviceNotificationId)?.PostTime ?? 0;

	// Before Android 13 the service's legacy PlayerNotificationManager posts the notification itself whenever the player reports an event. Detaching
	// it from the player (what OnTaskRemoved and OnDestroy do) ends that and drops its pending post; the service's next UpdateNotifications attaches
	// it again. From Android 13 there is none.
	static void DetachLegacyNotificationManager(MediaControlsService service) =>
		((AndroidX.Media3.UI.PlayerNotificationManager?)playerNotificationManagerField.GetValue(service))?.SetPlayer(null);

	// A message posted with the straggler's delay after the straggler runs after it on the same looper.
	static async Task WaitForStragglerCancelAsync(MediaControlsService service)
	{
		var handler = (Android.OS.Handler)cancelStragglerHandlerField.GetValue(service)!;
		var reached = new TaskCompletionSource();
		await InvokeOnMainThreadAsync(() => handler.PostDelayed(() => reached.TrySetResult(), MediaControlsService.StragglerCancelDelayMilliseconds));
		await reached.Task.WaitAsync(TimeSpan.FromSeconds(10));
	}

	static StatusBarNotification? FindSentinelNotification() => GetActiveNotifications().FirstOrDefault(notification => notification.Id == sentinelNotificationId);

	static void CancelSentinelNotification() =>
		NotificationManagerCompat.From(Microsoft.Maui.ApplicationModel.Platform.AppContext)!.Cancel(sentinelNotificationId);

	// The legacy PlayerNotificationManager shows the Play action while the player is paused. Sending its PendingIntent is what a tap on the
	// action does.
	static async Task<PendingIntent> GetLegacyPlayActionAsync()
	{
		var context = Microsoft.Maui.ApplicationModel.Platform.AppContext;
		var playTitle = context.GetString(context.Resources!.GetIdentifier("exo_controls_play_description", "string", context.PackageName));
		Notification.Action? play = null;
		await WaitUntilAsync(() => (play = FindServiceNotification()?.Actions?.FirstOrDefault(action => action.Title?.ToString() == playTitle)) is not null,
			"The legacy notification never showed its Play action.");
		return play!.ActionIntent ?? throw new InvalidOperationException("The Play action has no intent.");
	}

	static Action TakeAway(MediaManager manager, MissingPiece missing)
	{
		const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
		switch (missing)
		{
			case MissingPiece.ForegroundServiceFlag:
				var flag = typeof(MediaManager).GetField("isAndroidForegroundServiceEnabled", instance)!;
				flag.SetValue(manager, false);
				return () => flag.SetValue(manager, true);
			case MissingPiece.Session:
				var sessionField = typeof(MediaManager).GetField("session", instance)!;
				var session = sessionField.GetValue(manager);
				sessionField.SetValue(manager, null);
				return () => sessionField.SetValue(manager, session);
			case MissingPiece.Player:
				var playerProperty = typeof(MediaManager).GetProperty("Player", instance)!;
				var player = playerProperty.GetValue(manager);
				playerProperty.SetValue(manager, null);
				return () => playerProperty.SetValue(manager, player);
			default:
				throw new ArgumentOutOfRangeException(nameof(missing), missing, null);
		}
	}

	sealed class ContextWithoutTheService(Context baseContext) : ContextWrapper(baseContext)
	{
		public IServiceConnection? BoundConnection { get; private set; }

		public IServiceConnection? UnboundConnection { get; private set; }

		public override ComponentName? StartForegroundService(Intent? service) => base.StartForegroundService(CreateMissingServiceIntent());

		public override bool BindService(Intent? service, IServiceConnection? conn, Bind flags)
		{
			BoundConnection = conn;
			return base.BindService(CreateMissingServiceIntent(), conn, flags);
		}

		public override void UnbindService(IServiceConnection? conn)
		{
			UnboundConnection = conn;
			base.UnbindService(conn);
		}

		Intent CreateMissingServiceIntent() => new Intent().SetClassName(PackageName!, "communityToolkit.maui.media.services.missing");
	}

	sealed class ContextThatCannotStartTheService(Context baseContext, Java.Lang.Throwable startFailure) : ContextWrapper(baseContext)
	{
		public int BindCount { get; private set; }

		public int StartCount { get; private set; }

		public override ComponentName? StartForegroundService(Intent? service)
		{
			StartCount++;
			throw startFailure;
		}

		public override bool BindService(Intent? service, IServiceConnection? conn, Bind flags)
		{
			BindCount++;
			return false;
		}
	}

	// Android calls OnServiceConnected on the main thread, so the held call is made there too.
	sealed class ContextThatHoldsBackTheConnection(Context baseContext) : ContextWrapper(baseContext)
	{
		readonly List<HeldConnection> heldConnections = [];

		public override bool BindService(Intent? service, IServiceConnection? conn, Bind flags)
		{
			var heldConnection = new HeldConnection(conn ?? throw new ArgumentNullException(nameof(conn)));
			heldConnections.Add(heldConnection);
			return base.BindService(service, heldConnection, flags);
		}

		public override void UnbindService(IServiceConnection? conn)
		{
			var heldConnection = heldConnections.FirstOrDefault(held => ReferenceEquals(held.Inner, conn));
			if (heldConnection is null)
			{
				base.UnbindService(conn);
				return;
			}

			heldConnections.Remove(heldConnection);
			heldConnection.Discard();
			base.UnbindService(heldConnection);
		}

		public void ReleaseHeldConnections()
		{
			foreach (var heldConnection in heldConnections.ToArray())
			{
				heldConnection.Release();
			}
		}

		sealed class HeldConnection(IServiceConnection inner) : Java.Lang.Object, IServiceConnection
		{
			bool isReleased;
			bool isDiscarded;
			bool hasHeldCall;
			ComponentName? heldName;
			IBinder? heldBinder;

			public IServiceConnection Inner { get; } = inner;

			public void OnServiceConnected(ComponentName? name, IBinder? service)
			{
				if (isDiscarded)
				{
					return;
				}

				if (isReleased)
				{
					Inner.OnServiceConnected(name, service);
					return;
				}

				hasHeldCall = true;
				heldName = name;
				heldBinder = service;
			}

			public void OnServiceDisconnected(ComponentName? name)
			{
				if (!isDiscarded)
				{
					Inner.OnServiceDisconnected(name);
				}
			}

			public void Release()
			{
				isReleased = true;
				if (hasHeldCall && !isDiscarded)
				{
					hasHeldCall = false;
					Inner.OnServiceConnected(heldName, heldBinder);
				}
			}

			public void Discard()
			{
				isDiscarded = true;
				hasHeldCall = false;
			}
		}
	}

	sealed class ContextWithoutNotificationManager(Context baseContext) : ContextWrapper(baseContext)
	{
		public override Java.Lang.Object? GetSystemService(string? name) => new Java.Lang.String("not a NotificationManager");
	}

	// The service keeps subscribers weakly (WeakEventManager): a lambda would be collected, so the subscriber is an object that the
	// test keeps alive.
	sealed class TaskRemovedSubscriber
	{
		public int Count { get; private set; }

		public object? Sender { get; private set; }

		public void Handle(object? sender, EventArgs e)
		{
			Sender = sender;
			Count++;
		}
	}
}