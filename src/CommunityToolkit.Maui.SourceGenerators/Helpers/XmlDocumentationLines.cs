using Microsoft.CodeAnalysis.CSharp;

namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

static class XmlDocumentationLines
{
	public static IReadOnlyList<string> FindAttributeLines(string documentation)
	{
		var attributeLines = new List<string>();
		Rewrite(documentation, line =>
		{
			attributeLines.Add(line);
			return line;
		}, prefixCommentlessLines: false);
		return attributeLines;
	}

	public static string? Prefix(string? documentation, Func<string, string> rewriteAttributeLine) => Rewrite(documentation, rewriteAttributeLine, prefixCommentlessLines: true);

	// A line without the comment prefix is code to the compiler (CS1519 in the .g.cs). Attribute and directive lines compiled in 17.0.0, and block comment lines need no prefix, so none of the three gets one; an attribute line only gets its names qualified.
	static string? Rewrite(string? documentation, Func<string, string> rewriteAttributeLine, bool prefixCommentlessLines)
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
				var rewrittenAttributeList = rewriteAttributeLine(attributeListText);
				if (lastLineIndex == i || rewrittenAttributeList.Length is not 0)
				{
					rewrittenLines.Add(rewrittenAttributeList);
				}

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

	// A list that never closes keeps only its first line as the attribute, as before.
	static int FindLastLineOfAttributeList(string[] lines, int firstLineIndex)
	{
		var openBrackets = 0;
		var text = string.Empty;
		for (var i = firstLineIndex; i < lines.Length; i++)
		{
			text = i == firstLineIndex ? lines[i] : $"{text}\n{lines[i]}";
			openBrackets = CountOpenBrackets(text);
			if (openBrackets <= 0)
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