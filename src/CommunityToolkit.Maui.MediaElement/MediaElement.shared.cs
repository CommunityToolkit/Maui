using System.ComponentModel;
using System.Runtime.CompilerServices;
using CommunityToolkit.Maui.Converters;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Extensions;
using Microsoft.Extensions.Logging;

namespace CommunityToolkit.Maui.Views;

/// <summary>
/// Represents an object used to render audio and video to the display.
/// </summary>
public partial class MediaElement : View, IMediaElement, IDisposable
{
	/// <summary>
	/// Bindable property for the <see cref="AndroidViewType"/> property.
	/// </summary>
	public static readonly BindableProperty AndroidViewTypeProperty =
		BindableProperty.Create(nameof(AndroidViewType), typeof(AndroidViewType), typeof(MediaElement), defaultValueCreator: static _ => MediaElementOptions.DefaultAndroidViewType);

	/// <summary>
	/// Bindable property for the <see cref="Aspect"/> property.
	/// </summary>
	public static readonly BindableProperty AspectProperty =
		BindableProperty.Create(nameof(Aspect), typeof(Aspect), typeof(MediaElement), MediaElementDefaults.Aspect);

	/// <summary>
	/// Bindable property for the <see cref="AudioInterruptionMode"/> property.
	/// </summary>
	public static readonly BindableProperty AudioInterruptionModeProperty =
		BindableProperty.Create(nameof(AudioInterruptionMode), typeof(AudioInterruptionMode), typeof(MediaElement), MediaElementDefaults.AudioInterruptionMode);

	static readonly BindablePropertyKey currentStatePropertyKey = BindableProperty.CreateReadOnly(nameof(CurrentState), typeof(MediaElementState), typeof(MediaElement),
			MediaElementState.None, propertyChanged: OnCurrentStatePropertyChanged);

	/// <summary>
	/// Bindable property for the <see cref="CurrentState"/> property.
	/// </summary>
	public static readonly BindableProperty CurrentStateProperty = currentStatePropertyKey.BindableProperty;

	static readonly BindablePropertyKey durationPropertyKey =
		BindableProperty.CreateReadOnly(nameof(Duration), typeof(TimeSpan), typeof(MediaElement), MediaElementDefaults.Duration);

	/// <summary>
	/// Bindable property for the <see cref="Duration"/> property.
	/// </summary>
	public static readonly BindableProperty DurationProperty = durationPropertyKey.BindableProperty;

	static readonly BindablePropertyKey fullScreenStatePropertyKey =
		BindableProperty.CreateReadOnly(nameof(FullScreenState), typeof(MediaElementScreenState), typeof(MediaElement),
			MediaElementScreenState.Default, propertyChanged: OnFullScreenStatePropertyChanged);

	/// <summary>
	/// Bindable property for the <see cref="FullScreenState"/> property.
	/// </summary>
	public static readonly BindableProperty FullScreenStateProperty = fullScreenStatePropertyKey.BindableProperty;

	/// <summary>
	/// Bindable property for the <see cref="ShouldAutoPlay"/> property.
	/// </summary>
	public static readonly BindableProperty ShouldAutoPlayProperty =
		BindableProperty.Create(nameof(ShouldAutoPlay), typeof(bool), typeof(MediaElement), MediaElementDefaults.ShouldAutoPlay);

	/// <summary>
	/// Bindable property for the <see cref="ShouldLoopPlayback"/> property.
	/// </summary>
	public static readonly BindableProperty ShouldLoopPlaybackProperty =
		BindableProperty.Create(nameof(ShouldLoopPlayback), typeof(bool), typeof(MediaElement), MediaElementDefaults.ShouldLoopPlayback);

	/// <summary>
	/// Bindable property for the <see cref="IsAndroidForegroundServiceEnabled"/> property.
	/// </summary>
	public static readonly BindableProperty IsAndroidForegroundServiceEnabledProperty =
		BindableProperty.Create(nameof(IsAndroidForegroundServiceEnabled), typeof(bool), typeof(MediaElement), defaultValueCreator: static _ => MediaElementOptions.IsAndroidForegroundServiceEnabled);

	/// <summary>
	/// Bindable property for the <see cref="ShouldKeepScreenOn"/> property.
	/// </summary>
	public static readonly BindableProperty ShouldKeepScreenOnProperty =
		BindableProperty.Create(nameof(ShouldKeepScreenOn), typeof(bool), typeof(MediaElement), MediaElementDefaults.ShouldKeepScreenOn);

	/// <summary>
	/// Bindable property for the <see cref="ShouldMute"/> property.
	/// </summary>
	public static readonly BindableProperty ShouldMuteProperty =
		BindableProperty.Create(nameof(ShouldMute), typeof(bool), typeof(MediaElement), MediaElementDefaults.ShouldMute);


	static readonly BindablePropertyKey positionPropertyKey = BindableProperty.CreateReadOnly(nameof(Position), typeof(TimeSpan), typeof(MediaElement), TimeSpan.Zero);

	/// <summary>
	/// Bindable property for the <see cref="Position"/> property.
	/// </summary>
	public static readonly BindableProperty PositionProperty = positionPropertyKey.BindableProperty;

	/// <summary>
	/// Bindable property for the <see cref="ShouldShowPlaybackControls"/> property.
	/// </summary>
	public static readonly BindableProperty ShouldShowPlaybackControlsProperty =
		BindableProperty.Create(nameof(ShouldShowPlaybackControls), typeof(bool), typeof(MediaElement), MediaElementDefaults.ShouldShowPlaybackControls);

