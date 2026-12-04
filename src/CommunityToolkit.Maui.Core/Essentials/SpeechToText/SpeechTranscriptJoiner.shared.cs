namespace CommunityToolkit.Maui.Media;

static class SpeechTranscriptJoiner
{
	// Google's recognition service starts every segment after the first with a space of its own, so a fixed separator would double it
	public static string AppendTranscript(string transcript, string text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return transcript;
		}

		if (string.IsNullOrWhiteSpace(transcript))
		{
			return text.Trim();
		}

		var needsSeparator = !char.IsWhiteSpace(transcript[^1]) && !char.IsWhiteSpace(text[0]);
		return needsSeparator ? $"{transcript} {text}" : transcript + text;
	}
}