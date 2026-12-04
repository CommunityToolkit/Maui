using System.Globalization;
using System.Runtime.Versioning;

namespace CommunityToolkit.Maui.Media;

/// <inheritdoc cref="ISpeechToText"/>
/// <remarks>Offline Speech-To-Text provides offline speech recognition.</remarks>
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