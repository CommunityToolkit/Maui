#pragma warning disable CS0618 // ListView and ViewCell are obsolete, but Expander still supports them in a ListView
using System.Reflection;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Handlers;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using LayoutPanel = Microsoft.Maui.Platform.LayoutPanel;
using WControl = Microsoft.UI.Xaml.Controls.Control;
using WDependencyObject = Microsoft.UI.Xaml.DependencyObject;
using WFocusState = Microsoft.UI.Xaml.FocusState;
using WFrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using WGrid = Microsoft.UI.Xaml.Controls.Grid;
using WGridView = Microsoft.UI.Xaml.Controls.GridView;
using WGridViewItem = Microsoft.UI.Xaml.Controls.GridViewItem;
using WListView = Microsoft.UI.Xaml.Controls.ListView;
using WListViewBase = Microsoft.UI.Xaml.Controls.ListViewBase;
using WListViewItem = Microsoft.UI.Xaml.Controls.ListViewItem;
using WPoint = Windows.Foundation.Point;
using WThickness = Microsoft.UI.Xaml.Thickness;
using WVisibility = Microsoft.UI.Xaml.Visibility;
using WVisualTreeHelper = Microsoft.UI.Xaml.Media.VisualTreeHelper;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class ExpanderTests
{
	const double collectionViewWidth = 400;
	const double collectionViewHeight = 400;
	const double collapsedItemHeight = headerHeight;
	const double expandedItemHeight = headerHeight + contentHeight;
	const double heightTolerance = 1;

	static readonly TimeSpan windowsLayoutTimeout = TimeSpan.FromSeconds(5);

	static bool IsPlatformViewVisible(IView view) => ((WFrameworkElement)view.Handler!.PlatformView!).Visibility == WVisibility.Visible;

	static ExpanderLayoutPanel GetLayoutPanel(Expander expander) => Assert.IsType<ExpanderLayoutPanel>(((ContentView)expander).Content?.Handler?.PlatformView);

	static AutomationPeer GetAutomationPeer(Expander expander) =>
		FrameworkElementAutomationPeer.CreatePeerForElement(GetLayoutPanel(expander)) ?? throw new InvalidOperationException("The layout of the Expander has no automation peer.");

	static IExpandCollapseProvider GetExpandCollapseProvider(AutomationPeer peer) => Assert.IsType<IExpandCollapseProvider>(peer.GetPattern(PatternInterface.ExpandCollapse), exactMatch: false);

	static IInvokeProvider GetInvokeProvider(AutomationPeer peer) => Assert.IsType<IInvokeProvider>(peer.GetPattern(PatternInterface.Invoke), exactMatch: false);

	static double GetRowHeight(ListView listView, int row) => GetListViewItem(listView, row)?.ActualHeight ?? 0;

	static double GetRowTop(ListView listView, int row) =>
		GetListViewItem(listView, row) is WListViewItem container ? GetTop(container, GetNativeListView(listView)) : 0;

	static WListView GetNativeListView(ListView listView) => Assert.IsType<WListView>(listView.Handler!.PlatformView, exactMatch: false);

	static WListViewItem? GetListViewItem(ListView listView, int row) => GetNativeListView(listView).ContainerFromIndex(row) as WListViewItem;

	static double GetTop(WFrameworkElement element, WFrameworkElement relativeTo) =>
		element.TransformToVisual(relativeTo).TransformPoint(new WPoint(0, 0)).Y;

	[Fact]
	public async Task HeaderTapInsideAListViewAsksTheCellOfTheTappedExpanderToUpdateItsSize()
	{
		SetupBuilder();
		var listView = CreateListView(itemCount: 3);

		await AttachAndRun(new ContentPage { Content = listView }, async _ =>
		{
			await AssertionExtensions.AssertEventually(() => GetRowHeight(listView, 1) > 0, timeout: 5000, message: "The ListView never realized its rows.");
			var tappedExpander = GetExpander(listView, 1);
			var tappedCell = Assert.IsType<Cell>(tappedExpander.Parent, exactMatch: false);
			var otherCell = Assert.IsType<Cell>(GetExpander(listView, 0).Parent, exactMatch: false);
			var tappedCellRequests = new TaskCompletionSource();
			var otherCellRequests = 0;
			tappedCell.ForceUpdateSizeRequested += (_, _) => tappedCellRequests.TrySetResult();
			otherCell.ForceUpdateSizeRequested += (_, _) => otherCellRequests++;

			tappedExpander.HandleHeaderTap(new TappedEventArgs(null));

			// Cell.ForceUpdateSize raises the event after its own 16 ms delay.
			await tappedCellRequests.Task.WaitAsync(windowsLayoutTimeout);
			Assert.Equal(0, otherCellRequests);
		});
	}

	[Theory]
	[InlineData(0)]
	[InlineData(3)]
	public async Task HeaderTapInACollectionViewGrowsTheTappedItemAndShrinksItBack(int tappedItem)
	{
		// Arrange
		SetupBuilder();
		const int itemCount = 4;

		// Act
		var (collectionView, expanders) = CreateCollectionView(new LinearItemsLayout(ItemsLayoutOrientation.Vertical), itemCount);

		await AttachAndRun(collectionView, async handler =>
		{
			var native = Assert.IsType<WListView>(handler.PlatformView, exactMatch: false);

			// Assert
			await WaitForRealizedItemsAsync(native, expanders, itemCount);

			// Arrange
			var expander = GetExpanderOfItem(native, expanders, tappedItem);

			// Act
			expander.HandleHeaderTap(new TappedEventArgs(null));

			// Assert
			Assert.True(expander.IsExpanded);
			await WaitForItemHeightsAsync(native, itemCount, index => index == tappedItem ? expandedItemHeight : collapsedItemHeight);
			AssertItemsAreStackedWithoutGaps(native, itemCount);

			// Act
			expander.HandleHeaderTap(new TappedEventArgs(null));

			// Assert
			Assert.False(expander.IsExpanded);
			await WaitForItemHeightsAsync(native, itemCount, _ => collapsedItemHeight);
			AssertItemsAreStackedWithoutGaps(native, itemCount);
		});
	}

	[Theory]
	[InlineData(-1.0)]
	[InlineData(100000.0)]
	public async Task HeaderTapAtAnyPositionInACollectionViewGrowsTheItemOfTheTappedExpander(double tapY)
	{
		// Arrange
		SetupBuilder();

		// Act
		var (collectionView, expanders) = CreateCollectionView(new LinearItemsLayout(ItemsLayoutOrientation.Vertical), itemCount: 3);

		await AttachAndRun(collectionView, async handler =>
		{
			var native = Assert.IsType<WListView>(handler.PlatformView, exactMatch: false);

			// Assert
			await WaitForRealizedItemsAsync(native, expanders, 3);

			// Act
			GetExpanderOfItem(native, expanders, 1).HandleHeaderTap(new PositionedTappedEventArgs(new Point(10, tapY)));

			// Assert
			await WaitForItemHeightsAsync(native, 3, index => index == 1 ? expandedItemHeight : collapsedItemHeight);
		});
	}

	[Fact]
	public async Task HeaderTapWithoutAPositionInACollectionViewGrowsTheItemOfTheTappedExpander()
	{
		// Arrange
		SetupBuilder();

		// Act
		var (collectionView, expanders) = CreateCollectionView(new LinearItemsLayout(ItemsLayoutOrientation.Vertical), itemCount: 3);

		await AttachAndRun(collectionView, async handler =>
		{
			var native = Assert.IsType<WListView>(handler.PlatformView, exactMatch: false);

			// Assert
			await WaitForRealizedItemsAsync(native, expanders, 3);

			// Arrange
			var args = new TappedEventArgs(null);

			// Act
			// Assert
			Assert.Null(args.GetPosition(collectionView));

			// Act
			GetExpanderOfItem(native, expanders, 1).HandleHeaderTap(args);

			// Assert
			await WaitForItemHeightsAsync(native, 3, index => index == 1 ? expandedItemHeight : collapsedItemHeight);
		});
	}

	[Fact]
	public async Task HeaderTapInACollectionViewOfManyItemsGrowsTheTappedItemWhileTheOthersAreNotRealized()
	{
		// Arrange
		SetupBuilder();
		const int itemCount = 200;

		// Act
		var (collectionView, expanders) = CreateCollectionView(new LinearItemsLayout(ItemsLayoutOrientation.Vertical), itemCount);

		await AttachAndRun(collectionView, async handler =>
		{
			var native = Assert.IsType<WListView>(handler.PlatformView, exactMatch: false);

			// Assert
			await WaitForRealizedItemsAsync(native, expanders, 3);
			Assert.Equal(itemCount, native.Items.Count);
			Assert.Null(native.ContainerFromIndex(itemCount - 1));

			// Arrange
			var exception = Record.Exception(() => GetExpanderOfItem(native, expanders, 0).HandleHeaderTap(new TappedEventArgs(null)));

			// Act
			// Assert
			Assert.Null(exception);
			await WaitForItemHeightsAsync(native, 3, index => index == 0 ? expandedItemHeight : collapsedItemHeight);
		});
	}

	// v17 resized the container of the tapped item of a horizontal list by hand after a tap with a position, and left its neighbours alone
	[Fact]
	public async Task HeaderTapInAHorizontalCollectionViewResizesTheContainerOfTheTappedItem()
	{
		// Arrange
		SetupBuilder();

		// Act
		var (collectionView, expanders) = CreateCollectionView(new LinearItemsLayout(ItemsLayoutOrientation.Horizontal), itemCount: 4);

		await AttachAndRun(collectionView, async handler =>
		{
			var native = Assert.IsType<WListView>(handler.PlatformView, exactMatch: false);

			// Assert
			await WaitForRealizedItemsAsync(native, expanders, 3);

			// Arrange
			var heightsBefore = GetItemContainerHeights(native, 3);
			var expander = GetExpanderOfItem(native, expanders, 2);

			// Act
			expander.HandleHeaderTap(new PositionedTappedEventArgs(GetCenterInList(GetItemContainer(native, 2), native)));

			var heightsAfter = GetItemContainerHeights(native, 3);

			var expandedHeight = expander.Measure(double.PositiveInfinity, double.PositiveInfinity).Height;

			// Assert
			Assert.Equal(expandedHeight, heightsAfter[2], precision: 1);
			Assert.Equal(heightsBefore[0], heightsAfter[0]);
			Assert.Equal(heightsBefore[1], heightsAfter[1]);
		});
	}

	[Theory]
	[InlineData(ExpandDirection.Down)]
	[InlineData(ExpandDirection.Up)]
	public async Task HeaderTapCollapsingAnExpanderInACollectionViewShrinksItsItemAndKeepsTheNextItemExpanded(ExpandDirection direction)
	{
		// Arrange
		SetupBuilder();

		// Act
		var (collectionView, expanders) = CreateCollectionView(new LinearItemsLayout(ItemsLayoutOrientation.Vertical), itemCount: 3, direction);

		await AttachAndRun(collectionView, async handler =>
		{
			var native = Assert.IsType<WListView>(handler.PlatformView, exactMatch: false);

			// Assert
			await WaitForRealizedItemsAsync(native, expanders, 3);

			// Arrange
			var first = GetExpanderOfItem(native, expanders, 0);
			var second = GetExpanderOfItem(native, expanders, 1);

			// Act
			first.HandleHeaderTap(new TappedEventArgs(null));
			second.HandleHeaderTap(new TappedEventArgs(null));

			// Assert
			Assert.True(first.IsExpanded);
			Assert.True(second.IsExpanded);
			await WaitForItemHeightsAsync(native, 3, index => index < 2 ? expandedItemHeight : collapsedItemHeight);

			// Act
			first.HandleHeaderTap(new TappedEventArgs(null));

			// Assert
			Assert.False(first.IsExpanded);
			Assert.True(second.IsExpanded);
			await WaitForItemHeightsAsync(native, 3, index => index == 1 ? expandedItemHeight : collapsedItemHeight);
			AssertItemsAreStackedWithoutGaps(native, 3);
		});
	}

	[Fact]
	public async Task HeaderTapInAScrolledCollectionViewGrowsTheTappedItemAndShrinksItBack()
	{
		// Arrange
		SetupBuilder();
		const int itemCount = 200;
		const int tappedItem = 50;

		// Act
		var (collectionView, expanders) = CreateCollectionView(new LinearItemsLayout(ItemsLayoutOrientation.Vertical), itemCount);

		await AttachAndRun(collectionView, async handler =>
		{
			var native = Assert.IsType<WListView>(handler.PlatformView, exactMatch: false);

			// Assert
			await WaitForRealizedItemsAsync(native, expanders, 3);

			// Act
			collectionView.ScrollTo(tappedItem, position: ScrollToPosition.Start, animate: false);

			// Assert
			await WaitForItemAtTheTopAsync(native, expanders, tappedItem);

			// Act
			var realized = Enumerable.Range(0, itemCount).Where(index => native.ContainerFromIndex(index) is WListViewItem).ToArray();
			var expander = GetExpanderOfItem(native, expanders, tappedItem);

			expander.HandleHeaderTap(new TappedEventArgs(null));

			// Assert
			Assert.True(expander.IsExpanded);
			await WaitForItemHeightsAsync(native, realized, index => index == tappedItem ? expandedItemHeight : collapsedItemHeight);

			// Act
			expander.HandleHeaderTap(new TappedEventArgs(null));

			// Assert
			Assert.False(expander.IsExpanded);
			await WaitForItemHeightsAsync(native, realized, _ => collapsedItemHeight);
		});
	}

	[Fact]
	public async Task HeaderTapInAGridCollectionViewResizesEveryContainerOfTheTappedRow()
	{
		// Arrange
		SetupBuilder();

		// Act
		var (collectionView, expanders) = CreateCollectionView(new GridItemsLayout(2, ItemsLayoutOrientation.Vertical), itemCount: 4);

		await AttachAndRun(collectionView, async handler =>
		{
			var native = Assert.IsType<WGridView>(handler.PlatformView, exactMatch: false);

			// Assert
			await WaitForRealizedItemsAsync(native, expanders, 4);

			// Act
			var heightsBefore = Enumerable.Range(0, 4).Select(index => GetGridItemContainer(native, index).Height).ToArray();
			var expander = GetExpanderOfItem(native, expanders, 3);

			expander.HandleHeaderTap(new PositionedTappedEventArgs(GetCenterInList(GetGridItemContainer(native, 3), native)));

			var expandedHeight = expander.Measure(double.PositiveInfinity, double.PositiveInfinity).Height;

			// Assert
			Assert.True(expandedHeight >= headerHeight + contentHeight - 1);
			// IterateItemsInRow adds a random fraction below 1 to the height, so that the container always changes size.
			Assert.InRange(GetGridItemContainer(native, 2).Height, expandedHeight, expandedHeight + 1);
			Assert.InRange(GetGridItemContainer(native, 3).Height, expandedHeight, expandedHeight + 1);
			Assert.Equal(heightsBefore[0], GetGridItemContainer(native, 0).Height);
			Assert.Equal(heightsBefore[1], GetGridItemContainer(native, 1).Height);
		});
	}

	[Fact]
	public async Task HeaderTapInTheLastShortRowOfAGridCollectionViewResizesOnlyItsContainers()
	{
		// Arrange
		SetupBuilder();

		// Act
		var (collectionView, expanders) = CreateCollectionView(new GridItemsLayout(2, ItemsLayoutOrientation.Vertical), itemCount: 3);

		await AttachAndRun(collectionView, async handler =>
		{
			var native = Assert.IsType<WGridView>(handler.PlatformView, exactMatch: false);

			// Assert
			await WaitForRealizedItemsAsync(native, expanders, 3);

			// Act
			var heightsBefore = Enumerable.Range(0, 3).Select(index => GetGridItemContainer(native, index).Height).ToArray();
			var expander = GetExpanderOfItem(native, expanders, 2);

			// The last row only holds item 2 while the span is 2, so IterateItemsInRow must stop at the end of the items.
			var exception = Record.Exception(() => expander.HandleHeaderTap(new PositionedTappedEventArgs(GetCenterInList(GetGridItemContainer(native, 2), native))));

			// Assert
			Assert.Null(exception);
			Assert.InRange(GetGridItemContainer(native, 2).Height, headerHeight + contentHeight - 1, double.MaxValue);
			Assert.Equal(heightsBefore[0], GetGridItemContainer(native, 0).Height);
			Assert.Equal(heightsBefore[1], GetGridItemContainer(native, 1).Height);
		});
	}

	[Fact]
	public async Task HeaderTapOutsideEveryItemOfAGridCollectionViewResizesNoContainer()
	{
		// Arrange
		SetupBuilder();

		// Act
		var (collectionView, expanders) = CreateCollectionView(new GridItemsLayout(2, ItemsLayoutOrientation.Vertical), itemCount: 4);

		await AttachAndRun(collectionView, async handler =>
		{
			var native = Assert.IsType<WGridView>(handler.PlatformView, exactMatch: false);

			// Assert
			await WaitForRealizedItemsAsync(native, expanders, 4);

			// Act
			var heightsBefore = Enumerable.Range(0, 4).Select(index => GetGridItemContainer(native, index).Height).ToArray();

			GetExpanderOfItem(native, expanders, 0).HandleHeaderTap(new PositionedTappedEventArgs(new Point(-50, -50)));

			// Assert
			AotSafeAssert.SequenceEqual(heightsBefore, Enumerable.Range(0, 4).Select(index => GetGridItemContainer(native, index).Height));
		});
	}

	[Fact]
	public async Task HeaderTapWithoutAPositionInAGridCollectionViewResizesNoContainer()
	{
		// Arrange
		SetupBuilder();

		// Act
		var (collectionView, expanders) = CreateCollectionView(new GridItemsLayout(2, ItemsLayoutOrientation.Vertical), itemCount: 4);

		await AttachAndRun(collectionView, async handler =>
		{
			var native = Assert.IsType<WGridView>(handler.PlatformView, exactMatch: false);

			// Assert
			await WaitForRealizedItemsAsync(native, expanders, 4);

			// Act
			var heightsBefore = Enumerable.Range(0, 4).Select(index => GetGridItemContainer(native, index).Height).ToArray();

			GetExpanderOfItem(native, expanders, 1).HandleHeaderTap(new TappedEventArgs(null));

			// Assert
			AotSafeAssert.SequenceEqual(heightsBefore, Enumerable.Range(0, 4).Select(index => GetGridItemContainer(native, index).Height));
		});
	}

	[Fact]
	public async Task HeaderTapInAGridViewWhoseItemsLayoutWasReplacedByAListLayoutGrowsTheTappedItem()
	{
		// Arrange
		SetupBuilder();

		// Act
		var (collectionView, expanders) = CreateCollectionView(new GridItemsLayout(2, ItemsLayoutOrientation.Vertical), itemCount: 4);

		await AttachAndRun(collectionView, async handler =>
		{
			var native = Assert.IsType<WGridView>(handler.PlatformView, exactMatch: false);

			// Assert
			await WaitForRealizedItemsAsync(native, expanders, 4);

			// Act
			// MAUI keeps the platform view it created, so the GridView stays while the virtual layout is not a grid anymore.
			collectionView.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical);

			// Assert
			Assert.Same(native, handler.PlatformView);
			await WaitForRealizedItemsAsync(native, expanders, 4);

			// Act
			var heightsBefore = Enumerable.Range(0, 4).Select(index => GetGridItemContainer(native, index).Height).ToArray();

			// A tap inside item 0 reaches v17's grid code, which must leave a list layout to WinUI
			GetExpanderOfItem(native, expanders, 0).HandleHeaderTap(new PositionedTappedEventArgs(GetCenterInList(GetGridItemContainer(native, 0), native)));

			// Assert
			AotSafeAssert.SequenceEqual(heightsBefore, Enumerable.Range(0, 4).Select(index => GetGridItemContainer(native, index).Height));
			await AssertionExtensions.AssertEventually(
				() => Math.Abs(GetItemHeight(native, 0) - expandedItemHeight) <= heightTolerance,
				timeout: 5000,
				message: $"The first item never grew to {expandedItemHeight}, it is {GetItemHeight(native, 0)} high.");
		});
	}

	[Fact]
	public async Task HeaderTapInAGridCollectionViewSkipsItemsThatAreNotRealized()
	{
		// Arrange
		SetupBuilder();
		const int itemCount = 400;

		// Act
		var (collectionView, expanders) = CreateCollectionView(new GridItemsLayout(2, ItemsLayoutOrientation.Vertical), itemCount);

		await AttachAndRun(collectionView, async handler =>
		{
			var native = Assert.IsType<WGridView>(handler.PlatformView, exactMatch: false);

			// Assert
			await WaitForRealizedItemsAsync(native, expanders, 4);
			Assert.Equal(itemCount, native.Items.Count);
			Assert.Null(native.ContainerFromIndex(itemCount - 1));

			// Act
			var heightsBefore = Enumerable.Range(0, 4).Select(index => GetGridItemContainer(native, index).Height).ToArray();

			// The tap is below every item, so the loop does not stop at an item: it passes over the items that are not realized.
			var exception = Record.Exception(() => GetExpanderOfItem(native, expanders, 0).HandleHeaderTap(new PositionedTappedEventArgs(new Point(10, 100000))));

			// Assert
			Assert.Null(exception);
			AotSafeAssert.SequenceEqual(heightsBefore, Enumerable.Range(0, 4).Select(index => GetGridItemContainer(native, index).Height));
		});
	}

	[Fact]
	public async Task IterateItemsInRowSkipsItemsWhoseContainersAreNotRealized()
	{
		SetupBuilder();
		var iterateItemsInRow = typeof(Expander).GetMethod("IterateItemsInRow", BindingFlags.NonPublic | BindingFlags.Static)
			?? throw new InvalidOperationException("Expander has no 'IterateItemsInRow' method: the Expander changed.");

		await InvokeOnMainThreadAsync(() =>
		{
			// An ItemsControl that is not in a visual tree never generates item containers.
			var itemsControl = new Microsoft.UI.Xaml.Controls.ItemsControl();
			for (var index = 0; index < 4; index++)
			{
				itemsControl.Items.Add($"Item {index}");
			}

			Assert.Null(itemsControl.ContainerFromIndex(1));

			// The row of item 1 holds the items 0 and 1, and neither has a container.
			var exception = Record.Exception(() => iterateItemsInRow.Invoke(null, [itemsControl, 1, 2, 50.0]));

			Assert.Null(exception);
		});
	}

	[Fact]
	public async Task HeaderTapInACollectionViewWithoutAHandlerTogglesAndDoesNotThrow()
	{
		// Arrange
		SetupBuilder();
		var collectionView = new CollectionView();
		var expander = new Expander { Header = new Label { Text = "Header", HeightRequest = headerHeight }, Content = new BoxView { Color = Colors.Red, HeightRequest = contentHeight } };

		// Act
		// The CollectionView is the parent of the Expander, as it is for the template root of an item, but it has no platform view.
		expander.Parent = collectionView;

		// Assert
		Assert.Null(collectionView.Handler);

		// Act
		var exception = await Record.ExceptionAsync(() => InvokeOnMainThreadAsync(() => expander.HandleHeaderTap(new TappedEventArgs(null))));

		// Assert
		Assert.Null(exception);
		Assert.True(expander.IsExpanded);
	}

	[Fact]
	public async Task HeaderTapInACollectionViewWhosePlatformViewIsNeitherAListNorAGridTogglesAndDoesNotThrow()
	{
		// Arrange
		SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<CollectionView, NonListCollectionViewHandler>()));
		var collectionView = new CollectionView();
		var expander = new Expander { Header = new Label { Text = "Header", HeightRequest = headerHeight }, Content = new BoxView { Color = Colors.Red, HeightRequest = contentHeight } };

		// Act
		expander.Parent = collectionView;

		var exception = await Record.ExceptionAsync(() => InvokeOnMainThreadAsync(() =>
		{
			var handler = CreateHandler<NonListCollectionViewHandler>(collectionView);
			Assert.IsType<WGrid>(handler.PlatformView);

			expander.HandleHeaderTap(new TappedEventArgs(null));
		}));

		// Assert
		Assert.Null(exception);
		Assert.True(expander.IsExpanded);
	}

	// MAUI's LayoutHandler.PlatformViewFactory creates the platform view of every layout handler, and ExpanderLayoutHandler is one, but only an
	// ExpanderLayoutPanel gives the header its keyboard and UI Automation support
	[Fact]
	public async Task TheHeaderKeepsItsKeyboardAndUIAutomationSupportWhenTheAppSetsTheLayoutPlatformViewFactory()
	{
		SetupBuilder();
		var headerLayout = new HorizontalStackLayout { new Label { Text = "Brandon" }, new Label { Text = "Minnick" } };
		var contentLayout = new VerticalStackLayout { new Label { Text = "Content" } };
		var expander = new Expander { Header = headerLayout, Content = contentLayout };
		var gridBeside = new Grid { new Label { Text = "Beside" } };
		var page = new VerticalStackLayout { expander, gridBeside };
		var handlersOfTheFactory = new List<IViewHandler>();
		var platformViewsOfTheFactory = new List<object?>();
		var factoriesThatTheAppRead = new List<object?>();
		object? platformViewFactoryOfTheApp = null;
		object? platformViewFactoryAfterwards = null;

		// HandlerChanging is code of the app that runs while the layout of the Expander sets its own handler up, so it must find the factory of the app
		headerLayout.HandlerChanging += (_, _) => factoriesThatTheAppRead.Add(LayoutHandler.PlatformViewFactory);

		await InvokeOnMainThreadAsync(() =>
		{
			var previousFactory = LayoutHandler.PlatformViewFactory;
			LayoutHandler.PlatformViewFactory = handler =>
			{
				handlersOfTheFactory.Add(handler);
				var platformView = new LayoutPanel();
				platformViewsOfTheFactory.Add(platformView);
				return platformView;
			};
			platformViewFactoryOfTheApp = LayoutHandler.PlatformViewFactory;
			try
			{
				CreateHandler(page);
				platformViewFactoryAfterwards = LayoutHandler.PlatformViewFactory;
			}
			finally
			{
				LayoutHandler.PlatformViewFactory = previousFactory;
			}
		});

		Assert.Same(platformViewFactoryOfTheApp, platformViewFactoryAfterwards);
		Assert.Same(platformViewFactoryOfTheApp, Assert.Single(factoriesThatTheAppRead));

		await AttachAndRun(page, async _ =>
		{
			await page.OnLoadedAsync();
			var layoutHandler = Assert.IsType<ExpanderLayoutHandler>(((ContentView)expander).Content?.Handler);
			var panel = Assert.IsType<ExpanderLayoutPanel>(layoutHandler.PlatformView);
			Assert.DoesNotContain(layoutHandler, handlersOfTheFactory);

			// The layouts in the Header and the Content get their handlers while the layout of the Expander sets its own handler up
			Assert.Contains(headerLayout.Handler?.PlatformView, platformViewsOfTheFactory);
			Assert.Contains(contentLayout.Handler?.PlatformView, platformViewsOfTheFactory);
			Assert.Contains(gridBeside.Handler?.PlatformView, platformViewsOfTheFactory);
			Assert.Contains(page.Handler?.PlatformView, platformViewsOfTheFactory);

			var peer = GetAutomationPeer(expander);
			Assert.True(panel.IsTabStop, "Tab does not stop at the header.");
			Assert.Equal(AutomationControlType.Button, peer.GetAutomationControlType());
			Assert.Equal("Brandon, Minnick", peer.GetName());
			Assert.True(panel.Focus(WFocusState.Keyboard), "The header does not take the keyboard focus.");
			await AssertionExtensions.AssertEventually(peer.HasKeyboardFocus, message: "UI Automation does not report the keyboard focus on the header.");

			Assert.True(panel.HandleKey(VirtualKey.Enter, isKeyDown: true, isRepeat: false));
			Assert.True(panel.HandleKey(VirtualKey.Enter, isKeyDown: false, isRepeat: false));
			Assert.True(expander.IsExpanded);
			Assert.Equal(ExpandCollapseState.Expanded, GetExpandCollapseProvider(peer).ExpandCollapseState);

			GetInvokeProvider(peer).Invoke();
			Assert.False(expander.IsExpanded);
		});
	}

	[Fact]
	public async Task UIAutomationExposesTheHeaderAsAKeyboardFocusableButtonNamedAfterTheHeader()
	{
		SetupBuilder();
		var expander = CreateExpander();

		await AttachAndRun(expander, async _ =>
		{
			await expander.OnLoadedAsync();
			var panel = GetLayoutPanel(expander);
			var peer = GetAutomationPeer(expander);

			Assert.True(panel.IsTabStop, "Tab does not stop at the header.");
			Assert.True(peer.IsKeyboardFocusable());
			Assert.True(peer.IsEnabled());
			Assert.True(peer.IsControlElement(), "The Expander is missing from the control view, which Narrator reads.");
			Assert.True(peer.IsContentElement());
			Assert.Equal(AutomationControlType.Button, peer.GetAutomationControlType());
			Assert.Equal(nameof(Expander), peer.GetClassName());
			Assert.Equal("Header", peer.GetName());
			Assert.Equal(ExpandCollapseState.Collapsed, GetExpandCollapseProvider(peer).ExpandCollapseState);
			GetInvokeProvider(peer);

			Assert.True(panel.Focus(WFocusState.Keyboard), "The header does not take the keyboard focus.");
			await AssertionExtensions.AssertEventually(peer.HasKeyboardFocus, message: "UI Automation does not report the keyboard focus on the header.");
		});
	}

	[Fact]
	public async Task UIAutomationExpandsCollapsesAndInvokesTheHeaderAndItsStateFollowsIsExpanded()
	{
		SetupBuilder();
		var expander = CreateExpander();
		List<bool> expandedChanges = [];
		List<object?> commandParameters = [];
		expander.ExpandedChanged += (_, e) => expandedChanges.Add(e.IsExpanded);
		expander.Command = new Command(parameter => commandParameters.Add(parameter));
		expander.CommandParameter = nameof(Expander.CommandParameter);

		await AttachAndRun(expander, async _ =>
		{
			await expander.OnLoadedAsync();
			var expandCollapse = GetExpandCollapseProvider(GetAutomationPeer(expander));
			var invoke = GetInvokeProvider(GetAutomationPeer(expander));

			expandCollapse.Expand();

			Assert.True(expander.IsExpanded);
			Assert.Equal(ExpandCollapseState.Expanded, expandCollapse.ExpandCollapseState);
			await AssertionExtensions.AssertEventually(() => IsPlatformViewVisible(expander.Content), message: "Expand did not show the content.");

			expandCollapse.Expand();
			Assert.True(expander.IsExpanded);

			expandCollapse.Collapse();
			Assert.False(expander.IsExpanded);
			Assert.Equal(ExpandCollapseState.Collapsed, expandCollapse.ExpandCollapseState);

			expandCollapse.Collapse();
			Assert.False(expander.IsExpanded);

			invoke.Invoke();
			Assert.True(expander.IsExpanded);

			invoke.Invoke();
			Assert.False(expander.IsExpanded);

			Assert.Equal<bool>([true, false, true, false], expandedChanges);
			Assert.Equal<object?>([.. Enumerable.Repeat(nameof(Expander.CommandParameter), 4)], commandParameters);

			expander.IsExpanded = true;
			Assert.Equal(ExpandCollapseState.Expanded, expandCollapse.ExpandCollapseState);

			expander.IsExpanded = false;
			Assert.Equal(ExpandCollapseState.Collapsed, expandCollapse.ExpandCollapseState);
		});
	}

	// WinUI cannot construct KeyRoutedEventArgs and the test app cannot inject keys (InputInjector needs the restricted inputInjectionBrokered
	// capability), so the test drives HandleKey, which the KeyDown and KeyUp handlers of the focused layout call.
	[Fact]
	public async Task EnterAndSpaceToggleTheHeaderLikeTheyClickAButton()
	{
		SetupBuilder();
		var expander = CreateExpander();

		await AttachAndRun(expander, async _ =>
		{
			await expander.OnLoadedAsync();
			var panel = GetLayoutPanel(expander);

			Assert.True(panel.HandleKey(VirtualKey.Enter, isKeyDown: true, isRepeat: false));
			Assert.True(panel.HandleKey(VirtualKey.Enter, isKeyDown: true, isRepeat: true));
			Assert.False(expander.IsExpanded);

			Assert.True(panel.HandleKey(VirtualKey.Enter, isKeyDown: false, isRepeat: false));
			Assert.True(expander.IsExpanded);

			Assert.True(panel.HandleKey(VirtualKey.Space, isKeyDown: true, isRepeat: false));
			Assert.True(expander.IsExpanded);

			Assert.True(panel.HandleKey(VirtualKey.Space, isKeyDown: false, isRepeat: false));
			Assert.False(expander.IsExpanded);

			Assert.False(panel.HandleKey(VirtualKey.Space, isKeyDown: false, isRepeat: false));
			Assert.False(panel.HandleKey(VirtualKey.A, isKeyDown: true, isRepeat: false));
			Assert.False(expander.IsExpanded);
		});
	}

	[Fact]
	public async Task ASpacePressIsDroppedWhenTheFocusLeavesTheHeader()
	{
		SetupBuilder();
		var previousControl = new Button { Text = "Previous" };
		var expander = CreateExpander();
		var layout = new VerticalStackLayout { previousControl, expander };

		await AttachAndRun(layout, async _ =>
		{
			await layout.OnLoadedAsync();
			var panel = GetLayoutPanel(expander);

			Assert.True(panel.Focus(WFocusState.Keyboard), "The header does not take the keyboard focus.");
			Assert.True(panel.HandleKey(VirtualKey.Space, isKeyDown: true, isRepeat: false));

			// WinUI raises LostFocus asynchronously, and the handler of the panel, subscribed in its constructor, runs before this one.
			var lostFocus = new TaskCompletionSource();
			panel.LostFocus += (_, _) => lostFocus.TrySetResult();
			Assert.True(Assert.IsType<WControl>(previousControl.Handler?.PlatformView, exactMatch: false).Focus(WFocusState.Keyboard), "The Button does not take the keyboard focus.");
			await lostFocus.Task.WaitAsync(windowsLayoutTimeout);

			Assert.True(panel.Focus(WFocusState.Keyboard), "The header does not take the keyboard focus again.");
			Assert.False(panel.HandleKey(VirtualKey.Space, isKeyDown: false, isRepeat: false));
			Assert.False(expander.IsExpanded);
		});
	}

	// Like a Button, only one press at a time toggles, and any other key pressed meanwhile cancels it.
	[Fact]
	public async Task AnotherKeyDropsAPressAndTwoPressKeysToggleOnce()
	{
		SetupBuilder();
		var expander = CreateExpander();

		await AttachAndRun(expander, async _ =>
		{
			await expander.OnLoadedAsync();
			var panel = GetLayoutPanel(expander);

			Assert.True(panel.HandleKey(VirtualKey.Space, isKeyDown: true, isRepeat: false));
			Assert.False(panel.HandleKey(VirtualKey.Escape, isKeyDown: true, isRepeat: false));
			Assert.False(panel.HandleKey(VirtualKey.Space, isKeyDown: false, isRepeat: false));
			Assert.False(expander.IsExpanded);

			Assert.True(panel.HandleKey(VirtualKey.Space, isKeyDown: true, isRepeat: false));
			Assert.True(panel.HandleKey(VirtualKey.Enter, isKeyDown: true, isRepeat: false));
			Assert.True(panel.HandleKey(VirtualKey.Space, isKeyDown: false, isRepeat: false));
			Assert.False(panel.HandleKey(VirtualKey.Enter, isKeyDown: false, isRepeat: false));
			Assert.True(expander.IsExpanded);

			// Unlike a Button, a key already held when the header got the focus (a repeat) does not press it.
			Assert.True(panel.HandleKey(VirtualKey.Space, isKeyDown: true, isRepeat: true));
			Assert.False(panel.HandleKey(VirtualKey.Space, isKeyDown: false, isRepeat: false));
			Assert.True(expander.IsExpanded);
		});
	}

	[Fact]
	public async Task TabMovesTheFocusFromThePreviousControlToTheHeader()
	{
		SetupBuilder();
		var previousControl = new Button { Text = "Previous" };
		var expander = CreateExpander();
		var layout = new VerticalStackLayout { previousControl, expander };

		await AttachAndRun(layout, async _ =>
		{
			await layout.OnLoadedAsync();
			var panel = GetLayoutPanel(expander);
			var xamlRoot = panel.XamlRoot ?? throw new InvalidOperationException("The Expander is not in a XAML tree.");

			Assert.True(Assert.IsType<WControl>(previousControl.Handler?.PlatformView, exactMatch: false).Focus(WFocusState.Keyboard), "The Button does not take the keyboard focus.");
			Assert.True(FocusManager.TryMoveFocus(FocusNavigationDirection.Next, new FindNextElementOptions { SearchRoot = xamlRoot.Content }), "Tab finds no element after the Button.");

			await AssertionExtensions.AssertEventually(() => ReferenceEquals(FocusManager.GetFocusedElement(xamlRoot), panel), message: "Tab does not move the focus from the Button to the header.");
		});
	}

	[Theory]
	[InlineData(ExpandDirection.Down)]
	[InlineData(ExpandDirection.Up)]
	public async Task TheFocusVisualFramesOnlyTheRowOfTheHeader(ExpandDirection direction)
	{
		SetupBuilder();
		var expander = CreateExpander(direction);

		await AttachAndRun(expander, async _ =>
		{
			await expander.OnLoadedAsync();
			var panel = GetLayoutPanel(expander);
			await AssertionExtensions.AssertEventually(() => IsAbout(panel.FocusVisualMargin, new WThickness(0)), message: $"The focus visual of the collapsed Expander has the margin {panel.FocusVisualMargin} instead of none.");

			expander.IsExpanded = true;

			var expectedMargin = direction is ExpandDirection.Down ? new WThickness(0, 0, 0, contentHeight) : new WThickness(0, contentHeight, 0, 0);
			await AssertionExtensions.AssertEventually(() => IsAbout(panel.FocusVisualMargin, expectedMargin), timeout: 5000, message: $"The focus visual of the expanded Expander does not frame only the header: its margin is {panel.FocusVisualMargin} instead of {expectedMargin}.");
		});

		static bool IsAbout(WThickness actual, WThickness expected) =>
			Math.Abs(actual.Left - expected.Left) < 1 && Math.Abs(actual.Top - expected.Top) < 1 && Math.Abs(actual.Right - expected.Right) < 1 && Math.Abs(actual.Bottom - expected.Bottom) < 1;
	}

	[Theory]
	[InlineData(nameof(Expander.IsEnabled))]
	[InlineData(nameof(Expander.Header) + nameof(VisualElement.IsEnabled))]
	[InlineData(nameof(Expander.Header) + nameof(VisualElement.IsVisible))]
	[InlineData(nameof(Expander.Header) + nameof(VisualElement.InputTransparent))]
	public async Task AHeaderThatATapCannotToggleIsNoTabStopAndUIAutomationCannotToggleIt(string blockingProperty)
	{
		SetupBuilder();
		var expander = CreateExpander();

		await AttachAndRun(expander, async _ =>
		{
			await expander.OnLoadedAsync();
			var panel = GetLayoutPanel(expander);
			var peer = GetAutomationPeer(expander);
			Assert.True(panel.IsTabStop);

			SetHeaderActivationBlocked(expander, blockingProperty, isBlocked: true);

			Assert.False(panel.IsTabStop, "Tab stops at a header that a tap cannot toggle.");
			Assert.False(peer.IsEnabled());
			Assert.Throws<ElementNotEnabledException>(() => GetInvokeProvider(peer).Invoke());
			Assert.Throws<ElementNotEnabledException>(() => GetExpandCollapseProvider(peer).Expand());
			panel.HandleKey(VirtualKey.Enter, isKeyDown: true, isRepeat: false);
			panel.HandleKey(VirtualKey.Enter, isKeyDown: false, isRepeat: false);
			Assert.False(expander.IsExpanded);

			SetHeaderActivationBlocked(expander, blockingProperty, isBlocked: false);

			Assert.True(panel.IsTabStop);
			Assert.True(peer.IsEnabled());
		});
	}

	[Fact]
	public async Task UIAutomationNamesTheExpanderAfterWhatALayoutHeaderHolds()
	{
		SetupBuilder();
		var expander = new Expander
		{
			Header = new HorizontalStackLayout
			{
				new BoxView { Color = Colors.Blue, WidthRequest = 20, HeightRequest = 20 },
				new Label { Text = "Brandon" },
				new Label { Text = "Minnick" }
			},
			Content = new Label { Text = "Content" }
		};

		await AttachAndRun(expander, async _ =>
		{
			await expander.OnLoadedAsync();

			Assert.Equal("Brandon, Minnick", GetAutomationPeer(expander).GetName());
		});
	}

	[Fact]
	public async Task UIAutomationNamesTheExpanderAfterTheSemanticDescriptionOfTheHeader()
	{
		SetupBuilder();
		var header = new Label { Text = "Header" };
		SemanticProperties.SetDescription(header, "Described header");
		var expander = new Expander { Header = header, Content = new Label { Text = "Content" } };

		await AttachAndRun(expander, async _ =>
		{
			await expander.OnLoadedAsync();

			Assert.Equal("Described header", GetAutomationPeer(expander).GetName());
		});
	}

	[Fact]
	public async Task UIAutomationReadsTheSemanticHintOfTheHeaderAsTheHelpTextOfTheExpander()
	{
		SetupBuilder();
		var header = new Label { Text = "Header" };
		SemanticProperties.SetHint(header, "Shows the content");
		var expander = new Expander { Header = header, Content = new Label { Text = "Content" } };

		await AttachAndRun(expander, async _ =>
		{
			await expander.OnLoadedAsync();

			Assert.Equal("Shows the content", GetAutomationPeer(expander).GetHelpText());
		});
	}

	[Fact]
	public async Task KeyboardAndUIAutomationActivationsGrowAndShrinkTheItemOfTheirExpanderInACollectionView()
	{
		// Arrange
		SetupBuilder();

		// Act
		var (collectionView, expanders) = CreateCollectionView(new LinearItemsLayout(ItemsLayoutOrientation.Vertical), itemCount: 3);

		await AttachAndRun(collectionView, async handler =>
		{
			var native = Assert.IsType<WListView>(handler.PlatformView, exactMatch: false);

			// Assert
			await WaitForRealizedItemsAsync(native, expanders, 3);

			// Arrange
			var expander = GetExpanderOfItem(native, expanders, 1);

			// Act
			var headerPlatformView = Assert.IsType<WFrameworkElement>(expander.Header.Handler?.PlatformView, exactMatch: false);
			var positionsAndHeaderCenters = new List<(Point? Position, Point HeaderCenter)>();
			var resizeItem = expander.HandleHeaderTapped;
			expander.HandleHeaderTapped = tappedEventArgs =>
			{
				var headerCenter = headerPlatformView.TransformToVisual(null).TransformPoint(new WPoint(headerPlatformView.ActualWidth / 2, headerPlatformView.ActualHeight / 2));
				positionsAndHeaderCenters.Add((tappedEventArgs.GetPosition(null), new Point(headerCenter.X, headerCenter.Y)));
				resizeItem?.Invoke(tappedEventArgs);
			};

			// Assert
			Assert.True(GetLayoutPanel(expander).HandleKey(VirtualKey.Enter, isKeyDown: true, isRepeat: false));
			Assert.True(GetLayoutPanel(expander).HandleKey(VirtualKey.Enter, isKeyDown: false, isRepeat: false));

			Assert.True(expander.IsExpanded);
			await WaitForItemHeightsAsync(native, 3, index => index == 1 ? expandedItemHeight : collapsedItemHeight);

			// Act
			GetInvokeProvider(GetAutomationPeer(expander)).Invoke();

			// Assert
			Assert.False(expander.IsExpanded);
			await WaitForItemHeightsAsync(native, 3, _ => collapsedItemHeight);

			AotSafeAssert.Equal(2, positionsAndHeaderCenters.Count);

			foreach (var (position, headerCenter) in positionsAndHeaderCenters)
			{
				var activationPosition = Assert.IsType<Point>(position);
				Assert.InRange(activationPosition.X, headerCenter.X - 1, headerCenter.X + 1);
				Assert.InRange(activationPosition.Y, headerCenter.Y - 1, headerCenter.Y + 1);
			}
		});
	}

	[Fact]
	public async Task TheExpanderIsCollectedAfterUIAutomationToggledIt()
	{
		SetupBuilder();
		var expanderReference = new WeakReference(null);
		var panelReference = new WeakReference(null);

		await InvokeOnMainThreadAsync(() =>
		{
			var expander = CreateExpander();
			var handler = CreateHandler<ContentViewHandler>(expander);
			GetInvokeProvider(GetAutomationPeer(expander)).Invoke();
			Assert.True(expander.IsExpanded);

			expanderReference.Target = expander;
			panelReference.Target = GetLayoutPanel(expander);

			((IElementHandler)handler).DisconnectHandler();
			expander.Handler = null;
		});

		await AssertionExtensions.WaitForGC(expanderReference, panelReference);
	}

	// A plain Grid as platform view reaches the branches for a platform view that is neither a ListView nor a GridView.
	sealed class NonListCollectionViewHandler : ViewHandler<CollectionView, WGrid>
	{
		public NonListCollectionViewHandler() : base(ViewMapper)
		{
		}

		protected override WGrid CreatePlatformView() => new();
	}

	// MAUI only provides a pointer position for a real pointer tap.
	sealed class PositionedTappedEventArgs(Point position) : TappedEventArgs(null)
	{
		public override Point? GetPosition(Element? relativeTo) => position;
	}

	static (CollectionView CollectionView, List<Expander> Expanders) CreateCollectionView(IItemsLayout itemsLayout, int itemCount, ExpandDirection direction = ExpandDirection.Down)
	{
		var expanders = new List<Expander>();
		var collectionView = new CollectionView
		{
			WidthRequest = collectionViewWidth,
			HeightRequest = collectionViewHeight,
			ItemsLayout = itemsLayout,
			ItemsSource = Enumerable.Range(0, itemCount).Select(index => $"Item {index}").ToList(),
			ItemTemplate = new DataTemplate(() =>
			{
				var expander = new Expander
				{
					Direction = direction,
					Header = new Label { Text = "Header", HeightRequest = headerHeight },
					Content = new BoxView { Color = Colors.Red, HeightRequest = contentHeight }
				};
				expanders.Add(expander);
				return expander;
			})
		};

		return (collectionView, expanders);
	}

	// The template also runs while MAUI measures, and WinUI lays out a container (MAUI gives it a height) before it puts the item's Expander in it,
	// so only an Expander bound to the item inside the item's container is the realized one.
	static Expander? FindRealizedExpanderOfItem(WListViewBase native, List<Expander> expanders, int index) =>
		native.ContainerFromIndex(index) is WDependencyObject container
			? expanders.LastOrDefault(expander => Equals(expander.BindingContext, $"Item {index}")
				&& expander.Handler?.PlatformView is WDependencyObject platformView
				&& IsVisualDescendant(platformView, container))
			: null;

	static WGridViewItem GetGridItemContainer(WGridView native, int index) => Assert.IsType<WGridViewItem>(native.ContainerFromIndex(index), exactMatch: false);

	static Point GetCenterInList(WFrameworkElement container, WFrameworkElement list)
	{
		var topLeft = container.TransformToVisual(list).TransformPoint(new WPoint(0, 0));
		return new Point(topLeft.X + container.ActualWidth / 2, topLeft.Y + container.ActualHeight / 2);
	}

	static Expander GetExpanderOfItem(WListViewBase native, List<Expander> expanders, int index) =>
		FindRealizedExpanderOfItem(native, expanders, index)
			?? throw new InvalidOperationException($"Item {index} has no realized Expander in its container yet.");

	static bool IsVisualDescendant(WDependencyObject element, WDependencyObject ancestor)
	{
		for (var current = element; current is not null; current = WVisualTreeHelper.GetParent(current))
		{
			if (ReferenceEquals(current, ancestor))
			{
				return true;
			}
		}

		return false;
	}

	static bool IsRealized(WListViewBase native, List<Expander> expanders, int index) =>
		native.ContainerFromIndex(index) is WFrameworkElement { ActualHeight: > 0 } && FindRealizedExpanderOfItem(native, expanders, index) is not null;

	static bool IsRealizedAtTheTop(WListView native, List<Expander> expanders, int index) =>
		native.ContainerFromIndex(index) is WFrameworkElement container && Math.Abs(GetTop(container, native)) < headerHeight && IsRealized(native, expanders, index);

	static Task WaitForRealizedItemsAsync(WListViewBase native, List<Expander> expanders, int count) =>
		AssertionExtensions.AssertEventually(
			() => Enumerable.Range(0, count).All(index => IsRealized(native, expanders, index)),
			timeout: 5000,
			message: $"The CollectionView never realized the Expanders of its first {count} items.");

	static Task WaitForItemAtTheTopAsync(WListView native, List<Expander> expanders, int index) =>
		AssertionExtensions.AssertEventually(
			() => IsRealizedAtTheTop(native, expanders, index),
			timeout: 5000,
			message: $"The CollectionView never showed the realized Expander of item {index} at its top.");

	static double GetItemHeight(WListViewBase native, int index) =>
		Assert.IsType<WFrameworkElement>(native.ContainerFromIndex(index), exactMatch: false).ActualHeight;

	static WListViewItem GetItemContainer(WListView native, int index) => Assert.IsType<WListViewItem>(native.ContainerFromIndex(index), exactMatch: false);

	static double[] GetItemContainerHeights(WListView native, int count) => [.. Enumerable.Range(0, count).Select(index => GetItemContainer(native, index).Height)];

	static Task WaitForItemHeightsAsync(WListViewBase native, int count, Func<int, double> getExpectedHeight) =>
		WaitForItemHeightsAsync(native, Enumerable.Range(0, count).ToArray(), getExpectedHeight);

	// The tallest items are the ones a test acted on: they must be realized, so that the wait can't pass without checking them. The others may be virtualized away.
	static Task WaitForItemHeightsAsync(WListViewBase native, int[] indexes, Func<int, double> getExpectedHeight)
	{
		var tallestExpectedHeight = indexes.Max(getExpectedHeight);
		var actedOnIndexes = indexes.Where(index => getExpectedHeight(index) >= tallestExpectedHeight).ToArray();

		return AssertionExtensions.AssertEventually(
			() => indexes.All(index => IsItemAtItsExpectedHeight(native, index, getExpectedHeight(index), mustBeRealized: actedOnIndexes.Contains(index))),
			timeout: 5000,
			message: $"The items never reached their expected heights. Expected {string.Join(", ", indexes.Select(getExpectedHeight))} but they are {string.Join(", ", indexes.Select(index => native.ContainerFromIndex(index) is WFrameworkElement ? GetItemHeight(native, index) : double.NaN))}.");
	}

	static bool IsItemAtItsExpectedHeight(WListViewBase native, int index, double expectedHeight, bool mustBeRealized) =>
		native.ContainerFromIndex(index) is WFrameworkElement
			? Math.Abs(GetItemHeight(native, index) - expectedHeight) <= heightTolerance
			: !mustBeRealized;

	static void AssertItemsAreStackedWithoutGaps(WListView native, int count)
	{
		for (var index = 0; index < count - 1; index++)
		{
			var expectedTopOfNextItem = GetTop(Assert.IsType<WFrameworkElement>(native.ContainerFromIndex(index), exactMatch: false), native) + GetItemHeight(native, index);
			var topOfNextItem = GetTop(Assert.IsType<WFrameworkElement>(native.ContainerFromIndex(index + 1), exactMatch: false), native);
			Assert.InRange(topOfNextItem, expectedTopOfNextItem - heightTolerance, expectedTopOfNextItem + heightTolerance);
		}
	}
}