	/// <summary>
	/// Bindable property for the <see cref="ShouldAllowPictureInPicture"/> property.
	/// </summary>
	public static readonly BindableProperty ShouldAllowPictureInPictureProperty =
		BindableProperty.Create(nameof(ShouldAllowPictureInPicture), typeof(bool), typeof(MediaElement), MediaElementDefaults.ShouldAllowPictureInPicture);

	/// <summary>
	/// Bindable property for the <see cref="Source"/> property.
	/// </summary>
	public static readonly BindableProperty SourceProperty =
		BindableProperty.Create(nameof(Source), typeof(MediaSource), typeof(MediaElement),
			propertyChanging: OnSourcePropertyChanging, propertyChanged: OnSourcePropertyChanged);

	/// <summary>
	/// Bindable property for the <see cref="Speed"/> property.
	/// </summary>
	public static readonly BindableProperty SpeedProperty =
		BindableProperty.Create(nameof(Speed), typeof(double), typeof(MediaElement), MediaElementDefaults.Speed);

	static readonly BindablePropertyKey mediaHeightPropertyKey =
		BindableProperty.CreateReadOnly(nameof(MediaHeight), typeof(int), typeof(MediaElement), MediaElementDefaults.MediaHeight);

	/// <summary>
	/// Bindable property for the <see cref="MediaHeight"/> property.
	/// </summary>
	public static readonly BindableProperty MediaHeightProperty =
		mediaHeightPropertyKey.BindableProperty;

	static readonly BindablePropertyKey mediaWidthPropertyKey =
		BindableProperty.CreateReadOnly(nameof(MediaWidth), typeof(int), typeof(MediaElement), MediaElementDefaults.MediaWidth);

	/// <summary>
	/// Bindable property for the <see cref="MediaWidth"/> property.
	/// </summary>
	public static readonly BindableProperty MediaWidthProperty = mediaWidthPropertyKey.BindableProperty;

	/// <summary>
	/// Bindable property for the <see cref="Volume"/> property.
	/// </summary>
	public static readonly BindableProperty VolumeProperty =
		BindableProperty.Create(nameof(Volume), typeof(double), typeof(MediaElement), MediaElementDefaults.Volume, BindingMode.TwoWay);

	/// <summary>
	/// Bindable property for the <see cref="MetadataTitle"/> property.
	/// </summary>
	public static readonly BindableProperty MetadataTitleProperty = BindableProperty.Create(nameof(MetadataTitle), typeof(string), typeof(MediaElement), MediaElementDefaults.MetadataTitle);

	/// <summary>
	/// Bindable property for the <see cref="MetadataArtist"/> property.
	/// </summary>
	public static readonly BindableProperty MetadataArtistProperty = BindableProperty.Create(nameof(MetadataArtist), typeof(string), typeof(MediaElement), MediaElementDefaults.MetadataArtist);

	/// <summary>
	/// Bindable property for the <see cref="MetadataArtworkSource"/> property.
	/// </summary>
	public static readonly BindableProperty MetadataArtworkSourceProperty = BindableProperty.Create(nameof(MetadataArtworkSource), typeof(MediaSource), typeof(MediaElement), MediaElementDefaults.MetadataArtworkSource,
		propertyChanging: OnMetadataArtworkSourcePropertyChanging, propertyChanged: OnMetadataArtworkSourcePropertyChanged);

	/// <summary>
	/// Bindable property for the <see cref="MetadataArtworkUrl"/> property.
	/// </summary>
	[Obsolete(MetadataArtworkResolver.MetadataArtworkUrlObsoleteMessage)]
	public static readonly BindableProperty MetadataArtworkUrlProperty = BindableProperty.Create(nameof(MetadataArtworkUrl), typeof(string), typeof(MediaElement), MediaElementDefaults.MetadataArtworkUrl);

	// An AsyncLocal follows the source update through its awaits (Android and Windows), and does not reach what runs outside of it: the events that
	// the player raises on its own and those of the app's own calls.
	static readonly AsyncLocal<SourceUpdate?> currentSourceUpdate = new();

	readonly WeakEventManager eventManager = new();
	readonly SemaphoreSlim seekToSemaphoreSlim = new(1, 1);

	bool isDisposed;
	MediaElementNavigationObserver? navigationObserver;
	TaskCompletionSource seekCompletedTaskCompletionSource = new();

	/// <summary>
	/// Finalizer
	/// </summary>
	~MediaElement() => Dispose(false);

	/// <inheritdoc cref="IMediaElement.MediaEnded"/>
	public event EventHandler MediaEnded
	{
		add => eventManager.AddEventHandler(value);
		remove => eventManager.RemoveEventHandler(value);
	}

	/// <inheritdoc cref="IMediaElement.MediaFailed(MediaFailedEventArgs)"/>
	public event EventHandler<MediaFailedEventArgs> MediaFailed
	{
		add => eventManager.AddEventHandler(value);
		remove => eventManager.RemoveEventHandler(value);
	}

	/// <inheritdoc cref="IMediaElement.MediaOpened"/>
	public event EventHandler MediaOpened
	{
		add => eventManager.AddEventHandler(value);
		remove => eventManager.RemoveEventHandler(value);
	}

	/// <inheritdoc cref="IMediaElement.SeekCompleted"/>
	public event EventHandler SeekCompleted
	{
		add => eventManager.AddEventHandler(value);
		remove => eventManager.RemoveEventHandler(value);
	}

