using Android.Text;
using Android.Widget;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using PlatformView = Android.Views.View;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class MaskedBehaviorTests
{
	static void SetPlatformText(PlatformView platformView, string text) => EditTextHelpers.GetEditText(platformView).Text = text;

	static string? GetPlatformText(PlatformView platformView) => EditTextHelpers.GetEditText(platformView).Text;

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
			var editText = EditTextHelpers.GetEditText((PlatformView)handler.PlatformView!);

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

	[Fact]
	public async Task BackspaceBeforeTheTrailingFormatCharactersDeletesADigitAfterTheSeparatorsMove()
	{
		SetupBuilder();
		var entry = CreateEntryWithMask("E 000° 00' 00\"", '0');

		await AttachAndRun(entry, async handler =>
		{
			await entry.OnLoadedAsync();
			var editText = EditTextHelpers.GetEditText((PlatformView)handler.PlatformView!);

			SetPlatformText(editText, "1802530");
			await AssertEventually(() => entry.Text == "E 180° 25' 30\"" && GetPlatformText(editText) == "E 180° 25' 30\"", timeout: 2000, message: "The mask did not format the coordinates.");

			editText.SetSelection(13);

			await DeleteTheCharacterBeforeTheCaret(entry, editText, "E 180° 25' 3\"");
			await DeleteTheCharacterBeforeTheCaret(entry, editText, "E 180° 25");
			await DeleteTheCharacterBeforeTheCaret(entry, editText, "E 180° 2");

			await TypeAtTheCaret(entry, editText, "4", "E 180° 24");
			await TypeAtTheCaret(entry, editText, "5", "E 180° 24' 5");
			await TypeAtTheCaret(entry, editText, "1", "E 180° 24' 51\"");

			Assert.Equal("E 180° 24' 51\"", entry.Text);
			Assert.Equal("E 180° 24' 51\"", GetPlatformText(editText));
		});
	}

	static async Task DeleteTheCharacterBeforeTheCaret(Entry entry, EditText editText, string expectedText)
	{
		var caret = editText.SelectionStart;
		GetEditableText(editText).Delete(caret - 1, caret);
		await WaitForTheEntryToHaveText(entry, expectedText);
		await DrainDispatcher(entry);

		Assert.Equal(expectedText, entry.Text);
		Assert.Equal(expectedText, GetPlatformText(editText));
	}

	static async Task TypeAtTheCaret(Entry entry, EditText editText, string character, string expectedText)
	{
		GetEditableText(editText).Insert(editText.SelectionStart, new Java.Lang.String(character));
		await WaitForTheEntryToHaveText(entry, expectedText);
		await DrainDispatcher(entry);

		Assert.Equal(expectedText, entry.Text);
		Assert.Equal(expectedText, GetPlatformText(editText));
	}
}