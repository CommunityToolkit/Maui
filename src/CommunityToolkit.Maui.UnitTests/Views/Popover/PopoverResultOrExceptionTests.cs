using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class PopoverResultOrExceptionTests
{
	[Fact]
	public void GenericUnion_ImplicitConversion_KeepsResult()
	{
		// Arrange
		IPopoverResult<string> popoverResult = new PopoverResult<string>(PopoverCloseReason.ClosedByApp, "Result");
		PopoverResultOrException<string> genericUnion = popoverResult;

		// Act
		PopoverResultOrException union = genericUnion;

		// Assert
		Assert.Same(popoverResult, union.Value);
	}

	[Fact]
	public void GenericUnion_ImplicitConversion_KeepsException()
	{
		// Arrange
		var exception = new InvalidOperationException("Failed");
		PopoverResultOrException<string> genericUnion = exception;

		// Act
		PopoverResultOrException union = genericUnion;

		// Assert
		Assert.Same(exception, union.Value);
	}

	[Fact]
	public void GenericUnion_ImplicitConversion_DefaultIsDefault()
	{
		// Arrange
		PopoverResultOrException<string> genericUnion = default;

		// Act
		PopoverResultOrException union = genericUnion;

		// Assert
		union.Value.Should().BeNull();
	}

	[Fact]
	public void Union_Default_HoldsNullValue()
	{
		// Arrange
		PopoverResultOrException union = default;

		// Act & Assert
		union.Value.Should().BeNull();
	}
}
