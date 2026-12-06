using Android.Text;
using Android.Widget;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using PlatformView = Android.Views.View;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class MaskedBehaviorTests
{
	static void SetPlatformText(PlatformView platformView, string text) => ((EditText)platformView).Text = text;

	static string? GetPlatformText(PlatformView platformView) => ((EditText)platformView).Text;

	// Setting Text replaces the Editable, so it must be read again after the last write.
	static IEditable GetEditableText(EditText editText) => Assert.IsType<IEditable>(editText.EditableText, exactMatch: false);

	// Android moves the caret to the end of the text on every write, so only a mask without format characters in the middle can show the retyped character in the right place.
	[Fact]
	public async Task ACharacterRetypedInTheMiddleOfAFullTextReplacesTheDeletedCharacter()
	{
		SetupBuilder();
		var entry = CreateEntryWithMask("XXX km");

		await AttachAndRun(entry, async handler =>
		{
			await entry.OnLoadedAsync();
			var editText = Assert.IsType<EditText>(handler.PlatformView, exactMatch: false);

			SetPlatformText(editText, "123");
			await AssertEventually(() => entry.Text == "123 km" && GetPlatformText(editText) == "123 km", timeout: 2000, message: "The mask did not add the trailing format characters.");

			editText.SetSelection(2);
			GetEditableText(editText).Delete(1, 2);
			await WaitForTheEntryToHaveText(entry, "13 km");
			await DrainDispatcher(entry);

			Assert.Equal("13 km", entry.Text);
			Assert.Equal("13 km", GetPlatformText(editText));
			Assert.Equal(1, editText.SelectionStart);

			GetEditableText(editText).Insert(editText.SelectionStart, new Java.Lang.String("5"));
			await WaitForTheEntryToHaveText(entry, "153 km");
			await DrainDispatcher(entry);

			Assert.Equal("153 km", entry.Text);
			Assert.Equal("153 km", GetPlatformText(editText));
		});
	}
}