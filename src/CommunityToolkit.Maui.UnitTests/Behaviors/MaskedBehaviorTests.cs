using System.ComponentModel;
using CommunityToolkit.Maui.Behaviors;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Behaviors;

public class MaskedBehaviorTests() : BaseBehaviorTest<MaskedBehavior, InputView>(new MaskedBehavior(), new Entry())
{
	[Theory]
	[InlineData(null, null, null)]
	[InlineData(null, "", "")]
	[InlineData("", "", "")]
	[InlineData("", "abc123", "abc123")]
	[InlineData("XX-XX-XXX", null, null)]
	[InlineData("XX-XX-XXX", "ab12cde", "ab-12-cde")]
	[InlineData("XX-XX-XXX", "ab12cdefg", "ab-12-cde")]
	[InlineData("XX/XX/XXXX", "05312021", "05/31/2021")]
	[InlineData("XX/XX/XXXX", "05312021abc", "05/31/2021")]
	[InlineData("XX/XX/XXXX", "05//31/2021", "05/31/2021")]
	[InlineData("(XXX) XXX-XXXX", " (555) 123-4567", "(555) 123-4567")]
	[InlineData("(XXX) XXX-XXXX", "(555)  123-4567", "(555) 123-4567")]
	[InlineData("XXXX XXXX XXXX XXXX", " 4111 1111 1111 1111", "4111 1111 1111 1111")]
	[InlineData("XX-XX-XX", "abcd", "ab-cd")]
	[InlineData("XX-XX-XX\"", "abcdef", "ab-cd-ef\"")]
	[InlineData("XX-XX-XX\"", "abcdefghij", "ab-cd-ef\"")]
	public void ValidMaskTests(string? mask, string? input, string? expectedResult)
	{
		var maskedBehavior = new MaskedBehavior
		{
			Mask = mask
		};

		var entry = new Entry
		{
			Behaviors = { maskedBehavior },
			Text = input
		};

		Assert.Equal(expectedResult, entry.Text);
	}

	[Fact]
	public void TypingAFormatCharacterIntoAFullValueKeepsEveryCharacter()
	{
		var entry = new Entry
		{
			Behaviors = { new MaskedBehavior { Mask = "XXX-XXX-XXXX" } },
			Text = "5551234567"
		};
		Assert.Equal("555-123-4567", entry.Text);

		entry.Text = "555--123-4567";

		Assert.Equal("555-123-4567", entry.Text);
	}

	[Theory]
	[InlineData(null, 'c', null, null)]
	[InlineData(null, 'c', "", "")]
	[InlineData("AA-AA-AAA", 'A', null, null)]
	[InlineData("11-11-111", '1', "ab12cde", "ab-12-cde")]
	[InlineData("@@-@@-@@@", '@', "ab12cdefg", "ab-12-cde")]
	[InlineData("zz/zz/zzzz", 'z', "05312021", "05/31/2021")]
	[InlineData("!!/!!/!!!!", '!', "05312021abc", "05/31/2021")]
	[InlineData("E 000° 00' 00\"", '0', "1800000", "E 180° 00' 00\"")]
	public void ValidMaskWithUniqueUnmaskedCharacterTests(string? mask, char unmaskedCharacter, string? input, string? expectedResult)
	{
		var maskedBehavior = new MaskedBehavior
		{
			Mask = mask,
			UnmaskedCharacter = unmaskedCharacter
		};

		var entry = new Editor
		{
			Behaviors = { maskedBehavior },
			Text = input
		};

		Assert.Equal(expectedResult, entry.Text);
	}

	[Fact]
	public void DeletedTrailingFormatCharactersAreNotAddedBack()
	{
		var entry = new Entry
		{
			Behaviors = { new MaskedBehavior { Mask = "XX-XX-XX\"" } },
			Text = "abcdef"
		};
		Assert.Equal("ab-cd-ef\"", entry.Text);

		entry.Text = "ab-cd-ef";
		Assert.Equal("ab-cd-ef", entry.Text);

		entry.Text = "ab-cd-e";
		Assert.Equal("ab-cd-e", entry.Text);

		entry.Text = "ab-cd-ef";
		Assert.Equal("ab-cd-ef\"", entry.Text);
	}

	[Fact]
	public void TextEnteredAfterTheMaskChangesIsNotMistakenForBackspace()
	{
		var maskedBehavior = new MaskedBehavior { Mask = "XXX" };
		var entry = new Entry
		{
			Behaviors = { maskedBehavior },
			Text = "abc"
		};
		Assert.Equal("abc", entry.Text);

		maskedBehavior.Mask = "XX!";
		entry.Text = "ab";

		Assert.Equal("ab!", entry.Text);
	}

	[Fact]
	public void TextEnteredAfterTheBehaviorMovesToAnotherEntryIsNotMistakenForBackspace()
	{
		var maskedBehavior = new MaskedBehavior { Mask = "XX!" };
		var firstEntry = new Entry
		{
			Behaviors = { maskedBehavior },
			Text = "12"
		};
		Assert.Equal("12!", firstEntry.Text);
		firstEntry.Behaviors.Remove(maskedBehavior);

		var secondEntry = new Entry();
		secondEntry.Behaviors.Add(maskedBehavior);
		secondEntry.Text = "12";

		Assert.Equal("12!", secondEntry.Text);
	}

