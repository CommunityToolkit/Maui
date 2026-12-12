using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Layouts;
using Xunit.Sdk;

namespace CommunityToolkit.Maui.DeviceTests;

// An Expander without a controller must lay out like v17's tree did: a ContentView that holds a Grid of two Auto rows. Each row of the tests puts
// an Expander next to that tree in one kind of parent and compares what the platform draws, at the size of the whole Expander and of its parts.
[Category(TestCategory.Expander)]
[Collection(TestCollections.DisableParallelization)]
public class ExpanderLayoutParityTests : CommunityToolkitHandlerTestBase
{
	const double headerHeight = 30;
	const double contentHeight = 120;
	const double hostHeight = 700;

	// Within a platform's rounding of every edge to a whole pixel
	const double tolerance = 0.5;

	const int layoutTimeout = 10_000;
	const int togglesToTry = 3;

	public static TheoryData<ParityHost, ExpandDirection, ParityState, bool> Rows { get; } = BuildRows();

	[Theory]
	[MemberData(nameof(Rows))]
	public async Task ExpanderWithoutAControllerLaysOutLikeV17sTree(ParityHost host, ExpandDirection direction, ParityState state, bool hasPaddingAndMargin)
	{
		// Arrange
		SetupBuilder();
		var pairs = new List<ParityPair>();
		var hostView = CreateHostView(host, () => CreatePair(direction, state is not ParityState.Collapsed and not ParityState.Toggled, hasPaddingAndMargin, pairs));

		await AttachAndRun(new ContentPage { Content = hostView }, async _ =>
		{
			// Act
			await hostView.OnLoadedAsync();

			// Assert
			await AssertionExtensions.AssertEventually(() => pairs.Count > 0 && pairs.All(static pair => ExpanderAnimationBehaviorTests.GetPlatformRect(pair.Grid).Height > 0), timeout: layoutTimeout, message: "The Expander and its neighbour were never laid out.");

			// Arrange
			var pair = pairs[0];

			// Act
			// Assert
			await AssertTheSameLayoutAsync(pair, $"{state} at the start");

			if (state is ParityState.Toggled)
			{
				for (var toggle = 1; toggle <= togglesToTry; toggle++)
				{
					pair.Expander.HandleHeaderTap(new TappedEventArgs(null));
					pair.ReferenceContent.IsVisible = !pair.ReferenceContent.IsVisible;

					await WaitForTheReferenceToMeasureItsNewStateAsync(pair, $"toggle {toggle}");
					await AssertTheSameLayoutAsync(pair, $"toggle {toggle}");
				}
			}
		});
	}

	// Both trees keep their old, matching frames until a layout pass measures v17's grid, and that pass also lays out the Expander, which changed in the same UI-thread turn.
	// UIKit measures a grid with fixed constraints through its layout manager without setting DesiredSize, so the wait reads what the layout manager returned
	static Task WaitForTheReferenceToMeasureItsNewStateAsync(ParityPair pair, string moment)
	{
		var newGridHeight = headerHeight + (pair.ReferenceContent.IsVisible ? contentHeight : 0);
		return AssertionExtensions.AssertEventually(() => Math.Abs(pair.ReferenceGrid.LastMeasuredHeight - newGridHeight) < contentHeight / 2, timeout: layoutTimeout, interval: 50, message: $"v17's tree never measured its new state ({moment}).");
	}

	static async Task AssertTheSameLayoutAsync(ParityPair pair, string moment)
	{
		var mismatch = string.Empty;

		try
		{
			await AssertionExtensions.AssertEventually(() => (mismatch = FindMismatch(pair)).Length is 0, timeout: layoutTimeout, interval: 50, message: $"The Expander never laid out like v17's tree ({moment}).");
		}
		catch (XunitException)
		{
			AotSafeAssert.Equal(string.Empty, $"{moment}: {mismatch}");
		}
	}

