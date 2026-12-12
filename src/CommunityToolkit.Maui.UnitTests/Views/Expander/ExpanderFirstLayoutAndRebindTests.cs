using System.ComponentModel;
using CommunityToolkit.Maui.UnitTests.Animations;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class ExpanderFirstLayoutAndRebindTests : BaseViewTest
{
	const double headerHeight = ExpanderFrameRig.HeaderHeight;
	const double expandedHeight = ExpanderFrameRig.HeaderHeight + ExpanderFrameRig.ContentHeight;

	public static TheoryData<string> TickerTimings { get; } = BuildTickerTimings();

	[Theory]
	[MemberData(nameof(TickerTimings))]
	public void IsExpandedSetBeforeTheFirstLayout_ShowsTheStateWithoutAFrame(string tickerTimingName)
	{
		// Arrange
		using var expandedFromTheStart = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), isExpanded: true, isLaidOut: false);
		using var expandedAfterAttaching = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), isLaidOut: false);

		// Act
		expandedAfterAttaching.Expander.IsExpanded = true;

		// Assert
		foreach (var rig in new[] { expandedFromTheStart, expandedAfterAttaching })
		{
			Assert.True(rig.Content.IsVisible);
			Assert.False(rig.ContentGrid.IsInTransition);
			Assert.Equal(0, rig.FractionChangeCount);
			Assert.Equal(0, rig.Ticker.FireCount);
			Assert.False(rig.Ticker.IsRunning);
			Assert.Empty(rig.Frames);
		}
	}

	[Theory]
	[MemberData(nameof(TickerTimings))]
	public void RebindThatFlipsIsExpanded_ShowsTheNewStateWithoutAFrame(string tickerTimingName)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));

		// Act
		rig.Expander.SetBinding(Maui.Views.Expander.IsExpandedProperty, nameof(ExpansionViewModel.IsExpanded), BindingMode.TwoWay);
		rig.Expander.BindingContext = new ExpansionViewModel(isExpanded: false);

		rig.Expander.BindingContext = new ExpansionViewModel(isExpanded: true);

		// Assert
		Assert.True(rig.Content.IsVisible);
		Assert.False(rig.ContentGrid.IsInTransition);
		Assert.Equal(0, rig.FractionChangeCount);
		Assert.Empty(rig.Frames);

		// Act
		rig.Expander.BindingContext = new ExpansionViewModel(isExpanded: false);

		// Assert
		Assert.False(rig.Content.IsVisible);
		Assert.False(rig.ContentGrid.IsInTransition);
		Assert.Equal(0, rig.FractionChangeCount);
		Assert.Empty(rig.Frames);
	}

	[Theory]
	[MemberData(nameof(TickerTimings))]
	public void RebindThatFlipsIsExpandedDuringATransition_EndsTheTransitionAtOnce(string tickerTimingName)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));

		// Act
		rig.Expander.SetBinding(Maui.Views.Expander.IsExpandedProperty, nameof(ExpansionViewModel.IsExpanded), BindingMode.TwoWay);
		rig.Expander.BindingContext = new ExpansionViewModel(isExpanded: false);
		rig.Tap();
		rig.PumpFrames(3);

		rig.Expander.BindingContext = new ExpansionViewModel(isExpanded: false);

		// Assert
		AssertTheTransitionEndedAtOnce(rig, isExpandedAfterTheRebind: false);
	}

	[Theory]
	[MemberData(nameof(TickerTimings))]
	public void RebindThatKeepsIsExpandedDuringATransition_EndsTheTransitionAtOnce(string tickerTimingName)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));

		// Act
		rig.Expander.SetBinding(Maui.Views.Expander.IsExpandedProperty, nameof(ExpansionViewModel.IsExpanded), BindingMode.TwoWay);
		rig.Expander.BindingContext = new ExpansionViewModel(isExpanded: false);
		rig.Tap();
		rig.PumpFrames(3);

		rig.Expander.BindingContext = new ExpansionViewModel(isExpanded: true);

		// Assert
		AssertTheTransitionEndedAtOnce(rig, isExpandedAfterTheRebind: true);
	}

	[Fact]
	public void RebindThatKeepsIsExpandedDuringAControllersTransition_CancelsTheTokenAndCallsTheControllerNoMore()
	{
		// Arrange
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, shouldAttachTheBehavior: false);
		var controller = new WaitingExpandController();
		rig.Expander.ExpansionController = controller;

		// Act
		rig.Expander.SetBinding(Maui.Views.Expander.IsExpandedProperty, nameof(ExpansionViewModel.IsExpanded), BindingMode.TwoWay);
		rig.Expander.BindingContext = new ExpansionViewModel(isExpanded: false);
		rig.Tap();

		// Assert
		Assert.False(controller.ExpandToken?.IsCancellationRequested);

		// Act
		rig.Expander.BindingContext = new ExpansionViewModel(isExpanded: true);

		// Assert
		Assert.True(controller.ExpandToken?.IsCancellationRequested);
		Assert.Equal(1, controller.CallCount);
		AssertTheTransitionEndedAtOnce(rig, isExpandedAfterTheRebind: true);
	}

	[Theory]
	[MemberData(nameof(TickerTimings))]
	public void ViewModelChangeOnALaidOutExpander_Animates(string tickerTimingName)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var viewModel = new ExpansionViewModel(isExpanded: false);

		// Act
		rig.Expander.SetBinding(Maui.Views.Expander.IsExpandedProperty, nameof(ExpansionViewModel.IsExpanded), BindingMode.TwoWay);
		rig.Expander.BindingContext = viewModel;

		viewModel.IsExpanded = true;
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		// Assert
		Assert.Contains(rig.Frames, static frame => frame.Fraction is > 0 and < 1);
		Assert.All(rig.Frames.Where(static frame => frame.Fraction is > 0 and < 1), frame => Assert.InRange(frame.Height, headerHeight + 0.001, expandedHeight - 0.001));
		Assert.True(rig.Content.IsVisible);
		Assert.False(rig.ContentGrid.IsInTransition);
		Assert.Equal(expandedHeight, rig.MeasureHeight(), 0.000001);
	}

	static void AssertTheTransitionEndedAtOnce(ExpanderFrameRig rig, bool isExpandedAfterTheRebind)
	{
		Assert.Equal(isExpandedAfterTheRebind, rig.Expander.IsExpanded);
		Assert.Equal(isExpandedAfterTheRebind, rig.Content.IsVisible);
		Assert.False(rig.ContentGrid.IsInTransition);
		var fractionChangeCountAfterTheRebind = rig.FractionChangeCount;

		for (var frame = 0; frame < 10; frame++)
		{
			rig.PumpQuietFrames();
		}

		Assert.Equal(fractionChangeCountAfterTheRebind, rig.FractionChangeCount);
		Assert.Equal(isExpandedAfterTheRebind, rig.Content.IsVisible);
		Assert.False(rig.ContentGrid.IsSet(Maui.Views.Expander.ExpanderLayout.ShownContentFractionProperty));
		Assert.False(rig.ContentGrid.IsSet(Layout.IsClippedToBoundsProperty));
		Assert.False(rig.ContentGrid.IsSet(View.VerticalOptionsProperty));
		Assert.Equal(isExpandedAfterTheRebind ? expandedHeight : headerHeight, rig.MeasureHeight(), 0.000001);
		Assert.Empty(rig.EscapedExceptions);
	}

	static TheoryData<string> BuildTickerTimings()
	{
		var rows = new TheoryData<string>();

		foreach (var timing in Enum.GetValues<TickerTiming>())
		{
			rows.Add(timing.ToString());
		}

		return rows;
	}

	sealed class WaitingExpandController : IExpansionController
	{
		public CancellationToken? ExpandToken { get; private set; }

		public int CallCount { get; private set; }

		public Task ExpandContentAsync(Maui.Views.Expander expander, CancellationToken token = default)
		{
			CallCount++;
			ExpandToken = token;
			return Task.Delay(Timeout.Infinite, token);
		}

		public Task CollapseContentAsync(Maui.Views.Expander expander, CancellationToken token = default)
		{
			CallCount++;
			return Task.CompletedTask;
		}
	}

	sealed class ExpansionViewModel(bool isExpanded) : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public bool IsExpanded
		{
			get;
			set
			{
				if (value != field)
				{
					field = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
				}
			}
		} = isExpanded;
	}
}