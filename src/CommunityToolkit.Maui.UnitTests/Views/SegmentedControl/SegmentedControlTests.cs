using System.Collections.ObjectModel;
using System.Collections.Specialized;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.UnitTests.Mocks;
using CommunityToolkit.Maui.Views;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class SegmentedControlTests : BaseViewTest
{
	[Fact]
	public void DefaultValues()
	{
		var segmentedControl = new SegmentedControl();

		Assert.Empty(segmentedControl.Segments);
		Assert.Equal(-1, segmentedControl.SelectedIndex);
		Assert.Null(segmentedControl.TextColor);
		Assert.Null(segmentedControl.SelectedTextColor);
		Assert.Null(segmentedControl.SelectedSegmentColor);
		Assert.Equal(BindingMode.TwoWay, SegmentedControl.SelectedIndexProperty.DefaultBindingMode);
	}

	[Fact]
	public void NullSegmentsBecomeEmpty()
	{
		var segmentedControl = new SegmentedControl
		{
			Segments = ["Day", "Week"],
		};

		segmentedControl.Segments = null;

		Assert.Empty(segmentedControl.Segments);
	}

	[Theory]
	[InlineData(-2, -1)]
	[InlineData(-1, -1)]
	[InlineData(0, 0)]
	[InlineData(2, 2)]
	[InlineData(3, -1)]
	public void SelectedIndexIsCoercedToASegmentOrMinusOne(int selectedIndex, int expectedSelectedIndex)
	{
		var segmentedControl = new SegmentedControl
		{
			Segments = ["Day", "Week", "Month"],
		};

		segmentedControl.SelectedIndex = selectedIndex;

		Assert.Equal(expectedSelectedIndex, segmentedControl.SelectedIndex);
	}

	[Fact]
	public void SelectedIndexSetBeforeSegmentsIsKept()
	{
		var segmentedControl = new SegmentedControl
		{
			SelectedIndex = 1,
			Segments = ["Day", "Week", "Month"],
		};

		Assert.Equal(1, segmentedControl.SelectedIndex);
	}

	[Fact]
	public void SelectedIndexIsClearedWhenNewSegmentsDoNotContainIt()
	{
		var segmentedControl = new SegmentedControl
		{
			Segments = ["Day", "Week", "Month"],
			SelectedIndex = 2,
		};

		segmentedControl.Segments = ["Day", "Week"];

		Assert.Equal(-1, segmentedControl.SelectedIndex);
	}

	[Fact]
	public void SelectedIndexIsClearedWhenItsSegmentIsRemovedFromTheCollection()
	{
		ObservableCollection<string> segments = ["Day", "Week", "Month"];
		var segmentedControl = new SegmentedControl
		{
			Segments = segments,
			SelectedIndex = 2,
		};

		segments.RemoveAt(2);

		Assert.Equal(-1, segmentedControl.SelectedIndex);
	}

	[Fact]
	public void SelectedIndexIsClearedAndSelectionChangedIsRaisedWhenANonFinalSelectedSegmentIsRemoved()
	{
		ObservableCollection<string> segments = ["Day", "Week", "Month"];
		var segmentedControl = new SegmentedControl
		{
			Segments = segments,
			SelectedIndex = 1,
		};
		SegmentedControlSelectionChangedEventArgs? selectionChangedEventArgs = null;
		segmentedControl.SelectionChanged += (_, e) => selectionChangedEventArgs = e;

		segments.Remove("Week");

		Assert.Equal(-1, segmentedControl.SelectedIndex);
		Assert.NotNull(selectionChangedEventArgs);
		Assert.Equal(1, selectionChangedEventArgs.PreviousSelectedIndex);
		Assert.Equal(-1, selectionChangedEventArgs.SelectedIndex);
	}

	[Fact]
	public void SelectedIndexFollowsItsSegmentWhenOtherSegmentsAreInsertedRemovedOrMoved()
	{
		ObservableCollection<string> segments = ["Day", "Week", "Month"];
		var segmentedControl = new SegmentedControl
		{
			Segments = segments,
			SelectedIndex = 1,
		};

		segments.Insert(0, "Hour");
		Assert.Equal(2, segmentedControl.SelectedIndex);

		segments.Remove("Day");
		Assert.Equal(1, segmentedControl.SelectedIndex);

		segments.Move(1, 2);
		Assert.Equal(2, segmentedControl.SelectedIndex);

		segments.Move(0, 2);
		Assert.Equal(1, segmentedControl.SelectedIndex);

		Assert.Equal("Week", segments[segmentedControl.SelectedIndex]);
	}

	[Fact]
	public void SelectedIndexFollowsItsSegmentWhenAnEarlierRangeIsReplacedByMoreSegments()
	{
		var segments = new ReplaceableSegments(["Day", "Week", "Month"]);
		var segmentedControl = new SegmentedControl
		{
			Segments = segments,
			SelectedIndex = 2,
		};

		segments.ReplaceRange(1, 1, ["Mon", "Tue"]);

		Assert.Equal(3, segmentedControl.SelectedIndex);
	}

	[Fact]
	public void SelectedIndexIsClearedWhenItsSegmentIsReplacedByAShorterRange()
	{
		var segments = new ReplaceableSegments(["Day", "Week", "Month"]);
		var segmentedControl = new SegmentedControl
		{
			Segments = segments,
			SelectedIndex = 1,
		};

		segments.ReplaceRange(0, 2, ["Hour"]);

		Assert.Equal(-1, segmentedControl.SelectedIndex);
	}

	[Fact]
	public void SelectedIndexIsClearedWhenTheCollectionIsCleared()
	{
		ObservableCollection<string> segments = ["Day", "Week", "Month"];
		var segmentedControl = new SegmentedControl
		{
			Segments = segments,
			SelectedIndex = 0,
		};

		segments.Clear();
		segments.Add("Year");

		Assert.Equal(-1, segmentedControl.SelectedIndex);
	}

	[Fact]
	public void SelectedIndexIsClearedWhenSegmentsAreReplacedByAnEmptyCollection()
	{
		var segmentedControl = new SegmentedControl
		{
			Segments = ["Day", "Week", "Month"],
			SelectedIndex = 0,
		};

		segmentedControl.Segments = new ObservableCollection<string>();

		Assert.Equal(-1, segmentedControl.SelectedIndex);
	}

	[Fact]
	public void SelectedIndexSetBeforeAnEmptyCollectionIsKeptUntilItsSegmentIsAdded()
	{
		var viewModel = new SelectedIndexViewModel { SelectedIndex = 2 };
		ObservableCollection<string> segments = [];
		var segmentedControl = new SegmentedControl
		{
			BindingContext = viewModel,
		};
		segmentedControl.SetBinding(SegmentedControl.SelectedIndexProperty, static (SelectedIndexViewModel source) => source.SelectedIndex, BindingMode.TwoWay);

		segmentedControl.Segments = segments;
		segments.Add("Day");
		segments.Add("Week");
		segments.Add("Month");

		Assert.Equal(2, segmentedControl.SelectedIndex);
		Assert.Equal(2, viewModel.SelectedIndex);
	}

	[Fact]
	public void SelectedIndexKeepsFollowingAOneWayBindingAfterTheControlAdjustsIt()
	{
		var viewModel = new SelectedIndexViewModel { SelectedIndex = 1 };
		ObservableCollection<string> segments = ["Day", "Week", "Month"];
		var segmentedControl = new SegmentedControl
		{
			Segments = segments,
			BindingContext = viewModel,
		};
		segmentedControl.SetBinding(SegmentedControl.SelectedIndexProperty, static (SelectedIndexViewModel source) => source.SelectedIndex, BindingMode.OneWay);

		segments.Insert(0, "Hour");
		Assert.Equal(2, segmentedControl.SelectedIndex);

		viewModel.SelectedIndex = 3;
		Assert.Equal(3, segmentedControl.SelectedIndex);
	}

	[Fact]
	public void SelectedIndexKeepsFollowingAOneWayBindingAfterTheUserSelectsASegment()
	{
		var viewModel = new SelectedIndexViewModel { SelectedIndex = 0 };
		var segmentedControl = new SegmentedControl
		{
			Segments = ["Day", "Week", "Month"],
			BindingContext = viewModel,
		};
		segmentedControl.SetBinding(SegmentedControl.SelectedIndexProperty, static (SelectedIndexViewModel source) => source.SelectedIndex, BindingMode.OneWay);

		((ISegmentedControl)segmentedControl).SelectedIndex = 2;
		Assert.Equal(2, segmentedControl.SelectedIndex);

		viewModel.SelectedIndex = 1;
		Assert.Equal(1, segmentedControl.SelectedIndex);
	}

	[Fact]
	public void ControlsThatShareTheSegmentsAndATwoWaySourceKeepTheSameSegmentSelected()
	{
		var viewModel = new SelectedIndexViewModel { SelectedIndex = 1 };
		ObservableCollection<string> segments = ["Day", "Week", "Month"];
		var firstSegmentedControl = new SegmentedControl { Segments = segments, BindingContext = viewModel };
		var secondSegmentedControl = new SegmentedControl { Segments = segments, BindingContext = viewModel };
		firstSegmentedControl.SetBinding(SegmentedControl.SelectedIndexProperty, static (SelectedIndexViewModel source) => source.SelectedIndex);
		secondSegmentedControl.SetBinding(SegmentedControl.SelectedIndexProperty, static (SelectedIndexViewModel source) => source.SelectedIndex);

		segments.Insert(0, "Hour");

		Assert.Equal(2, viewModel.SelectedIndex);
		Assert.Equal(2, firstSegmentedControl.SelectedIndex);
		Assert.Equal(2, secondSegmentedControl.SelectedIndex);
	}

	[Fact]
	public void ControlsThatShareSegmentsWithEqualLabelsAndATwoWaySourceFollowAMovedSegment()
	{
		var viewModel = new SelectedIndexViewModel { SelectedIndex = 0 };
		ObservableCollection<string> segments = ["Day", "Day", "Week"];
		var firstSegmentedControl = new SegmentedControl { Segments = segments, BindingContext = viewModel };
		var secondSegmentedControl = new SegmentedControl { Segments = segments, BindingContext = viewModel };
		firstSegmentedControl.SetBinding(SegmentedControl.SelectedIndexProperty, static (SelectedIndexViewModel source) => source.SelectedIndex);
		secondSegmentedControl.SetBinding(SegmentedControl.SelectedIndexProperty, static (SelectedIndexViewModel source) => source.SelectedIndex);

		segments.Move(0, 1);

		Assert.Equal(1, viewModel.SelectedIndex);
		Assert.Equal(1, firstSegmentedControl.SelectedIndex);
		Assert.Equal(1, secondSegmentedControl.SelectedIndex);
	}

	[Fact]
	public void ControlThatGetsTheSegmentsWhileTheyNotifyAChangeFollowsLaterChanges()
	{
		ObservableCollection<string> segments = ["Day", "Week"];
		var secondSegmentedControl = new SegmentedControl();

		// Subscribed before the first control, so the second control gets the segments before the first control processes the notification
		segments.CollectionChanged += (_, _) =>
		{
			if (secondSegmentedControl.Segments.Count is 0)
			{
				secondSegmentedControl.Segments = segments;
			}
		};
		var firstSegmentedControl = new SegmentedControl { Segments = segments, SelectedIndex = 0 };

		segments.Add("Month");
		secondSegmentedControl.SelectedIndex = 1;
		segments.Insert(0, "Hour");

		Assert.Equal(1, firstSegmentedControl.SelectedIndex);
		Assert.Equal(2, secondSegmentedControl.SelectedIndex);
	}

	[Fact]
	public void SegmentsThatASelectionChangedHandlerInsertsKeepTheSelectedSegment()
	{
		ObservableCollection<string> segments = ["Day", "Week"];
		var segmentedControl = new SegmentedControl { Segments = segments };
		segmentedControl.SelectionChanged += (_, e) =>
		{
			if (e.SelectedIndex is 0)
			{
				segments.Insert(0, "Hour");
				segments.Insert(0, "Minute");
			}
		};

		segmentedControl.SelectedIndex = 0;

		Assert.Equal(2, segmentedControl.SelectedIndex);
		Assert.Equal("Day", segments[segmentedControl.SelectedIndex]);
	}

	[Fact]
	public void SegmentsThatASelectionChangedHandlerInsertsAndRemovesAgainKeepTheSelectedSegment()
	{
		ObservableCollection<string> segments = ["Day", "Week"];
		var segmentedControl = new SegmentedControl { Segments = segments };
		var selectionChangedCount = 0;
		segmentedControl.SelectionChanged += (_, e) =>
		{
			selectionChangedCount++;
			if (e.SelectedIndex is 0 && selectionChangedCount is 1)
			{
				segments.Insert(0, "Hour");
				segments.RemoveAt(0);
			}
		};

		segmentedControl.SelectedIndex = 0;

		Assert.Equal(0, segmentedControl.SelectedIndex);
		Assert.Equal("Day", segments[segmentedControl.SelectedIndex]);
	}

	[Fact]
	public void SelectionChangedReportsThePreviousAndNewIndex()
	{
		var segmentedControl = new SegmentedControl
		{
			Segments = ["Day", "Week", "Month"],
		};
		SegmentedControlSelectionChangedEventArgs? selectionChangedEventArgs = null;
		segmentedControl.SelectionChanged += (_, e) => selectionChangedEventArgs = e;

		segmentedControl.SelectedIndex = 1;

		Assert.NotNull(selectionChangedEventArgs);
		Assert.Equal(-1, selectionChangedEventArgs.PreviousSelectedIndex);
		Assert.Equal(1, selectionChangedEventArgs.SelectedIndex);
	}

	[Fact]
	public void SelectionChangedIsNotRaisedWhenTheIndexDoesNotChange()
	{
		var segmentedControl = new SegmentedControl
		{
			Segments = ["Day", "Week", "Month"],
			SelectedIndex = 1,
		};
		var selectionChangedCount = 0;
		segmentedControl.SelectionChanged += (_, _) => selectionChangedCount++;

		segmentedControl.SelectedIndex = 1;

		Assert.Equal(0, selectionChangedCount);
	}

	[Fact]
	public void HandlerUpdatesSegmentsWhenTheCollectionChanges()
	{
		ObservableCollection<string> segments = ["Day", "Week"];
		var segmentedControl = new SegmentedControl
		{
			Segments = segments,
		};
		var handler = CreateViewHandler<MockSegmentedControlHandler>(segmentedControl);
		var segmentsMapCount = handler.SegmentsMapCount;

		segments.Add("Month");

		Assert.Equal(segmentsMapCount + 1, handler.SegmentsMapCount);
		Assert.Equal(["Day", "Week", "Month"], handler.LastMappedSegments);
	}

	[Fact]
	public void ReplacedCollectionNoLongerUpdatesTheHandler()
	{
		ObservableCollection<string> oldSegments = ["Day", "Week"];
		var segmentedControl = new SegmentedControl
		{
			Segments = oldSegments,
		};
		var handler = CreateViewHandler<MockSegmentedControlHandler>(segmentedControl);
		segmentedControl.Segments = ["Month"];
		var segmentsMapCount = handler.SegmentsMapCount;

		oldSegments.Add("Year");

		Assert.Equal(segmentsMapCount, handler.SegmentsMapCount);
	}

	[Fact]
	public void FocusedSegmentFollowsTheCollectionChanges()
	{
		NotifyCollectionChangedEventArgs[] insertWeekAtZero = [new(NotifyCollectionChangedAction.Add, (object)"Week", 0)];
		NotifyCollectionChangedEventArgs[] removeWeek = [new(NotifyCollectionChangedAction.Remove, (object)"Week", 1)];
		NotifyCollectionChangedEventArgs[] reset = [new(NotifyCollectionChangedAction.Reset)];

		Assert.Equal(2, SegmentedControlSegments.GetFocusedIndexAfterChanges(["Day", "Week"], 1, ["Week", "Day", "Week"], insertWeekAtZero));
		Assert.Equal(1, SegmentedControlSegments.GetFocusedIndexAfterChanges(["Day", "Week", "Month"], 1, ["Day", "Month"], removeWeek));
		Assert.Equal(2, SegmentedControlSegments.GetFocusedIndexAfterChanges(["Day", "Day", "Week"], 1, ["Hour", "Day", "Day", "Week"], []));
		Assert.Equal(0, SegmentedControlSegments.GetFocusedIndexAfterChanges(["Day", "Week"], 1, ["Week", "Day"], reset));
		Assert.Equal(2, SegmentedControlSegments.GetFocusedIndexAfterChanges(["Day", "Week", "Month"], 1, ["Hour", "Day", "Month"], [.. removeWeek, new(NotifyCollectionChangedAction.Add, (object)"Hour", 0)]));
		Assert.Equal(-1, SegmentedControlSegments.GetFocusedIndexAfterChanges(["Day", "Week"], 0, [], []));
		Assert.Equal(-1, SegmentedControlSegments.GetFocusedIndexAfterChanges(["Day", "Week"], -1, ["Day", "Week"], []));
	}

	[Fact]
	public void SetVirtualView_NullView_ThrowsArgumentNullException()
	{
#pragma warning disable CS8625 // Cannot convert null literal to non-nullable reference type.
		var exception = Assert.Throws<ArgumentNullException>(() => new SegmentedControlHandler().SetVirtualView(null));
#pragma warning restore CS8625 // Cannot convert null literal to non-nullable reference type.

		Assert.Equal("view", exception.ParamName);
	}

	// ObservableCollection only replaces one item at a time; a Replace notification can also change the number of items
	sealed class ReplaceableSegments(IEnumerable<string> segments) : ObservableCollection<string>(segments)
	{
		public void ReplaceRange(int index, int count, IReadOnlyList<string> newSegments)
		{
			var oldSegments = this.Skip(index).Take(count).ToList();

			for (var i = 0; i < count; i++)
			{
				Items.RemoveAt(index);
			}

			for (var i = 0; i < newSegments.Count; i++)
			{
				Items.Insert(index + i, newSegments[i]);
			}

			OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, newSegments.ToList(), oldSegments, index));
		}
	}

	internal sealed class SelectedIndexViewModel : BindableObject
	{
		public static readonly BindableProperty SelectedIndexProperty = BindableProperty.Create(nameof(SelectedIndex), typeof(int), typeof(SelectedIndexViewModel), -1);

		public int SelectedIndex
		{
			get => (int)GetValue(SelectedIndexProperty);
			set => SetValue(SelectedIndexProperty, value);
		}
	}
}