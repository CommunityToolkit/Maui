using System.Runtime.CompilerServices;
using AVFoundation;
using CommunityToolkit.Maui.Core;
using CoreVideo;
using Foundation;

namespace CommunityToolkit.Maui.DeviceTests;

// A scenario runs without a camera here: the manager attaches it to a FakeCaptureSession through the same private methods that a preview
// start and stop call, and the shared event list shows the order of the session's and the scenario's calls.
[Category(TestCategory.CameraApple)]
[Collection(TestCollections.DisableParallelization)]
public class CameraScenarioAppleTests : CameraHandlerTestBase
{
	[Fact]
	public async Task PlatformScenarioOutputIsAddedBeforeOnAttachedAndRemovedBeforeOnDetached()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var events = new List<string>();
			using var scope = new AppleCameraManagerScope(MauiContext);
			var session = new FakeCaptureSession { Timeline = events };
			scope.Access.CaptureSession = session;
			var camera = AppleFakeCameras.WithoutCaptureDevice("fake-scenario-camera", CameraPosition.Front);
			scope.View.SelectedCamera = camera;
			using var scenario = new RecordingPlatformScenario(events);
			scope.View.Scenario = scenario;

			AttachScenario(scope.Manager, session);

			Assert.Equal(["create", "session:add-output", "attached"], events);
			Assert.Same(camera, scenario.Session?.Camera);
			Assert.Same(scenario.Output, Assert.Single(session.Outputs));

			DetachScenario(scope.Manager);

