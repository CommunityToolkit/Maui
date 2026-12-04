using Microsoft.CodeAnalysis.CSharp;

namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

static class XmlDocumentationLines
{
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

	// A line without the comment prefix is code to the compiler (CS1519 in the .g.cs). Attribute and directive lines compiled in 17.0.0, and block comment lines need no prefix, so none of the three gets one; an attribute list only gets its names qualified.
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
			else if (trimmedLine.StartsWith("[", StringComparison.Ordinal))
			{
				var lastLineIndex = FindLastLineOfAttributeList(lines, i);
				var attributeListText = string.Join("\n", lines, i, lastLineIndex - i + 1);
				var rewrittenAttributeList = rewriteAttributeList(attributeListText);
				rewrittenLines.Add(rewrittenAttributeList);
				i = lastLineIndex;
			}
			else if (prefixCommentlessLines && trimmedLine.Length is not 0 && !trimmedLine.StartsWith("//", StringComparison.Ordinal) && trimmedLine[0] is not '#')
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