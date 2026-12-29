using CommunityToolkit.Maui.Storage;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class FileSaverTests
{
	[Fact]
	public async Task SaveAsyncFailsAndClosesThePickerWhenTheChosenVolumeIsReadOnly()
	{
		// Arrange
		using var savePanel = new FilesSavePanel();
		var fileName = UniqueName("report", ".txt");
		var folders = TrackTemporaryFolders(fileName);
		var operation = await StartSaveInPanelAsync(fileName);
		var destination = "/" + fileName;

		// Act
		await savePanel.SaveToAsync(destination);
		var result = await operation.WaitAsync(operationTimeout);

		// Assert
		AssertSaveFailed(result, destination);
		Assert.False(await FilesApplePicker.IsPickerPresentedAsync(), "The document picker is still presented after the save failed.");
		Assert.Empty(folders.Created());
	}

	[Fact]
	public async Task SaveAsyncSavesTheFileWhenItIsCalledAgainAfterAFailedWrite()
	{
		// Arrange
		using var savePanel = new FilesSavePanel();
		var failedName = UniqueName("failed", ".txt");
		var savedName = UniqueName("saved", ".txt");
		TrackTemporaryFolders(failedName);
		TrackTemporaryFolders(savedName);
		var destination = Path.Combine(CreateDestinationFolder(), savedName);
		var failedOperation = await StartSaveInPanelAsync(failedName);
		await savePanel.SaveToAsync("/" + failedName);
		Assert.False((await failedOperation.WaitAsync(operationTimeout)).IsSuccessful);

		// Act
		var operation = await StartSaveInPanelAsync(savedName);
		await savePanel.SaveToAsync(destination);
		var result = await operation.WaitAsync(operationTimeout);

		// Assert
		await AssertSavedAsync(result, destination);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SaveAsyncFailsWhenAnExistingFileInAReadOnlyFolderCannotBeReplaced(bool isFileReadOnly)
	{
		// Arrange
		using var savePanel = new FilesSavePanel();
		var fileName = UniqueName("report", ".txt");
		TrackTemporaryFolders(fileName);
		var folder = CreateDestinationFolder();
		var destination = Path.Combine(folder, fileName);
		await File.WriteAllTextAsync(destination, "existing");
		if (isFileReadOnly)
		{
			File.SetUnixFileMode(destination, UnixFileMode.UserRead);
		}

		File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
		AddCleanup(() => File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute));
		var operation = await StartSaveInPanelAsync(fileName);

		// Act
		var picker = await FilesApplePicker.WaitForPickerAsync();
		var trace = new List<string>();
		var watch = System.Diagnostics.Stopwatch.StartNew();
		async Task SampleAsync()
		{
			var info = new FileInfo(destination);
			var state = info.Exists ? $"{info.Length} {info.CreationTimeUtc:O} {info.LastWriteTimeUtc:O} {info.UnixFileMode}" : "absent";
			state += await InvokeOnMainThreadAsync(() => $" dismissing={picker.IsBeingDismissed} presenting={picker.PresentingViewController is not null}") + $" folder={File.GetUnixFileMode(folder)} entries={string.Join(",", Directory.GetFileSystemEntries(folder).Select(Path.GetFileName))}";
			if (trace.Count is 0 || !trace[^1].EndsWith(state, StringComparison.Ordinal))
			{
				trace.Add($"{watch.ElapsedMilliseconds} {state}");
			}
		}

		await SampleAsync();
		await savePanel.SaveToAsync(destination);
		while (!operation.IsCompleted && watch.ElapsedMilliseconds < 8000)
		{
			await SampleAsync();
			await Task.Delay(20);
		}

		if (!operation.IsCompleted)
		{
			Assert.Fail(string.Join("\n", trace));
		}

		var result = await operation;

		// Assert
		AssertSaveFailed(result, destination);
		Assert.Equal("existing", await File.ReadAllTextAsync(destination));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SaveAsyncWritesTheFileToTheDestinationChosenInTheSavePanel(bool fileExists)
	{
		// Arrange
		using var savePanel = new FilesSavePanel();
		var fileName = UniqueName("report", ".txt");
		TrackTemporaryFolders(fileName);
		var destination = Path.Combine(CreateDestinationFolder(), fileName);
		if (fileExists)
		{
			await File.WriteAllTextAsync(destination, "existing");
		}

		var operation = await StartSaveInPanelAsync(fileName);

		// Act
		await savePanel.SaveToAsync(destination);
		var result = await operation.WaitAsync(operationTimeout);

		// Assert
		await AssertSavedAsync(result, destination);
	}

	// Longer than the time in which a file that cannot be written is reported
	[Fact]
	public async Task SaveAsyncWaitsForAFileThatTakesLongToWrite()
	{
		// Arrange
		using var savePanel = new FilesSavePanel();
		var fileName = UniqueName("report", ".txt");
		TrackTemporaryFolders(fileName);
		var destination = Path.Combine(CreateDestinationFolder(), fileName);
		var operation = await StartSaveInPanelAsync(fileName);
		savePanel.SlowDownTheWrite(TimeSpan.FromSeconds(6));

		// Act
		await savePanel.SaveToAsync(destination);
		var result = await operation.WaitAsync(operationTimeout);

		// Assert
		Assert.True(FilesSavePanel.SlowWriteFailure is null, $"{FilesSavePanel.SlowWriteFailure} {result}");
		await AssertSavedAsync(result, destination);
	}

	[Fact]
	public async Task SaveAsyncReturnsACanceledResultWhenTheSavePanelIsCanceled()
	{
		// Arrange
		using var savePanel = new FilesSavePanel();
		var fileName = UniqueName("report", ".txt");
		TrackTemporaryFolders(fileName);
		var operation = await StartSaveInPanelAsync(fileName);

		// Act
		await savePanel.CancelAsync();
		var result = await operation.WaitAsync(operationTimeout);

		// Assert
		Assert.True(result.IsCancelled, result.Exception?.ToString());
	}

	static void AssertSaveFailed(FileSaverResult result, string destination)
	{
		Assert.False(result.IsSuccessful);
		Assert.False(result.IsCancelled);
		Assert.Null(result.FilePath);
		Assert.Contains(destination, Assert.IsType<FileSaveException>(result.Exception).Message, StringComparison.Ordinal);
	}

	static async Task AssertSavedAsync(FileSaverResult result, string destination)
	{
		Assert.True(result.IsSuccessful, result.Exception?.ToString());
		Assert.Equal(destination, result.FilePath);
		AotSafeAssert.SequenceEqual(sample, await File.ReadAllBytesAsync(destination));
	}

	async Task<Task<FileSaverResult>> StartSaveInPanelAsync(string fileName)
	{
		var (operation, _, _) = await StartSaveAsync(fileName, new MemoryStream(sample), token: CanceledWhenTheTestEnds());
		await FilesSavePanel.WaitUntilShownAsync();
		return operation;
	}

	string CreateDestinationFolder()
	{
		var folder = Path.Combine(TemporaryRoot, UniqueName("destination", string.Empty));
		Directory.CreateDirectory(folder);
		AddCleanup(() => Directory.Delete(folder, recursive: true));
		return folder;
	}
}
