using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Enum for <see cref="MediaElement"/> view type on Android
/// </summary>
public enum AndroidViewType
{
	/// <summary>
	/// Create MediaElement on Android using SurfaceView
	/// </summary>
	/// <remarks>On Android 8.0 through 10 (API 26 through 29), removing a MediaElement that uses a SurfaceView can crash the app. Later Android versions do not have this problem.</remarks>
	SurfaceView,

	/// <summary>
	/// Create MediaElement on Android using TextureView
	/// </summary>
	TextureView
}