	static string FindMismatch(ParityPair pair)
	{
		if (pair.Expander.IsExpanded != pair.ReferenceContent.IsVisible)
		{
			return $"The Expander is {(pair.Expander.IsExpanded ? "expanded" : "collapsed")} but its neighbour's content is {(pair.ReferenceContent.IsVisible ? "shown" : "hidden")}.";
		}

		var expanderRect = ExpanderAnimationBehaviorTests.GetPlatformRect(pair.Expander);
		var referenceRect = ExpanderAnimationBehaviorTests.GetPlatformRect(pair.ReferenceExpander);
		var mismatches = new List<string>();

		AddIfDifferent(mismatches, "Expander size", MoveToOrigin(expanderRect), MoveToOrigin(referenceRect));
		AddIfDifferent(mismatches, "Layout grid", GetPlatformRectRelativeTo(expanderRect, pair.Grid), GetPlatformRectRelativeTo(referenceRect, pair.ReferenceGrid));
		AddIfDifferent(mismatches, "Header", GetPlatformRectRelativeTo(expanderRect, pair.Header), GetPlatformRectRelativeTo(referenceRect, pair.ReferenceHeader));

		var isExpanderContentVisible = ExpanderAnimationBehaviorTests.IsPlatformViewVisible(pair.Content);
		var isReferenceContentVisible = ExpanderAnimationBehaviorTests.IsPlatformViewVisible(pair.ReferenceContent);

		if (isExpanderContentVisible != isReferenceContentVisible)
		{
			mismatches.Add($"Content visibility: {isExpanderContentVisible} against {isReferenceContentVisible}");
		}
		else if (isExpanderContentVisible)
		{
			AddIfDifferent(mismatches, "Content", GetPlatformRectRelativeTo(expanderRect, pair.Content), GetPlatformRectRelativeTo(referenceRect, pair.ReferenceContent));
		}

		return string.Join("; ", mismatches);
	}

	static Rect GetPlatformRectRelativeTo(Rect parentRect, IView view)
	{
		var rect = ExpanderAnimationBehaviorTests.GetPlatformRect(view);
		return new Rect(rect.X - parentRect.X, rect.Y - parentRect.Y, rect.Width, rect.Height);
	}

	static Rect MoveToOrigin(Rect rect) => new(0, 0, rect.Width, rect.Height);

	static void AddIfDifferent(List<string> mismatches, string name, Rect expanderValue, Rect referenceValue)
	{
		if (Math.Abs(expanderValue.X - referenceValue.X) > tolerance
			|| Math.Abs(expanderValue.Y - referenceValue.Y) > tolerance
			|| Math.Abs(expanderValue.Width - referenceValue.Width) > tolerance
			|| Math.Abs(expanderValue.Height - referenceValue.Height) > tolerance)
		{
			mismatches.Add($"{name}: the Expander has {FormatRect(expanderValue)}, v17's tree {FormatRect(referenceValue)}");
		}
	}

	static string FormatRect(Rect rect) => FormattableString.Invariant($"(x {rect.X:0.##}, y {rect.Y:0.##}, w {rect.Width:0.##}, h {rect.Height:0.##})");

	static ParityPair CreatePair(ExpandDirection direction, bool isExpanded, bool hasPaddingAndMargin, List<ParityPair> pairs)
	{
		var header = new Label { Text = "Header", HeightRequest = headerHeight };
		var content = new BoxView { Color = Colors.Red, HeightRequest = contentHeight };
		var expander = new Expander { Direction = direction, IsExpanded = isExpanded, Header = header, Content = content };

		var referenceHeader = new Label { Text = "Header", HeightRequest = headerHeight };
		var referenceContent = new BoxView { Color = Colors.Red, HeightRequest = contentHeight, IsVisible = isExpanded };
		var referenceGrid = new GridThatRecordsItsLastMeasuredHeight
		{
			RowDefinitions =
			{
				new RowDefinition(GridLength.Auto),
				new RowDefinition(GridLength.Auto)
			}
		};
		referenceGrid.Background = referenceGrid.BackgroundColor = null;
		referenceGrid.Add(referenceHeader);
		referenceGrid.Add(referenceContent);
		referenceGrid.SetRow(referenceHeader, direction is ExpandDirection.Down ? 0 : 1);
		referenceGrid.SetRow(referenceContent, direction is ExpandDirection.Down ? 1 : 0);
		var referenceExpander = new ContentView { Content = referenceGrid };

		if (hasPaddingAndMargin)
		{
			expander.Padding = referenceExpander.Padding = new Thickness(6, 8, 10, 12);
			expander.Margin = referenceExpander.Margin = new Thickness(4);
		}

		var pair = new ParityPair(expander, header, content, referenceExpander, referenceGrid, referenceHeader, referenceContent);
		pairs.Add(pair);

		return pair;
	}

