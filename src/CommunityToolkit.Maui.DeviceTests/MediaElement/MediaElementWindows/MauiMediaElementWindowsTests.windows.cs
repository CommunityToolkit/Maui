using System.Runtime.CompilerServices;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.Primitives;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Controls.Primitives;
using Windows.Media.Playback;
using MediaPlayerElement = Microsoft.UI.Xaml.Controls.MediaPlayerElement;
using WinGrid = Microsoft.UI.Xaml.Controls.Grid;
using WinMediaSource = Windows.Media.Core.MediaSource;
using WinStyle = Microsoft.UI.Xaml.Style;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.MauiMediaElementWindows)]
[Collection(TestCollections.DisableParallelization)]
public partial class MauiMediaElementWindowsTests : WinMediaTestBase
{
	sealed record ViewFixture(WinMediaView View, MediaPlayerElement Element, MediaPlayer Player, Microsoft.UI.Xaml.Controls.MediaTransportControls StockControls);

	Task<ViewFixture> CreateViewAsync(bool releaseInCleanup = true) =>
		InvokeOnMainThreadAsync(() =>
		{
			var player = new MediaPlayer();
			var element = new MediaPlayerElement();
			element.SetMediaPlayer(player);
			var stockControls = element.TransportControls;
			var view = new WinMediaView(element);

			// A view whose Dispose(false) ran (the finalizer path) is disposed already: Dispose() then does nothing, so the cleanup releases the
			// player itself.
			if (releaseInCleanup)
			{
				RegisterCleanup(() =>
				{
					view.Dispose();
					ReleasePlayer(player, element);
				});
			}

			return new ViewFixture(view, element, player, stockControls);
		});

	[Fact]
	public async Task DisposingViewsWithoutASourceNeverAssignsTheSource()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		const int cycles = 5;

