using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.UnitTests.Mocks;
using CommunityToolkit.Maui.Views;
using FluentAssertions;
using Microsoft.Maui.Handlers;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class RangeSliderTests : BaseViewTest
{
	static readonly string[] rangeProperties = ["Minimum", "Maximum", "StepSize", "LowerValue", "UpperValue"];

	readonly Queue<Action> dispatchedActions = new();

	[Fact]
	public void Defaults()
	{
		// Arrange

		// Act
		var rangeSlider = new RangeSlider();

		// Assert
		rangeSlider.Minimum.Should().Be(0);
		rangeSlider.Maximum.Should().Be(1);
		rangeSlider.LowerValue.Should().Be(0);
		rangeSlider.UpperValue.Should().Be(1);
		rangeSlider.StepSize.Should().BeNull();
		rangeSlider.TrackColor.Should().BeNull();
		rangeSlider.SelectedRangeColor.Should().BeNull();
		rangeSlider.LowerThumbColor.Should().BeNull();
		rangeSlider.UpperThumbColor.Should().BeNull();
		rangeSlider.TrackThickness.Should().BeNull();
		rangeSlider.SelectedRangeThickness.Should().BeNull();
		rangeSlider.TrackCornerRadius.Should().BeNull();
		rangeSlider.SelectedRangeCornerRadius.Should().BeNull();
		rangeSlider.LowerThumbDescription.Should().BeNull();
		rangeSlider.UpperThumbDescription.Should().BeNull();
		rangeSlider.DragStartedCommand.Should().BeNull();
		rangeSlider.DragCompletedCommand.Should().BeNull();
		rangeSlider.WidthRequest.Should().Be(-1);
		RangeSlider.LowerValueProperty.DefaultBindingMode.Should().Be(BindingMode.TwoWay);
		RangeSlider.UpperValueProperty.DefaultBindingMode.Should().Be(BindingMode.TwoWay);
	}

	[Theory]
	[InlineData(-100, -10, null, -80, -20)]
	[InlineData(100, 200, null, 125, 175)]
	[InlineData(0, 100, 5, 20, 80)]
	[InlineData(0, 500, null, 100, 400)]
	public void EveryOrderOfTheFiveProperties_LoadsTheDeclaredValues(double minimum, double maximum, int? stepSize, double lowerValue, double upperValue)
	{
		// Arrange
		var orders = GetPermutations(rangeProperties).ToList();

		foreach (var order in orders)
		{
			var setRangeSlider = new RangeSlider();
			var boundRangeSlider = new RangeSlider();
			var viewModel = new PriceFilter { Minimum = minimum, Maximum = maximum, StepSize = stepSize, Lower = lowerValue, Upper = upperValue };

			// Act
			foreach (var propertyName in order)
			{
				Set(setRangeSlider, propertyName, viewModel);
				Bind(boundRangeSlider, propertyName);
			}

			boundRangeSlider.BindingContext = viewModel;

			// Assert
			foreach (var rangeSlider in new[] { setRangeSlider, boundRangeSlider })
			{
				(rangeSlider.LowerValue, rangeSlider.UpperValue).Should().Be((lowerValue, upperValue), string.Join(", ", order));
			}

			(viewModel.Lower, viewModel.Upper).Should().Be((lowerValue, upperValue), string.Join(", ", order));
		}

		// Assert
		orders.Should().HaveCount(120);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ValuesSetFromCodeInEitherOrder_AreKept(bool isLowerSetFirst)
	{
		// Arrange
		var rangeSlider = new RangeSlider { Minimum = 0, Maximum = 500, LowerValue = 100, UpperValue = 200 };
		var lowerChangeCount = 0;
		var upperChangeCount = 0;
		rangeSlider.LowerValueChanged += (_, _) => lowerChangeCount++;
		rangeSlider.UpperValueChanged += (_, _) => upperChangeCount++;

		// Act
		if (isLowerSetFirst)
		{
			rangeSlider.LowerValue = 300;
			rangeSlider.UpperValue = 400;
		}
		else
		{
			rangeSlider.UpperValue = 400;
			rangeSlider.LowerValue = 300;
		}

		// Assert
		(rangeSlider.LowerValue, rangeSlider.UpperValue).Should().Be((300, 400));
		(lowerChangeCount, upperChangeCount).Should().Be((1, 1));
	}

	[Fact]
	public void TwoWayBoundValuesSetByTheViewModel_AreNotOverwritten()
	{
		// Arrange
		var viewModel = new PriceFilter { Maximum = 500, Lower = 100, Upper = 200 };
		var rangeSlider = CreateBoundRangeSlider(viewModel);

		// Act
		viewModel.Lower = 300;
		viewModel.Upper = 400;

		// Assert
		(viewModel.Lower, viewModel.Upper).Should().Be((300, 400));
		(rangeSlider.LowerValue, rangeSlider.UpperValue).Should().Be((300, 400));
	}

	[Fact]
	public void RecycledRow_NeverWritesToEitherItem()
	{
		// Arrange
		var cheap = new PriceFilter { Minimum = 0, Maximum = 100, Lower = 20, Upper = 80 };
		var expensive = new PriceFilter { Minimum = 500, Maximum = 1000, Lower = 600, Upper = 900 };
		var rangeSlider = CreateBoundRangeSlider(cheap);

		// Act
		rangeSlider.BindingContext = expensive;
		rangeSlider.BindingContext = cheap;

		// Assert
		(cheap.Lower, cheap.Upper).Should().Be((20, 80));
		(expensive.Lower, expensive.Upper).Should().Be((600, 900));
		(rangeSlider.LowerValue, rangeSlider.UpperValue).Should().Be((20, 80));
	}

	[Fact]
	public void UnsetValues_FollowTheRange()
	{
		// Arrange
		var label = new Label();
		var rangeSlider = new RangeSlider();
		label.SetBinding(Label.TextProperty, BindingBase.Create(static (RangeSlider slider) => slider.UpperValue, source: rangeSlider));

		// Act
		var initialValues = (rangeSlider.LowerValue, rangeSlider.UpperValue);

		// Assert
		initialValues.Should().Be((0, 1));

		// Act
		rangeSlider.Maximum = 200;
		rangeSlider.Minimum = 100;

		// Assert
		(rangeSlider.LowerValue, rangeSlider.UpperValue).Should().Be((100, 200));

		// Act
		rangeSlider.Maximum = 500;

		// Assert
		(rangeSlider.LowerValue, rangeSlider.UpperValue).Should().Be((100, 500));
		label.Text.Should().Be("500");

		// Act
		rangeSlider.UpperValue = 300;
		rangeSlider.Maximum = 1000;

		// Assert
		(rangeSlider.LowerValue, rangeSlider.UpperValue).Should().Be((100, 300));
		label.Text.Should().Be("300");
	}

	[Fact]
	public void UnsetValues_FollowTheRange_WhenTheMinimumIsSetFirst()
	{
		// Arrange
		var rangeSlider = new RangeSlider();

		// Act
		rangeSlider.Minimum = 100;
		rangeSlider.Maximum = 200;

		// Assert
		(rangeSlider.LowerValue, rangeSlider.UpperValue).Should().Be((100, 200));
	}

	[Fact]
	public void ValueSetToTheDefault_DoesNotFollowTheRange()
	{
		// Arrange
		var rangeSlider = new RangeSlider { UpperValue = 1 };

		// Act
		rangeSlider.Maximum = 500;

		// Assert
		rangeSlider.UpperValue.Should().Be(1);
	}

	[Fact]
	public void ValueSetWhileAFollowedValueChanges_IsKept()
	{
		// Arrange
		var rangeSlider = new RangeSlider();
		rangeSlider.LowerValueChanged += (_, _) => rangeSlider.UpperValue = 150;

		// Act
		rangeSlider.Minimum = 100;
		rangeSlider.Maximum = 500;

		// Assert
		rangeSlider.UpperValue.Should().Be(150);
	}

	[Fact]
	public void UnsetLowerValue_FollowsEveryMinimum()
	{
		// Arrange
		var rangeSlider = new RangeSlider { Maximum = 1000 };

		// Act
		rangeSlider.Minimum = 100;
		rangeSlider.Minimum = 50;

		// Assert
		rangeSlider.LowerValue.Should().Be(50);
	}

	[Fact]
	public void LowerValueSetToTheDefault_DoesNotFollowTheRange()
	{
		// Arrange
		var rangeSlider = new RangeSlider { LowerValue = 0 };

		// Act
		rangeSlider.Minimum = -100;

		// Assert
		rangeSlider.LowerValue.Should().Be(0);
	}

	[Fact]
	public void ValuesMovedByTheUser_DoNotFollowTheRange()
	{
		// Arrange
		var rangeSlider = new RangeSlider { Maximum = 100 };
		var userInput = new RangeSliderUserInput();
		userInput.MoveThumb(rangeSlider, RangeSliderThumb.Lower, 40);
		userInput.MoveThumb(rangeSlider, RangeSliderThumb.Upper, 60);

		// Act
		rangeSlider.Minimum = 10;
		rangeSlider.Maximum = 500;

		// Assert
		(rangeSlider.LowerValue, rangeSlider.UpperValue).Should().Be((40, 60));
	}

	[Fact]
	public void ValueSetByAStyle_DoesNotFollowTheRange()
	{
		// Arrange
		var rangeSlider = new RangeSlider { Maximum = 100, Style = CreateStyle(RangeSlider.UpperValueProperty, 60d) };

		// Act
		rangeSlider.Maximum = 500;

		// Assert
		rangeSlider.UpperValue.Should().Be(60);
	}

	[Fact]
	public void BoundValue_DoesNotFollowTheRange()
	{
		// Arrange
		var viewModel = new PriceFilter { Upper = 60 };
		var rangeSlider = new RangeSlider { Maximum = 100 };
		rangeSlider.SetBinding(RangeSlider.UpperValueProperty, BindingBase.Create(static (PriceFilter filter) => filter.Upper));
		rangeSlider.BindingContext = viewModel;

		// Act
		rangeSlider.Maximum = 500;

		// Assert
		(rangeSlider.UpperValue, viewModel.Upper).Should().Be((60, 60));
	}

	[Fact]
	public void BindingWithoutASource_CountsAsSet()
	{
		// Arrange
		var viewModel = new PriceFilter { Upper = 400 };
		var rangeSlider = new RangeSlider();
		rangeSlider.SetBinding(RangeSlider.UpperValueProperty, BindingBase.Create(static (PriceFilter filter) => filter.Upper));

		// Act
		rangeSlider.Maximum = 500;
		var valueWithoutASource = rangeSlider.UpperValue;
		rangeSlider.BindingContext = viewModel;

		// Assert
		valueWithoutASource.Should().Be(1);
		(rangeSlider.UpperValue, viewModel.Upper).Should().Be((400, 400));
	}

	[Fact]
	public void AStyle_StillAppliesToAFollowedValue()
	{
		// Arrange
		var rangeSlider = new RangeSlider { Maximum = 100, Minimum = 10 };

		// Act
		rangeSlider.Style = CreateStyle(RangeSlider.LowerValueProperty, 25d);

		// Assert
		rangeSlider.LowerValue.Should().Be(25);
	}

	[Fact]
	public void SetValue_StaysWhenTheRangeChanges()
	{
		// Arrange
		var rangeSlider = new RangeSlider { Maximum = 100, LowerValue = 23, UpperValue = 77 };
		var changeCount = 0;
		rangeSlider.LowerValueChanged += (_, _) => changeCount++;
		rangeSlider.UpperValueChanged += (_, _) => changeCount++;

		// Act
		rangeSlider.Maximum = 50;
		rangeSlider.Minimum = 40;
		rangeSlider.Minimum = 0;
		rangeSlider.Maximum = 100;
		rangeSlider.StepSize = 10;

		// Assert
		(rangeSlider.LowerValue, rangeSlider.UpperValue).Should().Be((23, 77));
		changeCount.Should().Be(0);
	}

	[Fact]
	public void UserChange_ReachesATwoWayBinding()
	{
		// Arrange
		var viewModel = new PriceFilter { Maximum = 100, Lower = 25, Upper = 75 };
		var rangeSlider = CreateBoundRangeSlider(viewModel);

		// Act
		new RangeSliderUserInput().MoveThumb(rangeSlider, RangeSliderThumb.Upper, 60);
		var viewModelValuesAfterUserChange = (viewModel.Lower, viewModel.Upper);
		viewModel.Upper = 90;

		// Assert
		viewModelValuesAfterUserChange.Should().Be((25, 60));
		rangeSlider.UpperValue.Should().Be(90);
	}

	[Fact]
	public void OneWayBindingAndStyle_StillApplyAfterAUserChange()
	{
		// Arrange
		var viewModel = new PriceFilter { Maximum = 100, Lower = 25 };
		var rangeSlider = new RangeSlider { Maximum = 100, Style = CreateStyle(RangeSlider.UpperValueProperty, 75d) };
		rangeSlider.SetBinding(RangeSlider.LowerValueProperty, BindingBase.Create(static (PriceFilter filter) => filter.Lower, BindingMode.OneWay, source: viewModel));
		var userInput = new RangeSliderUserInput();

		// Act
		userInput.MoveThumb(rangeSlider, RangeSliderThumb.Lower, 40);
		userInput.MoveThumb(rangeSlider, RangeSliderThumb.Upper, 60);
		var valuesAfterUserChange = (rangeSlider.LowerValue, rangeSlider.UpperValue);
		viewModel.Lower = 30;
		rangeSlider.Style = CreateStyle(RangeSlider.UpperValueProperty, 90d);

		// Assert
		valuesAfterUserChange.Should().Be((40, 60));
		(rangeSlider.LowerValue, rangeSlider.UpperValue).Should().Be((30, 90));
	}

	[Fact]
	public void ValueChangedEvents_ReportOldAndNewValue()
	{
		// Arrange
		var rangeSlider = new RangeSlider();
		List<(object? Sender, string Name, double OldValue, double NewValue)> changes = [];
		rangeSlider.LowerValueChanged += (sender, e) => changes.Add((sender, "Lower", e.OldValue, e.NewValue));
		rangeSlider.UpperValueChanged += (sender, e) => changes.Add((sender, "Upper", e.OldValue, e.NewValue));

		// Act
		rangeSlider.Maximum = 500;
		rangeSlider.LowerValue = 100;
		new RangeSliderUserInput().MoveThumb(rangeSlider, RangeSliderThumb.Upper, 300);

		// Assert
		changes.Should().Equal((rangeSlider, "Upper", 1, 500), (rangeSlider, "Lower", 0, 100), (rangeSlider, "Upper", 500, 300));
	}

	[Fact]
	public void DragEventsAndCommands_RunInOrder()
	{
		// Arrange
		List<string> log = [];
		var rangeSlider = new RangeSlider
		{
			DragStartedCommand = new Command(() => log.Add("DragStartedCommand")),
			DragCompletedCommand = new Command(() => log.Add("DragCompletedCommand"))
		};
		rangeSlider.DragStarted += (_, _) => log.Add("DragStarted");
		rangeSlider.DragCompleted += (_, _) => log.Add("DragCompleted");
		rangeSlider.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == RangeSlider.LowerValueProperty.PropertyName)
			{
				log.Add("PropertyChanged");
			}
		};
		rangeSlider.LowerValueChanged += (_, _) => log.Add("LowerValueChanged");
		var userInput = new RangeSliderUserInput();

		// Act
		userInput.StartDrag(rangeSlider);
		userInput.MoveThumb(rangeSlider, RangeSliderThumb.Lower, 0.5);
		userInput.CompleteDrag(rangeSlider);

		// Assert
		log.Should().Equal("DragStarted", "DragStartedCommand", "PropertyChanged", "LowerValueChanged", "DragCompleted", "DragCompletedCommand");
	}

	[Fact]
	public void DragEvents_NameTheControlAsTheirSender()
	{
		// Arrange
		List<object?> senders = [];
		var rangeSlider = new RangeSlider();
		rangeSlider.DragStarted += (sender, _) => senders.Add(sender);
		rangeSlider.DragCompleted += (sender, _) => senders.Add(sender);

		// Act
		((IRangeSlider)rangeSlider).DragStarted();
		((IRangeSlider)rangeSlider).DragCompleted();

		// Assert
		senders.Should().Equal(rangeSlider, rangeSlider);
	}

	[Fact]
	public void Commands_HonorCanExecute()
	{
		// Arrange
		var executionCount = 0;
		ICommand command = new Command(() => executionCount++, static () => false);
		IRangeSlider rangeSlider = new RangeSlider { DragStartedCommand = command, DragCompletedCommand = command };

		// Act
		rangeSlider.DragStarted();
		rangeSlider.DragCompleted();

		// Assert
		executionCount.Should().Be(0);
	}

	[Theory]
	[InlineData(0d)]
	[InlineData(-1d)]
	[InlineData(double.NaN)]
	[InlineData(double.PositiveInfinity)]
	public void InvalidStepSize_IsIgnored(double stepSize)
	{
		// Arrange
		var rangeSlider = new RangeSlider { StepSize = 5 };

		// Act
		rangeSlider.StepSize = stepSize;

		// Assert
		rangeSlider.StepSize.Should().Be(5);
	}

	[Fact]
	public void StepSize_GoesBackToNull()
	{
		// Arrange
		var rangeSlider = new RangeSlider { StepSize = 5 };

		// Act
		rangeSlider.StepSize = null;

		// Assert
		rangeSlider.StepSize.Should().BeNull();
	}

	[Theory]
	[InlineData(-1d)]
	[InlineData(double.NaN)]
	[InlineData(double.PositiveInfinity)]
	public void InvalidTrackSizes_AreIgnored(double size)
	{
		// Arrange
		var rangeSlider = new RangeSlider { TrackThickness = 0, SelectedRangeThickness = 0, TrackCornerRadius = 0, SelectedRangeCornerRadius = 0 };

		// Act
		rangeSlider.TrackThickness = size;
		rangeSlider.SelectedRangeThickness = size;
		rangeSlider.TrackCornerRadius = size;
		rangeSlider.SelectedRangeCornerRadius = size;
		var sizesAfterInvalidValue = (rangeSlider.TrackThickness, rangeSlider.SelectedRangeThickness, rangeSlider.TrackCornerRadius, rangeSlider.SelectedRangeCornerRadius);
		rangeSlider.TrackThickness = null;
		rangeSlider.SelectedRangeThickness = null;
		rangeSlider.TrackCornerRadius = null;
		rangeSlider.SelectedRangeCornerRadius = null;

		// Assert
		sizesAfterInvalidValue.Should().Be((0d, 0d, 0d, 0d));
		(rangeSlider.TrackThickness, rangeSlider.SelectedRangeThickness, rangeSlider.TrackCornerRadius, rangeSlider.SelectedRangeCornerRadius).Should().Be((null, null, null, null));
	}

	[Fact]
	public void StyleSetsWidthRequest()
	{
		// Arrange
		var style = CreateStyle(VisualElement.WidthRequestProperty, 320d);

		// Act
		var rangeSlider = new RangeSlider { Style = style };

		// Assert
		rangeSlider.WidthRequest.Should().Be(320);
	}

	[Fact]
	public void PropertyChanges_ReachTheHandler()
	{
		// Arrange
		var rangeSlider = new RangeSlider();
		var handler = new MockRangeSliderHandler();
		rangeSlider.Handler = handler;
		(string Name, Action Change)[] changes =
		[
			(nameof(IRangeSlider.Minimum), () => rangeSlider.Minimum = -1),
			(nameof(IRangeSlider.Maximum), () => rangeSlider.Maximum = 100),
			(nameof(IRangeSlider.StepSize), () => rangeSlider.StepSize = 5),
			(nameof(IRangeSlider.LowerValue), () => rangeSlider.LowerValue = 10),
			(nameof(IRangeSlider.UpperValue), () => rangeSlider.UpperValue = 20),
			(nameof(IRangeSlider.TrackColor), () => rangeSlider.TrackColor = Colors.Red),
			(nameof(IRangeSlider.SelectedRangeColor), () => rangeSlider.SelectedRangeColor = Colors.Red),
			(nameof(IRangeSlider.LowerThumbColor), () => rangeSlider.LowerThumbColor = Colors.Red),
			(nameof(IRangeSlider.UpperThumbColor), () => rangeSlider.UpperThumbColor = Colors.Red),
			(nameof(IRangeSlider.TrackThickness), () => rangeSlider.TrackThickness = 14),
			(nameof(IRangeSlider.SelectedRangeThickness), () => rangeSlider.SelectedRangeThickness = 10),
			(nameof(IRangeSlider.TrackCornerRadius), () => rangeSlider.TrackCornerRadius = 7),
			(nameof(IRangeSlider.SelectedRangeCornerRadius), () => rangeSlider.SelectedRangeCornerRadius = 5),
			(nameof(IRangeSlider.LowerThumbDescription), () => rangeSlider.LowerThumbDescription = "Lowest price"),
			(nameof(IRangeSlider.UpperThumbDescription), () => rangeSlider.UpperThumbDescription = "Highest price"),
			(nameof(IView.IsEnabled), () => rangeSlider.IsEnabled = false)
		];

		foreach (var (name, change) in changes)
		{
			var mapCount = handler.GetMapCount(name);

			// Act
			change();

			// Assert
			handler.GetMapCount(name).Should().BeGreaterThan(mapCount, name);
		}

		// Assert
		RangeSliderHandler.RangeSliderMapper.GetKeys().Should().Contain(changes.Select(static change => change.Name)).And.Contain(nameof(IView.Semantics));
	}

	// The mapper also holds ViewMapper's keys, so only the method tells whether the control's own one is mapped
	[Theory]
	[InlineData(nameof(IView.Semantics))]
	[InlineData(nameof(IView.IsEnabled))]
	public void TheControlsOwnMethod_ReplacesTheViewMapping(string key)
	{
		// Arrange
		var viewMapping = ViewHandler.ViewMapper.GetProperty(key);

		// Act
		var mapping = RangeSliderHandler.RangeSliderMapper.GetProperty(key);

		// Assert
		mapping.Should().NotBeSameAs(viewMapping);
	}

	[Theory]
	[InlineData(nameof(RangeSlider.TrackThickness))]
	[InlineData(nameof(RangeSlider.SelectedRangeThickness))]
	[InlineData(nameof(RangeSlider.TrackCornerRadius))]
	[InlineData(nameof(RangeSlider.SelectedRangeCornerRadius))]
	public void TrackSizeChange_InvalidatesTheMeasure(string propertyName)
	{
		// Arrange
		var handler = new MockRangeSliderHandler();
		var rangeSlider = new RangeSlider { Handler = handler };
		var invalidationCount = handler.MeasureInvalidationCount;

		// Act
		switch (propertyName)
		{
			case nameof(RangeSlider.TrackThickness):
				rangeSlider.TrackThickness = 60;
				break;
			case nameof(RangeSlider.SelectedRangeThickness):
				rangeSlider.SelectedRangeThickness = 60;
				break;
			case nameof(RangeSlider.TrackCornerRadius):
				rangeSlider.TrackCornerRadius = 7;
				break;
			default:
				rangeSlider.SelectedRangeCornerRadius = 7;
				break;
		}

		// Assert
		handler.MeasureInvalidationCount.Should().BeGreaterThan(invalidationCount);
	}

	[Fact]
	public void EventHandlersThatCaptureALocal_KeepRunningAfterAGarbageCollection()
	{
		// Arrange
		var (rangeSlider, calledEvents) = CreateWithCapturingEventHandlers();

		// Act
		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
		rangeSlider.LowerValue = 0.2;
		rangeSlider.UpperValue = 0.8;
		((IRangeSlider)rangeSlider).DragStarted();
		((IRangeSlider)rangeSlider).DragCompleted();

		// Assert
		calledEvents.Should().Equal(nameof(RangeSlider.LowerValueChanged), nameof(RangeSlider.UpperValueChanged), nameof(RangeSlider.DragStarted), nameof(RangeSlider.DragCompleted));
	}

	[Theory]
	[InlineData(nameof(RangeSlider.LowerValue), 100, 50)]
	[InlineData(nameof(RangeSlider.UpperValue), 500, 600)]
	public void ValueWhoseDataTriggerEnds_FollowsTheRangeAgain(string valueName, double expectedValue, double expectedValueOfNewRange)
	{
		// Arrange
		var valueProperty = GetValueProperty(valueName);
		var rangeSlider = new RangeSlider { Minimum = 100, Maximum = 500, BindingContext = true };
		rangeSlider.Triggers.Add(new DataTrigger(typeof(RangeSlider))
		{
			Binding = Binding.Create(static (bool isBudgetOnly) => isBudgetOnly),
			Value = true,
			Setters = { new Setter { Property = valueProperty, Value = 300d } }
		});
		var valueWhileTriggered = rangeSlider.GetValue(valueProperty);

		// Act
		rangeSlider.BindingContext = false;
		var valueAfterTrigger = rangeSlider.GetValue(valueProperty);
		(rangeSlider.Minimum, rangeSlider.Maximum) = (50, 600);

		// Assert
		valueWhileTriggered.Should().Be(300d);
		valueAfterTrigger.Should().Be(expectedValue);
		rangeSlider.GetValue(valueProperty).Should().Be(expectedValueOfNewRange);
	}

	[Theory]
	[InlineData(nameof(RangeSlider.LowerValue), 300, 100, 50)]
	[InlineData(nameof(RangeSlider.UpperValue), 300, 500, 600)]
	[InlineData(nameof(RangeSlider.LowerValue), 0, 0, 50)]
	[InlineData(nameof(RangeSlider.UpperValue), 1, 1, 600)]
	public void ClearedValue_FollowsTheRangeAgain(string valueName, double value, double expectedValue, double expectedValueOfNewRange)
	{
		// Arrange
		var valueProperty = GetValueProperty(valueName);
		var rangeSlider = new RangeSlider { Minimum = 100, Maximum = 500 };
		rangeSlider.SetValue(valueProperty, value);

		// Act
		rangeSlider.ClearValue(valueProperty);
		var clearedValue = rangeSlider.GetValue(valueProperty);
		(rangeSlider.Minimum, rangeSlider.Maximum) = (50, 600);

		// Assert
		clearedValue.Should().Be(expectedValue);
		rangeSlider.GetValue(valueProperty).Should().Be(expectedValueOfNewRange);
	}

	[Fact]
	public void ToolkitRegistersTheHandler()
	{
		// Arrange
		var handlersFactory = ServiceProvider.GetRequiredService<IMauiHandlersFactory>();

		// Act
		var handlerType = handlersFactory.GetHandlerType(typeof(RangeSlider));

		// Assert
		handlerType.Should().Be<RangeSliderHandler>();
	}

	[Theory]
	[InlineData(100, 0, "(100)", "(0)")]
	[InlineData(200, 50, "(200)", "(50)")]
	public void RangeThatStaysReversed_TracesOneWarningWithBothValues(double minimum, double maximum, string expectedMinimum, string expectedMaximum)
	{
		// Arrange
		var rangeSlider = CreateAttachedRangeSlider();
		using var traces = new TraceRecorder();

		// Act
		rangeSlider.Minimum = minimum;
		rangeSlider.Maximum = maximum;
		RunDelayedActions();
		rangeSlider.Maximum = maximum - 1;
		RunDelayedActions();

		// Assert
		traces.Warnings.Should().ContainSingle().Which.Should().Contain(expectedMinimum).And.Contain(expectedMaximum);
		RangeSlider.ReversedRangeTraceDelay.Should().Be(TimeSpan.FromSeconds(5));
	}

	[Theory]
	[InlineData(100, 0)]
	public void RangeReversedBeforeTheHandlerArrives_TracesOneWarning(double minimum, double maximum)
	{
		// Arrange
		DispatcherProvider.SetCurrent(new MainThreadQueueingDispatcherProvider(dispatchedActions));
		var rangeSlider = new RangeSlider { Minimum = minimum, Maximum = maximum };
		using var traces = new TraceRecorder();

		// Act
		rangeSlider.Handler = new MockRangeSliderHandler();
		RunDelayedActions();

		// Assert
		traces.Warnings.Should().ContainSingle();
	}

	[Theory]
	[InlineData(100, 0)]
	public void ClosedPageThatComesBack_StillTraces(double minimum, double maximum)
	{
		// Arrange
		var rangeSlider = CreateAttachedRangeSlider();
		using var traces = new TraceRecorder();
		rangeSlider.Minimum = minimum;
		rangeSlider.Maximum = maximum;
		rangeSlider.Handler = null;
		RunDelayedActions();

		// Act
		rangeSlider.Handler = new MockRangeSliderHandler();
		RunDelayedActions();

		// Assert
		traces.Warnings.Should().ContainSingle();
	}

	[Theory]
	[InlineData(100, 0)]
	public void Trace_WaitsForItsDelay(double minimum, double maximum)
	{
		// Arrange
		var dispatcher = new DelayRecordingDispatcher();
		DispatcherProvider.SetCurrent(dispatcher);
		var rangeSlider = new RangeSlider { Handler = new MockRangeSliderHandler() };

		// Act
		rangeSlider.Minimum = minimum;
		rangeSlider.Maximum = maximum;

		// Assert
		dispatcher.Delays.Should().Equal(TimeSpan.FromSeconds(5));
	}

	[Theory]
	[InlineData(100, 0)]
	public void ReversedRangeWithoutAHandler_DispatchesNothing(double minimum, double maximum)
	{
		// Arrange
		DispatcherProvider.SetCurrent(new MainThreadQueueingDispatcherProvider(dispatchedActions));

		// Act
		_ = new RangeSlider { Minimum = minimum, Maximum = maximum };

		// Assert
		dispatchedActions.Should().BeEmpty();
	}

	[Theory]
	[InlineData(100, 200)]
	public void MinimumThenMaximum_TracesNothing(double minimum, double maximum)
	{
		// Arrange
		var rangeSlider = CreateAttachedRangeSlider();
		using var traces = new TraceRecorder();

		// Act
		rangeSlider.Minimum = minimum;
		rangeSlider.Maximum = maximum;
		RunDelayedActions();

		// Assert
		traces.Warnings.Should().BeEmpty();
	}

	[Theory]
	[InlineData(100, 200)]
	public void MaximumThatArrivesLater_TracesNothing(double minimum, double maximum)
	{
		// Arrange
		var rangeSlider = CreateAttachedRangeSlider();
		using var traces = new TraceRecorder();
		rangeSlider.Minimum = minimum;
		var isTraceScheduled = dispatchedActions.Count > 0;

		// Act
		rangeSlider.Maximum = maximum;
		RunDelayedActions();

		// Assert
		isTraceScheduled.Should().BeTrue();
		traces.Warnings.Should().BeEmpty();
	}

	[Theory]
	[InlineData(100, 200, 50)]
	public void LaterReversedRange_StillTraces(double minimum, double maximum, double reversedMaximum)
	{
		// Arrange
		var rangeSlider = CreateAttachedRangeSlider();
		using var traces = new TraceRecorder();
		rangeSlider.Minimum = minimum;
		rangeSlider.Maximum = maximum;
		RunDelayedActions();

		// Act
		rangeSlider.Maximum = reversedMaximum;
		RunDelayedActions();

		// Assert
		traces.Warnings.Should().ContainSingle();
	}

	[Fact]
	public void RecycledRow_TracesNothing()
	{
		// Arrange
		var cheap = new PriceFilter { Minimum = 0, Maximum = 100, Lower = 20, Upper = 80 };
		var expensive = new PriceFilter { Minimum = 500, Maximum = 1000, Lower = 600, Upper = 900 };
		var rangeSlider = CreateAttachedRangeSlider();
		using var traces = new TraceRecorder();
		foreach (var propertyName in rangeProperties)
		{
			Bind(rangeSlider, propertyName);
		}

		// Act
		rangeSlider.BindingContext = cheap;
		rangeSlider.BindingContext = expensive;
		rangeSlider.BindingContext = cheap;
		RunDelayedActions();

		// Assert
		traces.Warnings.Should().BeEmpty();
	}

	[Theory]
	[InlineData(100, 0)]
	public void ClosedPage_TracesNothing(double minimum, double maximum)
	{
		// Arrange
		var rangeSlider = CreateAttachedRangeSlider();
		using var traces = new TraceRecorder();
		rangeSlider.Minimum = minimum;
		rangeSlider.Maximum = maximum;

		// Act
		rangeSlider.Handler = null;
		RunDelayedActions();

		// Assert
		traces.Warnings.Should().BeEmpty();
	}

	[Theory]
	[InlineData(100, 100)]
	[InlineData(double.NaN, 100)]
	[InlineData(100, double.NaN)]
	public void EqualOrNaN_TracesNothing(double minimum, double maximum)
	{
		// Arrange
		var rangeSlider = CreateAttachedRangeSlider();
		using var traces = new TraceRecorder();

		// Act
		rangeSlider.Maximum = maximum;
		rangeSlider.Minimum = minimum;
		RunDelayedActions();

		// Assert
		traces.Warnings.Should().BeEmpty();
	}

	[Theory]
	[InlineData(1.5, 0.5, "(1.5)", "(0.5)")]
	public void TracedNumbers_AreInvariant(double minimum, double maximum, string expectedMinimum, string expectedMaximum)
	{
		// Arrange
		Thread.CurrentThread.CurrentCulture = new CultureInfo("tr-TR");
		var rangeSlider = CreateAttachedRangeSlider();
		using var traces = new TraceRecorder();

		// Act
		rangeSlider.Maximum = maximum;
		rangeSlider.Minimum = minimum;
		RunDelayedActions();

		// Assert
		traces.Warnings.Should().ContainSingle().Which.Should().Contain(expectedMinimum).And.Contain(expectedMaximum);
	}

	[Theory]
	[InlineData(100, 0)]
	public void ReversedRangeWithoutADispatcher_DoesNotThrow(double minimum, double maximum)
	{
		// Arrange
		DispatcherProvider.SetCurrent(null);
		Application.Current = null;

		// Act
		var createReversedRangeSlider = () => new RangeSlider { Minimum = minimum, Maximum = maximum };

		// Assert
		createReversedRangeSlider.Should().NotThrow();
	}

	static void Set(RangeSlider rangeSlider, string propertyName, PriceFilter values)
	{
		switch (propertyName)
		{
			case nameof(RangeSlider.Minimum):
				rangeSlider.Minimum = values.Minimum;
				break;
			case nameof(RangeSlider.Maximum):
				rangeSlider.Maximum = values.Maximum;
				break;
			case nameof(RangeSlider.StepSize):
				rangeSlider.StepSize = values.StepSize;
				break;
			case nameof(RangeSlider.LowerValue):
				rangeSlider.LowerValue = values.Lower;
				break;
			default:
				rangeSlider.UpperValue = values.Upper;
				break;
		}
	}

	static void Bind(RangeSlider rangeSlider, string propertyName)
	{
		switch (propertyName)
		{
			case nameof(RangeSlider.Minimum):
				rangeSlider.SetBinding(RangeSlider.MinimumProperty, BindingBase.Create(static (PriceFilter filter) => filter.Minimum));
				break;
			case nameof(RangeSlider.Maximum):
				rangeSlider.SetBinding(RangeSlider.MaximumProperty, BindingBase.Create(static (PriceFilter filter) => filter.Maximum));
				break;
			case nameof(RangeSlider.StepSize):
				rangeSlider.SetBinding(RangeSlider.StepSizeProperty, BindingBase.Create(static (PriceFilter filter) => filter.StepSize));
				break;
			case nameof(RangeSlider.LowerValue):
				rangeSlider.SetBinding(RangeSlider.LowerValueProperty, BindingBase.Create(static (PriceFilter filter) => filter.Lower));
				break;
			default:
				rangeSlider.SetBinding(RangeSlider.UpperValueProperty, BindingBase.Create(static (PriceFilter filter) => filter.Upper));
				break;
		}
	}

	static RangeSlider CreateBoundRangeSlider(PriceFilter viewModel)
	{
		var rangeSlider = new RangeSlider();
		foreach (var propertyName in rangeProperties)
		{
			Bind(rangeSlider, propertyName);
		}

		rangeSlider.BindingContext = viewModel;

		return rangeSlider;
	}

	static Style CreateStyle(BindableProperty property, object value) => new(typeof(RangeSlider))
	{
		Setters = { new Setter { Property = property, Value = value } }
	};

	static IEnumerable<string[]> GetPermutations(string[] items) => items.Length <= 1
		? [items]
		: items.SelectMany(first => GetPermutations([.. items.Where(item => item != first)]).Select(rest => (string[])[first, .. rest]));

	// Not inlined, so that no local of the test keeps the event handlers alive
	[MethodImpl(MethodImplOptions.NoInlining)]
	static (RangeSlider RangeSlider, List<string> CalledEvents) CreateWithCapturingEventHandlers()
	{
		var rangeSlider = new RangeSlider();
		var calledEvents = new List<string>();
		rangeSlider.LowerValueChanged += (_, _) => calledEvents.Add(nameof(RangeSlider.LowerValueChanged));
		rangeSlider.UpperValueChanged += (_, _) => calledEvents.Add(nameof(RangeSlider.UpperValueChanged));
		rangeSlider.DragStarted += (_, _) => calledEvents.Add(nameof(RangeSlider.DragStarted));
		rangeSlider.DragCompleted += (_, _) => calledEvents.Add(nameof(RangeSlider.DragCompleted));

		return (rangeSlider, calledEvents);
	}

	static BindableProperty GetValueProperty(string valueName) => valueName is nameof(RangeSlider.LowerValue) ? RangeSlider.LowerValueProperty : RangeSlider.UpperValueProperty;

	// Queues what the control dispatches, so that the test decides when the trace delay has passed
	RangeSlider CreateAttachedRangeSlider()
	{
		DispatcherProvider.SetCurrent(new MainThreadQueueingDispatcherProvider(dispatchedActions));

		return new RangeSlider { Handler = new MockRangeSliderHandler() };
	}

	void RunDelayedActions()
	{
		while (dispatchedActions.TryDequeue(out var action))
		{
			action();
		}
	}

	public sealed class PriceFilter : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public double Minimum { get; set; }

		public double Maximum { get; set; }

		public double? StepSize { get; set; }

		public double Lower
		{
			get;
			set
			{
				field = value;
				OnPropertyChanged();
			}
		}

		public double Upper
		{
			get;
			set
			{
				field = value;
				OnPropertyChanged();
			}
		}

		void OnPropertyChanged([CallerMemberName] string? propertyName = null) => PropertyChanged?.Invoke(this, new(propertyName));
	}

	sealed class DelayRecordingDispatcher : IDispatcherProvider, IDispatcher
	{
		public List<TimeSpan> Delays { get; } = [];

		public bool IsDispatchRequired => false;

		public IDispatcher GetForCurrentThread() => this;

		public IDispatcherTimer CreateTimer() => throw new NotSupportedException();

		public bool Dispatch(Action action) => true;

		public bool DispatchDelayed(TimeSpan delay, Action action)
		{
			Delays.Add(delay);
			return true;
		}
	}

	sealed class TraceRecorder : TraceListener
	{
		public TraceRecorder() => Trace.Listeners.Add(this);

		public List<string> Warnings { get; } = [];

		public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? message)
		{
			if (eventType is TraceEventType.Warning && message?.StartsWith("RangeSlider:", StringComparison.Ordinal) is true)
			{
				Warnings.Add(message);
			}
		}

		public override void Write(string? message)
		{
		}

		public override void WriteLine(string? message)
		{
		}

		protected override void Dispose(bool disposing)
		{
			Trace.Listeners.Remove(this);
			base.Dispose(disposing);
		}
	}
}