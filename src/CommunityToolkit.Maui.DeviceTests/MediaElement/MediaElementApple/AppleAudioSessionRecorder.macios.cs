using System.Runtime.InteropServices;
using AVFoundation;
using Foundation;
using ObjCRuntime;

namespace CommunityToolkit.Maui.DeviceTests;

// Stands in for AVAudioSession's setActive:error: and setActive:withOptions:error: at the Objective-C level, so that MediaManager's own
// calls to SetActive are recorded exactly as it makes them, and an activation can be made to fail. The session itself isn't activated or
// deactivated while it's installed. A replacement applies to the whole process, so it lives for one test only (the device tests that use it
// don't run in parallel).
sealed class AppleAudioSessionRecorder : IDisposable
{
	static AppleAudioSessionRecorder? current;

	static readonly SetActiveImplementation setActive = SetActive;
	static readonly SetActiveWithOptionsImplementation setActiveWithOptions = SetActiveWithOptions;

	readonly List<ObjectiveCMethodReplacement> replacements = [];
	readonly List<(bool Active, AVAudioSessionSetActiveOptions Options)> calls = [];
	readonly List<Exception> failures = [];

	AppleAudioSessionRecorder()
	{
	}

	// Every delegate marshalled to native code is marked [UnmanagedFunctionPointer], so that Release (AOT) builds have its wrapper.
	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	delegate byte SetActiveImplementation(IntPtr self, IntPtr selector, byte active, IntPtr outError);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	delegate byte SetActiveWithOptionsImplementation(IntPtr self, IntPtr selector, byte active, nuint options, IntPtr outError);

	public IReadOnlyList<(bool Active, AVAudioSessionSetActiveOptions Options)> Calls => calls;

	public IEnumerable<(bool Active, AVAudioSessionSetActiveOptions Options)> Deactivations => calls.Where(static call => !call.Active);

	// The next activation fails with this error, as when the system refuses it (during a phone call, for example); later ones succeed.
	public NSError? NextActivationError { get; set; }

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

	[MonoPInvokeCallback(typeof(SetActiveImplementation))]
	static byte SetActive(IntPtr self, IntPtr selector, byte active, IntPtr outError) =>
		Record(active is not 0, default, outError);

	[MonoPInvokeCallback(typeof(SetActiveWithOptionsImplementation))]
	static byte SetActiveWithOptions(IntPtr self, IntPtr selector, byte active, nuint options, IntPtr outError) =>
		Record(active is not 0, (AVAudioSessionSetActiveOptions)(ulong)options, outError);

	static byte Record(bool active, AVAudioSessionSetActiveOptions options, IntPtr outError)
	{
		var recorder = current;
		if (recorder is null)
		{
			return 1;
		}

		try
		{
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
}