namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Construction options for MediaElement, for example, to create an Android SurfaceView or TextureView
/// </summary>
public class MediaElementOptions
{
	readonly MauiAppBuilder? builder;

	internal MediaElementOptions()
	{

	}

	internal MediaElementOptions(in MauiAppBuilder builder) : this()
	{
		this.builder = builder;
	}

	/// <summary>
	/// Set Android Foreground Service for MediaElement on construction
	/// </summary>
	internal static bool IsAndroidForegroundServiceEnabled { get; private set; }

	/// <summary>
	/// Set Android View type for MediaElement as SurfaceView or TextureView on construction
	/// </summary>
	internal static AndroidViewType DefaultAndroidViewType { get; private set; } = DoesRemovingASurfaceViewCrash ? AndroidViewType.TextureView : AndroidViewType.SurfaceView;

	// Android 8.0 through 10 can crash natively when a SurfaceView is removed while a render thread updates its position; AOSP 005c63e8c6e6 fixed it in Android 11.
	// CameraManager also covers Android 11 and 12, where a smaller gap remained (AOSP 2cafd8b44d0b): 60,000 removals of a MediaElement there caused no crash (#3591)
	static bool DoesRemovingASurfaceViewCrash => OperatingSystem.IsAndroidVersionAtLeast(26) && !OperatingSystem.IsAndroidVersionAtLeast(30);

	/// <summary>
	/// Set Android View type for MediaElement as SurfaceView or TextureView on construction
	/// </summary>
	/// <remarks>
	/// If your app doesn't call this method, the default is <see cref="AndroidViewType.TextureView"/> on Android 8.0 through 10 (API 26 through 29), where removing a
	/// <see cref="AndroidViewType.SurfaceView"/> can crash the app, and <see cref="AndroidViewType.SurfaceView"/> on Android 11 (API 30) and later.
	/// </remarks>
	public void SetDefaultAndroidViewType(AndroidViewType androidViewType) => DefaultAndroidViewType = androidViewType;

	/// <summary>
	/// Set Android Foreground Service for MediaElement on construction
	/// </summary>
	/// <remarks>When <c>true</c>, the following permissions are automatically added to the Android Manifest by CommunityToolkit.Maui.MediaElement: FOREGROUND_SERVICE, MEDIA_CONTENT_CONTROL, POST_NOTIFICATIONS, FOREGROUND_SERVICE_MEDIA_PLAYBACK.</remarks>
	/// <param name="isEnabled"><c>true</c> to show the media notification on Android through a foreground service.</param>
	public void SetIsAndroidForegroundServiceEnabled(bool isEnabled) => IsAndroidForegroundServiceEnabled = isEnabled;

	internal static void UpdateIsAndroidForegroundServiceEnabledWithUseMauiCommunityToolkitMediaElementParameter(bool isEnabled) => IsAndroidForegroundServiceEnabled |= isEnabled;
}