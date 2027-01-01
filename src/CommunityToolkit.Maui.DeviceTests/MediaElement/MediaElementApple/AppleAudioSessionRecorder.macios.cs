using System.Runtime.InteropServices;
using AVFoundation;
using Foundation;
using ObjCRuntime;

namespace CommunityToolkit.Maui.DeviceTests;

// Stands in for AVAudioSession's setActive:error: and setActive:withOptions:error: at the Objective-C level, so that MediaManager's own
// calls to SetActive are recorded exactly as it makes them, and an activation can be made to fail. The session itself isn't activated or
// deactivated while it's installed. setCategory:error: and setCategory:withOptions:error: are recorded too, and still change the session, so that a
// test can also read its category. A replacement applies to the whole process, so it lives for one test only (the device tests that use it
// don't run in parallel).
sealed class AppleAudioSessionRecorder : IDisposable
{
	static readonly SetActiveImplementation setActive = SetActive;
	static readonly SetActiveWithOptionsImplementation setActiveWithOptions = SetActiveWithOptions;

	static readonly SetCategoryImplementation setCategory = SetCategory;
	static readonly SetCategoryWithOptionsImplementation setCategoryWithOptions = SetCategoryWithOptions;

	static AppleAudioSessionRecorder? current;

	readonly List<ObjectiveCMethodReplacement> replacements = [];
	readonly List<(bool Active, AVAudioSessionSetActiveOptions Options)> calls = [];
	readonly List<(string Category, AVAudioSessionCategoryOptions? Options)> categoryCalls = [];
	readonly List<string> selectors = [];
	readonly List<Exception> failures = [];
	SetCategoryImplementation? originalSetCategory;
	SetCategoryWithOptionsImplementation? originalSetCategoryWithOptions;
	bool isInSetCategory;

	AppleAudioSessionRecorder()
	{
	}

	// Every delegate marshalled to native code is marked [UnmanagedFunctionPointer], so that Release (AOT) builds have its wrapper.
	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	delegate byte SetActiveImplementation(IntPtr self, IntPtr selector, byte active, IntPtr outError);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	delegate byte SetActiveWithOptionsImplementation(IntPtr self, IntPtr selector, byte active, nuint options, IntPtr outError);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	delegate byte SetCategoryImplementation(IntPtr self, IntPtr selector, IntPtr category, IntPtr outError);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	delegate byte SetCategoryWithOptionsImplementation(IntPtr self, IntPtr selector, IntPtr category, nuint options, IntPtr outError);

	public IReadOnlyList<(bool Active, AVAudioSessionSetActiveOptions Options)> Calls => calls;

	// Options is null for a call without options, which keeps the previous ones on Mac Catalyst.
	public IReadOnlyList<(string Category, AVAudioSessionCategoryOptions? Options)> CategoryCalls => categoryCalls;

	// Every recorded call in order, as its Objective-C selector.
	public IReadOnlyList<string> Selectors => selectors;

	public IEnumerable<(bool Active, AVAudioSessionSetActiveOptions Options)> Deactivations => calls.Where(static call => !call.Active);

	// The next activation fails with this error, as when the system refuses it (during a phone call, for example); later ones succeed.
	public NSError? NextActivationError { get; set; }

	// The next category is refused with this error and not set; later ones are set.
	public NSError? NextCategoryError { get; set; }

	// Runs inside each category call, so that a test can read what else is true at that moment
	public Action? ObserveCategoryCall { get; set; }

	public static AppleAudioSessionRecorder Install()
	{
		if (current is not null)
		{
			throw new InvalidOperationException("An AppleAudioSessionRecorder is already installed.");
		}

		var recorder = new AppleAudioSessionRecorder();
		current = recorder;
		try
		{
			recorder.replacements.Add(ObjectiveCMethodReplacement.ReplaceInstanceMethod("AVAudioSession", "setActive:error:", setActive));
			recorder.replacements.Add(ObjectiveCMethodReplacement.ReplaceInstanceMethod("AVAudioSession", "setActive:withOptions:error:", setActiveWithOptions));

			var categoryReplacement = ObjectiveCMethodReplacement.ReplaceInstanceMethod("AVAudioSession", "setCategory:error:", setCategory);
			recorder.replacements.Add(categoryReplacement);
			recorder.originalSetCategory = Marshal.GetDelegateForFunctionPointer<SetCategoryImplementation>(categoryReplacement.OriginalImplementation);

			var categoryWithOptionsReplacement = ObjectiveCMethodReplacement.ReplaceInstanceMethod("AVAudioSession", "setCategory:withOptions:error:", setCategoryWithOptions);
			recorder.replacements.Add(categoryWithOptionsReplacement);
			recorder.originalSetCategoryWithOptions = Marshal.GetDelegateForFunctionPointer<SetCategoryWithOptionsImplementation>(categoryWithOptionsReplacement.OriginalImplementation);
		}
		catch
		{
			recorder.Restore();
			throw;
		}

		return recorder;
	}

