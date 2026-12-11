using PlatformGridView = Microsoft.UI.Xaml.Controls.GridView;
using PlatformGridViewItem = Microsoft.UI.Xaml.Controls.GridViewItem;
using PlatformItemsControl = Microsoft.UI.Xaml.Controls.ItemsControl;
using PlatformListView = Microsoft.UI.Xaml.Controls.ListView;
using PlatformListViewItem = Microsoft.UI.Xaml.Controls.ListViewItem;

namespace CommunityToolkit.Maui.Views;

public partial class Expander
{
	// WinUI's ItemsWrapGrid sizes every item like the first one, so each container of the tapped row gets the Expander's height.
	// A horizontal list gets the height on the tapped item alone, as in v17. A vertical list needs nothing: WinUI measures its items again by itself
	static void ForceUpdateCellSize(CollectionView collectionView, Size size, Point? tapLocation)
	{
		if (tapLocation is null)
		{
			return;
		}

		if (collectionView.Handler?.PlatformView is PlatformListView listView
			&& collectionView.ItemsLayout is LinearItemsLayout linearItemsLayout
			&& linearItemsLayout.Orientation is ItemsLayoutOrientation.Horizontal)
		{
			ResizeTappedItemOfHorizontalList(listView, size.Height, tapLocation.Value);
		}
		else if (collectionView.Handler?.PlatformView is PlatformGridView gridView
			&& collectionView.ItemsLayout is GridItemsLayout gridItemsLayout
			&& gridItemsLayout.Span > 0)
		{
			ResizeTappedRowOfGrid(gridView, gridItemsLayout.Span, size.Height, tapLocation.Value);
		}
	}

	static void ResizeTappedItemOfHorizontalList(PlatformListView listView, double height, Point tapLocation)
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
					cell.Height = height;
					break;
				}
			}
		}
	}

	static void ResizeTappedRowOfGrid(PlatformGridView gridView, int span, double height, Point tapLocation)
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
					IterateItemsInRow(gridView, i, span, height);
					break;
				}
			}
		}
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
