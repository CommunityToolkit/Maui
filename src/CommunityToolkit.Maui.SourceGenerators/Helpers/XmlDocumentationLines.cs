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
		var isInsideBlockComment = false;
		for (var i = 0; i < lines.Length; i++)
		{
			var trimmedLine = lines[i].Trim();
			if (isInsideBlockComment)
			{
				isInsideBlockComment = !trimmedLine.Contains("*/", StringComparison.Ordinal);
				continue;
			}

			if (trimmedLine.StartsWith("/*", StringComparison.Ordinal))
			{
				isInsideBlockComment = !trimmedLine.Contains("*/", StringComparison.Ordinal);
				continue;
			}

			if (trimmedLine.StartsWith("[", StringComparison.Ordinal))
			{
				lines[i] = rewriteAttributeLine(lines[i]);
			}
			else if (prefixCommentlessLines && trimmedLine.Length is not 0 && !trimmedLine.StartsWith("//", StringComparison.Ordinal) && trimmedLine[0] is not '#')
			{
				lines[i] = $"/// {trimmedLine}";
			}
		}

		return string.Join("\n", lines);
	}
}