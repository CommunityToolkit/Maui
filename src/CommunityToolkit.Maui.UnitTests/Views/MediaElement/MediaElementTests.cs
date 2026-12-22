using System.Runtime.CompilerServices;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class MediaElementTests : BaseViewTest
{
	public MediaElementTests()
	{
		Assert.IsType<IMediaElement>(new MediaElement(), exactMatch: false);
	}

	[Fact]
	public void VerifyDefaults()
	{
		// Arrange
		MediaElement mediaElement = new();

		// Act 

		// Assert
		Assert.Equal(MediaElementDefaults.MediaHeight, mediaElement.MediaHeight);
		Assert.Equal(MediaElementDefaults.Aspect, mediaElement.Aspect);
		Assert.Equal(MediaElementDefaults.CurrentState, mediaElement.CurrentState);
		Assert.Equal(MediaElementDefaults.Duration, mediaElement.Duration);
		Assert.Equal(MediaElementDefaults.MediaWidth, mediaElement.MediaWidth);
		Assert.Equal(MediaElementDefaults.MetadataArtist, mediaElement.MetadataArtist);
		Assert.Equal(MediaElementDefaults.MetadataArtworkUrl, mediaElement.MetadataArtworkUrl);
		Assert.Equal(MediaElementDefaults.Position, mediaElement.Position);
		Assert.Equal(MediaElementDefaults.ShouldAutoPlay, mediaElement.ShouldAutoPlay);
		Assert.Equal(MediaElementDefaults.ShouldKeepScreenOn, mediaElement.ShouldKeepScreenOn);
		Assert.Equal(MediaElementDefaults.ShouldLoopPlayback, mediaElement.ShouldLoopPlayback);
		Assert.Equal(MediaElementDefaults.ShouldMute, mediaElement.ShouldMute);
		Assert.Equal(MediaElementDefaults.ShouldShowPlaybackControls, mediaElement.ShouldShowPlaybackControls);
		Assert.Equal(MediaElementDefaults.Speed, mediaElement.Speed);
		Assert.Equal(MediaElementDefaults.Volume, mediaElement.Volume);
		Assert.Equal(MediaElementDefaults.MetadataTitle, mediaElement.MetadataTitle);
		Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
	}

	// Setting a Source used to start the position timer of the MediaElement, also without a handler: the timer of the dispatcher is a root while it
	// runs, and its tick handler held the MediaElement for the rest of the app's life
	[Fact]
	public void MediaElementWithASourceAndNoHandlerCanBeCollected()
	{
		// Act
		var mediaElementReference = CreateMediaElementWithASource();

		for (var attempt = 0; attempt < 10 && mediaElementReference.IsAlive; attempt++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}

		// Assert
		Assert.False(mediaElementReference.IsAlive);

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference CreateMediaElementWithASource() => new(new MediaElement { Source = MediaSource.FromUri("https://www.example.com/video.mp4") });
	}

	[Fact]
	public void PosterIsNotStringEmptyOrNull()
	{
		MediaElement mediaElement = new();
		mediaElement.MetadataArtworkUrl = "https://www.example.com/image.jpg";
		Assert.False(string.IsNullOrEmpty(mediaElement.MetadataArtworkUrl));
	}

	[Fact]
	public void PosterIsStringEmptyDoesNotThrow()
	{
		MediaElement mediaElement = new();
		mediaElement.MetadataArtworkUrl = string.Empty;
		Assert.True(string.IsNullOrEmpty(mediaElement.MetadataArtworkUrl));
		Assert.True(mediaElement.MetadataArtworkUrl == string.Empty);
	}

	[Fact]
	public void BindingContextPropagation()
	{
		object context = new();
		MediaElement mediaElement = new();
		FileMediaSource mediaSource = new();

		mediaElement.Source = mediaSource;

		mediaElement.BindingContext = context;

		mediaSource.BindingContext.Should().Be(context);
	}

	[Fact]
	public void CorrectDimensionsForVideoTest()
	{
		MediaElement mediaElement = new();
		var mediaSource = MediaSource.FromUri("https://commondatastorage.googleapis.com/gtv-videos-bucket/sample/BigBuckBunny.mp4");

		mediaElement.MediaOpened += (_, _) =>
		{
			mediaElement.MediaWidth.Should().Be(1280);
			mediaElement.MediaHeight.Should().Be(720);
		};

		mediaElement.Source = mediaSource;
	}

	[Fact]
	public void CorrectDimensionsForNullTest()
	{
		object context = new();
		MediaElement mediaElement = new();
		var mediaSource = MediaSource.FromUri("https://commondatastorage.googleapis.com/gtv-videos-bucket/sample/BigBuckBunny.mp4");

		mediaElement.MediaOpened += (_, _) =>
		{
			// We set it to an actual media source first, when the is opened, set the source to null
			if (mediaSource is not null)
			{
				mediaElement.MediaWidth.Should().Be(1280);
				mediaElement.MediaHeight.Should().Be(720);

				mediaElement.Source = null;
				return;
			}

			// When the source is null, the dimensions should be 0
			if (mediaElement.Source is null)
			{
				mediaElement.MediaWidth.Should().Be(0);
				mediaElement.MediaHeight.Should().Be(0);
			}
		};

		// Set the first (actual) media source, which will trigger the above event
		mediaElement.Source = mediaSource;
	}

	[Fact]
	public void MediaElementShouldBeAssignedToIMediaElement()
	{
		new MediaElement().Should().BeAssignableTo<IMediaElement>();
	}

	[Fact]
	public void MediaElementVolumeShouldNotBeMoreThan1()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() =>
		{
			MediaElement mediaElement = new()
			{
				Volume = 1 + Math.Pow(10, -15)
			};
		});
	}

	[Fact]
	public void MediaElementVolumeShouldNotBeLessThan0()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() =>
		{
			MediaElement mediaElement = new()
			{
				Volume = -double.Epsilon
			};
		});
	}

	[Fact]
	public void EnteringFullScreenSetsFullScreenStateAndRaisesFullScreenStateChanged()
	{
		// Arrange
		MediaElement mediaElement = new();
		List<(object? Sender, MediaElementScreenState StateDuringEvent, FullScreenStateChangedEventArgs EventArgs)> raisedEvents = [];
		mediaElement.FullScreenStateChanged += (sender, e) => raisedEvents.Add((sender, mediaElement.FullScreenState, e));

		// Act
		((IMediaElement)mediaElement).ReportFullScreenState(MediaElementScreenState.FullScreen);

		// Assert
		Assert.Equal(MediaElementScreenState.FullScreen, mediaElement.FullScreenState);
		var raisedEvent = Assert.Single(raisedEvents);
		Assert.Same(mediaElement, raisedEvent.Sender);
		Assert.Equal(raisedEvent.EventArgs.NewState, raisedEvent.StateDuringEvent);
		Assert.Equal(MediaElementScreenState.Default, raisedEvent.EventArgs.PreviousState);
		Assert.Equal(MediaElementScreenState.FullScreen, raisedEvent.EventArgs.NewState);
	}

	[Fact]
	public void LeavingFullScreenSetsFullScreenStateBackToDefaultAndRaisesFullScreenStateChanged()
	{
		// Arrange
		MediaElement mediaElement = new();
		List<(object? Sender, MediaElementScreenState StateDuringEvent, FullScreenStateChangedEventArgs EventArgs)> raisedEvents = [];
		((IMediaElement)mediaElement).ReportFullScreenState(MediaElementScreenState.FullScreen);
		mediaElement.FullScreenStateChanged += (sender, e) => raisedEvents.Add((sender, mediaElement.FullScreenState, e));

		// Act
		((IMediaElement)mediaElement).ReportFullScreenState(MediaElementScreenState.Default);

		// Assert
		Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
		var raisedEvent = Assert.Single(raisedEvents);
		Assert.Same(mediaElement, raisedEvent.Sender);
		Assert.Equal(raisedEvent.EventArgs.NewState, raisedEvent.StateDuringEvent);
		Assert.Equal(MediaElementScreenState.FullScreen, raisedEvent.EventArgs.PreviousState);
		Assert.Equal(MediaElementScreenState.Default, raisedEvent.EventArgs.NewState);
	}

	[Theory]
	[InlineData(MediaElementScreenState.Default)]
	[InlineData(MediaElementScreenState.FullScreen)]
	public void FullScreenStateReportedAgainRaisesNoFullScreenStateChanged(MediaElementScreenState reportedState)
	{
		// Arrange
		MediaElement mediaElement = new();
		List<FullScreenStateChangedEventArgs> raisedEvents = [];
		((IMediaElement)mediaElement).ReportFullScreenState(reportedState);
		mediaElement.FullScreenStateChanged += (_, e) => raisedEvents.Add(e);

		// Act
		((IMediaElement)mediaElement).ReportFullScreenState(reportedState);

		// Assert
		Assert.Equal(reportedState, mediaElement.FullScreenState);
		Assert.Empty(raisedEvents);
	}

	[Fact]
	public void FullScreenStateChangeRaisesPropertyChangedForFullScreenState()
	{
		// Arrange
		MediaElement mediaElement = new();
		List<string?> changedProperties = [];
		mediaElement.PropertyChanged += (_, e) => changedProperties.Add(e.PropertyName);

		// Act
		((IMediaElement)mediaElement).ReportFullScreenState(MediaElementScreenState.FullScreen);

		// Assert
		Assert.Contains(nameof(MediaElement.FullScreenState), changedProperties);
	}

	[Fact]
	public void FullScreenStatePropertyNameMatchesTheProperty()
	{
		Assert.Equal(nameof(MediaElement.FullScreenState), MediaElement.FullScreenStateProperty.PropertyName);
	}

	[Fact]
	public void FullScreenStatePropertyIsReadOnly()
	{
		// Arrange
		MediaElement mediaElement = new();
		List<FullScreenStateChangedEventArgs> raisedEvents = [];
		mediaElement.FullScreenStateChanged += (_, e) => raisedEvents.Add(e);

		// Act
		mediaElement.SetValue(MediaElement.FullScreenStateProperty, MediaElementScreenState.FullScreen);

		// Assert
		Assert.True(MediaElement.FullScreenStateProperty.IsReadOnly);
		Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
		Assert.Empty(raisedEvents);
	}
}