	/// <inheritdoc cref="IMediaElement.FullScreenStateChanged"/>
	public event EventHandler<FullScreenStateChangedEventArgs> FullScreenStateChanged
	{
		add => eventManager.AddEventHandler(value);
		remove => eventManager.RemoveEventHandler(value);
	}

	/// <inheritdoc cref="IMediaElement.StateChanged"/>
	public event EventHandler<MediaStateChangedEventArgs> StateChanged
	{
		add => eventManager.AddEventHandler(value);
		remove => eventManager.RemoveEventHandler(value);
	}

	/// <inheritdoc cref="IMediaElement.PositionChanged"/>
	public event EventHandler<MediaPositionChangedEventArgs> PositionChanged
	{
		add => eventManager.AddEventHandler(value);
		remove => eventManager.RemoveEventHandler(value);
	}

	internal event EventHandler PlayRequested
	{
		add => eventManager.AddEventHandler(value);
		remove => eventManager.RemoveEventHandler(value);
	}

	internal event EventHandler PauseRequested
	{
		add => eventManager.AddEventHandler(value);
		remove => eventManager.RemoveEventHandler(value);
	}

	internal event EventHandler ReturnToPageRequested
	{
		add => eventManager.AddEventHandler(value);
		remove => eventManager.RemoveEventHandler(value);
	}

	internal event EventHandler<MediaSeekRequestedEventArgs> SeekRequested
	{
		add => eventManager.AddEventHandler(value);
		remove => eventManager.RemoveEventHandler(value);
	}

	internal event EventHandler StopRequested
	{
		add => eventManager.AddEventHandler(value);
		remove => eventManager.RemoveEventHandler(value);
	}

	/// <summary>
	/// Gets the <see cref="MediaHeight"/> in pixels.
	/// </summary>
	public int MediaHeight => (int)GetValue(MediaHeightProperty);

	/// <summary>
	/// Gets the <see cref="MediaWidth"/> in pixels.
	/// </summary>
	public int MediaWidth => (int)GetValue(MediaWidthProperty);

	/// <summary>
	/// Gets the current position of the media, as a time from its start.
	/// </summary>
	/// <remarks>
	/// <see cref="PositionChanged"/> reports each change, and says how often to expect one.
	/// To change the position, call <see cref="SeekTo(TimeSpan, CancellationToken)"/>.
	/// </remarks>
	public TimeSpan Position => (TimeSpan)GetValue(PositionProperty);

	/// <summary>
	/// Gets the <see cref="Duration"/> of the media.
	/// </summary>
	public TimeSpan Duration => (TimeSpan)GetValue(DurationProperty);

	/// <summary>
	/// Gets or sets the <see cref="AndroidViewType"/> of the media.
	/// </summary>
	/// <remarks>
	/// The default is the type that <see cref="MediaElementOptions.SetDefaultAndroidViewType"/> sets. Without it, the default is <see cref="AndroidViewType.TextureView"/> on
	/// Android 8.0 through 10 (API 26 through 29) and <see cref="AndroidViewType.SurfaceView"/> on Android 11 (API 30) and later.
	/// <para>
	/// Set it in XAML, in a <see cref="Style"/> or in an object initializer. The handler reads it once, when it creates the Android view: a value that
	/// <see cref="AndroidViewTypeProperty"/> receives later applies to the next handler, for example when the page is shown again after it was popped.
	/// </para>
	/// </remarks>
	public AndroidViewType AndroidViewType
	{
		get => (AndroidViewType)GetValue(AndroidViewTypeProperty);
		init => SetValue(AndroidViewTypeProperty, value);
	}

	/// <summary>
	/// Gets or sets a value indicating whether Android Foreground Service is enabled.
	/// </summary>
	/// <remarks>
	/// Set it in XAML, in a <see cref="Style"/> or in an object initializer. The handler reads it once, when it creates the Android view: a value that
	/// <see cref="IsAndroidForegroundServiceEnabledProperty"/> receives later applies to the next handler, for example when the page is shown again after it was popped.
	/// <para>
	/// Setting it here adds no permissions to the Android manifest. The toolkit adds the permissions that the service needs only when the app passes the constant
	/// <see langword="true"/> to <see cref="AppBuilderExtensions.UseMauiCommunityToolkitMediaElement"/> or <see cref="MediaElementOptions.SetIsAndroidForegroundServiceEnabled"/>.
	/// Otherwise, add them to AndroidManifest.xml yourself: without them, Android ends the app when the service starts.
	/// </para>
	/// </remarks>
	public bool IsAndroidForegroundServiceEnabled
	{
		get => (bool)GetValue(IsAndroidForegroundServiceEnabledProperty);
		init => SetValue(IsAndroidForegroundServiceEnabledProperty, value);
	}

	/// <summary>
	/// Gets or sets the <see cref="Aspect"/> ratio used to display the video content.
	/// </summary>
	public Aspect Aspect
	{
		get => (Aspect)GetValue(AspectProperty);
		set => SetValue(AspectProperty, value);
	}

