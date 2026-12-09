using CommunityToolkit.Mvvm.Input;

namespace CommunityToolkit.Maui.Sample.ViewModels.Views;

public partial class CameraViewsViewModel : BaseViewModel
{
	[RelayCommand]
	static Task OpenCameraViewAsync() => Shell.Current.GoToAsync(AppShell.GetPageRoute(typeof(CameraViewViewModel)));

	[RelayCommand]
	static Task OpenPlatformBarcodeScanningAsync() => Shell.Current.GoToAsync(AppShell.GetPageRoute(typeof(PlatformSpecificBarcodeScanningViewModel)));

	[RelayCommand]
	static Task OpenSharedBarcodeScanningAsync() => Shell.Current.GoToAsync(AppShell.GetPageRoute(typeof(SharedBarcodeScanningViewModel)));

	[RelayCommand]
	static Task OpenObjectDetectionAsync() => Shell.Current.GoToAsync(AppShell.GetPageRoute(typeof(ObjectDetectionViewModel)));

	[RelayCommand]
	static Task OpenImageClassificationAsync() => Shell.Current.GoToAsync(AppShell.GetPageRoute(typeof(ImageClassificationViewModel)));
}