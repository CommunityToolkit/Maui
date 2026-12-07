using Android.Speech;
using CommunityToolkit.Maui.Media;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Storage;

namespace CommunityToolkit.Maui.DeviceTests;

// Runs before the PermanentAndroidGrants collection, which grants RECORD_AUDIO for good.
[Category(TestCategory.SpeechToTextFromStream)]
[Collection(TestCollections.DisableParallelization)]
public sealed partial class SpeechToTextFromStreamPermissionTests : CommunityToolkitHandlerTestBase
{
	[Fact]
	public async Task RecognizeAsyncFailsWithPermissionExceptionWithoutRecordAudio()
	{
		SetupBuilder();
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(33), "File recognition needs Android 13.");
		Skip.IfNot(SpeechRecognizer.IsRecognitionAvailable(Android.App.Application.Context), "Needs a speech recognition service on the device.");
		Skip.If(AndroidRuntimePermissions.IsGranted(Android.Manifest.Permission.RecordAudio), "RECORD_AUDIO is already granted.");
		using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(2));
		await using var stream = await FileSystem.OpenAppPackageFileAsync("speech/short-speech-16k-mono.wav");

		var result = await SpeechToText.Default.RecognizeAsync(stream, new SpeechToTextOptions { Culture = new System.Globalization.CultureInfo("en-US") }, cancellation.Token);

		Assert.False(result.IsSuccessful);
		Assert.IsType<PermissionException>(result.Exception);
	}
}