namespace CommunityToolkit.Maui.Media;

/// <summary>
/// The transcript of one recognition of an audio file on iOS and Mac Catalyst.
/// </summary>
// On-device recognition on iOS 17 and 18 finishes the speech between pauses as separate utterances, starts each new one from empty text and ends with an empty final result, so the finished utterances are kept here
sealed class SpeechUtteranceTranscript
{
	readonly List<FinishedUtterance> finishedUtterances = [];
	string finishedUtterancesText = string.Empty;
	string currentUtteranceText = string.Empty;

	public string Text => SpeechTranscriptJoiner.AppendTranscript(finishedUtterancesText, currentUtteranceText);

	public void AddPartialResult(string text) => currentUtteranceText = text;

	public void AddFinishedUtterance(string text, TimeSpan start, TimeSpan duration)
	{
		var end = start + duration;

		// A result that covers the audio of a finished utterance again, such as a repeated or a cumulative result, replaces it instead of adding its words twice
		finishedUtterances.RemoveAll(utterance => utterance.Start < end && start < utterance.End);
		finishedUtterances.Add(new FinishedUtterance(start, end, text));

		finishedUtterancesText = finishedUtterances.Aggregate(string.Empty, static (transcript, utterance) => SpeechTranscriptJoiner.AppendTranscript(transcript, utterance.Text));
		currentUtteranceText = string.Empty;
	}

	// An empty final result must not erase partial text that no finished utterance kept, for a recognizer that ends without finishing its last utterance
	public void AddFinalResult(string text)
	{
		if (!string.IsNullOrWhiteSpace(text))
		{
			currentUtteranceText = text;
		}
	}

	readonly record struct FinishedUtterance(TimeSpan Start, TimeSpan End, string Text);
}