	[Fact]
	public void HandlingTheSameTextChangeAgainKeepsTheTrailingFormatCharacterDeleted()
	{
		var maskedBehavior = new MaskedBehaviorThatHandlesTheTextChangeAgain { Mask = "XX)" };
		var entry = new Entry
		{
			Behaviors = { maskedBehavior },
			Text = "12"
		};
		Assert.Equal("12)", entry.Text);

		entry.Text = "12";
		Assert.Equal("12", entry.Text);

		maskedBehavior.HandleTheTextChangeAgain(entry);

		Assert.Equal("12", entry.Text);
	}

	[Fact]
	public void BackspaceDeletesEveryTrailingFormatCharacterOneAtATime()
	{
		var entry = new Entry
		{
			Behaviors = { new MaskedBehavior { Mask = "XX\")" } },
			Text = "ab"
		};
		Assert.Equal("ab\")", entry.Text);

		entry.Text = "ab\"";
		Assert.Equal("ab\"", entry.Text);

		entry.Text = "ab";
		Assert.Equal("ab", entry.Text);

		entry.Text = "abc";
		Assert.Equal("ab\")", entry.Text);
	}

	[Fact]
	public void BackspaceDeletesTrailingFormatCharactersThatIncludeASpace()
	{
		var entry = new Entry
		{
			Behaviors = { new MaskedBehavior { Mask = "XXX km" } },
			Text = "123"
		};
		Assert.Equal("123 km", entry.Text);

		entry.Text = "123 k";
		Assert.Equal("123 k", entry.Text);

		entry.Text = "123 ";
		Assert.Equal("123 ", entry.Text);

		entry.Text = "123";
		Assert.Equal("123", entry.Text);
	}

	[Fact]
	public void BackspaceStillDeletesAMiddleSeparatorWithTheCharacterAfterIt()
	{
		var entry = new Entry
		{
			Behaviors = { new MaskedBehavior { Mask = "XX-XX-XX" } },
			Text = "abcde"
		};
		Assert.Equal("ab-cd-e", entry.Text);

		entry.Text = "ab-cd-";
		Assert.Equal("ab-cd", entry.Text);
	}

	[Theory]
	[InlineData("XXX km", 'X', "123", "123 km", "13 km", "13 km", "153 km", "153 km")]
	[InlineData("E 000° 00' 00\"", '0', "1802530", "E 180° 25' 30\"", "E 180° 2' 30\"", "E 180° 23' 0\"", "E 180° 243' 0\"", "E 180° 24' 30\"")]
	[InlineData("XX-XX-XX\"", 'X', "abcdef", "ab-cd-ef\"", "ab-c-ef\"", "ab-ce-f\"", "ab-cde-f\"", "ab-cd-ef\"")]
	[InlineData("XX\")", 'X', "ab", "ab\")", "b\")", "b\")", "zb\")", "zb\")")]
	public void DeletingACharacterInTheMiddleOfAFullTextKeepsTheTrailingFormatCharacters(string mask, char unmaskedCharacter, string typedText, string fullText, string textAfterDeletion, string maskedTextAfterDeletion, string textAfterRetyping, string fixedText)
	{
		var entry = new Entry
		{
			Behaviors = { new MaskedBehavior { Mask = mask, UnmaskedCharacter = unmaskedCharacter } }
		};

		entry.Text = typedText;
		Assert.Equal(fullText, entry.Text);

		entry.Text = textAfterDeletion;
		Assert.Equal(maskedTextAfterDeletion, entry.Text);

		entry.Text = textAfterRetyping;
		Assert.Equal(fixedText, entry.Text);
	}

	[Theory]
	[InlineData("XXX km", 'X', "123", "123 km", "9", "9")]
	[InlineData("XX-XX-XX\"", 'X', "abcdef", "ab-cd-ef\"", "zy", "zy")]
	[InlineData("E 000° 00' 00\"", '0', "1802530", "E 180° 25' 30\"", "4", "E 4")]
	public void TextWithoutTheTrailingFormatCharactersReplacingAFullTextGetsNoTrailingFormatCharacters(string mask, char unmaskedCharacter, string typedText, string fullText, string replacingText, string expectedText)
	{
		var entry = new Entry
		{
			Behaviors = { new MaskedBehavior { Mask = mask, UnmaskedCharacter = unmaskedCharacter } }
		};

		entry.Text = typedText;
		Assert.Equal(fullText, entry.Text);

		entry.Text = replacingText;
		Assert.Equal(expectedText, entry.Text);
	}

	[Fact]
	public void PastingFormattedTextShorterThanTheMaskIntoAnEmptyEntryAddsNoTrailingFormatCharacters()
	{
		var entry = new Entry
		{
			Behaviors = { new MaskedBehavior { Mask = "XXX km" } }
		};

		entry.Text = "12 km";

		Assert.Equal("12", entry.Text);
	}

