using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Maui.UnitTests.Mocks;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Handlers;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class MediaElementNavigationTests : BaseViewTest
{
	public enum ShellLevel
	{
		Item,
		Section,
		Content
	}

	static Window AppWindow => Application.Current?.Windows[0] ?? throw new InvalidOperationException("Unable to locate Window");

	[Theory]
	[InlineData(true, 1)]
	[InlineData(false, 0)]
	public async Task PushedPage_PausesOnlyVideo(bool hasVideo, int expectedPauseCount)
	{
		// Arrange
		var player = new PlayerProbe(hasVideo);
		AppWindow.Page = CreateNavigationPage(player.Page);

		// Act
		await player.Page.Navigation.PushAsync(new ContentPage(), false);

		// Assert
		Assert.Equal(expectedPauseCount, player.PauseCount);
		Assert.Equal(0, player.StopCount);
	}

	[Theory]
	[InlineData(RootPageType.ContentPage)]
	[InlineData(RootPageType.NavigationPage)]
	[InlineData(RootPageType.Shell)]
	public async Task ModalPage_PausesVideo(RootPageType rootPageType)
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		ShowAsRoot(player.Page, rootPageType);

		// Act
		await player.Page.Navigation.PushModalAsync(new ContentPage(), false);

		// Assert
		Assert.Equal(1, player.PauseCount);
		Assert.Equal(0, player.StopCount);
	}

	[Theory]
	[InlineData(RootPageType.ContentPage)]
	[InlineData(RootPageType.NavigationPage)]
	[InlineData(RootPageType.Shell)]
	public async Task ToolkitPopup_KeepsVideoPlayingFullScreen(RootPageType rootPageType)
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		ShowAsRoot(player.Page, rootPageType);
		player.ReportScreenState(MediaElementScreenState.FullScreen);

		// Act
		var popupTask = rootPageType is RootPageType.Shell
			? Shell.Current.ShowPopupAsync(new Popup(), PopupOptions.Empty, token: TestContext.Current.CancellationToken)
			: player.Page.Navigation.ShowPopupAsync(new Popup(), PopupOptions.Empty, TestContext.Current.CancellationToken);

		// Assert
		Assert.Single(player.Page.Navigation.ModalStack);
		player.AssertUntouched();

		// Act
		await player.Page.Navigation.ClosePopupAsync(TestContext.Current.CancellationToken);
		await popupTask;

		// Assert
		player.AssertUntouched();
	}

	[Fact]
	public async Task ToolkitPopupOfAResult_KeepsVideoPlaying()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		ShowAsRoot(player.Page, RootPageType.ContentPage);

		// Act
		await player.Page.Navigation.PushModalAsync(new PopupPage<string>(new Popup<string>(), PopupOptions.Empty), false);

		// Assert
		player.AssertUntouched();
	}

	// .NET MAUI raises NavigatedFrom on the popup then, not on the page of the video
	[Theory]
	[InlineData(RootPageType.ContentPage)]
	[InlineData(RootPageType.NavigationPage)]
	[InlineData(RootPageType.Shell)]
	public async Task ModalPageOverAToolkitPopup_PausesVideoOnceAndLeavesFullScreen(RootPageType rootPageType)
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		ShowAsRoot(player.Page, rootPageType);
		player.ReportScreenState(MediaElementScreenState.FullScreen);
		await player.Page.Navigation.PushModalAsync(new PopupPage(new Popup(), PopupOptions.Empty), false);
		player.AssertUntouched();

		// Act
		await player.Page.Navigation.PushModalAsync(new ContentPage(), false);

		// Assert
		Assert.Equal(1, player.PauseCount);
		Assert.Equal(1, player.ReturnToPageCount);

		// Act
		await player.Page.Navigation.PopModalAsync(false);
		player.MediaElement.Play();
		player.ReportState(MediaElementState.Playing);
		await player.Page.Navigation.PopModalAsync(false);

		// Assert
		Assert.Equal(1, player.PauseCount);
		Assert.Equal(0, player.StopCount);
	}

	[Fact]
	public async Task ToolkitPopupOverAToolkitPopup_KeepsVideoPlayingUntilAModalPageOpens()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		ShowAsRoot(player.Page, RootPageType.ContentPage);
		await player.Page.Navigation.PushModalAsync(new PopupPage(new Popup(), PopupOptions.Empty), false);

		// Act
		await player.Page.Navigation.PushModalAsync(new PopupPage(new Popup(), PopupOptions.Empty), false);
		await player.Page.Navigation.PopModalAsync(false);

		// Assert
		player.AssertUntouched();

		// Act
		await player.Page.Navigation.PushModalAsync(new ContentPage(), false);

		// Assert
		Assert.Equal(1, player.PauseCount);
	}

	[Fact]
	public void PopupPage_HasTheNameThatMediaElementRecognizes()
	{
		// Act
		var popupPageTypeName = typeof(PopupPage).FullName;

		// Assert
		Assert.Equal(MediaElementNavigationObserver.PopupPageTypeName, popupPageTypeName);
	}

	[Theory]
	[InlineData(true, 1)]
	[InlineData(false, 0)]
	public void TabbedPageTabSwitch_PausesOnlyVideo(bool hasVideo, int expectedPauseCount)
	{
		// Arrange
		var player = new PlayerProbe(hasVideo);
		var otherTab = new ContentPage();
		var tabbedPage = new TabbedPage { Children = { player.Page, otherTab } };
		AppWindow.Page = tabbedPage;

		// Act
		tabbedPage.CurrentPage = otherTab;

		// Assert
		Assert.Equal(expectedPauseCount, player.PauseCount);
		Assert.Equal(0, player.StopCount);
	}

	[Theory]
	[InlineData(true, 1)]
	[InlineData(false, 0)]
	public async Task ShellTabSwitch_PausesOnlyVideo(bool hasVideo, int expectedPauseCount)
	{
		// Arrange
		var player = new PlayerProbe(hasVideo);
		var shell = CreateShell(player.Page, new ContentPage());

		// Act
		await shell.GoToAsync("//tab1", false);

		// Assert
		Assert.NotSame(player.Page, shell.CurrentPage);
		Assert.Equal(expectedPauseCount, player.PauseCount);
		Assert.Equal(0, player.StopCount);
	}

	// MAUI doesn't always raise NavigatedFrom when an app sets CurrentItem
	[Theory]
	[InlineData(ShellLevel.Item, false)]
	[InlineData(ShellLevel.Item, true)]
	[InlineData(ShellLevel.Section, false)]
	[InlineData(ShellLevel.Section, true)]
	[InlineData(ShellLevel.Content, false)]
	public async Task CurrentItemSetByTheApp_PausesVideoEachTimeItsPageIsHidden(ShellLevel level, bool isPagePushed)
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		var shell = CreateShellWithEveryLevel(isPagePushed ? new ContentPage() : player.Page);
		if (isPagePushed)
		{
			await shell.Navigation.PushAsync(player.Page, false);
		}

		player.ReportScreenState(MediaElementScreenState.FullScreen);

		// Act
		SetCurrentItem(shell, level, index: 1);

		// Assert
		Assert.NotSame(player.Page, shell.CurrentPage);
		Assert.Equal(1, player.PauseCount);
		Assert.Equal(1, player.ReturnToPageCount);

		// Act
		SetCurrentItem(shell, level, index: 0);
		player.ReportState(MediaElementState.Playing);

		// Assert
		Assert.Same(player.Page, shell.CurrentPage);
		Assert.Equal(1, player.PauseCount);
		Assert.Equal(0, player.PlayCount);

		// Act
		SetCurrentItem(shell, level, index: 1);

		// Assert
		Assert.Equal(2, player.PauseCount);
		Assert.Equal(0, player.StopCount);
	}

	[Theory]
	[InlineData(ShellLevel.Item)]
	[InlineData(ShellLevel.Section)]
	[InlineData(ShellLevel.Content)]
	public void CurrentItemSetByTheApp_KeepsAudioPlaying(ShellLevel level)
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: false);
		var shell = CreateShellWithEveryLevel(player.Page);

		// Act
		SetCurrentItem(shell, level, index: 1);

		// Assert
		Assert.NotSame(player.Page, shell.CurrentPage);
		player.AssertUntouched();
	}

	[Theory]
	[InlineData(ShellLevel.Item)]
	[InlineData(ShellLevel.Section)]
	[InlineData(ShellLevel.Content)]
	public void CurrentItemSetByTheApp_ToAPageThatShellHasNotCreatedYet_PausesVideoOnce(ShellLevel level)
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		var shell = CreateShellWithEveryLevel(player.Page, areOtherPagesCreated: false);

		// Act
		SetCurrentItem(shell, level, index: 1);
		var otherPage = ((IShellContentController)shell.CurrentItem.CurrentItem.CurrentItem).GetOrCreateContent();

		// Assert
		Assert.Same(otherPage, shell.CurrentPage);
		Assert.Equal(1, player.PauseCount);
		Assert.Equal(0, player.StopCount);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ShellTabSwitchWhileAToolkitPopupIsOpen_PausesTheVideoBelowThePopupOnce(bool isCurrentItemSetByTheApp)
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		var shell = CreateShellWithEveryLevel(player.Page);
		var popupTask = shell.ShowPopupAsync(new Popup(), PopupOptions.Empty, token: TestContext.Current.CancellationToken);
		player.AssertUntouched();

		// Act
		if (isCurrentItemSetByTheApp)
		{
			SetCurrentItem(shell, ShellLevel.Section, index: 1);
			await shell.ClosePopupAsync(TestContext.Current.CancellationToken);
		}
		else
		{
			await shell.GoToAsync("//otherTab", false);
		}

		await popupTask;

		// Assert
		Assert.NotSame(player.Page, shell.CurrentPage);
		Assert.Equal(1, player.PauseCount);
		Assert.Equal(0, player.StopCount);
	}

	[Fact]
	public void CurrentItemSetByTheApp_WhenPausingIsOff_OnlyLeavesFullScreen()
	{
		// Arrange
		new MediaElementOptions().SetShouldPauseOnNavigation(false);
		var player = new PlayerProbe(hasVideo: true);
		var shell = CreateShellWithEveryLevel(player.Page);
		player.ReportScreenState(MediaElementScreenState.FullScreen);

		// Act
		SetCurrentItem(shell, ShellLevel.Section, index: 1);

		// Assert
		Assert.Equal(0, player.PauseCount);
		Assert.Equal(0, player.StopCount);
		Assert.Equal(1, player.ReturnToPageCount);
	}

	[Fact]
	public async Task ShellPush_PausesVideo()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		CreateShell(player.Page);

		// Act
		await player.Page.Navigation.PushAsync(new ContentPage(), false);

		// Assert
		Assert.Equal(1, player.PauseCount);
		Assert.Equal(0, player.StopCount);
	}

	[Fact]
	public async Task ShellPageInsertedAndRemovedBelow_KeepsVideoPlaying()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		var pageBelow = new ContentPage();
		var shell = CreateShell(new ContentPage());
		await shell.Navigation.PushAsync(player.Page, false);

		// Act
		shell.Navigation.InsertPageBefore(pageBelow, player.Page);
		shell.Navigation.RemovePage(pageBelow);

		// Assert
		Assert.Same(player.Page, shell.CurrentPage);
		player.AssertUntouched();
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task PoppedPage_StopsVideoAndAudioOnce(bool hasVideo)
	{
		// Arrange
		var player = new PlayerProbe(hasVideo);
		var navigationPage = CreateNavigationPage(new ContentPage());
		AppWindow.Page = navigationPage;
		await navigationPage.PushAsync(player.Page, false);

		// Act
		await navigationPage.PopAsync(false);

		// Assert
		Assert.Equal(1, player.StopCount);
		Assert.Equal(0, player.PauseCount);
	}

	[Theory]
	[InlineData(RootPageType.ContentPage)]
	[InlineData(RootPageType.Shell)]
	public async Task PoppedModalPage_StopsMediaOnce(RootPageType rootPageType)
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		var navigation = ShowAsRoot(new ContentPage(), rootPageType);
		await navigation.PushModalAsync(player.Page, false);

		// Act
		await navigation.PopModalAsync(false);

		// Assert
		Assert.Equal(1, player.StopCount);
	}

	[Fact]
	public async Task PoppedShellPage_StopsMediaOnce()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: false);
		var shell = CreateShell(new ContentPage());
		await shell.Navigation.PushAsync(player.Page, false);

		// Act
		await shell.Navigation.PopAsync(false);

		// Assert
		Assert.Equal(1, player.StopCount);
	}

	[Theory]
	[InlineData(RootPageType.NavigationPage)]
	[InlineData(RootPageType.Shell)]
	public async Task PopToRoot_StopsAudioOfACoveredPage(RootPageType rootPageType)
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: false);
		var navigation = ShowAsRoot(new ContentPage(), rootPageType);
		await navigation.PushAsync(player.Page, false);
		await navigation.PushAsync(new ContentPage(), false);

		// Act
		await navigation.PopToRootAsync(false);

		// Assert
		Assert.Equal(1, player.StopCount);
	}

	[Theory]
	[InlineData(RootPageType.NavigationPage)]
	[InlineData(RootPageType.Shell)]
	public async Task RemovedCoveredPage_StopsAudio(RootPageType rootPageType)
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: false);
		var navigation = ShowAsRoot(new ContentPage(), rootPageType);
		await navigation.PushAsync(player.Page, false);
		await navigation.PushAsync(new ContentPage(), false);

		// Act
		navigation.RemovePage(player.Page);

		// Assert
		Assert.Equal(1, player.StopCount);
	}

	[Fact]
	public async Task PageThatIsShownAgainAfterAPop_StopsAgainAtItsNextPop()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		var navigation = ShowAsRoot(new ContentPage(), RootPageType.NavigationPage);

		// Act
		await navigation.PushAsync(player.Page, false);
		await navigation.PopAsync(false);
		await navigation.PushAsync(player.Page, false);
		await navigation.PopAsync(false);

		// Assert
		Assert.Equal(2, player.StopCount);
	}

	[Fact]
	public async Task ModalPageOverAFlyoutPage_PausesVideoOfTheDetail()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		var flyoutPage = CreateFlyoutPage(CreateNavigationPage(player.Page));

		// Act
		await flyoutPage.Navigation.PushModalAsync(new ContentPage(), false);

		// Assert
		Assert.Equal(1, player.PauseCount);
		Assert.Equal(0, player.StopCount);
	}

	[Fact]
	public void TabSwitchAwayFromAFlyoutPage_PausesVideoOfTheDetail()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		var otherTab = new ContentPage();
		var flyoutPage = new FlyoutPage { Flyout = new ContentPage { Title = "Flyout" }, Detail = CreateNavigationPage(player.Page) };
		var tabbedPage = new TabbedPage { Children = { flyoutPage, otherTab } };
		AppWindow.Page = tabbedPage;

		// Act
		tabbedPage.CurrentPage = otherTab;

		// Assert
		Assert.Equal(1, player.PauseCount);
	}

	[Fact]
	public async Task PageCoveredInsideAFlyoutPage_IsStillCoveredAfterAModalPageCloses()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: false);
		var flyoutPage = CreateFlyoutPage(CreateNavigationPage(player.Page));
		await player.Page.Navigation.PushAsync(new ContentPage(), false);
		await flyoutPage.Navigation.PushModalAsync(new ContentPage(), false);
		await flyoutPage.Navigation.PopModalAsync(false);

		// Act
		player.OpenVideo();
		player.ReportState(MediaElementState.Playing);

		// Assert
		Assert.Equal(1, player.PauseCount);
	}

	[Fact]
	public async Task PushInsideAFlyoutPage_PausesVideoAndDoesNotStopIt()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		CreateFlyoutPage(CreateNavigationPage(player.Page));

		// Act
		await player.Page.Navigation.PushAsync(new ContentPage(), false);

		// Assert
		Assert.Equal(1, player.PauseCount);
		Assert.Equal(0, player.StopCount);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ReplacedFlyoutPageDetail_StopsMediaOnce(bool isDetailANavigationPage)
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: false);
		var flyoutPage = CreateFlyoutPage(isDetailANavigationPage ? CreateNavigationPage(player.Page) : player.Page);

		// Act
		flyoutPage.Detail = new ContentPage();

		// Assert
		Assert.Equal(1, player.StopCount);
		Assert.Equal(0, player.PauseCount);
	}

	// A known limit, documented on SetShouldPauseOnNavigation: Shell takes a page that the service provider created out of the window when another
	// flyout item is chosen, so it can't be told from a popped page
	[Theory]
	[InlineData(true, false, 1)]
	[InlineData(true, true, 1)]
	[InlineData(false, false, 0)]
	[InlineData(false, true, 0)]
	public async Task FlyoutItemSwitch_StopsAudioOnlyOfAPageCreatedByTheServiceProvider(bool isPageRegistered, bool isSetByTheApp, int expectedStopCount)
	{
		// Arrange
		var services = new ServiceCollection();
		if (isPageRegistered)
		{
			services.AddSingleton<RadioPage>();
		}

		var radioContent = new ShellContent { Route = "radio", ContentTemplate = new DataTemplate(typeof(RadioPage)) };
		var otherItem = new FlyoutItem { Items = { new ShellContent { Route = "other", Content = new ContentPage() } } };
		var shell = new Shell { Items = { new FlyoutItem { Items = { radioContent } }, otherItem } };
		CreateViewHandler<MockPageHandler>(shell).SetMauiContext(new MauiContext(services.BuildServiceProvider()));
		AppWindow.Page = shell;
		var radioPage = Assert.IsType<RadioPage>(((IShellContentController)radioContent).GetOrCreateContent());
		var player = new PlayerProbe(hasVideo: false, radioPage);

		// Act
		if (isSetByTheApp)
		{
			shell.CurrentItem = otherItem;
		}
		else
		{
			await ((IShellController)shell).OnFlyoutItemSelectedAsync(otherItem);
		}

		// Assert
		Assert.Equal(expectedStopCount, player.StopCount);
		Assert.Equal(0, player.PauseCount);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task PushedPage_LeavesFullScreenWhateverTheOptionSays(bool shouldPauseOnNavigation)
	{
		// Arrange
		new MediaElementOptions().SetShouldPauseOnNavigation(shouldPauseOnNavigation);
		var player = new PlayerProbe(hasVideo: true);
		AppWindow.Page = CreateNavigationPage(player.Page);
		player.ReportScreenState(MediaElementScreenState.FullScreen);

		// Act
		await player.Page.Navigation.PushAsync(new ContentPage(), false);

		// Assert
		Assert.Equal(1, player.ReturnToPageCount);
	}

	[Fact]
	public async Task OptionTurnedOff_KeepsMediaPlayingOnCoveredAndPoppedPages()
	{
		// Arrange
		new MediaElementOptions().SetShouldPauseOnNavigation(false);
		var player = new PlayerProbe(hasVideo: true);
		var navigation = ShowAsRoot(new ContentPage(), RootPageType.NavigationPage);
		await navigation.PushAsync(player.Page, false);

		// Act
		await navigation.PushAsync(new ContentPage(), false);
		await navigation.PopToRootAsync(false);

		// Assert
		player.AssertUntouched();
	}

	[Fact]
	public async Task OptionTurnedOff_KeepsVideoThatOpensOnACoveredPagePlaying()
	{
		// Arrange
		new MediaElementOptions().SetShouldPauseOnNavigation(false);
		var player = new PlayerProbe(hasVideo: false);
		AppWindow.Page = CreateNavigationPage(player.Page);
		await player.Page.Navigation.PushAsync(new ContentPage(), false);

		// Act
		player.ReportState(MediaElementState.Opening);
		player.OpenVideo();
		player.ReportState(MediaElementState.Playing);

		// Assert
		player.AssertUntouched();
	}

	[Fact]
	public async Task OptionTurnedOff_PoppedPageOnlyLeavesFullScreen()
	{
		// Arrange
		new MediaElementOptions().SetShouldPauseOnNavigation(false);
		var player = new PlayerProbe(hasVideo: true);
		var navigation = ShowAsRoot(new ContentPage(), RootPageType.NavigationPage);
		await navigation.PushAsync(player.Page, false);
		player.ReportScreenState(MediaElementScreenState.FullScreen);

		// Act
		await navigation.PopAsync(false);

		// Assert
		Assert.Equal(1, player.ReturnToPageCount);
		Assert.Equal(0, player.PauseCount);
		Assert.Equal(0, player.StopCount);
	}

	[Fact]
	public async Task VideoInPictureInPicture_KeepsPlayingUntilPictureInPictureEndsOnTheCoveredPage()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		AppWindow.Page = CreateNavigationPage(player.Page);
		player.ReportScreenState(MediaElementScreenState.PictureInPicture);

		// Act
		await player.Page.Navigation.PushAsync(new ContentPage(), false);

		// Assert
		player.AssertUntouched();

		// Act
		player.ReportScreenState(MediaElementScreenState.Default);

		// Assert
		Assert.Equal(1, player.PauseCount);
	}

	[Fact]
	public async Task PictureInPictureThatReturnsToFullScreenOnACoveredPage_PausesAndLeavesFullScreen()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		AppWindow.Page = CreateNavigationPage(player.Page);
		player.ReportScreenState(MediaElementScreenState.PictureInPicture);
		await player.Page.Navigation.PushAsync(new ContentPage(), false);

		// Act
		player.ReportScreenState(MediaElementScreenState.FullScreen);

		// Assert
		Assert.Equal(1, player.PauseCount);
		Assert.Equal(1, player.ReturnToPageCount);
	}

	[Fact]
	public void PictureInPictureThatEndsOnTheShownPage_KeepsPlaying()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		AppWindow.Page = CreateNavigationPage(player.Page);
		player.ReportScreenState(MediaElementScreenState.PictureInPicture);

		// Act
		player.ReportScreenState(MediaElementScreenState.Default);

		// Assert
		player.AssertUntouched();
	}

	[Fact]
	public async Task PoppedPageInPictureInPicture_StopsAndLeavesPictureInPicture()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		var navigation = ShowAsRoot(new ContentPage(), RootPageType.NavigationPage);
		await navigation.PushAsync(player.Page, false);
		player.ReportScreenState(MediaElementScreenState.PictureInPicture);

		// Act
		await navigation.PopAsync(false);

		// Assert
		Assert.Equal(1, player.StopCount);
		Assert.Equal(1, player.ReturnToPageCount);
	}

	// Windows and Android can report Playing before the size of the video, and iOS starts ShouldAutoPlay after it
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task VideoThatOpensOnACoveredPage_PausesOnceItPlays(bool isSizeReportedFirst)
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: false);
		AppWindow.Page = CreateNavigationPage(player.Page);
		await player.Page.Navigation.PushAsync(new ContentPage(), false);

		// Act
		if (isSizeReportedFirst)
		{
			player.OpenVideo();
			player.ReportState(MediaElementState.Playing);
		}
		else
		{
			player.ReportState(MediaElementState.Playing);
			player.OpenVideo();
		}

		// Assert
		Assert.Equal(1, player.PauseCount);
	}

	// The player can still have the size of the previous video while the next one opens
	[Fact]
	public async Task NextVideoThatOpensOnACoveredPage_PausesOnceItPlays()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		AppWindow.Page = CreateNavigationPage(player.Page);
		await player.Page.Navigation.PushAsync(new ContentPage(), false);
		player.ReportState(MediaElementState.Paused);

		// Act
		player.ReportState(MediaElementState.Opening);
		player.ReportState(MediaElementState.Playing);

		// Assert
		Assert.Equal(2, player.PauseCount);
	}

	[Fact]
	public async Task PageCoveredWhileItsNextVideoOpens_PausesTheVideoOnceItPlays()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		AppWindow.Page = CreateNavigationPage(player.Page);
		player.ReportState(MediaElementState.Opening);

		// Act
		await player.Page.Navigation.PushAsync(new ContentPage(), false);

		// Assert
		Assert.Equal(0, player.PauseCount);

		// Act
		player.ReportState(MediaElementState.Playing);

		// Assert
		Assert.Equal(1, player.PauseCount);
	}

	// Android and iOS would start media that is still opening after a Stop()
	[Fact]
	public async Task PageThatIsPoppedWhileItsMediaOpens_PausesAndStopsIt()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: false);
		var navigation = ShowAsRoot(new ContentPage(), RootPageType.NavigationPage);
		await navigation.PushAsync(player.Page, false);
		player.ReportState(MediaElementState.Opening);

		// Act
		await navigation.PopAsync(false);

		// Assert
		Assert.Equal(1, player.PauseCount);
		Assert.Equal(1, player.StopCount);
	}

	[Fact]
	public async Task VideoThatTheAppPlaysAfterItsPageWasPopped_KeepsPlaying()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		var navigation = ShowAsRoot(new ContentPage(), RootPageType.NavigationPage);
		await navigation.PushAsync(player.Page, false);
		await navigation.PopAsync(false);
		player.ReportState(MediaElementState.Stopped);

		// Act
		player.ReportState(MediaElementState.Opening);
		player.ReportState(MediaElementState.Playing);

		// Assert
		Assert.Equal(0, player.PauseCount);
		Assert.Equal(1, player.StopCount);
	}

	// Stopped video has no size on Android
	[Fact]
	public async Task StoppedVideoThatTheAppPlaysOnACoveredPage_KeepsPlaying()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: false);
		player.ReportState(MediaElementState.Stopped);
		AppWindow.Page = CreateNavigationPage(player.Page);
		await player.Page.Navigation.PushAsync(new ContentPage(), false);

		// Act
		player.OpenVideo();
		player.ReportState(MediaElementState.Playing);

		// Assert
		player.AssertUntouched();
	}

	[Theory]
	[InlineData(RootPageType.ContentPage)]
	[InlineData(RootPageType.NavigationPage)]
	[InlineData(RootPageType.Shell)]
	public async Task VideoThatStartsInOnAppearing_KeepsPlayingWhenTheUserComesBack(RootPageType rootPageType)
	{
		// Arrange
		var dispatcher = new QueuingDispatcher();
		DispatcherProvider.SetCurrent(dispatcher);
		var page = new PageThatStartsMediaWhenItAppears();
		var player = new PlayerProbe(hasVideo: false, page);
		var navigation = ShowAsRoot(page, rootPageType);
		await navigation.PushModalAsync(new ContentPage(), false);
		page.StartMedia = () =>
		{
			player.ReportState(MediaElementState.Opening);
			player.OpenVideo();
			player.ReportState(MediaElementState.Playing);
		};

		// Act
		await navigation.PopModalAsync(false);
		dispatcher.RunQueuedActions();

		// Assert
		Assert.Equal(MediaElementState.Playing, player.MediaElement.CurrentState);
		player.AssertUntouched();
	}

	[Fact]
	public async Task VideoThatOpensAfterTheUserCameBack_KeepsPlaying()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: false);
		var navigationPage = CreateNavigationPage(player.Page);
		AppWindow.Page = navigationPage;
		await navigationPage.PushAsync(new ContentPage(), false);
		await navigationPage.PopAsync(false);

		// Act
		player.OpenVideo();
		player.ReportState(MediaElementState.Playing);

		// Assert
		player.AssertUntouched();
	}

	[Fact]
	public async Task AudioThatOpensOnACoveredPage_KeepsPlaying()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: false);
		AppWindow.Page = CreateNavigationPage(player.Page);
		await player.Page.Navigation.PushAsync(new ContentPage(), false);

		// Act
		player.ReportState(MediaElementState.Opening);
		player.ReportState(MediaElementState.Playing);

		// Assert
		player.AssertUntouched();
	}

	[Fact]
	public async Task VideoThatTheAppPlaysOnACoveredPage_KeepsPlaying()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		AppWindow.Page = CreateNavigationPage(player.Page);
		await player.Page.Navigation.PushAsync(new ContentPage(), false);
		player.ReportState(MediaElementState.Paused);

		// Act
		player.MediaElement.Play();
		player.ReportState(MediaElementState.Playing);

		// Assert
		Assert.Equal(1, player.PauseCount);
	}

	// Without ShouldAutoPlay, the video opens paused
	[Fact]
	public async Task VideoThatOpenedPausedOnACoveredPage_KeepsPlayingWhenTheAppPlaysIt()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: false);
		AppWindow.Page = CreateNavigationPage(player.Page);
		await player.Page.Navigation.PushAsync(new ContentPage(), false);
		player.ReportState(MediaElementState.Opening);
		player.OpenVideo();
		player.ReportState(MediaElementState.Paused);

		// Act
		player.MediaElement.Play();
		player.ReportState(MediaElementState.Playing);

		// Assert
		player.AssertUntouched();
	}

	[Fact]
	public async Task PageThatIsShownAgain_NeitherResumesNorPausesItsVideo()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		var navigationPage = CreateNavigationPage(player.Page);
		AppWindow.Page = navigationPage;
		await navigationPage.PushAsync(new ContentPage(), false);

		// Act
		await navigationPage.PopAsync(false);
		player.ReportState(MediaElementState.Playing);

		// Assert
		Assert.Equal(0, player.PlayCount);
		Assert.Equal(1, player.PauseCount);
	}

	// On iOS and Mac Catalyst, .NET MAUI disconnects the handlers of a page when Shell switches to another flyout item
	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public void PausedVideoWhoseHandlerIsCreatedAgain_StaysPausedUnlessTheAppPlaysIt(bool isPlayedByTheApp, bool isHandlerCreatedBeforeThePageIsShown)
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: false);
		player.MediaElement.ShouldAutoPlay = true;
		var shell = CreateShellWithEveryLevel(player.Page);
		new ReloadingMediaElementHandler().Show(player.MediaElement);
		Assert.Equal(MediaElementState.Playing, player.MediaElement.CurrentState);

		// Act
		SetCurrentItem(shell, ShellLevel.Item, 1);
		player.MediaElement.Handler?.DisconnectHandler();

		// Assert
		Assert.Equal(MediaElementState.Paused, player.MediaElement.CurrentState);

		// Act
		if (isHandlerCreatedBeforeThePageIsShown)
		{
			new ReloadingMediaElementHandler().Show(player.MediaElement);
		}

		SetCurrentItem(shell, ShellLevel.Item, 0);
		if (isPlayedByTheApp)
		{
			player.MediaElement.Play();
		}

		if (!isHandlerCreatedBeforeThePageIsShown)
		{
			new ReloadingMediaElementHandler().Show(player.MediaElement);
		}

		// Assert
		Assert.Equal(isPlayedByTheApp ? MediaElementState.Playing : MediaElementState.Paused, player.MediaElement.CurrentState);
	}

	[Fact]
	public void PausedVideoThatTheUserPlaysAgain_PlaysWhenItsHandlerIsCreatedAgain()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: false);
		player.MediaElement.ShouldAutoPlay = true;
		var shell = CreateShellWithEveryLevel(player.Page);
		new ReloadingMediaElementHandler().Show(player.MediaElement);
		SetCurrentItem(shell, ShellLevel.Item, 1);
		SetCurrentItem(shell, ShellLevel.Item, 0);

		// Act
		player.ReportState(MediaElementState.Playing);
		player.MediaElement.Handler?.DisconnectHandler();
		new ReloadingMediaElementHandler().Show(player.MediaElement);

		// Assert
		Assert.Equal(MediaElementState.Playing, player.MediaElement.CurrentState);
	}

	[Fact]
	public void NextVideoSetBeforeTheHandlerIsCreatedAgain_Plays()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: false);
		player.MediaElement.ShouldAutoPlay = true;
		var shell = CreateShellWithEveryLevel(player.Page);
		new ReloadingMediaElementHandler().Show(player.MediaElement);
		SetCurrentItem(shell, ShellLevel.Item, 1);
		player.MediaElement.Handler?.DisconnectHandler();

		// Act
		SetCurrentItem(shell, ShellLevel.Item, 0);
		player.MediaElement.Source = MediaSource.FromUri("https://example.com/next.mp4");
		new ReloadingMediaElementHandler().Show(player.MediaElement);

		// Assert
		Assert.Equal(MediaElementState.Playing, player.MediaElement.CurrentState);
	}

	[Fact]
	public async Task PoppedVideoThatIsShownAgain_PlaysWhenItsHandlerIsCreatedAgain()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: false);
		player.MediaElement.ShouldAutoPlay = true;
		var navigation = ShowAsRoot(new ContentPage(), RootPageType.NavigationPage);
		await navigation.PushAsync(player.Page, false);
		new ReloadingMediaElementHandler().Show(player.MediaElement);
		await navigation.PushAsync(new ContentPage(), false);
		await navigation.PopToRootAsync(false);
		player.MediaElement.Handler?.DisconnectHandler();

		// Act
		await navigation.PushAsync(player.Page, false);
		new ReloadingMediaElementHandler().Show(player.MediaElement);

		// Assert
		Assert.Equal(MediaElementState.Playing, player.MediaElement.CurrentState);
	}

	[Fact]
	public async Task MediaElementThatMovedToAnotherPage_IgnoresItsPreviousPage()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		var otherTab = new ContentPage();
		AppWindow.Page = new TabbedPage { Children = { CreateNavigationPage(player.Page), otherTab } };
		var layout = Assert.IsType<Grid>(player.Page.Content);

		// Act
		player.Page.Content = null;
		otherTab.Content = layout;
		await player.Page.Navigation.PushAsync(new ContentPage(), false);

		// Assert
		player.AssertUntouched();
	}

	[Theory]
	[InlineData(RootPageType.NavigationPage)]
	[InlineData(RootPageType.Shell)]
	public async Task MediaElementRemovedFromItsPage_IsNotKeptAliveByThePage(RootPageType rootPageType)
	{
		// Arrange
		var page = new ContentPage();
		ShowAsRoot(page, rootPageType);
		var mediaElementReference = AddAndRemoveMediaElement(page);

		// Act
		for (var attempt = 0; attempt < 10 && mediaElementReference.IsAlive; attempt++)
		{
			await Task.Yield();
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}

		// Assert
		Assert.False(mediaElementReference.IsAlive);
		GC.KeepAlive(page);
	}

	[Fact]
	public async Task PageThatAShellRemovesAfterItLeftTheWindow_IsNotKeptAliveByTheShell()
	{
		// Arrange
		var shellContent = new ShellContent { Route = "player" };
		var shell = new Shell { Items = { new TabBar { Items = { shellContent } } } };
		var mediaElementReference = ShowMediaElement(shellContent, shell);

		// Act
		AppWindow.Page = new ContentPage();
		shellContent.Content = new ContentPage();

		for (var attempt = 0; attempt < 10 && mediaElementReference.IsAlive; attempt++)
		{
			await Task.Yield();
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}

		// Assert
		Assert.False(mediaElementReference.IsAlive);
		GC.KeepAlive(shell);
	}

	[Fact]
	public void ShellThatIsShownAgain_StillPausesVideoWhenTheAppSetsCurrentItem()
	{
		// Arrange
		var player = new PlayerProbe(hasVideo: true);
		var shell = CreateShellWithEveryLevel(player.Page);
		AppWindow.Page = new ContentPage();
		AppWindow.Page = shell;
		var pauseCountBeforeSwitch = player.PauseCount;

		// Act
		SetCurrentItem(shell, ShellLevel.Section, index: 1);

		// Assert
		Assert.Equal(pauseCountBeforeSwitch + 1, player.PauseCount);
	}

	[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
	static WeakReference ShowMediaElement(ShellContent shellContent, Shell shell)
	{
		var mediaElement = new MediaElement();
		shellContent.Content = new ContentPage { Content = mediaElement };
		AppWindow.Page = shell;
		return new WeakReference(mediaElement);
	}

	[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
	static WeakReference AddAndRemoveMediaElement(ContentPage page)
	{
		var mediaElement = new MediaElement();
		page.Content = new Grid { Children = { mediaElement } };
		page.Content = null;
		return new WeakReference(mediaElement);
	}

	static INavigation ShowAsRoot(ContentPage page, RootPageType rootPageType)
	{
		switch (rootPageType)
		{
			case RootPageType.Shell:
				CreateShell(page);
				break;

			case RootPageType.NavigationPage:
				AppWindow.Page = CreateNavigationPage(page);
				break;

			default:
				AppWindow.Page = page;
				break;
		}

		return page.Navigation;
	}

	static NavigationPage CreateNavigationPage(ContentPage root)
	{
		var navigationPage = new NavigationPage(root);
		CreateViewHandler<MockNavigationPageHandler>(navigationPage);
		return navigationPage;
	}

	static Shell CreateShell(params ContentPage[] tabs)
	{
		var tabBar = new TabBar();
		for (var index = 0; index < tabs.Length; index++)
		{
			tabBar.Items.Add(new Tab { Items = { new ShellContent { Route = $"tab{index}", Content = tabs[index] } } });
		}

		var shell = new Shell { Items = { tabBar } };
		AppWindow.Page = shell;
		return shell;
	}

	static Shell CreateShellWithEveryLevel(ContentPage firstPage, bool areOtherPagesCreated = true)
	{
		var firstTab = new Tab
		{
			Items =
			{
				new ShellContent { Route = "firstContent", Content = firstPage },
				CreateOtherContent("otherContent")
			}
		};
		var otherTab = new Tab { Items = { CreateOtherContent("otherTab") } };
		var otherItem = new FlyoutItem { Items = { CreateOtherContent("otherItem") } };

		var shell = new Shell { Items = { new TabBar { Items = { firstTab, otherTab } }, otherItem } };
		AppWindow.Page = shell;
		return shell;

		ShellContent CreateOtherContent(string route) => areOtherPagesCreated
			? new ShellContent { Route = route, Content = new ContentPage() }
			: new ShellContent { Route = route, ContentTemplate = new DataTemplate(static () => new ContentPage()) };
	}

	static void SetCurrentItem(Shell shell, ShellLevel level, int index)
	{
		var tabBar = shell.Items[0];

		switch (level)
		{
			case ShellLevel.Item:
				shell.CurrentItem = shell.Items[index];
				break;

			case ShellLevel.Section:
				tabBar.CurrentItem = tabBar.Items[index];
				break;

			default:
				tabBar.Items[0].CurrentItem = tabBar.Items[0].Items[index];
				break;
		}
	}

	static FlyoutPage CreateFlyoutPage(Page detail)
	{
		var flyoutPage = new FlyoutPage { Flyout = new ContentPage { Title = "Flyout" }, Detail = detail };
		AppWindow.Page = flyoutPage;
		return flyoutPage;
	}

	sealed class RadioPage : ContentPage;

	sealed class PageThatStartsMediaWhenItAppears : ContentPage
	{
		public Action? StartMedia { get; set; }

		protected override void OnAppearing()
		{
			base.OnAppearing();
			StartMedia?.Invoke();
		}
	}

	// Like the platforms, and unlike MockDispatcher, it runs an action only after the code that dispatched it
	sealed class QueuingDispatcher : IDispatcher, IDispatcherProvider
	{
		readonly Queue<Action> queuedActions = [];

		public bool IsDispatchRequired => false;

		public IDispatcher GetForCurrentThread() => this;

		public bool Dispatch(Action action)
		{
			queuedActions.Enqueue(action);
			return true;
		}

		public bool DispatchDelayed(TimeSpan delay, Action action) => Dispatch(action);

		public IDispatcherTimer CreateTimer() => throw new NotSupportedException();

		public void RunQueuedActions()
		{
			while (queuedActions.TryDequeue(out var runAction))
			{
				runAction();
			}
		}
	}

	// Like the handlers of the platforms, a new one loads the media again and plays it with ShouldAutoPlay, unless it is paused while it opens
	sealed class ReloadingMediaElementHandler() : ViewHandler<MediaElement, object>(propertyMapper, commandMapper)
	{
		static readonly PropertyMapper<MediaElement, ReloadingMediaElementHandler> propertyMapper = new()
		{
			[nameof(IMediaElement.Source)] = static (handler, mediaElement) =>
			{
				handler.isAutoPlayWithdrawn = false;
				((IMediaElement)mediaElement).CurrentStateChanged(MediaElementState.Opening);
			}
		};

		static readonly CommandMapper<MediaElement, ReloadingMediaElementHandler> commandMapper = new()
		{
			[nameof(MediaElement.PlayRequested)] = static (_, mediaElement, _) => ((IMediaElement)mediaElement).CurrentStateChanged(MediaElementState.Playing),
			[nameof(MediaElement.PauseRequested)] = static (handler, mediaElement, _) =>
			{
				handler.isAutoPlayWithdrawn = true;
				if (mediaElement.CurrentState is MediaElementState.Playing)
				{
					((IMediaElement)mediaElement).CurrentStateChanged(MediaElementState.Paused);
				}
			}
		};

		bool isAutoPlayWithdrawn;

		public void Show(MediaElement mediaElement)
		{
			mediaElement.Handler = this;
			((IMediaElement)mediaElement).MediaWidth = 1280;
			((IMediaElement)mediaElement).MediaHeight = 720;
			((IMediaElement)mediaElement).CurrentStateChanged(mediaElement.ShouldAutoPlay && !isAutoPlayWithdrawn ? MediaElementState.Playing : MediaElementState.Paused);
		}

		protected override object CreatePlatformView() => new();
	}

	sealed class PlayerProbe
	{
		public PlayerProbe(bool hasVideo, ContentPage? page = null)
		{
			MediaElement.PlayRequested += (_, _) => PlayCount++;
			MediaElement.PauseRequested += (_, _) => PauseCount++;
			MediaElement.StopRequested += (_, _) => StopCount++;
			MediaElement.ReturnToPageRequested += (_, _) =>
			{
				ReturnToPageCount++;
				ReportScreenState(MediaElementScreenState.Default);
			};
			Page = page ?? new ContentPage();
			Page.Content = new Grid { Children = { MediaElement } };

			if (hasVideo)
			{
				OpenVideo();
			}
		}

		public MediaElement MediaElement { get; } = new();

		public ContentPage Page { get; }

		public int PlayCount { get; private set; }

		public int PauseCount { get; private set; }

		public int StopCount { get; private set; }

		public int ReturnToPageCount { get; private set; }

		public void OpenVideo()
		{
			((IMediaElement)MediaElement).MediaWidth = 1280;
			((IMediaElement)MediaElement).MediaHeight = 720;
		}

		public void ReportState(MediaElementState state) => ((IMediaElement)MediaElement).CurrentStateChanged(state);

		public void ReportScreenState(MediaElementScreenState state) => ((IMediaElement)MediaElement).ReportFullScreenState(state);

		public void AssertUntouched()
		{
			Assert.Equal(0, PauseCount);
			Assert.Equal(0, StopCount);
			Assert.Equal(0, ReturnToPageCount);
		}
	}
}