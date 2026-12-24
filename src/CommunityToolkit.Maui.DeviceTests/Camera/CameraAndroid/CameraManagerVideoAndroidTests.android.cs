using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Android.Runtime;
using Android.Views;
using AndroidX.Camera.Core;
using AndroidX.Camera.Core.ResolutionSelector;
using AndroidX.Camera.Extensions;
using AndroidX.Camera.Video;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using CameraInfo = CommunityToolkit.Maui.Core.CameraInfo;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.CameraManagerAndroid)]
[Collection(TestCollections.PermanentAndroidGrants)]
public partial class CameraManagerVideoAndroidTests : CameraAndroidTestBase
{
	static async Task<byte[]> StopAndReadAsync(ManagerSession session, Stream expected)
	{
		var stopped = await session.Manager.StopVideoRecording(CancellationToken.None).WaitAsync(CameraTimeout);
		Assert.Same(expected, stopped);
		return expected is MemoryStream memory ? memory.ToArray() : throw new InvalidOperationException("Expected a MemoryStream.");
	}

	// The event, its RecordingStats, AudioStats and OutputResults only have package-private factories (only CameraX creates them), which
	// JNI calls regardless of Java access. This way CameraConsumer reads the real hasError(), getError() and getCause() of the event.
	static VideoRecordEvent.Finalize CreateFinalizeEvent(int error = VideoRecordEvent.Finalize.ErrorNone, Java.Lang.Throwable? cause = null)
	{
		using var file = new Java.IO.File(AppContext.CacheDir, "finalize-event.mp4");
		using var outputOptions = new FileOutputOptions.Builder(file).Build();
		using var audioStats = CallPackagePrivateFactory("androidx/camera/video/AudioStats", "(ILjava/lang/Throwable;DJ)Landroidx/camera/video/AudioStats;",
			new JValue(AudioStats.AudioStateDisabled), new JValue(IntPtr.Zero), new JValue(AudioStats.AudioAmplitudeNone), new JValue(0L));
		using var recordingStats = CallPackagePrivateFactory("androidx/camera/video/RecordingStats", "(JJLandroidx/camera/video/AudioStats;)Landroidx/camera/video/RecordingStats;",
			new JValue(0L), new JValue(0L), new JValue(audioStats));
		using var outputResults = CallPackagePrivateFactory("androidx/camera/video/OutputResults", "(Landroid/net/Uri;)Landroidx/camera/video/OutputResults;",
			new JValue(Android.Net.Uri.Empty ?? throw new InvalidOperationException("Android has no empty Uri.")));

		// JNIEnv.FindClass returns a new global reference that the caller owns; NewObject returns a local reference.
		var finalizeClass = JNIEnv.FindClass("androidx/camera/video/VideoRecordEvent$Finalize");
		try
		{
			var constructor = JNIEnv.GetMethodID(finalizeClass, "<init>", "(Landroidx/camera/video/OutputOptions;Landroidx/camera/video/RecordingStats;Landroidx/camera/video/OutputResults;ILjava/lang/Throwable;)V");
			var finalizeEvent = JNIEnv.NewObject(finalizeClass, constructor, new JValue(outputOptions!), new JValue(recordingStats), new JValue(outputResults), new JValue(error),
				cause is null ? new JValue(IntPtr.Zero) : new JValue(cause));
			return Java.Lang.Object.GetObject<VideoRecordEvent.Finalize>(finalizeEvent, JniHandleOwnership.TransferLocalRef)
				?? throw new InvalidOperationException("JNI did not create the Finalize event.");
		}
		finally
		{
			JNIEnv.DeleteGlobalRef(finalizeClass);
		}
	}

	static Java.Lang.Object CallPackagePrivateFactory(string className, string signature, params JValue[] arguments)
	{
		var javaClass = JNIEnv.FindClass(className);
		try
		{
			var instance = JNIEnv.CallStaticObjectMethod(javaClass, JNIEnv.GetStaticMethodID(javaClass, "of", signature), arguments);
			return Java.Lang.Object.GetObject<Java.Lang.Object>(instance, JniHandleOwnership.TransferLocalRef)
				?? throw new InvalidOperationException($"{className}.of returned null.");
		}
		finally
		{
			JNIEnv.DeleteGlobalRef(javaClass);
		}
	}

	static CameraConsumer CreateFinalizedConsumer(int error)
	{
		var consumer = new CameraConsumer(new TaskCompletionSource());
		consumer.Accept(CreateFinalizeEvent(error));
		return consumer;
	}

