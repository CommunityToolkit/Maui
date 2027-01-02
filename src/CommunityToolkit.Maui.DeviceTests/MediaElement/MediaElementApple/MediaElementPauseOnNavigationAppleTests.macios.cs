using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

// A video in the pages of a real .NET MAUI Window while navigation covers or pops its page
[Category(TestCategory.MediaElementApple)]
[Collection(TestCollections.DisableParallelization)]
public class MediaElementPauseOnNavigationAppleTests : MauiWindowHostTestBase
{
	const int timeout = 20000;

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public Task CoveringThePageOfAPlayingVideoPausesItAndComingBackDoesNotResumeIt(bool isModal) => RunAsync(async (navigationPage, mediaElement) =>
	{
		// Arrange
		var mediaPage = navigationPage.CurrentPage;
		await WaitUntilPlayingAsync(mediaElement);

		// Act
		await CoverAsync(navigationPage, isModal);

		// Assert
		await AssertEventuallyAsync(() => mediaElement.CurrentState is MediaElementState.Paused, "The video did not pause.");

		// Act
		await (isModal ? navigationPage.Navigation.PopModalAsync(false) : navigationPage.PopAsync(false));
		await mediaPage.OnLoadedAsync();

		// Assert
		await StaysPausedAsync(mediaElement);
	});

	[Theory]
	[InlineData(ShellDestination.FlyoutItem)]
	[InlineData(ShellDestination.FlyoutItemNotVisitedYet)]
	[InlineData(ShellDestination.Tab)]
	public Task CurrentItemSetByTheAppPausesTheVideoAndComingBackDoesNotResumeIt(ShellDestination destination)
	{
		// Arrange
		SetupMediaElementBuilder();
		var mediaElement = CreateVideo();
		var shell = MediaElementShellScenarios.CreateShell(out var firstPage);
		firstPage.Content = mediaElement;

		return RunInMauiWindowAsync(shell, isPagePresentedModally: false, firstPage, async _ =>
		{
			await WaitUntilPlayingAsync(mediaElement);

			// Act
			MediaElementShellScenarios.SetCurrentItem(shell, destination);

			// Assert
			await AssertEventuallyAsync(() => mediaElement.CurrentState is MediaElementState.Paused, "The video did not pause.");

			// Arrange
			var hasPlayedAgain = false;
			var hasOpenedAgain = false;
			mediaElement.StateChanged += (_, e) => hasPlayedAgain |= e.NewState is MediaElementState.Playing;
			mediaElement.MediaOpened += (_, _) => hasOpenedAgain = true;

			// Act
			MediaElementShellScenarios.SetCurrentItemBack(shell, destination);
			await firstPage.OnLoadedAsync();

			// Assert
			// .NET MAUI disconnects the handlers of the page of another flyout item, so the video opens again, but keeps those of another tab
			await AssertEventuallyAsync(() => hasOpenedAgain || destination is ShellDestination.Tab, "The video did not open again.");
			await StaysPausedAsync(mediaElement);
			Assert.False(hasPlayedAgain);

			// Act
			mediaElement.Play();

			// Assert
			await AssertEventuallyAsync(() => mediaElement.CurrentState is MediaElementState.Playing, "Play() did not play the paused video.");
		});
	}

	// iOS starts ShouldAutoPlay after it has reported the size of the video
	[Fact]
	public Task NextVideoThatOpensOnACoveredPageDoesNotKeepPlaying() => RunAsync(async (navigationPage, mediaElement) =>
	{
		// Arrange
		await WaitUntilPlayingAsync(mediaElement);
		await CoverAsync(navigationPage, isModal: true);
		var openedCount = 0;
		mediaElement.MediaOpened += (_, _) => openedCount++;

		// Act
		mediaElement.Source = CreateVideoSource();

		// Assert
		await AssertEventuallyAsync(() => openedCount is 1 && mediaElement.CurrentState is MediaElementState.Paused, "The video that opened on the covered page did not pause.");
		await StaysPausedAsync(mediaElement);
	});

	[Fact]
	public Task PoppingAPageWithTheManualDisconnectPolicyStopsTheVideo() => RunAsync(async (navigationPage, _) =>
	{
		// Arrange
		var mediaElement = CreateVideo();
		HandlerProperties.SetDisconnectPolicy(mediaElement, HandlerDisconnectPolicy.Manual);
		await navigationPage.PushAsync(new ContentPage { Content = mediaElement }, false);

		try
		{
			await WaitUntilPlayingAsync(mediaElement);
			await AssertEventuallyAsync(() => mediaElement.Position > TimeSpan.FromSeconds(0.3), "The video did not advance.");
			var wasStopped = false;
			mediaElement.StateChanged += (_, e) => wasStopped |= e.NewState is MediaElementState.Stopped;

			// Act
			await navigationPage.PopAsync(false);

			// Assert
			// The player reports the pause of Stop() after Stopped
			await AssertEventuallyAsync(() => wasStopped && mediaElement.Position < TimeSpan.FromSeconds(0.1), "The popped page did not stop its video at the start.");
			await VisualBehaviorHelpers.AssertStaysFalseAsync(() => mediaElement.CurrentState is MediaElementState.Playing, "The stopped video plays.", windowMilliseconds: 1000, intervalMilliseconds: 100);
			Assert.NotNull(mediaElement.Handler);
		}
		finally
		{
			mediaElement.Handler?.DisconnectHandler();
		}
	});

	Task RunAsync(Func<NavigationPage, MediaElement, Task> runScenario)
	{
		SetupMediaElementBuilder();
		var mediaElement = CreateVideo();
		var mediaPage = new ContentPage { Content = mediaElement };
		var navigationPage = new NavigationPage(mediaPage);

		return RunInMauiWindowAsync(navigationPage, isPagePresentedModally: false, mediaPage, _ => runScenario(navigationPage, mediaElement));
	}

	void SetupMediaElementBuilder() => SetupBuilder(static builder => builder.UseMauiCommunityToolkitMediaElement(isAndroidForegroundServiceEnabled: false));

	static MediaElement CreateVideo() => new()
	{
		WidthRequest = 300,
		HeightRequest = 200,
		ShouldAutoPlay = true,
		ShouldLoopPlayback = true,
		Source = CreateVideoSource()
	};

	static MediaSource CreateVideoSource() =>
		MediaSource.FromResource(AppleMediaElementTestBase.VideoResource) ?? throw new InvalidOperationException("The video resource has no path.");

	static Task CoverAsync(NavigationPage navigationPage, bool isModal) =>
		isModal ? navigationPage.Navigation.PushModalAsync(new ContentPage(), false) : navigationPage.PushAsync(new ContentPage(), false);

	static Task WaitUntilPlayingAsync(MediaElement mediaElement) =>
		AssertEventuallyAsync(() => mediaElement is { MediaWidth: > 0, CurrentState: MediaElementState.Playing }, "The video never played.");

	static Task AssertEventuallyAsync(Func<bool> isExpected, string message) => AssertionExtensions.AssertEventually(isExpected, timeout, 50, message);

	// There is no event to wait for when nothing happens: a wrong change gets this long to arrive
	static Task StaysPausedAsync(MediaElement mediaElement) =>
		VisualBehaviorHelpers.AssertStaysFalseAsync(() => mediaElement.CurrentState is not MediaElementState.Paused, "The video did not stay paused.", windowMilliseconds: 1000, intervalMilliseconds: 100);
}