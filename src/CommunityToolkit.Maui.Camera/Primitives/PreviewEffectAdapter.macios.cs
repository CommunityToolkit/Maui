using System.Runtime.InteropServices;
using AVFoundation;
using CoreFoundation;
using CoreGraphics;
using CoreImage;
using CoreMedia;
using CoreVideo;
using Metal;
using MetalKit;
using UIKit;

namespace CommunityToolkit.Maui.Core;

sealed class PreviewEffectAdapter(
	PreviewEffectCameraScenario scenario,
	CameraScenarioFailureReporter failureReporter,
	UIView host,
	Func<AVCaptureVideoOrientation> getVideoOrientation) : PlatformCameraScenario, IDisposable
{
	AVCaptureVideoDataOutput? output;
	DispatchQueue? captureQueue;
	FrameReceiver? receiver;
	MTKView? view;
	Renderer? renderer;
	bool isFrontCamera;

	protected override AVCaptureOutput CreateCaptureOutput(PlatformCameraSession session)
	{
		isFrontCamera = session.Camera.Position is CameraPosition.Front;
		var device = MTLDevice.SystemDefault ?? throw new CameraException("Metal is unavailable for the camera preview.");
		try
		{
			output = new AVCaptureVideoDataOutput { AlwaysDiscardsLateVideoFrames = true };
			captureQueue = new DispatchQueue("CommunityToolkit.Maui.Camera.PreviewEffect");
			receiver = new FrameReceiver();
			renderer = new Renderer(device, receiver, scenario, failureReporter);
			view = new MTKView(host.Bounds, device)
			{
				AutoresizingMask = UIViewAutoresizing.FlexibleDimensions,
				UserInteractionEnabled = false,
				FramebufferOnly = false,
				Delegate = renderer,
				PreferredFramesPerSecond = 30,
				Paused = true
			};
		}
		catch
		{
			Dispose();
			throw;
		}

		return output;
	}

	protected override void OnAttached()
	{
		if (output is null || receiver is null || view is null)
		{
			return;
		}

		UpdateConnection(getVideoOrientation());
		scenario.AttachToSession();
		view.Frame = host.Bounds;
		host.AddSubview(view);
		view.Paused = false;
		output.SetSampleBufferDelegate(receiver, captureQueue);
	}

	protected override void OnDetached()
	{
		Dispose();
		scenario.DetachFromSession();
	}

	// Also runs when the session could not add the output, so every member can be missing
	public void Dispose()
	{
		output?.SetSampleBufferDelegate(null, null);
		receiver?.Stop();
		captureQueue?.DispatchSync(static () => { });
		if (view is not null)
		{
			view.Paused = true;
			view.Delegate = null;
			view.RemoveFromSuperview();
			view.Dispose();
		}

		renderer?.Dispose();
		receiver?.Dispose();
		output?.Dispose();
		captureQueue?.Dispose();
		view = null;
		renderer = null;
		receiver = null;
		output = null;
		captureQueue = null;
	}

	public void UpdateConnection(AVCaptureVideoOrientation orientation)
	{
		if (output is not null
			&& AVMediaTypes.Video.GetConstant() is Foundation.NSString mediaType
			&& output.ConnectionFromMediaType(mediaType) is AVCaptureConnection connection)
		{
			if (OperatingSystem.IsIOSVersionAtLeast(17) || OperatingSystem.IsMacCatalystVersionAtLeast(17))
			{
				var angle = CameraManager.GetRotationAngle(orientation);
				if (connection.IsVideoRotationAngleSupported(angle))
				{
					connection.VideoRotationAngle = angle;
				}
			}
			else if (connection.SupportsVideoOrientation)
			{
				connection.VideoOrientation = orientation;
			}

			if (connection.SupportsVideoMirroring)
			{
				connection.AutomaticallyAdjustsVideoMirroring = false;
				connection.VideoMirrored = isFrontCamera;
			}
		}
	}

	sealed class FrameReceiver : AVCaptureVideoDataOutputSampleBufferDelegate
	{
		readonly object gate = new();
		CIImage? latestFrame;
		bool isStopped;

		public override void DidOutputSampleBuffer(AVCaptureOutput captureOutput, CMSampleBuffer sampleBuffer, AVCaptureConnection connection)
		{
			using (sampleBuffer)
			using (var buffer = sampleBuffer.GetImageBuffer())
			{
				if (buffer is not CVPixelBuffer pixels)
				{
					return;
				}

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
		}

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
	}

	sealed class Renderer(IMTLDevice device, FrameReceiver receiver, PreviewEffectCameraScenario scenario, CameraScenarioFailureReporter failureReporter) : MTKViewDelegate
	{
		readonly IMTLCommandQueue commandQueue = device.CreateCommandQueue()
			?? throw new CameraException("Unable to create the camera preview command queue.");
		readonly CGColorSpace colorSpace = CGColorSpace.CreateSrgb()
			?? throw new CameraException("Unable to create an sRGB color space.");
		readonly CIContext context = CreateContext(device);

		public override void DrawableSizeWillChange(MTKView view, CGSize size)
		{
		}

		public override void Draw(MTKView view)
		{
			try
			{
				using var frame = receiver.TakeFrame();
				if (frame is null || view.CurrentDrawable is not CoreAnimation.ICAMetalDrawable drawable)
				{
					return;
				}

				var transformed = scenario.ApplyPreviewEffect(frame);
				using var ownedImage = ReferenceEquals(transformed, frame) ? null : transformed;
				using var cropped = ownedImage?.ImageByCroppingToRect(frame.Extent);
				var image = cropped ?? frame;
				var bounds = new CGRect(0, 0, (double)drawable.Texture.Width, (double)drawable.Texture.Height);
				var extent = image.Extent;
				var scale = (NFloat)Math.Max(bounds.Width / extent.Width, bounds.Height / extent.Height);
				using var scaled = image.ImageByApplyingTransform(CGAffineTransform.MakeScale(scale, scale));
				using var centered = scaled.ImageByApplyingTransform(CGAffineTransform.MakeTranslation(
					bounds.GetMidX() - scaled.Extent.GetMidX(), bounds.GetMidY() - scaled.Extent.GetMidY()));
				using var commandBuffer = commandQueue.CommandBuffer()
					?? throw new CameraException("Unable to create a camera preview command buffer.");
				context.Render(centered, drawable.Texture, commandBuffer, bounds, colorSpace);
				commandBuffer.PresentDrawable(drawable);
				commandBuffer.Commit();
				failureReporter.RecordFrameSuccess();
			}
			catch (Exception exception)
			{
				view.Paused = true;
				view.Hidden = true;
				// Posted so that an ErrorOccurred handler that stops the preview doesn't dispose this renderer inside Draw
				DispatchQueue.MainQueue.DispatchAsync(() => failureReporter.ReportPreviewEffectFailure(exception));
			}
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
}