	static TEvent CreateRecordEvent<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.NonPublicConstructors)] TEvent>() where TEvent : VideoRecordEvent
	{
		// The other VideoRecordEvent classes can only be created by CameraX as well. A managed peer of the event binding over a plain
		// Java object is enough for CameraConsumer, which only looks at the managed type of the events that it ignores.
		// JNIEnv.FindClass returns a new global reference that the caller owns; NewObject returns a local reference.
		var javaClass = JNIEnv.FindClass("java/lang/Object");
		try
		{
			var constructor = JNIEnv.GetMethodID(javaClass, "<init>", "()V");
			var local = JNIEnv.NewObject(javaClass, constructor);
			try
			{
				var global = JNIEnv.NewGlobalRef(local);
				return (TEvent)Activator.CreateInstance(typeof(TEvent), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, [global, JniHandleOwnership.TransferGlobalRef], null)!;
			}
			finally
			{
				JNIEnv.DeleteLocalRef(local);
			}
		}
		finally
		{
			JNIEnv.DeleteGlobalRef(javaClass);
		}
	}

	// CameraX finalizes a recording whose VideoCapture was unbound within about half a second, so a recording that is still running after
	// this window of two seconds was kept.
	internal static async Task AssertTheRecordingKeepsRunningAsync(VideoRecordingState recordingState, string cause)
	{
		var window = Stopwatch.StartNew();
		await AssertionExtensions.AssertEventually(() => recordingState.Finalized.IsCompleted || window.ElapsedMilliseconds >= 2000, 30000, 50, "The observation window did not end.");
		Assert.False(recordingState.Finalized.IsCompleted, $"CameraX finalized the recording after {cause}.");
	}

	// CameraX ends the video at the stop request, but finalizing it can take more than a second (it waits up to a second for the camera
	// to stop streaming into the encoder), so the caller stops the stopwatch when it requests the stop.
	static void AssertTheVideoCoversTheRecordingTime(byte[] mp4, Stopwatch sinceTheRecordingHadData)
	{
		var (_, durationMilliseconds, _, _) = ReadVideoInfo(mp4);
		var expected = sinceTheRecordingHadData.ElapsedMilliseconds - 1000;
		Assert.True(durationMilliseconds >= expected, $"The video lasts {durationMilliseconds} ms, but the recording ran for at least {expected} ms: it was cut short.");
	}

	static (int Width, int Height) GetPreferredPreviewSize(IResolutionFilter previewResolutionFilter)
	{
		var size = previewResolutionFilter.Filter([new Android.Util.Size(640, 480), new Android.Util.Size(1280, 720)], 0)![0];
		return (size.Width, size.Height);
	}

	[Fact]
	public async Task StartVideoRecordingRecordsIntoACacheFileWithTheVideoSessionBound()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);

			var path = await WaitForRecordedVideoAsync(before);
			Assert.EndsWith(".mp4", path);
			Assert.True(await IsNativelyBoundAsync(session.VideoCapture));
			Assert.True(await IsNativelyBoundAsync(session.ImageCapture));
			Assert.True(await IsNativelyBoundAsync(session.CameraPreview));
			Assert.Equal(ImageCapture.CaptureModeMinimizeLatency, session.ImageCapture.CaptureMode);
			Assert.Equal(0, stream.Length);
			await WaitUntilCameraIsStreamingAsync(session);

			var recordingState = GetPrivateField<VideoRecordingState>(session.Manager, "videoRecordingState");
			Assert.NotNull(recordingState);
			Assert.False(recordingState.Finalized.IsCompleted);
		}, includeRecordAudio: true);
	}

	// iOS (CameraManager.macios.cs) ends the running recording and records into the new stream, Windows prepares a new recording
	// into the new stream: the stream of the latest StartVideoRecording receives the video.
	[Fact]
	public async Task StartVideoRecordingWhileRecordingRecordsIntoTheNewStream()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var first = new MemoryStream();
		var second = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(first, CancellationToken.None).WaitAsync(CameraTimeout);
			var firstFile = await WaitForRecordedVideoAsync(before);

			await session.Manager.StartVideoRecording(second, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync([.. before, firstFile], "The second StartVideoRecording started no recording of its own (no new recording file received data).");

			var stopped = await session.Manager.StopVideoRecording(CancellationToken.None).WaitAsync(CameraTimeout);

			Assert.Same(second, stopped);
			AssertIsAPlayableVideo(second.ToArray());
		}, includeRecordAudio: true);
	}

	// The app starts the next recording right after it stopped one (both calls in one UI-thread message), so the stop still waits for
	// CameraX to finalize its recording when the start comes in.
	[Fact]
	public async Task StartVideoRecordingRightAfterStopVideoRecordingRecordsTheNextVideoAndTheStopReturnsTheFirstOne()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var first = new MemoryStream();
		var second = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(first, CancellationToken.None).WaitAsync(CameraTimeout);
			var firstFile = await WaitForRecordedVideoAsync(before);

			var stop = session.Manager.StopVideoRecording(CancellationToken.None);
			var start = session.Manager.StartVideoRecording(second, CancellationToken.None);

			Assert.Same(first, await stop.WaitAsync(CameraTimeout));
			AssertIsAPlayableVideo(first.ToArray());
			await start.WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync([.. before, firstFile], "The StartVideoRecording right after the StopVideoRecording recorded nothing (no new recording file received data).");
			AssertIsAPlayableVideo(await StopAndReadAsync(session, second));
		}, includeRecordAudio: true);
	}

	// The app is portrait-locked and the phone rests in landscape: OrientationEventListener reports no further change, so the VideoCapture
	// of the next recording must still carry the rotation reported earlier.
	[Fact]
	public async Task StartVideoRecordingAfterARecordingKeepsTheTargetRotationOfTheRebuiltVideoCapture()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();

		await RunWithStreamingSessionAsync(async session =>
		{
			var listener = GetPrivateField<OrientationEventListener>(session.Manager, "orientationListener")!;
			// CI emulators deliver real orientation callbacks, which would overwrite the synthetic rotation
			listener.Disable();
			listener.OnOrientationChanged(90);
			var expectedRotation = session.Native<AndroidX.Camera.Video.VideoCapture>("videoCapture")!.TargetRotation;

			await session.Manager.StartVideoRecording(new MemoryStream(), CancellationToken.None).WaitAsync(CameraTimeout);
			var firstFile = await WaitForRecordedVideoAsync(before);
			await session.Manager.StopVideoRecording(CancellationToken.None).WaitAsync(CameraTimeout);

			await session.Manager.StartVideoRecording(new MemoryStream(), CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync([.. before, firstFile], "The second StartVideoRecording started no recording of its own (no new recording file received data).");

			Assert.Equal(expectedRotation, session.Native<AndroidX.Camera.Video.VideoCapture>("videoCapture")!.TargetRotation);
			Assert.Equal(expectedRotation, session.ImageCapture.TargetRotation);
			await session.Manager.StopVideoRecording(CancellationToken.None).WaitAsync(CameraTimeout);
		}, includeRecordAudio: true);
	}

	[Fact]
	public async Task UpdateCaptureResolutionKeepsTheTargetRotationOfTheRebuiltPreviewAndImageCapture()
	{
		SetupBuilder();

		await RunWithStreamingSessionAsync(async session =>
		{
			var listener = GetPrivateField<OrientationEventListener>(session.Manager, "orientationListener")!;
			listener.Disable();
			listener.OnOrientationChanged(90);
			var preview = session.CameraPreview;
			var imageCapture = session.ImageCapture;
			var expectedPreviewRotation = preview.TargetRotation;
			var expectedCaptureRotation = imageCapture.TargetRotation;

			await session.Manager.UpdateCaptureResolution(SmallResolution, CancellationToken.None).AsTask().WaitAsync(CameraTimeout);

			Assert.NotSame(preview, session.CameraPreview);
			Assert.NotSame(imageCapture, session.ImageCapture);
			Assert.Equal(expectedPreviewRotation, session.CameraPreview.TargetRotation);
			Assert.Equal(expectedCaptureRotation, session.ImageCapture.TargetRotation);
		});
	}

	// CameraX finalized the running recording with an error (its VideoCapture was unbound; the test unbinds the use cases itself) and the app
	// did not stop it. The next StartVideoRecording discards that recording like a running one, and the failure of the discarded recording
	// does not reach the stop of the new one.
	[Fact]
	public async Task StartVideoRecordingAfterARecordingThatCameraXFinalizedWithAnErrorRecordsIntoTheNewStream()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var first = new MemoryStream();
		var second = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(first, CancellationToken.None).WaitAsync(CameraTimeout);
			var firstFile = await WaitForRecordedVideoAsync(before);
			var recordingState = GetPrivateField<VideoRecordingState>(session.Manager, "videoRecordingState")!;
			await UnbindAllNativeAsync();
			await AssertionExtensions.AssertEventually(() => recordingState.Finalized.IsCompletedSuccessfully, 10000, 50, "CameraX did not finalize the recording whose VideoCapture was unbound.");
			Assert.NotNull(GetPrivateField<CameraConsumer>(session.Manager, "videoRecordingConsumer")?.FailureReason);

			await session.Manager.StartVideoRecording(second, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync([.. before, firstFile], "The StartVideoRecording after the failed recording recorded nothing (no new recording file received data).");

			AssertIsAPlayableVideo(await StopAndReadAsync(session, second));
			Assert.Equal(0, first.Length);
		}, includeRecordAudio: true);
	}

	[Theory]
	[InlineData("previewView")]
	[InlineData("processCameraProvider")]
	[InlineData("cameraPreview")]
	[InlineData("videoCapture")]
	[InlineData("videoRecorder")]
	public async Task StartVideoRecordingDoesNothingWhenAnythingItNeedsIsMissing(string missingField)
	{
		SetupBuilder();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			var videoCapture = session.VideoCapture;
			var original = GetPrivateField<object>(session.Manager, missingField);
			SetPrivateField(session.Manager, missingField, null);

			try
			{
				await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);

				Assert.Empty(ListRecordingFiles().Except(before));
				Assert.Equal(0, stream.Length);
				Assert.Null(GetPrivateField<object>(session.Manager, "videoRecording"));
				Assert.Equal(ImageCapture.CaptureModeMaximizeQuality, session.ImageCapture.CaptureMode);
				Assert.False(await IsNativelyBoundAsync(videoCapture));
			}
			finally
			{
				// The manager must find its native objects again to close the camera when the test ends.
				SetPrivateField(session.Manager, missingField, original);
			}
		}, includeRecordAudio: true);
	}

	[Fact]
	public async Task StartVideoRecordingBeforeConnectingDoesNothing()
	{
		SetupBuilder();
		EnsureCameraPermissions(true);
		var before = ListRecordingFiles();
		var withoutPlatformView = await CreateSessionAsync(createPlatformView: false);
		var withPlatformView = await CreateSessionAsync();
		var stream = new MemoryStream();

		await withoutPlatformView.Manager.StartVideoRecording(stream, CancellationToken.None);
		await withPlatformView.Manager.StartVideoRecording(stream, CancellationToken.None);

		Assert.Empty(ListRecordingFiles().Except(before));
		Assert.Equal(0, stream.Length);
		await AssertEveryCameraIsClosedAsync();
	}

	[Fact]
	public async Task StartVideoRecordingSelectsTheFirstCameraWhenNoneIsSelected()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			var first = session.Provider.AvailableCameras![0];
			session.View.SelectedCamera = null;

			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);

			Assert.Equal(first.DeviceId, session.View.SelectedCamera?.DeviceId);
			await WaitForRecordedVideoAsync(before);
			AssertIsAPlayableVideo(await StopAndReadAsync(session, stream));
		}, includeRecordAudio: true);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task StartVideoRecordingThrowsCameraExceptionWhenNoCameraIsAvailable(bool providerHasNoList)
	{
		SetupBuilder();
		var before = ListRecordingFiles();
		var provider = new StubCameraProvider { AvailableCameras = await GetRealCamerasAsync() };

		await RunWithStreamingSessionAsync(async session =>
		{
			provider.AvailableCameras = providerHasNoList ? null : [];
			session.View.SelectedCamera = null;

			var exception = await Assert.ThrowsAsync<CameraException>(() => session.Manager.StartVideoRecording(new MemoryStream(), CancellationToken.None));

			Assert.Equal("No camera available on device", exception.Message);
			Assert.Empty(ListRecordingFiles().Except(before));
		}, provider, includeRecordAudio: true);
	}

	[Fact]
	public async Task StartVideoRecordingOffTheUiThreadThrowsIllegalStateException()
	{
		SetupBuilder();

		await RunWithStreamingSessionAsync(async session =>
		{
			// Rebinding the use cases insists on the main thread.
			var exception = await Assert.ThrowsAsync<Java.Lang.IllegalStateException>(() => Task.Run(() => session.Manager.StartVideoRecording(new MemoryStream(), CancellationToken.None)));

			Assert.Contains("main thread", exception.Message);
		}, includeRecordAudio: true);
	}

	[Fact]
	public async Task StartVideoRecordingThatCanNotCreateTheRecordingFileThrowsIOException()
	{
		SetupBuilder();
		EnsureCameraPermissions(true);
		var context = new ConfigurableContext(AppContext) { CacheDirectoryOverride = new Java.IO.File("/no-such-directory") };

		await RunWithSessionAsync(async session =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);
			await WaitUntilCameraIsStreamingAsync(session);

			await Assert.ThrowsAnyAsync<Java.IO.IOException>(() => session.Manager.StartVideoRecording(new MemoryStream(), CancellationToken.None));
		}, mauiContext: new TestMauiContext(MauiContext, context));
	}

	[Theory]
	[InlineData("cacheDirectory")]
	[InlineData("recordAudio")]
	public async Task AFailedStartVideoRecordingDoesNotBlockTheNextRecording(string failure)
	{
		SetupBuilder();
		RequireVideoRecording();
		EnsureCameraPermissions(true);
		var before = ListRecordingFiles();
		var context = new ConfigurableContext(AppContext);
		if (failure is "cacheDirectory")
		{
			context.CacheDirectoryOverride = new Java.IO.File("/no-such-directory");
		}
		else
		{
			// See StartVideoRecordingWithoutTheRecordAudioPermissionThrowsSecurityException.
			context.IsItsOwnApplicationContext = true;
			context.DeniedPermissions.Add(RecordAudioPermission);
		}

		await RunWithSessionAsync(async session =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);
			await WaitUntilCameraIsStreamingAsync(session);
			if (failure is "cacheDirectory")
			{
				await Assert.ThrowsAnyAsync<Java.IO.IOException>(() => session.Manager.StartVideoRecording(new MemoryStream(), CancellationToken.None));
			}
			else
			{
				await Assert.ThrowsAnyAsync<Java.Lang.SecurityException>(() => session.Manager.StartVideoRecording(new MemoryStream(), CancellationToken.None));
			}

			context.CacheDirectoryOverride = null;
			context.DeniedPermissions.Clear();
			var stream = new MemoryStream();
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before, "The StartVideoRecording after the failed one recorded nothing (no recording file received data).");
			AssertIsAPlayableVideo(await StopAndReadAsync(session, stream));
		}, mauiContext: new TestMauiContext(MauiContext, context));
	}

	// A second StartVideoRecording ends the running recording (StartVideoRecordingWhileRecordingRecordsIntoTheNewStream) and then fails,
	// because its recording file can not be created: no recording runs any more.
	[Fact]
	public async Task ASecondStartVideoRecordingThatFailsReturnsToThePhotoSession()
	{
		SetupBuilder();
		RequireVideoRecording();
		EnsureCameraPermissions(true);
		var before = ListRecordingFiles();
		var context = new ConfigurableContext(AppContext);

		await RunWithSessionAsync(async session =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);
			await WaitUntilCameraIsStreamingAsync(session);
			await session.Manager.StartVideoRecording(new MemoryStream(), CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);

			context.CacheDirectoryOverride = new Java.IO.File("/no-such-directory");
			try
			{
				await Assert.ThrowsAnyAsync<Java.IO.IOException>(() => session.Manager.StartVideoRecording(new MemoryStream(), CancellationToken.None).WaitAsync(CameraTimeout));
			}
			finally
			{
				context.CacheDirectoryOverride = null;
			}

			Assert.Null(GetPrivateField<object>(session.Manager, "videoRecording"));
			Assert.Empty(ListRecordingFiles().Except(before));
			Assert.Equal("Photo", GetPrivateField<object>(session.Manager, "currentSessionMode")?.ToString());
			Assert.Equal(ImageCapture.CaptureModeMaximizeQuality, session.ImageCapture.CaptureMode);
			Assert.False(await IsNativelyBoundAsync(session.VideoCapture), "The VideoCapture is still bound although no recording runs.");
			Assert.True(await IsNativelyBoundAsync(session.ImageCapture), "The ImageCapture of the photo session is not bound.");
			Assert.True(await IsNativelyBoundAsync(session.CameraPreview));
		}, mauiContext: new TestMauiContext(MauiContext, context));
	}

	// Android kills the app process when a granted runtime permission is revoked, so the permission is denied by the manager's Context:
	// CameraX's PendingRecording checks RECORD_AUDIO on ContextUtil.getApplicationContext(context), the application Context of the Context
	// the manager records with, which is the denying Context itself here. The failure comes before the recording starts, so nothing is
	// encoded (this also runs on the emulators whose H.264 encoder can not record).
	[Fact]
	public async Task StartVideoRecordingWithoutTheRecordAudioPermissionThrowsSecurityException()
	{
		SetupBuilder();
		EnsureCameraPermissions();
		var context = new ConfigurableContext(AppContext) { IsItsOwnApplicationContext = true };
		context.DeniedPermissions.Add(RecordAudioPermission);
		var stream = new MemoryStream();

		await RunWithSessionAsync(async session =>
		{
			await session.ConnectAsync().WaitAsync(CameraTimeout);
			await WaitUntilCameraIsStreamingAsync(session);

			var exception = await Assert.ThrowsAnyAsync<Java.Lang.SecurityException>(() => session.Manager.StartVideoRecording(stream, CancellationToken.None));

			Assert.Contains("RECORD_AUDIO", exception.Message);
			Assert.Null(GetPrivateField<object>(session.Manager, "videoRecording"));
			Assert.Equal(0, stream.Length);
		}, mauiContext: new TestMauiContext(MauiContext, context));
	}

	[Fact]
	public async Task StartVideoRecordingWithACancelledTokenThrowsOperationCanceledExceptionAndRecordsNothing()
	{
		SetupBuilder();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			using var cancellation = new CancellationTokenSource();
			await cancellation.CancelAsync();

			// Binding the video session waits for CameraX with the token, before the recording file is created.
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.Manager.StartVideoRecording(stream, cancellation.Token));

			Assert.Empty(ListRecordingFiles().Except(before));
			Assert.Null(GetPrivateField<object>(session.Manager, "videoRecording"));
			Assert.Null(GetPrivateField<object>(session.Manager, "videoRecordingFile"));
			Assert.False(await IsNativelyBoundAsync(session.VideoCapture));
			Assert.Equal(0, stream.Length);
		});
	}

	[Fact]
	public async Task StartVideoRecordingWithACancelledTokenKeepsThePhotoSessionAndLeavesTheStreamToTheCaller()
	{
		SetupBuilder();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			using var cancellation = new CancellationTokenSource();
			await cancellation.CancelAsync();

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.Manager.StartVideoRecording(stream, cancellation.Token));

			Assert.True(await IsNativelyBoundAsync(session.ImageCapture), "The ImageCapture is no longer bound.");
			Assert.Equal(ImageCapture.CaptureModeMaximizeQuality, session.ImageCapture.CaptureMode);
			Assert.Null(GetPrivateField<Stream>(session.Manager, "videoRecordingStream"));

			RequireStillCapture();
			Assert.True(IsJpeg(await ReadAllBytesAsync(await TakePictureAsync(session))));
		});
	}

	// The token is cancelled while StartVideoRecording waits for CameraX to resolve the camera of the video session, after the
	// recording file was created and before the session changed.
	[Fact]
	public async Task StartVideoRecordingCancelledWhileItWaitsForCameraXKeepsThePhotoSession()
	{
		SetupBuilder();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			var imageCapture = session.ImageCapture;
			using var cancellation = new CancellationTokenSource();
			var start = session.Manager.StartVideoRecording(stream, cancellation.Token);
			Assert.False(start.IsCompleted, "StartVideoRecording completed before it waited for CameraX.");

			// CameraX's answer is posted to the UI thread, so the cancellation (same message) comes first.
			cancellation.Cancel();

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => start.WaitAsync(CameraTimeout));
			await SettleUiThreadAsync();

			Assert.Equal("Photo", GetPrivateField<object>(session.Manager, "currentSessionMode")?.ToString());
			Assert.Same(imageCapture, session.ImageCapture);
			Assert.True(await IsNativelyBoundAsync(imageCapture), "The ImageCapture is no longer bound.");
			Assert.Equal(ImageCapture.CaptureModeMaximizeQuality, imageCapture.CaptureMode);
			Assert.False(await IsNativelyBoundAsync(session.VideoCapture), "The VideoCapture was bound.");
			Assert.Null(GetPrivateField<Stream>(session.Manager, "videoRecordingStream"));
			Assert.Null(GetPrivateField<object>(session.Manager, "videoRecording"));
			Assert.Empty(ListRecordingFiles().Except(before));

			RequireStillCapture();
			Assert.True(IsJpeg(await ReadAllBytesAsync(await TakePictureAsync(session))));
		}, includeRecordAudio: true);
	}

	// CameraFlashMode.ToPlatform rejects a value that is no CameraFlashMode (NotSupportedException) when the ImageCapture of the video
	// session is created, so the start fails.
	[Fact]
	public async Task StartVideoRecordingWithAnUndefinedFlashModeKeepsThePhotoSessionAndItsImageCapture()
	{
		SetupBuilder();
		var before = ListRecordingFiles();

		await RunWithStreamingSessionAsync(async session =>
		{
			var imageCapture = session.ImageCapture;

			// A manager session has no handler, so no mapper rejects the value first.
			session.View.CameraFlashMode = (CameraFlashMode)42;
			try
			{
				await Assert.ThrowsAsync<NotSupportedException>(() => session.Manager.StartVideoRecording(new MemoryStream(), CancellationToken.None));
			}
			finally
			{
				session.View.CameraFlashMode = CameraFlashMode.Off;
			}

			Assert.Same(imageCapture, session.ImageCapture);
			Assert.True(imageCapture.Handle != IntPtr.Zero, "The manager keeps an ImageCapture that it disposed.");
			Assert.True(await IsNativelyBoundAsync(imageCapture), "The ImageCapture of the photo session is no longer bound.");
			Assert.Equal("Photo", GetPrivateField<object>(session.Manager, "currentSessionMode")?.ToString());
			Assert.False(await IsNativelyBoundAsync(session.VideoCapture));
			Assert.Empty(ListRecordingFiles().Except(before));
		}, includeRecordAudio: true);
	}

	[Fact]
	public async Task StopVideoRecordingReturnsThePlayableVideoInTheStreamAndRestoresThePhotoSession()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);

			var video = await StopAndReadAsync(session, stream);

			AssertIsAPlayableVideo(video);
			Assert.Equal(0, stream.Position);
			Assert.Empty(ListRecordingFiles().Except(before));
			Assert.Equal(ImageCapture.CaptureModeMaximizeQuality, session.ImageCapture.CaptureMode);
			Assert.False(await IsNativelyBoundAsync(session.VideoCapture));
			Assert.True(await IsNativelyBoundAsync(session.ImageCapture));
			Assert.True(await IsNativelyBoundAsync(session.CameraPreview));
			await WaitUntilCameraIsStreamingAsync(session);
		}, includeRecordAudio: true);
	}

	// A page that closes during a recording can stop the preview without StopVideoRecording: when it comes back, the preview starts again for photos
	[Fact]
	public async Task ThePreviewFollowsThePhotoAgainWhenItRestartsAfterARecording()
	{
		// Arrange
		SetupBuilder();
		RequireVideoRecording();
		var camera = (await GetRealCamerasAsync())[0];
		var photoSize = camera.SupportedResolutions
			.Where(size => size.Width >= 1280 && Math.Abs(size.Width / size.Height - 4d / 3) < 0.02)
			.OrderByDescending(size => size.Width)
			.FirstOrDefault();
		Skip.If(photoSize.IsZero, "The camera has no 4:3 capture size that is larger than the preview sizes of this test.");
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			// Arrange
			var filter = GetPrivateField<IResolutionFilter>(session.Manager, "previewResolutionFilter")!;

			// Act
			var sizeBeforeTheRecording = GetPreferredPreviewSize(filter);
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			var sizeDuringTheRecording = GetPreferredPreviewSize(filter);
			session.Manager.StopCameraPreview();
			await WaitForCameraClosedAsync(camera.DeviceId);
			await session.Manager.StartCameraPreview(CancellationToken.None).WaitAsync(CameraTimeout);
			var sizeAfterTheRestart = GetPreferredPreviewSize(filter);
			await StopAndReadAsync(session, stream);

			// Assert
			AotSafeAssert.Equal((640, 480), sizeBeforeTheRecording);
			AotSafeAssert.Equal((1280, 720), sizeDuringTheRecording);
			AotSafeAssert.Equal((640, 480), sizeAfterTheRestart);
		}, includeRecordAudio: true, createView: () => new CameraView { SelectedCamera = camera, ImageCaptureResolution = photoSize });
	}

	[Fact]
	public async Task AnotherRecordingCanBeMadeAfterTheFirstOneWasStopped()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var first = new MemoryStream();
		var second = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(first, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			var firstVideo = await StopAndReadAsync(session, first);
			await WaitUntilCameraIsStreamingAsync(session);

			await session.Manager.StartVideoRecording(second, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			var secondVideo = await StopAndReadAsync(session, second);

			AssertIsAPlayableVideo(firstVideo);
			AssertIsAPlayableVideo(secondVideo);
			Assert.NotSame(first, second);
		}, includeRecordAudio: true);
	}

	[Fact]
	public async Task StopVideoRecordingWithoutARecordingReturnsStreamNull()
	{
		SetupBuilder();

		await RunWithStreamingSessionAsync(async session =>
		{
			var stopped = await session.Manager.StopVideoRecording(CancellationToken.None).WaitAsync(CameraTimeout);

			Assert.Same(Stream.Null, stopped);
			Assert.True(await IsNativelyBoundAsync(session.ImageCapture));
		});
	}

	[Theory]
	[InlineData("videoRecording")]
	[InlineData("videoRecordingFile")]
	[InlineData("videoRecordingState")]
	[InlineData("videoRecordingStream")]
	public async Task StopVideoRecordingReturnsStreamNullWhenTheRecordingStateIsIncomplete(string missingField)
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		string? path = null;

		try
		{
			await RunWithStreamingSessionAsync(async session =>
			{
				await session.Manager.StartVideoRecording(new MemoryStream(), CancellationToken.None).WaitAsync(CameraTimeout);
				path = await WaitForRecordedVideoAsync(before);
				var original = GetPrivateField<object>(session.Manager, missingField);
				SetPrivateField(session.Manager, missingField, null);

				try
				{
					var stopped = await session.Manager.StopVideoRecording(CancellationToken.None).WaitAsync(CameraTimeout);

					Assert.Same(Stream.Null, stopped);
				}
				finally
				{
					SetPrivateField(session.Manager, missingField, original);
				}
			}, includeRecordAudio: true);
		}
		finally
		{
			// The manager lost track of the recording file in one of the rows.
			if (path is not null)
			{
				File.Delete(path);
			}
		}
	}

	[Fact]
	public async Task StopVideoRecordingAfterDisposeThrowsArgumentNullException()
	{
		SetupBuilder();
		var session = await CreateSessionAsync();
		await InvokeOnMainThreadAsync(() => session.Manager.Dispose());

		var exception = await Assert.ThrowsAsync<ArgumentNullException>(() => session.Manager.StopVideoRecording(CancellationToken.None));

		Assert.Equal("cameraExecutor", exception.ParamName);
	}

	[Fact]
	public async Task StopVideoRecordingIntoAStreamThatCanNotSeekWritesTheVideoAndReturnsThatStream()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var inner = new MemoryStream();
		var stream = new CameraNonSeekableStream(inner);

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);

			var stopped = await session.Manager.StopVideoRecording(CancellationToken.None).WaitAsync(CameraTimeout);

			Assert.Same(stream, stopped);
			AssertIsAPlayableVideo(inner.ToArray());
			// The position of a stream that can not seek is left where the copy ended.
			Assert.Equal(inner.Length, inner.Position);
		}, includeRecordAudio: true);
	}

	[Fact]
	public async Task StopVideoRecordingIntoAReadOnlyStreamThrowsNotSupportedException()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var stream = new MemoryStream([], writable: false);

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);

			await Assert.ThrowsAsync<NotSupportedException>(() => session.Manager.StopVideoRecording(CancellationToken.None));
		}, includeRecordAudio: true);
	}

	[Fact]
	public async Task AStopVideoRecordingThatCanNotWriteTheStreamDoesNotBlockTheNextRecording()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(new MemoryStream([], writable: false), CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			await Assert.ThrowsAsync<NotSupportedException>(() => session.Manager.StopVideoRecording(CancellationToken.None));

			var stream = new MemoryStream();
			var beforeTheNextRecording = ListRecordingFiles();
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(beforeTheNextRecording, "The StartVideoRecording after the failed StopVideoRecording recorded nothing (no new recording file received data).");
			AssertIsAPlayableVideo(await StopAndReadAsync(session, stream));
		}, includeRecordAudio: true);
	}

	[Fact]
	public async Task AStopVideoRecordingThatCanNotWriteTheStreamReturnsToThePhotoSession()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(new MemoryStream([], writable: false), CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);

			await Assert.ThrowsAsync<NotSupportedException>(() => session.Manager.StopVideoRecording(CancellationToken.None));

			Assert.Null(GetPrivateField<object>(session.Manager, "videoRecording"));
			Assert.Equal("Photo", GetPrivateField<object>(session.Manager, "currentSessionMode")?.ToString());
			Assert.Equal(ImageCapture.CaptureModeMaximizeQuality, session.ImageCapture.CaptureMode);
			Assert.False(await IsNativelyBoundAsync(session.VideoCapture), "The VideoCapture of the ended recording is still bound.");
			Assert.True(await IsNativelyBoundAsync(session.ImageCapture), "The ImageCapture of the photo session is not bound.");
			Assert.True(await IsNativelyBoundAsync(session.CameraPreview));

			// UpdateCaptureResolution rebuilds the use cases of the photo session only, so a new ImageCapture shows that the manager is back in it.
			var imageCapture = session.ImageCapture;
			await session.Manager.UpdateCaptureResolution(SmallResolution, CancellationToken.None).AsTask().WaitAsync(CameraTimeout);

			Assert.NotSame(imageCapture, session.ImageCapture);
			Assert.True(await IsNativelyBoundAsync(session.ImageCapture), "The ImageCapture of the new capture resolution is not bound.");
		}, includeRecordAudio: true);
	}

	// CameraX finalizes a recording with an error when the VideoCapture is unbound while it records (ERROR_SOURCE_INACTIVE; the test unbinds
	// the use cases itself and the preview stays started) and keeps the video recorded until then in the file.
	[Fact]
	public async Task StopVideoRecordingOfARecordingThatCameraXFinalizedBecauseItsSourceStoppedReturnsTheVideoRecordedUntilThen()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			var recordingState = GetPrivateField<VideoRecordingState>(session.Manager, "videoRecordingState")!;
			await UnbindAllNativeAsync();
			await AssertionExtensions.AssertEventually(() => recordingState.Finalized.IsCompletedSuccessfully, 10000, 50, "CameraX did not finalize the recording whose VideoCapture was unbound.");
			AotSafeAssert.Equal(VideoRecordEvent.Finalize.ErrorSourceInactive, GetPrivateField<CameraConsumer>(session.Manager, "videoRecordingConsumer")?.Error);

			AssertIsAPlayableVideo(await StopAndReadAsync(session, stream));

			Assert.Equal(0, stream.Position);
			Assert.Empty(ListRecordingFiles().Except(before));
			Assert.Null(GetPrivateField<object>(session.Manager, "videoRecording"));
			Assert.Null(GetPrivateField<object>(session.Manager, "videoRecordingConsumer"));
			Assert.Equal("Photo", GetPrivateField<object>(session.Manager, "currentSessionMode")?.ToString());
			Assert.Equal(ImageCapture.CaptureModeMaximizeQuality, session.ImageCapture.CaptureMode);
			Assert.False(await IsNativelyBoundAsync(session.VideoCapture), "The VideoCapture of the finalized recording is still bound.");
			Assert.True(await IsNativelyBoundAsync(session.ImageCapture), "The ImageCapture of the photo session is not bound.");
			Assert.True(await IsNativelyBoundAsync(session.CameraPreview));

			var next = new MemoryStream();
			var beforeTheNextRecording = ListRecordingFiles();
			await session.Manager.StartVideoRecording(next, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(beforeTheNextRecording, "The StartVideoRecording after the finalized recording recorded nothing (no new recording file received data).");
			AssertIsAPlayableVideo(await StopAndReadAsync(session, next));
		}, includeRecordAudio: true);
	}

	// The recording has not written anything yet when it is stopped (the camera still starts the video session): CameraX finalizes it
	// with ERROR_NO_VALID_DATA, and without a video StopVideoRecording reports the failure instead of an empty stream.
	[Fact]
	public async Task StopVideoRecordingRightAfterStartVideoRecordingThrowsCameraExceptionBecauseNothingWasRecorded()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);

			var exception = await Assert.ThrowsAsync<CameraException>(() => session.Manager.StopVideoRecording(CancellationToken.None).WaitAsync(CameraTimeout));

			Assert.Contains($"VideoRecordEvent.Finalize error code {VideoRecordEvent.Finalize.ErrorNoValidData}", exception.Message);
			Assert.Equal(0, stream.Length);
			Assert.Empty(ListRecordingFiles().Except(before));
			Assert.Null(GetPrivateField<object>(session.Manager, "videoRecording"));
			Assert.Equal("Photo", GetPrivateField<object>(session.Manager, "currentSessionMode")?.ToString());
			Assert.False(await IsNativelyBoundAsync(session.VideoCapture), "The VideoCapture of the failed recording is still bound.");
			Assert.True(await IsNativelyBoundAsync(session.ImageCapture), "The ImageCapture of the photo session is not bound.");
		}, includeRecordAudio: true);
	}

	// StopCameraPreview closes the camera before the recording wrote anything. CameraX finalizes a recording that already started with
	// ERROR_SOURCE_INACTIVE, an error after which the file holds the video recorded until then, but there is none, and a recording that
	// still waited for the camera with ERROR_NO_VALID_DATA once it is stopped: either way StopVideoRecording reports the failure instead of
	// an empty stream.
	[Fact]
	public async Task StopVideoRecordingOfARecordingWhoseCameraClosedBeforeItRecordedAnythingThrowsCameraException()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			var cameraId = session.View.SelectedCamera!.DeviceId;
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			session.Manager.StopCameraPreview();

			var exception = await Assert.ThrowsAsync<CameraException>(() => session.Manager.StopVideoRecording(CancellationToken.None).WaitAsync(CameraTimeout));

			const string prefix = "Video recording failed: CameraX finalized the recording with VideoRecordEvent.Finalize error code ";
			Assert.StartsWith(prefix, exception.Message);
			AotSafeAssert.Contains(int.Parse(exception.Message[prefix.Length..].Split(' ')[0]), new[] { VideoRecordEvent.Finalize.ErrorSourceInactive, VideoRecordEvent.Finalize.ErrorNoValidData });
			Assert.Equal(0, stream.Length);
			Assert.Empty(ListRecordingFiles().Except(before));
			await WaitForCameraClosedAsync(cameraId);
			Assert.False(await IsNativelyBoundAsync(session.ImageCapture), "StopVideoRecording bound the photo session of a stopped preview.");
		}, includeRecordAudio: true);
	}

	// CameraX keeps the video recorded until these errors in the file (VideoRecordEvent.Finalize documentation; ERROR_UNKNOWN "may or may
	// not" generate it, and here it did). The real recording of the test is finalized without an error, and the manager reads the error from
	// a consumer that received a Finalize event with it, because most of these errors can not be provoked on purpose (a full storage, a size
	// or duration limit, which the manager does not set).
	[Theory]
	[InlineData(VideoRecordEvent.Finalize.ErrorUnknown)]
	[InlineData(VideoRecordEvent.Finalize.ErrorFileSizeLimitReached)]
	[InlineData(VideoRecordEvent.Finalize.ErrorInsufficientStorage)]
	[InlineData(VideoRecordEvent.Finalize.ErrorSourceInactive)]
	[InlineData(VideoRecordEvent.Finalize.ErrorDurationLimitReached)]
	[InlineData(VideoRecordEvent.Finalize.ErrorRecordingGarbageCollected)]
	public async Task StopVideoRecordingReturnsTheVideoThatCameraXKeptDespiteTheError(int error)
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			SetPrivateField(session.Manager, "videoRecordingConsumer", CreateFinalizedConsumer(error));

			AssertIsAPlayableVideo(await StopAndReadAsync(session, stream));

			Assert.Equal(0, stream.Position);
			Assert.Empty(ListRecordingFiles().Except(before));
			Assert.Null(GetPrivateField<object>(session.Manager, "videoRecordingConsumer"));
		}, includeRecordAudio: true);
	}

	// After these errors the file holds no video that can be played (VideoRecordEvent.Finalize documentation: no output file, an output file
	// that is not properly constructed, or one without the essential data), so StopVideoRecording reports the failure, also when the file of
	// the test's real recording could be played.
	[Theory]
	[InlineData(VideoRecordEvent.Finalize.ErrorInvalidOutputOptions)]
	[InlineData(VideoRecordEvent.Finalize.ErrorEncodingFailed)]
	[InlineData(VideoRecordEvent.Finalize.ErrorRecorderError)]
	[InlineData(VideoRecordEvent.Finalize.ErrorNoValidData)]
	public async Task StopVideoRecordingThrowsCameraExceptionForAnErrorAfterWhichCameraXKeepsNoVideo(int error)
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			SetPrivateField(session.Manager, "videoRecordingConsumer", CreateFinalizedConsumer(error));

			var exception = await Assert.ThrowsAsync<CameraException>(() => session.Manager.StopVideoRecording(CancellationToken.None).WaitAsync(CameraTimeout));

			Assert.Equal($"Video recording failed: CameraX finalized the recording with VideoRecordEvent.Finalize error code {error}", exception.Message);
			Assert.Equal(0, stream.Length);
			Assert.Empty(ListRecordingFiles().Except(before));
			Assert.Equal("Photo", GetPrivateField<object>(session.Manager, "currentSessionMode")?.ToString());
		}, includeRecordAudio: true);
	}

	// The errors after which CameraX keeps the video recorded until then, but the file holds no video that Android can read (the test
	// overwrites the finalized file): it stayed empty because CameraX wrote nothing (the storage was full or the camera closed before the
	// recording got any data), or its content is no video.
	[Theory]
	[InlineData(VideoRecordEvent.Finalize.ErrorUnknown, 0)]
	[InlineData(VideoRecordEvent.Finalize.ErrorUnknown, 4096)]
	[InlineData(VideoRecordEvent.Finalize.ErrorFileSizeLimitReached, 4096)]
	[InlineData(VideoRecordEvent.Finalize.ErrorInsufficientStorage, 0)]
	[InlineData(VideoRecordEvent.Finalize.ErrorInsufficientStorage, 4096)]
	[InlineData(VideoRecordEvent.Finalize.ErrorSourceInactive, 0)]
	[InlineData(VideoRecordEvent.Finalize.ErrorSourceInactive, 4096)]
	[InlineData(VideoRecordEvent.Finalize.ErrorDurationLimitReached, 4096)]
	[InlineData(VideoRecordEvent.Finalize.ErrorRecordingGarbageCollected, 4096)]
	public async Task StopVideoRecordingThrowsCameraExceptionWhenTheFileOfARecordingWithAnErrorHoldsNoVideo(int error, int fileLength)
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			var path = await WaitForRecordedVideoAsync(before);
			var recordingState = GetPrivateField<VideoRecordingState>(session.Manager, "videoRecordingState")!;
			SetPrivateField(session.Manager, "videoRecordingConsumer", CreateFinalizedConsumer(error));

			// A stop whose token is cancelled already stops the recording and keeps it (StopVideoRecordingWithAnAlreadyCancelledTokenStillStopsTheRecording):
			// CameraX finalizes it, and the next stop reads the file that the test overwrote meanwhile.
			using (var cancellation = new CancellationTokenSource())
			{
				await cancellation.CancelAsync();
				await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.Manager.StopVideoRecording(cancellation.Token));
			}

			await AssertionExtensions.AssertEventually(() => recordingState.Finalized.IsCompletedSuccessfully, 10000, 50, "CameraX did not finalize the stopped recording.");
			await File.WriteAllBytesAsync(path, new byte[fileLength]);

			var exception = await Assert.ThrowsAsync<CameraException>(() => session.Manager.StopVideoRecording(CancellationToken.None).WaitAsync(CameraTimeout));

			Assert.Equal($"Video recording failed: CameraX finalized the recording with VideoRecordEvent.Finalize error code {error}", exception.Message);
			Assert.Equal(0, stream.Length);
			Assert.Empty(ListRecordingFiles().Except(before));
		}, includeRecordAudio: true);
	}

	[Fact]
	public async Task StopVideoRecordingWithACancelledTokenThrowsOperationCanceledExceptionAndCanBeRepeated()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			using var cancellation = new CancellationTokenSource();
			await cancellation.CancelAsync();

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.Manager.StopVideoRecording(cancellation.Token));
			Assert.Equal(0, stream.Length);

			AssertIsAPlayableVideo(await StopAndReadAsync(session, stream));
		}, includeRecordAudio: true);
	}

	// The token only cancels waiting for the video, not the stop itself, so the next StopVideoRecording returns the video.
	[Fact]
	public async Task StopVideoRecordingWithAnAlreadyCancelledTokenStillStopsTheRecording()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			var recordingState = GetPrivateField<VideoRecordingState>(session.Manager, "videoRecordingState")!;
			using var cancellation = new CancellationTokenSource();
			await cancellation.CancelAsync();

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.Manager.StopVideoRecording(cancellation.Token));

			await AssertionExtensions.AssertEventually(() => recordingState.Finalized.IsCompletedSuccessfully, 10000, 50, "The StopVideoRecording with an already cancelled token did not stop the recording.");
			AssertIsAPlayableVideo(await StopAndReadAsync(session, stream));
		}, includeRecordAudio: true);
	}

	// With no recording there is nothing to wait for, so a cancelled token has nothing to cancel (shipped 6.1.0 returned Stream.Null as well)
	[Fact]
	public async Task StopVideoRecordingWithACancelledTokenAndNoRecordingReturnsTheNullStream()
	{
		SetupBuilder();
		RequireVideoRecording();

		await RunWithStreamingSessionAsync(async session =>
		{
			using var cancellation = new CancellationTokenSource();
			await cancellation.CancelAsync();

			Assert.Same(Stream.Null, await session.Manager.StopVideoRecording(cancellation.Token).WaitAsync(CameraTimeout));
		}, includeRecordAudio: true);
	}

	// StopCameraPreview during a recording unbinds its VideoCapture and closes the camera, so CameraX finalizes the recording with an error
	// (ERROR_SOURCE_INACTIVE) and keeps the video recorded until then.
	[Fact]
	public async Task StopVideoRecordingAfterStopCameraPreviewKeepsTheCameraClosed()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			var cameraId = session.View.SelectedCamera!.DeviceId;
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			session.Manager.StopCameraPreview();
			await WaitForCameraClosedAsync(cameraId);

			AssertIsAPlayableVideo(await StopAndReadAsync(session, stream));
			await SettleUiThreadAsync();

			Assert.Empty(ListRecordingFiles().Except(before));

			Assert.False(await IsNativelyBoundAsync(session.ImageCapture), "StopVideoRecording bound the photo session of a stopped preview.");
			Assert.False(await IsNativelyBoundAsync(session.CameraPreview), "StopVideoRecording bound the preview of a stopped preview.");
			await AssertEveryCameraIsClosedAsync();
		}, includeRecordAudio: true);
	}

	[Fact]
	public async Task StopVideoRecordingOfARecordingStartedAfterStopCameraPreviewClosesTheCameraAgain()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			var cameraId = session.View.SelectedCamera!.DeviceId;
			session.Manager.StopCameraPreview();
			await WaitForCameraClosedAsync(cameraId);
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);

			AssertIsAPlayableVideo(await StopAndReadAsync(session, stream));
			await SettleUiThreadAsync();

			Assert.False(await IsNativelyBoundAsync(session.CameraPreview), "StopVideoRecording left the preview of a stopped preview bound.");
			Assert.False(await IsNativelyBoundAsync(session.ImageCapture), "StopVideoRecording bound the photo session of a stopped preview.");
			Assert.False(await IsNativelyBoundAsync(session.VideoCapture), "StopVideoRecording left the VideoCapture of the recording bound.");
			Assert.Equal(ImageCapture.CaptureModeMaximizeQuality, session.ImageCapture.CaptureMode);
			await WaitForCameraClosedAsync(cameraId);
		}, includeRecordAudio: true);
	}

	[Fact]
	public async Task DisposeWhileStopVideoRecordingIsPendingDoesNotThrowNullReferenceException()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(new MemoryStream(), CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);

			// The page closes right after the user tapped stop: both happen in this one UI-thread message, so the stop is still
			// waiting for CameraX to finalize the recording when the manager is disposed.
			var stop = session.Manager.StopVideoRecording(CancellationToken.None);
			session.Manager.Dispose();

			// Dispose released the recording and its stream: the stop completes without a video, and without an exception, which would
			// escape from the async void StopVideoRecordingCommand (see CameraViewAndroidTests).
			Assert.Same(Stream.Null, await stop.WaitAsync(CameraTimeout));
		}, includeRecordAudio: true);
	}

	[Fact]
	public async Task DisposeWhileRecordingDeletesTheRecordingFileAndDisposesTheStream()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);

			session.Manager.Dispose();

			Assert.Empty(ListRecordingFiles().Except(before));
			Assert.False(stream.CanWrite, "The manager disposes the stream of the recording.");
			Assert.Null(GetPrivateField<object>(session.Manager, "videoRecordingFile"));
			Assert.Null(GetPrivateField<object>(session.Manager, "videoRecording"));
			Assert.Null(GetPrivateField<object>(session.Manager, "videoRecordingState"));
			await WaitForCameraClosedAsync(session.View.SelectedCamera!.DeviceId);
		}, includeRecordAudio: true);
	}

	[Fact]
	public async Task DisposeWhileRecordingToleratesARecordingFileThatWasRemovedBeforehand()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(new MemoryStream(), CancellationToken.None).WaitAsync(CameraTimeout);
			var path = await WaitForRecordedVideoAsync(before);
			File.Delete(path);

			var exception = Record.Exception(session.Manager.Dispose);

			Assert.Null(exception);
			Assert.Null(GetPrivateField<object>(session.Manager, "videoRecordingFile"));
		}, includeRecordAudio: true);
	}

	[Fact]
	public async Task DisposeAlsoDisposesTheStreamThatStopVideoRecordingReturned()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			await StopAndReadAsync(session, stream);

			session.Manager.Dispose();

			Assert.False(stream.CanRead);
			Assert.Empty(ListRecordingFiles().Except(before));
		}, includeRecordAudio: true);
	}

	[Fact]
	public async Task UpdateCaptureResolutionWhileRecordingDoesNotRebuildTheUseCases()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			var preview = session.CameraPreview;
			var imageCapture = session.ImageCapture;
			var videoCapture = session.VideoCapture;
			var loadedBefore = session.LoadedCount;

			await session.Manager.UpdateCaptureResolution(SmallResolution, CancellationToken.None).AsTask().WaitAsync(CameraTimeout);

			Assert.Same(preview, session.CameraPreview);
			Assert.Same(imageCapture, session.ImageCapture);
			Assert.Same(videoCapture, session.VideoCapture);
			Assert.Equal(loadedBefore, session.LoadedCount);
			Assert.True(await IsNativelyBoundAsync(videoCapture));
			AssertIsAPlayableVideo(await StopAndReadAsync(session, stream));
		}, includeRecordAudio: true);
	}

	[Fact]
	public async Task SetExtensionModeWhileRecordingBindsTheVideoSessionAgain()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);

			// The use cases are unbound first, so that the assertions can fail. What happens to the running recording is asserted by
			// SetExtensionModeWhileRecordingKeepsTheRecordingRunning.
			await UnbindAllNativeAsync();
			Assert.False(await IsNativelyBoundAsync(session.VideoCapture));

			await session.Manager.SetExtensionMode(ExtensionMode.None, CancellationToken.None).WaitAsync(CameraTimeout);

			Assert.True(await IsNativelyBoundAsync(session.VideoCapture));
			Assert.True(await IsNativelyBoundAsync(session.ImageCapture));
			Assert.True(await IsNativelyBoundAsync(session.CameraPreview));
		}, includeRecordAudio: true);
	}

	[Theory]
	[InlineData("imageCapture")]
	[InlineData("videoCapture")]
	public async Task SetExtensionModeWhileRecordingWithoutAUseCaseDoesNotBindTheVideoSession(string missingField)
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(new MemoryStream(), CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			var preview = session.CameraPreview;
			var videoCapture = session.VideoCapture;
			var original = GetPrivateField<object>(session.Manager, missingField);
			SetPrivateField(session.Manager, missingField, null);
			try
			{
				await UnbindAllNativeAsync();

				await session.Manager.SetExtensionMode(ExtensionMode.None, CancellationToken.None).WaitAsync(CameraTimeout);

				Assert.False(await IsNativelyBoundAsync(preview));
				Assert.False(await IsNativelyBoundAsync(videoCapture));
			}
			finally
			{
				SetPrivateField(session.Manager, missingField, original);
			}
		}, includeRecordAudio: true);
	}

	[Fact]
	public async Task SetExtensionModeWhileRecordingKeepsTheRecordingRunning()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			var sinceTheRecordingHadData = Stopwatch.StartNew();
			var recordingState = GetPrivateField<VideoRecordingState>(session.Manager, "videoRecordingState")!;

			// The recording session is not bound again, so SetExtensionMode has nothing to wait for: it returns at once, also with a token that
			// is already cancelled (the mode applies when a session is bound next).
			using (var cancellation = new CancellationTokenSource())
			{
				await cancellation.CancelAsync();
				var whileRecording = session.Manager.SetExtensionMode(ExtensionMode.None, cancellation.Token);
				Assert.True(whileRecording.IsCompletedSuccessfully, $"SetExtensionMode waited for CameraX during a recording (status {whileRecording.Status}).");
			}

			await session.Manager.SetExtensionMode(ExtensionMode.None, CancellationToken.None).WaitAsync(CameraTimeout);

			Assert.True(await IsNativelyBoundAsync(session.VideoCapture));
			await AssertTheRecordingKeepsRunningAsync(recordingState, "SetExtensionMode bound the camera again");
			sinceTheRecordingHadData.Stop();
			var video = await StopAndReadAsync(session, stream);
			AssertIsAPlayableVideo(video);
			AssertTheVideoCoversTheRecordingTime(video, sinceTheRecordingHadData);
		}, includeRecordAudio: true);
	}

	// The app calls SetExtensionMode while StartVideoRecording still waits for CameraX (both in one UI-thread message). No recording
	// runs yet, so SetExtensionMode binds the session again once CameraX answered it, which is after the start replaced the ImageCapture
	// (and disposed the one of the photo session) and started the recording: that bind must neither use the disposed ImageCapture nor
	// end the recording.
	[Fact]
	public async Task SetExtensionModeWhileStartVideoRecordingWaitsForCameraXKeepsTheRecordingRunning()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			var start = session.Manager.StartVideoRecording(stream, CancellationToken.None);
			Assert.False(start.IsCompleted, "StartVideoRecording completed before it waited for CameraX.");
			var extension = session.Manager.SetExtensionMode(ExtensionMode.None, CancellationToken.None);

			await start.WaitAsync(CameraTimeout);
			await extension.WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			var recordingState = GetPrivateField<VideoRecordingState>(session.Manager, "videoRecordingState")!;

			Assert.True(await IsNativelyBoundAsync(session.VideoCapture), "The VideoCapture of the recording is not bound.");
			Assert.True(await IsNativelyBoundAsync(session.ImageCapture), "The ImageCapture of the recording is not bound.");
			await AssertTheRecordingKeepsRunningAsync(recordingState, "SetExtensionMode bound the camera again");
			AssertIsAPlayableVideo(await StopAndReadAsync(session, stream));
		}, includeRecordAudio: true);
	}

	// The same for a new capture resolution: UpdateCaptureResolution rebuilds the Preview and the ImageCapture of the photo session (no
	// recording runs yet) and binds them once CameraX answered it, which is after the start replaced that ImageCapture and started the
	// recording.
	[Fact]
	public async Task UpdateCaptureResolutionWhileStartVideoRecordingWaitsForCameraXKeepsTheRecordingRunning()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			var start = session.Manager.StartVideoRecording(stream, CancellationToken.None);
			Assert.False(start.IsCompleted, "StartVideoRecording completed before it waited for CameraX.");
			var resolution = session.Manager.UpdateCaptureResolution(SmallResolution, CancellationToken.None).AsTask();

			await start.WaitAsync(CameraTimeout);
			await resolution.WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			var recordingState = GetPrivateField<VideoRecordingState>(session.Manager, "videoRecordingState")!;

			Assert.True(await IsNativelyBoundAsync(session.VideoCapture), "The VideoCapture of the recording is not bound.");
			Assert.True(await IsNativelyBoundAsync(session.ImageCapture), "The ImageCapture of the recording is not bound.");
			Assert.True(await IsNativelyBoundAsync(session.CameraPreview), "The Preview of the new capture resolution is not bound.");
			Assert.Equal(ImageCapture.CaptureModeMinimizeLatency, session.ImageCapture.CaptureMode);
			await AssertTheRecordingKeepsRunningAsync(recordingState, "the new capture resolution bound the camera again");
			AssertIsAPlayableVideo(await StopAndReadAsync(session, stream));
		}, includeRecordAudio: true);
	}

	// Stands in for CameraViewHandler.MapSelectedCamera, which a manager session has no handler to run.
	static Task SelectCameraAsync(ManagerSession session, CameraInfo camera)
	{
		session.View.SelectedCamera = camera;
		return session.Manager.UpdateCurrentCamera(camera, CancellationToken.None).AsTask().WaitAsync(CameraTimeout);
	}

	static CameraInfo GetOtherCamera(ManagerSession session) =>
		session.Provider.AvailableCameras!.First(camera => camera.DeviceId != session.View.SelectedCamera!.DeviceId);

	static async Task SkipWithoutTwoCamerasAsync() =>
		DeviceTestCapabilities.Require(DeviceTestCapabilities.SecondCamera, (await GetRealCamerasAsync()).Count >= 2, "Needs two cameras to switch between; this device has one.");

	// Binding the use cases to another camera would make CameraX finalize the running recording, so a camera switch waits for the recording
	// to end: the recording keeps its camera and runs on (no video is cut short).
	[Fact]
	public async Task SwitchingTheCameraWhileRecordingKeepsTheRecordingRunningOnItsCamera()
	{
		SetupBuilder();
		RequireVideoRecording();
		await SkipWithoutTwoCamerasAsync();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			var first = session.View.SelectedCamera!;
			var other = GetOtherCamera(session);
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			var sinceTheRecordingHadData = Stopwatch.StartNew();
			var recordingState = GetPrivateField<VideoRecordingState>(session.Manager, "videoRecordingState")!;
			var loadedBefore = session.LoadedCount;

			await SelectCameraAsync(session, other);

			Assert.Same(other, session.View.SelectedCamera);
			Assert.True(await IsNativelyBoundAsync(session.VideoCapture), "The VideoCapture of the recording is no longer bound.");
			Assert.Equal(first.DeviceId, GetBoundCameraId(session.Native<ICamera>("camera")!));
			await AssertCameraIsClosedAsync(other.DeviceId);
			Assert.Equal(loadedBefore, session.LoadedCount);
			await AssertTheRecordingKeepsRunningAsync(recordingState, "the camera switch");
			sinceTheRecordingHadData.Stop();
			var video = await StopAndReadAsync(session, stream);
			AssertIsAPlayableVideo(video);
			AssertTheVideoCoversTheRecordingTime(video, sinceTheRecordingHadData);
		}, includeRecordAudio: true);
	}

	// The second switch goes back to the camera of the recording, so once the recording is stopped the photo session is bound to that same
	// camera again, as after a recording without a switch: the camera is not closed and loaded again.
	[Fact]
	public async Task SwitchingTheCameraTwiceWhileRecordingKeepsTheRecordingRunningAndTheStopAppliesTheLastSelection()
	{
		SetupBuilder();
		RequireVideoRecording();
		await SkipWithoutTwoCamerasAsync();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			var first = session.View.SelectedCamera!;
			var other = GetOtherCamera(session);
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			var sinceTheRecordingHadData = Stopwatch.StartNew();
			var recordingState = GetPrivateField<VideoRecordingState>(session.Manager, "videoRecordingState")!;

			await SelectCameraAsync(session, other);
			await SelectCameraAsync(session, first);

			Assert.True(await IsNativelyBoundAsync(session.VideoCapture), "The VideoCapture of the recording is no longer bound.");
			Assert.Equal(first.DeviceId, GetBoundCameraId(session.Native<ICamera>("camera")!));
			await AssertCameraIsClosedAsync(other.DeviceId);
			await AssertTheRecordingKeepsRunningAsync(recordingState, "the camera switches");
			sinceTheRecordingHadData.Stop();
			var loadedBefore = session.LoadedCount;
			var video = await StopAndReadAsync(session, stream);
			AssertIsAPlayableVideo(video);
			AssertTheVideoCoversTheRecordingTime(video, sinceTheRecordingHadData);

			// The camera of the recording is bound again, so CameraX does not publish its OPEN state again (see WaitUntilCameraIsStreamingAsync).
			Assert.Equal(loadedBefore, session.LoadedCount);
			Assert.Equal(first.DeviceId, GetBoundCameraId(session.Native<ICamera>("camera")!));
			Assert.True(await IsNativelyBoundAsync(session.CameraPreview), "The Preview of the selected camera is not bound.");
			Assert.True(await IsNativelyBoundAsync(session.ImageCapture), "The ImageCapture of the selected camera is not bound.");
			Assert.False(await IsNativelyBoundAsync(session.VideoCapture), "The VideoCapture of the stopped recording is still bound.");
			await AssertCameraIsClosedAsync(other.DeviceId);
			await WaitUntilCameraIsStreamingAsync(session);
		}, includeRecordAudio: true);
	}

	// While a camera switch waits for the recording, the ImageCapture stays bound with the recording to the camera of the recording (the
	// documented contract of ICameraView.SelectedCamera).
	[Fact]
	public async Task TakePictureWhileACameraSwitchWaitsForTheRecordingUsesTheCameraOfTheRecording()
	{
		SetupBuilder();
		RequireVideoRecording();
		RequireStillCapture();
		await SkipWithoutTwoCamerasAsync();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			var first = session.View.SelectedCamera!;
			var other = GetOtherCamera(session);
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			var recordingState = GetPrivateField<VideoRecordingState>(session.Manager, "videoRecordingState")!;
			var loadedBefore = session.LoadedCount;
			await SelectCameraAsync(session, other);

			Assert.True(IsJpeg(await ReadAllBytesAsync(await TakePictureAsync(session))));

			Assert.Equal(first.DeviceId, GetBoundCameraId(session.Native<ICamera>("camera")!));
			Assert.True(await IsNativelyBoundAsync(session.ImageCapture), "The ImageCapture of the recording is not bound.");
			Assert.True(await IsNativelyBoundAsync(session.VideoCapture), "The VideoCapture of the recording is no longer bound.");
			await AssertCameraIsClosedAsync(other.DeviceId);
			Assert.Equal(loadedBefore, session.LoadedCount);
			await AssertTheRecordingKeepsRunningAsync(recordingState, "the picture taken while the camera switch waits");
			AssertIsAPlayableVideo(await StopAndReadAsync(session, stream));
		}, includeRecordAudio: true);
	}

	// Completing the switch loads the camera as UpdateCurrentCamera does (the view's flash, torch and zoom again).
	[Fact]
	public async Task StopVideoRecordingCompletesTheCameraSwitchThatWaitedForTheRecording()
	{
		SetupBuilder();
		RequireVideoRecording();
		await SkipWithoutTwoCamerasAsync();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			var first = session.View.SelectedCamera!;
			var other = GetOtherCamera(session);
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			await SelectCameraAsync(session, other);
			var loadedBefore = session.LoadedCount;

			AssertIsAPlayableVideo(await StopAndReadAsync(session, stream));

			Assert.Equal(other.DeviceId, GetBoundCameraId(session.Native<ICamera>("camera")!));
			Assert.True(await IsNativelyBoundAsync(session.CameraPreview), "The Preview of the selected camera is not bound.");
			Assert.True(await IsNativelyBoundAsync(session.ImageCapture), "The ImageCapture of the selected camera is not bound.");
			Assert.False(await IsNativelyBoundAsync(session.VideoCapture), "The VideoCapture of the stopped recording is still bound.");
			Assert.Equal(ImageCapture.CaptureModeMaximizeQuality, session.ImageCapture.CaptureMode);
			Assert.Equal(loadedBefore + 1, session.LoadedCount);
			Assert.Empty(ListRecordingFiles().Except(before));
			await WaitForNativeCameraStateAsync(other.DeviceId, "OPEN");
			await WaitForCameraClosedAsync(first.DeviceId);
			await WaitUntilCameraIsStreamingAsync(session);
		}, includeRecordAudio: true);
	}

	// The page closes right after the user switched the camera during a recording and tapped stop (one UI-thread message): Dispose ends the
	// recording and the stop returns no video (DisposeWhileStopVideoRecordingIsPendingDoesNotThrowNullReferenceException).
	[Fact]
	public async Task DisposeWhileACameraSwitchWaitsForTheRecordingCompletesNoSwitch()
	{
		SetupBuilder();
		RequireVideoRecording();
		await SkipWithoutTwoCamerasAsync();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			var first = session.View.SelectedCamera!;
			var other = GetOtherCamera(session);
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			var loadedBefore = session.LoadedCount;
			await SelectCameraAsync(session, other);

			var stop = session.Manager.StopVideoRecording(CancellationToken.None);
			session.Manager.Dispose();

			Assert.Same(Stream.Null, await stop.WaitAsync(CameraTimeout));
			await SettleUiThreadAsync();
			Assert.Equal(loadedBefore, session.LoadedCount);
			Assert.Null(GetPrivateField<object>(session.Manager, "camera"));
			Assert.False(stream.CanWrite, "The manager disposes the stream of the recording.");
			Assert.Empty(ListRecordingFiles().Except(before));
			await WaitForCameraClosedAsync(first.DeviceId);
			await AssertEveryCameraIsClosedAsync();
		}, includeRecordAudio: true);
	}

	// StopCameraPreview closes the camera of the recording and CameraX keeps the video recorded until then
	// (StopVideoRecordingAfterStopCameraPreviewKeepsTheCameraClosed). The switch is dropped, so the stop of the recording opens no camera.
	[Fact]
	public async Task StopCameraPreviewWhileACameraSwitchWaitsForTheRecordingStopsThePreview()
	{
		SetupBuilder();
		RequireVideoRecording();
		await SkipWithoutTwoCamerasAsync();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			var first = session.View.SelectedCamera!;
			var other = GetOtherCamera(session);
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			await SelectCameraAsync(session, other);

			session.Manager.StopCameraPreview();

			await WaitForCameraClosedAsync(first.DeviceId);
			Assert.False(await IsNativelyBoundAsync(session.VideoCapture), "StopCameraPreview kept the VideoCapture of the recording bound.");
			AssertIsAPlayableVideo(await StopAndReadAsync(session, stream));
			await SettleUiThreadAsync();
			Assert.False(await IsNativelyBoundAsync(session.CameraPreview), "StopVideoRecording bound the preview of a stopped preview.");
			Assert.False(await IsNativelyBoundAsync(session.ImageCapture), "StopVideoRecording bound the photo session of a stopped preview.");
			await AssertEveryCameraIsClosedAsync();

			await session.Manager.StartCameraPreview(CancellationToken.None).WaitAsync(CameraTimeout);

			Assert.Equal(other.DeviceId, GetBoundCameraId(session.Native<ICamera>("camera")!));
			await WaitForNativeCameraStateAsync(other.DeviceId, "OPEN");
			await WaitUntilCameraIsStreamingAsync(session);
		}, includeRecordAudio: true);
	}

	// A StartVideoRecording during the recording ends it (StartVideoRecordingWhileRecordingRecordsIntoTheNewStream): the camera switch that
	// waited for that recording completes first.
	[Fact]
	public async Task StartVideoRecordingWhileACameraSwitchWaitsForTheRecordingRecordsWithTheSelectedCamera()
	{
		SetupBuilder();
		RequireVideoRecording();
		await SkipWithoutTwoCamerasAsync();
		var before = ListRecordingFiles();
		var first = new MemoryStream();
		var second = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			var other = GetOtherCamera(session);
			await session.Manager.StartVideoRecording(first, CancellationToken.None).WaitAsync(CameraTimeout);
			var firstFile = await WaitForRecordedVideoAsync(before);
			var recordingState = GetPrivateField<VideoRecordingState>(session.Manager, "videoRecordingState")!;
			await SelectCameraAsync(session, other);
			await AssertTheRecordingKeepsRunningAsync(recordingState, "the camera switch");

			await session.Manager.StartVideoRecording(second, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync([.. before, firstFile], "The second StartVideoRecording started no recording of its own (no new recording file received data).");

			Assert.Equal(other.DeviceId, GetBoundCameraId(session.Native<ICamera>("camera")!));
			Assert.True(await IsNativelyBoundAsync(session.VideoCapture), "The VideoCapture of the new recording is not bound.");
			AssertIsAPlayableVideo(await StopAndReadAsync(session, second));
			Assert.Equal(0, first.Length);
		}, includeRecordAudio: true);
	}

	[Fact]
	public async Task StartVideoRecordingWhileThePreviewAndTheVideoCaptureAreStillBoundAlsoBindsItsImageCapture()
	{
		SetupBuilder();
		RequireVideoRecording();
		RequireStillCapture();
		var before = ListRecordingFiles();

		await RunWithStreamingSessionAsync(async session =>
		{
			// A stop that can not bind the photo session (no camera is selected) leaves the Preview and the VideoCapture bound.
			await session.Manager.StartVideoRecording(new MemoryStream(), CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			session.View.SelectedCamera = null;
			await session.Manager.StopVideoRecording(CancellationToken.None).WaitAsync(CameraTimeout);
			Assert.True(await IsNativelyBoundAsync(session.CameraPreview));
			Assert.True(await IsNativelyBoundAsync(session.VideoCapture));
			var stream = new MemoryStream();

			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);

			Assert.True(await IsNativelyBoundAsync(session.ImageCapture), "The ImageCapture of the recording is not bound.");
			Assert.True(IsJpeg(await ReadAllBytesAsync(await TakePictureAsync(session))));
			AssertIsAPlayableVideo(await StopAndReadAsync(session, stream));
		}, includeRecordAudio: true);
	}

	// The video session binds the ImageCapture as well, so that pictures can be taken while recording. A StartVideoRecording during a
	// recording keeps the video session (StartVideoRecordingWhileRecordingRecordsIntoTheNewStream) unless one of its use cases is not
	// bound: here the ImageCapture, which the test unbinds itself.
	[Fact]
	public async Task StartVideoRecordingDuringARecordingWhoseImageCaptureIsNotBoundBindsTheImageCaptureAgain()
	{
		SetupBuilder();
		RequireVideoRecording();
		RequireStillCapture();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(new MemoryStream(), CancellationToken.None).WaitAsync(CameraTimeout);
			var firstFile = await WaitForRecordedVideoAsync(before);
			var recordingState = GetPrivateField<VideoRecordingState>(session.Manager, "videoRecordingState");
			Assert.NotNull(recordingState);
			(await GetNativeCameraProviderAsync()).Unbind(session.ImageCapture);
			Assert.False(await IsNativelyBoundAsync(session.ImageCapture));
			// Unbinding the ImageCapture makes CameraX reset its capture session, and a rebind during that reset once left CameraX without an open
			// camera (the new recording file stayed empty). CameraX publishes no state for the end of the reset, so the test lets the two seconds of
			// AssertTheRecordingKeepsRunningAsync pass, which also proves that the second start comes during a recording.
			await AssertTheRecordingKeepsRunningAsync(recordingState, "the unbind of the ImageCapture");

			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync([.. before, firstFile], "The second StartVideoRecording started no recording of its own (no new recording file received data).");

			Assert.True(await IsNativelyBoundAsync(session.ImageCapture), "The ImageCapture of the recording is not bound.");
			Assert.True(IsJpeg(await ReadAllBytesAsync(await TakePictureAsync(session))));
			AssertIsAPlayableVideo(await StopAndReadAsync(session, stream));
		}, includeRecordAudio: true);
	}

	[Fact]
	public async Task StopVideoRecordingAfterTheSelectedCameraWasClearedStillReturnsTheVideoButCanNotBindThePhotoSession()
	{
		SetupBuilder();
		RequireVideoRecording();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);
			session.View.SelectedCamera = null;

			var video = await StopAndReadAsync(session, stream);

			AssertIsAPlayableVideo(video);
			Assert.Equal(ImageCapture.CaptureModeMaximizeQuality, session.ImageCapture.CaptureMode);
			Assert.False(await IsNativelyBoundAsync(session.ImageCapture));
		}, includeRecordAudio: true);
	}

	[Fact]
	public async Task TakePictureWhileRecordingRaisesMediaCapturedWithAJpeg()
	{
		SetupBuilder();
		RequireVideoRecording();
		RequireStillCapture();
		var before = ListRecordingFiles();
		var stream = new MemoryStream();

		await RunWithStreamingSessionAsync(async session =>
		{
			var captured = new TaskCompletionSource<Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
			EventHandler<MediaCapturedEventArgs> onCaptured = (_, e) => captured.TrySetResult(e.Media);
			session.View.MediaCaptured += onCaptured;
			await session.Manager.StartVideoRecording(stream, CancellationToken.None).WaitAsync(CameraTimeout);
			await WaitForRecordedVideoAsync(before);

			await session.Manager.TakePicture(CancellationToken.None);
			var picture = await captured.Task.WaitAsync(CameraTimeout);

			Assert.True(IsJpeg(await ReadAllBytesAsync(picture)));
			GC.KeepAlive(onCaptured);
			AssertIsAPlayableVideo(await StopAndReadAsync(session, stream));
		}, includeRecordAudio: true);
	}

	[Fact]
	public void CameraConsumerCompletesTheTaskWhenTheRecordingIsFinalized()
	{
		SetupBuilder();
		var finalized = new TaskCompletionSource();
		var consumer = new CameraConsumer(finalized);

		consumer.Accept(CreateFinalizeEvent());

		Assert.True(finalized.Task.IsCompletedSuccessfully);
		Assert.Null(consumer.FailureReason);
		Assert.Equal(VideoRecordEvent.Finalize.ErrorNone, consumer.Error);
	}

	// The task completes even when the recording failed, so that StopVideoRecording does not wait forever. StopVideoRecording reads the
	// kept error to decide whether the file can hold the video recorded until then, and throws the kept failure reason as a CameraException
	// when the file holds no playable video.
	[Theory]
	[InlineData(VideoRecordEvent.Finalize.ErrorUnknown)]
	[InlineData(VideoRecordEvent.Finalize.ErrorFileSizeLimitReached)]
	[InlineData(VideoRecordEvent.Finalize.ErrorInsufficientStorage)]
	[InlineData(VideoRecordEvent.Finalize.ErrorSourceInactive)]
	[InlineData(VideoRecordEvent.Finalize.ErrorInvalidOutputOptions)]
	[InlineData(VideoRecordEvent.Finalize.ErrorEncodingFailed)]
	[InlineData(VideoRecordEvent.Finalize.ErrorRecorderError)]
	[InlineData(VideoRecordEvent.Finalize.ErrorNoValidData)]
	[InlineData(VideoRecordEvent.Finalize.ErrorDurationLimitReached)]
	[InlineData(VideoRecordEvent.Finalize.ErrorRecordingGarbageCollected)]
	public void CameraConsumerKeepsTheFailureWhenCameraXFinalizesTheRecordingWithAnError(int error)
	{
		SetupBuilder();
		var finalized = new TaskCompletionSource();
		var consumer = new CameraConsumer(finalized);

		consumer.Accept(CreateFinalizeEvent(error));

		Assert.True(finalized.Task.IsCompletedSuccessfully);
		Assert.Equal(error, consumer.Error);
		Assert.Equal($"CameraX finalized the recording with VideoRecordEvent.Finalize error code {error}", consumer.FailureReason);
	}

	[Fact]
	public void CameraConsumerAddsTheCauseOfTheErrorToTheFailure()
	{
		SetupBuilder();
		var consumer = new CameraConsumer(new TaskCompletionSource());
		using var cause = new Java.Lang.IllegalStateException("The video encoder stopped.");

		consumer.Accept(CreateFinalizeEvent(VideoRecordEvent.Finalize.ErrorEncodingFailed, cause));

		Assert.Equal($"CameraX finalized the recording with VideoRecordEvent.Finalize error code {VideoRecordEvent.Finalize.ErrorEncodingFailed} - The video encoder stopped.", consumer.FailureReason);
	}

	[Fact]
	public void CameraConsumerIgnoresEventsThatAreNotFinalize()
	{
		SetupBuilder();
		var finalized = new TaskCompletionSource();
		var consumer = new CameraConsumer(finalized);

		consumer.Accept(CreateRecordEvent<VideoRecordEvent.Start>());
		consumer.Accept(CreateRecordEvent<VideoRecordEvent.Status>());
		consumer.Accept(CreateRecordEvent<VideoRecordEvent.Pause>());
		consumer.Accept(CreateRecordEvent<VideoRecordEvent.Resume>());
		consumer.Accept(null);
		consumer.Accept(new Java.Lang.String("not a recording event"));

		Assert.False(finalized.Task.IsCompleted);
	}

	[Theory]
	[InlineData(VideoRecordEvent.Finalize.ErrorNone)]
	[InlineData(VideoRecordEvent.Finalize.ErrorSourceInactive)]
	public void CameraConsumerWithoutATaskIgnoresTheFinalizeEvent(int error)
	{
		SetupBuilder();
		var consumer = new CameraConsumer((TaskCompletionSource)null!);

		var exception = Record.Exception(() => consumer.Accept(CreateFinalizeEvent(error)));

		Assert.Null(exception);
	}
}