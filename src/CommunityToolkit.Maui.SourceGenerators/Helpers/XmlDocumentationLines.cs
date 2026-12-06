using Microsoft.CodeAnalysis.CSharp;

namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

static class XmlDocumentationLines
{
	static readonly HashSet<string> preprocessorDirectiveKeywords = new(StringComparer.Ordinal)
	{
		"if", "elif", "else", "endif", "define", "undef", "region", "endregion", "pragma", "nullable", "warning", "error", "line"
	};

	public static IReadOnlyList<string> FindAttributeLists(string documentation)
	{
		var attributeLists = new List<string>();
		Rewrite(documentation, attributeList =>
		{
			attributeLists.Add(attributeList);
			return attributeList;
		}, prefixCommentlessLines: false);
		return attributeLists;
	}

	public static string? Prefix(string? documentation, Func<string, string> rewriteAttributeList) => Rewrite(documentation, rewriteAttributeList, prefixCommentlessLines: true);

	// A line without the comment prefix is code to the compiler (CS1519 in the .g.cs). Attribute lists, preprocessor directives and block comment lines compiled in 17.0.0 and need no prefix; an attribute list only gets its names qualified. Prose such as "[0, 1]." or "#1 is the best." is not code, so it gets the prefix.
	static string? Rewrite(string? documentation, Func<string, string> rewriteAttributeList, bool prefixCommentlessLines)
	{
		if (documentation is null)
		{
			return null;
		}

		var lines = documentation
			.Replace("\r\n", "\n")
			.Replace('\r', '\n')
			.Replace('\u0085', '\n')
			.Replace('\u2028', '\n')
			.Replace('\u2029', '\n')
			.Split('\n');
		var rewrittenLines = new List<string>(lines.Length);
		var isInsideBlockComment = false;
		for (var i = 0; i < lines.Length; i++)
		{
			var trimmedLine = lines[i].Trim();
			if (isInsideBlockComment)
			{
				isInsideBlockComment = !trimmedLine.Contains("*/", StringComparison.Ordinal);
				rewrittenLines.Add(lines[i]);
				continue;
			}

			if (trimmedLine.StartsWith("/*", StringComparison.Ordinal))
			{
				isInsideBlockComment = !trimmedLine.Contains("*/", StringComparison.Ordinal);
				rewrittenLines.Add(lines[i]);
			}
			else if (IsAttributeListStart(trimmedLine))
			{
				var lastLineIndex = FindLastLineOfAttributeList(lines, i);
				var attributeListText = string.Join("\n", lines, i, lastLineIndex - i + 1);
				var rewrittenAttributeList = rewriteAttributeList(attributeListText);
				rewrittenLines.Add(rewrittenAttributeList);
				i = lastLineIndex;
			}
			else if (prefixCommentlessLines && trimmedLine.Length is not 0 && !trimmedLine.StartsWith("//", StringComparison.Ordinal) && !IsPreprocessorDirective(trimmedLine))
			{
				rewrittenLines.Add($"/// {trimmedLine}");
			}
			else
			{
				rewrittenLines.Add(lines[i]);
			}
		}

		return string.Join("\n", rewrittenLines);
	}

	// A '[' that is followed by a digit or punctuation can only be prose; a bare '[' starts a list that continues on the next line.
	static bool IsAttributeListStart(string trimmedLine)
	{
		if (!trimmedLine.StartsWith("[", StringComparison.Ordinal))
		{
			return false;
		}

		var textAfterBracket = trimmedLine[1..].TrimStart();
		return textAfterBracket.Length is 0 || textAfterBracket[0] is '@' || SyntaxFacts.IsIdentifierStartCharacter(textAfterBracket[0]);
	}

	// "#1 is the highest rank." is prose; only a real directive keyword after '#' may stay without the prefix.
	static bool IsPreprocessorDirective(string trimmedLine)
	{
		if (!trimmedLine.StartsWith("#", StringComparison.Ordinal))
		{
			return false;
		}

		var textAfterHash = trimmedLine[1..].TrimStart();
		var keywordLength = 0;
		while (keywordLength < textAfterHash.Length && textAfterHash[keywordLength] is >= 'a' and <= 'z')
		{
			keywordLength++;
		}

		return preprocessorDirectiveKeywords.Contains(textAfterHash[..keywordLength]);
	}

	// An unclosed list is not C#, so only its first line is treated as the attribute and the text after it stays documentation.
	static int FindLastLineOfAttributeList(string[] lines, int firstLineIndex)
	{
		for (var i = firstLineIndex; i < lines.Length; i++)
		{
			if (CountOpenBrackets(string.Join("\n", lines, firstLineIndex, i - firstLineIndex + 1)) <= 0)
			{
				return i;
			}
		}

		return firstLineIndex;
	}

	static int CountOpenBrackets(string text)
	{
		var openBrackets = 0;
		foreach (var token in SyntaxFactory.ParseTokens(text))
		{
			if (token.Kind() is SyntaxKind.OpenBracketToken)
			{
				openBrackets++;
			}
			else if (token.Kind() is SyntaxKind.CloseBracketToken)
			{
				openBrackets--;
			}
		}

		return openBrackets;
	}
}