using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.InteropServices;
using Foundation;
using Microsoft.Maui.ApplicationModel;
using ObjCRuntime;
using UIKit;
using Xunit.Sdk;

namespace CommunityToolkit.Maui.DeviceTests;

// The picker is the system's real UIDocumentPickerViewController, but nobody taps it in the headless runner, so the tests answer it through
// its delegate, the call that UIKit makes when the user picks or cancels.
public static class FilesApplePicker
{
	// How long the library keeps a picker that is off screen (DocumentPickerRelease)
	public static readonly TimeSpan TimeAPickerIsKept = TimeSpan.FromSeconds(30);

	// The library checks every 500 ms, and an overloaded CI machine delays the checks
	static readonly TimeSpan releaseTimeout = TimeAPickerIsKept + TimeSpan.FromSeconds(30);

	public static Task<bool> IsPickerPresentedAsync() => MainThread.InvokeOnMainThreadAsync(() => Platform.GetCurrentUIViewController() is UIDocumentPickerViewController);

	// Reads the presented view controller as a bare handle: a managed wrapper would keep the native picker alive until GC and hide the
	// release that the library does on its own.
	public static Task<bool> IsAnyViewControllerPresentedWithoutWrapperAsync() => MainThread.InvokeOnMainThreadAsync(() => GetPresentedViewControllerHandle() != IntPtr.Zero);

	// Call it on the main thread, in the same turn that starts the save or pick, so it tells a leftover picker from the call's own.
	public static IntPtr GetPresentedViewControllerHandle()
	{
		var root = WindowStateManager.Default.GetCurrentUIWindow()?.RootViewController;
		return root is null ? IntPtr.Zero : ObjcMessageSend(root.Handle, Selector.GetHandle("presentedViewController"));
	}

