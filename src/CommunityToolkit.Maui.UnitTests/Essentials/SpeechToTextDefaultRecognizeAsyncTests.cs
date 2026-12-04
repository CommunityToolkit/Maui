using System.Globalization;
using CommunityToolkit.Maui.Media;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Essentials;

public class SpeechToTextDefaultRecognizeAsyncTests : BaseTest
{
	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task RecognizeAsyncOfAnImplementationWrittenBeforeItExistedFaultsWithNotSupportedException()
	{
		ISpeechToText speechToText = new SpeechToTextWithoutRecognizeAsync();
		using var stream = new MemoryStream();

		var recognizeTask = speechToText.RecognizeAsync(stream, new SpeechToTextOptions { Culture = CultureInfo.InvariantCulture }, TestContext.Current.CancellationToken);

		var exception = await Assert.ThrowsAsync<NotSupportedException>(() => recognizeTask);
		exception.Message.Should().Contain(nameof(SpeechToTextWithoutRecognizeAsync));
	}

	[Fact]
	public void RecognizeAsyncOfAnImplementationWrittenBeforeItExistedThrowsArgumentNullExceptionAtTheCall()
	{
		ISpeechToText speechToText = new SpeechToTextWithoutRecognizeAsync();
		using var stream = new MemoryStream();

		Action recognizeNullStream = () => speechToText.RecognizeAsync(null!, new SpeechToTextOptions { Culture = CultureInfo.InvariantCulture }, TestContext.Current.CancellationToken);
		Action recognizeNullOptions = () => speechToText.RecognizeAsync(stream, null!, TestContext.Current.CancellationToken);

		recognizeNullStream.Should().ThrowExactly<ArgumentNullException>().WithParameterName("stream");
		recognizeNullOptions.Should().ThrowExactly<ArgumentNullException>().WithParameterName("options");
	}

	sealed class SpeechToTextWithoutRecognizeAsync : ISpeechToText
	{
		public event EventHandler<SpeechToTextRecognitionResultUpdatedEventArgs> RecognitionResultUpdated { add { } remove { } }
		public event EventHandler<SpeechToTextRecognitionResultCompletedEventArgs> RecognitionResultCompleted { add { } remove { } }
		public event EventHandler<SpeechToTextStateChangedEventArgs> StateChanged { add { } remove { } }

		public SpeechToTextState CurrentState => SpeechToTextState.Stopped;

		public Task StartListenAsync(SpeechToTextOptions options, CancellationToken cancellationToken = default) => Task.CompletedTask;

		public Task StopListenAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

		public Task<bool> RequestPermissions(CancellationToken cancellationToken = default) => Task.FromResult(true);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}