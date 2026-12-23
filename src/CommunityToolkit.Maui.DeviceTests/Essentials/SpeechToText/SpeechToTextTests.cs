using System.Globalization;
using CommunityToolkit.Maui.Media;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.SpeechToText)]
[Collection(TestCollections.DisableParallelization)]
public sealed partial class SpeechToTextTests : SpeechImplementationTestsBase
{
	protected override ISpeechToText CreateImplementation() => new SpeechToTextImplementation();

	protected override bool IsOffline => false;

	// On net the same API resolves to a stub that throws NotSupportedException.
	[Fact]
	public async Task StaticDefaultIsThePlatformImplementation()
	{
		SetupBuilder();

		Assert.IsType<SpeechToTextImplementation>(SpeechToText.Default);
		Assert.Equal(SpeechToTextState.Stopped, SpeechToText.Default.CurrentState);

		await InvokeOnMainThreadAsync(() => SpeechToText.StopListenAsync());
	}

#if !WINDOWS
	// Android and Apple pass the token to the platform stop, which checks it first. Windows has its own test: it swallows the token.
	[Fact]
	public Task StopListenAsyncThrowsWhenTokenIsAlreadyCancelled() => AssertStopListenAsyncThrowsWhenTokenIsAlreadyCancelled();
#endif

	[Fact]
	public async Task RecognizeAsyncOfAnImplementationWrittenBeforeItExistedFailsWithNotSupportedException()
	{
		ISpeechToText speechToText = new SpeechToTextWithoutRecognizeAsync();
		using var stream = new MemoryStream();

		var result = await speechToText.RecognizeAsync(stream, new SpeechToTextOptions { Culture = CultureInfo.InvariantCulture });

		Assert.False(result.IsSuccessful);
		var exception = Assert.IsType<NotSupportedException>(result.Exception);
		Assert.Contains(nameof(SpeechToTextWithoutRecognizeAsync), exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void RecognizeAsyncOfAnImplementationWrittenBeforeItExistedThrowsArgumentNullExceptionAtTheCall()
	{
		ISpeechToText speechToText = new SpeechToTextWithoutRecognizeAsync();
		using var stream = new MemoryStream();

		var streamException = Assert.Throws<ArgumentNullException>(() => { _ = speechToText.RecognizeAsync(null!, new SpeechToTextOptions { Culture = CultureInfo.InvariantCulture }); });
		var optionsException = Assert.Throws<ArgumentNullException>(() => { _ = speechToText.RecognizeAsync(stream, null!); });

		Assert.Equal("stream", streamException.ParamName);
		Assert.Equal("options", optionsException.ParamName);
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