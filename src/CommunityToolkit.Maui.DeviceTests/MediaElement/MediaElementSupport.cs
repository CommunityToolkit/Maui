namespace CommunityToolkit.Maui.DeviceTests;

// The app's Android minimum is 24 (the libraries' lowest), but MediaElement needs 26 (it is [SupportedOSPlatform("Android26.0")]).
static class MediaElementSupport
{
	public const string UnsupportedReason = "MediaElement needs Android 8.0 (API 26).";

	public static bool IsSupported => !OperatingSystem.IsAndroid() || OperatingSystem.IsAndroidVersionAtLeast(26);

	public static void SkipIfUnsupported() => Skip.IfNot(IsSupported, UnsupportedReason);

#if ANDROID
	/// <summary>
	/// On the API 28 emulator (and, by the same skip, API 27) the media codec service (omx@1.0-service) crashes now and then while it decodes (SIGSEGV,
	/// "&gt;&gt;&gt; media.codec &lt;&lt;&lt;" in logcat) and ExoPlayer fails the load with ERROR_CODE_DECODING_FAILED: 1 of 30 loads of the
	/// 2 s test video, and it was seen in full runs too. None of the code these tests cover depends on the Android version
	/// (OnVideoSizeChanged, the resize modes, the TextureView), so they run on API 29 and later and on devices, and skip visibly on the old
	/// emulator instead of failing CI at random.
	/// </summary>
	public static void SkipWhereTheVideoDecoderIsUnreliable() =>
		Skip.If(!OperatingSystem.IsAndroidVersionAtLeast(29) && IsEmulator(),
			"The API 28 emulator's media codec service crashes intermittently while decoding H.264 (ERROR_CODE_DECODING_FAILED), and the older emulators (API 27 in CI) are skipped with it; the video tests cover no version-specific code and run on API 29+ and on devices.");

	static bool IsEmulator() => Android.OS.Build.Hardware is "ranchu" or "goldfish";
#endif
}