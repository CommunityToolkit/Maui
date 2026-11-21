using CommunityToolkit.Maui.Animations;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

public class FlipProjectionTests : BaseTest
{
	[Fact]
	public void IsWhatMauiWritesFor_ValuesReadBackThroughFloat_Matches()
	{
		var view = new Label { RotationY = 12.3 };

		FlipProjection.IsWhatMauiWritesFor(view, 0, (float)-12.3, 0).Should().BeTrue();
	}

	[Fact]
	public void IsWhatMauiWritesFor_ExactDoubleDifferingOnlyByFloatRounding_Matches()
	{
		var view = new Label { RotationX = 0.1 + 0.2, RotationY = 33.333333333333 };

		FlipProjection.IsWhatMauiWritesFor(view, (float)-(0.1 + 0.2), (float)-33.333333333333, 0).Should().BeTrue();
	}

	[Fact]
	public void IsWhatMauiWritesFor_ViewNotTurnedOnXOrY_NeverMatches()
	{
		var view = new Label { Rotation = 10 };

		FlipProjection.IsWhatMauiWritesFor(view, 0, 0, -10).Should().BeFalse();
	}

	[Fact]
	public void IsWhatMauiWritesFor_DefaultProjectionOnTurnedView_DoesNotMatch()
	{
		var view = new Label { RotationY = 45 };

		FlipProjection.IsWhatMauiWritesFor(view, 0, 0, 0).Should().BeFalse();
	}

	[Fact]
	public void IsWhatMauiWritesFor_RotationZMismatch_DoesNotMatch()
	{
		var view = new Label { RotationX = 20, Rotation = 30 };

		FlipProjection.IsWhatMauiWritesFor(view, -20, 0, -31).Should().BeFalse();
	}

	[Fact]
	public void IsWhatMauiWritesFor_RotationZMatches_Matches()
	{
		var view = new Label { RotationX = 20, Rotation = 30 };

		FlipProjection.IsWhatMauiWritesFor(view, -20, 0, -30).Should().BeTrue();
	}
}
