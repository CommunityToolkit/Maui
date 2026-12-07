using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

// The counterpart of dotnet/maui's ControlsHandlerTestBase.
public abstract class CameraHandlerTestBase : HandlerTestBase
{
	// CameraView and CameraViewHandler resolve ICameraProvider from the running app (IPlatformApplication.Current.Services, see MauiProgram),
	// not from the MauiApp that configureBuilder configures.
	protected void SetupBuilder(Action<MauiAppBuilder>? configureBuilder = null)
	{
		if (IsHandlerCreated)
		{
			throw new InvalidOperationException($"{nameof(SetupBuilder)} must run before the test uses {nameof(MauiContext)} or creates a handler.");
		}

		EnsureHandlerCreated(configureBuilder);
	}

	protected override MauiAppBuilder ConfigureBuilder(MauiAppBuilder mauiAppBuilder) =>
		base.ConfigureBuilder(mauiAppBuilder).UseMauiCommunityToolkitCamera();

#if !ANDROID
	protected async Task RunWithConnectedManagerAsync(CameraScenario scenario, List<Exception> reportedErrors, Func<CameraManager, CameraView, CancellationToken, Task> verify)
	{
		SetupBuilder();
		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
		await InvokeOnMainThreadAsync(async () =>
		{
			using var view = new CameraView { Scenario = scenario };
			view.ErrorOccurred += (_, e) => reportedErrors.Add(e.Exception);
			using var provider = new CameraProvider();
			await CameraFrameAnalysisTests.RequireCameraAsync(provider, timeout.Token);
			using var manager = new CameraManager(MauiContext, view, provider, () => { });
			manager.CreatePlatformView();
			await manager.ConnectCamera(timeout.Token);
			await verify(manager, view, timeout.Token);
		});
	}
#endif
}
