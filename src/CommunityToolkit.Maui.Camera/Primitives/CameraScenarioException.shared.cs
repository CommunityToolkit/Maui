namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Reports that a <see cref="CameraScenario"/> failed: it couldn't be attached to the camera, one of its methods threw, or its frames couldn't be read.
/// <see cref="Views.CameraView.ErrorOccurred"/> delivers it in <see cref="ErrorOccurredEventArgs.Exception"/>.
/// </summary>
/// <remarks>
/// <see cref="Exception.InnerException"/> holds the original exception, for example the one your <see cref="FrameAnalysisCameraScenario.AnalyzeFrame"/> threw.
/// After an attach failure, the preview runs without the scenario until the next session. After a frame failure, the scenario keeps receiving frames.
/// </remarks>
public sealed class CameraScenarioException : CameraException
{
	/// <summary>Initializes a new instance of the <see cref="CameraScenarioException"/> class. The toolkit creates these;
	/// create one yourself to unit-test an <see cref="Views.CameraView.ErrorOccurred"/> handler with <see cref="ErrorOccurredEventArgs"/>.</summary>
	/// <param name="message">What failed, for example that the scenario couldn't be attached.</param>
	/// <param name="scenario">The scenario that failed.</param>
	/// <param name="innerException">The original exception, or <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="scenario"/> is <see langword="null"/>.</exception>
	public CameraScenarioException(string message, CameraScenario scenario, Exception? innerException) : base(message, innerException)
	{
		ArgumentNullException.ThrowIfNull(scenario);
		Scenario = scenario;
	}

	/// <summary>Gets the scenario that failed: the instance assigned to <see cref="Views.CameraView.Scenario"/>.</summary>
	public CameraScenario Scenario { get; }
}
