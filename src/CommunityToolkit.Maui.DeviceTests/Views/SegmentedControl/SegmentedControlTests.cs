using System.Collections.ObjectModel;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.SegmentedControl)]
[Collection(TestCollections.DisableParallelization)]
public partial class SegmentedControlTests : CommunityToolkitHandlerTestBase
{
	[Fact]
	public async Task SegmentedControlResolvesItsToolkitHandler()
	{
		SetupBuilder();
		var view = new SegmentedControl();

		var handler = await CreateHandlerAsync(view);

		Assert.IsType<SegmentedControlHandler>(handler);
	}

	[Fact]
	public async Task NativeSegmentsMatchTheSegmentsAndTheSelectedIndex()
	{
		SetupBuilder();
		var view = new SegmentedControl
		{
			Segments = ["Day", "Week", "Month"],
			SelectedIndex = 1,
		};

		var handler = await CreateHandlerAsync<SegmentedControlHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Equal(["Day", "Week", "Month"], GetPlatformSegmentTitles(handler));
			Assert.Equal(1, GetPlatformSelectedIndex(handler));
		});
	}

	[Fact]
	public async Task NativeSegmentsFollowChangesToTheSegmentsCollection()
	{
		SetupBuilder();
		ObservableCollection<string> segments = ["Day", "Week"];
		var view = new SegmentedControl
		{
			Segments = segments,
			SelectedIndex = 0,
		};
		var handler = await CreateHandlerAsync<SegmentedControlHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			segments.Add("Month");

			Assert.Equal(["Day", "Week", "Month"], GetPlatformSegmentTitles(handler));
			Assert.Equal(0, GetPlatformSelectedIndex(handler));
		});
	}

	[Fact]
	public async Task SettingSelectedIndexSelectsTheNativeSegment()
	{
		SetupBuilder();
		var view = new SegmentedControl
		{
			Segments = ["Day", "Week", "Month"],
		};
		var handler = await CreateHandlerAsync<SegmentedControlHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Equal(-1, GetPlatformSelectedIndex(handler));

			view.SelectedIndex = 2;
			Assert.Equal(2, GetPlatformSelectedIndex(handler));

			view.SelectedIndex = -1;
			Assert.Equal(-1, GetPlatformSelectedIndex(handler));
		});
	}

	[Fact]
	public async Task SelectingANativeSegmentUpdatesSelectedIndexAndRaisesSelectionChanged()
	{
		SetupBuilder();
		var view = new SegmentedControl
		{
			Segments = ["Day", "Week", "Month"],
			SelectedIndex = 0,
		};
		SegmentedControlSelectionChangedEventArgs? selectionChangedEventArgs = null;
		view.SelectionChanged += (_, e) => selectionChangedEventArgs = e;
		var handler = await CreateHandlerAsync<SegmentedControlHandler>(view);

		await InvokeOnMainThreadAsync(() => SelectPlatformSegmentAsUser(handler, 2));

		Assert.Equal(2, view.SelectedIndex);
		Assert.NotNull(selectionChangedEventArgs);
		Assert.Equal(0, selectionChangedEventArgs.PreviousSelectedIndex);
		Assert.Equal(2, selectionChangedEventArgs.SelectedIndex);
	}

	[Fact]
	public async Task ReplacingTheSegmentsDoesNotChangeSelectedIndexThatIsStillASegment()
	{
		SetupBuilder();
		var view = new SegmentedControl
		{
			Segments = ["Day", "Week", "Month"],
			SelectedIndex = 1,
		};
		var selectionChangedCount = 0;
		view.SelectionChanged += (_, _) => selectionChangedCount++;
		var handler = await CreateHandlerAsync<SegmentedControlHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			view.Segments = ["Mon", "Tue", "Wed", "Thu"];

			Assert.Equal(["Mon", "Tue", "Wed", "Thu"], GetPlatformSegmentTitles(handler));
			Assert.Equal(1, GetPlatformSelectedIndex(handler));
		});

		Assert.Equal(1, view.SelectedIndex);
		Assert.Equal(0, selectionChangedCount);
	}

	[Fact]
	public async Task NativeSegmentsFollowIsEnabledIncludingSegmentsCreatedWhileDisabled()
	{
		SetupBuilder();
		var view = new SegmentedControl
		{
			Segments = ["Day", "Week"],
		};
		var handler = await CreateHandlerAsync<SegmentedControlHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			AotSafeAssert.All(GetPlatformSegmentEnabledStates(handler), Assert.True);

			view.IsEnabled = false;
			AotSafeAssert.All(GetPlatformSegmentEnabledStates(handler), Assert.False);

			view.Segments = ["Day", "Week", "Month"];
			var segmentEnabledStatesAfterRebuild = GetPlatformSegmentEnabledStates(handler);
			Assert.Equal(3, segmentEnabledStatesAfterRebuild.Length);
			AotSafeAssert.All(segmentEnabledStatesAfterRebuild, Assert.False);

			view.IsEnabled = true;
			AotSafeAssert.All(GetPlatformSegmentEnabledStates(handler), Assert.True);
		});
	}

	[Fact]
	public async Task NativeSelectionFollowsSegmentsThatASelectionChangedHandlerInserts()
	{
		SetupBuilder();
		ObservableCollection<string> segments = ["Day", "Week"];
		var view = new SegmentedControl
		{
			Segments = segments,
		};
		view.SelectionChanged += (_, e) =>
		{
			if (e.SelectedIndex is 0 && segments[0] is "Day")
			{
				segments.Insert(0, "Hour");
			}
		};
		var handler = await CreateHandlerAsync<SegmentedControlHandler>(view);

		await InvokeOnMainThreadAsync(async () =>
		{
			SelectPlatformSegmentAsUser(handler, 0);

			await AssertHelpers.AssertEventually(
				() => GetPlatformSegmentTitles(handler).SequenceEqual(["Hour", "Day", "Week"]) && GetPlatformSelectedIndex(handler) is 1,
				message: "The native segments never showed the inserted segment with Day selected.");
		});

		Assert.Equal(1, view.SelectedIndex);
	}
}