using System.Globalization;
using CommunityToolkit.Maui.Media;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Essentials;

public class SpeechToTextDefaultRecognizeAsyncTests : BaseTest
{
	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task RecognizeAsyncOfAnImplementationWrittenBeforeItExistedFailsWithNotSupportedException()
	{
		ISpeechToText speechToText = new SpeechToTextWithoutRecognizeAsync();
		using var stream = new MemoryStream();

		var result = await speechToText.RecognizeAsync(stream, new SpeechToTextOptions { Culture = CultureInfo.InvariantCulture }, TestContext.Current.CancellationToken);

		result.IsSuccessful.Should().BeFalse();
		result.Exception.Should().BeOfType<NotSupportedException>().Which.Message.Should().Contain(nameof(SpeechToTextWithoutRecognizeAsync));
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task RecognizeAsyncOfAnImplementationWrittenBeforeItExistedIsCanceledForACanceledToken()
	{
		ISpeechToText speechToText = new SpeechToTextWithoutRecognizeAsync();
		using var stream = new MemoryStream();
		using var canceledTokenSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		await canceledTokenSource.CancelAsync();

		var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => speechToText.RecognizeAsync(stream, new SpeechToTextOptions { Culture = CultureInfo.InvariantCulture }, canceledTokenSource.Token));

		exception.CancellationToken.Should().Be(canceledTokenSource.Token);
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