	// Exceptions inside a replacement can't cross back into Objective-C, so they are kept, and thrown here.
	public void Dispose()
	{
		Restore();
		if (failures.Count > 0)
		{
			throw new AggregateException("A replaced AVAudioSession method failed.", failures);
		}
	}

	[MonoPInvokeCallback(typeof(SetActiveImplementation))]
	static byte SetActive(IntPtr self, IntPtr selector, byte active, IntPtr outError) =>
		Record("setActive:error:", active is not 0, default, outError);

	[MonoPInvokeCallback(typeof(SetActiveWithOptionsImplementation))]
	static byte SetActiveWithOptions(IntPtr self, IntPtr selector, byte active, nuint options, IntPtr outError) =>
		Record("setActive:withOptions:error:", active is not 0, (AVAudioSessionSetActiveOptions)(ulong)options, outError);

	[MonoPInvokeCallback(typeof(SetCategoryImplementation))]
	static byte SetCategory(IntPtr self, IntPtr selector, IntPtr category, IntPtr outError) =>
		RecordCategory("setCategory:error:", category, null, outError,
			recorder => recorder.originalSetCategory?.Invoke(self, selector, category, outError) ?? 0);

	[MonoPInvokeCallback(typeof(SetCategoryWithOptionsImplementation))]
	static byte SetCategoryWithOptions(IntPtr self, IntPtr selector, IntPtr category, nuint options, IntPtr outError) =>
		RecordCategory("setCategory:withOptions:error:", category, (AVAudioSessionCategoryOptions)(ulong)options, outError,
			recorder => recorder.originalSetCategoryWithOptions?.Invoke(self, selector, category, options, outError) ?? 0);

	static byte RecordCategory(string selector, IntPtr category, AVAudioSessionCategoryOptions? options, IntPtr outError, Func<AppleAudioSessionRecorder, byte> setOriginal)
	{
		var recorder = current;
		if (recorder is null)
		{
			return 0;
		}

		// One of the two native methods may call the other: only the call that MediaManager made counts.
		if (recorder.isInSetCategory)
		{
			return setOriginal(recorder);
		}

		recorder.isInSetCategory = true;
		try
		{
			recorder.selectors.Add(selector);
			recorder.categoryCalls.Add((Runtime.GetNSObject<NSString>(category)?.ToString() ?? "(null)", options));
			recorder.ObserveCategoryCall?.Invoke();
			if (recorder.NextCategoryError is not NSError error)
			{
				return setOriginal(recorder);
			}

			recorder.NextCategoryError = null;
			if (outError != IntPtr.Zero)
			{
				Marshal.WriteIntPtr(outError, error.Handle);
			}

			return 0;
		}
		catch (Exception exception)
		{
			recorder.failures.Add(exception);
			return 0;
		}
		finally
		{
			recorder.isInSetCategory = false;
		}
	}

	static byte Record(string selector, bool active, AVAudioSessionSetActiveOptions options, IntPtr outError)
	{
		var recorder = current;
		if (recorder is null)
		{
			return 1;
		}

		try
		{
			recorder.selectors.Add(selector);
			recorder.calls.Add((active, options));
			if (!active || recorder.NextActivationError is not NSError error)
			{
				return 1;
			}

			recorder.NextActivationError = null;
			if (outError != IntPtr.Zero)
			{
				Marshal.WriteIntPtr(outError, error.Handle);
			}

			return 0;
		}
		catch (Exception exception)
		{
			recorder.failures.Add(exception);
			return 0;
		}
	}

	void Restore()
	{
		for (var index = replacements.Count - 1; index >= 0; index--)
		{
			replacements[index].Dispose();
		}

		replacements.Clear();
		if (ReferenceEquals(current, this))
		{
			current = null;
		}
	}
}