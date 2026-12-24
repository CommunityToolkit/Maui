using System.Runtime.InteropServices;
using AVFoundation;
using CoreFoundation;
using CoreGraphics;
using CoreImage;
using CoreVideo;
using ImageIO;
using Metal;
using MetalKit;
using UIKit;

namespace CommunityToolkit.Maui.Core;

// Holds only the newest camera frame: the display link draws at most 30 frames a second, so older ones are of no use
sealed class PreviewFrameReceiver : IDisposable
{
	readonly object gate = new();
	CIImage? latestFrame;
	bool isStopped;

	// Capture queue
	public void ReceiveFrame(CVPixelBuffer pixels)
	{
		lock (gate)
		{
			if (isStopped)
			{
				return;
			}

			latestFrame?.Dispose();
			latestFrame = CIImage.FromImageBuffer(pixels);
		}
	}

	// Main thread
	public CIImage? TakeFrame()
	{
		lock (gate)
		{
			var frame = latestFrame;
			latestFrame = null;
			return frame;
		}
	}

	public void Stop()
	{
		lock (gate)
		{
			isStopped = true;
			latestFrame?.Dispose();
			latestFrame = null;
		}
	}

	public void Dispose() => Stop();
}

// Draws the camera frames that the effect changed in a Metal view above the preview layer
sealed class PreviewEffectRenderer(
	IMTLDevice device,
	PreviewFrameReceiver receiver,
	CameraPreviewEffect initialEffect,
	CameraPreviewEffectFailureReporter initialFailureReporter,
	int connectionAngle,
	Func<AVCaptureVideoPreviewLayer?> getPreviewLayer) : MTKViewDelegate
{
	readonly IMTLCommandQueue commandQueue = device.CreateCommandQueue()
		?? throw new CameraException("Unable to create the camera preview command queue.");
	readonly CGColorSpace colorSpace = CGColorSpace.CreateSrgb()
		?? throw new CameraException("Unable to create an sRGB color space.");
	readonly CIContext context = CreateContext(device);

	CameraPreviewEffect effect = initialEffect;
	CameraPreviewEffectFailureReporter failureReporter = initialFailureReporter;
	MTKView? view;
	bool hasFailed;

	public MTKView? View => view;

	public void Attach(UIView host)
	{
		view = new MTKView(host.Bounds, device)
		{
			AutoresizingMask = UIViewAutoresizing.FlexibleDimensions,
			UserInteractionEnabled = false,
			FramebufferOnly = false,
			Delegate = this,
			PreferredFramesPerSecond = 30,
			// Hidden until the first presented frame, so that the unfiltered preview shows through instead of a black flash
			Hidden = true,
			Paused = true
		};
		host.AddSubview(view);
		effect.PreviewEffectInvalidated += OnPreviewEffectInvalidated;
		view.Paused = false;
	}

	public void SwapEffect(CameraPreviewEffect newEffect, CameraPreviewEffectFailureReporter newFailureReporter)
	{
		effect.PreviewEffectInvalidated -= OnPreviewEffectInvalidated;
		effect = newEffect;
		failureReporter = newFailureReporter;
		effect.PreviewEffectInvalidated += OnPreviewEffectInvalidated;
		Resume();
	}

	public void Detach()
	{
		effect.PreviewEffectInvalidated -= OnPreviewEffectInvalidated;
		if (view is not null)
		{
			view.Paused = true;
			view.Delegate = null;
			view.RemoveFromSuperview();
			view.Dispose();
			view = null;
		}

		Dispose();
	}

	// Resumes after a failure: the app's invalidation says that the effect works again
	void OnPreviewEffectInvalidated() => Resume();

	void Resume()
	{
		if (!hasFailed || view is null)
		{
			return;
		}

		hasFailed = false;
		view.Paused = false;
	}

	public override void DrawableSizeWillChange(MTKView view, CGSize size)
	{
	}

	public override void Draw(MTKView view)
	{
		if (hasFailed)
		{
			return;
		}

		try
		{
			using var frame = receiver.TakeFrame();
			if (frame is null || view.CurrentDrawable is not CoreAnimation.ICAMetalDrawable drawable)
			{
				return;
			}

			var (rotation, isMirrored) = GetPreviewOrientation();
			var orientedFrame = OrientPreviewFrame(frame, rotation, isMirrored);
			using var ownedOrientedFrame = ReferenceEquals(orientedFrame, frame) ? null : orientedFrame;
			var transformed = effect.ApplyPreviewEffect(orientedFrame);
			using var ownedResult = transformed is null || ReferenceEquals(transformed, orientedFrame) ? null : transformed;
			using var cropped = ownedResult?.ImageByCroppingToRect(orientedFrame.Extent);
			var image = cropped ?? orientedFrame;
			var bounds = new CGRect(0, 0, (double)drawable.Texture.Width, (double)drawable.Texture.Height);
			using var viewfinderImage = CreateViewfinderImage(image, orientedFrame.Extent, bounds);
			using var commandBuffer = commandQueue.CommandBuffer()
				?? throw new CameraException("Unable to create a camera preview command buffer.");
			context.Render(viewfinderImage, drawable.Texture, commandBuffer, bounds, colorSpace);
			commandBuffer.PresentDrawable(drawable);
			commandBuffer.Commit();
			view.Hidden = false;
		}
		catch (Exception exception)
		{
			hasFailed = true;
			view.Paused = true;
			view.Hidden = true;
			var reporter = failureReporter;
			// Posted so that an ErrorOccurred handler that stops the preview doesn't dispose this renderer inside Draw
			DispatchQueue.MainQueue.DispatchAsync(() => reporter.ReportEffectFailure(exception));
		}
	}

	// Follows the preview layer, so that turning an effect on or off doesn't move or resize the picture. The scale comes from the frame, not from the effect's
	// result. The bars are part of the image because the Metal view covers those of the layer, and Metal reuses its drawables
	internal CIImage CreateViewfinderImage(CIImage image, CGRect frameExtent, CGRect bounds)
	{
		var previewLayer = getPreviewLayer();
		var widthScale = bounds.Width / frameExtent.Width;
		var heightScale = bounds.Height / frameExtent.Height;
		var scale = (NFloat)(previewLayer?.VideoGravity is AVLayerVideoGravity.ResizeAspectFill ? Math.Max(widthScale, heightScale) : Math.Min(widthScale, heightScale));
		using var scaled = image.ImageByApplyingTransform(CGAffineTransform.MakeScale(scale, scale));
		using var centered = scaled.ImageByApplyingTransform(CGAffineTransform.MakeTranslation(
			bounds.GetMidX() - scaled.Extent.GetMidX(), bounds.GetMidY() - scaled.Extent.GetMidY()));
		using var layerColor = previewLayer?.BackgroundColor;
		using var barColor = layerColor is null ? new CIColor(0, 0, 0) : new CIColor(layerColor);
		using var bars = new CIImage(barColor);
		return centered.CreateByCompositingOverImage(bars);
	}

	// The preview layer's own connection decides how the viewfinder shows the camera, so the effect's frame follows it, also on Mac Catalyst
	(CameraFrameRotation Rotation, bool IsMirrored) GetPreviewOrientation()
	{
		if (getPreviewLayer()?.Connection is not AVCaptureConnection connection)
		{
			return (CameraFrameRotation.None, false);
		}

		var previewAngle = OperatingSystem.IsIOSVersionAtLeast(17) || OperatingSystem.IsMacCatalystVersionAtLeast(17)
			? (int)Math.Round((double)connection.VideoRotationAngle)
			: CameraManager.GetRotationAngle(connection.VideoOrientation);
		return (CameraFrame.GetFrameRotation(previewAngle, connectionAngle), connection.VideoMirrored);
	}

	// Both calls are lazy transforms: no pixels move until the frame is rendered
	internal static CIImage OrientPreviewFrame(CIImage frame, CameraFrameRotation rotation, bool isMirrored)
	{
		var orientation = rotation switch
		{
			CameraFrameRotation.Clockwise90Degrees => CGImagePropertyOrientation.Right,
			CameraFrameRotation.Clockwise180Degrees => CGImagePropertyOrientation.Down,
			CameraFrameRotation.Clockwise270Degrees => CGImagePropertyOrientation.Left,
			_ => CGImagePropertyOrientation.Up
		};
		var rotated = orientation is CGImagePropertyOrientation.Up ? frame : frame.CreateByApplyingOrientation(orientation);
		if (!isMirrored)
		{
			return rotated;
		}

		var mirrored = rotated.CreateByApplyingOrientation(CGImagePropertyOrientation.UpMirrored);
		if (!ReferenceEquals(rotated, frame))
		{
			rotated.Dispose();
		}

		return mirrored;
	}

	static CIContext CreateContext(IMTLDevice device)
	{
		using var workingColorSpace = CGColorSpace.CreateSrgb()
			?? throw new CameraException("Unable to create an sRGB color space.");
		return CIContext.FromMetalDevice(device, new CIContextOptions { WorkingColorSpace = workingColorSpace })
			?? throw new CameraException("Unable to create the camera preview render context.");
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			context.Dispose();
			colorSpace.Dispose();
			commandQueue.Dispose();
		}

		base.Dispose(disposing);
	}
}