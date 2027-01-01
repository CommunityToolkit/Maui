using CommunityToolkit.Maui.Sample.ViewModels.Views;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

public partial class MediaElementAudioInterruptionPage : BasePage<MediaElementAudioInterruptionViewModel>
{
	public MediaElementAudioInterruptionPage(MediaElementAudioInterruptionViewModel viewModel, IDeviceInfo deviceInfo) : base(viewModel)
	{
		InitializeComponent();

		// A video with a sound track, so that the user hears what Unmute does
		MediaElement.Source = MediaSource.FromResource(GetVideoFileName(deviceInfo.Platform));
	}

	protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
	{
		base.OnNavigatedFrom(args);
		MediaElement.Stop();

		// Shell keeps the page, and shows it again with this MediaElement, when the user comes back from another flyout item
		if (args.NavigationType is NavigationType.Pop or NavigationType.PopToRoot or NavigationType.Remove)
		{
			MediaElement.Handler?.DisconnectHandler();
		}
	}

	static string GetVideoFileName(DevicePlatform platform)
	{
		if (platform == DevicePlatform.Android)
		{
			return "AndroidVideo.mp4";
		}

		return platform == DevicePlatform.WinUI ? "WindowsVideo.mp4" : "AppleVideo.mp4";
	}

	void OnMuteClicked(object? sender, EventArgs? e)
	{
		MediaElement.ShouldMute = !MediaElement.ShouldMute;
	}
}