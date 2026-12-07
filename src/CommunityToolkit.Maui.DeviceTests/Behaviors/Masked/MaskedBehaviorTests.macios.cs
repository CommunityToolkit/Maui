using UIKit;
using PlatformView = UIKit.UIView;

namespace CommunityToolkit.Maui.DeviceTests;

// UIKit delivers the keystrokes that are still pending inside the setter of UITextField.Text and then stores the value it was given, so a
// mask written after the Text change, from the dispatcher, dropped the characters typed in between ("abcdef" typed fast became "ab-cf").
// The behavior applies the mask while the Text change is handled, so these tests assert the masked text before the UI thread runs
// anything else.
public partial class MaskedBehaviorTests
{
	static void SetPlatformText(PlatformView platformView, string text) => ((UITextField)platformView).Text = text;

	static string? GetPlatformText(PlatformView platformView) => ((UITextField)platformView).Text;

	static int GetCaretPosition(UITextField textField) => textField.SelectedTextRange is UITextRange selectedTextRange ? (int)textField.GetOffsetFromPosition(textField.BeginningOfDocument, selectedTextRange.Start) : -1;

	// UITextInput.InsertText inserts at the caret and raises EditingChanged, as a keystroke of the keyboard does.
	[Fact]
	public async Task TextTypedIntoTheTextFieldIsMaskedBeforeTheNextKeystroke()
	{
		SetupBuilder();
		var entry = CreateEntryWithMask();
		(string Keystroke, string MaskedText)[] keystrokes = [("a", "a"), ("b", "ab"), ("c", "ab-c"), ("d", "ab-cd"), ("e", "ab-cd-e"), ("f", "ab-cd-ef")];

		await AttachAndRun(entry, async handler =>
		{
			await entry.OnLoadedAsync();
			var textField = Assert.IsType<UITextField>(handler.PlatformView, exactMatch: false);
			Assert.True(textField.BecomeFirstResponder(), "The text field did not become the first responder.");

			try
			{
				foreach (var (keystroke, maskedText) in keystrokes)
				{
					textField.InsertText(keystroke);

					Assert.Equal(maskedText, textField.Text);
					Assert.Equal(maskedText, entry.Text);
				}
			}
			finally
			{
				textField.ResignFirstResponder();
			}
		});
	}

	// The format characters at the end of the mask come with the last character typed, and backspace must delete them instead of the
	// behavior adding them back.
	[Fact]
	public async Task TrailingFormatCharactersAreAddedByTheLastKeystrokeAndDeletedByBackspace()
	{
		SetupBuilder();
		var entry = CreateEntryWithMask("XX-XX-XX\"");

		await AttachAndRun(entry, async handler =>
		{
			await entry.OnLoadedAsync();
			var textField = Assert.IsType<UITextField>(handler.PlatformView, exactMatch: false);
			Assert.True(textField.BecomeFirstResponder(), "The text field did not become the first responder.");

			try
			{
				foreach (var keystroke in "abcdef")
				{
					textField.InsertText(keystroke.ToString());
				}

				Assert.Equal("ab-cd-ef\"", textField.Text);
				Assert.Equal("ab-cd-ef\"", entry.Text);

				textField.DeleteBackward();

				Assert.Equal("ab-cd-ef", textField.Text);
				Assert.Equal("ab-cd-ef", entry.Text);

				textField.DeleteBackward();

				Assert.Equal("ab-cd-e", textField.Text);
				Assert.Equal("ab-cd-e", entry.Text);
			}
			finally
			{
				textField.ResignFirstResponder();
			}
		});
	}

	[Fact]
	public async Task EveryTrailingFormatCharacterIsDeletedByItsOwnBackspace()
	{
		SetupBuilder();
		var entry = CreateEntryWithMask("XX\")");

		await AttachAndRun(entry, async handler =>
		{
			await entry.OnLoadedAsync();
			var textField = Assert.IsType<UITextField>(handler.PlatformView, exactMatch: false);
			Assert.True(textField.BecomeFirstResponder(), "The text field did not become the first responder.");

			try
			{
				textField.InsertText("a");
				textField.InsertText("b");
				Assert.Equal("ab\")", textField.Text);
				Assert.Equal("ab\")", entry.Text);

				textField.DeleteBackward();
				Assert.Equal("ab\"", textField.Text);
				Assert.Equal("ab\"", entry.Text);

				textField.DeleteBackward();
				Assert.Equal("ab", textField.Text);
				Assert.Equal("ab", entry.Text);
			}
			finally
			{
				textField.ResignFirstResponder();
			}
		});
	}

	// .NET MAUI moves the caret by the whole change in length, so the trailing format characters must stay in place when a character in the middle is deleted.
	[Theory]
	[InlineData("XXX km", 'X', "123", "123 km", 2, "13 km", "5", "153 km")]
	[InlineData("E 000° 00' 00\"", '0', "1802530", "E 180° 25' 30\"", 9, "E 180° 23' 0\"", "4", "E 180° 24' 30\"")]
	public async Task ACharacterRetypedInTheMiddleOfAFullTextReplacesTheDeletedCharacter(string entryMask, char unmaskedCharacter, string typedText, string fullText, int caretPosition, string textAfterBackspace, string retypedCharacter, string fixedText)
	{
		SetupBuilder();
		var entry = CreateEntryWithMask(entryMask, unmaskedCharacter);

		await AttachAndRun(entry, async handler =>
		{
			await entry.OnLoadedAsync();
			var textField = Assert.IsType<UITextField>(handler.PlatformView, exactMatch: false);
			Assert.True(textField.BecomeFirstResponder(), "The text field did not become the first responder.");

			try
			{
				foreach (var keystroke in typedText)
				{
					textField.InsertText(keystroke.ToString());
				}

				Assert.Equal(fullText, textField.Text);
				Assert.Equal(fullText, entry.Text);

				var caret = textField.GetPosition(textField.BeginningOfDocument, caretPosition);
				Assert.NotNull(caret);
				textField.SelectedTextRange = textField.GetTextRange(caret, caret);

				textField.DeleteBackward();

				Assert.Equal(textAfterBackspace, textField.Text);
				Assert.Equal(textAfterBackspace, entry.Text);
				Assert.Equal(caretPosition - 1, GetCaretPosition(textField));

				textField.InsertText(retypedCharacter);

				Assert.Equal(fixedText, textField.Text);
				Assert.Equal(fixedText, entry.Text);
			}
			finally
			{
				textField.ResignFirstResponder();
			}
		});
	}

	// MauiTextField raises TextPropertySet when code sets the text, so the behavior's pass is done when the setter returns.
	[Fact]
	public async Task TextSetOnTheTextFieldIsMaskedBeforeTheSetterReturns()
	{
		SetupBuilder();
		var entry = CreateEntryWithMask();

		await AttachAndRun(entry, async handler =>
		{
			await entry.OnLoadedAsync();
			var textField = Assert.IsType<UITextField>(handler.PlatformView, exactMatch: false);

			textField.Text = "abcdefghij";

			Assert.Equal("ab-cd-ef", textField.Text);
			Assert.Equal("ab-cd-ef", entry.Text);
		});
	}
}