			Assert.Equal(["create", "session:add-output", "attached", "session:remove-output", "detached"], events);
			Assert.Empty(session.Outputs);
		});
	}

	[Fact]
	public async Task GrayscaleAnalysisRequestsFullRangeLumaWhenTheOutputOffersIt()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			using var scope = new AppleCameraManagerScope(MauiContext);
			var session = new FakeCaptureSession();
			scope.Access.CaptureSession = session;
			scope.View.SelectedCamera = AppleFakeCameras.WithoutCaptureDevice("fake-scenario-camera");
			var scenario = new GrayscaleScenario();
			scope.View.Scenario = scenario;

			AttachScenario(scope.Manager, session);

			var output = Assert.IsType<AVCaptureVideoDataOutput>(Assert.Single(session.Outputs));
			var offersFullRange = output.AvailableVideoCVPixelFormatTypes?.Contains(CVPixelFormatType.CV420YpCbCr8BiPlanarFullRange) is true;
			var requestedFormat = ((NSNumber?)output.WeakVideoSettings?[CVPixelBuffer.PixelFormatTypeKey])?.UInt32Value;
			var expectedFormat = offersFullRange
				? CVPixelFormatType.CV420YpCbCr8BiPlanarFullRange
				: CVPixelFormatType.CV420YpCbCr8BiPlanarVideoRange;
			AotSafeAssert.Equal<uint?>((uint)expectedFormat, requestedFormat);
			DetachScenario(scope.Manager);
		});
	}

	[Fact]
	public async Task SecondManagerWithTheSameScenarioIsRejectedAndTheFirstStaysAttached()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var events = new List<string>();
			using var first = new AppleCameraManagerScope(MauiContext);
			using var second = new AppleCameraManagerScope(MauiContext);
			var firstSession = new FakeCaptureSession { Timeline = events };
			var secondSession = new FakeCaptureSession { Timeline = events };
			first.Access.CaptureSession = firstSession;
			second.Access.CaptureSession = secondSession;
			first.View.SelectedCamera = AppleFakeCameras.WithoutCaptureDevice("fake-scenario-camera");
			second.View.SelectedCamera = AppleFakeCameras.WithoutCaptureDevice("fake-scenario-camera");
			using var scenario = new RecordingPlatformScenario(events);
			first.View.Scenario = scenario;
			second.View.Scenario = scenario;
			using var errors = new CameraErrorRecorder(second.View);

			AttachScenario(first.Manager, firstSession);
			AttachScenario(second.Manager, secondSession);
			ReportPendingAttachFailure(second.Manager);

			var error = Assert.IsType<CameraScenarioException>(Assert.Single(errors.Errors));
			Assert.Same(scenario, error.Scenario);
			Assert.Equal(1, scenario.AttachCount);
			Assert.Equal(0, scenario.DetachCount);
			Assert.Empty(secondSession.Outputs);
			Assert.Single(firstSession.Outputs);

			DetachScenario(first.Manager);
			AttachScenario(second.Manager, secondSession);
			Assert.Single(secondSession.Outputs);
			DetachScenario(second.Manager);
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task OutputThatTheSessionCannotAddIsReportedAndStillDetached(bool createThrows)
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var events = new List<string>();
			using var scope = new AppleCameraManagerScope(MauiContext);
			var session = new FakeCaptureSession { Timeline = events, CanAddOutputResult = createThrows };
			scope.Access.CaptureSession = session;
			scope.View.SelectedCamera = AppleFakeCameras.WithoutCaptureDevice("fake-scenario-camera");
			using var scenario = new RecordingPlatformScenario(events) { ThrowsInCreate = createThrows };
			scope.View.Scenario = scenario;
			using var errors = new CameraErrorRecorder(scope.View);

			AttachScenario(scope.Manager, session);
			ReportPendingAttachFailure(scope.Manager);

			var error = Assert.IsType<CameraScenarioException>(Assert.Single(errors.Errors));
			Assert.Same(scenario, error.Scenario);
			Assert.NotNull(error.InnerException);
			Assert.Equal(0, scenario.AttachCount);
			Assert.Equal(createThrows ? 0 : 1, scenario.DetachCount);
			Assert.Empty(session.Outputs);
			Assert.DoesNotContain("session:add-output", events);
		});
	}

	[Fact]
	public async Task ThrowingOnDetachedIsReportedOnStopButNotOnDispose()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var events = new List<string>();
			using var scope = new AppleCameraManagerScope(MauiContext);
			var session = new FakeCaptureSession { Timeline = events };
			scope.Access.CaptureSession = session;
			scope.View.SelectedCamera = AppleFakeCameras.WithoutCaptureDevice("fake-scenario-camera");
			using var scenario = new RecordingPlatformScenario(events) { ThrowsInDetached = true };
			scope.View.Scenario = scenario;
			using var errors = new CameraErrorRecorder(scope.View);

			AttachScenario(scope.Manager, session);
			DetachScenario(scope.Manager);

			var error = Assert.IsType<CameraScenarioException>(Assert.Single(errors.Errors));
			Assert.Same(scenario, error.Scenario);
			Assert.IsType<InvalidOperationException>(error.InnerException);

			AttachScenario(scope.Manager, session);
			scope.Manager.Dispose();

			Assert.Equal(2, scenario.DetachCount);
			Assert.Single(errors.Errors);
		});
	}

	[Fact]
	public async Task HorizonLevelAngleComesFromTheRotationCoordinator()
	{
		SkipUnlessTheRealOsHasARotationCoordinator();
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			using var scope = new AppleCameraManagerScope(MauiContext);
			scope.Access.RotationCoordinator = new FakeRotationCoordinator(90);

			Assert.Equal(90, GetHorizonLevelRotationAngle(scope.Manager, fallbackAngle: 7));
		});
	}

	[Fact]
	public async Task HorizonLevelAngleIsTheFallbackWithoutARotationCoordinator()
	{
		SkipUnlessTheRealOsHasARotationCoordinator();
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			using var scope = new AppleCameraManagerScope(MauiContext);

			Assert.Equal(7, GetHorizonLevelRotationAngle(scope.Manager, fallbackAngle: 7));
		});
	}

	[Fact]
	public async Task HorizonLevelAngleIsTheFallbackForAReleasedRotationCoordinator()
	{
		SkipUnlessTheRealOsHasARotationCoordinator();
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			using var scope = new AppleCameraManagerScope(MauiContext);
			var coordinator = new FakeRotationCoordinator(90);
			scope.Access.RotationCoordinator = coordinator;
			coordinator.Dispose();

			Assert.Equal(7, GetHorizonLevelRotationAngle(scope.Manager, fallbackAngle: 7));
		});
	}

	[Theory]
	[InlineData(0.0, -1.0, 90)]
	[InlineData(0.0, 1.0, 270)]
	[InlineData(1.0, 0.0, 180)]
	[InlineData(-1.0, 0.0, 0)]
	public async Task HorizonLevelAngleBeforeIos17ComesFromTheAccelerometer(double x, double y, int expectedAngle)
	{
		Skip.If(OperatingSystem.IsMacCatalyst(), "Mac Catalyst has no accelerometer path: its minimum is 17.");
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			using var scope = new AppleCameraManagerScope(MauiContext);
			scope.Access.MotionManager = new FakeMotionManager { Reading = new FakeAccelerometerData(x, y) };

			using (new AppleRuntimeOsVersionOverride(new Version(16, 4)))
			{
				Assert.Equal(expectedAngle, GetHorizonLevelRotationAngle(scope.Manager, fallbackAngle: 7));
			}
		});
	}

	[Fact]
	public async Task HorizonLevelAngleBeforeIos17IsTheFallbackWithoutAnAccelerometerReading()
	{
		Skip.If(OperatingSystem.IsMacCatalyst(), "Mac Catalyst has no accelerometer path: its minimum is 17.");
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			using var scope = new AppleCameraManagerScope(MauiContext);
			scope.Access.MotionManager = new FakeMotionManager();

			using (new AppleRuntimeOsVersionOverride(new Version(16, 4)))
			{
				Assert.Equal(7, GetHorizonLevelRotationAngle(scope.Manager, fallbackAngle: 7));
			}
		});
	}

	[Theory]
	[InlineData(AVCaptureVideoOrientation.LandscapeRight, 0)]
	[InlineData(AVCaptureVideoOrientation.Portrait, 90)]
	[InlineData(AVCaptureVideoOrientation.LandscapeLeft, 180)]
	[InlineData(AVCaptureVideoOrientation.PortraitUpsideDown, 270)]
	public void RotationAngleMapsEveryVideoOrientation(AVCaptureVideoOrientation orientation, int expectedAngle) =>
		Assert.Equal(expectedAngle, GetRotationAngle(null, orientation));

	static void SkipUnlessTheRealOsHasARotationCoordinator() =>
		Skip.IfNot(OperatingSystem.IsIOSVersionAtLeast(17) || OperatingSystem.IsMacCatalystVersionAtLeast(17), "Needs iOS or Mac Catalyst 17 or later (the real OS version): AVCaptureDeviceRotationCoordinator does not exist below it.");

	[UnsafeAccessor(UnsafeAccessorKind.Method)]
	static extern void AttachScenario(CameraManager manager, AVCaptureSession session);

	[UnsafeAccessor(UnsafeAccessorKind.Method)]
	static extern void ReportPendingAttachFailure(CameraManager manager);

	[UnsafeAccessor(UnsafeAccessorKind.Method)]
	static extern void DetachScenario(CameraManager manager);

	[UnsafeAccessor(UnsafeAccessorKind.Method)]
	static extern int GetHorizonLevelRotationAngle(CameraManager manager, int fallbackAngle);

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = nameof(GetRotationAngle))]
	static extern int GetRotationAngle(CameraManager? manager, AVCaptureVideoOrientation orientation);

	sealed class RecordingPlatformScenario(List<string> events) : PlatformCameraScenario, IDisposable
	{
		public PlatformCameraSession? Session { get; private set; }
		public AVCaptureOutput? Output { get; private set; }
		public bool ThrowsInCreate { get; init; }
		public bool ThrowsInDetached { get; init; }
		public int AttachCount { get; private set; }
		public int DetachCount { get; private set; }

		public void Dispose() => Output?.Dispose();

		protected override AVCaptureOutput CreateCaptureOutput(PlatformCameraSession session)
		{
			events.Add("create");
			Session = session;
			if (ThrowsInCreate)
			{
				throw new InvalidOperationException("The output could not be created.");
			}

			Output?.Dispose();
			return Output = new AVCaptureVideoDataOutput();
		}

		protected override void OnAttached()
		{
			AttachCount++;
			events.Add("attached");
		}

		protected override void OnDetached()
		{
			DetachCount++;
			events.Add("detached");
			if (ThrowsInDetached)
			{
				throw new InvalidOperationException("The scenario could not be detached.");
			}
		}
	}

	sealed class GrayscaleScenario : FrameAnalysisCameraScenario
	{
		public override void AnalyzeFrame(CameraFrame frame)
		{
		}
	}
}