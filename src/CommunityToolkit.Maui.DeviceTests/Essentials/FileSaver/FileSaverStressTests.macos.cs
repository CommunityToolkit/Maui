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
			await savePanel.SaveToAsync("/" + name);
			var finished = await Task.WhenAny(operation, Task.Delay(8000)) == operation;
			outcomes.Add(finished ? (await operation).Exception?.GetType().Name ?? "saved" : "HUNG");
			if (!finished)
			{
				await InvokeOnMainThreadAsync(FilesApplePicker.DismissAnyPickerAsync);
			}
		}

		Assert.True(outcomes.All(outcome => outcome == "FileSaveException"), string.Join(",", outcomes));
	}
}
