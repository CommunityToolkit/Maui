using System.Diagnostics;
using System.Reflection;
using Android.Speech;
using CommunityToolkit.Maui.Media;
using Microsoft.Maui.ApplicationModel;

namespace CommunityToolkit.Maui.DeviceTests;

// A recognizer cannot be asked whether it was destroyed, and Destroy() runs only when EndedSpeechRecognizers releases one, so the tests count
// the recognizers that it keeps for the recognition service of an implementation.
static class SpeechKeptRecognizerSupport
{
	const string fileRecognitionListenerName = "FileRecognitionListener";

	static readonly TimeSpan idleReleaseMargin = TimeSpan.FromSeconds(5);
	static readonly TimeSpan teardownAllowance = TimeSpan.FromSeconds(1);

	public static TimeSpan IdleReleaseTimeout => EndedSpeechRecognizers.IdleReleaseDelay + idleReleaseMargin;

	// Every observed count and flag goes through this method, so that they are easy to log instead of assert while investigating
	public static void AssertObservedValue<T>(string checkName, T actual, T expected, TimeSpan? timeSinceLastRecognizeAsync = null)
	{
		if (timeSinceLastRecognizeAsync is TimeSpan elapsed)
		{
			Assert.True(elapsed < EndedSpeechRecognizers.IdleReleaseDelay, $"{checkName}: {elapsed.TotalSeconds:F1} s passed since RecognizeAsync returned, so the idle release may have run before the count was read.");
		}

		Assert.Equal(expected, actual);
	}

	// The recognizers of earlier tests are kept too, whichever instance used them. The pause lets Android finish the teardown before the test starts a session.
	public static async Task ReleaseRecognizersOfEarlierTestsAsync()
	{
		var didReleaseRecognizers = await MainThread.InvokeOnMainThreadAsync(() =>
		{
			var hadRecognizers = EndedSpeechRecognizers.HasRecognizer(isOnDevice: false) || EndedSpeechRecognizers.HasRecognizer(isOnDevice: true);
			ReleaseRecognizers();
			return hadRecognizers;
		});

		if (didReleaseRecognizers)
		{
			await Task.Delay(teardownAllowance);
		}
	}

	public static void ReleaseRecognizers()
	{
		EndedSpeechRecognizers.ReleaseRecognizers(isOnDevice: false);
		EndedSpeechRecognizers.ReleaseRecognizers(isOnDevice: true);
	}

	public static async Task<int> WaitForCountAsync(Func<Task<int>> readCount, int expected, TimeSpan timeout)
	{
		var startTimestamp = Stopwatch.GetTimestamp();
		int count;
		do
		{
			count = await readCount();
			if (count == expected)
			{
				break;
			}

			await Task.Delay(25);
		}
		while (Stopwatch.GetElapsedTime(startTimestamp) < timeout);

		return count;
	}

	public static int CountKeptRecognizers(ISpeechToText speech) => GetKeptRecognizers(speech).Length;

	public static SpeechRecognizer[] GetKeptRecognizers(ISpeechToText speech) => EndedSpeechRecognizers.GetRecognizers(isOnDevice: speech is OfflineSpeechToTextImplementation);

	public static string? GetListenerPhase(ISpeechToText speech)
	{
		var listener = SpeechInternals.GetField<object>(speech, "listener");
		return listener is null ? null : GetListenerProperty(speech, "Phase").GetValue(listener)?.ToString();
	}

	public static bool? GetHadPreviousRecognizer(ISpeechToText speech)
	{
		var listener = SpeechInternals.GetField<object>(speech, "listener");
		return listener is null ? null : (bool?)GetListenerProperty(speech, "HadPreviousRecognizer").GetValue(listener);
	}

	// FileRecognitionListener is private, so the tests reach it by reflection (NativeAotReflectionRoots keeps its members)
	public static object CreateFileRecognitionListener(Action releaseOlderSessions)
	{
		var listenerType = typeof(AndroidFileSpeechRecognition).GetNestedType(fileRecognitionListenerName, BindingFlags.NonPublic) ?? throw new MissingMemberException(nameof(AndroidFileSpeechRecognition), fileRecognitionListenerName);
		var constructor = listenerType.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Single();
		return constructor.Invoke([new TaskCompletionSource<SpeechToTextResult>(), "en-US", null, releaseOlderSessions]);
	}

	public static void EndFileRecognitionListener(object listener)
	{
		var listenerType = typeof(AndroidFileSpeechRecognition).GetNestedType(fileRecognitionListenerName, BindingFlags.NonPublic) ?? throw new MissingMemberException(nameof(AndroidFileSpeechRecognition), fileRecognitionListenerName);
		listenerType.GetMethod("End", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.Invoke(listener, null);
	}

	static PropertyInfo GetListenerProperty(ISpeechToText speech, string name) =>
		SpeechInternals.GetNestedType(speech, "SpeechRecognitionListener").GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ?? throw new MissingMemberException(name);
}