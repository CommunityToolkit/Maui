using System.Diagnostics;
using System.Runtime.InteropServices;
using CompositionTarget = Microsoft.UI.Xaml.Media.CompositionTarget;
using FrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using Rectangle = Microsoft.UI.Xaml.Shapes.Rectangle;
using RenderedEventArgs = Microsoft.UI.Xaml.Media.RenderedEventArgs;
using SolidColorBrush = Microsoft.UI.Xaml.Media.SolidColorBrush;

namespace CommunityToolkit.Maui.DeviceTests;

/// <summary>
/// Tells whether the UI thread pumps messages. A message that another thread sends to a window of the UI thread is delivered only while the UI thread
/// retrieves messages, so the text that such a message sets on the probe's window shows whether the UI thread retrieved any since it was sent.
/// </summary>
sealed class WinMessagePumpProbe : IDisposable
{
	const uint setTextMessage = 0x000C;
	const uint peekWithoutRemoving = 0x0000;
	const uint peekSentMessagesOnly = 0x0040_0000;
	const uint queueSentMessages = 0x0040;
	const string sentText = "pumped";

	static readonly TimeSpan senderStartTimeout = TimeSpan.FromSeconds(10);

	readonly IntPtr window;

	WinMessagePumpProbe(IntPtr window) => this.window = window;

	/// <summary>Completes once the UI thread has received the last message that <see cref="SendMessageFromAnotherThread"/> sent.</summary>
	public Task SendTask { get; private set; } = Task.CompletedTask;

	/// <summary>Call it on the UI thread.</summary>
	public bool HasReceivedTheSentMessage => GetWindowTextLength(window) > 0;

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
		SendMessageFromAnotherThread();
		call();
		return HasReceivedTheSentMessage;
	}

	/// <summary>Call it on the UI thread. Returns once the message waits in the UI thread's queue, which delivers it at the next pump.</summary>
	public void SendMessageFromAnotherThread()
	{
		SetWindowText(window, string.Empty);

		var isSending = false;
		SendTask = Task.Factory.StartNew(() =>
		{
			Volatile.Write(ref isSending, true);
			SendMessage(window, setTextMessage, IntPtr.Zero, sentText);
		}, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

		// Only spins: a blocking wait of the UI thread, a COM single-threaded apartment, would pump messages itself.
		SpinUntil(() => Volatile.Read(ref isSending), senderStartTimeout, "The thread that sends the probe's message never started.");
		SpinUntil(IsSentMessageQueued, senderStartTimeout, "The probe's message never reached the UI thread's queue.");
	}

	/// <summary>Call it on the UI thread. A message still on its way is delivered first, so its sending thread does not wait on a destroyed window.</summary>
	public void Dispose()
	{
		PeekSentMessages();
		DestroyWindow(window);
	}

	/// <summary>Delivers the messages that other threads sent to the windows of the calling thread, as every message pump does.</summary>
	public static void PeekSentMessages() => PeekMessage(out _, IntPtr.Zero, 0, 0, peekWithoutRemoving | peekSentMessagesOnly);

	// The high-order word of GetQueueStatus lists the messages in the queue now; it reports a sent message without delivering it.
	static bool IsSentMessageQueued() => ((GetQueueStatus(queueSentMessages) >> 16) & queueSentMessages) is not 0;

	static void SpinUntil(Func<bool> isDone, TimeSpan timeout, string timeoutMessage)
	{
		var spinning = Stopwatch.StartNew();
		while (!isDone())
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

/// <summary>
/// Tells whether XAML pumps messages inside its frames. Within one frame XAML raises CompositionTarget.Rendering, then releases the objects that the
/// garbage collector left to it (its UI-affinity release queue), then draws and raises CompositionTarget.Rendered, so the probe sends a message to the
/// UI thread in Rendering and looks in Rendered whether it has arrived.
/// </summary>
sealed class WinXamlFrameProbe : IDisposable
{
	readonly WinMessagePumpProbe messageProbe;
	readonly Rectangle redrawnElement;

	TaskCompletionSource framesDrawnSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
	int framesLeftToDraw;
	bool isMessageSentInThisFrame;

	WinXamlFrameProbe(WinMessagePumpProbe messageProbe, Rectangle redrawnElement)
	{
		this.messageProbe = messageProbe;
		this.redrawnElement = redrawnElement;
	}

	/// <summary>Must be on screen while the probe counts frames: XAML raises Rendered only for a frame that it draws.</summary>
	public FrameworkElement RedrawnElement => redrawnElement;

	/// <summary>The drawn frames that pumped messages since <see cref="StartCounting"/>. Read it on the UI thread.</summary>
	public int PumpingFrames { get; private set; }

	/// <summary>Call it on the UI thread.</summary>
	public static WinXamlFrameProbe Start()
	{
		var redrawnElement = new Rectangle { Width = 8, Height = 8, Fill = new SolidColorBrush(Microsoft.UI.Colors.Gray) };
		var probe = new WinXamlFrameProbe(WinMessagePumpProbe.Create(), redrawnElement);
		CompositionTarget.Rendering += probe.OnRendering;
		CompositionTarget.Rendered += probe.OnRendered;
		return probe;
	}

	/// <summary>Call it on the UI thread.</summary>
	public void StartCounting() => PumpingFrames = 0;

	/// <summary>Call it on the UI thread. The continuations of the task do not run inside the frame that completes it.</summary>
	public Task WaitForDrawnFramesAsync(int frameCount)
	{
		framesLeftToDraw = frameCount;
		framesDrawnSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
		return framesDrawnSource.Task;
	}

	/// <summary>Call it on the UI thread.</summary>
	public void Dispose()
	{
		CompositionTarget.Rendering -= OnRendering;
		CompositionTarget.Rendered -= OnRendered;
		messageProbe.Dispose();
	}

	void OnRendering(object? sender, object e)
	{
		// XAML draws a frame only when something on screen changed.
		redrawnElement.Opacity = redrawnElement.Opacity < 1 ? 1 : 0.9;

		try
		{
			messageProbe.SendMessageFromAnotherThread();
			isMessageSentInThisFrame = true;
		}
		catch (TimeoutException ex)
		{
			// An exception that leaves a XAML event handler ends the app.
			framesDrawnSource.TrySetException(ex);
		}
	}

	void OnRendered(object? sender, RenderedEventArgs e)
	{
		if (!isMessageSentInThisFrame)
		{
			return;
		}

		isMessageSentInThisFrame = false;
		if (messageProbe.HasReceivedTheSentMessage)
		{
			PumpingFrames++;
		}

		framesLeftToDraw--;
		if (framesLeftToDraw is 0)
		{
			framesDrawnSource.TrySetResult();
		}
	}
}