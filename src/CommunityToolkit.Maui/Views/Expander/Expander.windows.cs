using PlatformGridView = Microsoft.UI.Xaml.Controls.GridView;
using PlatformGridViewItem = Microsoft.UI.Xaml.Controls.GridViewItem;
using PlatformItemsControl = Microsoft.UI.Xaml.Controls.ItemsControl;

namespace CommunityToolkit.Maui.Views;

public partial class Expander
{
	// WinUI's ItemsWrapGrid sizes every item like the first one, so each container of the tapped row gets the Expander's height.
	// A CollectionView with a LinearItemsLayout needs nothing: WinUI measures its items again by itself
	static void ForceUpdateCellSize(CollectionView collectionView, Size size, Point? tapLocation)
	{
		if (tapLocation is null
			|| collectionView.Handler?.PlatformView is not PlatformGridView gridView
			|| collectionView.ItemsLayout is not GridItemsLayout { Span: > 0 } gridItemsLayout)
		{
			return;
		}

		for (var i = 0; i < gridView.Items.Count; i++)
		{
			if (gridView.ContainerFromIndex(i) is PlatformGridViewItem gridViewItem)
			{
				var itemTransform = gridViewItem.TransformToVisual(gridView);
				var itemPosition = itemTransform.TransformPoint(new Windows.Foundation.Point(0, 0));
				var itemBounds = new Rect(itemPosition.X, itemPosition.Y, gridViewItem.ActualWidth, gridViewItem.ActualHeight);

				if (itemBounds.Contains(tapLocation.Value))
				{
					IterateItemsInRow(gridView, i, gridItemsLayout.Span, size.Height);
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