	static View CreateHostView(ParityHost host, Func<ParityPair> createPair)
	{
		static VerticalStackLayout CreateStack(ParityPair pair) => new() { Children = { pair.Expander, pair.ReferenceExpander } };

		switch (host)
		{
			case ParityHost.VerticalStackLayout:
				return CreateStack(createPair());

			case ParityHost.GridStarRow:
				var pair = createPair();
				var grid = new Grid
				{
					HeightRequest = hostHeight,
					RowDefinitions =
					{
						new RowDefinition(GridLength.Star),
						new RowDefinition(GridLength.Star)
					}
				};
				grid.Add(pair.Expander);
				grid.Add(pair.ReferenceExpander);
				grid.SetRow(pair.ReferenceExpander, 1);

				return grid;

			case ParityHost.ScrollView:
				return new ScrollView { HeightRequest = hostHeight, Content = CreateStack(createPair()) };

			case ParityHost.CollectionViewItem:
				return new CollectionView
				{
					HeightRequest = hostHeight,
					ItemsSource = new[] { 0 },
					ItemTemplate = new DataTemplate(() => CreateStack(createPair()))
				};

			case ParityHost.Border:
				return new Border { Content = CreateStack(createPair()) };

			default:
				throw new NotSupportedException($"{host} is not a host of these tests");
		}
	}

	static TheoryData<ParityHost, ExpandDirection, ParityState, bool> BuildRows()
	{
		var rows = new TheoryData<ParityHost, ExpandDirection, ParityState, bool>();

		foreach (var host in Enum.GetValues<ParityHost>())
		{
			foreach (var direction in new[] { ExpandDirection.Down, ExpandDirection.Up })
			{
				foreach (var state in Enum.GetValues<ParityState>())
				{
					foreach (var hasPaddingAndMargin in new[] { false, true })
					{
						rows.Add(host, direction, state, hasPaddingAndMargin);
					}
				}
			}
		}

		return rows;
	}

	public enum ParityHost
	{
		VerticalStackLayout,
		GridStarRow,
		ScrollView,
		CollectionViewItem,
		Border
	}

	public enum ParityState
	{
		Expanded,
		Collapsed,
		Toggled
	}

	// Lays out exactly like a Grid, because the stock GridLayoutManager does all the work
	public sealed class GridThatRecordsItsLastMeasuredHeight : Grid
	{
		public double LastMeasuredHeight { get; private set; } = double.NaN;

		protected override ILayoutManager CreateLayoutManager() => new HeightRecordingLayoutManager(this, new GridLayoutManager(this));

		sealed class HeightRecordingLayoutManager(GridThatRecordsItsLastMeasuredHeight grid, ILayoutManager stockLayoutManager) : ILayoutManager
		{
			public Size Measure(double widthConstraint, double heightConstraint)
			{
				var measuredSize = stockLayoutManager.Measure(widthConstraint, heightConstraint);
				grid.LastMeasuredHeight = measuredSize.Height;
				return measuredSize;
			}

			public Size ArrangeChildren(Rect bounds) => stockLayoutManager.ArrangeChildren(bounds);
		}
	}

	public sealed record ParityPair(Expander Expander, View Header, View Content, ContentView ReferenceExpander, GridThatRecordsItsLastMeasuredHeight ReferenceGrid, View ReferenceHeader, View ReferenceContent)
	{
		// Reaches the grid through public API, the way an app can
		public View Grid => (View)((ContentView)Expander).Content;
	}
}