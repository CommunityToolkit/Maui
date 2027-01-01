using System.ComponentModel;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Maui.Sample.Constants;
using CommunityToolkit.Maui.Sample.ViewModels.Views;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.Logging;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

public partial class MediaElementPage : BasePage<MediaElementViewModel>
{
	const string loadOnlineMp4 = "Load Online MP4";
	const string loadHls = "Load HTTP Live Stream (HLS)";
	const string loadLocalResource = "Load Local Resource";
	const string resetSource = "Reset Source to null";
	const string loadMusic = "Load Music";
	const string loadMusicWithArtworkFromFile = "Load Music with Artwork from a File";

	const string botImageUrl = "https://lh3.googleusercontent.com/pw/AP1GczNRrebWCJvfdIau1EbsyyYiwAfwHS0JXjbioXvHqEwYIIdCzuLodQCZmA57GADIo5iB3yMMx3t_vsefbfoHwSg0jfUjIXaI83xpiih6d-oT7qD_slR0VgNtfAwJhDBU09kS5V2T5ZML-WWZn8IrjD4J-g=w1792-h1024-s-no-gm";

	readonly ILogger logger;
	readonly IDeviceInfo deviceInfo;
	readonly IFileSystem fileSystem;

	string? cachedPickedArtworkFilePath;

	public MediaElementPage(MediaElementViewModel viewModel, IFileSystem fileSystem, IDeviceInfo deviceInfo, ILogger<MediaElementPage> logger) : base(viewModel)
	{
		InitializeComponent();

		this.logger = logger;
		this.deviceInfo = deviceInfo;
		this.fileSystem = fileSystem;
		MediaElement.PropertyChanged += MediaElement_PropertyChanged;
		MediaElement.MediaOpened += HandleMediaOpened;

		foreach (var mode in Enum.GetValues<AudioInterruptionMode>())
		{
			AudioInterruptionPicker.Items.Add(mode.ToString());
		}

		AudioInterruptionPicker.SelectedIndex = (int)MediaElement.AudioInterruptionMode;
	}

	protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
	{
		base.OnNavigatedFrom(args);

		switch (args.NavigationType)
		{
			case NavigationType.Pop or NavigationType.PopToRoot or NavigationType.Remove:
				MediaElement.Stop();
				MediaElement.Handler?.DisconnectHandler();
				break;

			// The page stays in the navigation stack and can be shown again, for example after the Popup (a modal page) closes,
			// or when Shell comes back to this flyout item: keep the player, and only pause the media
			default:
				// The user keeps watching in picture-in-picture while using the rest of the app: OnFullScreenStateChanged pauses the video when it ends
				if (MediaElement.FullScreenState is not MediaElementScreenState.PictureInPicture)
				{
					MediaElement.Pause();
				}

				break;
		}
	}

	async void HandleMediaOpened(object? sender, EventArgs e)
	{
		await Toast.Make("Media opened").Show();
	}

