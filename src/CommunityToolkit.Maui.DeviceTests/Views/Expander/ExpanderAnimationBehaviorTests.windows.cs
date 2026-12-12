using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.Views;
using Microsoft.UI.Xaml.Media;
using WFrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using WGridView = Microsoft.UI.Xaml.Controls.GridView;
using WGridViewItem = Microsoft.UI.Xaml.Controls.GridViewItem;
using WListView = Microsoft.UI.Xaml.Controls.ListView;
using WListViewBase = Microsoft.UI.Xaml.Controls.ListViewBase;
using WRect = Windows.Foundation.Rect;
using WUIElement = Microsoft.UI.Xaml.UIElement;
using WVisibility = Microsoft.UI.Xaml.Visibility;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class ExpanderAnimationBehaviorTests
{
	// Long enough that the scroll and its layout always land while the transition still runs
	const uint runLengthThatOutlastsAScroll = 5_000;

	// On the old Windows CollectionView handler, the Expander gives the tapped row its height only after the transition, as v17 did after a tap with a position
	[Fact]
	public async Task HeaderTapInAGridCollectionViewGivesTheTappedRowItsHeightOnlyAfterTheTransition()
	{
		// Arrange
		SetupBuilder();
		var expanders = new List<Expander>();
		var collectionView = new CollectionView
		{
			WidthRequest = 300,
			HeightRequest = 500,
			ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical),
			ItemsSource = Enumerable.Range(0, 4).Select(static index => $"Item {index}").ToList(),
			ItemTemplate = new DataTemplate(() =>
			{
				var expander = CreateExpander();
				expanders.Add(expander);
				return expander;
			})
		};

		await HostInAPageAsync(collectionView, async _ =>
		{
			// Act
			var gridView = Assert.IsType<WGridView>(collectionView.Handler?.PlatformView, exactMatch: false);

			// Assert
			await AssertionExtensions.AssertEventually(() => Enumerable.Range(0, 4).All(index => FindRealizedExpander(gridView, expanders, index) is not null), timeout: layoutTimeout, message: "The CollectionView never realized its four items.");

			// Arrange
			var heightsBefore = GetGridItemHeights(gridView);

			// Act
			var tappedExpander = FindRealizedExpander(gridView, expanders, 3) ?? throw new InvalidOperationException("Item 3 has no realized Expander.");
			using var sampler = new FractionSampler<bool>(tappedExpander, () => GetGridItemHeights(gridView).SequenceEqual(heightsBefore));

			tappedExpander.HandleHeaderTap(new PositionedTappedEventArgs(GetCenterInList(GetGridItemContainer(gridView, 3), gridView)));

			await WaitForTheTransitionEndAsync(tappedExpander);
			// The grid's cell keeps the first item's height, so the Expander's own layout never changes size mid-run: only the written fraction shows the run
			var midRunSamples = sampler.Samples.Where(static sample => sample.IsInTransition && sample.Fraction is > lowestMidRunFraction and < highestMidRunFraction).ToList();

			// Assert
			AotSafeAssert.NotEmpty(midRunSamples);
			Assert.True(midRunSamples.All(static sample => sample.Value), "A container of the grid got a Height while the transition still ran.");

			// Act
			var measuredHeight = tappedExpander.Measure(double.PositiveInfinity, double.PositiveInfinity).Height;

			// Assert
			await AssertionExtensions.AssertEventually(
				() => IsTheMeasuredHeightPlusAFractionBelowOne(GetGridItemContainer(gridView, 2).Height, measuredHeight) && IsTheMeasuredHeightPlusAFractionBelowOne(GetGridItemContainer(gridView, 3).Height, measuredHeight),
				timeout: layoutTimeout,
				message: $"The containers of the tapped row never got a Height between {measuredHeight} and {measuredHeight + 1}: {string.Join(", ", GetGridItemHeights(gridView))}.");
			Assert.Equal(heightsBefore[0], GetGridItemContainer(gridView, 0).Height);
			Assert.Equal(heightsBefore[1], GetGridItemContainer(gridView, 1).Height);
		});
	}

	[Fact]
	public Task HeaderTapInAHorizontalCollectionViewThatScrollsMidRunResizesTheTappedItem() =>
		AssertTheTappedRowGetsTheHeightAfterAScrollMidRunAsync<WListView>(new LinearItemsLayout(ItemsLayoutOrientation.Horizontal), itemsPerRow: 1, tappedIndex: 1);

	[Fact]
	public Task HeaderTapInAGridCollectionViewThatScrollsMidRunResizesTheTappedRow() =>
		AssertTheTappedRowGetsTheHeightAfterAScrollMidRunAsync<WGridView>(new GridItemsLayout(2, ItemsLayoutOrientation.Vertical), itemsPerRow: 2, tappedIndex: 3);

	// The old Windows CollectionView handler resizes the tapped item after the transition. Scrolling the tapped row to the start moves the next row under the tap's
	// position, as a user's scroll during the animation does, so the resize must go to the item that was tapped, not to the one under that position now
	async Task AssertTheTappedRowGetsTheHeightAfterAScrollMidRunAsync<TPlatformList>(IItemsLayout itemsLayout, int itemsPerRow, int tappedIndex) where TPlatformList : WListViewBase
	{
		SetupBuilder();
		var expanders = new List<Expander>();
		var collectionView = new CollectionView
		{
			WidthRequest = 300,
			HeightRequest = 500,
			ItemsLayout = itemsLayout,
			ItemsSource = Enumerable.Range(0, 60).Select(static index => $"Item {index}").ToList(),
			ItemTemplate = new DataTemplate(() =>
			{
				var expander = CreateExpander();

				// A fixed width keeps the other items of a horizontal list in place while the tapped one expands
				expander.WidthRequest = 100;
				expander.Behaviors.OfType<ExpanderAnimationBehavior>().Single().ExpandingLength = runLengthThatOutlastsAScroll;
				expanders.Add(expander);
				return expander;
			})
		};

		await HostInAPageAsync(collectionView, async _ =>
		{
			var list = Assert.IsType<TPlatformList>(collectionView.Handler?.PlatformView, exactMatch: false);
			await AssertionExtensions.AssertEventually(
				() => FindRealizedExpander(list, expanders, tappedIndex) is Expander expander && GetGrid(expander).Width > 0
					&& FindRealizedExpander(list, expanders, tappedIndex + itemsPerRow) is not null
					&& list.ContainerFromIndex(tappedIndex) is WFrameworkElement tappedContainer && FindIndexOfTheItemAt(list, GetCenterInList(tappedContainer, list)) == tappedIndex,
				timeout: layoutTimeout,
				message: "The CollectionView never laid out the tapped row and the row after it.");
			var tappedExpander = FindRealizedExpander(list, expanders, tappedIndex) ?? throw new InvalidOperationException($"Item {tappedIndex} has no realized Expander.");
			var tapPosition = GetCenterInList(GetItemContainer(list, tappedIndex), list);
			var resizeCountBeforeTheTap = tappedExpander.ItemsViewResizeCount;

			tappedExpander.HandleHeaderTap(new PositionedTappedEventArgs(tapPosition));
			collectionView.ScrollTo(tappedIndex - tappedIndex % itemsPerRow, position: ScrollToPosition.Start, animate: false);

			await AssertionExtensions.AssertEventually(
				() => FindIndexOfTheItemAt(list, tapPosition) is int index && index / itemsPerRow != tappedIndex / itemsPerRow && list.ContainerFromIndex(tappedIndex) is not null,
				timeout: layoutTimeout,
				interval: 20,
				message: "The scroll never moved another row under the tap's position.");
			Assert.True(IsInTransition(tappedExpander), "The transition ended before the scroll, so this run can't tell the tapped row from the row under the tap's position.");
			AotSafeAssert.Equal(resizeCountBeforeTheTap, tappedExpander.ItemsViewResizeCount);
			var rowUnderTheTap = GetIndexesOfTheRowOf(FindIndexOfTheItemAt(list, tapPosition) ?? throw new InvalidOperationException("No item is under the tap's position."), itemsPerRow);
			var heightsOfTheRowUnderTheTapBefore = GetItemContainerHeights(list, rowUnderTheTap);

			await AssertionExtensions.AssertEventually(() => tappedExpander.ItemsViewResizeCount > resizeCountBeforeTheTap, timeout: transitionEndTimeout, interval: 20, message: "The Expander never resized its row after the transition.");

			var measuredHeight = tappedExpander.Measure(double.PositiveInfinity, double.PositiveInfinity).Height;
			var heightsOfTheTappedRow = GetItemContainerHeights(list, GetIndexesOfTheRowOf(tappedIndex, itemsPerRow));
			Assert.True(heightsOfTheTappedRow.All(height => IsTheMeasuredHeightPlusAFractionBelowOne(height, measuredHeight)),
				$"The containers of the tapped row didn't get a Height between {measuredHeight} and {measuredHeight + 1}: {string.Join(", ", heightsOfTheTappedRow)}. The row under the tap's position has {string.Join(", ", GetItemContainerHeights(list, rowUnderTheTap))}.");
			AotSafeAssert.SequenceEqual(heightsOfTheRowUnderTheTapBefore, GetItemContainerHeights(list, rowUnderTheTap));
		});
	}

	static int? FindIndexOfTheItemAt(WListViewBase list, Point position)
	{
		for (var index = 0; index < list.Items.Count; index++)
		{
			if (list.ContainerFromIndex(index) is WFrameworkElement container)
			{
				var topLeft = container.TransformToVisual(list).TransformPoint(new Windows.Foundation.Point(0, 0));

				if (new Rect(topLeft.X, topLeft.Y, container.ActualWidth, container.ActualHeight).Contains(position))
				{
					return index;
				}
			}
		}

		return null;
	}

	static int[] GetIndexesOfTheRowOf(int index, int itemsPerRow) => [.. Enumerable.Range(index - index % itemsPerRow, itemsPerRow)];

	static double[] GetItemContainerHeights(WListViewBase list, int[] indexes) => [.. indexes.Select(index => GetItemContainer(list, index).Height)];

	static WFrameworkElement GetItemContainer(WListViewBase list, int index) => Assert.IsType<WFrameworkElement>(list.ContainerFromIndex(index), exactMatch: false);

	static bool IsTheMeasuredHeightPlusAFractionBelowOne(double height, double measuredHeight) => height >= measuredHeight && height <= measuredHeight + 1;

	static double[] GetGridItemHeights(WGridView gridView) => [.. Enumerable.Range(0, 4).Select(index => GetGridItemContainer(gridView, index).Height)];

	static WGridViewItem GetGridItemContainer(WGridView gridView, int index) => Assert.IsType<WGridViewItem>(gridView.ContainerFromIndex(index), exactMatch: false);

	// WinUI lays out a container before it puts the item's Expander in it, and the template also runs while MAUI measures
	static Expander? FindRealizedExpander(WListViewBase list, List<Expander> expanders, int index) =>
		list.ContainerFromIndex(index) is Microsoft.UI.Xaml.DependencyObject container
			? expanders.LastOrDefault(expander => Equals(expander.BindingContext, $"Item {index}")
				&& expander.Handler?.PlatformView is Microsoft.UI.Xaml.DependencyObject platformView
				&& IsVisualDescendant(platformView, container))
			: null;

	static bool IsVisualDescendant(Microsoft.UI.Xaml.DependencyObject element, Microsoft.UI.Xaml.DependencyObject ancestor)
	{
		for (var current = element; current is not null; current = VisualTreeHelper.GetParent(current))
		{
			if (ReferenceEquals(current, ancestor))
			{
				return true;
			}
		}

		return false;
	}

	static Point GetCenterInList(WFrameworkElement container, WFrameworkElement list)
	{
		var topLeft = container.TransformToVisual(list).TransformPoint(new Windows.Foundation.Point(0, 0));
		return new Point(topLeft.X + container.ActualWidth / 2, topLeft.Y + container.ActualHeight / 2);
	}

	// MAUI only provides a pointer position for a real pointer tap
	sealed class PositionedTappedEventArgs(Point position) : TappedEventArgs(null)
	{
		public override Point? GetPosition(Element? relativeTo) => position;
	}

	// The element that .NET MAUI positions: the container when the handler has one, as for a view with a Shadow
	static WFrameworkElement? FindOutermostPlatformView(IView view) => (view.Handler?.ContainerView ?? view.Handler?.PlatformView) as WFrameworkElement;

	static WFrameworkElement GetOutermostPlatformView(IView view) => FindOutermostPlatformView(view) ?? throw new InvalidOperationException($"{view.GetType().Name} has no platform view.");

	internal static bool IsPlatformViewVisible(IView view) => GetOutermostPlatformView(view).Visibility == WVisibility.Visible;

	internal static Rect GetPlatformRect(IView view) => GetRectInWindow(GetOutermostPlatformView(view));

	// WinUI draws an element only inside the Clip of every ancestor
	static Rect? GetVisibleRect(IView view)
	{
		var element = GetOutermostPlatformView(view);

		if (!element.IsLoaded || element.Visibility != WVisibility.Visible)
		{
			return null;
		}

		Rect? visibleRect = GetRectInWindow(element);

		for (var ancestor = VisualTreeHelper.GetParent(element); ancestor is not null && visibleRect is Rect rect; ancestor = VisualTreeHelper.GetParent(ancestor))
		{
			if (ancestor is WUIElement { Clip: RectangleGeometry clip } clippingElement)
			{
				var clipRect = ToRect(clippingElement.TransformToVisual(null).TransformBounds(clip.Rect));
				visibleRect = rect.IntersectsWith(clipRect) ? rect.Intersect(clipRect) : null;
			}
		}

		return visibleRect;
	}

	static Rect? GetPlatformClip(IView view) =>
		GetOutermostPlatformView(view).Clip is RectangleGeometry clip ? ToRect(clip.Rect) : null;

	static bool IsDirectPlatformChild(IView child, IView parent) =>
		FindOutermostPlatformView(child) is WFrameworkElement childElement && FindOutermostPlatformView(parent) is WFrameworkElement parentElement && ReferenceEquals(VisualTreeHelper.GetParent(childElement), parentElement);

	static Rect GetRectInWindow(WFrameworkElement element) =>
		ToRect(element.TransformToVisual(null).TransformBounds(new WRect(0, 0, element.ActualWidth, element.ActualHeight)));

	static Rect ToRect(WRect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);
}