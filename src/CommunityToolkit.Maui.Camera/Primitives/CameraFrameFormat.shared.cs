namespace CommunityToolkit.Maui.Core;

/// <summary>
/// The pixel layout of a <see cref="CameraFrame"/>: how the bytes in <see cref="CameraFrame.Pixels"/> describe each pixel.
/// Choose it with <see cref="FrameAnalysisCameraScenario.FrameFormat"/>.
/// </summary>
/// <remarks>
/// <see cref="Gray8"/> is the cheapest, and most barcode and text readers need only brightness. Use <see cref="Bgra8888"/> when you need color.
/// The names match SkiaSharp's <c>SKColorType</c> values, so the pixels can be handed to SkiaSharp without conversion.
/// </remarks>
public enum CameraFrameFormat
{
	/// <summary>No layout. Only an uninitialized (<see langword="default"/>) <see cref="CameraFrame"/> has it; the toolkit never delivers it,
	/// and <see cref="FrameAnalysisCameraScenario.FrameFormat"/> rejects it.</summary>
	Unknown = 0,

	/// <summary>Grayscale: one byte per pixel with its brightness (the luminance, or "Y", that cameras produce). Higher is brighter.</summary>
	/// <remarks>The range depends on the source. Android, and frames the toolkit converts from color, use 0 for black to 255 for white.
	/// iOS, Mac Catalyst, and Windows cameras that send NV12 frames typically use video range, about 16 for black to 235 for white.
	/// Code that compares brightness to fixed thresholds should allow for both.</remarks>
	Gray8 = 1,

	/// <summary>Color: four bytes per pixel, in the order blue, green, red, alpha, each 0 to 255.</summary>
	/// <remarks>This is the byte order of SkiaSharp's <c>SKColorType.Bgra8888</c>, Windows' <c>BitmapPixelFormat.Bgra8</c> and Apple's <c>kCVPixelFormatType_32BGRA</c>.
	/// Camera frames have no transparency: treat alpha as opaque and don't rely on its value.
	/// On Android the toolkit converts each frame from the camera's RGBA output.</remarks>
	Bgra8888 = 2
}
