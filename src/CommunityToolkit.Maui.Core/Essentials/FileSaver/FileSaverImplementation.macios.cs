using System.Runtime.Versioning;
using Microsoft.Maui.ApplicationModel;
using ObjCRuntime;

namespace CommunityToolkit.Maui.Storage;

/// <inheritdoc cref="IFileSaver" />
[SupportedOSPlatform("iOS")]
[SupportedOSPlatform("MacCatalyst")]
public sealed partial class FileSaverImplementation : IFileSaver
{
	// The dismissal takes under a second: the timeout only bounds a dismissal that UIKit never reports done
	static readonly TimeSpan dismissalTimeout = TimeSpan.FromSeconds(3);

	Task<string> InternalSaveAsync(string fileName, Stream stream, IProgress<double>? progress, CancellationToken cancellationToken)
	{
		return InternalSaveAsync(string.Empty, fileName, stream, progress, cancellationToken);
	}

	async Task<string> InternalSaveAsync(
		string initialPath,
		string fileName,
		Stream stream,
		IProgress<double>? progress,
		CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		// Not Platform.GetCurrentUIViewController(): it throws a NullReferenceException instead of returning null
		var currentViewController = WindowStateManager.Default.GetCurrentUIViewController()
									?? throw new FileSaveException(
										"Cannot present file picker: No active view controller found. Ensure the app is active with a visible window.");

		var fileManager = NSFileManager.DefaultManager;

		var tempDirectoryPath = fileManager
			.GetTemporaryDirectory()
			.Append(Guid.NewGuid().ToString(), true);

		if (!fileManager.CreateDirectory(tempDirectoryPath, true, null, out var error))
		{
			throw new FileSaveException(error?.LocalizedDescription ?? "Unable to create temp directory.");
		}

		var fileUrl = tempDirectoryPath.Append(fileName, false);

		try
		{
			await WriteStream(
				stream,
				fileUrl.Path ?? throw new FileSaveException("Path cannot be null."),
				progress,
				cancellationToken);
		}
		catch
		{
			// The temporary folder is otherwise removed once the picker is done, and the picker is never presented for a failed or canceled copy
			fileManager.Remove(tempDirectoryPath, out _);
			throw;
		}

		var tcs = new TaskCompletionSource<string>(
			TaskCreationOptions.RunContinuationsAsynchronously);

		await using var registration = cancellationToken.Register(() =>
			tcs.TrySetCanceled(cancellationToken));

		var picker = new UIDocumentPickerViewController([fileUrl], true);
		// NSUrl.FromString would give a URL without a scheme, which the picker ignores, so a path is made a file URL; a file URL string
		// ("file:///..."), the form that worked before paths did, is still taken as the URL it is.
		picker.DirectoryUrl = string.IsNullOrEmpty(initialPath)
			? null
			: initialPath.StartsWith("file:", StringComparison.OrdinalIgnoreCase) ? NSUrl.FromString(initialPath) : NSUrl.CreateFileUrl(initialPath, true);

		picker.DidPickDocumentAtUrls += OnPicked;
		picker.WasCancelled += OnCancelled;

		var isPresented = false;
		var dismissWhenPresented = false;

		try
		{
			cancellationToken.ThrowIfCancellationRequested();
#if MACCATALYST
			using var savePanelObserver = new SavePanelObserver();
#endif
			currentViewController.PresentViewController(picker, true, OnPresented);
#if MACCATALYST
			await savePanelObserver.ThrowIfTheFileIsNotWrittenAsync(picker, tcs.Task, cancellationToken);
#endif

			return await tcs.Task.WaitAsync(cancellationToken);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			// The token, not the person, canceled the save: UIKit only dismisses the picker when the person picks or cancels
			if (!isPresented)
			{
				// UIKit presents the picker some time after PresentViewController, and a picker can only be dismissed once it is presented
				dismissWhenPresented = true;
			}
			else
			{
				await DismissPickerThatNothingCoversAsync();
			}

			throw;
		}
#if MACCATALYST
		catch (FileSaveException)
		{
			// UIKit leaves the picker of a failed write presented, without anything on the screen that could close it
			await DismissPickerThatNothingCoversAsync();
			throw;
		}
#endif
		finally
		{
			fileManager.Remove(tempDirectoryPath, out _);

			picker.DidPickDocumentAtUrls -= OnPicked;
			picker.WasCancelled -= OnCancelled;

			DocumentPickerRelease.DisposeOnceTheViewServiceIsDone(picker);
		}

		async Task DismissPickerThatNothingCoversAsync()
		{
			// Only a picker that nothing covers: dismissing one would also take what is presented on top of it off the screen, such as
			// the picker of another call, which would then never complete. A covered picker stays until the person closes it.
			// The save returns once the picker is off the screen: until then the picker is the view controller on top, which a call made as
			// soon as this one returns presents its picker from, and UIKit drops a presentation from a view controller that is being
			// dismissed. The wait is bounded, so that a dismissal that UIKit never reports done cannot hold the save.
			if (picker.PresentedViewController is null && picker.PresentingViewController is UIViewController presentingViewController)
			{
				await Task.WhenAny(presentingViewController.DismissViewControllerAsync(true), Task.Delay(dismissalTimeout, CancellationToken.None));
			}
		}

		void OnPicked(object? sender, UIDocumentPickedAtUrlsEventArgs e)
		{
			if (e.Urls.Length is 0)
			{
				tcs.TrySetException(new FileSaveException("No file was selected."));
				return;
			}

			var path = e.Urls[0].Path;
			if (path is null)
			{
				tcs.TrySetException(new FileSaveException("File path cannot be null."));
				return;
			}

			tcs.TrySetResult(path);
		}

		void OnCancelled(object? sender, EventArgs e)
		{
			tcs.TrySetCanceled(cancellationToken);
		}

		void OnPresented()
		{
			isPresented = true;

			// The release helper may already have disposed a picker whose presentation started very late
			if (picker.Handle == NativeHandle.Zero)
			{
				return;
			}

			// Only a picker that nothing covers is dismissed, as in the token cancellation above
			if (dismissWhenPresented && picker.PresentedViewController is null && picker.PresentingViewController is not null)
			{
				picker.DismissViewController(true, null);
			}
		}
	}
}