using Microsoft.UI.Xaml.Controls;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using PlatformView = Microsoft.UI.Xaml.FrameworkElement;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class MaskedBehaviorTests
{
	static void SetPlatformText(PlatformView platformView, string text) => ((TextBox)platformView).Text = text;

	static string? GetPlatformText(PlatformView platformView) => ((TextBox)platformView).Text;

	// Windows raises TextChanged later, so every step waits for the Entry before it asserts.
	[Fact]
	public async Task ACharacterRetypedInTheMiddleOfAFullTextReplacesTheDeletedCharacter()
	{
		SetupBuilder();
		var entry = CreateEntryWithMask("XXX km");

		await AttachAndRun(entry, async handler =>
		{
			await entry.OnLoadedAsync();
			var textBox = Assert.IsType<TextBox>(handler.PlatformView, exactMatch: false);

			SetPlatformText(textBox, "123");
			await AssertEventually(() => entry.Text == "123 km" && GetPlatformText(textBox) == "123 km", timeout: 2000, message: "The mask did not add the trailing format characters.");

			textBox.Select(1, 1);
			textBox.SelectedText = string.Empty;
			await WaitForTheEntryToHaveText(entry, "13 km");
			await DrainDispatcher(entry);

			Assert.Equal("13 km", entry.Text);
			Assert.Equal("13 km", GetPlatformText(textBox));
			Assert.Equal(1, textBox.SelectionStart);

			textBox.SelectedText = "5";
			await WaitForTheEntryToHaveText(entry, "153 km");
			await DrainDispatcher(entry);

			Assert.Equal("153 km", entry.Text);
			Assert.Equal("153 km", GetPlatformText(textBox));
		});
	}
}