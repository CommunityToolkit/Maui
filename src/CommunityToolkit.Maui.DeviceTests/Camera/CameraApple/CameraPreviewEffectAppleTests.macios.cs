using System.Runtime.CompilerServices;
using AVFoundation;
using CommunityToolkit.Maui.Core;
using CoreImage;
using MetalKit;

namespace CommunityToolkit.Maui.DeviceTests;

// Like CameraScenarioAppleTests, the manager attaches the scenario to a FakeCaptureSession through the same private methods that a preview start and stop call.
[Category(TestCategory.CameraApple)]
[Collection(TestCollections.DisableParallelization)]
public class CameraPreviewEffectAppleTests : CameraHandlerTestBase
{
	[Fact]
	public async Task PreviewEffectOutputIsAddedBeforeOnAttachedAndRemovedBeforeOnDetached()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var events = new List<string>();
			using var scope = new AppleCameraManagerScope(MauiContext);
			var previewView = scope.Manager.CreatePlatformView();
			var session = new FakeCaptureSession { Timeline = events };
			scope.Access.CaptureSession = session;
			scope.View.SelectedCamera = AppleFakeCameras.WithoutCaptureDevice("fake-preview-effect-camera", CameraPosition.Front);
			using var scenario = new RecordingPreviewEffectScenario(events);
			scope.View.Scenario = scenario;

			AttachScenario(scope.Manager, session);

			Assert.Equal(["session:add-output", "attached"], events);
			Assert.IsType<AVCaptureVideoDataOutput>(Assert.Single(session.Outputs));
			Assert.Single(previewView.Subviews.OfType<MTKView>());

			DetachScenario(scope.Manager);

			Assert.Equal(["session:add-output", "attached", "session:remove-output", "detached"], events);
			Assert.Empty(session.Outputs);
			Assert.Empty(previewView.Subviews.OfType<MTKView>());
		});
	}

	[Fact]
	public async Task OutputThatTheSessionCannotAddIsReportedAndRunsNoAppHook()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var events = new List<string>();
			using var scope = new AppleCameraManagerScope(MauiContext);
			var previewView = scope.Manager.CreatePlatformView();
			var session = new FakeCaptureSession { Timeline = events, CanAddOutputResult = false };
			scope.Access.CaptureSession = session;
			scope.View.SelectedCamera = AppleFakeCameras.WithoutCaptureDevice("fake-preview-effect-camera");
			using var scenario = new RecordingPreviewEffectScenario(events);
			scope.View.Scenario = scenario;
			using var errors = new CameraErrorRecorder(scope.View);

			AttachScenario(scope.Manager, session);
			ReportPendingAttachFailure(scope.Manager);

			var error = Assert.IsType<CameraScenarioException>(Assert.Single(errors.Errors));
			Assert.Same(scenario, error.Scenario);
			Assert.Equal((0, 0), (scenario.AttachCount, scenario.DetachCount));
			Assert.Empty(session.Outputs);
			Assert.Empty(previewView.Subviews.OfType<MTKView>());
		});
	}

	[Fact]
	public async Task ThrowingOnAttachedIsReportedAndLeavesNoOutputOrView()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var events = new List<string>();
			using var scope = new AppleCameraManagerScope(MauiContext);
			var previewView = scope.Manager.CreatePlatformView();
			var session = new FakeCaptureSession { Timeline = events };
			scope.Access.CaptureSession = session;
			scope.View.SelectedCamera = AppleFakeCameras.WithoutCaptureDevice("fake-preview-effect-camera");
			using var scenario = new RecordingPreviewEffectScenario(events) { ThrowsInOnAttached = true };
			scope.View.Scenario = scenario;
			using var errors = new CameraErrorRecorder(scope.View);

			AttachScenario(scope.Manager, session);
			ReportPendingAttachFailure(scope.Manager);

			var error = Assert.IsType<CameraScenarioException>(Assert.Single(errors.Errors));
			Assert.Same(scenario, error.Scenario);
			Assert.Equal((1, 1), (scenario.AttachCount, scenario.DetachCount));
			Assert.Empty(session.Outputs);
			Assert.Empty(previewView.Subviews.OfType<MTKView>());
		});
	}

	[UnsafeAccessor(UnsafeAccessorKind.Method)]
	static extern void AttachScenario(CameraManager manager, AVCaptureSession session);

	[UnsafeAccessor(UnsafeAccessorKind.Method)]
	static extern void ReportPendingAttachFailure(CameraManager manager);

	[UnsafeAccessor(UnsafeAccessorKind.Method)]
	static extern void DetachScenario(CameraManager manager);

	sealed class RecordingPreviewEffectScenario(List<string> events) : PreviewEffectCameraScenario, IDisposable
	{
		public bool ThrowsInOnAttached { get; init; }
		public int AttachCount { get; private set; }
		public int DetachCount { get; private set; }

		public void Dispose()
		{
		}

		public override CIImage? ApplyPreviewEffect(CIImage frame) => null;

		protected override void OnAttached()
		{
			AttachCount++;
			events.Add("attached");
			if (ThrowsInOnAttached)
			{
				throw new InvalidOperationException("Test OnAttached failure.");
			}
		}

		protected override void OnDetached()
		{
			DetachCount++;
			events.Add("detached");
		}
	}
}