		// A few cycles suffice: the old code failed the first one deterministically. The view disposes its own player,
		// and a cleanup that paused it again would log a first-chance E_ABORT exception per cycle.
		for (var i = 0; i < cycles; i++)
		{
			var fixture = await CreateViewAsync(releaseInCleanup: false);
			await InvokeOnMainThreadAsync(() =>
			{
				var sourceChanges = 0;
				fixture.Player.SourceChanged += (_, _) => sourceChanges++;

				fixture.View.Dispose();

				Assert.Equal(0, sourceChanges);
			});
		}
	}

	// Leaves the view in the state of every view that was on screen with its controls enabled: OnTemplateLoaded has subscribed it to the
	// template's FullWindowButton.
	async Task ApplyTemplateAsync(MauiMediaElement view, MediaPlayerElement element)
	{
		await InvokeOnMainThreadAsync(() =>
		{
			view.Width = 320;
			view.Height = 180;
		});

		await HostAsync(view, async _ =>
		{
			element.AreTransportControlsEnabled = true;
			var controls = Assert.IsType<CustomTransportControls>(element.TransportControls);
			await AssertionExtensions.AssertEventually(() => controls.FullScreenButton.Name == "FullWindowButton", 5000, 50, "The FullWindowButton of the template was never found.");
		});
	}

	[Fact]
	public async Task ConstructorAddsThePlayerElementAsTheOnlyChild()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();

		var fixture = await CreateViewAsync();

		await InvokeOnMainThreadAsync(() => Assert.Same(fixture.Element, Assert.Single(fixture.View.Children)));
	}

	[Fact]
	public async Task ConstructorDisablesTheStockControlsAndInstallsTheConfiguredCustomControls()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();

		var fixture = await CreateViewAsync();

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.False(fixture.StockControls.IsEnabled);

			var controls = Assert.IsType<CustomTransportControls>(fixture.Element.TransportControls);
			Assert.True(controls.IsZoomButtonVisible);
			Assert.True(controls.IsZoomEnabled);
			Assert.True(controls.IsVolumeButtonVisible);
			Assert.True(controls.IsVolumeEnabled);
			Assert.True(controls.IsSeekBarVisible);
			Assert.True(controls.IsSeekEnabled);
			Assert.True(controls.IsEnabled);
			Assert.True(controls.IsRepeatButtonVisible);
			Assert.True(controls.IsRepeatEnabled);
			Assert.True(controls.IsNextTrackButtonVisible);
			Assert.True(controls.IsPreviousTrackButtonVisible);
			Assert.True(controls.IsFastForwardButtonVisible);
			Assert.True(controls.IsFastForwardEnabled);
			Assert.True(controls.IsFastRewindButtonVisible);
			Assert.True(controls.IsFastRewindEnabled);
			Assert.True(controls.IsPlaybackRateButtonVisible);
			Assert.True(controls.IsPlaybackRateEnabled);
			Assert.False(controls.IsCompact);
		});
	}

	[Fact]
	public async Task ConstructorMergesTheEmbeddedResourceDictionaryAndAppliesTheCustomStyle()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();

		var fixture = await CreateViewAsync();

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Single(fixture.View.Resources.MergedDictionaries);
			Assert.True(fixture.View.Resources.TryGetValue("customTransportcontrols", out var style));
			var customStyle = Assert.IsType<WinStyle>(style, exactMatch: false);

			Assert.Same(customStyle, fixture.Element.TransportControls.Style);
		});
	}

	// Closing is not asserted here: the next two tests do, behind probes that check on plain objects that this machine makes "closed"
	// observable at all.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task DisposeDetachesThePlayerFromTheElement(bool playerHasAMediaSource)
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateViewAsync();
		if (playerHasAMediaSource)
		{
			await InvokeOnMainThreadAsync(() => fixture.Player.Source = WinMediaSource.CreateFromUri(WinMediaAssets.VideoUri));
			Assert.IsType<WinMediaSource>(fixture.Player.Source);
		}
		else
		{
			Assert.Null(fixture.Player.Source);
		}

		await InvokeOnMainThreadAsync(() =>
		{
			fixture.View.Dispose();

			Assert.Null(fixture.Element.MediaPlayer);
		});
	}

	[Fact]
	public async Task DisposeClosesTheNativePlayer()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var notObservable = await WinMediaProbe.DisposedPlayerNotObservableReason;
		Skip.If(notObservable is not null, $"Whether a player was closed cannot be observed on this machine ({notObservable}).");
		var fixture = await CreateViewAsync();
		Assert.False(WinMediaClosed.IsClosed(() => fixture.Player.Volume), "Precondition: the live player answers.");

		await InvokeOnMainThreadAsync(() => fixture.View.Dispose());

		Assert.True(WinMediaClosed.IsClosed(() => fixture.Player.Volume), "The MediaPlayer still answers after the view was disposed.");
	}

	[Fact]
	public async Task DisposeClosesTheMediaSourceOfThePlayer()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var notObservable = await WinMediaProbe.DisposedMediaSourceNotObservableReason;
		Skip.If(notObservable is not null, $"Whether a MediaSource was closed cannot be observed on this machine ({notObservable}).");
		var fixture = await CreateViewAsync();
		var mediaSource = WinMediaSource.CreateFromUri(WinMediaAssets.VideoUri);
		await InvokeOnMainThreadAsync(() => fixture.Player.Source = mediaSource);
		Assert.False(WinMediaClosed.IsClosed(mediaSource), "Precondition: the live MediaSource is not closed.");

		await InvokeOnMainThreadAsync(() => fixture.View.Dispose());

		Assert.True(WinMediaClosed.IsClosed(mediaSource), "The MediaSource of the player was not closed when the view was disposed.");
	}

	[Fact]
	public async Task DisposeTwiceDoesNotThrow()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateViewAsync();

		// The second call must return at the isDisposed check: the player is gone, so Pause() on it would throw.
		await InvokeOnMainThreadAsync(() =>
		{
			fixture.View.Dispose();
			fixture.View.Dispose();
		});
	}

	[Fact]
	public async Task DisposeWithDisposingFalseKeepsThePlayer()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateViewAsync();

		// Finalizers must not touch other managed objects, so the finalizer path (Dispose(false)) must leave the player alone.
		await InvokeOnMainThreadAsync(() => fixture.View.CallDispose(false));

		await InvokeOnMainThreadAsync(() => Assert.NotNull(fixture.Element.MediaPlayer));
		Assert.Equal(1.0, fixture.Player.Volume, 3);
	}

	// The real finalizer runs Dispose(false) on a thread that is not the UI thread.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DisposeWithDisposingFalseFromAnotherThreadKeepsThePlayerAndDoesNotThrow(bool templateApplied)
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateViewAsync();
		if (templateApplied)
		{
			await ApplyTemplateAsync(fixture.View, fixture.Element);
		}

		var failure = await Record.ExceptionAsync(() => Task.Run(() => fixture.View.CallDispose(false)));

		Assert.Null(failure);
		await InvokeOnMainThreadAsync(() => Assert.NotNull(fixture.Element.MediaPlayer));
		Assert.Equal(1.0, fixture.Player.Volume, 3);
	}

	// A view whose handler was never disconnected is never disposed, only finalized. Here it was on screen, so its FullScreenButton is the template's
	// button, to which the toolkit subscribed.
	[Fact]
	public async Task FinalizerOfAViewWhoseTemplateWasAppliedCompletes()
	{
		await AssertTheFinalizerOfAnAbandonedViewCompletesAsync(templateApplied: true);
	}

	// The same for a view that was never on screen: its FullScreenButton is the placeholder AppBarButton. Removing a Click handler from a button
	// without a Click event source first creates one through the button's finalizable CsWinRT object reference (Microsoft.WinUI 1.8
	// ButtonBase.Click and IButtonBaseMethods.Get_Click2 read ThisPtr), which the finalizer thread can have finalized before the view: the
	// finalizer path (Dispose(false)) must not touch the button at all.
	[Fact]
	public async Task FinalizerOfAViewWhoseTemplateWasNeverAppliedCompletes()
	{
		await AssertTheFinalizerOfAnAbandonedViewCompletesAsync(templateApplied: false);
	}

	// Dispose(false) is first tried on a pool thread with a view in the same state: an exception in the real finalizer is not caught and ends the
	// whole run (as it would for users), so the test must fail before it abandons a view.
	async Task AssertTheFinalizerOfAnAbandonedViewCompletesAsync(bool templateApplied)
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var gate = await CreateViewAsync();
		if (templateApplied)
		{
			await ApplyTemplateAsync(gate.View, gate.Element);
		}

		var failure = await Record.ExceptionAsync(() => Task.Run(() => gate.View.CallDispose(false)));
		Assert.Null(failure);

		var completedBefore = WinMediaFinalizerProbeView.CompletedFinalizerPaths;
		var abandoned = await CreateAndAbandonAViewAsync(templateApplied);

		await AssertionExtensions.WaitForGC(abandoned);
		GC.WaitForPendingFinalizers();

		Assert.True(WinMediaFinalizerProbeView.CompletedFinalizerPaths > completedBefore, "The finalizer of the collected view did not complete Dispose(false).");
	}

	// Only a weak reference leaves this method, and it is not inlined, so nothing references the view when the collection starts. The player is
	// released with the view.
	[MethodImpl(MethodImplOptions.NoInlining)]
	async Task<WeakReference> CreateAndAbandonAViewAsync(bool templateApplied)
	{
		var (view, element) = await InvokeOnMainThreadAsync(() =>
		{
			var playerElement = new MediaPlayerElement { Width = 320, Height = 180 };
			playerElement.SetMediaPlayer(new MediaPlayer());
			return (new WinMediaFinalizerProbeView(playerElement) { Width = 320, Height = 180 }, playerElement);
		});

		if (templateApplied)
		{
			await ApplyTemplateAsync(view, element);
		}

		return new WeakReference(view);
	}

	[Fact]
	public async Task CurrentPageIsThePageOfTheFirstWindow()
	{
		SetupWindowsBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			using var scope = new WinMediaApplicationScope();
			var page = new ContentPage();
			var application = new WinMediaFakeApplication(() => new Window(page));
			application.AddWindow();

			Assert.Same(page, WinMediaView.GetCurrentPage());
		});
	}

	[Fact]
	public async Task CurrentPageWithoutApplicationThrowsInvalidOperationException()
	{
		SetupWindowsBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			using var scope = new WinMediaApplicationScope();
			Application.Current = null;

			var exception = Assert.Throws<InvalidOperationException>(() => WinMediaView.GetCurrentPage());

			Assert.Equal("Page cannot be null.", exception.Message);
		});
	}

	[Fact]
	public async Task CurrentPageOfAWindowWithoutPageThrowsInvalidOperationException()
	{
		SetupWindowsBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			using var scope = new WinMediaApplicationScope();
			var application = new WinMediaFakeApplication(() => new Window());
			application.AddWindow();

			var exception = Assert.Throws<InvalidOperationException>(() => WinMediaView.GetCurrentPage());

			Assert.Equal("Page cannot be null.", exception.Message);
		});
	}

	[Fact]
	public async Task CurrentPageOfAnApplicationWithoutWindowThrowsInvalidOperationException()
	{
		SetupWindowsBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			using var scope = new WinMediaApplicationScope();
			_ = new WinMediaFakeApplication();

			var exception = Assert.Throws<InvalidOperationException>(() => WinMediaView.GetCurrentPage());

			Assert.Equal("Page cannot be null.", exception.Message);
		});
	}

	// Only a button on screen can be pressed, and its element is then in a window. An element that never was has no window to put in full screen,
	// so the click does nothing. Catches: a fallback to another window (the foreground one, which can belong to another app and then throws a
	// COMException, or the app's last activated one) being put in full screen instead.
	[Fact]
	public async Task FullScreenClickOfAnElementThatWasNeverInAWindowDoesNothing()
	{
		SetupWindowsBuilder();
		var fixture = await CreateViewAsync();

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Null(fixture.View.XamlRoot);

			var failure = Record.Exception(() => WinMediaReflection.Invoke(fixture.View, "OnFullScreenButtonClick", null, null));

			Assert.Null(failure);
			Assert.False(WinMediaReflection.GetField<Popup>(fixture.View, "popup").IsOpen);
			Assert.Same(fixture.Element, Assert.Single(fixture.View.Children));
		});
	}

	sealed class FullScreenContext(WinMediaView view, MediaPlayerElement element, ContentPage page, AppWindow appWindow, Microsoft.UI.Xaml.Window platformWindow)
	{
		public WinMediaView View => view;

		public MediaPlayerElement Element => element;

		public ContentPage Page => page;

		public AppWindow AppWindow => appWindow;

		public Microsoft.UI.Xaml.Window PlatformWindow => platformWindow;

		public Popup Popup => WinMediaReflection.GetField<Popup>(view, "popup");

		public Popup PictureInPicturePopup => WinMediaReflection.GetField<Popup>(view, "pictureInPicturePopup");

		public IReadOnlyList<Popup> OpenPopups => Microsoft.UI.Xaml.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(element.XamlRoot);

		public CustomTransportControls Controls => Assert.IsType<CustomTransportControls>(element.TransportControls);

		// The element's window is a plain WinUI window, so no application window shows the element and MauiMediaElement falls back to the first window's
		// page (Application.Current.Windows.FirstOrDefault()?.Page): a fake application whose only window shows our page is current while the click runs.
		public void Click() => ClickWhileShowing(page);

		// The page that the application shows when the click runs, as after a navigation while the element was shown full screen
		public void ClickWhileShowing(Page currentPage)
		{
			using var scope = new WinMediaApplicationScope();
			var application = new WinMediaFakeApplication(() => new Window(currentPage));
			application.AddWindow();

			WinMediaReflection.Invoke(view, "OnFullScreenButtonClick", null, null);
		}

		public void ClickPictureInPicture()
		{
			using var scope = new WinMediaApplicationScope();
			var application = new WinMediaFakeApplication(() => new Window(page));
			application.AddWindow();

			WinMediaReflection.Invoke(view, "OnPictureInPictureButtonClick", null, null);
		}

		public void ClickWithTheElementInTheSecondWindow(Page firstWindowPage)
		{
			using var scope = new WinMediaApplicationScope();
			var windows = new Queue<Window>([new Window(firstWindowPage), new Window(page) { Handler = new PlatformWindowHandler(platformWindow) }]);
			var application = new WinMediaFakeApplication(windows.Dequeue);
			application.AddWindow();
			application.AddWindow();

			WinMediaReflection.Invoke(view, "OnFullScreenButtonClick", null, null);
		}

		public Task WaitForPresenterAsync(Func<AppWindowPresenterKind, bool> predicate, string message) =>
			AssertionExtensions.AssertEventually(() => predicate(appWindow.Presenter.Kind), 5000, 50, message);

		public Task WaitForTheElementInThePopupAsync(string message) =>
			AssertionExtensions.AssertEventually(() => view.Children.Count is 0 && Popup.IsOpen && Popup.Child is WinGrid popupGrid && popupGrid.Children.Contains(element), 5000, 50, message);

		public Task WaitForTheElementInTheViewAsync(string message) =>
			AssertionExtensions.AssertEventually(() => view.Children.Contains(element) && !Popup.IsOpen, 5000, 50, message);

		// Once the template is applied, OnTemplateLoaded has subscribed MauiMediaElement to the template's own FullWindowButton
		public async Task ShowTheFullWindowButtonAsync()
		{
			element.AreTransportControlsEnabled = true;
			await AssertionExtensions.AssertEventually(() => Controls.FullScreenButton.Name == "FullWindowButton", 5000, 50, "The FullWindowButton of the template was never found.");
		}

		public void AssertTheButtonOffersToEnterFullScreen(string when)
		{
			Assert.True(Controls.FullScreenButton.Icon is Microsoft.UI.Xaml.Controls.FontIcon { Glyph: "\uE740" }, $"{when}, the button does not show the full-window glyph: {DescribeButtonIcon()}.");
			AssertTheButtonIsDescribedAs(CustomTransportControls.LoadEnterFullScreenText(), when);
		}

		public void AssertTheButtonOffersToLeaveFullScreen(string when)
		{
			Assert.True(Controls.FullScreenButton.Icon is Microsoft.UI.Xaml.Controls.SymbolIcon { Symbol: Microsoft.UI.Xaml.Controls.Symbol.BackToWindow }, $"{when}, the button does not show BackToWindow: {DescribeButtonIcon()}.");
			AssertTheButtonIsDescribedAs(CustomTransportControls.LoadExitFullScreenText(), when);
		}

		// The name is what Narrator reads; the tooltip is what hovering shows (#3499)
		void AssertTheButtonIsDescribedAs(string description, string when)
		{
			var automationName = WinMediaAutomation.GetName(Controls.FullScreenButton);
			var toolTipText = WinMediaAutomation.GetToolTipText(Controls.FullScreenButton);
			Assert.True(automationName == description, $"{when}, assistive technology reads the button as '{automationName}', not '{description}'.");
			Assert.True(toolTipText == description, $"{when}, the button's tooltip is '{toolTipText ?? "(none)"}', not '{description}'.");
		}

		string DescribeButtonIcon() => Controls.FullScreenButton.Icon switch
		{
			Microsoft.UI.Xaml.Controls.FontIcon fontIcon => $"FontIcon {(int)fontIcon.Glyph.FirstOrDefault():X4}",
			Microsoft.UI.Xaml.Controls.SymbolIcon symbolIcon => $"SymbolIcon {symbolIcon.Symbol}",
			null => "no icon",
			var icon => icon.GetType().Name
		};
	}

	// The full-screen click finds the window that shows the element by the platform view of each window's handler, so the other members do nothing.
	sealed class PlatformWindowHandler(Microsoft.UI.Xaml.Window platformWindow) : IElementHandler
	{
		public object? PlatformView => platformWindow;

		public IElement? VirtualView { get; private set; }

		public IMauiContext? MauiContext => null;

		public void SetMauiContext(IMauiContext mauiContext)
		{
		}

		public void SetVirtualView(IElement view) => VirtualView = view;

		public void UpdateValue(string property)
		{
		}

		public void Invoke(string command, object? args = null)
		{
		}

		public void DisconnectHandler() => VirtualView = null;
	}

	async Task RunFullScreenScenarioAsync(Func<FullScreenContext, Task> scenario, double viewWidth = 320)
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateViewAsync();
		await InvokeOnMainThreadAsync(() =>
		{
			fixture.View.Width = viewWidth;
			fixture.View.Height = 180;
		});

		await HostAsync(fixture.View, async window =>
		{
			// MauiMediaElement toggles the window that hosts it, whichever window is in front, so the scenarios need not bring it to the front
			var appWindow = window.AppWindow;
			var context = new FullScreenContext(fixture.View, fixture.Element, new ContentPage(), appWindow, window);
			try
			{
				await scenario(context);
			}
			finally
			{
				appWindow.SetPresenter(AppWindowPresenterKind.Default);
				context.Popup.IsOpen = false;
				context.PictureInPicturePopup.IsOpen = false;
			}
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task FullScreenClickEntersFullScreenAndASecondClickRestoresTheViewAndTheNavigationBar(bool navigationBarVisible)
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			var windowedKind = context.AppWindow.Presenter.Kind;
			Assert.NotEqual(AppWindowPresenterKind.FullScreen, windowedKind);
			Shell.SetNavBarIsVisible(context.Page, navigationBarVisible);
			List<FullScreenStateChangedEventArgs> fullScreenStateChanges = [];
			context.View.FullScreenStateChanged += (_, e) => fullScreenStateChanges.Add(e);

			context.Click();

			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");
			var entered = Assert.Single(fullScreenStateChanges);
			Assert.Equal(MediaElementScreenState.Default, entered.PreviousState);
			Assert.Equal(MediaElementScreenState.FullScreen, entered.NewState);
			Assert.False(Shell.GetNavBarIsVisible(context.Page));
			Assert.Empty(context.View.Children);
			var popup = Assert.Single(context.OpenPopups);
			Assert.Contains(context.Element, Assert.IsType<WinGrid>(popup.Child).Children);
			var display = DeviceDisplay.Current.MainDisplayInfo;
			Assert.Equal(display.Width / display.Density, context.Element.Width, 1);
			Assert.Equal(display.Height / display.Density, context.Element.Height, 1);

			context.Click();

			await context.WaitForPresenterAsync(kind => kind == windowedKind, "The window did not leave full screen.");
			Assert.Equal(2, fullScreenStateChanges.Count);
			Assert.Equal(MediaElementScreenState.FullScreen, fullScreenStateChanges[1].PreviousState);
			Assert.Equal(MediaElementScreenState.Default, fullScreenStateChanges[1].NewState);
			Assert.Equal(navigationBarVisible, Shell.GetNavBarIsVisible(context.Page));
			Assert.Empty(context.OpenPopups);
			Assert.Same(context.Element, Assert.Single(context.View.Children));
			Assert.Equal(320, context.Element.Width);
			Assert.Equal(180, context.Element.Height);
		});
	}

	// The element is in the second window, so the first window, whose page CurrentPage returns, keeps its navigation bar.
	[Fact]
	public async Task FullScreenClickHidesTheNavigationBarOfThePageInTheElementsWindow()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			var windowedKind = context.AppWindow.Presenter.Kind;
			var firstWindowPage = new ContentPage();
			Shell.SetNavBarIsVisible(firstWindowPage, true);
			Shell.SetNavBarIsVisible(context.Page, true);

			context.ClickWithTheElementInTheSecondWindow(firstWindowPage);

			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");
			Assert.False(Shell.GetNavBarIsVisible(context.Page));
			Assert.True(Shell.GetNavBarIsVisible(firstWindowPage));

			context.ClickWithTheElementInTheSecondWindow(firstWindowPage);

			await context.WaitForPresenterAsync(kind => kind == windowedKind, "The window did not leave full screen.");
			Assert.True(Shell.GetNavBarIsVisible(context.Page));
			Assert.True(Shell.GetNavBarIsVisible(firstWindowPage));
		});
	}

	// A kiosk app, or an app with its own full-screen key, runs its window full screen: the button shows the element full screen in that window
	// and takes it back out, and the window stays full screen because the app chose it.
	// Catches: the click following the window instead of the element, which took the app out of full screen and left the element in the page.
	[Fact]
	public async Task FullScreenClickInAWindowTheAppMadeFullScreenMovesOnlyTheElement()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			Shell.SetNavBarIsVisible(context.Page, true);
			context.AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");
			List<FullScreenStateChangedEventArgs> fullScreenStateChanges = [];
			context.View.FullScreenStateChanged += (_, e) => fullScreenStateChanges.Add(e);

			context.Click();

			await context.WaitForTheElementInThePopupAsync("The click did not show the element full screen.");
			var entered = Assert.Single(fullScreenStateChanges);
			Assert.Equal(MediaElementScreenState.Default, entered.PreviousState);
			Assert.Equal(MediaElementScreenState.FullScreen, entered.NewState);
			Assert.Same(context.Popup, Assert.Single(context.OpenPopups));
			Assert.False(Shell.GetNavBarIsVisible(context.Page));
			Assert.Equal(AppWindowPresenterKind.FullScreen, context.AppWindow.Presenter.Kind);

			context.Click();

			await context.WaitForTheElementInTheViewAsync("The second click did not take the element out of full screen.");
			Assert.Equal(2, fullScreenStateChanges.Count);
			Assert.Equal(MediaElementScreenState.FullScreen, fullScreenStateChanges[1].PreviousState);
			Assert.Equal(MediaElementScreenState.Default, fullScreenStateChanges[1].NewState);
			Assert.Empty(context.OpenPopups);
			Assert.True(Shell.GetNavBarIsVisible(context.Page));
			Assert.Equal(AppWindowPresenterKind.FullScreen, context.AppWindow.Presenter.Kind);
		});
	}

	// The app can take its window out of full screen itself (its own Escape key) while the element is shown full screen: one click then takes the
	// element out too, and the window stays as the app put it.
	// Catches: the click following the window instead of the element, which put the window back in full screen and needed a second click.
	[Fact]
	public async Task FullScreenClickAfterTheAppRestoredTheWindowTakesTheElementOutOfFullScreen()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			var windowedKind = context.AppWindow.Presenter.Kind;
			Shell.SetNavBarIsVisible(context.Page, true);
			context.Click();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");
			context.AppWindow.SetPresenter(AppWindowPresenterKind.Default);
			await context.WaitForPresenterAsync(kind => kind == windowedKind, "The window did not leave full screen.");
			List<FullScreenStateChangedEventArgs> fullScreenStateChanges = [];
			context.View.FullScreenStateChanged += (_, e) => fullScreenStateChanges.Add(e);

			context.Click();

			await context.WaitForTheElementInTheViewAsync("One click did not take the element out of full screen.");
			var left = Assert.Single(fullScreenStateChanges);
			Assert.Equal(MediaElementScreenState.FullScreen, left.PreviousState);
			Assert.Equal(MediaElementScreenState.Default, left.NewState);
			Assert.Empty(context.OpenPopups);
			Assert.True(Shell.GetNavBarIsVisible(context.Page));
			Assert.Equal(windowedKind, context.AppWindow.Presenter.Kind);
		});
	}

	// The app can apply its own presenter while the element is shown full screen, here a mini player (a compact overlay window): one click takes
	// the element out of full screen, and the window stays the app's mini player.
	// Catches: leaving full screen restoring the presenter the button saved when the window is no longer full screen, which replaced the app's
	// presenter with the window's earlier one.
	[Fact]
	public async Task FullScreenClickKeepsThePresenterTheAppAppliedWhileTheElementWasShownFullScreen()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			Assert.NotEqual(AppWindowPresenterKind.CompactOverlay, context.AppWindow.Presenter.Kind);
			Shell.SetNavBarIsVisible(context.Page, true);
			context.Click();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");
			var appPresenter = CompactOverlayPresenter.Create();
			appPresenter.InitialSize = CompactOverlaySize.Large;
			context.AppWindow.SetPresenter(appPresenter);
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not become a compact overlay.");

			context.Click();

			await context.WaitForTheElementInTheViewAsync("One click did not take the element out of full screen.");
			Assert.Empty(context.OpenPopups);
			Assert.True(Shell.GetNavBarIsVisible(context.Page));
			var keptPresenter = Assert.IsType<CompactOverlayPresenter>(context.AppWindow.Presenter);
			Assert.Equal(CompactOverlaySize.Large, keptPresenter.InitialSize);
		});
	}

	// A mini player (a compact overlay window) can show its video full screen too, and must be the same mini player again afterwards.
	// Catches: leaving full screen always setting the default presenter, whatever presenter the window had, and restoring only the presenter's
	// kind, which applies a compact overlay with the default size.
	[Fact]
	public async Task FullScreenClickRestoresTheCompactOverlayPresenterTheWindowHadBefore()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			var appPresenter = CompactOverlayPresenter.Create();
			appPresenter.InitialSize = CompactOverlaySize.Large;
			context.AppWindow.SetPresenter(appPresenter);
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not become a compact overlay.");

			context.Click();

			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");

			context.Click();

			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "Leaving full screen did not make the window a compact overlay again.");
			var restoredPresenter = Assert.IsType<CompactOverlayPresenter>(context.AppWindow.Presenter);
			Assert.Equal(CompactOverlaySize.Large, restoredPresenter.InitialSize);
			Assert.Same(context.Element, Assert.Single(context.View.Children));
		});
	}

	// An app can apply its own presenter to its window, here one that the user cannot resize or maximize: once the element leaves full screen,
	// the window must have that presenter again, with its settings.
	// Catches: restoring only the presenter's kind, which applies the window's default presenter and drops the app's settings.
	[Fact]
	public async Task FullScreenClickRestoresThePresenterTheAppAppliedWithItsSettings()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			var appPresenter = OverlappedPresenter.Create();
			appPresenter.IsResizable = false;
			appPresenter.IsMaximizable = false;
			context.AppWindow.SetPresenter(appPresenter);
			var appliedPresenter = Assert.IsType<OverlappedPresenter>(context.AppWindow.Presenter);
			Assert.False(appliedPresenter.IsResizable, "The app's presenter was not applied.");

			context.Click();

			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");

			context.Click();

			await context.WaitForTheElementInTheViewAsync("The second click did not take the element out of full screen.");
			var restoredPresenter = Assert.IsType<OverlappedPresenter>(context.AppWindow.Presenter);
			Assert.False(restoredPresenter.IsResizable, "Leaving full screen did not restore the app's presenter: the window is resizable again.");
			Assert.False(restoredPresenter.IsMaximizable, "Leaving full screen did not restore the app's presenter: the window can be maximized again.");
		});
	}

	[Fact]
	public async Task ClickingTheFullWindowButtonOfTheTemplateTogglesFullScreen()
	{
		await RunFullScreenScenarioAsync(context => RunAgainstTheRunnerPageAsync(async (runnerPage, runnerNavigationBarVisible) =>
		{
			var windowedKind = context.AppWindow.Presenter.Kind;
			var controls = Assert.IsType<CustomTransportControls>(context.Element.TransportControls);

			// Once the template is applied, OnTemplateLoaded has subscribed MauiMediaElement to the template's own FullWindowButton.
			context.Element.AreTransportControlsEnabled = true;
			await AssertionExtensions.AssertEventually(() => controls.FullScreenButton.Name == "FullWindowButton", 5000, 50, "The FullWindowButton of the template was never found.");

			WinMediaAutomation.Invoke(controls.FullScreenButton);
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "Clicking the FullWindowButton did not enter full screen.");
			Assert.False(Shell.GetNavBarIsVisible(runnerPage));

			WinMediaAutomation.Invoke(controls.FullScreenButton);
			await context.WaitForPresenterAsync(kind => kind == windowedKind, "Clicking the FullWindowButton again did not leave full screen.");
			Assert.Equal(runnerNavigationBarVisible, Shell.GetNavBarIsVisible(runnerPage));
		}));
	}

	// A press of the element's own full-screen button from the keyboard or assistive technology does not bring its window to the front first, so
	// another window of the app (here the runner's) can be in front of it. The press must still toggle the window that hosts the element.
	[Fact]
	public async Task FullScreenButtonTogglesTheWindowThatHostsTheElement()
	{
		await RunFullScreenScenarioAsync(context => RunAgainstTheRunnerPageAsync(async (_, _) =>
		{
			var controls = Assert.IsType<CustomTransportControls>(context.Element.TransportControls);
			context.Element.AreTransportControlsEnabled = true;
			await AssertionExtensions.AssertEventually(() => controls.FullScreenButton.Name == "FullWindowButton", 5000, 50, "The FullWindowButton of the template was never found.");

			var runnerHandle = WinMediaWindowing.GetHandle(TestWindow.PlatformWindow);
			if (!await WinMediaWindowing.TryBringToForegroundAsync(runnerHandle))
			{
				throw new SkipException($"Windows did not bring the runner's window to the foreground, so the element's window cannot be put behind another window of the app: {WinMediaWindowing.DescribeForegroundWindow()}.");
			}

			var runnerAppWindow = AppWindow.GetFromWindowId(Microsoft.UI.Win32Interop.GetWindowIdFromWindow(runnerHandle));
			var runnerKind = runnerAppWindow.Presenter.Kind;
			Assert.NotEqual(AppWindowPresenterKind.FullScreen, runnerKind);
			try
			{
				WinMediaAutomation.Invoke(controls.FullScreenButton);

				await AssertionExtensions.AssertEventually(
					() => context.AppWindow.Presenter.Kind is AppWindowPresenterKind.FullScreen || runnerAppWindow.Presenter.Kind is AppWindowPresenterKind.FullScreen,
					5000, 50, "The click made no window full screen.");

				Assert.Equal(AppWindowPresenterKind.FullScreen, context.AppWindow.Presenter.Kind);
				Assert.Equal(runnerKind, runnerAppWindow.Presenter.Kind);
			}
			finally
			{
				runnerAppWindow.SetPresenter(runnerKind);
			}
		}));
	}

	// The app can take its window out of full screen itself (its own Escape key) while the element stays shown full screen in its popup. The
	// button must keep offering to leave full screen, and one click must take the element out and leave the window as the app put it.
	// Catches: the button flipping its icon on every click, the click following the window, which put the window back in full screen, and a
	// name or tooltip that does not follow the icon.
	[Fact]
	public async Task FullScreenButtonOffersToLeaveFullScreenWhileTheElementIsShownFullScreen()
	{
		await RunFullScreenScenarioAsync(context => RunAgainstTheRunnerPageAsync(async (_, _) =>
		{
			var windowedKind = context.AppWindow.Presenter.Kind;
			await context.ShowTheFullWindowButtonAsync();
			context.AssertTheButtonOffersToEnterFullScreen("Before the first click");

			WinMediaAutomation.Invoke(context.Controls.FullScreenButton);
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "Clicking the FullWindowButton did not enter full screen.");
			context.AssertTheButtonOffersToLeaveFullScreen("Once the element is shown full screen");

			context.AppWindow.SetPresenter(AppWindowPresenterKind.Default);
			await context.WaitForPresenterAsync(kind => kind == windowedKind, "The window did not leave full screen.");
			context.AssertTheButtonOffersToLeaveFullScreen("Once the app took the window out of full screen");

			WinMediaAutomation.Invoke(context.Controls.FullScreenButton);
			await context.WaitForTheElementInTheViewAsync("One click of the FullWindowButton did not take the element out of full screen.");
			Assert.Empty(context.OpenPopups);
			Assert.Equal(windowedKind, context.AppWindow.Presenter.Kind);
			context.AssertTheButtonOffersToEnterFullScreen("Once the element left full screen");
		}));
	}

	// A kiosk app, or an app with its own full-screen key, runs its window full screen while the element is in the page. The button must offer
	// to show the element full screen, do it without touching the window, and then offer to leave.
	// Catches: the click following the window, which took the app out of full screen and left the element in the page, and a name or tooltip
	// that does not follow the icon.
	[Fact]
	public async Task FullScreenButtonShowsTheElementFullScreenInAWindowTheAppMadeFullScreen()
	{
		await RunFullScreenScenarioAsync(context => RunAgainstTheRunnerPageAsync(async (_, _) =>
		{
			await context.ShowTheFullWindowButtonAsync();
			context.AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");
			context.AssertTheButtonOffersToEnterFullScreen("While the app shows its window full screen");

			WinMediaAutomation.Invoke(context.Controls.FullScreenButton);
			await context.WaitForTheElementInThePopupAsync("Clicking the FullWindowButton did not show the element full screen.");
			Assert.Equal(AppWindowPresenterKind.FullScreen, context.AppWindow.Presenter.Kind);
			context.AssertTheButtonOffersToLeaveFullScreen("Once the element is shown full screen");

			WinMediaAutomation.Invoke(context.Controls.FullScreenButton);
			await context.WaitForTheElementInTheViewAsync("Clicking the FullWindowButton again did not take the element out of full screen.");
			Assert.Equal(AppWindowPresenterKind.FullScreen, context.AppWindow.Presenter.Kind);
			context.AssertTheButtonOffersToEnterFullScreen("Once the element left full screen");
		}));
	}

	// Another page can be current when the element leaves full screen (the app navigated while the element was shown full screen).
	// Catches: the navigation bar coming back on the page that is current then, while the page it was hidden on keeps it hidden.
	[Fact]
	public async Task LeavingFullScreenBringsTheNavigationBarBackOnThePageItWasHiddenOn()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			var windowedKind = context.AppWindow.Presenter.Kind;
			var laterPage = new ContentPage();
			Shell.SetNavBarIsVisible(context.Page, true);
			Shell.SetNavBarIsVisible(laterPage, false);

			context.Click();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");

			context.ClickWhileShowing(laterPage);

			await context.WaitForPresenterAsync(kind => kind == windowedKind, "The window did not leave full screen.");
			Assert.True(Shell.GetNavBarIsVisible(context.Page), "The page the navigation bar was hidden on did not get it back.");
			Assert.False(Shell.GetNavBarIsVisible(laterPage), "The page that was current when the element left full screen got a navigation bar it did not have.");
		});
	}

	// The handler disposes the element when it disconnects, for example when the app pops the page while the element is shown full screen. The
	// full-screen button is gone with it. Catches: the window staying in full screen with the popup over a disposed player and the navigation bar
	// hidden, which only closing the window could undo.
	[Fact]
	public async Task DisposingTheElementWhileShownFullScreenLeavesFullScreenAndBringsTheNavigationBarBack()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			var windowedKind = context.AppWindow.Presenter.Kind;
			Shell.SetNavBarIsVisible(context.Page, true);
			context.Click();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");
			Assert.Single(context.OpenPopups);

			context.View.Dispose();

			await context.WaitForPresenterAsync(kind => kind == windowedKind, "Disposing the element left the window in full screen.");
			Assert.Empty(context.OpenPopups);
			Assert.True(Shell.GetNavBarIsVisible(context.Page), "Disposing the element left the navigation bar hidden.");
		});
	}

	// A kiosk app runs its window full screen and pops the page while the element is shown full screen: Dispose takes the element out the way the
	// button does, and the window stays full screen because the app chose it.
	// Catches: Dispose setting the default presenter whenever the window is full screen, which took the kiosk app out of full screen.
	[Fact]
	public async Task DisposingTheElementWhileShownFullScreenKeepsAWindowTheAppMadeFullScreen()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			context.AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");
			context.Click();
			await context.WaitForTheElementInThePopupAsync("The click did not show the element full screen.");

			context.View.Dispose();

			Assert.Empty(context.OpenPopups);
			Assert.Equal(AppWindowPresenterKind.FullScreen, context.AppWindow.Presenter.Kind);
		});
	}

	// A mini player (a compact overlay window) shows its video full screen and the app pops the page: Dispose puts back the same mini player.
	// Catches: Dispose setting the default presenter, which turned the mini player into an ordinary window.
	[Fact]
	public async Task DisposingTheElementWhileShownFullScreenRestoresTheCompactOverlayPresenterTheWindowHadBefore()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			var appPresenter = CompactOverlayPresenter.Create();
			appPresenter.InitialSize = CompactOverlaySize.Large;
			context.AppWindow.SetPresenter(appPresenter);
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not become a compact overlay.");
			context.Click();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");

			context.View.Dispose();

			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "Disposing the element did not make the window a compact overlay again.");
			Assert.Empty(context.OpenPopups);
			var restoredPresenter = Assert.IsType<CompactOverlayPresenter>(context.AppWindow.Presenter);
			Assert.Equal(CompactOverlaySize.Large, restoredPresenter.InitialSize);
		});
	}

	// The handler never disposes an element that is still in the tree: a page pop disconnects it once the page has unloaded, so the handler
	// disposes at once, and an app that disconnects it while the page is shown gets it disposed from Unloaded. Catches: Dispose no longer finding
	// the window of an element that left the tree, which leaves the window stuck in full screen.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DisposingTheElementAfterItLeftTheTreeWhileShownFullScreenLeavesFullScreen(bool isDisposedFromUnloaded)
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			var windowedKind = context.AppWindow.Presenter.Kind;
			var hostedContent = context.PlatformWindow.Content;
			Shell.SetNavBarIsVisible(context.Page, true);
			context.Click();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");

			var didUnloadedHandlerDispose = false;
			void DisposeOnUnloaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
			{
				context.View.Unloaded -= DisposeOnUnloaded;
				context.View.Dispose();
				didUnloadedHandlerDispose = true;
			}

			if (isDisposedFromUnloaded)
			{
				context.View.Unloaded += DisposeOnUnloaded;
			}

			try
			{
				context.PlatformWindow.Content = new WinGrid();
				await AssertionExtensions.AssertEventually(() => !context.View.IsLoaded, 5000, 50, "The element is still loaded after it left the tree.");

				if (isDisposedFromUnloaded)
				{
					await AssertionExtensions.AssertEventually(() => didUnloadedHandlerDispose, 5000, 50, "The Unloaded event of the element never fired.");
				}
				else
				{
					context.View.Dispose();
				}

				await context.WaitForPresenterAsync(kind => kind == windowedKind, "Disposing the element after it left the tree left the window in full screen.");
				Assert.Empty(context.OpenPopups);
				Assert.True(Shell.GetNavBarIsVisible(context.Page), "Disposing the element after it left the tree left the navigation bar hidden.");
			}
			finally
			{
				context.View.Unloaded -= DisposeOnUnloaded;
				context.PlatformWindow.Content = hostedContent;
			}
		});
	}

	// The app can give the window another presenter while the element is shown full screen (a CompactOverlay mini player), and then pop the page.
	// Catches: Dispose replacing the app's presenter, or leaving the popup open and the navigation bar hidden because the window is no longer
	// full screen.
	[Fact]
	public async Task DisposingTheElementAfterTheWindowLeftFullScreenWithoutTheButtonKeepsThePresenterAndBringsTheNavigationBarBack()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			Shell.SetNavBarIsVisible(context.Page, true);
			context.Click();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");
			context.AppWindow.SetPresenter(AppWindowPresenterKind.CompactOverlay);
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not take the CompactOverlay presenter.");

			context.View.Dispose();

			Assert.Equal(AppWindowPresenterKind.CompactOverlay, context.AppWindow.Presenter.Kind);
			Assert.Empty(context.OpenPopups);
			Assert.True(Shell.GetNavBarIsVisible(context.Page), "Disposing the element left the navigation bar hidden.");
		});
	}

	// Shell shows the first navigation-bar value set on the page or its parents (an app can hide it for every page on its Shell), while
	// Shell.GetNavBarIsVisible reads only the page's own value. Catches: the page getting a value of its own after full screen, so that the
	// navigation bar the Shell hid comes back on it.
	[Fact]
	public async Task LeavingFullScreenLeavesNoNavigationBarValueOnAPageThatHadNone()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			var windowedKind = context.AppWindow.Presenter.Kind;
			Assert.False(context.Page.IsSet(Shell.NavBarIsVisibleProperty));

			context.Click();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");
			Assert.False(Shell.GetNavBarIsVisible(context.Page));

			context.Click();

			await context.WaitForPresenterAsync(kind => kind == windowedKind, "The window did not leave full screen.");
			Assert.False(context.Page.IsSet(Shell.NavBarIsVisibleProperty), "Leaving full screen gave the page a navigation-bar value of its own.");
		});
	}

	// Catches: Dispose taking the window out of a full screen that the app started, not the element.
	[Fact]
	public async Task DisposingTheElementKeepsAFullScreenItDidNotStart()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			context.AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");

			context.View.Dispose();

			Assert.Equal(AppWindowPresenterKind.FullScreen, context.AppWindow.Presenter.Kind);
			Assert.Empty(context.OpenPopups);
		});
	}

	// The app can dispose the element after its window closed: the Sample's multiple-windows page disconnects the handler, then closes the
	// window. Catches: Dispose throwing while it reads or resets the presenter of a window that no longer exists.
	[Fact]
	public async Task DisposingTheElementAfterItsFullScreenWindowClosedDoesNotThrow()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateViewAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var window = new Microsoft.UI.Xaml.Window { Content = fixture.View };
			var isClosed = false;
			window.Closed += (_, _) => isClosed = true;
			try
			{
				window.Activate();
				await AssertionExtensions.AssertEventually(() => fixture.View.IsLoaded, 5000, 50, "The element was never loaded in its window.");

				using (new WinMediaApplicationScope())
				{
					new WinMediaFakeApplication(() => new Window(new ContentPage())).AddWindow();
					WinMediaReflection.Invoke(fixture.View, "OnFullScreenButtonClick", null, null);
				}

				Assert.True(WinMediaReflection.GetField<Popup>(fixture.View, "popup").IsOpen, "The click did not show the element full screen.");

				window.Close();
				await AssertionExtensions.AssertEventually(() => isClosed, 5000, 50, "The window did not close.");

				var failure = Record.Exception(fixture.View.Dispose);

				Assert.Null(failure);
				Assert.False(WinMediaReflection.GetField<Popup>(fixture.View, "popup").IsOpen);
			}
			finally
			{
				if (!isClosed)
				{
					window.Close();
				}
			}
		});
	}
}