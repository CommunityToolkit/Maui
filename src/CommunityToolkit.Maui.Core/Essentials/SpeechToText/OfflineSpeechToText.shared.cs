using System.Globalization;
using System.Runtime.Versioning;

namespace CommunityToolkit.Maui.Media;

/// <inheritdoc cref="ISpeechToText"/>
/// <remarks>
/// <para>Offline Speech-To-Text recognizes speech on the device, without sending the audio to a server.</para>
/// <para>Android requires Android 14 (API 34) or later and an on-device language for the culture. iOS and Mac Catalyst require on-device recognition for the culture.</para>
/// <para>On Windows it uses System.Speech, which needs built-in COM interop. A trimmed app must set <c>BuiltInComInteropSupport</c> to <see langword="true"/> in its project file. Otherwise <see cref="StartListenAsync"/> throws <see cref="NotSupportedException"/>, and <see cref="RecognizeAsync"/> returns a failed result with it. NativeAOT does not support built-in COM.</para>
/// </remarks>
public static class OfflineSpeechToText
{
	static Lazy<ISpeechToText> defaultImplementation = new(new OfflineSpeechToTextImplementation());

	/// <summary>
	/// Default implementation of <see cref="ISpeechToText"/>
	/// </summary>
	public static ISpeechToText Default => defaultImplementation.Value;

	/// <inheritdoc cref="ISpeechToText.StartListenAsync"/>
	public static Task StartListenAsync(SpeechToTextOptions options, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(options);

		return Default.StartListenAsync(options, cancellationToken);
	}

	/// <inheritdoc cref="ISpeechToText.StopListenAsync"/>
	public static Task StopListenAsync(CancellationToken cancellationToken = default) =>
		Default.StopListenAsync(cancellationToken);

	/// <inheritdoc cref="ISpeechToText.RecognizeAsync"/>
#if ANDROID
	[SupportedOSPlatform("android34.0")]
#endif
	public static Task<SpeechToTextResult> RecognizeAsync(Stream stream, SpeechToTextOptions options, CancellationToken cancellationToken = default) =>
		Default.RecognizeAsync(stream, options, cancellationToken);

	/// <inheritdoc cref="ISpeechToText.RequestPermissions"/>
	public static Task<bool> RequestPermissions(CancellationToken cancellationToken = default) =>
		Default.RequestPermissions(cancellationToken);

	internal static void SetDefault(ISpeechToText implementation) =>
		defaultImplementation = new(implementation);
}