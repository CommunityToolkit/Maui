namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Decides whether a camera session uses the vendor extension mode that the camera view has selected.
/// </summary>
static class CameraExtensionDecision
{
	/// <summary>
	/// Returns whether to enable the extension mode for the session that is about to bind.
	/// </summary>
	/// <param name="isExtensionAvailable">Whether the device offers the mode for the camera.</param>
	/// <param name="willBindScenario">Whether the session binds a camera scenario.</param>
	/// <param name="isExtensionModeExplicit">Whether the app chose the mode itself instead of keeping the default.</param>
	/// <param name="isScenarioAnalysisSupported">Whether the extension can run the analysis of the scenario.</param>
	public static bool ShouldEnableExtension(bool isExtensionAvailable, bool willBindScenario, bool isExtensionModeExplicit, bool isScenarioAnalysisSupported)
	{
		if (!isExtensionAvailable)
		{
			return false;
		}

		// The default mode is not the app's choice, so it must not cost the app its scenario. An explicit mode keeps the documented fallback.
		return !willBindScenario || isExtensionModeExplicit || isScenarioAnalysisSupported;
	}
}