	[DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
	static extern IntPtr ObjcMessageSend(IntPtr receiver, IntPtr selector);

	[DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
	static extern byte ObjcMessageSendReturningBool(IntPtr receiver, IntPtr selector);

	[DllImport("/usr/lib/libobjc.dylib", EntryPoint = "object_getClassName")]
	static extern IntPtr ObjcGetClassName(IntPtr instance);

	public static Task WaitUntilAnyViewControllerIsPresentedAsync() =>
		AssertionExtensions.AssertEventuallyAsync(IsAnyViewControllerPresentedWithoutWrapperAsync, timeout: 15000, message: "No view controller was presented.");

	// A failed run's logs cannot tell what stayed presented: the canceled call's picker, after a dismissal that UIKit reported done or a
	// presentation that it never finished, or another view controller. The message says which.
	public static async Task AssertNothingStaysPresentedAsync(string message, IntPtr viewControllerPresentedBeforeTheStart, TimeSpan timeToReturnAfterTheCancel)
	{
		try
		{
			await AssertionExtensions.AssertEventuallyAsync(async () => !await IsAnyViewControllerPresentedWithoutWrapperAsync(), timeout: 5000, message: message);
		}
		catch (XunitException)
		{
			var presentedViewControllerDescription = await MainThread.InvokeOnMainThreadAsync(() => DescribePresentedViewController(viewControllerPresentedBeforeTheStart));
			throw new XunitException(FormattableString.Invariant($"{message} The canceled call returned {timeToReturnAfterTheCancel.TotalMilliseconds:F0} ms after the cancel. {presentedViewControllerDescription}"));
		}
	}

	public static async Task<UIDocumentPickerViewController> WaitForPickerAsync()
	{
		await AssertionExtensions.AssertEventuallyAsync(IsPickerPresentedAsync, timeout: 15000, message: "The document picker was not presented.");
		return await MainThread.InvokeOnMainThreadAsync(() => (UIDocumentPickerViewController)Platform.GetCurrentUIViewController()!);
	}

	// UIKit presents a document picker some time after it was asked to, so the picker counts as shown only once its presentation is done.
	public static Task WaitUntilShownAsync(UIDocumentPickerViewController picker) =>
		AssertionExtensions.AssertEventuallyAsync(() => MainThread.InvokeOnMainThreadAsync(() => picker.PresentingViewController is not null && !picker.IsBeingPresented), timeout: 15000, message: "The document picker was not shown.");

	public static async Task<UIDocumentPickerViewController> WaitForPickerOnTopOfAsync(UIDocumentPickerViewController picker)
	{
		UIDocumentPickerViewController? onTop = null;
		await AssertionExtensions.AssertEventuallyAsync(() => MainThread.InvokeOnMainThreadAsync(() =>
		{
			onTop = picker.PresentedViewController as UIDocumentPickerViewController;
			return onTop is { PresentingViewController: not null, IsBeingPresented: false };
		}), timeout: 15000, message: "No second document picker was shown on top of the first one.");

		return onTop!;
	}

	public static bool IsKept(WeakReference picker) => picker.Target is NSObject keptPicker && keptPicker.Handle != NativeHandle.Zero;

	// The library keeps the picker until it has been off screen for a while (DocumentPickerRelease). Waiting for that release before
	// WaitForGCAsync keeps the parked collection passes, which slow down every delayed check, out of the GC budget.
	public static Task WaitUntilReleasedAsync(WeakReference picker) =>
		AssertionExtensions.AssertEventuallyAsync(() => Task.FromResult(!IsKept(picker)), timeout: (int)releaseTimeout.TotalMilliseconds, message: "The picker was never released.");

	// Lets the last pickers of a test be released inside that test, where a crash is blamed on it
	public static Task WaitUntilEveryClosedPickerIsReleasedAsync()
	{
		GC.Collect();
		GC.WaitForPendingFinalizers();
		return Task.Delay(TimeAPickerIsKept + TimeSpan.FromSeconds(1));
	}

	public static Task<object> GetDelegateAsync(UIDocumentPickerViewController picker) =>
		MainThread.InvokeOnMainThreadAsync(() => (object)picker.Delegate);

	// Like UIKit, a pick and a cancel dismiss the picker before they call the delegate.
	public static async Task SimulateUserPicksAsync(UIDocumentPickerViewController picker, params NSUrl[] urls)
	{
		await DismissAsync(picker);
		await MainThread.InvokeOnMainThreadAsync(() => picker.Delegate.DidPickDocument(picker, urls));
	}

	public static async Task SimulateUserCancelsAsync(UIDocumentPickerViewController picker)
	{
		await DismissAsync(picker);
		await MainThread.InvokeOnMainThreadAsync(() => picker.Delegate.WasCancelled(picker));
	}

	// Microsoft.iOS stores the handlers in two fields of the delegate class behind the events, so they are read from those fields.
	public static (int Picked, int Cancelled) CountSubscribers(object pickerDelegate) =>
		(CountHandlers(pickerDelegate, "didPickDocument1"), CountHandlers(pickerDelegate, "wasCancelled"));

	public static async Task DismissAnyPickerAsync()
	{
		for (var attempts = 0; attempts < 5; attempts++)
		{
			UIViewController? top;
			try
			{
				top = Platform.GetCurrentUIViewController();
			}
			catch (NullReferenceException)
			{
				// MAUI throws when no window has a root view controller; there is nothing to dismiss then.
				return;
			}

			if (top is not UIDocumentPickerViewController picker)
			{
				return;
			}

			await picker.DismissViewControllerAsync(false);
		}
	}

	static Task DismissAsync(UIDocumentPickerViewController picker) =>
		MainThread.InvokeOnMainThreadAsync(() => picker.DismissViewControllerAsync(false));

	static string DescribePresentedViewController(IntPtr viewControllerPresentedBeforeTheStart)
	{
		var root = WindowStateManager.Default.GetCurrentUIWindow()?.RootViewController;
		var presentedViewController = root is null ? IntPtr.Zero : ObjcMessageSend(root.Handle, Selector.GetHandle("presentedViewController"));
		if (root is null || presentedViewController == IntPtr.Zero)
		{
			return "Nothing is presented any more.";
		}

		var view = ObjcMessageSend(presentedViewController, Selector.GetHandle("viewIfLoaded"));
		var isViewInAWindow = view != IntPtr.Zero && ObjcMessageSend(view, Selector.GetHandle("window")) != IntPtr.Zero;
		var identity = presentedViewController == viewControllerPresentedBeforeTheStart ? "already presented when the save or pick started" : "not presented when the save or pick started";

		return FormattableString.Invariant($"Presented on the key window's {GetClassName(root.Handle)}: {GetClassName(presentedViewController)} ({identity}), isBeingPresented: {SendReturningBool(presentedViewController, "isBeingPresented")}, isBeingDismissed: {SendReturningBool(presentedViewController, "isBeingDismissed")}, presentingViewController: {GetClassName(ObjcMessageSend(presentedViewController, Selector.GetHandle("presentingViewController")))}, presentedViewController: {GetClassName(ObjcMessageSend(presentedViewController, Selector.GetHandle("presentedViewController")))}, view in a window: {isViewInAWindow}.");
	}

	static bool SendReturningBool(IntPtr receiver, string selector) => ObjcMessageSendReturningBool(receiver, Selector.GetHandle(selector)) is not 0;

	static string GetClassName(IntPtr instance) => instance == IntPtr.Zero ? "none" : Marshal.PtrToStringUTF8(ObjcGetClassName(instance)) ?? "unknown";

#if MACCATALYST
	const string appleAssembly = "Microsoft.MacCatalyst";
#else
	const string appleAssembly = "Microsoft.iOS";
#endif

	// The delegate class is private to the Apple assembly, so NativeAOT only keeps its fields when told to.
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicFields | DynamicallyAccessedMemberTypes.NonPublicFields, "UIKit.UIDocumentPickerViewController._UIDocumentPickerDelegate", appleAssembly)]
	static int CountHandlers(object pickerDelegate, string field)
	{
		var type = pickerDelegate.GetType();
		var info = type.GetField(field, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
			?? throw new InvalidOperationException($"{type.FullName} has no field {field}. Fields: {string.Join(", ", type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Select(declared => declared.Name))}.");

		return (info.GetValue(pickerDelegate) as Delegate)?.GetInvocationList().Length ?? 0;
	}
}