using CommunityToolkit.Maui.Core;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CommunityToolkit.Maui.Sample.ViewModels.Views;

public partial class MediaElementAudioInterruptionViewModel : BaseViewModel
{
	public IReadOnlyList<AudioInterruptionMode> AudioInterruptionModes { get; } = Enum.GetValues<AudioInterruptionMode>();

	[ObservableProperty]
	public partial AudioInterruptionMode SelectedAudioInterruptionMode { get; set; } = AudioInterruptionMode.InterruptWhenAudible;
}