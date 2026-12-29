using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using CommunityToolkit.Maui.Storage;
using Foundation;
using Microsoft.Maui.ApplicationModel;
using ObjCRuntime;
using UIKit;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.FileSaver)]
[Collection(TestCollections.DisableParallelization)]
public class SavePanelProbeTests : FilesTestBase
{
	const string objc = "/usr/lib/libobjc.dylib";
	static readonly StringBuilder log = new();
	static readonly Stopwatch clock = new();
	static IntPtr answer;
	static IntPtr panelUrl;
	static IntPtr originalUrl, originalBegin, originalCopy, originalMove, parent, panelHandle;
	static bool handled, answering;
	static readonly List<NSObject> observers = [];
	static readonly List<Delegate> kept = [];

	[Theory]
	[InlineData("unwritable", true)]
	[InlineData("writable", true)]
	[InlineData("cancel", true)]
	public async Task Probe(string scenario, bool asCopy)
	{
		log.Clear();
		clock.Restart();
		answer = IntPtr.Zero;
		Log($"{scenario} asCopy={asCopy} {NSProcessInfo.ProcessInfo.OperatingSystemVersionString}");
		var name = $"probe-{Guid.NewGuid():N}.txt";
		var temp = NSFileManager.DefaultManager.GetTemporaryDirectory().Path!;
		var folder = Path.Combine(temp, Guid.NewGuid().ToString());
		var destination = Path.Combine(temp, "dest-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(folder);
		Directory.CreateDirectory(destination);
		await System.IO.File.WriteAllTextAsync(Path.Combine(folder, name), "x");
		UIDocumentPickerViewController picker = null!;
		await InvokeOnMainThreadAsync(() =>
		{
			Install();
			SetUrl(scenario is "writable" ? Path.Combine(destination, name) : "/" + name);
			picker = new UIDocumentPickerViewController([NSUrl.CreateFileUrl(Path.Combine(folder, name), false)], asCopy);
			picker.DidPickDocumentAtUrls += (_, e) => Log("EVENT picked " + string.Join(",", e.Urls.Select(u => u.Path)) + " " + State(picker));
			picker.WasCancelled += (_, _) => Log("EVENT cancelled " + State(picker));
			WindowStateManager.Default.GetCurrentUIViewController()!.PresentViewController(picker, true, () => Log("presented " + State(picker)));
		});
		await Watch(picker, 3);
		await InvokeOnMainThreadAsync(() =>
		{
			Log($"answer block {answer}");
			if (answer != IntPtr.Zero)
			{
				Answer(scenario is "cancel" ? 0 : 1);
				Log("answered " + State(picker));
			}
		});
		await Watch(picker, 6);
		Log("destination: " + string.Join(",", Directory.GetFiles(destination)) + " source exists: " + System.IO.File.Exists(Path.Combine(folder, name)));
		Assert.Fail(log.ToString());
	}

	[Fact]
	public async Task ProbeFileSaver()
	{
		log.Clear();
		clock.Restart();
		answer = IntPtr.Zero;
		var name = $"probe-{Guid.NewGuid():N}.txt";
		await InvokeOnMainThreadAsync(() =>
		{
			Install();
			SetUrl("/" + name);
		});
		var save = await StartOnMainThreadAsync(() => FileSaver.Default.SaveAsync(name, new MemoryStream([1]), CanceledWhenTheTestEnds()));
		var picker = await FilesApplePicker.WaitForPickerAsync();
		await Watch(picker, 3);
		await InvokeOnMainThreadAsync(() =>
		{
			Log($"answer block {answer}");
			if (answer != IntPtr.Zero)
			{
				Answer(1);
			}
		});
		await Watch(picker, 6);
		Log("SaveAsync status " + save.Status);
		Assert.Fail(log.ToString());
	}

	static async Task Watch(UIDocumentPickerViewController picker, int seconds)
	{
		var end = clock.Elapsed + TimeSpan.FromSeconds(seconds);
		var last = "";
		while (clock.Elapsed < end)
		{
			var state = await InvokeOnMainThreadAsync(() => State(picker));
			if (state != last)
			{
				Log(state);
				last = state;
			}

			await Task.Delay(20);
		}
	}

	static void Log(string text)
	{
		lock (log)
		{
			log.AppendLine(FormattableString.Invariant($"{clock.ElapsedMilliseconds,6} {text}"));
		}
	}

	static string State(UIDocumentPickerViewController picker) =>
		$"presenting={picker.PresentingViewController?.GetType().Name} beingPresented={picker.IsBeingPresented} beingDismissed={picker.IsBeingDismissed} inWindow={picker.ViewIfLoaded?.Window is not null} children={string.Join(",", picker.ChildViewControllers.Select(c => c.Class.Name))}";

	static string Windows()
	{
		var app = Send(Class.GetHandle("NSApplication"), "sharedApplication");
		var windows = Runtime.GetNSObject<NSArray>(Send(app, "windows"))!;
		return string.Join(",", Enumerable.Range(0, (int)windows.Count).Select(i =>
		{
			var window = windows.ValueAt((nuint)i);
			return Marshal.PtrToStringUTF8(object_getClassName(window)) + (SendBool(window, Selector.GetHandle("isVisible")) is 0 ? "(hidden)" : "");
		}));
	}

	static void SetUrl(string path)
	{
		var url = NSUrl.CreateFileUrl(path, false);
		url.DangerousRetain();
		panelUrl = url.Handle;
	}

	static bool installed;
	static void Install()
	{
		if (installed)
		{
			return;
		}

		installed = true;
		var panel = Class.GetHandle("NSSavePanel");
		Log($"NSSavePanel {panel}");
		originalBegin = Replace(panel, "beginSheetModalForWindow:completionHandler:", new BeginSheet(OnBeginSheet));
		Replace(panel, "beginWithCompletionHandler:", new Begin(OnBegin));
		Replace(panel, "runModal", new Modal(OnModal));
		originalCopy = Replace(Class.GetHandle("NSFileManager"), "copyItemAtURL:toURL:error:", new CopyItem(OnCopy));
		originalMove = Replace(Class.GetHandle("NSFileManager"), "moveItemAtURL:toURL:error:", new CopyItem(OnMove));
		foreach (var name in new[] { "NSWindowWillBeginSheetNotification", "NSWindowDidEndSheetNotification", "NSWindowWillCloseNotification", "NSWindowDidBecomeKeyNotification" })
		{
			observers.Add(NSNotificationCenter.DefaultCenter.AddObserver(new NSString(name), notification => Log($"NOTIFICATION {name} object={notification.Object?.Handle} isParent={notification.Object?.Handle == parent} answering={answering} main={NSThread.IsMain}")));
		}

		originalUrl = Replace(panel, "URL", new GetUrl(OnUrl));
	}

	static IntPtr Replace(IntPtr type, string selector, Delegate implementation)
	{
		kept.Add(implementation);
		var method = class_getInstanceMethod(type, Selector.GetHandle(selector));
		return method == IntPtr.Zero ? IntPtr.Zero : method_setImplementation(method, Marshal.GetFunctionPointerForDelegate(implementation));
	}

	static void DispatchLaterIfUnhandled(nint response) =>
		CoreFoundation.DispatchQueue.MainQueue.DispatchAfter(new CoreFoundation.DispatchTime(CoreFoundation.DispatchTime.Now, TimeSpan.FromSeconds(1.5)), () =>
		{
			if (!handled && response is 1)
			{
				Log("FALLBACK: calling the handler");
				Marshal.GetDelegateForFunctionPointer<Block>(Marshal.ReadIntPtr(answer, 16))(answer, response);
			}
		});

	static void Answer(nint response)
	{
		answering = true;
		Log("endSheet " + response);
		SendEndSheet(parent, Selector.GetHandle("endSheet:returnCode:"), panelHandle, response);
		Log("endSheet returned; handler called: " + handled);
		DispatchLaterIfUnhandled(response);
	}

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Block(IntPtr block, nint response);
	[UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void BeginSheet(IntPtr self, IntPtr sel, IntPtr window, IntPtr block);
	[UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Begin(IntPtr self, IntPtr sel, IntPtr block);
	[UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate nint Modal(IntPtr self, IntPtr sel);
	[UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr GetUrl(IntPtr self, IntPtr sel);
	[UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte CopyItem(IntPtr self, IntPtr sel, IntPtr from, IntPtr to, IntPtr error);
	[DllImport(objc, EntryPoint = "objc_msgSend")] static extern void SendEndSheet(IntPtr receiver, IntPtr selector, IntPtr sheet, nint code);

	[MonoPInvokeCallback(typeof(BeginSheet))]
	static void OnBeginSheet(IntPtr self, IntPtr sel, IntPtr window, IntPtr block)
	{
		Capture("beginSheet", self, block);
		parent = window;
		panelHandle = self;
		handled = false;
		answering = false;
		Marshal.GetDelegateForFunctionPointer<BeginSheet>(originalBegin)(self, sel, window, block);
		Log("beginSheet returned");
	}

	[MonoPInvokeCallback(typeof(CopyItem))]
	static byte OnCopy(IntPtr self, IntPtr sel, IntPtr from, IntPtr to, IntPtr error) => File("copy", originalCopy, self, sel, from, to, error);

	[MonoPInvokeCallback(typeof(CopyItem))]
	static byte OnMove(IntPtr self, IntPtr sel, IntPtr from, IntPtr to, IntPtr error) => File("move", originalMove, self, sel, from, to, error);

	static byte File(string kind, IntPtr original, IntPtr self, IntPtr sel, IntPtr from, IntPtr to, IntPtr error)
	{
		if (answering)
		{
			handled = true;
			Log($"{kind} START mainThread={NSThread.IsMain} to={Runtime.GetNSObject<NSUrl>(to)?.Path}\n{Stack()}");
			Thread.Sleep(2000);
		}

		var result = Marshal.GetDelegateForFunctionPointer<CopyItem>(original)(self, sel, from, to, error);
		if (answering)
		{
			Log($"{kind} END {result}");
		}

		return result;
	}

	static string Stack() => string.Concat(NSThread.NativeCallStack.Where(line => !line.Contains("coreclr", StringComparison.Ordinal) && !line.Contains("DeviceTests", StringComparison.Ordinal)).Take(30).Select(line => line + "\n"));

	[MonoPInvokeCallback(typeof(Begin))]
	static void OnBegin(IntPtr self, IntPtr sel, IntPtr block) => Capture("begin", self, block);

	[MonoPInvokeCallback(typeof(Modal))]
	static nint OnModal(IntPtr self, IntPtr sel)
	{
		Log("runModal " + Marshal.PtrToStringUTF8(object_getClassName(self)));
		return 1;
	}

	[MonoPInvokeCallback(typeof(GetUrl))]
	static IntPtr OnUrl(IntPtr self, IntPtr sel)
	{
		if (!answering)
		{
			return Marshal.GetDelegateForFunctionPointer<GetUrl>(originalUrl)(self, sel);
		}

		handled = true;
		return panelUrl;
	}

	static void Capture(string how, IntPtr self, IntPtr block)
	{
		Log($"{how} {Marshal.PtrToStringUTF8(object_getClassName(self))}\n{Stack()}");
		answer = _Block_copy(block);
	}

	[DllImport("/usr/lib/libSystem.dylib")] static extern IntPtr _Block_copy(IntPtr block);
	[DllImport(objc)] static extern IntPtr class_getInstanceMethod(IntPtr type, IntPtr selector);
	[DllImport(objc)] static extern IntPtr method_setImplementation(IntPtr method, IntPtr implementation);
	[DllImport(objc)] static extern IntPtr object_getClassName(IntPtr instance);
	[DllImport(objc, EntryPoint = "objc_msgSend")] static extern IntPtr SendCore(IntPtr receiver, IntPtr selector);
	[DllImport(objc, EntryPoint = "objc_msgSend")] static extern byte SendBool(IntPtr receiver, IntPtr selector);
	static IntPtr Send(IntPtr receiver, string selector) => SendCore(receiver, Selector.GetHandle(selector));
}
