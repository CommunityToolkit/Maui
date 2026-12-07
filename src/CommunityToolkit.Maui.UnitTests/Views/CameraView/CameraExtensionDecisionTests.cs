using CommunityToolkit.Maui.Core;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class CameraExtensionDecisionTests
{
	public static TheoryData<bool, bool> ExplicitAndAnalysisSupportedCombinations => new()
	{
		{ false, false },
		{ false, true },
		{ true, false },
		{ true, true }
	};

	[Theory]
	[MemberData(nameof(ExplicitAndAnalysisSupportedCombinations))]
	public void NeverEnablesAnExtensionTheDeviceDoesNotOffer(bool isExplicit, bool isAnalysisSupported)
	{
		Assert.False(CameraExtensionDecision.ShouldEnableExtension(false, true, isExplicit, isAnalysisSupported));
		Assert.False(CameraExtensionDecision.ShouldEnableExtension(false, false, isExplicit, isAnalysisSupported));
	}

	[Theory]
	[MemberData(nameof(ExplicitAndAnalysisSupportedCombinations))]
	public void KeepsTheExtensionWhenNoScenarioBinds(bool isExplicit, bool isAnalysisSupported)
	{
		Assert.True(CameraExtensionDecision.ShouldEnableExtension(true, false, isExplicit, isAnalysisSupported));
	}

	[Fact]
	public void SkipsTheImplicitDefaultExtensionWhenItCannotRunTheScenarioAnalysis()
	{
		Assert.False(CameraExtensionDecision.ShouldEnableExtension(true, true, false, false));
	}

	[Fact]
	public void KeepsTheImplicitDefaultExtensionWhenItCanRunTheScenarioAnalysis()
	{
		Assert.True(CameraExtensionDecision.ShouldEnableExtension(true, true, false, true));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void KeepsAnExplicitExtensionSoThatTheDocumentedFallbackApplies(bool isAnalysisSupported)
	{
		Assert.True(CameraExtensionDecision.ShouldEnableExtension(true, true, true, isAnalysisSupported));
	}
}