	void MediaElement_PropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName == MediaElement.DurationProperty.PropertyName)
		{
			logger.LogInformation("Duration: {NewDuration}", MediaElement.Duration);
			PositionSlider.Maximum = MediaElement.Duration.TotalSeconds;
		}
		else if (e.PropertyName == MediaElement.SourceProperty.PropertyName)
		{
			// Change Source and Load set a new source, which has none of the headers that were added to the previous one
			UpdateHeadersSummary(MediaElement.Source);
		}
	}

	void OnMediaOpened(object? sender, EventArgs? e) => logger.LogInformation("Media opened.");

	void OnStateChanged(object? sender, MediaStateChangedEventArgs e) =>
		logger.LogInformation("Media State Changed. Old State: {PreviousState}, New State: {NewState}", e.PreviousState, e.NewState);

	void OnFullScreenStateChanged(object? sender, FullScreenStateChangedEventArgs e)
	{
		logger.LogInformation("Full screen state changed. Old State: {PreviousState}, New State: {NewState}", e.PreviousState, e.NewState);
		LastFullScreenChangeLabel.Text = $"Last full-screen or picture-in-picture change: {e.PreviousState} to {e.NewState}";

		// The video went back to a page that the user can't see: without this, its sound would go on
		if (e.PreviousState is MediaElementScreenState.PictureInPicture && Shell.Current.CurrentPage != this)
		{
			MediaElement.Pause();
		}
	}

	void OnMediaFailed(object? sender, MediaFailedEventArgs e) => logger.LogInformation("Media failed. Error: {ErrorMessage}", e.ErrorMessage);

	void OnMediaEnded(object? sender, EventArgs? e) => logger.LogInformation("Media ended.");

	void OnPositionChanged(object? sender, MediaPositionChangedEventArgs e)
	{
		logger.LogInformation("Position changed to {Position}", e.Position);
		PositionSlider.Value = e.Position.TotalSeconds;
	}

	void OnSeekCompleted(object? sender, EventArgs? e) => logger.LogInformation("Seek completed.");

	void OnSpeedMinusClicked(object? sender, EventArgs? e)
	{
		if (MediaElement.Speed >= 1)
		{
			MediaElement.Speed -= 1;
		}
	}

	void OnSpeedPlusClicked(object? sender, EventArgs? e)
	{
		if (MediaElement.Speed < 10)
		{
			MediaElement.Speed += 1;
		}
	}

	void OnVolumeMinusClicked(object? sender, EventArgs? e)
	{
		if (MediaElement.Volume >= 0)
		{
			if (MediaElement.Volume < .1)
			{
				MediaElement.Volume = 0;

				return;
			}

			MediaElement.Volume -= .1;
		}
	}

	void OnVolumePlusClicked(object? sender, EventArgs? e)
	{
		if (MediaElement.Volume < 1)
		{
			if (MediaElement.Volume > .9)
			{
				MediaElement.Volume = 1;

				return;
			}

			MediaElement.Volume += .1;
		}
	}

	void OnPlayClicked(object? sender, EventArgs? e)
	{
		MediaElement.Play();
	}

	void OnPauseClicked(object? sender, EventArgs? e)
	{
		MediaElement.Pause();
	}

	void OnStopClicked(object? sender, EventArgs? e)
	{
		MediaElement.Stop();
	}

	void OnMuteClicked(object? sender, EventArgs? e)
	{
		MediaElement.ShouldMute = !MediaElement.ShouldMute;
	}

	async void Slider_DragCompleted(object? sender, EventArgs? e)
	{
		ArgumentNullException.ThrowIfNull(sender);

		var newValue = ((Slider)sender).Value;
		await MediaElement.SeekTo(TimeSpan.FromSeconds(newValue), CancellationToken.None);

		MediaElement.Play();
	}

	void Slider_DragStarted(object? sender, EventArgs? e)
	{
		MediaElement.Pause();
	}

	async void CustomUrlLoadButtonClicked(object? sender, EventArgs? e)
	{
		if (string.IsNullOrWhiteSpace(CustomSourceEntry.Text))
		{
			await DisplayAlertAsync("Error Loading URL Source", "No value was found to load as a media source. " +
																"When you do enter a value, make sure it's a valid URL.",
				"OK");

			return;
		}

		// UriMediaSource only accepts an absolute URI
		if (!Uri.TryCreate(CustomSourceEntry.Text.Trim(), UriKind.Absolute, out var customUri))
		{
			await DisplayAlertAsync("Error Loading URL Source", $"\"{CustomSourceEntry.Text}\" is not a valid URL. " +
																"Enter an absolute URL, for example https://example.com/video.mp4.",
				"OK");

			return;
		}

		var customSource = new UriMediaSource { Uri = customUri };
		MediaElement.Source = customSource;
	}

	void AddHeaderClicked(object? sender, EventArgs? e)
	{
		if (MediaElement.Source is UriMediaSource uriMediaSource)
		{
			var name = HeaderNameEntry.Text?.Trim();
			var value = HeaderValueEntry.Text?.Trim();

			if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(value))
			{
				return;
			}

			uriMediaSource.HttpHeaders[name] = value;
			UpdateHeadersSummary(uriMediaSource);
		}

		HeaderNameEntry.Text = string.Empty;
		HeaderValueEntry.Text = string.Empty;
	}

	void ClearHeadersClicked(object? sender, EventArgs? e)
	{
		if (MediaElement.Source is UriMediaSource uriMediaSource)
		{
			ClearHeaders(uriMediaSource);
		}
	}

	void CustomHeadersToggled(object? sender, ToggledEventArgs e)
	{
		HeadersPanel.IsVisible = e.Value;
		if (!e.Value)
		{
			if (MediaElement.Source is UriMediaSource uriMediaSource)
			{
				ClearHeaders(uriMediaSource);
			}
		}
	}

	void ClearHeaders(in UriMediaSource uriMediaSource)
	{
		uriMediaSource.HttpHeaders.Clear();
		UpdateHeadersSummary(uriMediaSource);

		logger.LogInformation("Custom HTTP headers cleared.");
	}

	void UpdateHeadersSummary(MediaSource? mediaSource)
	{
		HeadersSummaryLabel.Text = mediaSource switch
		{
			UriMediaSource { HttpHeaders.Count: > 0 } uriMediaSource => string.Join(", ", uriMediaSource.HttpHeaders.Keys),
			UriMediaSource => "No headers defined",
			_ => "Headers apply only to a URL source"
		};
	}

	async void ChangeSourceClicked(object? sender, EventArgs? e)
	{
		const string cancel = "Cancel";

		var result = await DisplayActionSheetAsync("Choose a source", cancel, null,
			loadOnlineMp4, loadHls, loadLocalResource, resetSource, loadMusic, loadMusicWithArtworkFromFile);

		// Cancel, or dismissing the action sheet without a choice, keeps the current source
		if (result is null or cancel)
		{
			return;
		}

		string? artworkFilePath = null;
		if (result is loadMusicWithArtworkFromFile)
		{
			artworkFilePath = await PickArtworkFileAsync();

			if (artworkFilePath is null)
			{
				return;
			}
		}

		MediaElement.Stop();
		MediaElement.Source = null;

		switch (result)
		{
			case loadOnlineMp4:
				MediaElement.MetadataTitle = "Big Buck Bunny";
				MediaElement.MetadataArtworkSource = MediaSource.FromUri(botImageUrl);
				MediaElement.MetadataArtist = "Big Buck Bunny Album";
				var mp4Source = new UriMediaSource { Uri = new Uri(StreamingUrls.BuckBunny) };
				MediaElement.Source = mp4Source;
				return;

			case loadHls:
				MediaElement.MetadataArtist = "HLS Album";
				MediaElement.MetadataArtworkSource = MediaSource.FromUri(botImageUrl);
				MediaElement.MetadataTitle = "HLS Title";
				var hlsSource = new UriMediaSource { Uri = new Uri(StreamingUrls.HlsTestStream) };
				MediaElement.Source = hlsSource;
				return;

			case resetSource:
				MediaElement.MetadataArtworkSource = null;
				MediaElement.MetadataTitle = string.Empty;
				MediaElement.MetadataArtist = string.Empty;
				MediaElement.Source = null;
				return;

			case loadLocalResource:
				MediaElement.MetadataArtworkSource = MediaSource.FromResource("dotnet_bot.png");
				MediaElement.MetadataTitle = "Local Resource Title";
				MediaElement.MetadataArtist = "Local Resource Album";

				if (DeviceInfo.Platform == DevicePlatform.MacCatalyst
					|| DeviceInfo.Platform == DevicePlatform.iOS)
				{
					MediaElement.Source = MediaSource.FromResource("AppleVideo.mp4");
				}
				else if (DeviceInfo.Platform == DevicePlatform.Android)
				{
					MediaElement.Source = MediaSource.FromResource("AndroidVideo.mp4");
				}
				else if (DeviceInfo.Platform == DevicePlatform.WinUI)
				{
					MediaElement.Source = MediaSource.FromResource("WindowsVideo.mp4");
				}

				return;

			case loadMusic:
				MediaElement.MetadataTitle = "HAL 9000";
				MediaElement.MetadataArtist = "HAL 9000 Album";
				MediaElement.MetadataArtworkSource = MediaSource.FromUri(botImageUrl);
				var musicSource = new UriMediaSource { Uri = new Uri(StreamingUrls.Hal9000Audio) };
				MediaElement.Source = musicSource;
				return;

			case loadMusicWithArtworkFromFile when artworkFilePath is not null:
				MediaElement.MetadataTitle = "HAL 9000";
				MediaElement.MetadataArtist = "HAL 9000 Album";
				MediaElement.MetadataArtworkSource = MediaSource.FromFile(artworkFilePath);
				MediaElement.Source = new UriMediaSource { Uri = new Uri(StreamingUrls.Hal9000Audio) };
				return;
		}
	}

	// FileResult.FullPath is not always a file the app can open (a document provider on Android can give content), so the picked image is read
	// through its stream and copied to a file in the app's cache, which replaces the copy of the previous pick
	async Task<string?> PickArtworkFileAsync()
	{
		try
		{
			if (await FilePicker.Default.PickAsync(new PickOptions
			{
				FileTypes = FilePickerFileType.Images,
				PickerTitle = "Please select an image file"
			}) is not FileResult artworkFile)
			{
				return null;
			}

			var artworkFilePath = Path.Combine(fileSystem.CacheDirectory, "picked-artwork" + Path.GetExtension(artworkFile.FileName));
			await using (var pickedStream = await artworkFile.OpenReadAsync())
			await using (var artworkStream = File.Create(artworkFilePath))
			{
				await pickedStream.CopyToAsync(artworkStream);
			}

			if (cachedPickedArtworkFilePath is not null && cachedPickedArtworkFilePath != artworkFilePath)
			{
				File.Delete(cachedPickedArtworkFilePath);
			}

			return cachedPickedArtworkFilePath = artworkFilePath;
		}
		catch (Exception ex)
		{
			logger.LogError(ex, "Unable to pick the artwork file");
			return null;
		}
	}

	void ChangeArtworkClicked(object? sender, EventArgs? e)
	{
		MediaElement.MetadataArtworkSource = MediaElement.MetadataArtworkSource is UriMediaSource
			? MediaSource.FromResource("dotnet_bot.png")
			: MediaSource.FromUri(botImageUrl);
	}

	async void ChangeAspectClicked(object? sender, EventArgs? e)
	{
		const string cancel = "Cancel";

		var resultAspect = await DisplayActionSheetAsync(
			"Choose aspect ratio",
			cancel,
			null,
			Aspect.AspectFit.ToString(),
			Aspect.AspectFill.ToString(),
			Aspect.Fill.ToString());

		if (resultAspect is null or cancel)
		{
			return;
		}

		if (!Enum.TryParse(typeof(Aspect), resultAspect, true, out var aspectEnum))
		{
			await DisplayAlertAsync("Error", "There was an error determining the selected aspect", "OK");

			return;
		}

		MediaElement.Aspect = (Aspect)aspectEnum;
	}

	void OnAudioInterruptionModeChanged(object? sender, EventArgs e)
	{
		if (AudioInterruptionPicker.SelectedIndex >= 0)
		{
			MediaElement.AudioInterruptionMode = (AudioInterruptionMode)AudioInterruptionPicker.SelectedIndex;
		}
	}

	async void DisplayPopup(object? sender, EventArgs? e)
	{
		MediaElement.Pause();

		MediaSource source;

		if (deviceInfo.Platform == DevicePlatform.Android)
		{
			source = MediaSource.FromResource("AndroidVideo.mp4");
		}
		else if (deviceInfo.Platform == DevicePlatform.MacCatalyst
				 || deviceInfo.Platform == DevicePlatform.iOS
				 || deviceInfo.Platform == DevicePlatform.macOS)
		{
			source = MediaSource.FromResource("AppleVideo.mp4");
		}
		else
		{
			source = MediaSource.FromResource("WindowsVideo.mp4");
		}

		var popupMediaElement = new MediaElement
		{
			WidthRequest = 600,
			HeightRequest = 400,
			Source = source,
			MetadataArtworkSource = MediaSource.FromUri(botImageUrl),
			ShouldAutoPlay = true,
			ShouldShowPlaybackControls = true,
		};

		await this.ShowPopupAsync(popupMediaElement);

		// The Popup has closed: release the player of its MediaElement (on Android also its media session and notification)
		popupMediaElement.Stop();
		popupMediaElement.Handler?.DisconnectHandler();
	}
}