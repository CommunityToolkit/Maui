using System.Runtime.CompilerServices;
using Android.App;
using Android.Content.PM;
using Android.Util;
using Android.Views;
using AndroidX.AppCompat.App;
using AndroidX.Core.App;
using AndroidX.Lifecycle;
using AndroidX.Media3.Common;
using AndroidX.Media3.ExoPlayer;
using AndroidX.Media3.UI;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.DeviceTests.Runners.HeadlessRunner;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.Logging.Abstractions;
using AView = Android.Views.View;
using MauiPlatform = Microsoft.Maui.ApplicationModel.Platform;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.MediaElementAndroid)]
[Collection(TestCollections.DisableParallelization)]
public class MauiMediaElementPictureInPictureAndroidTests : MediaElementAndroidTestBase
{
	const int videoWidth = 1280;
	const int videoHeight = 720;

	// The runner's activity doesn't declare SupportsPictureInPicture: the button stays hidden, and nothing throws
	[Fact]
	public async Task PictureInPictureButtonStaysHiddenInAnActivityThatDoesNotDeclarePictureInPicture()
	{
		await InvokeOnMainThreadAsync(async () =>
		{
			var runnerActivity = GetRunnerActivity();
			using var platformView = CreateMauiMediaElementWithAPlayer(runnerActivity, out var playerView);
			var mediaElement = CreateMediaElementWithVideo();
			var failure = await Record.ExceptionAsync(async () =>
			{
				platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
				await ShowInActivityAsync(runnerActivity, platformView);
			});

			try
			{
				Assert.Null(failure);
				Assert.Equal(ViewStates.Gone, GetPictureInPictureButton(playerView).Visibility);
			}
			finally
			{
				((ViewGroup?)platformView.Parent)?.RemoveView(platformView);
				platformView.DisconnectMediaElement();
			}
		});
	}

	[Fact]
	public async Task PictureInPictureButtonSitsBeforeTheFullScreenButton()
	{
		await InvokeOnMainThreadAsync(() =>
		{
			using var platformView = CreateMauiMediaElementWithAPlayer(GetRunnerActivity(), out var playerView);
			var pictureInPictureButton = GetPictureInPictureButton(playerView);
			var basicControls = pictureInPictureButton.Parent as ViewGroup ?? throw new InvalidOperationException("The button has no parent.");

			Assert.Equal(GetId(playerView, "exo_basic_controls"), basicControls.Id);
			Assert.Equal(basicControls.IndexOfChild(GetFullscreenButton(playerView)) - 1, basicControls.IndexOfChild(pictureInPictureButton));
			Assert.False(string.IsNullOrEmpty(pictureInPictureButton.ContentDescription));
		});
	}

	[Theory]
	[InlineData(true, videoWidth, videoHeight, true)]
	[InlineData(false, videoWidth, videoHeight, false)]
	[InlineData(true, 0, 0, false)]
	public async Task PictureInPictureButtonShowsOnlyWhenAllowedForAVideoInADeclaringActivity(bool shouldAllowPictureInPicture, int mediaWidth, int mediaHeight, bool isButtonVisible)
	{
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = new MediaElement { ShouldAllowPictureInPicture = shouldAllowPictureInPicture };
			((IMediaElement)mediaElement).MediaWidth = mediaWidth;
			((IMediaElement)mediaElement).MediaHeight = mediaHeight;

			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);

			Assert.Equal(isButtonVisible ? ViewStates.Visible : ViewStates.Gone, GetPictureInPictureButton(playerView).Visibility);

			// The setting follows at once in both directions
			mediaElement.ShouldAllowPictureInPicture = !shouldAllowPictureInPicture;
			var isVisibleAfterToggle = !shouldAllowPictureInPicture && mediaWidth > 0;
			Assert.Equal(isVisibleAfterToggle ? ViewStates.Visible : ViewStates.Gone, GetPictureInPictureButton(playerView).Visibility);

