using CommunityToolkit.Maui.Core;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class CameraExceptionTests
{
	[Fact]
	public void CameraExceptionKeepsItsInnerException()
	{
		var inner = new InvalidOperationException("inner");

		var withInner = new CameraException("message", inner);
		var withoutInner = new CameraException("message");

		Assert.Equal("message", withInner.Message);
		Assert.Same(inner, withInner.InnerException);
		Assert.Null(withoutInner.InnerException);
	}

	[Fact]
	public void CameraScenarioExceptionRequiresAScenarioAndKeepsItsDetails()
	{
		var scenario = new TestScenario();
		var inner = new InvalidOperationException("inner");

		Assert.Throws<ArgumentNullException>(() => new CameraScenarioException("message", null!, inner));
		var exception = new CameraScenarioException("message", scenario, inner);

		Assert.Same(scenario, exception.Scenario);
		Assert.Same(inner, exception.InnerException);
		Assert.IsType<CameraException>(exception, exactMatch: false);
	}

	[Fact]
	public void CameraPhotoRejectsInvalidArguments()
	{
		using var readable = new MemoryStream([1]);
		var unreadable = new MemoryStream();
		unreadable.Dispose();

		Assert.Throws<ArgumentNullException>(() => new CameraPhoto(null!, "image/jpeg"));
		Assert.Throws<ArgumentException>(() => new CameraPhoto(unreadable, "image/jpeg"));
		Assert.Throws<ArgumentNullException>(() => new CameraPhoto(readable, null!));
		Assert.Throws<ArgumentException>(() => new CameraPhoto(readable, string.Empty));
		Assert.Throws<ArgumentException>(() => new CameraPhoto(readable, "  "));
	}

	[Fact]
	public void CameraPhotoExposesItsStreamAndContentType()
	{
		using var stream = new MemoryStream([1]);

		var photo = new CameraPhoto(stream, "image/jpeg");

		Assert.Same(stream, photo.Stream);
		Assert.Equal("image/jpeg", photo.ContentType);
	}

	sealed class TestScenario : PlatformCameraScenario;
}
