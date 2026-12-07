namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Plugs a native camera pipeline into the preview session: a CameraX use case on Android, an <c>AVCaptureOutput</c> on iOS and Mac Catalyst,
/// or processing attached to <c>MediaCapture</c> on Windows.
/// </summary>
/// <remarks>
/// <para>Use it when a native library needs the camera directly, for example ML Kit barcode scanning on Android or <c>AVCaptureMetadataOutput</c> on iOS.
/// For analysis in shared .NET code, use <see cref="FrameAnalysisCameraScenario"/> instead.</para>
/// <para>Each platform has its own members. Implement them in your platform folders (Platforms/Android, Platforms/iOS, ...).</para>
/// <para>When a preview session starts, the toolkit calls them on the main thread in this order:</para>
/// <list type="number">
/// <item><description>Android: <c>CreateUseCase</c>, then it binds the use case to the camera. iOS and Mac Catalyst: <c>CreateCaptureOutput</c>,
/// then it adds the output to the capture session. Windows: <c>AttachToMediaCapture</c>.</description></item>
/// <item><description><see cref="CameraScenario.OnAttached"/>.</description></item>
/// </list>
/// <para>When the session ends, the toolkit unbinds the use case, removes the output, or disposes what <c>AttachToMediaCapture</c> returned,
/// and then calls <see cref="CameraScenario.OnDetached"/>.</para>
/// <para>If the toolkit can't use what your create method returned (CameraX can't bind the use case, or the capture session can't add the output),
/// the preview continues without the scenario, <see cref="CameraScenario.OnAttached"/> doesn't run, and <see cref="CameraScenario.OnDetached"/> still runs
/// once so that you can release what you created. On Windows, when the session ends before <c>AttachToMediaCapture</c> returns, the toolkit disposes
/// what it returned and neither hook runs.</para>
/// <para>The create method runs once per session, and one instance has many sessions, so return a new native object each time.</para>
/// </remarks>
public abstract partial class PlatformCameraScenario : CameraScenario
{
}
