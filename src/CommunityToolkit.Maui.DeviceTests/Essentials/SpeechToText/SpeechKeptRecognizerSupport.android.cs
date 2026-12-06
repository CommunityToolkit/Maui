using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using CommunityToolkit.Maui.Media;

namespace CommunityToolkit.Maui.DeviceTests;

// The recognizers that RecognizeAsync keeps cannot be asked whether they were destroyed, and Destroy() runs only when one is released,
// so the tests count the entries of the implementation's replacedSessions list that have no listener (the kept stream recognizers).
static class SpeechKeptRecognizerSupport
{
	const string fileRecognitionTypeName = "CommunityToolkit.Maui.Media.AndroidFileSpeechRecognition, CommunityToolkit.Maui.Core";
	const string fileRecognitionListenerTypeName = "CommunityToolkit.Maui.Media.AndroidFileSpeechRecognition+FileRecognitionListener, CommunityToolkit.Maui.Core";
	const BindingFlags allFields = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

	public static readonly TimeSpan IdleReleaseMargin = TimeSpan.FromSeconds(5);

	// Every count and flag of the kept-recognizer rows goes through this method, so that an eval-only commit can log them instead of asserting them
	public static void AssertObservedValue<T>(string checkName, T actual, T expected, TimeSpan? timeSinceLastRecognizeAsync = null)
	{
		if (timeSinceLastRecognizeAsync is TimeSpan elapsed)
		{
			Assert.True(elapsed < ReadIdleReleaseDelay(), $"{checkName}: {elapsed.TotalSeconds:F1} s passed since RecognizeAsync returned, so the idle release may have run before the count was read.");
		}

		Assert.Equal(expected, actual);
	}

	public static TimeSpan ReadIdleReleaseDelay() => (TimeSpan)GetFileRecognitionType().GetField("idleReleaseDelay", allFields)!.GetValue(null)!;

	public static int CountKeptStreamRecognizers(ISpeechToText speech) => GetKeptStreamRecognizers(speech).Length;

	public static int CountReplacedSessions(ISpeechToText speech) => GetReplacedSessions(speech).Count;

	public static int CountListeningSessions(ISpeechToText speech) => GetReplacedSessions(speech).Count(session => session.Listener is not null);

	public static object[] GetKeptStreamRecognizers(ISpeechToText speech) => [.. GetReplacedSessions(speech).Where(session => session.Listener is null).Select(session => session.Recognizer)];

	public static int GetIdleReleaseGeneration(ISpeechToText speech) => SpeechInternals.GetValueField<int>(speech, "idleReleaseGeneration");

	public static void ReleaseWhenIdle(ISpeechToText speech, int generation) => SpeechInternals.Invoke(speech, "ReleaseReplacedSessionsWhenIdle", generation);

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

	// FileRecognitionListener is private to a static class in Core, which has no InternalsVisibleTo for the tests (NativeAotReflectionRoots keeps its members)
	[UnconditionalSuppressMessage("Trimming", "IL2057", Justification = "NativeAotReflectionRoots keeps the listener type with the members the tests use.")]
	[UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "NativeAotReflectionRoots keeps the listener type with the members the tests use.")]
	public static object CreateFileRecognitionListener(Action releaseOlderSessions)
	{
		var listenerType = Type.GetType(fileRecognitionListenerTypeName) ?? throw new MissingMemberException(fileRecognitionListenerTypeName);
		var constructor = listenerType.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Single();
		return constructor.Invoke([new TaskCompletionSource<SpeechToTextResult>(), "en-US", null, releaseOlderSessions]);
	}

	[UnconditionalSuppressMessage("Trimming", "IL2057", Justification = "NativeAotReflectionRoots keeps the listener type with the members the tests use.")]
	[UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "NativeAotReflectionRoots keeps the listener type with the members the tests use.")]
	public static void EndFileRecognitionListener(object listener) =>
		listener.GetType().GetMethod("End", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.Invoke(listener, null);

	[UnconditionalSuppressMessage("Trimming", "IL2057", Justification = "NativeAotReflectionRoots keeps the file recognition type with its fields.")]
	[UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "NativeAotReflectionRoots keeps the file recognition type with its fields.")]
	static Type GetFileRecognitionType() => Type.GetType(fileRecognitionTypeName) ?? throw new MissingMemberException(fileRecognitionTypeName);

	static PropertyInfo GetListenerProperty(ISpeechToText speech, string name) =>
		SpeechInternals.GetNestedType(speech, "SpeechRecognitionListener").GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ?? throw new MissingMemberException(name);

	static List<(object Recognizer, object? Listener)> GetReplacedSessions(ISpeechToText speech)
	{
		List<(object, object?)> sessions = [];
		foreach (var session in SpeechInternals.GetField<System.Collections.IEnumerable>(speech, "replacedSessions") ?? throw new MissingFieldException("replacedSessions"))
		{
			var entry = (ITuple)session;
			sessions.Add((entry[0]!, entry[1]));
		}

		return sessions;
	}
}
