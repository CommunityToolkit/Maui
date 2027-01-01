#pragma warning disable CS0618 // These tests pin the obsolete MetadataArtworkUrl, which keeps working
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using CommunityToolkit.Maui.Converters;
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
		Assert.Equal(MediaElementDefaults.MetadataArtworkSource, mediaElement.MetadataArtworkSource);
		Assert.Null(mediaElement.MetadataArtworkSource);
		Assert.Equal(MediaElementDefaults.Position, mediaElement.Position);
		Assert.Equal(MediaElementDefaults.ShouldAutoPlay, mediaElement.ShouldAutoPlay);
		Assert.Equal(MediaElementDefaults.ShouldKeepScreenOn, mediaElement.ShouldKeepScreenOn);
		Assert.Equal(MediaElementDefaults.ShouldLoopPlayback, mediaElement.ShouldLoopPlayback);
		Assert.Equal(MediaElementDefaults.ShouldMute, mediaElement.ShouldMute);
		Assert.Equal(MediaElementDefaults.ShouldShowPlaybackControls, mediaElement.ShouldShowPlaybackControls);
		Assert.Equal(MediaElementDefaults.ShouldAllowPictureInPicture, mediaElement.ShouldAllowPictureInPicture);
		Assert.True(mediaElement.ShouldAllowPictureInPicture);
		Assert.Equal(MediaElementDefaults.Speed, mediaElement.Speed);
		Assert.Equal(MediaElementDefaults.Volume, mediaElement.Volume);
		Assert.Equal(MediaElementDefaults.MetadataTitle, mediaElement.MetadataTitle);
		Assert.Equal(MediaElementDefaults.AudioInterruptionMode, mediaElement.AudioInterruptionMode);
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

	[Theory]
	[InlineData("uri")]
	[InlineData("file")]
	[InlineData("resource")]
	public void MetadataArtworkSourceTakesEachMediaSourceType(string kind)
	{
		// Arrange
		MediaElement mediaElement = new();
		MediaSource artworkSource = kind switch
		{
			"uri" => MediaSource.FromUri("https://www.example.com/image.jpg"),
			"file" => MediaSource.FromFile(Path.Combine(Path.GetTempPath(), "image.jpg")),
			_ => MediaSource.FromResource("image.jpg")
		};

		// Act
		mediaElement.MetadataArtworkSource = artworkSource;

		// Assert
		mediaElement.MetadataArtworkSource.Should().BeSameAs(artworkSource);
	}

	[Theory]
	[InlineData("en-US", "https://www.example.com/image.jpg", typeof(UriMediaSource))]
	[InlineData("tr-TR", "https://www.example.com/image.jpg", typeof(UriMediaSource))]
	[InlineData("az-Latn-AZ", "https://www.example.com/image.jpg", typeof(UriMediaSource))]
	[InlineData("en-US", "FILE", typeof(FileMediaSource))]
	[InlineData("tr-TR", "FILE", typeof(FileMediaSource))]
	[InlineData("az-Latn-AZ", "FILE", typeof(FileMediaSource))]
	[InlineData("en-US", "image.png", typeof(FileMediaSource))]
	[InlineData("tr-TR", "image.png", typeof(FileMediaSource))]
	[InlineData("az-Latn-AZ", "image.png", typeof(FileMediaSource))]
	public void MetadataArtworkSourceConvertsAStringLikeSource(string cultureName, string text, Type expectedSourceType)
	{
		// Arrange
		SetCurrentCulture(cultureName);
		var rootedPath = Path.Combine(Path.GetTempPath(), "image.png");
		var textToConvert = text is "FILE" ? new Uri(rootedPath).AbsoluteUri : text;
		MediaElement mediaElement = new();

		// Act
		mediaElement.MetadataArtworkSource = textToConvert;

		// Assert
		mediaElement.MetadataArtworkSource.Should().BeOfType(expectedSourceType);
	}

	[Fact]
	public void MetadataArtworkSourceAndMetadataArtworkUrlAreIndependent()
	{
		// Act
		MediaElement artworkSourceSet = new() { MetadataArtworkSource = MediaSource.FromUri("https://www.example.com/image.jpg") };
		MediaElement artworkUrlSet = new() { MetadataArtworkUrl = "https://www.example.com/image.jpg" };

		// Assert
		artworkSourceSet.MetadataArtworkUrl.Should().Be(MediaElementDefaults.MetadataArtworkUrl);
		artworkUrlSet.MetadataArtworkSource.Should().BeNull();
	}

	[Fact]
	public void MetadataArtworkSourceGetsTheBindingContext()
	{
		// Arrange
		object context = new();
		MediaElement mediaElement = new();
		FileMediaSource artworkSourceSetBeforeTheContext = new();
		FileMediaSource artworkSourceSetAfterTheContext = new();

		// Act
		mediaElement.MetadataArtworkSource = artworkSourceSetBeforeTheContext;
		mediaElement.BindingContext = context;

		// Assert
		artworkSourceSetBeforeTheContext.BindingContext.Should().Be(context);

		// Act
		mediaElement.MetadataArtworkSource = artworkSourceSetAfterTheContext;

		// Assert
		artworkSourceSetAfterTheContext.BindingContext.Should().Be(context);
	}

	[Fact]
	public void MetadataArtworkSourceHasTheMediaSourceConverter()
	{
		// Arrange
		var property = typeof(MediaElement).GetProperty(nameof(MediaElement.MetadataArtworkSource));

		// Act
		var converter = property?.GetCustomAttribute<TypeConverterAttribute>();

		// Assert
		converter.Should().NotBeNull();
		converter?.ConverterTypeName.Should().Be(typeof(MediaSourceConverter).AssemblyQualifiedName);
	}

	[Fact]
	public void IMediaElementExposesMetadataArtworkSource()
	{
		// Arrange
		var artworkSource = MediaSource.FromUri("https://www.example.com/image.jpg");
		MediaElement mediaElement = new();
		IMediaElement mediaElementInterface = mediaElement;

		// Act
		mediaElementInterface.MetadataArtworkSource = artworkSource;

		// Assert
		mediaElementInterface.MetadataArtworkSource.Should().BeSameAs(artworkSource);
		mediaElement.MetadataArtworkSource.Should().BeSameAs(artworkSource);
	}

	[Fact]
	public void SettingMetadataArtworkSourceRaisesPropertyChangedForEveryChange()
	{
		// Arrange
		MediaElement mediaElement = new();
		var getChangeCount = CreateArtworkSourceChangeCounter(mediaElement);

		// Act
		mediaElement.MetadataArtworkSource = MediaSource.FromUri("https://www.example.com/image.jpg");
		mediaElement.MetadataArtworkSource = MediaSource.FromResource("image.jpg");
		mediaElement.MetadataArtworkSource = null;

		// Assert
		getChangeCount().Should().Be(3);
	}

	[Theory]
	[InlineData("uri")]
	[InlineData("headers")]
	[InlineData("file")]
	[InlineData("resource")]
	[InlineData("stream")]
	public void ChangingThePropertyOfTheArtworkSourceRaisesPropertyChangedOnce(string kind)
	{
		// Arrange
		using var stream = new MemoryStream();
		MediaElement mediaElement = new();
		MediaSource artworkSource = kind switch
		{
			"uri" or "headers" => MediaSource.FromUri("https://www.example.com/image.jpg"),
			"file" => MediaSource.FromFile(Path.Combine(Path.GetTempPath(), "image.jpg")),
			"resource" => MediaSource.FromResource("image.jpg"),
			_ => MediaSource.FromStream(new MemoryStream())
		};
		mediaElement.MetadataArtworkSource = artworkSource;
		var getChangeCount = CreateArtworkSourceChangeCounter(mediaElement);

		// Act
		switch (artworkSource)
		{
			case UriMediaSource uriSource when kind is "headers":
				uriSource.HttpHeaders["Authorization"] = "Bearer token";
				break;
			case UriMediaSource uriSource:
				uriSource.Uri = new Uri("https://www.example.com/other.jpg");
				break;
			case FileMediaSource fileSource:
				fileSource.Path = Path.Combine(Path.GetTempPath(), "other.jpg");
				break;
			case ResourceMediaSource resourceSource:
				resourceSource.Path = "other.jpg";
				break;
			case StreamMediaSource streamSource:
				streamSource.Stream = stream;
				break;
		}

		// Assert
		getChangeCount().Should().Be(1);
	}

	[Fact]
	public void ChangingAReplacedArtworkSourceRaisesNoPropertyChanged()
	{
		// Arrange
		MediaElement mediaElement = new();
		var replaced = (UriMediaSource)MediaSource.FromUri("https://www.example.com/image.jpg");
		mediaElement.MetadataArtworkSource = replaced;
		mediaElement.MetadataArtworkSource = MediaSource.FromUri("https://www.example.com/other.jpg");
		var getChangeCount = CreateArtworkSourceChangeCounter(mediaElement);

		// Act
		replaced.Uri = new Uri("https://www.example.com/changed.jpg");

		// Assert
		getChangeCount().Should().Be(0);
	}

	[Fact]
	public void SettingMetadataArtworkUrlRaisesNoArtworkSourcePropertyChanged()
	{
		// Arrange
		MediaElement mediaElement = new();
		var getChangeCount = CreateArtworkSourceChangeCounter(mediaElement);

		// Act
		mediaElement.MetadataArtworkUrl = "https://www.example.com/image.jpg";

		// Assert
		getChangeCount().Should().Be(0);
	}

	[Fact]
	public void MetadataArtworkSourceIsMappedDirectlyBeforeSource()
	{
		// Arrange
		string[] mappedProperties = [.. Core.Handlers.MediaElementHandler.PropertyMapper.GetKeys()];

		// Act
		var indexOfSource = Array.IndexOf(mappedProperties, nameof(MediaElement.Source));

		// Assert
		mappedProperties[indexOfSource - 1].Should().Be(nameof(MediaElement.MetadataArtworkSource));
	}

	[Fact]
	public void BoundStreamArtworkWhoseBindingContextArrivesRaisesPropertyChangedOnce()
	{
		// Arrange
		using var stream = new MemoryStream();
		var artworkSource = new StreamMediaSource();
		artworkSource.SetBinding(StreamMediaSource.StreamProperty, static (ArtworkViewModel viewModel) => viewModel.Artwork);
		MediaElement mediaElement = new() { MetadataArtworkSource = artworkSource };
		var getChangeCount = CreateArtworkSourceChangeCounter(mediaElement);

		// Act
		mediaElement.BindingContext = new ArtworkViewModel(stream);

		// Assert
		artworkSource.Stream.Should().BeSameAs(stream);
		getChangeCount().Should().Be(1);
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
	public void UnsetAudioInterruptionModeIsMixWithOthers()
	{
		// Arrange
		MediaElement mediaElement = new();

		// Act
		var mode = mediaElement.AudioInterruptionMode;
		var unsetEnumValue = default(AudioInterruptionMode);

		// Assert
		Assert.Equal(AudioInterruptionMode.MixWithOthers, mode);
		Assert.Equal(AudioInterruptionMode.MixWithOthers, unsetEnumValue);
	}

	[Theory]
	[InlineData(AudioInterruptionMode.DoNotMix)]
	[InlineData(AudioInterruptionMode.MixWithOthers)]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible)]
	public void AudioInterruptionModeCanBeSetAndRetrieved(AudioInterruptionMode mode)
	{
		// Act
		MediaElement mediaElement = new()
		{
			AudioInterruptionMode = mode
		};

		// Assert
		Assert.Equal(mode, mediaElement.AudioInterruptionMode);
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
	[InlineData(MediaElementScreenState.PictureInPicture)]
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

	// Apps compare with FullScreen and PictureInPicture, and the values are part of the public API: they must not move
	[Fact]
	public void ScreenStateValuesKeepTheirNumbers()
	{
		// Act & Assert
		Assert.Equal(0, (int)MediaElementScreenState.Default);
		Assert.Equal(1, (int)MediaElementScreenState.FullScreen);
		Assert.Equal(2, (int)MediaElementScreenState.PictureInPicture);
	}

	[Theory]
	[InlineData(MediaElementScreenState.Default)]
	[InlineData(MediaElementScreenState.FullScreen)]
	public void EnteringPictureInPictureRaisesOneFullScreenStateChangedFromWhereTheVideoWas(MediaElementScreenState stateBeforePictureInPicture)
	{
		// Arrange
		MediaElement mediaElement = new();
		((IMediaElement)mediaElement).ReportFullScreenState(stateBeforePictureInPicture);
		List<(object? Sender, MediaElementScreenState StateDuringEvent, FullScreenStateChangedEventArgs EventArgs)> raisedEvents = [];
		mediaElement.FullScreenStateChanged += (sender, e) => raisedEvents.Add((sender, mediaElement.FullScreenState, e));

		// Act
		((IMediaElement)mediaElement).ReportFullScreenState(MediaElementScreenState.PictureInPicture);

		// Assert
		Assert.Equal(MediaElementScreenState.PictureInPicture, mediaElement.FullScreenState);
		var raisedEvent = Assert.Single(raisedEvents);
		Assert.Same(mediaElement, raisedEvent.Sender);
		Assert.Equal(MediaElementScreenState.PictureInPicture, raisedEvent.StateDuringEvent);
		Assert.Equal(stateBeforePictureInPicture, raisedEvent.EventArgs.PreviousState);
		Assert.Equal(MediaElementScreenState.PictureInPicture, raisedEvent.EventArgs.NewState);
	}

	[Fact]
	public void FullScreenToPictureInPictureAndBackRaisesOneEventPerMove()
	{
		// Arrange
		MediaElement mediaElement = new();
		((IMediaElement)mediaElement).ReportFullScreenState(MediaElementScreenState.FullScreen);
		List<FullScreenStateChangedEventArgs> raisedEvents = [];
		mediaElement.FullScreenStateChanged += (_, e) => raisedEvents.Add(e);

		// Act
		((IMediaElement)mediaElement).ReportFullScreenState(MediaElementScreenState.PictureInPicture);
		((IMediaElement)mediaElement).ReportFullScreenState(MediaElementScreenState.FullScreen);

		// Assert
		Assert.Equal(MediaElementScreenState.FullScreen, mediaElement.FullScreenState);
		Assert.Equal(2, raisedEvents.Count);
		Assert.Equal(MediaElementScreenState.FullScreen, raisedEvents[0].PreviousState);
		Assert.Equal(MediaElementScreenState.PictureInPicture, raisedEvents[0].NewState);
		Assert.Equal(MediaElementScreenState.PictureInPicture, raisedEvents[1].PreviousState);
		Assert.Equal(MediaElementScreenState.FullScreen, raisedEvents[1].NewState);
	}

	[Fact]
	public void LeavingPictureInPictureToThePageSetsFullScreenStateBackToDefault()
	{
		// Arrange
		MediaElement mediaElement = new();
		((IMediaElement)mediaElement).ReportFullScreenState(MediaElementScreenState.PictureInPicture);
		List<(MediaElementScreenState StateDuringEvent, FullScreenStateChangedEventArgs EventArgs)> raisedEvents = [];
		mediaElement.FullScreenStateChanged += (_, e) => raisedEvents.Add((mediaElement.FullScreenState, e));

		// Act
		((IMediaElement)mediaElement).ReportFullScreenState(MediaElementScreenState.Default);

		// Assert
		Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
		var raisedEvent = Assert.Single(raisedEvents);
		Assert.Equal(MediaElementScreenState.Default, raisedEvent.StateDuringEvent);
		Assert.Equal(MediaElementScreenState.PictureInPicture, raisedEvent.EventArgs.PreviousState);
		Assert.Equal(MediaElementScreenState.Default, raisedEvent.EventArgs.NewState);
	}

	[Fact]
	public void ShouldAllowPictureInPicturePropertyNameMatchesTheProperty()
	{
		// Act & Assert
		Assert.Equal(nameof(MediaElement.ShouldAllowPictureInPicture), MediaElement.ShouldAllowPictureInPictureProperty.PropertyName);
		Assert.False(MediaElement.ShouldAllowPictureInPictureProperty.IsReadOnly);
	}

	[Fact]
	public void ShouldAllowPictureInPictureCanBeBound()
	{
		// Arrange
		var source = new PictureInPictureSettingSource { IsPictureInPictureAllowed = false };
		MediaElement mediaElement = new() { BindingContext = source };

		// Act
		mediaElement.SetBinding(MediaElement.ShouldAllowPictureInPictureProperty, BindingBase.Create(static (PictureInPictureSettingSource s) => s.IsPictureInPictureAllowed));

		// Assert
		Assert.False(mediaElement.ShouldAllowPictureInPicture);
	}

	[Fact]
	public void ShouldAllowPictureInPictureChangeRaisesPropertyChanged()
	{
		// Arrange
		MediaElement mediaElement = new();
		List<string?> changedProperties = [];
		mediaElement.PropertyChanged += (_, e) => changedProperties.Add(e.PropertyName);

		// Act
		mediaElement.ShouldAllowPictureInPicture = false;

		// Assert
		Assert.False(mediaElement.ShouldAllowPictureInPicture);
		Assert.Contains(nameof(MediaElement.ShouldAllowPictureInPicture), changedProperties);
	}

	[Fact]
	public void PropertyMapperMapsShouldAllowPictureInPicture()
	{
		// Act & Assert
		Assert.Contains(nameof(MediaElement.ShouldAllowPictureInPicture), CommunityToolkit.Maui.Core.Handlers.MediaElementHandler.PropertyMapper.GetKeys());
	}

	static Func<int> CreateArtworkSourceChangeCounter(MediaElement mediaElement)
	{
		var count = 0;
		mediaElement.PropertyChanged += (_, e) => count += e.PropertyName == nameof(MediaElement.MetadataArtworkSource) ? 1 : 0;
		return () => count;
	}

	static void SetCurrentCulture(string cultureName)
	{
		var culture = CultureInfo.GetCultureInfo(cultureName);
		CultureInfo.CurrentCulture = culture;
		CultureInfo.CurrentUICulture = culture;
	}

	internal sealed record ArtworkViewModel(Stream Artwork);

	internal sealed class PictureInPictureSettingSource
	{
		public bool IsPictureInPictureAllowed { get; init; }
	}
}