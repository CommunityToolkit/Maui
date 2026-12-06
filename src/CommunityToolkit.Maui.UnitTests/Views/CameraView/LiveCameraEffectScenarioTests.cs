using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class LiveCameraEffectScenarioTests : BaseViewTest
{
	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CaptureImage_UsesEffectSettingsFromCaptureStart()
	{
		using var cameraView = new CameraView();
		using var effect = new TestEffect { Intensity = 42 };
		cameraView.Scenario = effect;
		using var source = new MemoryStream();

		ValueTask TakePlatformPicture(CancellationToken token)
		{
			effect.Intensity = 100;
			((ICameraView)cameraView).OnMediaCaptured(source);
			return ValueTask.CompletedTask;
		}

		using var result = await cameraView.CaptureImage(TakePlatformPicture, TestContext.Current.CancellationToken);
		Assert.Equal(42, result.ReadByte());
	}

	sealed class TestEffect : LiveCameraEffectScenario
	{
		public byte Intensity { get; set; }

		public override Stream ApplyPhotoEffect(Stream photo) => new MemoryStream([Intensity]);

		protected internal override Func<Stream, Stream> CreatePhotoEffect()
		{
			var intensity = Intensity;
			return _ => new MemoryStream([intensity]);
		}
	}
}
