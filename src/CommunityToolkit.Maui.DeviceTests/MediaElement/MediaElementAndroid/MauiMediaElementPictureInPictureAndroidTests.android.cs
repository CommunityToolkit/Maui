using System.Reflection;
using Android.App;
using Android.Content.PM;
using Android.Util;
using Android.Views;
using AndroidX.Media3.ExoPlayer;
using AndroidX.Media3.UI;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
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
			var basicControls = (ViewGroup)pictureInPictureButton.Parent!;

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
	// reports it. Finishing the activity during picture-in-picture puts the video back and reports Default once.
	[Fact]
	public async Task PictureInPictureButtonEntersPictureInPictureWithThePlayerOverTheWindowAndTheControlsHidden()
	{
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);
			var relativeLayout = platformView.GetChildAt(0)!;
			playerView.UseController = true;

			GetPictureInPictureButton(playerView).PerformClick();

			await WaitUntilAsync(() => hostActivity.IsInPictureInPictureMode && changes.Count > 0, "Picture-in-picture never started.", videoWaitTimeout);
			var started = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.Default, started.PreviousState);
			Assert.Equal(MediaElementScreenState.PictureInPicture, started.NewState);
			Assert.Equal(hostActivity.Window!.DecorView.Handle, ParentHandle(relativeLayout));
			Assert.False(playerView.UseController);

			await hostActivity.FinishAndWaitAsync(videoWaitTimeout);
			await WaitUntilAsync(() => changes.Count > 1, "Leaving picture-in-picture was never reported.");

			Assert.Equal(MediaElementScreenState.Default, changes[^1].NewState);
			Assert.Equal(2, changes.Count);
			Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));
			Assert.True(playerView.UseController);
		});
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
				var relativeLayout = platformView.GetChildAt(0)!;
				var decorView = runnerActivity.Window!.DecorView;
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
				var relativeLayout = platformView.GetChildAt(0)!;
				var player = playerView.Player!;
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
			var relativeLayout = platformView.GetChildAt(0)!;
			var decorView = runnerActivity.Window!.DecorView;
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
		await InvokeOnMainThreadAsync(async () =>
		{
			var aspectRatio = PictureInPictureCoordinator.CreateAspectRatio(mediaWidth, mediaHeight);

			// Rational reduces the fraction (1778/1000 is 889/500), so its value is compared, not its numerator
			Assert.NotNull(aspectRatio);
			Assert.Equal(expectedNumerator / 1000.0, aspectRatio.DoubleValue(), 6);

			if (!HasPictureInPicture())
			{
				return;
			}

			var hostActivity = await PictureInPictureHostActivity.StartAsync(GetRunnerActivity(), waitTimeout);
			try
			{
				var failure = Record.Exception(() => hostActivity.SetPictureInPictureParams(new PictureInPictureParams.Builder().SetAspectRatio(aspectRatio)!.Build()!));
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
		if (!OperatingSystem.IsAndroidVersionAtLeast(31))
		{
			return;
		}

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
		(PictureInPictureCoordinator)(typeof(MauiMediaElement).GetField("pictureInPictureCoordinator", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(platformView)
			?? throw new InvalidOperationException("The view has no picture-in-picture coordinator."));

	static bool IsAutoEnterApplied(PictureInPictureCoordinator coordinator) =>
		(bool)typeof(PictureInPictureCoordinator).GetField("isAutoEnterApplied", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(coordinator)!;

	static Activity GetRunnerActivity() =>
		MauiPlatform.CurrentActivity ?? throw new InvalidOperationException("The runner has no activity.");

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
		playerView.Context!.Resources!.GetIdentifier(name, "id", playerView.Context.PackageName);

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

	static IntPtr ParentHandle(AView view) => ((Java.Lang.Object)view.Parent!).Handle;
}