	/// <summary>
	/// Gets or sets whether, on iOS and Android, this media element stops the audio of other apps, such as the user's music, or plays together with it.
	/// </summary>
	/// <remarks>
	/// The default is <see cref="Core.AudioInterruptionMode.MixWithOthers"/>: other apps' audio keeps playing on every platform. On Windows and Mac Catalyst,
	/// it keeps playing in every mode. In this default mode, the iOS lock screen and Control Center don't show the media's title, artwork and controls (Now Playing),
	/// because Apple leaves out apps whose audio mixes. Set <see cref="Core.AudioInterruptionMode.DoNotMix"/> if the media needs them. The mode can be
	/// changed while media plays. In every mode, audible media pauses when the headphones that play it are disconnected.
	/// See <see cref="Core.AudioInterruptionMode"/> for what each mode does on each platform, and for media elements that play at the same time.
	/// </remarks>
	public AudioInterruptionMode AudioInterruptionMode
	{
		get => (AudioInterruptionMode)GetValue(AudioInterruptionModeProperty);
		set => SetValue(AudioInterruptionModeProperty, value);
	}

	/// <summary>
	/// Gets or sets the <see cref="ShouldAutoPlay"/> indicating whether the media should play automatically.
	/// </summary>
	/// <remarks>When this is <see langword="false"/>, a new <see cref="Source"/> does not start by itself, even when it replaces media that is playing. Call <see cref="Play"/> after you set the <see cref="Source"/>.</remarks>
	public bool ShouldAutoPlay
	{
		get => (bool)GetValue(ShouldAutoPlayProperty);
		set => SetValue(ShouldAutoPlayProperty, value);
	}

	/// <summary>
	/// Gets or sets the <see cref="ShouldLoopPlayback"/> indicating whether the media should loop playback.
	/// </summary>
	public bool ShouldLoopPlayback
	{
		get => (bool)GetValue(ShouldLoopPlaybackProperty);
		set => SetValue(ShouldLoopPlaybackProperty, value);
	}

	/// <summary>
	/// Gets or sets the <see cref="ShouldKeepScreenOn"/> indicating whether the screen should be kept on during media playback.
	/// </summary>
	public bool ShouldKeepScreenOn
	{
		get => (bool)GetValue(ShouldKeepScreenOnProperty);
		set => SetValue(ShouldKeepScreenOnProperty, value);
	}

	/// <summary>
	/// Gets or sets the <see cref="ShouldMute"/> indicating whether the media should be muted.
	/// </summary>
	public bool ShouldMute
	{
		get => (bool)GetValue(ShouldMuteProperty);
		set => SetValue(ShouldMuteProperty, value);
	}

	/// <summary>
	/// Gets or sets the <see cref="ShouldShowPlaybackControls"/> indicating whether playback controls should be shown.
	/// </summary>
	/// <remarks>The default is <see langword="false"/>: the platform's playback controls, including their full-screen and picture-in-picture
	/// buttons (see <see cref="FullScreenState"/> and <see cref="ShouldAllowPictureInPicture"/>), are hidden until this is set to
	/// <see langword="true"/>.</remarks>
	public bool ShouldShowPlaybackControls
	{
		get => (bool)GetValue(ShouldShowPlaybackControlsProperty);
		set => SetValue(ShouldShowPlaybackControlsProperty, value);
	}

	/// <inheritdoc cref="IMediaElement.ShouldAllowPictureInPicture"/>
	public bool ShouldAllowPictureInPicture
	{
		get => (bool)GetValue(ShouldAllowPictureInPictureProperty);
		set => SetValue(ShouldAllowPictureInPictureProperty, value);
	}

	/// <summary>
	/// Gets or sets the <see cref="Source"/> of the media.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A source without data (a <see cref="UriMediaSource"/> without <see cref="UriMediaSource.Uri"/>, a <see cref="FileMediaSource"/> or
	/// <see cref="ResourceMediaSource"/> without a path, a <see cref="StreamMediaSource"/> without a stream) empties the player and reports
	/// <see cref="MediaElementState.None"/>, like a <see langword="null"/> source. On iOS and Mac Catalyst, a <see cref="ResourceMediaSource"/> whose
	/// file is not in the app bundle, or whose path has no extension, is handled the same way, and a warning is logged. A kind of
	/// <see cref="MediaSource"/> that the platform does not support is reported through <see cref="MediaFailed"/>.
	/// </para>
	/// <para>
	/// A source that cannot be applied or played is reported through <see cref="MediaFailed"/>. The change of the source raises events while it
	/// applies the source: <see cref="StateChanged"/> (for example for <see cref="MediaElementState.Opening"/>), PropertyChanging and
	/// PropertyChanged (for example of <see cref="Position"/> or <see cref="Duration"/>) and <see cref="MediaFailed"/> for a source that cannot be
	/// applied. An exception thrown by one of their handlers is not a failure of the source, and does not reach the code that set the source, which
	/// is often MAUI's (XAML, a binding): it is caught and logged, the change goes on and applies the source, and once the change has ended the
	/// first of these exceptions is reported through <see cref="MediaFailed"/>, without setting <see cref="CurrentState"/> to
	/// <see cref="MediaElementState.Failed"/>. The events that the player raises afterwards, for example <see cref="MediaOpened"/> once the media
	/// is ready to play, are not part of the change. On Windows that includes <see cref="StateChanged"/> for
	/// <see cref="MediaElementState.Opening"/>, which the player raises there. An exception that a handler throws for an event of the player can end
	/// the app, so catch it in the handler: only an exception of a <see cref="MediaOpened"/> handler is always caught and logged. On Android, when the
	/// system refuses to start the foreground service of the media notification (see <see cref="IsAndroidForegroundServiceEnabled"/>) while a source
	/// is applied, for example on Android 12 and later while the app is in the background, the change reports it like an exception of an event
	/// handler, through <see cref="MediaFailed"/>: the media plays without the notification, and the next change of the source tries to start the
	/// service again.
	/// </para>
	/// </remarks>
	[TypeConverter(typeof(MediaSourceConverter))]
	public MediaSource? Source
	{
		get => (MediaSource?)GetValue(SourceProperty);
		set => SetValue(SourceProperty, value);
	}

