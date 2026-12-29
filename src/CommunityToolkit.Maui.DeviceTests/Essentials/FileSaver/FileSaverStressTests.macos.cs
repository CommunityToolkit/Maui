namespace CommunityToolkit.Maui.DeviceTests;

public partial class FileSaverTests
{
	[Fact]
	public async Task StressFailedWrites()
	{
		using var savePanel = new FilesSavePanel();
		var outcomes = new List<string>();
		for (var i = 0; i < 20; i++)
		{
			var name = UniqueName("stress", ".txt");
			TrackTemporaryFolders(name);
			var operation = await StartSaveInPanelAsync(name);
			if (i % 2 is 1)
			{
				await FilesApplePicker.WaitUntilShownAsync(await FilesApplePicker.WaitForPickerAsync());
			}

			await savePanel.SaveToAsync("/" + name);
			var picker = await InvokeOnMainThreadAsync(() => Microsoft.Maui.ApplicationModel.Platform.GetCurrentUIViewController() as UIKit.UIDocumentPickerViewController);
			var state = await InvokeOnMainThreadAsync(() => $"{(i % 2 is 1 ? "waited" : "instant")} beingPresented={picker?.IsBeingPresented}");
			var finished = await Task.WhenAny(operation, Task.Delay(8000)) == operation;
			outcomes.Add(finished ? (await operation).Exception?.GetType().Name ?? "saved" : "HUNG");
			var after = await InvokeOnMainThreadAsync(() => $"presenting={picker?.PresentingViewController is not null} dismissing={picker?.IsBeingDismissed}");
			lock (CommunityToolkit.Maui.Storage.SavePanelObserver.TemporaryTrace)
			{
				outcomes[^1] += finished ? $" {state}" : $" {state} {after}\n   " + string.Join("\n   ", CommunityToolkit.Maui.Storage.SavePanelObserver.TemporaryTrace);
				CommunityToolkit.Maui.Storage.SavePanelObserver.TemporaryTrace.Clear();
			}
			if (!finished)
			{
				await InvokeOnMainThreadAsync(FilesApplePicker.DismissAnyPickerAsync);
			}
		}

Assert.Fail(string.Join("\n", outcomes));
	}
}