			await Task.CompletedTask;
		});
	}

	// The real path: the button moves the player over the window, hides the controls and enters picture-in-picture; Android's listener then
	// reports it. MoveTaskToBack leaves picture-in-picture: the video goes back on the page and Default is reported once.
	[Fact]
	public async Task PictureInPictureButtonEntersPictureInPictureWithThePlayerOverTheWindowAndTheControlsHidden()
	{
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			List<FullScreenStateChangedEventArgs> changes = [];
			bool? wasStartedAtTheEnd = null;
			platformView.FullScreenStateChanged += (_, e) =>
			{
				changes.Add(e);
				if (e.NewState is MediaElementScreenState.Default)
				{
					wasStartedAtTheEnd = hostActivity.Lifecycle.CurrentState.IsAtLeast(Lifecycle.State.Started ?? throw new InvalidOperationException("Lifecycle.State.Started cannot be null"));
				}
			};
			var relativeLayout = GetLayout(platformView);
			var player = GetPlayerOf(playerView);
			mediaElement.ShouldShowPlaybackControls = true;
			playerView.UseController = true;

			GetPictureInPictureButton(playerView).PerformClick();

			await WaitUntilAsync(() => hostActivity.IsInPictureInPictureMode && changes.Count > 0, "Picture-in-picture never started.", videoWaitTimeout);
			var started = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.Default, started.PreviousState);
			Assert.Equal(MediaElementScreenState.PictureInPicture, started.NewState);
			Assert.Equal(GetDecorView(hostActivity).Handle, ParentHandle(relativeLayout));
			Assert.False(playerView.UseController);
			player.PlayWhenReady = true;

			hostActivity.MoveTaskToBack(true);
			await WaitUntilAsync(() => changes.Count > 1, "Closing picture-in-picture was never reported.", videoWaitTimeout);

			Assert.Equal(MediaElementScreenState.Default, changes[^1].NewState);
			Assert.Equal(2, changes.Count);
			Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));
			Assert.True(playerView.UseController);

			// An end that Android reports after it stopped the activity is a close, as with the window's close button, and the video pauses; one
			// while the activity is still started is an expand, and the video keeps playing. Whether MoveTaskToBack stops the activity first
			// differs between Android versions, so the test checks the outcome against the state Android reported the end in:
			// ClosingPictureInPicturePausesAndPutsThePlayerBackOnThePage covers the close on every version.
			var wasStarted = wasStartedAtTheEnd ?? throw new InvalidOperationException("The end of picture-in-picture was never reported.");
			Assert.Equal(wasStarted, player.PlayWhenReady);
		});
	}

	// Android's listener reports the end of picture-in-picture: while the activity is still started, the user expanded it, so the video goes
	// back where it was and keeps playing (closing it stops the activity first, see the test above)
	[Fact]
	public async Task EndOfPictureInPictureWhileTheActivityIsStartedExpandsIt()
	{
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			mediaElement.ShouldShowPlaybackControls = true;
			playerView.UseController = true;
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			var coordinator = GetCoordinator(platformView);
			var relativeLayout = GetLayout(platformView);
			var player = GetPlayerOf(playerView);
			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);

			GetPictureInPictureButton(playerView).PerformClick();
			await WaitUntilAsync(() => hostActivity.IsInPictureInPictureMode && changes.Count > 0, "Picture-in-picture never started.", videoWaitTimeout);
			player.PlayWhenReady = true;

			coordinator.Accept(new PictureInPictureModeChangedInfo(false));

			Assert.Equal(2, changes.Count);
			Assert.Equal(MediaElementScreenState.PictureInPicture, changes[1].PreviousState);
			Assert.Equal(MediaElementScreenState.Default, changes[1].NewState);
			Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));
			Assert.True(playerView.UseController);
			Assert.True(player.PlayWhenReady);
		});
	}

	// Before Android 12 the app enters picture-in-picture itself when the user leaves it (the user-leave hint): only while the video plays full screen
	[Fact]
	public async Task LeavingTheAppDuringFullScreenPlaybackEntersPictureInPictureBeforeAndroid12()
	{
		SkipWithoutPictureInPicture();
		Skip.If(OperatingSystem.IsAndroidVersionAtLeast(31), "Android 12 and later enter picture-in-picture on their own (auto-enter).");

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			var coordinator = GetCoordinator(platformView);
			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);
			GetFullscreenButton(playerView).PerformClick();

			SetCurrentState(mediaElement, MediaElementState.Paused);
			coordinator.Run();
			Assert.False(IsPictureInPictureStarting(platformView));

			SetCurrentState(mediaElement, MediaElementState.Playing);
			coordinator.Run();

			await WaitUntilAsync(() => hostActivity.IsInPictureInPictureMode && changes.Count > 1, "Leaving the app never started picture-in-picture.", videoWaitTimeout);
			Assert.Equal(2, changes.Count);
			Assert.Equal(MediaElementScreenState.FullScreen, changes[1].PreviousState);
			Assert.Equal(MediaElementScreenState.PictureInPicture, changes[1].NewState);
			Assert.False(playerView.UseController);
		});
	}

	// Android sizes the picture-in-picture window from the aspect ratio it was given: a next video of another shape gives it a new one
	[Fact]
	public async Task NextVideoOfAnotherShapeDuringPictureInPictureUpdatesTheAspectRatio()
	{
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			var coordinator = GetCoordinator(platformView);
			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);

			GetPictureInPictureButton(playerView).PerformClick();
			await WaitUntilAsync(() => hostActivity.IsInPictureInPictureMode && changes.Count > 0, "Picture-in-picture never started.", videoWaitTimeout);
			Assert.Equal(1.778, GetAppliedAspectRatio(coordinator).DoubleValue(), 3);

			((IMediaElement)mediaElement).MediaWidth = videoHeight;
			((IMediaElement)mediaElement).MediaHeight = videoWidth;

			Assert.Equal(0.563, GetAppliedAspectRatio(coordinator).DoubleValue(), 3);
			Assert.Single(changes);
		});
	}

	// The app can change ShouldShowPlaybackControls during picture-in-picture, for example from its FullScreenStateChanged handler: its value
	// wins over the one saved when picture-in-picture started
	[Fact]
	public async Task ShouldShowPlaybackControlsSetDuringPictureInPictureAppliesWhenItEnds()
	{
		await InvokeOnMainThreadAsync(async () =>
		{
			var runnerActivity = GetRunnerActivity();
			using var platformView = CreateMauiMediaElementWithAPlayer(runnerActivity, out var playerView);
			await ShowInActivityAsync(runnerActivity, platformView);
			var mediaElement = CreateMediaElementWithVideo();
			mediaElement.ShouldShowPlaybackControls = true;
			playerView.UseController = true;
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			try
			{
				platformView.OnPictureInPictureStarted();
				mediaElement.ShouldShowPlaybackControls = false;

				platformView.OnPictureInPictureEnded(wasClosed: false);

				Assert.False(playerView.UseController);
			}
			finally
			{
				platformView.DisconnectMediaElement();
				((ViewGroup?)platformView.Parent)?.RemoveView(platformView);
			}
		});
	}

	// The activity's coordinator lives as long as the activity and holds the element while it's in picture-in-picture: it lets go of it once
	// the view leaves it, as when the page is popped
	[Fact]
	public async Task ViewAndMediaElementAreCollectedAfterPictureInPicture()
	{
		SkipWithoutPictureInPicture();
		WeakReference? hostActivityReference = null;
		WeakReference? platformViewReference = null;
		WeakReference? mediaElementReference = null;

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			GetPictureInPictureButton(playerView).PerformClick();
			await WaitUntilAsync(() => hostActivity.IsInPictureInPictureMode, "Picture-in-picture never started.", videoWaitTimeout);

			platformView.DisconnectMediaElement();
			((ViewGroup?)platformView.Parent)?.RemoveView(platformView);
			playerView.Player?.Release();
			hostActivityReference = new(hostActivity);
			platformViewReference = new(platformView);
			mediaElementReference = new(mediaElement);
		});

		var references = new[]
		{
			("PictureInPictureHostActivity", hostActivityReference ?? throw new InvalidOperationException("The test never ran.")),
			("MauiMediaElement", platformViewReference ?? throw new InvalidOperationException("The test never ran.")),
			("MediaElement", mediaElementReference ?? throw new InvalidOperationException("The test never ran."))
		};

		// Android lets go of a destroyed activity, and of the views of its window, only after several collections, also without
		// picture-in-picture: a leak is an object that is never freed, so the check gets a few passes
		for (var pass = 0; pass < 4 && references.Any(reference => reference.Item2.IsAlive); pass++)
		{
			await AssertionExtensions.WaitForCollect(references.Select(reference => reference.Item2).ToArray());
		}

		await AssertCollectedAsync(references);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ExpandingPictureInPicturePutsThePlayerAndTheControlsBackWhereTheyWere(bool didStartFullScreen)
	{
		await InvokeOnMainThreadAsync(async () =>
		{
			var runnerActivity = GetRunnerActivity();
			using var platformView = CreateMauiMediaElementWithAPlayer(runnerActivity, out var playerView);
			await ShowInActivityAsync(runnerActivity, platformView);
			try
			{
				var relativeLayout = GetLayout(platformView);
				var decorView = GetDecorView(runnerActivity);
				playerView.UseController = true;
				if (didStartFullScreen)
				{
					GetFullscreenButton(playerView).PerformClick();
				}

				List<FullScreenStateChangedEventArgs> changes = [];
				platformView.FullScreenStateChanged += (_, e) => changes.Add(e);

				// What Android's listener does after the automatic start from full screen, or after the button
				platformView.OnPictureInPictureStarted();

				Assert.False(playerView.UseController);
				platformView.OnPictureInPictureEnded(wasClosed: false);

				var expected = didStartFullScreen ? MediaElementScreenState.FullScreen : MediaElementScreenState.Default;
				Assert.Equal(2, changes.Count);
				Assert.Equal(MediaElementScreenState.PictureInPicture, changes[0].NewState);
				Assert.Equal(MediaElementScreenState.PictureInPicture, changes[1].PreviousState);
				Assert.Equal(expected, changes[1].NewState);
				Assert.True(playerView.UseController);
				Assert.Equal(didStartFullScreen ? decorView.Handle : platformView.Handle, ParentHandle(relativeLayout));

				if (didStartFullScreen)
				{
					GetFullscreenButton(playerView).PerformClick();
				}
			}
			finally
			{
				((ViewGroup?)platformView.Parent)?.RemoveView(platformView);
			}
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ClosingPictureInPicturePausesAndPutsThePlayerBackOnThePage(bool didStartFullScreen)
	{
		await InvokeOnMainThreadAsync(async () =>
		{
			var runnerActivity = GetRunnerActivity();
			using var platformView = CreateMauiMediaElementWithAPlayer(runnerActivity, out var playerView);
			await ShowInActivityAsync(runnerActivity, platformView);
			try
			{
				var relativeLayout = GetLayout(platformView);
				var player = GetPlayerOf(playerView);
				if (didStartFullScreen)
				{
					GetFullscreenButton(playerView).PerformClick();
				}

				platformView.OnPictureInPictureStarted();
				player.PlayWhenReady = true;
				List<FullScreenStateChangedEventArgs> changes = [];
				platformView.FullScreenStateChanged += (_, e) => changes.Add(e);

				platformView.OnPictureInPictureEnded(wasClosed: true);

				var left = Assert.Single(changes);
				Assert.Equal(MediaElementScreenState.PictureInPicture, left.PreviousState);
				Assert.Equal(MediaElementScreenState.Default, left.NewState);
				Assert.False(player.PlayWhenReady);
				Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));
			}
			finally
			{
				((ViewGroup?)platformView.Parent)?.RemoveView(platformView);
			}
		});
	}

	// Picture-in-picture that the app started with its own code, or that Android ended twice, belongs to no element: the state stays
	[Fact]
	public async Task PictureInPictureEndWithoutAStartChangesNothing()
	{
		await InvokeOnMainThreadAsync(() =>
		{
			using var platformView = CreateMauiMediaElementWithAPlayer(GetRunnerActivity(), out _);
			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);

			platformView.OnPictureInPictureEnded(wasClosed: true);

			Assert.Empty(changes);
		});
	}

	// The handler disconnects during picture-in-picture (the page is popped): the view leaves it once, and its layout is no longer over the window
	[Fact]
	public async Task DetachingAndDisposingTheViewDuringPictureInPictureReportsDefaultOnce()
	{
		await InvokeOnMainThreadAsync(async () =>
		{
			var runnerActivity = GetRunnerActivity();
			var platformView = CreateMauiMediaElementWithAPlayer(runnerActivity, out var playerView);
			await ShowInActivityAsync(runnerActivity, platformView);
			var relativeLayout = GetLayout(platformView);
			var decorView = GetDecorView(runnerActivity);
			GetFullscreenButton(playerView).PerformClick();
			platformView.OnPictureInPictureStarted();
			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);

			((ViewGroup?)platformView.Parent)?.RemoveView(platformView);
			platformView.Dispose();

			var left = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.PictureInPicture, left.PreviousState);
			Assert.Equal(MediaElementScreenState.Default, left.NewState);
			Assert.NotEqual(decorView.Handle, relativeLayout.Parent is Java.Lang.Object parent ? parent.Handle : IntPtr.Zero);
		});
	}

	// Android refuses aspect ratios outside 1:2.39 to 2.39:1, and throws for them
	[Theory]
	[InlineData(1920, 1080, 1778)]
	[InlineData(1080, 1920, 563)]
	[InlineData(100, 1000, 419)]
	[InlineData(10000, 100, 2390)]
	public async Task AspectRatioIsClampedToTheLimitsAndroidAccepts(int mediaWidth, int mediaHeight, int expectedNumerator)
	{
		await InvokeOnMainThreadAsync(() =>
		{
			var aspectRatio = PictureInPictureCoordinator.CreateAspectRatio(mediaWidth, mediaHeight);

			// Rational reduces the fraction (1778/1000 is 889/500), so its value is compared, not its numerator
			Assert.NotNull(aspectRatio);
			Assert.Equal(expectedNumerator / 1000.0, aspectRatio.DoubleValue(), 6);
		});
	}

	[Theory]
	[InlineData(1920, 1080)]
	[InlineData(1080, 1920)]
	[InlineData(100, 1000)]
	[InlineData(10000, 100)]
	public async Task ActivityAcceptsTheClampedAspectRatio(int mediaWidth, int mediaHeight)
	{
		SkipWithoutPictureInPicture();

		await InvokeOnMainThreadAsync(async () =>
		{
			var aspectRatio = PictureInPictureCoordinator.CreateAspectRatio(mediaWidth, mediaHeight);
			var hostActivity = await PictureInPictureHostActivity.StartAsync(GetRunnerActivity(), waitTimeout);
			try
			{
				var pictureInPictureParams = new PictureInPictureParams.Builder().SetAspectRatio(aspectRatio)?.Build() ?? throw new InvalidOperationException("PictureInPictureParams cannot be null");
				var failure = Record.Exception(() => hostActivity.SetPictureInPictureParams(pictureInPictureParams));
				Assert.Null(failure);
			}
			finally
			{
				await hostActivity.FinishAndWaitAsync(waitTimeout);
			}
		});
	}

	[Theory]
	[InlineData(0, 720)]
	[InlineData(1280, 0)]
	public async Task NoAspectRatioWithoutAVideo(int mediaWidth, int mediaHeight)
	{
		await InvokeOnMainThreadAsync(() => Assert.Null(PictureInPictureCoordinator.CreateAspectRatio(mediaWidth, mediaHeight)));
	}

	// Android 12 and later start picture-in-picture on their own when the user leaves the app: only while the video plays full screen
	[Fact]
	public async Task AutoEnterIsOnOnlyWhileTheVideoPlaysFullScreen()
	{
		SkipWithoutPictureInPicture();
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(31), "Before Android 12 the user-leave hint enters picture-in-picture (LeavingTheAppDuringFullScreenPlaybackEntersPictureInPictureBeforeAndroid12).");

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			var coordinator = GetCoordinator(platformView);

			SetCurrentState(mediaElement, MediaElementState.Playing);
			Assert.False(IsAutoEnterApplied(coordinator));

			GetFullscreenButton(playerView).PerformClick();
			Assert.True(IsAutoEnterApplied(coordinator));

			SetCurrentState(mediaElement, MediaElementState.Paused);
			Assert.False(IsAutoEnterApplied(coordinator));

			SetCurrentState(mediaElement, MediaElementState.Playing);
			Assert.True(IsAutoEnterApplied(coordinator));

			GetFullscreenButton(playerView).PerformClick();
			Assert.False(IsAutoEnterApplied(coordinator));

			await Task.CompletedTask;
		});
	}

	static MediaElement CreateMediaElementWithVideo()
	{
		var mediaElement = new MediaElement();
		((IMediaElement)mediaElement).MediaWidth = videoWidth;
		((IMediaElement)mediaElement).MediaHeight = videoHeight;
		return mediaElement;
	}

	static bool HasPictureInPicture() =>
		Android.App.Application.Context.PackageManager?.HasSystemFeature(PackageManager.FeaturePictureInPicture) is true;

	static void SkipWithoutPictureInPicture() =>
		Skip.IfNot(HasPictureInPicture(), "The device has no picture-in-picture (FEATURE_PICTURE_IN_PICTURE).");

	async Task WithPictureInPictureHostAsync(Func<PictureInPictureHostActivity, MauiMediaElement, PlayerView, Task> test)
	{
		await InvokeOnMainThreadAsync(async () =>
		{
			var hostActivity = await PictureInPictureHostActivity.StartAsync(GetRunnerActivity(), waitTimeout);
			var platformView = CreateMauiMediaElementWithAPlayer(hostActivity, out var playerView);
			try
			{
				hostActivity.SetContentView(platformView);
				await WaitUntilAsync(() => platformView.IsAttachedToWindow, "The picture-in-picture activity never showed the view.");
				await test(hostActivity, platformView, playerView);
			}
			finally
			{
				platformView.Dispose();
				await hostActivity.FinishAndWaitAsync(videoWaitTimeout);
			}
		});
	}

	static PictureInPictureCoordinator GetCoordinator(MauiMediaElement platformView) =>
		GetPictureInPictureCoordinatorField(platformView) ?? throw new InvalidOperationException("The view has no picture-in-picture coordinator.");

	static bool IsAutoEnterApplied(PictureInPictureCoordinator coordinator) => GetIsAutoEnterAppliedField(coordinator);

	static bool IsPictureInPictureStarting(MauiMediaElement platformView) => GetIsPictureInPictureStartingField(platformView);

	static Rational GetAppliedAspectRatio(PictureInPictureCoordinator coordinator) =>
		GetAppliedAspectRatioField(coordinator) ?? throw new InvalidOperationException("The coordinator has applied no aspect ratio.");

	// UnsafeAccessor, not reflection over a field name passed in: NativeAOT keeps only the fields that it can see a test read
	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "pictureInPictureCoordinator")]
	static extern ref PictureInPictureCoordinator? GetPictureInPictureCoordinatorField(MauiMediaElement platformView);

	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "isPictureInPictureStarting")]
	static extern ref bool GetIsPictureInPictureStartingField(MauiMediaElement platformView);

	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "isAutoEnterApplied")]
	static extern ref bool GetIsAutoEnterAppliedField(PictureInPictureCoordinator coordinator);

	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "appliedAspectRatio")]
	static extern ref Rational? GetAppliedAspectRatioField(PictureInPictureCoordinator coordinator);

	static AView GetLayout(MauiMediaElement platformView) =>
		platformView.GetChildAt(0) ?? throw new InvalidOperationException("The view has no layout.");

	static AView GetDecorView(Activity activity) =>
		activity.Window?.DecorView ?? throw new InvalidOperationException("The activity has no window.");

	static IPlayer GetPlayerOf(PlayerView playerView) =>
		playerView.Player ?? throw new InvalidOperationException("The PlayerView has no player.");

	// The instrumentation's activity, not Platform.CurrentActivity, which can name an activity that a test already finished
	static AppCompatActivity GetRunnerActivity() =>
		MauiTestInstrumentation.Current is MauiTestInstrumentation instrumentation && instrumentation.CurrentExecutionContext is AppCompatActivity testActivity
			? testActivity
			: MauiPlatform.CurrentActivity as AppCompatActivity ?? throw new InvalidOperationException("The runner has no AndroidX activity.");

	static MauiMediaElement CreateMauiMediaElementWithAPlayer(Activity activity, out PlayerView playerView)
	{
		playerView = new PlayerView(activity)
		{
			Player = new ExoPlayerBuilder(activity).Build()
		};

		return new MauiMediaElement(activity, playerView);
	}

	static async Task ShowInActivityAsync(Activity activity, MauiMediaElement platformView)
	{
		activity.SetContentView(platformView);
		await WaitUntilAsync(() => platformView.IsAttachedToWindow, "The activity never showed the view.");
	}

	static int GetId(PlayerView playerView, string name) =>
		playerView.Context?.Resources?.GetIdentifier(name, "id", playerView.Context.PackageName) ?? throw new InvalidOperationException("The PlayerView has no resources.");

	static AView GetFullscreenButton(PlayerView playerView) =>
		playerView.FindViewById(GetId(playerView, "exo_fullscreen")) ?? throw new InvalidOperationException("The PlayerView has no full-screen button.");

	static Android.Widget.ImageButton GetPictureInPictureButton(PlayerView playerView)
	{
		var basicControls = playerView.FindViewById<ViewGroup>(GetId(playerView, "exo_basic_controls")) ?? throw new InvalidOperationException("The PlayerView has no basic controls.");
		var fullScreenButton = GetFullscreenButton(playerView);
		var index = basicControls.IndexOfChild(fullScreenButton) - 1;
		return index >= 0 && basicControls.GetChildAt(index) is Android.Widget.ImageButton button && button.ContentDescription == "Picture-in-picture"
			? button
			: throw new InvalidOperationException("The PlayerView has no picture-in-picture button before its full-screen button.");
	}

	static IntPtr ParentHandle(AView view) =>
		view.Parent is Java.Lang.Object parent ? parent.Handle : throw new InvalidOperationException("The view has no parent.");
}
