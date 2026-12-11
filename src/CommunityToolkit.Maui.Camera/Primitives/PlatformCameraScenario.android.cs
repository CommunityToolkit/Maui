using AndroidX.Camera.Core;

namespace CommunityToolkit.Maui.Core;

public abstract partial class PlatformCameraScenario
{
	/// <summary>
	/// Creates the CameraX use case, for example an <c>ImageAnalysis</c> with your analyzer, that the toolkit binds to the camera for one preview session.
	/// </summary>
	/// <param name="session">What the toolkit provides for this session, such as <see cref="PlatformCameraSession.AnalysisExecutor"/>,
	/// the background executor to run your analyzer on.</param>
	/// <returns>A new use case. The toolkit binds it next to its own preview and photo use cases and unbinds it when the session ends.
	/// It doesn't dispose it: release it, and anything you created with it, such as an ML Kit client, in <see cref="CameraScenario.OnDetached"/>.</returns>
	/// <remarks>
	/// <para>Called on the main thread at the start of each preview session, before <see cref="CameraScenario.OnAttached"/>.</para>
	/// <para>CameraX can't bind every combination of use cases, for example with some extension modes.
	/// While the app has not chosen an extension mode, the view binds the scenario without the default extension mode when the device's extension can't run your use case's analysis.
	/// If binding fails, the preview continues without the scenario and the view raises <see cref="Views.CameraView.ErrorOccurred"/>.
	/// <see cref="CameraScenario.OnAttached"/> doesn't run then, but <see cref="CameraScenario.OnDetached"/> does.</para>
	/// <para>While a video recording runs, the scenario is not bound: its session ends when the recording starts, and a new one starts when it stops.</para>
	/// </remarks>
	protected abstract UseCase CreateUseCase(PlatformCameraSession session);

	internal UseCase CreateUseCaseForSession(PlatformCameraSession session)
	{
		var useCase = CreateUseCase(session);
		BeginSession();
		return useCase ?? throw new CameraException($"{nameof(CreateUseCase)} returned null.");
	}
}