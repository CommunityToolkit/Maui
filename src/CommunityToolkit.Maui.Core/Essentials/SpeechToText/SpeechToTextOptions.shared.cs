using System.Globalization;
using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Media;

/// <summary>
/// Options for configuring speech recognition.
/// </summary>
public class SpeechToTextOptions
{
	/// <summary>
	/// The culture to use for speech recognition.
	/// </summary>
	public required CultureInfo Culture { get; init; }

	/// <summary>
	/// Include partial recognition results.
	/// </summary>
	public bool ShouldReportPartialResults { get; init; } = SpeechToTextOptionsDefaults.ShouldReportPartialResults;

	/// <summary>
	/// The duration of continuous silence after which speech recognition will automatically stop.
	/// Use <see cref="TimeSpan.MaxValue"/> (the default) to indicate that auto-stop based on silence is disabled.
	/// <see cref="ISpeechToText.RecognizeAsync"/> does not use it.
	/// </summary>
	public TimeSpan AutoStopSilenceTimeout
	{
		get;
		init
		{
			ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value.TotalMilliseconds);
			field = value;
		}
	} = SpeechToTextOptionsDefaults.AutoStopSilenceTimeout;
}