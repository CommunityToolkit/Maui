using System.Runtime.Versioning;
using Android.Graphics;

namespace CommunityToolkit.Maui.Core;

public abstract partial class LiveCameraEffectScenario
{
	/// <summary>Creates the effect to apply to the viewfinder, or returns null to show the original preview.</summary>
	/// <remarks>Called on the UI thread when the preview starts and when the effect is invalidated.
	/// Ownership of the returned effect passes to the toolkit.</remarks>
	[SupportedOSPlatform("android31.0")]
	protected internal abstract RenderEffect? CreatePreviewEffect();
}
