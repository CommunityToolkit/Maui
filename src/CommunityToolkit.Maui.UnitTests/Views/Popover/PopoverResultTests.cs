using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class PopoverResultTests : BaseViewTest
{
	[Theory]
	[InlineData(PopoverCloseReason.Unknown, true)]
	[InlineData(PopoverCloseReason.ClosedByApp, false)]
	[InlineData(PopoverCloseReason.DismissedByUser, true)]
	[InlineData(PopoverCloseReason.AnchorUnloaded, true)]
	[InlineData(PopoverCloseReason.WindowDestroyed, true)]
	[InlineData(PopoverCloseReason.AnchorUnavailable, true)]
	public void WasDismissedByTappingOutsideOfPopover_IsFalseOnlyForClosedByApp(PopoverCloseReason closeReason, bool expected)
	{
		// Arrange
		IPopoverResult result = new PopoverResult(closeReason);

		// Act & Assert
		result.WasDismissedByTappingOutsideOfPopover.Should().Be(expected);
	}

	[Fact]
	public void WasDismissedByTappingOutsideOfPopover_CoversEveryPopoverCloseReason()
	{
		// Arrange
		var closeReasons = Enum.GetValues<PopoverCloseReason>();

		// Act & Assert
		foreach (var closeReason in closeReasons)
		{
			IPopoverResult result = new PopoverResult(closeReason);
			result.WasDismissedByTappingOutsideOfPopover.Should().Be(closeReason is not PopoverCloseReason.ClosedByApp);
		}
	}

	[Fact]
	public void ResultT_DismissedNonNullableValueType_ReadingResultThrowsInvalidCastException()
	{
		// Arrange
		IPopoverResult<bool> result = new PopoverResult<bool>(PopoverCloseReason.DismissedByUser, false);

		// Act & Assert
		Assert.ThrowsAny<InvalidCastException>(() => result.Result);
	}

	[Fact]
	public void ResultT_DismissedNullableValueType_ResultIsNull()
	{
		// Arrange
		IPopoverResult<int?> result = new PopoverResult<int?>(PopoverCloseReason.DismissedByUser, null);

		// Act & Assert
		result.Result.Should().BeNull();
	}

	[Fact]
	public void ResultT_DismissedReferenceType_ResultIsNull()
	{
		// Arrange
		IPopoverResult<string> result = new PopoverResult<string>(PopoverCloseReason.DismissedByUser, null);

		// Act & Assert
		result.Result.Should().BeNull();
	}

	[Fact]
	public void ResultT_ClosedByAppWithValue_ReturnsTheValue()
	{
		// Arrange
		IPopoverResult<int> result = new PopoverResult<int>(PopoverCloseReason.ClosedByApp, 42);

		// Act & Assert
		result.Result.Should().Be(42);
	}

	[Fact]
	public void GetSolidBackgroundColor_BackgroundColorSet_ReturnsIt()
	{
		// Arrange
		var popover = new Popover { BackgroundColor = Colors.Red };

		// Act & Assert
		popover.GetSolidBackgroundColor().Should().Be(Colors.Red);
	}

	[Fact]
	public void GetSolidBackgroundColor_SolidColorBrushBackground_ReturnsItsColor()
	{
		// Arrange
		var popover = new Popover { Background = new SolidColorBrush(Colors.Green) };

		// Act & Assert
		popover.GetSolidBackgroundColor().Should().Be(Colors.Green);
	}

	[Fact]
	public void GetSolidBackgroundColor_GradientBackground_ReturnsBackgroundColorOrNull()
	{
		// Arrange
		var popover = new Popover { Background = new LinearGradientBrush([new GradientStop(Colors.Red, 0), new GradientStop(Colors.Blue, 1)]) };

		// Act & Assert
		popover.GetSolidBackgroundColor().Should().BeNull();
	}

	[Fact]
	public void ToString_DismissedPopoverResultOfNonNullableType_DoesNotThrow()
	{
		// Arrange
		var result = new PopoverResult<bool>(PopoverCloseReason.DismissedByUser, default);

		// Act
		var text = result.ToString();

		// Assert
		text.Should().Contain("CloseReason = DismissedByUser");
		text.Should().Contain("Result = (none)");
	}

	[Fact]
	public void ToString_PopoverResultClosedByApp_ContainsTheResult()
	{
		// Arrange
		var result = new PopoverResult<bool>(PopoverCloseReason.ClosedByApp, true);

		// Act
		var text = result.ToString();

		// Assert
		text.Should().Contain("Result = True");
	}
}