	[Fact]
	public void BackspaceDeletesTrailingFormatCharactersKeptByADeletionInTheMiddleOneAtATime()
	{
		var entry = new Entry
		{
			Behaviors = { new MaskedBehavior { Mask = "XX\")" } },
			Text = "ab"
		};
		Assert.Equal("ab\")", entry.Text);

		entry.Text = "a\")";
		Assert.Equal("a\")", entry.Text);

		entry.Text = "a\"";
		Assert.Equal("a\"", entry.Text);

		entry.Text = "a";
		Assert.Equal("a", entry.Text);
	}

	[Fact]
	public void DeletingEveryTypedCharacterDoesNotLeaveOnlyTheTrailingFormatCharacters()
	{
		var entry = new Entry
		{
			Behaviors = { new MaskedBehavior { Mask = "XXX km" } },
			Text = "123"
		};
		Assert.Equal("123 km", entry.Text);

		entry.Text = " km";

		Assert.Equal(string.Empty, entry.Text);
	}

	[Fact]
	public void BackspaceDeletesTheTrailingFormatCharacterAfterTheBehaviorIsAddedAgain()
	{
		var maskedBehavior = new MaskedBehavior { Mask = "XX-XX-XX\"" };
		var entry = new Entry
		{
			Behaviors = { maskedBehavior },
			Text = "abcdef"
		};
		Assert.Equal("ab-cd-ef\"", entry.Text);

		entry.Behaviors.Remove(maskedBehavior);
		entry.Behaviors.Add(maskedBehavior);
		entry.Text = "ab-cd-ef";

		Assert.Equal("ab-cd-ef", entry.Text);
	}

	[Fact]
	public void BackspaceDeletesTheTrailingFormatCharacterOfTextMaskedByAnEarlierBehavior()
	{
		var firstBehavior = new MaskedBehavior { Mask = "XXX km" };
		var entry = new Entry
		{
			Behaviors = { firstBehavior },
			Text = "123"
		};
		Assert.Equal("123 km", entry.Text);

		entry.Behaviors.Remove(firstBehavior);
		entry.Behaviors.Add(new MaskedBehavior { Mask = "XXX km" });
		entry.Text = "123 k";

		Assert.Equal("123 k", entry.Text);
	}

	[Fact]
	public void UnmaskedTextFromBeforeTheBehaviorIsMaskedByTheFirstBackspace()
	{
		var entry = new Entry { Text = "12345678" };
		entry.Behaviors.Add(new MaskedBehavior { Mask = "XXX km" });
		entry.Text = "1234567";

		Assert.Equal("123 km", entry.Text);
	}

	[Fact]
	public void TextMaskedForAnotherMaskIsMaskedAgainByTheFirstBackspace()
	{
		var firstBehavior = new MaskedBehavior { Mask = "XXX km" };
		var entry = new Entry { Behaviors = { firstBehavior }, Text = "123" };
		entry.Behaviors.Remove(firstBehavior);
		entry.Behaviors.Add(new MaskedBehavior { Mask = "XXX mi" });
		entry.Text = "123 k";

		Assert.Equal("123 mi", entry.Text);
	}

	[Fact]
	public void AttachedToInvalidElementTest()
	{
		IReadOnlyList<VisualElement> invalidVisualElements =
		[
			new Button(),
			new Label(),
			new ProgressBar(),
			new MockVisualElement(),
			new MockView()
		];

		foreach (var invalidVisualElement in invalidVisualElements)
		{
			Assert.Throws<InvalidOperationException>(() => invalidVisualElement.Behaviors.Add(new MaskedBehavior()));
		}
	}

	[Fact]
	public void AttachedToRemovedFromValidElementTest()
	{
		var entry = new Entry();
		var editor = new Editor();

		var entryMaskedBehavior = new MaskedBehavior();
		var editorMaskedBehavior = new MaskedBehavior();

		entry.Invoking(x => x.Behaviors.Add(entryMaskedBehavior)).Should().NotThrow<InvalidOperationException>();
		editor.Invoking(x => x.Behaviors.Add(editorMaskedBehavior)).Should().NotThrow<InvalidOperationException>();

		Assert.Single(entry.Behaviors.OfType<MaskedBehavior>());
		Assert.Single(editor.Behaviors.OfType<MaskedBehavior>());

		entry.Invoking(x => x.Behaviors.Remove(entryMaskedBehavior)).Should().NotThrow<InvalidOperationException>();
		editor.Invoking(x => x.Behaviors.Remove(editorMaskedBehavior)).Should().NotThrow<InvalidOperationException>();

		Assert.Empty(entry.Behaviors);
		Assert.Empty(editor.Behaviors);
	}
}

sealed class MaskedBehaviorThatHandlesTheTextChangeAgain : MaskedBehavior
{
	public void HandleTheTextChangeAgain(InputView inputView) => OnViewPropertyChanged(inputView, new PropertyChangedEventArgs(nameof(InputView.Text)));
}