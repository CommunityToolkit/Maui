using PlatformGridView = Microsoft.UI.Xaml.Controls.GridView;
using PlatformGridViewItem = Microsoft.UI.Xaml.Controls.GridViewItem;
using PlatformItemsControl = Microsoft.UI.Xaml.Controls.ItemsControl;
using PlatformListView = Microsoft.UI.Xaml.Controls.ListView;
using PlatformListViewItem = Microsoft.UI.Xaml.Controls.ListViewItem;

namespace CommunityToolkit.Maui.Views;

public partial class Expander
{
	// A vertical list needs no tapped item: WinUI measures its items again by itself
	static object? FindTappedPlatformItem(CollectionView collectionView, Point? tapLocation)
	{
		if (tapLocation is null)
		{
			return null;
		}

		if (collectionView.Handler?.PlatformView is PlatformListView listView
			&& collectionView.ItemsLayout is LinearItemsLayout linearItemsLayout
			&& linearItemsLayout.Orientation is ItemsLayoutOrientation.Horizontal)
		{
			return FindTappedPlatformItemOfHorizontalList(listView, tapLocation.Value);
		}

		if (collectionView.Handler?.PlatformView is PlatformGridView gridView
			&& collectionView.ItemsLayout is GridItemsLayout gridItemsLayout
			&& gridItemsLayout.Span > 0)
		{
			return FindTappedPlatformItemOfGrid(gridView, tapLocation.Value);
		}

		return null;
	}

	// WinUI's ItemsWrapGrid sizes every item like the first one, so each container of the tapped row gets the Expander's height, and a horizontal list
	// gets it on the tapped item alone, as in v17. The list can scroll before a transition ends, so the container that shows the item by then gets it
	static void ResizeTappedItemOrItsRow(TappedItem tappedItem, double height)
	{
		var collectionView = tappedItem.CollectionView;

		if (collectionView.Handler?.PlatformView is PlatformListView listView
			&& collectionView.ItemsLayout is LinearItemsLayout linearItemsLayout
			&& linearItemsLayout.Orientation is ItemsLayoutOrientation.Horizontal)
		{
			if (listView.ContainerFromItem(tappedItem.PlatformItem) is PlatformListViewItem cell)
			{
				cell.Height = height;
			}
		}
		else if (collectionView.Handler?.PlatformView is PlatformGridView gridView
			&& collectionView.ItemsLayout is GridItemsLayout gridItemsLayout
			&& gridItemsLayout.Span > 0)
		{
			if (gridView.ContainerFromItem(tappedItem.PlatformItem) is PlatformGridViewItem gridViewItem)
			{
				IterateItemsInRow(gridView, gridView.IndexFromContainer(gridViewItem), gridItemsLayout.Span, height);
			}
		}
	}

	static object? FindTappedPlatformItemOfHorizontalList(PlatformListView listView, Point tapLocation)
	{
		foreach (var item in listView.Items)
		{
			if (listView.ContainerFromItem(item) is PlatformListViewItem cell)
			{
				var cellTransform = cell.TransformToVisual(listView);
				var cellPosition = cellTransform.TransformPoint(new Windows.Foundation.Point(0, 0));
				var cellBounds = new Rect(cellPosition.X, cellPosition.Y, cell.ActualWidth, cell.ActualHeight);

				if (cellBounds.Contains(tapLocation))
				{
					return item;
				}
			}
		}

		return null;
	}

	static object? FindTappedPlatformItemOfGrid(PlatformGridView gridView, Point tapLocation)
	{
		for (var i = 0; i < gridView.Items.Count; i++)
		{
			if (gridView.ContainerFromIndex(i) is PlatformGridViewItem gridViewItem)
			{
				var itemTransform = gridViewItem.TransformToVisual(gridView);
				var itemPosition = itemTransform.TransformPoint(new Windows.Foundation.Point(0, 0));
				var itemBounds = new Rect(itemPosition.X, itemPosition.Y, gridViewItem.ActualWidth, gridViewItem.ActualHeight);

				if (itemBounds.Contains(tapLocation))
				{
					return gridView.ItemFromContainer(gridViewItem);
				}
			}
		}

		return null;
	}

	// The random fraction below 1 makes the Height differ from the last one, so that WinUI measures the container again
	static void IterateItemsInRow(PlatformItemsControl gridView, int itemIndex, int totalColumns, double height)
	{
		var rowToIterate = itemIndex / totalColumns;
		var startIndex = rowToIterate * totalColumns;

		for (var i = startIndex; i < startIndex + totalColumns; i++)
		{
			if (i >= gridView.Items.Count)
			{
				break;
			}

			if (gridView.ContainerFromIndex(i) is PlatformGridViewItem cell)
			{
				cell.Height = height + Random.Shared.NextDouble();
			}
		}
	}

	partial void UpdateHeaderAccessibility()
	{
		(ContentGrid.Handler?.PlatformView as ExpanderLayoutPanel)?.UpdateHeaderAccessibility();
	}
}