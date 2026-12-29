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
	static IntPtr originalUrl;
	static readonly List<Delegate> kept = [];

	[Theory]
	[InlineData("unwritable", true)]
	[InlineData("unwritable", false)]
	[InlineData("writable", true)]
	[InlineData("writable", false)]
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
		await File.WriteAllTextAsync(Path.Combine(folder, name), "x");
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
		await Watch(picker, 4);
		Log("destination: " + string.Join(",", Directory.GetFiles(destination)) + " source exists: " + File.Exists(Path.Combine(folder, name)));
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
		$"presenting={picker.PresentingViewController?.GetType().Name} beingPresented={picker.IsBeingPresented} beingDismissed={picker.IsBeingDismissed} inWindow={picker.ViewIfLoaded?.Window is not null} children={string.Join(",", picker.ChildViewControllers.Select(c => c.Class.Name))} windows={Windows()}";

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
		Replace(panel, "beginSheetModalForWindow:completionHandler:", new BeginSheet(OnBeginSheet));
		Replace(panel, "beginWithCompletionHandler:", new Begin(OnBegin));
		Replace(panel, "runModal", new Modal(OnModal));
		originalUrl = Replace(panel, "URL", new GetUrl(OnUrl));
	}

	static IntPtr Replace(IntPtr type, string selector, Delegate implementation)
	{
		kept.Add(implementation);
		var method = class_getInstanceMethod(type, Selector.GetHandle(selector));
		return method == IntPtr.Zero ? IntPtr.Zero : method_setImplementation(method, Marshal.GetFunctionPointerForDelegate(implementation));
	}

	static void Answer(nint response)
	{
		var invoke = Marshal.ReadIntPtr(answer, 16);
		Marshal.GetDelegateForFunctionPointer<Block>(invoke)(answer, response);
	}

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Block(IntPtr block, nint response);
	[UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void BeginSheet(IntPtr self, IntPtr sel, IntPtr window, IntPtr block);
	[UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Begin(IntPtr self, IntPtr sel, IntPtr block);
	[UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate nint Modal(IntPtr self, IntPtr sel);
	[UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr GetUrl(IntPtr self, IntPtr sel);

	[MonoPInvokeCallback(typeof(BeginSheet))]
	static void OnBeginSheet(IntPtr self, IntPtr sel, IntPtr window, IntPtr block) => Capture("beginSheet", self, block);

	[MonoPInvokeCallback(typeof(Begin))]
	static void OnBegin(IntPtr self, IntPtr sel, IntPtr block) => Capture("begin", self, block);

	[MonoPInvokeCallback(typeof(Modal))]
	static nint OnModal(IntPtr self, IntPtr sel)
	{
		Log("runModal " + Marshal.PtrToStringUTF8(object_getClassName(self)));
		return 1;
	}

	[MonoPInvokeCallback(typeof(GetUrl))]
	static IntPtr OnUrl(IntPtr self, IntPtr sel) => panelUrl;

	static void Capture(string how, IntPtr self, IntPtr block)
	{
		Log($"{how} {Marshal.PtrToStringUTF8(object_getClassName(self))}\n{NSThread.NativeCallStack[..Math.Min(14, NSThread.NativeCallStack.Length)].Aggregate("", (all, line) => all + line + "\n")}");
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
