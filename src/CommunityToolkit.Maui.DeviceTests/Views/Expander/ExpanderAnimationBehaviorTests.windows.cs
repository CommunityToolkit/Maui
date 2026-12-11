using CommunityToolkit.Maui.Views;
using Microsoft.UI.Xaml.Media;
using WFrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using WGridView = Microsoft.UI.Xaml.Controls.GridView;
using WGridViewItem = Microsoft.UI.Xaml.Controls.GridViewItem;
using WRect = Windows.Foundation.Rect;
using WUIElement = Microsoft.UI.Xaml.UIElement;
using WVisibility = Microsoft.UI.Xaml.Visibility;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class ExpanderAnimationBehaviorTests
{
	// On the old Windows CollectionView handler, the Expander gives the tapped row its height only after the transition, as v17 did after a tap with a position
	[Fact]
	public async Task HeaderTapInAGridCollectionViewGivesTheTappedRowItsHeightOnlyAfterTheTransition()
	{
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
			var gridView = Assert.IsType<WGridView>(collectionView.Handler?.PlatformView, exactMatch: false);
			await AssertionExtensions.AssertEventually(() => Enumerable.Range(0, 4).All(index => FindRealizedExpander(gridView, expanders, index) is not null), timeout: layoutTimeout, message: "The CollectionView never realized its four items.");
			var heightsBefore = GetGridItemHeights(gridView);
			var tappedExpander = FindRealizedExpander(gridView, expanders, 3) ?? throw new InvalidOperationException("Item 3 has no realized Expander.");
			using var sampler = new FractionSampler<bool>(tappedExpander, () => GetGridItemHeights(gridView).SequenceEqual(heightsBefore));

			tappedExpander.HandleHeaderTap(new PositionedTappedEventArgs(CenterOf(GetGridItemContainer(gridView, 3), gridView)));

			await WaitForTheTransitionEndAsync(tappedExpander);
			// The grid's cell keeps the first item's height, so the Expander's own layout never changes size mid-run: only the written fraction shows the run
			var midRunSamples = sampler.Samples.Where(static sample => sample.IsInTransition && sample.Fraction is > firstMidRunFraction and < lastMidRunFraction).ToList();
			AotSafeAssert.NotEmpty(midRunSamples);
			Assert.True(midRunSamples.All(static sample => sample.Measure), "A container of the grid got a Height while the transition still ran.");
			var measuredHeight = tappedExpander.Measure(double.PositiveInfinity, double.PositiveInfinity).Height;
			await AssertionExtensions.AssertEventually(
				() => IsInTheRangeOf(measuredHeight, GetGridItemContainer(gridView, 2).Height) && IsInTheRangeOf(measuredHeight, GetGridItemContainer(gridView, 3).Height),
				timeout: layoutTimeout,
				message: $"The containers of the tapped row never got a Height between {measuredHeight} and {measuredHeight + 1}: {string.Join(", ", GetGridItemHeights(gridView))}.");
			Assert.Equal(heightsBefore[0], GetGridItemContainer(gridView, 0).Height);
			Assert.Equal(heightsBefore[1], GetGridItemContainer(gridView, 1).Height);
		});
	}

	static bool IsInTheRangeOf(double measuredHeight, double height) => height >= measuredHeight && height <= measuredHeight + 1;

	static double[] GetGridItemHeights(WGridView gridView) => [.. Enumerable.Range(0, 4).Select(index => GetGridItemContainer(gridView, index).Height)];

	static WGridViewItem GetGridItemContainer(WGridView gridView, int index) => Assert.IsType<WGridViewItem>(gridView.ContainerFromIndex(index), exactMatch: false);

	// WinUI lays out a container before it puts the item's Expander in it, and the template also runs while MAUI measures
	static Expander? FindRealizedExpander(WGridView gridView, List<Expander> expanders, int index) =>
		gridView.ContainerFromIndex(index) is WGridViewItem container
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

	static Point CenterOf(WFrameworkElement container, WFrameworkElement list)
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
	static WFrameworkElement? TryGetOutermostPlatformView(IView view) => (view.Handler?.ContainerView ?? view.Handler?.PlatformView) as WFrameworkElement;

	static WFrameworkElement GetOutermostPlatformView(IView view) => TryGetOutermostPlatformView(view) ?? throw new InvalidOperationException($"{view.GetType().Name} has no platform view.");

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
		TryGetOutermostPlatformView(child) is WFrameworkElement childElement && TryGetOutermostPlatformView(parent) is WFrameworkElement parentElement && ReferenceEquals(VisualTreeHelper.GetParent(childElement), parentElement);

	static Rect GetRectInWindow(WFrameworkElement element) =>
		ToRect(element.TransformToVisual(null).TransformBounds(new WRect(0, 0, element.ActualWidth, element.ActualHeight)));

	static Rect ToRect(WRect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);
}