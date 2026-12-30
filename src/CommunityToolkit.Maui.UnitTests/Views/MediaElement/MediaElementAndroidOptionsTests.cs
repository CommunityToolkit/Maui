using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using FluentAssertions;
using Microsoft.Maui.Handlers;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class MediaElementAndroidOptionsTests : BaseViewTest
{
	// XAML compiles these values only through their bindable properties: the properties are init-only, and XAML sets them after construction (#3613)
	[Fact]
	public void XamlSetsTheAndroidOptions()
	{
		// Act
		var page = new MediaElementAndroidOptionsPage();

		// Assert
		page.AttributesMediaElement.AndroidViewType.Should().Be(AndroidViewType.TextureView);
		page.AttributesMediaElement.IsAndroidForegroundServiceEnabled.Should().BeTrue();
		page.StyledMediaElement.AndroidViewType.Should().Be(AndroidViewType.TextureView);
		page.StyledMediaElement.IsAndroidForegroundServiceEnabled.Should().BeTrue();
	}

	[Fact]
	public void AndroidViewTypeSetBeforeTheHandlerExists_IsUsedByTheHandler()
	{
		// Arrange
		var mediaElement = new MediaElement { AndroidViewType = AndroidViewType.TextureView };

		// Act
		var handler = ConnectNewHandler(mediaElement);

		// Assert
		handler.AndroidViewType.Should().Be(AndroidViewType.TextureView);
	}

	[Fact]
	public void IsAndroidForegroundServiceEnabledSetBeforeTheHandlerExists_IsUsedByTheHandler()
	{
		// Arrange
		var mediaElement = new MediaElement { IsAndroidForegroundServiceEnabled = true };

		// Act
		var handler = ConnectNewHandler(mediaElement);

		// Assert
		handler.IsAndroidForegroundServiceEnabled.Should().BeTrue();
	}

	[Fact]
	public void AndroidViewTypeSetWhileAHandlerExists_IsUsedByTheNextHandler()
	{
		// Arrange
		var mediaElement = new MediaElement();
		var firstHandler = ConnectNewHandler(mediaElement);

		// Act
		mediaElement.SetValue(MediaElement.AndroidViewTypeProperty, AndroidViewType.TextureView);

		// Assert
		mediaElement.Handler.Should().BeSameAs(firstHandler);
		firstHandler.AndroidViewType.Should().Be(AndroidViewType.SurfaceView);

		// Act
		((IElementHandler)firstHandler).DisconnectHandler();
		var nextHandler = ConnectNewHandler(mediaElement);

		// Assert
		nextHandler.AndroidViewType.Should().Be(AndroidViewType.TextureView);
	}

	[Fact]
	public void IsAndroidForegroundServiceEnabledSetWhileAHandlerExists_IsUsedByTheNextHandler()
	{
		// Arrange
		var mediaElement = new MediaElement();
		var firstHandler = ConnectNewHandler(mediaElement);

		// Act
		mediaElement.SetValue(MediaElement.IsAndroidForegroundServiceEnabledProperty, true);

		// Assert
		mediaElement.Handler.Should().BeSameAs(firstHandler);
		firstHandler.IsAndroidForegroundServiceEnabled.Should().BeFalse();

		// Act
		((IElementHandler)firstHandler).DisconnectHandler();
		var nextHandler = ConnectNewHandler(mediaElement);

		// Assert
		nextHandler.IsAndroidForegroundServiceEnabled.Should().BeTrue();
	}

	static AndroidOptionsHandler ConnectNewHandler(MediaElement mediaElement)
	{
		var handler = new AndroidOptionsHandler();
		mediaElement.Handler = handler;
		return handler;
	}

	// Reads the options when it creates its platform view, as MediaElementHandler does on Android
	sealed class AndroidOptionsHandler() : ViewHandler<MediaElement, object>(new PropertyMapper<MediaElement>())
	{
		public AndroidViewType? AndroidViewType { get; private set; }

		public bool? IsAndroidForegroundServiceEnabled { get; private set; }

		protected override object CreatePlatformView()
		{
			AndroidViewType = VirtualView.AndroidViewType;
			IsAndroidForegroundServiceEnabled = VirtualView.IsAndroidForegroundServiceEnabled;
			return new object();
		}
	}
}
