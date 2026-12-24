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
	/// Whether navigation that covers, hides or pops the page of a MediaElement pauses or stops its media
	/// </summary>
	internal static bool ShouldPauseOnNavigation { get; private set; } = true;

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

	/// <summary>
	/// Sets whether a MediaElement pauses or stops when navigation covers, hides or pops its page. The default is <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// <para>When <see langword="true"/>, video pauses when its page is covered by another page or hidden by a tab or flyout item, audio without
	/// video keeps playing, and all media stops when its page is popped. Playback never resumes on its own when the user comes back.
	/// The toolkit's Popup, alerts and video in picture-in-picture don't pause.</para>
	/// <para>When <see langword="false"/>, media keeps playing until the app pauses or stops it. A popped page still stops, because .NET MAUI
	/// disconnects its handlers, unless the MediaElement sets <c>HandlerProperties.DisconnectPolicy</c> to <c>Manual</c>.</para>
	/// <para>With both values, full screen ends when the page is covered, hidden or popped, except on iOS and Mac Catalyst, where only the user
	/// can leave full screen.</para>
	/// <para>On iOS and Mac Catalyst, .NET MAUI releases the player when a Shell switches to another flyout item or TabBar, so audio stops too.
	/// When the user comes back, the media opens again at its start. <c>ShouldAutoPlay</c> then plays it, except video that navigation paused.</para>
	/// <para>Known limit when <see langword="true"/>: when a Shell switches to another flyout item or TabBar, .NET MAUI removes a page that
	/// <c>ContentTemplate</c> created from the app's services (for example with <c>AddTransient</c> or <c>AddSingleton</c>). The MediaElement can't
	/// tell that from a popped page, so all its media stops, audio included, even when the same singleton page is shown again later.</para>
	/// </remarks>
	/// <param name="shouldPauseOnNavigation"><see langword="false"/> to keep playing when the page of the MediaElement is covered or hidden.</param>
	public void SetShouldPauseOnNavigation(bool shouldPauseOnNavigation) => ShouldPauseOnNavigation = shouldPauseOnNavigation;

	internal static void UpdateIsAndroidForegroundServiceEnabledWithUseMauiCommunityToolkitMediaElementParameter(bool isEnabled) => IsAndroidForegroundServiceEnabled |= isEnabled;
}