	/// <summary>
	/// Gets or sets the <see cref="Speed"/> of the media playback.
	/// </summary>
	public double Speed
	{
		get => (double)GetValue(SpeedProperty);
		set => SetValue(SpeedProperty, value);
	}

	/// <summary>
	/// Gets or sets the title of the media, which the system media controls show, for example on the lock screen.
	/// </summary>
	/// <remarks>
	/// On iOS, the lock screen and Control Center show it only if <see cref="AudioInterruptionMode"/> is
	/// <see cref="Core.AudioInterruptionMode.DoNotMix"/>, or <see cref="Core.AudioInterruptionMode.InterruptWhenAudible"/> while the media is audible.
	/// </remarks>
	public string MetadataTitle
	{
		get => (string)GetValue(MetadataTitleProperty);
		set => SetValue(MetadataTitleProperty, value);
	}

	/// <summary>
	/// Gets or sets the artist of the media, which the system media controls show, for example on the lock screen.
	/// </summary>
	/// <remarks>
	/// On iOS, the lock screen and Control Center show it only if <see cref="AudioInterruptionMode"/> is
	/// <see cref="Core.AudioInterruptionMode.DoNotMix"/>, or <see cref="Core.AudioInterruptionMode.InterruptWhenAudible"/> while the media is audible.
	/// </remarks>
	public string MetadataArtist
	{
		get => (string)GetValue(MetadataArtistProperty);
		set => SetValue(MetadataArtistProperty, value);
	}

	/// <summary>
	/// Gets or sets the artwork of the media: the image that the system media controls show (the media notification on Android,
	/// Now Playing on iOS and Mac Catalyst, the system media transport controls on Windows) and the poster shown for audio.
	/// </summary>
	/// <remarks>
	/// <para>
	/// It takes the same sources as <see cref="Source"/>: a <see cref="UriMediaSource"/> with an <c>http</c> or <c>https</c> URI (its
	/// <see cref="UriMediaSource.HttpHeaders"/> are sent with the download), a <see cref="FileMediaSource"/> with the full path (or file URI)
	/// of a local file, a <see cref="ResourceMediaSource"/> for a file of the app package, for example <c>MediaSource.FromResource("artwork.png")</c>
	/// for <c>Resources/Raw/artwork.png</c>, or a <see cref="StreamMediaSource"/> with the image.
	/// </para>
	/// <para>
	/// In a string written in XAML, <c>embed://</c> names a file of the app package and <c>filesystem://</c> a local file. In C# and in a binding,
	/// use a <see cref="MediaSource"/>, for example <c>MediaSource.FromResource("artwork.png")</c>. Any other string is an absolute URI or a
	/// file path.
	/// </para>
	/// <para>
	/// Put an image of the app package in <c>Resources/Raw</c>. On Android and Windows an image in <c>Resources/Images</c> is not found.
	/// </para>
	/// <para>
	/// A stream is read once and its image is kept. To show another image, set a new <see cref="StreamMediaSource"/> or another
	/// <see cref="StreamMediaSource.Stream"/>. Keep the stream open while it is the artwork; the <see cref="MediaElement"/> never disposes it.
	/// The stream must not be that of <see cref="Source"/>: such an artwork is left out.
	/// </para>
	/// <para>
	/// While this property is not <see langword="null"/>, it is used and <see cref="MetadataArtworkUrl"/> is ignored. For no artwork, use
	/// <see langword="null"/>, not an empty string. A source without data gives no artwork either, and nothing is logged.
	/// </para>
	/// <para>
	/// Artwork that cannot be loaded is left out, logged as a warning, and never makes the media fail.
	/// </para>
	/// <para>
	/// The artwork is loaded with the media. On Android the media opens once its artwork has loaded or failed to load.
	/// </para>
	/// <para>
	/// A change of this property, or of a property of its <see cref="MediaSource"/>, updates the loaded media, with its current title and
	/// artist, and the media plays on. Artwork that is set together with a new <see cref="Source"/> goes to that <see cref="Source"/>.
	/// </para>
	/// <para>
	/// On iOS, the lock screen and Control Center show it only if <see cref="AudioInterruptionMode"/> is
	/// <see cref="Core.AudioInterruptionMode.DoNotMix"/>, or <see cref="Core.AudioInterruptionMode.InterruptWhenAudible"/> while the media is audible.
	/// </para>
	/// </remarks>
	[TypeConverter(typeof(MediaSourceConverter))]
	public MediaSource? MetadataArtworkSource
	{
		get => (MediaSource?)GetValue(MetadataArtworkSourceProperty);
		set => SetValue(MetadataArtworkSourceProperty, value);
	}

