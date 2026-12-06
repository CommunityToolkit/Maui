using CommunityToolkit.Maui.Sample.Models;

namespace CommunityToolkit.Maui.Sample.ViewModels.Views;

public sealed partial class ViewsGalleryViewModel() : BaseGalleryViewModel(
[
	SectionModel.Create<AvatarViewsViewModel>("AvatarViews Page", Colors.Red, "A page demonstrating multiple different AvatarViews"),
	SectionModel.Create<CameraViewViewModel>("CameraView Page", Colors.Red, "CameraView is a view for displaying camera output."),
	SectionModel.Create<CameraViewWithColorDetectionViewModel>("CameraView with Color Detection", Colors.Red, "Match 100 named colors in live camera frames using overlapping hue ranges and black and white detection, without an image decoder or ML model."),
	SectionModel.Create<CameraViewWithObjectDetectionViewModel>("CameraView with Object Detection", Colors.Red, "Detect objects in live camera frames using on-device ONNX inference."),
	SectionModel.Create<CameraViewWithImageClassificationViewModel>("CameraView with Image Classification", Colors.Red, "Classify live camera frames using SqueezeNet 1.1 and display the top ImageNet label and probability."),
	SectionModel.Create<PlatformSpecificBarcodeScanningViewModel>("Platform Barcode Scanning", Colors.Red, "Scan barcodes using native camera APIs."),
	SectionModel.Create<SharedBarcodeScanningViewModel>("Shared Barcode Scanning", Colors.Red, "Scan barcodes using shared camera frame analysis."),
	SectionModel.Create<ColorPickerViewModel>("ColorPicker", Colors.Red, "ColorPicker shows a color and lets the user pick another one with the platform color picker."),
	SectionModel.Create<DrawingViewViewModel>("DrawingView", Colors.Red, "DrawingView provides a canvas for users to \"paint\" on the screen. The drawing can also be captured and displayed as an Image."),
	SectionModel.Create<ExpanderViewModel>("Expander Page", Colors.Red, "Expander allows collapse and expand content."),
	SectionModel.Create<LazyViewViewModel>("LazyView", Colors.Red, "LazyView is a view that allows you to load its children in a delayed manner."),
	SectionModel.Create<MediaElementsViewModel>("MediaElements Page", Colors.Red, "A page demonstrating multiple different MediaElements"),
	SectionModel.Create<RatingViewsViewModel>("RatingViews Page", Colors.Red, "A page demonstrating multiple different RatingViews"),
	SectionModel.Create<SegmentedControlPageViewModel>("SegmentedControl", Colors.Red, "SegmentedControl shows a row of mutually exclusive segments, using the native segmented control of each platform."),
	SectionModel.Create<SemanticOrderViewPageViewModel>("Semantic Order View", Colors.Red, "SemanticOrderView allows developers to indicate the focus order of visible controls when a user is navigating via TalkBack (Android), VoiceOver (iOS) or the Tab key (Windows)."),
	SectionModel.Create<PopupsViewModel>("Popups Page", Colors.Red, "A page demonstrating multiple different Popups")
]);