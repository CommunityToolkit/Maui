using System.Runtime.InteropServices;
using Foundation;
using Microsoft.Maui.ApplicationModel;
using ObjCRuntime;

namespace CommunityToolkit.Maui.DeviceTests;

// On Mac Catalyst the document picker of a save is an AppKit save panel, a sheet of the window. macOS draws it in another process, so a test
// cannot click it. The test ends the sheet itself instead, with the button and the destination that a person would choose, and UIKit then
// writes the file and answers the picker as it does for a person.
public sealed class FilesSavePanel : IDisposable
{
	const string objectiveCLibrary = "/usr/lib/libobjc.dylib";
	const nint cancelResponse = 0;
	const nint okResponse = 1;

	static readonly GetUrlImplementation getChosenUrl = GetChosenUrl;
	static readonly CopyItemImplementation copyItemSlowly = CopyItemSlowly;
	static NSUrl? chosenUrl;
	static IntPtr originalCopyItem;
	static TimeSpan copyDuration;
	static Exception? slowWriteFailure;

	readonly Stack<Action> restoreActions = new();

	public static Exception? SlowWriteFailure => slowWriteFailure;

	public static Task WaitUntilShownAsync() =>
		AssertionExtensions.AssertEventuallyAsync(() => MainThread.InvokeOnMainThreadAsync(() => FindWindowWithSavePanel() is not null), timeout: 15000, message: "The save panel was not shown.");

	public Task SaveToAsync(string path) => MainThread.InvokeOnMainThreadAsync(() =>
	{
		chosenUrl = NSUrl.CreateFileUrl(path, false);
		ReplaceMethod("NSSavePanel", "URL", getChosenUrl);
		EndSheet(okResponse);
	});

	public Task CancelAsync() => MainThread.InvokeOnMainThreadAsync(() => EndSheet(cancelResponse));

	// Like a large file on a slow volume: the file is there from the start, and grows until the copy is complete
	public void SlowDownTheWrite(TimeSpan duration)
	{
		copyDuration = duration;
		slowWriteFailure = null;
		originalCopyItem = ReplaceMethod("NSFileManager", "copyItemAtURL:toURL:error:", copyItemSlowly);
	}

	public void Dispose()
	{
		while (restoreActions.TryPop(out var restore))
		{
			restore();
		}
	}

	static NSObject? FindWindowWithSavePanel()
	{
		var application = Runtime.GetNSObject(SendMessage(Class.GetHandle("NSApplication"), Selector.GetHandle("sharedApplication")));
		return (application?.ValueForKey(new NSString("windows")) as NSArray)?.ToArray().FirstOrDefault(window => window is not null && GetSavePanel(window) is not null);
	}

	static NSObject? GetSavePanel(NSObject window) =>
		window.ValueForKey(new NSString("attachedSheet")) is NSObject sheet && sheet.IsKindOfClass(new Class("NSSavePanel")) ? sheet : null;

	static void EndSheet(nint response)
	{
		var window = FindWindowWithSavePanel() ?? throw new InvalidOperationException("No window shows a save panel.");
		var savePanel = GetSavePanel(window) ?? throw new InvalidOperationException("The save panel closed.");
		SendEndSheet(window.Handle, Selector.GetHandle("endSheet:returnCode:"), savePanel.Handle, response);
	}

	IntPtr ReplaceMethod(string className, string selector, Delegate implementation)
	{
		var method = GetInstanceMethod(Class.GetHandle(className), Selector.GetHandle(selector));
		var original = SetImplementation(method, Marshal.GetFunctionPointerForDelegate(implementation));
		restoreActions.Push(() => SetImplementation(method, original));
		return original;
	}

	[MonoPInvokeCallback(typeof(GetUrlImplementation))]
	static IntPtr GetChosenUrl(IntPtr self, IntPtr selector) => chosenUrl?.Handle ?? IntPtr.Zero;

	[MonoPInvokeCallback(typeof(CopyItemImplementation))]
	static byte CopyItemSlowly(IntPtr self, IntPtr selector, IntPtr source, IntPtr destination, IntPtr error)
	{
		const int steps = 10;
		var path = Runtime.GetNSObject<NSUrl>(destination)?.Path ?? string.Empty;
		try
		{
			for (var step = 0; step < steps; step++)
			{
				File.AppendAllText(path, "partial");
				Thread.Sleep(copyDuration / steps);
			}

			File.Delete(path);
		}
		catch (Exception e)
		{
			// An exception that leaves this method would end the app: native code called it
			slowWriteFailure = e;
		}

		return Marshal.GetDelegateForFunctionPointer<CopyItemImplementation>(originalCopyItem)(self, selector, source, destination, error);
	}

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	delegate IntPtr GetUrlImplementation(IntPtr self, IntPtr selector);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	delegate byte CopyItemImplementation(IntPtr self, IntPtr selector, IntPtr source, IntPtr destination, IntPtr error);

	[DllImport(objectiveCLibrary, EntryPoint = "class_getInstanceMethod")]
	static extern IntPtr GetInstanceMethod(IntPtr type, IntPtr selector);

	[DllImport(objectiveCLibrary, EntryPoint = "method_setImplementation")]
	static extern IntPtr SetImplementation(IntPtr method, IntPtr implementation);

	[DllImport(objectiveCLibrary, EntryPoint = "objc_msgSend")]
	static extern IntPtr SendMessage(IntPtr receiver, IntPtr selector);

	[DllImport(objectiveCLibrary, EntryPoint = "objc_msgSend")]
	static extern void SendEndSheet(IntPtr receiver, IntPtr selector, IntPtr sheet, nint response);
}
