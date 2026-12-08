using System.Runtime.Versioning;
using Android.Graphics;

namespace CommunityToolkit.Maui.Core;

[SupportedOSPlatform("android31.0")]
public abstract partial class PreviewEffectCameraScenario
{
	/// <summary>Creates the effect that the viewfinder applies, for example <c>RenderEffect.CreateColorFilterEffect</c>, or returns <see langword="null"/> to show the preview unchanged.</summary>
	/// <returns>A new effect, or <see langword="null"/>. The toolkit applies it and then disposes the returned .NET object (the viewfinder keeps the native effect), so return a new one each time.</returns>
	/// <remarks>Called on the main thread when a preview session starts, before <see cref="CameraScenario.OnAttached"/>, and after each <see cref="InvalidatePreviewEffect"/> call
	/// while the session runs. If it throws at the start, the preview runs without the effect and <see cref="Views.CameraView.ErrorOccurred"/> reports it; if it throws later,
	/// the viewfinder shows the preview unchanged and the first failure of the session is reported.</remarks>
	protected abstract RenderEffect? CreatePreviewEffect();

	internal RenderEffect? CreatePreviewEffectForSession() => CreatePreviewEffect();
}
