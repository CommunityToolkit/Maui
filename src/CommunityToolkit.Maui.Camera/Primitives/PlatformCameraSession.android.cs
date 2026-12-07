using Java.Util.Concurrent;

namespace CommunityToolkit.Maui.Core;

public sealed partial class PlatformCameraSession
{
	internal PlatformCameraSession(CameraInfo camera, IExecutor analysisExecutor)
	{
		Camera = camera;
		AnalysisExecutor = analysisExecutor;
	}

	/// <summary>
	/// Gets a background executor (one thread) that the toolkit created for analysis. Pass it to <c>ImageAnalysis.SetAnalyzer</c> or to ML Kit
	/// so that your analyzer runs off the main thread.
	/// </summary>
	/// <remarks>
	/// The toolkit owns it. The same executor serves every session while the view's handler is connected, and it runs queued work in order,
	/// also after <see cref="CameraScenario.OnDetached"/>. To release what your analyzer uses safely, queue the release on this executor with <c>Execute</c>.
	/// </remarks>
	public IExecutor AnalysisExecutor { get; }
}
