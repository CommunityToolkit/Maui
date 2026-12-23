using System.Globalization;
using CommunityToolkit.Maui.Media;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.OfflineSpeechToText)]
[Collection(TestCollections.DisableParallelization)]
public sealed class OfflineSpeechToTextBuiltInComInteropTests : CommunityToolkitHandlerTestBase
{
	const string builtInComInteropSwitchName = "System.Runtime.InteropServices.BuiltInComInterop.IsSupported";

	// Runs only where BuiltInComInteropSupport is false (the trimmed default); skips elsewhere because System.Speech works there.
	[Fact]
	public async Task StartListenAsyncThrowsNotSupportedExceptionNamingBuiltInComInteropSupportWhenBuiltInComInteropIsDisabled()
	{
		Skip.If(!AppContext.TryGetSwitch(builtInComInteropSwitchName, out var isBuiltInComInteropSupported) || isBuiltInComInteropSupported, "Built-in COM interop is enabled in this build, so System.Speech works.");
		SetupBuilder();
		var speech = new OfflineSpeechToTextImplementation();
		var options = new SpeechToTextOptions { Culture = new CultureInfo("en-US") };

		var exception = await Record.ExceptionAsync(() => InvokeOnMainThreadAsync(() => speech.StartListenAsync(options)));

		var notSupportedException = Assert.IsType<NotSupportedException>(exception);
		Assert.Contains("BuiltInComInteropSupport", notSupportedException.Message, StringComparison.Ordinal);
		Assert.Equal(SpeechToTextState.Stopped, speech.CurrentState);

		await speech.DisposeAsync();
	}

	// Runs only where BuiltInComInteropSupport is false (the trimmed default); skips elsewhere because System.Speech works there.
	[Fact]
	public async Task RecognizeAsyncFailsWithNotSupportedExceptionNamingBuiltInComInteropSupportWhenBuiltInComInteropIsDisabled()
	{
		Skip.If(!AppContext.TryGetSwitch(builtInComInteropSwitchName, out var isBuiltInComInteropSupported) || isBuiltInComInteropSupported, "Built-in COM interop is enabled in this build, so System.Speech works.");
		SetupBuilder();

		await AssertRecognizeAsyncFailsNamingBuiltInComInteropSupportAsync();
	}

	[Fact]
	public async Task RecognizeAsyncFailsWithNotSupportedExceptionWhenBuiltInComInteropIsSwitchedOffAtRunTime()
	{
		var hadSwitch = AppContext.TryGetSwitch(builtInComInteropSwitchName, out var previousValue);
		AppContext.SetSwitch(builtInComInteropSwitchName, false);
		try
		{
			SetupBuilder();

			await AssertRecognizeAsyncFailsNamingBuiltInComInteropSupportAsync();
		}
		finally
		{
			AppContext.SetSwitch(builtInComInteropSwitchName, hadSwitch ? previousValue : true);
		}
	}

	[Fact]
	public async Task StartListenAsyncThrowsNotSupportedExceptionWhenBuiltInComInteropIsSwitchedOffAtRunTime()
	{
		var hadSwitch = AppContext.TryGetSwitch(builtInComInteropSwitchName, out var previousValue);
		AppContext.SetSwitch(builtInComInteropSwitchName, false);
		try
		{
			SetupBuilder();
			var speech = new OfflineSpeechToTextImplementation();
			var options = new SpeechToTextOptions { Culture = new CultureInfo("en-US") };

			var exception = await Record.ExceptionAsync(() => InvokeOnMainThreadAsync(() => speech.StartListenAsync(options)));

			var notSupportedException = Assert.IsType<NotSupportedException>(exception);
			Assert.Contains("BuiltInComInteropSupport", notSupportedException.Message, StringComparison.Ordinal);
			Assert.Equal(SpeechToTextState.Stopped, speech.CurrentState);
			Assert.Null(SpeechInternals.GetField<object>(speech, "offlineSpeechRecognizer"));

			await speech.DisposeAsync();
		}
		finally
		{
			AppContext.SetSwitch(builtInComInteropSwitchName, hadSwitch ? previousValue : true);
		}
	}

	static async Task AssertRecognizeAsyncFailsNamingBuiltInComInteropSupportAsync()
	{
		using var stream = new MemoryStream();
		var options = new SpeechToTextOptions { Culture = new CultureInfo("en-US") };

		var offlineResult = await OfflineSpeechToText.Default.RecognizeAsync(stream, options);
		var onlineResult = await SpeechToText.Default.RecognizeAsync(stream, options);

		Assert.False(offlineResult.IsSuccessful);
		Assert.False(onlineResult.IsSuccessful);
		var offlineException = Assert.IsType<NotSupportedException>(offlineResult.Exception);
		var onlineException = Assert.IsType<NotSupportedException>(onlineResult.Exception);

		Assert.Contains("BuiltInComInteropSupport", offlineException.Message, StringComparison.Ordinal);
		Assert.Contains("BuiltInComInteropSupport", onlineException.Message, StringComparison.Ordinal);
	}
}