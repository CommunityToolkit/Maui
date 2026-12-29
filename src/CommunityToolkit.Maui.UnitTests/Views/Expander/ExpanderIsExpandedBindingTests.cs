using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Maui.UnitTests.Animations;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class ExpanderIsExpandedBindingTests : BaseViewTest
{
	public enum BindingKind
	{
		Path,
		Lambda
	}

	[Fact]
	public void IsExpandedProperty_BindsTwoWayByDefault()
	{
		// Act
		var defaultBindingMode = Maui.Views.Expander.IsExpandedProperty.DefaultBindingMode;

		// Assert
		Assert.Equal(BindingMode.TwoWay, defaultBindingMode);
	}

	[Theory]
	[InlineData(BindingKind.Path)]
	[InlineData(BindingKind.Lambda)]
	public void HeaderTap_UpdatesTheViewModelBeforeExpandedChanged(BindingKind bindingKind)
	{
		// Arrange
		var viewModel = new ExpansionViewModel();
		var expander = CreateBoundExpander(bindingKind, viewModel);
		List<bool> viewModelValuesDuringExpandedChanging = [];
		List<bool> viewModelValuesDuringExpandedChanged = [];
		expander.ExpandedChanging += (_, _) => viewModelValuesDuringExpandedChanging.Add(viewModel.IsExpanded);
		expander.ExpandedChanged += (_, _) => viewModelValuesDuringExpandedChanged.Add(viewModel.IsExpanded);

		// Act
		Tap(expander);

		// Assert
		Assert.True(expander.IsExpanded);
		Assert.True(viewModel.IsExpanded);

		// Act
		Tap(expander);

		// Assert
		Assert.False(expander.IsExpanded);
		Assert.False(viewModel.IsExpanded);
		Assert.Equal([false, true], viewModelValuesDuringExpandedChanging);
		Assert.Equal([true, false], viewModelValuesDuringExpandedChanged);
	}

	[Theory]
	[InlineData(BindingKind.Path)]
	[InlineData(BindingKind.Lambda)]
	public void ViewModelChangeAfterAHeaderTap_StillControlsTheExpander(BindingKind bindingKind)
	{
		// Arrange
		var viewModel = new ExpansionViewModel();
		var expander = CreateBoundExpander(bindingKind, viewModel);
		Tap(expander);

		// Act
		viewModel.IsExpanded = false;

		// Assert
		Assert.False(expander.IsExpanded);

		// Act
		viewModel.IsExpanded = true;

		// Assert
		Assert.True(expander.IsExpanded);
	}

	[Fact]
	public void HeaderTap_WithAnExplicitOneWayBinding_DoesNotUpdateTheViewModel()
	{
		// Arrange
		var viewModel = new ExpansionViewModel();
		var expander = CreateExpander();
		expander.SetBinding(Maui.Views.Expander.IsExpandedProperty, nameof(ExpansionViewModel.IsExpanded), BindingMode.OneWay);
		expander.BindingContext = viewModel;

		// Act
		Tap(expander);

		// Assert
		Assert.True(expander.IsExpanded);
		Assert.False(viewModel.IsExpanded);
		Assert.Empty(viewModel.WrittenValues);
	}

	[Theory]
	[InlineData(BindingKind.Path, true)]
	[InlineData(BindingKind.Path, false)]
	[InlineData(BindingKind.Lambda, true)]
	[InlineData(BindingKind.Lambda, false)]
	public void BindingContextChange_NeverWritesTheOtherViewModelsValue(BindingKind bindingKind, bool isExpandedAfterTheChange)
	{
		// Arrange
		var expandedByATap = new ExpansionViewModel();
		var nextViewModel = new ExpansionViewModel(isExpandedAfterTheChange);
		var expander = CreateBoundExpander(bindingKind, expandedByATap);
		Tap(expander);

		// Act
		expander.BindingContext = nextViewModel;

		// Assert
		Assert.Equal(isExpandedAfterTheChange, expander.IsExpanded);
		AssertBothViewModelsKeepTheirValues();

		// Act
		expander.BindingContext = null;
		expander.BindingContext = expandedByATap;

		// Assert
		Assert.True(expander.IsExpanded);
		AssertBothViewModelsKeepTheirValues();

		// .NET MAUI writes the value that a two-way binding just read back to its source, so only a different value is a stale one
		void AssertBothViewModelsKeepTheirValues()
		{
			Assert.All(expandedByATap.WrittenValues, Assert.True);
			Assert.All(nextViewModel.WrittenValues, writtenValue => Assert.Equal(isExpandedAfterTheChange, writtenValue));
			Assert.True(expandedByATap.IsExpanded);
			Assert.Equal(isExpandedAfterTheChange, nextViewModel.IsExpanded);
		}
	}

	[Theory]
	[InlineData(BindingKind.Path)]
	[InlineData(BindingKind.Lambda)]
	public void HeaderTap_WithAViewModelPropertyThatHasNoSetter_StillExpands(BindingKind bindingKind)
	{
		// Arrange
		var viewModel = new ReadOnlyExpansionViewModel();
		var expander = CreateExpander();

		if (bindingKind is BindingKind.Path)
		{
			expander.SetBinding(Maui.Views.Expander.IsExpandedProperty, nameof(ReadOnlyExpansionViewModel.IsExpanded));
		}
		else
		{
			expander.SetBinding(Maui.Views.Expander.IsExpandedProperty, static (ReadOnlyExpansionViewModel source) => source.IsExpanded);
		}

		expander.BindingContext = viewModel;

		// Act
		Tap(expander);

		// Assert
		Assert.True(expander.IsExpanded);
	}

	[Fact]
	public void HeaderTap_WithAConverter_WritesTheConvertedBackValue()
	{
		// Arrange
		var viewModel = new CollapseViewModel { IsCollapsed = true };
		var expander = CreateExpander();
		expander.SetBinding(Maui.Views.Expander.IsExpandedProperty, nameof(CollapseViewModel.IsCollapsed), converter: new InvertingConverter());
		expander.BindingContext = viewModel;

		// Act
		Tap(expander);

		// Assert
		Assert.True(expander.IsExpanded);
		Assert.False(viewModel.IsCollapsed);
	}

	[Theory]
	[MemberData(nameof(ExpanderFirstLayoutAndRebindTests.TickerTimings), MemberType = typeof(ExpanderFirstLayoutAndRebindTests))]
	public void HeaderTapsOnAnAnimatedExpander_UpdateTheViewModelAtOnceAndAnimateOnce(string tickerTimingName)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var viewModel = new ExpansionViewModel();
		var expandedChangedCount = 0;
		rig.Expander.SetBinding(Maui.Views.Expander.IsExpandedProperty, nameof(ExpansionViewModel.IsExpanded));
		rig.Expander.BindingContext = viewModel;
		rig.Expander.ExpandedChanged += (_, _) => expandedChangedCount++;

		// Act
		rig.Tap();

		// Assert
		Assert.True(viewModel.IsExpanded);
		Assert.True(rig.ContentGrid.IsInTransition);

		// Act
		rig.PumpFrames(3);
		rig.Tap();

		// Assert
		Assert.False(viewModel.IsExpanded);
		Assert.True(rig.ContentGrid.IsInTransition);

		// Act
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		// Assert
		Assert.False(rig.Content.IsVisible);
		Assert.False(viewModel.IsExpanded);
		Assert.Equal([true, false], viewModel.WrittenValues);
		Assert.Equal(2, expandedChangedCount);
		Assert.Equal(ExpanderFrameRig.HeaderHeight, rig.MeasureHeight(), 0.000001);
		Assert.Empty(rig.EscapedExceptions);
	}

	static Maui.Views.Expander CreateExpander() => new()
	{
		Header = new MockView(),
		Content = new MockView()
	};

	static Maui.Views.Expander CreateBoundExpander(BindingKind bindingKind, ExpansionViewModel viewModel)
	{
		var expander = CreateExpander();

		if (bindingKind is BindingKind.Path)
		{
			expander.SetBinding(Maui.Views.Expander.IsExpandedProperty, nameof(ExpansionViewModel.IsExpanded));
		}
		else
		{
			expander.SetBinding(Maui.Views.Expander.IsExpandedProperty, static (ExpansionViewModel source) => source.IsExpanded);
		}

		expander.BindingContext = viewModel;
		return expander;
	}

	static void Tap(Maui.Views.Expander expander) => expander.HandleHeaderTap(new TappedEventArgs(expander.Header));

	internal sealed class ExpansionViewModel(bool isExpanded = false) : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public List<bool> WrittenValues { get; } = [];

		public bool IsExpanded
		{
			get;
			set
			{
				WrittenValues.Add(value);

				if (field != value)
				{
					field = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
				}
			}
		} = isExpanded;
	}

	internal sealed class ReadOnlyExpansionViewModel
	{
		public bool IsExpanded { get; }
	}

	sealed class CollapseViewModel
	{
		public bool IsCollapsed { get; set; }
	}

	sealed class InvertingConverter : IValueConverter
	{
		public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is false;

		public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is false;
	}
}