	/// <summary>
	/// Gets or sets the URL of the artwork of the media.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Use <see cref="MetadataArtworkSource"/> instead. This property will be removed in the next .NET major release (.NET 12). Until then it
	/// is used while <see cref="MetadataArtworkSource"/> is <see langword="null"/>, and setting it never changes
	/// <see cref="MetadataArtworkSource"/>.
	/// </para>
	/// <para>
	/// To migrate: the same URL or full file path works in <see cref="MetadataArtworkSource"/>. A path relative to the app package becomes
	/// <c>MediaSource.FromResource("images/cover.png")</c>, or <c>embed://images/cover.png</c> in XAML.
	/// </para>
	/// <para>
	/// It takes an <c>http</c> or <c>https</c> URL, a file URI or the full path of a local file, a path relative to the app package
	/// (<c>images/cover.png</c> for <c>Resources/Raw/images/cover.png</c>), and on Windows an <c>ms-appx</c> or <c>ms-appdata</c> URI.
	/// </para>
	/// <para>
	/// A change of this property does not update loaded media. On iOS and Mac Catalyst, Now Playing reads it again at the next play or pause.
	/// </para>
	/// </remarks>
	[Obsolete(MetadataArtworkResolver.MetadataArtworkUrlObsoleteMessage)]
	public string MetadataArtworkUrl
	{
		get => (string)GetValue(MetadataArtworkUrlProperty);
		set => SetValue(MetadataArtworkUrlProperty, value);
	}

	/// <summary>
	/// Gets or sets the volume of the audio, from 0 (silence) to 1 (full volume).
	/// </summary>
	/// <remarks>The default is 1. Bindings to this property are two-way by default.</remarks>
	/// <exception cref="ArgumentOutOfRangeException">The value is less than 0 or greater than 1.</exception>
	public double Volume
	{
		get => (double)GetValue(VolumeProperty);
		set
		{
			switch (value)
			{
				case > 1:
					throw new ArgumentOutOfRangeException(nameof(value), value, $"The value of {nameof(Volume)} cannot be greater than {1}");
				case < 0:
					throw new ArgumentOutOfRangeException(nameof(value), value, $"The value of {nameof(Volume)} cannot be less than {0}");
				default:
					SetValue(VolumeProperty, value);
					break;
			}
		}
	}

	/// <inheritdoc cref="IMediaElement.CurrentState"/>
	public MediaElementState CurrentState
	{
		get => (MediaElementState)GetValue(CurrentStateProperty);
		private set => SetValue(currentStatePropertyKey, value);
	}

	/// <inheritdoc cref="IMediaElement.FullScreenState"/>
	public MediaElementScreenState FullScreenState
	{
		get => (MediaElementScreenState)GetValue(FullScreenStateProperty);
		private set => SetValue(fullScreenStatePropertyKey, value);
	}

	/// <inheritdoc/>
	TaskCompletionSource IAsynchronousMediaElementHandler.SeekCompletedTCS => seekCompletedTaskCompletionSource;

	TimeSpan IMediaElement.Position
	{
		get => (TimeSpan)GetValue(PositionProperty);
		set
		{
			var currentValue = (TimeSpan)GetValue(PositionProperty);

			if (currentValue != value)
			{
				SetValue(positionPropertyKey, value);
				OnPositionChanged(new(value));
			}
		}
	}

	TimeSpan IMediaElement.Duration
	{
		get => (TimeSpan)GetValue(DurationProperty);
		set => SetValue(durationPropertyKey, value);
	}

	int IMediaElement.MediaWidth
	{
		get => (int)GetValue(MediaWidthProperty);
		set => SetValue(mediaWidthPropertyKey, value);
	}

	int IMediaElement.MediaHeight
	{
		get => (int)GetValue(MediaHeightProperty);
		set => SetValue(mediaHeightPropertyKey, value);
	}

	SourceUpdate? RunningSourceUpdate => currentSourceUpdate.Value is SourceUpdate sourceUpdate && sourceUpdate.IsRunningFor(this) ? sourceUpdate : null;

