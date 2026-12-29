using System.Diagnostics;
using CoreFoundation;
using ObjCRuntime;

namespace CommunityToolkit.Maui.Storage;

// On Mac Catalyst, UIKit shows the document picker of a save as an AppKit save panel, a sheet of the window. When the person confirms it, UIKit
// writes the file on a background thread, and when that write fails (a read-only volume, a folder without write access) it only logs the error:
// it neither calls the picker's delegate nor dismisses the picker. UIKit has no API for that failure, so it is told from the panel, which has
// closed, and from the file that it named, which does not appear.
sealed class SavePanelObserver : IDisposable
{
	static readonly NSString willBeginSheetNotification = new("NSWindowWillBeginSheetNotification");
	static readonly NSString didEndSheetNotification = new("NSWindowDidEndSheetNotification");
	static readonly Selector attachedSheetSelector = new("attachedSheet");
	static readonly Selector urlSelector = new("URL");
	static readonly TimeSpan attachedSheetCheckInterval = TimeSpan.FromMilliseconds(50);
	static readonly TimeSpan checkInterval = TimeSpan.FromMilliseconds(250);
	// The write starts within milliseconds after the panel closed, and creates the file first, however large it is
	static readonly TimeSpan timeForTheFileToAppear = TimeSpan.FromSeconds(3);

	readonly TaskCompletionSource<string?> closedPanelPathSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
	readonly NSObject willBeginSheetObserver;
	readonly NSObject didEndSheetObserver;
	NSObject? parentWindow;
	NSObject? savePanel;
	bool isDisposed;
	internal static readonly List<string> TemporaryTrace = [];
	static void Trace(string text) { lock (TemporaryTrace) { TemporaryTrace.Add($"{Environment.TickCount64 % 1000000} {text}"); } }

	public SavePanelObserver()
	{
		willBeginSheetObserver = NSNotificationCenter.DefaultCenter.AddObserver(willBeginSheetNotification, OnWillBeginSheet);
		didEndSheetObserver = NSNotificationCenter.DefaultCenter.AddObserver(didEndSheetNotification, OnDidEndSheet);
	}

	public void Dispose()
	{
		isDisposed = true;
		NSNotificationCenter.DefaultCenter.RemoveObserver(willBeginSheetObserver);
		NSNotificationCenter.DefaultCenter.RemoveObserver(didEndSheetObserver);
		willBeginSheetObserver.Dispose();
		didEndSheetObserver.Dispose();
		parentWindow = null;
		savePanel = null;
	}

	// Returns when UIKit answers the picker, and throws when the panel closed and its file was not written
	public async Task ThrowIfTheFileIsNotWrittenAsync(UIDocumentPickerViewController picker, Task answerTask, CancellationToken cancellationToken)
	{
		await Task.WhenAny(answerTask, closedPanelPathSource.Task).WaitAsync(cancellationToken);
		if (answerTask.IsCompleted || await closedPanelPathSource.Task is not string path)
		{
			return;
		}

		// File access can block, for example on a network volume, so it stays off the main thread
		var fileWhenThePanelClosed = await Task.Run(() => FileSnapshot.TryGet(path), cancellationToken);
		var lastTimeTheFileWasBeingWritten = Stopwatch.GetTimestamp();

		while (true)
		{
			await Task.WhenAny(answerTask, Task.Delay(checkInterval, cancellationToken));
			cancellationToken.ThrowIfCancellationRequested();
			var file = await Task.Run(() => FileSnapshot.TryGet(path), cancellationToken);

			// UIKit dismisses the picker once the file is written, or the person canceled, and calls the delegate after that
			if (answerTask.IsCompleted || picker.IsBeingDismissed || picker.PresentingViewController is null)
			{
				Trace($"return answered={answerTask.IsCompleted} dismissing={picker.IsBeingDismissed} presenting={picker.PresentingViewController is not null}");
				return;
			}

			// A file that was already there and stays as it was is one that UIKit could not replace
			Trace($"file={file}");
			if (file is not null && file != fileWhenThePanelClosed)
			{
				lastTimeTheFileWasBeingWritten = Stopwatch.GetTimestamp();
			}
			else if (Stopwatch.GetElapsedTime(lastTimeTheFileWasBeingWritten) >= timeForTheFileToAppear)
			{
				throw new FileSaveException($"The file could not be saved to \"{path}\". Ensure that the folder can be written to.");
			}
		}
	}

	void OnWillBeginSheet(NSNotification notification)
	{
		Trace($"willBegin window={notification.Object?.Handle} {notification.Object?.Class.Name} hasPanel={savePanel is not null}");
		if (savePanel is not null || notification.Object is not NSObject window)
		{
			return;
		}

		// AppKit attaches the sheet to the window only after this notification
		DispatchQueue.MainQueue.DispatchAsync(() => FindSavePanel(window));
	}

	void FindSavePanel(NSObject window)
	{
		if (isDisposed || savePanel is not null)
		{
			return;
		}

		if (window.PerformSelector(attachedSheetSelector) is not NSObject sheet)
		{
			DispatchQueue.MainQueue.DispatchAfter(new DispatchTime(DispatchTime.Now, attachedSheetCheckInterval), () => FindSavePanel(window));
			return;
		}

		Trace($"found {sheet.Handle} {sheet.Class.Name} on {window.Handle}");
		if (sheet.IsKindOfClass(new Class("NSSavePanel")))
		{
			parentWindow = window;
			savePanel = sheet;
		}
	}

	void OnDidEndSheet(NSNotification notification)
	{
		Trace($"didEnd window={notification.Object?.Handle} parent={parentWindow?.Handle} url={savePanel?.PerformSelector(urlSelector)}");
		if (savePanel is not null && notification.Object is NSObject window && window.Handle == parentWindow?.Handle)
		{
			closedPanelPathSource.TrySetResult((savePanel.PerformSelector(urlSelector) as NSUrl)?.Path);
		}
	}

	sealed record FileSnapshot(long Length, DateTime CreationTimeUtc, DateTime LastWriteTimeUtc)
	{
		public static FileSnapshot? TryGet(string path)
		{
			try
			{
				var file = new FileInfo(path);
				return file.Exists ? new(file.Length, file.CreationTimeUtc, file.LastWriteTimeUtc) : null;
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				return null;
			}
		}
	}
}
