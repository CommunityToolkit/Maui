namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Integrates platform-native camera processing with the preview session.
/// </summary>
/// <remarks>Implement the native camera hooks for each target platform. For a shared pixel-processing implementation, use
/// <see cref="FrameAnalysisCameraScenario"/>.</remarks>
public abstract partial class PlatformCameraScenario : CameraScenario
{
}