	/// <inheritdoc/>
	public void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}

	/// <inheritdoc cref="IMediaElement.Pause"/>
	public void Pause()
	{
		OnPauseRequested();
		Handler?.Invoke(nameof(PauseRequested));
	}

	/// <inheritdoc cref="IMediaElement.Play"/>
	public void Play()
	{
		OnPlayRequested();
		navigationObserver?.OnPlayRequested();
		Handler?.Invoke(nameof(PlayRequested));
	}

	/// <inheritdoc cref="IMediaElement.SeekTo(TimeSpan, CancellationToken)"/>
	public async Task SeekTo(TimeSpan position, CancellationToken token = default)
	{
		await seekToSemaphoreSlim.WaitAsync(token);

		try
		{
			MediaSeekRequestedEventArgs args = new(position);
			Handler?.Invoke(nameof(SeekRequested), args);

			await seekCompletedTaskCompletionSource.Task.WaitAsync(token);
		}
		finally
		{
			// When the token ended the wait, the seek can still end or fail later, and nothing awaits its task any more: the task is cancelled, so that a
			// later failure cannot fault it (an unobserved exception, TaskScheduler.UnobservedTaskException). A failure that came first is observed here.
			if (!seekCompletedTaskCompletionSource.TrySetCanceled(token))
			{
				_ = seekCompletedTaskCompletionSource.Task.Exception;
			}

			seekCompletedTaskCompletionSource = new();
			seekToSemaphoreSlim.Release();
		}
	}

	/// <inheritdoc cref="IMediaElement.Stop"/>
	public void Stop()
	{
		OnStopRequested();
		Handler?.Invoke(nameof(StopRequested));
	}

	void IMediaElement.MediaEnded() => OnMediaEnded();

	void IMediaElement.MediaFailed(MediaFailedEventArgs args) => OnMediaFailed(args);

	void IMediaElement.MediaOpened() => OnMediaOpened();

	void IMediaElement.SeekCompleted() => OnSeekCompleted();

	void IMediaElement.CurrentStateChanged(MediaElementState newState) => CurrentState = newState;

	void IMediaElement.ReportFullScreenState(MediaElementScreenState newState) => FullScreenState = newState;

	// The code that sets the Source is often MAUI's (XAML, a binding), so the app cannot catch what its event handlers throw during the update. The
	// exception is caught where the event is raised (RaiseEvent, OnPropertyChanging, OnPropertyChanged), before it can end the update or leave a
	// property that MAUI was setting unable to change again.
	async ValueTask IMediaElement.RunSourceUpdate(Func<ValueTask> updateSource, ILogger logger)
	{
		var sourceUpdate = new SourceUpdate(this, logger);

		// An async method gives its caller back the caller's AsyncLocal values, so only the update and its continuations see this one.
		currentSourceUpdate.Value = sourceUpdate;
		try
		{
			await updateSource();
		}
		finally
		{
			sourceUpdate.End();
		}
	}

	void IMediaElement.ReportSourceUpdateException(Exception exception, string failure, ILogger logger)
	{
		if (RunningSourceUpdate is SourceUpdate sourceUpdate)
		{
			sourceUpdate.Report(exception, failure);
			return;
		}

		// A subclass can run PlatformUpdateSource outside UpdateSource: with no update to end, the report is raised at once
		var update = new SourceUpdate(this, logger);
		update.Report(exception, failure);
		update.End();
	}

	internal void OnMediaEnded()
	{
		CurrentState = MediaElementState.Stopped;
		RaiseEvent(EventArgs.Empty, nameof(MediaEnded));
	}

	internal void OnMediaFailed(MediaFailedEventArgs args)
	{
		((IMediaElement)this).Duration = ((IMediaElement)this).Position = TimeSpan.Zero;

		CurrentState = MediaElementState.Failed;
		RaiseEvent(args, nameof(MediaFailed));
	}

	internal void OnMediaOpened() => RaiseEvent(EventArgs.Empty, nameof(MediaOpened));

	/// <summary>
	/// Shows the media on its page again when it's full screen or in picture-in-picture. iOS and Mac Catalyst have no public API for it.
	/// </summary>
	internal void ReturnToPage()
	{
		OnReturnToPageRequested();
		Handler?.Invoke(nameof(ReturnToPageRequested));
	}

	/// <inheritdoc/>
	/// <remarks>
	/// While the change of <see cref="Source"/> applies the source, an exception thrown by a PropertyChanged handler is caught (see <see cref="Source"/>).
	/// </remarks>
	protected override void OnPropertyChanged([CallerMemberName] string? propertyName = null)
	{
		try
		{
			base.OnPropertyChanged(propertyName);
			UpdateNavigationObserver(propertyName);
		}
		catch (Exception exception) when (RunningSourceUpdate is SourceUpdate sourceUpdate)
		{
			sourceUpdate.Catch(exception);
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// While the change of <see cref="Source"/> applies the source, an exception thrown by a PropertyChanging handler is caught (see <see cref="Source"/>).
	/// </remarks>
	protected override void OnPropertyChanging([CallerMemberName] string? propertyName = null)
	{
		try
		{
			base.OnPropertyChanging(propertyName);
		}
		catch (Exception exception) when (RunningSourceUpdate is SourceUpdate sourceUpdate)
		{
			sourceUpdate.Catch(exception);
		}
	}

	/// <inheritdoc/>
	protected override void OnParentChanged()
	{
		base.OnParentChanged();
		ObservePagesOfThisElement();
	}

	/// <inheritdoc/>
	protected override void OnHandlerChanged()
	{
		base.OnHandlerChanged();
		navigationObserver?.OnHandlerChanged();
	}

	/// <inheritdoc/>
	protected override void OnBindingContextChanged()
	{
		if (Source is not null)
		{
			SetInheritedBindingContext(Source, BindingContext);
		}

		if (MetadataArtworkSource is not null)
		{
			SetInheritedBindingContext(MetadataArtworkSource, BindingContext);
		}

		base.OnBindingContextChanged();
	}

	/// <inheritdoc/>
	protected virtual void Dispose(bool disposing)
	{
		if (isDisposed)
		{
			return;
		}

		if (disposing)
		{
			seekToSemaphoreSlim.Dispose();
		}

		isDisposed = true;
	}

	static void OnSourcePropertyChanged(BindableObject bindable, object oldValue, object newValue)
	{
		var mediaElement = (MediaElement)bindable;
		var source = (MediaSource?)newValue;

		if (source is not null)
		{
			source.SourceChanged += mediaElement.OnSourceChanged;
			SetInheritedBindingContext(source, mediaElement.BindingContext);
		}

		mediaElement.InvalidateMeasure();
	}

	static void OnMetadataArtworkSourcePropertyChanging(BindableObject bindable, object oldValue, object newValue)
	{
		var mediaElement = (MediaElement)bindable;

		((MediaSource?)oldValue)?.SourceChanged -= mediaElement.OnMetadataArtworkSourceChanged;
	}

	static void OnMetadataArtworkSourcePropertyChanged(BindableObject bindable, object oldValue, object newValue)
	{
		var mediaElement = (MediaElement)bindable;

		if (newValue is MediaSource artworkSource)
		{
			SetInheritedBindingContext(artworkSource, mediaElement.BindingContext);
			artworkSource.SourceChanged += mediaElement.OnMetadataArtworkSourceChanged;
		}
	}

	static void OnSourcePropertyChanging(BindableObject bindable, object oldValue, object newValue)
	{
		var mediaElement = (MediaElement)bindable;
		var oldMediaSource = (MediaSource?)oldValue;

		oldMediaSource?.SourceChanged -= mediaElement.OnSourceChanged;
	}

	static void OnFullScreenStatePropertyChanged(BindableObject bindable, object oldValue, object newValue)
	{
		var mediaElement = (MediaElement)bindable;
		var previousState = (MediaElementScreenState)oldValue;
		var newState = (MediaElementScreenState)newValue;

		mediaElement.OnFullScreenStateChanged(new FullScreenStateChangedEventArgs(previousState, newState));
		mediaElement.navigationObserver?.OnFullScreenStateChanged(previousState, newState);
	}

	static void OnCurrentStatePropertyChanged(BindableObject bindable, object oldValue, object newValue)
	{
		var mediaElement = (MediaElement)bindable;
		var previousState = (MediaElementState)oldValue;
		var newState = (MediaElementState)newValue;

		mediaElement.OnStateChanged(new MediaStateChangedEventArgs(previousState, newState));
	}

	void ObservePagesOfThisElement() => (navigationObserver ??= new MediaElementNavigationObserver(this)).UpdateObservedPages();

	void UpdateNavigationObserver(string? propertyName)
	{
		switch (propertyName)
		{
			// An ancestor that joins or leaves a page changes the window, but not the parent, of this element
			case nameof(Window):
				ObservePagesOfThisElement();
				break;

			case nameof(Source):
				navigationObserver?.OnSourceChanged();
				break;

			case nameof(MediaWidth) or nameof(MediaHeight) or nameof(CurrentState):
				navigationObserver?.OnMediaChanged();
				break;
		}
	}

	void OnSourceChanged(object? sender, EventArgs eventArgs)
	{
		OnPropertyChanged(SourceProperty.PropertyName);
		InvalidateMeasure();
	}

	// A property of the artwork's MediaSource changed (the Uri of a UriMediaSource, for example): the loaded media shows the new artwork
	void OnMetadataArtworkSourceChanged(object? sender, EventArgs eventArgs) => OnPropertyChanged(MetadataArtworkSourceProperty.PropertyName);

	void OnPositionChanged(MediaPositionChangedEventArgs mediaPositionChangedEventArgs) => RaiseEvent(mediaPositionChangedEventArgs, nameof(PositionChanged));

	void OnStateChanged(MediaStateChangedEventArgs mediaStateChangedEventArgs) => RaiseEvent(mediaStateChangedEventArgs, nameof(StateChanged));

	void OnFullScreenStateChanged(FullScreenStateChangedEventArgs fullScreenStateChangedEventArgs) => RaiseEvent(fullScreenStateChangedEventArgs, nameof(FullScreenStateChanged));

	void OnPauseRequested() => RaiseEvent(EventArgs.Empty, nameof(PauseRequested));

	void OnPlayRequested() => RaiseEvent(EventArgs.Empty, nameof(PlayRequested));

	void OnReturnToPageRequested() => RaiseEvent(EventArgs.Empty, nameof(ReturnToPageRequested));

	void OnStopRequested() => RaiseEvent(EventArgs.Empty, nameof(StopRequested));

	void OnSeekCompleted() => RaiseEvent(EventArgs.Empty, nameof(SeekCompleted));

	void RaiseEvent(object eventArgs, string eventName)
	{
		try
		{
			eventManager.HandleEvent(this, eventArgs, eventName);
		}
		catch (Exception exception) when (RunningSourceUpdate is SourceUpdate sourceUpdate)
		{
			sourceUpdate.Catch(exception);
		}
	}

	sealed class SourceUpdate(MediaElement mediaElement, ILogger logger)
	{
		const string handlerExceptionMessage = "An event handler threw an exception while the source of the MediaElement was updated";

		// Code that captured the flow of the update, such as the continuation of an async event handler, can run after the update has ended: the
		// update then catches nothing more, and lets go of the MediaElement, which that code must not keep alive.
		MediaElement? runningFor = mediaElement;
		string? firstFailure;

		public bool IsRunningFor(MediaElement element) => ReferenceEquals(Volatile.Read(ref runningFor), element);

		public void Catch(Exception exception) => Report(exception.UnwrapHandlerException(), handlerExceptionMessage);

		public void Report(Exception exception, string failure)
		{
			var description = Describe(failure, exception);
			logger.LogError(exception, "{LogMessage}", description);
			Interlocked.CompareExchange(ref firstFailure, description, null);
		}

		public void End()
		{
			var element = Interlocked.Exchange(ref runningFor, null);
			var failure = Interlocked.Exchange(ref firstFailure, null);
			if (element is null || failure is null)
			{
				return;
			}

			// Not through OnMediaFailed: the source has not failed, so CurrentState, Duration and Position stay as the update set them.
			try
			{
				element.eventManager.HandleEvent(element, new MediaFailedEventArgs(failure), nameof(MediaFailed));
			}
			catch (Exception mediaFailedException)
			{
				// Reported like the exceptions of the update, it would be reported again, and again.
				logger.LogError(mediaFailedException.UnwrapHandlerException(), "{LogMessage}", $"A {nameof(MediaFailed)} handler threw an exception while this was reported: {failure}");
			}
		}

		static string Describe(string failure, Exception exception) => $"{failure}: {exception.GetType().FullName}: {GetMessage(exception)}";

		static string GetMessage(Exception exception)
		{
#if ANDROID
			// Java.Lang.Throwable hides Exception.Message, which only holds a generic "was thrown" text.
			return (exception as Java.Lang.Throwable)?.Message ?? exception.Message;
#else
			return exception.Message;
#endif
		}
	}
}