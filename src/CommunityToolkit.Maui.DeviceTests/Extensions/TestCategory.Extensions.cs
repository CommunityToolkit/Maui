namespace CommunityToolkit.Maui.DeviceTests;

public static partial class TestCategory
{
	public const string AndroidViewGroupExtensions = nameof(AndroidViewGroupExtensions);

	public const string AndroidWindowExtensions = nameof(AndroidWindowExtensions);

	public const string BrushExtensions = nameof(BrushExtensions);

	// Shared code, but its animations run on the platform's animation ticker, so its tests run on devices.
	public const string ColorAnimationExtensions = nameof(ColorAnimationExtensions);

	public const string KeyboardExtensions = nameof(KeyboardExtensions);

	public const string PlatformViewExtensions = nameof(PlatformViewExtensions);

	// Shared code, but #3487 was a behavior of the runtimes of the devices (CoreCLR on iOS and Mac Catalyst), which the unit tests do not run on.
	public const string SafeFireAndForgetExtensions = nameof(SafeFireAndForgetExtensions);

	public const string UIViewExtensions = nameof(UIViewExtensions);
}