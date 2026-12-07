using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CommunityToolkit.Maui.DeviceTests;

/// <summary>
/// Tells whether a call on the UI thread pumps messages. A message that another thread sends to a window of the UI thread is delivered only while
/// the UI thread retrieves messages, so the text that such a message sets on the probe's window shows whether the call retrieved any.
/// </summary>
sealed class WinMessagePumpProbe : IDisposable
{
	const uint setTextMessage = 0x000C;
	const uint peekWithoutRemoving = 0x0000;
	const uint peekSentMessagesOnly = 0x0040_0000;
	const uint queueSentMessages = 0x0040;
	const string sentText = "pumped";

	// The settle time is a lower bound: the probe also waits until the sent message is queued, so the call cannot run before it.
	static readonly TimeSpan sendSettleTime = TimeSpan.FromMilliseconds(200);
	static readonly TimeSpan senderStartTimeout = TimeSpan.FromSeconds(10);

	readonly IntPtr window;

	WinMessagePumpProbe(IntPtr window) => this.window = window;

	/// <summary>Completes once the UI thread has received the message of the last <see cref="DoesCallPumpMessages"/>.</summary>
	public Task SendTask { get; private set; } = Task.CompletedTask;

	/// <summary>Call it on the UI thread, which then owns the probe's window.</summary>
	public static WinMessagePumpProbe Create()
	{
		var window = CreateWindowEx(0, "STATIC", string.Empty, 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
		return window != IntPtr.Zero
			? new WinMessagePumpProbe(window)
			: throw new InvalidOperationException($"CreateWindowEx failed with error {Marshal.GetLastPInvokeError()}.");
	}

	/// <summary>Call it on the UI thread.</summary>
	public bool DoesCallPumpMessages(Action call)
	{
		SetWindowText(window, string.Empty);

		var isSending = false;
		SendTask = Task.Factory.StartNew(() =>
		{
			Volatile.Write(ref isSending, true);
			SendMessage(window, setTextMessage, IntPtr.Zero, sentText);
		}, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

		// Only spins: a blocking wait of the UI thread, a COM single-threaded apartment, would pump messages itself.
		SpinFor(() => Volatile.Read(ref isSending), senderStartTimeout, "The thread that sends the probe's message never started.");
		var settling = Stopwatch.StartNew();
		SpinFor(() => settling.Elapsed >= sendSettleTime, sendSettleTime + senderStartTimeout, "The probe's settle time never ended.");
		SpinFor(IsSentMessageQueued, senderStartTimeout, "The probe's message never reached the UI thread's queue.");

		call();

		return GetWindowTextLength(window) > 0;
	}

	/// <summary>Call it on the UI thread, after <see cref="SendTask"/> has completed.</summary>
	public void Dispose() => DestroyWindow(window);

	/// <summary>Delivers the messages that other threads sent to the windows of the calling thread, as every message pump does.</summary>
	public static void PeekSentMessages() => PeekMessage(out _, IntPtr.Zero, 0, 0, peekWithoutRemoving | peekSentMessagesOnly);

	// The high-order word of GetQueueStatus lists the messages in the queue now; it reports a sent message without delivering it.
	static bool IsSentMessageQueued() => ((GetQueueStatus(queueSentMessages) >> 16) & queueSentMessages) is not 0;

	static void SpinFor(Func<bool> condition, TimeSpan timeout, string timeoutMessage)
	{
		var spinning = Stopwatch.StartNew();
		while (!condition())
		{
			if (spinning.Elapsed > timeout)
			{
				throw new TimeoutException(timeoutMessage);
			}

			Thread.SpinWait(1000);
		}
	}

	[DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode, SetLastError = true)]
	static extern IntPtr CreateWindowEx(uint extendedStyle, string className, string windowName, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);

	[DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)]
	static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, string lParam);

	[DllImport("user32.dll", EntryPoint = "SetWindowTextW", CharSet = CharSet.Unicode)]
	[return: MarshalAs(UnmanagedType.Bool)]
	static extern bool SetWindowText(IntPtr window, string text);

	[DllImport("user32.dll", EntryPoint = "GetWindowTextLengthW")]
	static extern int GetWindowTextLength(IntPtr window);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	static extern bool DestroyWindow(IntPtr window);

	[DllImport("user32.dll")]
	static extern uint GetQueueStatus(uint flags);

	[DllImport("user32.dll", EntryPoint = "PeekMessageW")]
	[return: MarshalAs(UnmanagedType.Bool)]
	static extern bool PeekMessage(out WindowMessage message, IntPtr window, uint firstMessage, uint lastMessage, uint options);

	[StructLayout(LayoutKind.Sequential)]
	readonly struct WindowMessage
	{
		public readonly IntPtr Window;
		public readonly uint Message;
		public readonly IntPtr WParam;
		public readonly IntPtr LParam;
		public readonly uint Time;
		public readonly int X;
		public readonly int Y;
		public readonly uint Private;
	}
}