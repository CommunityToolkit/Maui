using AVFoundation;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Storage;
using Speech;

namespace CommunityToolkit.Maui.Media;

/// <summary>
/// Recognizes speech from an audio stream with <see cref="SFSpeechUrlRecognitionRequest"/>, which decodes the audio file itself.
/// </summary>
static class AppleFileSpeechRecognition
{
	// Apple's servers stop after one minute of audio and still report the shortened transcript as final
	static readonly TimeSpan serverAudioDurationLimit = TimeSpan.FromMinutes(1);

	public static async Task<SpeechToTextResult> RecognizeAsync(Stream stream, SpeechToTextOptions options, bool shouldRecognizeOnDevice, Action<string> reportPartialResult, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		if (!IsLocaleSupported(options.Culture.Name))
		{
			return SpeechToTextResult.Failed(new NotSupportedException($"Culture '{options.Culture.Name}' is not supported"));
		}

		using var locale = NSLocale.FromLocaleIdentifier(options.Culture.Name);
		using var recognizer = new SFSpeechRecognizer(locale);

		if (shouldRecognizeOnDevice && !recognizer.SupportsOnDeviceRecognition)
		{
			throw new FeatureNotSupportedException($"On-device speech recognition is not available for culture '{options.Culture.Name}' on this device");
		}

		// Server recognition can be unavailable for a while, for example without a network connection
		if (!recognizer.Available)
		{
			return SpeechToTextResult.Failed(new InvalidOperationException("Speech recognition is not available right now"));
		}

		var audioFilePath = await AudioTemporaryFile.CreateFromStreamAsync(stream, FileSystem.CacheDirectory, cancellationToken).ConfigureAwait(false);

		try
		{
			var audioDuration = GetAudioDuration(audioFilePath);
			if (!shouldRecognizeOnDevice && audioDuration > serverAudioDurationLimit)
			{
				throw new FeatureNotSupportedException("Apple's speech recognition servers recognize at most one minute of audio. Split the audio into parts shorter than a minute, or use OfflineSpeechToText.");
			}

			// Checked after the audio checks, so that they fail the same way with and without the authorization, as on Android
			if (SFSpeechRecognizer.AuthorizationStatus is not SFSpeechRecognizerAuthorizationStatus.Authorized)
			{
				return SpeechToTextResult.Failed(new PermissionException($"Speech recognition is not authorized. Call {nameof(ISpeechToText.RequestPermissions)} first."));
			}

			return await RecognizeFileAsync(recognizer, audioFilePath, options, shouldRecognizeOnDevice, reportPartialResult, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			AudioTemporaryFile.Delete(audioFilePath);
		}
	}

	static async Task<SpeechToTextResult> RecognizeFileAsync(SFSpeechRecognizer recognizer, string audioFilePath, SpeechToTextOptions options, bool shouldRecognizeOnDevice, Action<string> reportPartialResult, CancellationToken cancellationToken)
	{
		using var audioFileUrl = NSUrl.FromFilename(audioFilePath);
		using var request = new SFSpeechUrlRecognitionRequest(audioFileUrl)
		{
			ShouldReportPartialResults = options.ShouldReportPartialResults,

			// Apple honors this only where on-device recognition is supported, which RecognizeAsync checked
			RequiresOnDeviceRecognition = shouldRecognizeOnDevice
		};

		var outcomeSource = new TaskCompletionSource<SpeechToTextResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		using var recognitionTask = recognizer.GetRecognitionTask(request, (result, error) =>
		{
			if (outcomeSource.Task.IsCompleted)
			{
				return;
			}

			if (error is not null)
			{
				outcomeSource.TrySetResult(SpeechToTextResult.Failed(new NSErrorException(error)));
			}
			else if (result.Final)
			{
				outcomeSource.TrySetResult(SpeechToTextResult.Success(result.BestTranscription.FormattedString));
			}
			else if (options.ShouldReportPartialResults)
			{
				reportPartialResult(result.BestTranscription.FormattedString);
			}
		});

		// A canceled task still calls the handler, with an error, which the canceled outcome ignores
		await using var cancellationRegistration = cancellationToken.Register(() =>
		{
			recognitionTask.Cancel();
			outcomeSource.TrySetCanceled(cancellationToken);
		});

		return await outcomeSource.Task.ConfigureAwait(false);
	}

	// SFSpeechRecognizer's initializer returns nil for a locale that it does not support
	static bool IsLocaleSupported(string cultureName)
	{
		foreach (var supportedLocale in SFSpeechRecognizer.SupportedLocales)
		{
			if (string.Equals(supportedLocale.LocaleIdentifier.Replace('_', '-'), cultureName, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}

		return false;
	}

	// The framework reports unreadable audio only as a recognition error, so the file is opened first to fail with NotSupportedException before a task exists
	static TimeSpan GetAudioDuration(string filePath)
	{
		using var fileUrl = NSUrl.FromFilename(filePath);

		try
		{
			using var audioFile = new AVAudioFile(fileUrl, out _);
			return TimeSpan.FromSeconds(audioFile.Length / audioFile.FileFormat.SampleRate);
		}
		catch (Exception exception) when (IsNilInitializerException(exception))
		{
			throw new NotSupportedException("The audio format of the stream is not supported", exception);
		}
	}

	// The binding throws exactly System.Exception when an Objective-C initializer returns nil (ObjCRuntime.Class.ThrowOnInitFailure)
	static bool IsNilInitializerException(Exception exception) => exception.GetType() == typeof(Exception);
}