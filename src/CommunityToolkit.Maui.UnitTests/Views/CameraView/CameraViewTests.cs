using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.UnitTests.Mocks;
using CommunityToolkit.Maui.Views;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class CameraViewTests : BaseViewTest
{
	readonly CameraView cameraView = new();
	readonly MockCameraProvider mockCameraProvider;

	public CameraViewTests()
	{
		Assert.IsType<ICameraView>(cameraView, exactMatch: false);
		mockCameraProvider = (MockCameraProvider)ServiceProvider.GetRequiredService<ICameraProvider>();
	}

	[Fact]
	public void ScenarioInheritsTheCameraViewBindingContext()
	{
		var initialContext = new object();
		var nextContext = new object();
		var explicitContext = new object();
		var scenario = new PassthroughPhotoEffect();
		cameraView.BindingContext = initialContext;
		cameraView.Scenario = scenario;
		Assert.Same(initialContext, scenario.BindingContext);

		cameraView.BindingContext = nextContext;
		Assert.Same(nextContext, scenario.BindingContext);

		scenario.BindingContext = explicitContext;
		cameraView.BindingContext = initialContext;
		cameraView.Scenario = null;
		Assert.Same(explicitContext, scenario.BindingContext);
	}

	[Fact]
	public async Task CanceledCaptureDisposesItsLatePhotoWithoutCompletingTheNextCapture()
	{
		using var cancellation = new CancellationTokenSource();
		var first = cameraView.CaptureImage(static _ => ValueTask.CompletedTask, cancellation.Token);
		var firstCallbacks = cameraView.GetPictureCallbacks() ?? throw new InvalidOperationException("No pending capture.");
		cancellation.Cancel();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);

		var second = cameraView.CaptureImage(static _ => ValueTask.CompletedTask, TestContext.Current.CancellationToken);
		var stale = new MemoryStream([1]);
		firstCallbacks.Complete(stale);
		Assert.False(stale.CanRead);
		Assert.False(second.IsCompleted);

		var secondCallbacks = cameraView.GetPictureCallbacks() ?? throw new InvalidOperationException("No pending capture.");
		using var current = new MemoryStream([2]);
		secondCallbacks.Complete(current);
		Assert.Same(current, await second);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CanceledCaptureKeepsItsEffectExclusiveUntilItReturns()
	{
		using var cancellation = new CancellationTokenSource();
		using var releaseFirstEffect = new ManualResetEventSlim();
		var firstEffectStartedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var isFirstEffectRunning = 0;
		var didEffectsOverlap = false;
		using var firstPhoto = new MemoryStream([1]);
		using var secondPhoto = new MemoryStream([2]);
		cameraView.Scenario = new PhotoEffect(photo =>
		{
			if (ReferenceEquals(photo, firstPhoto))
			{
				Volatile.Write(ref isFirstEffectRunning, 1);
				firstEffectStartedSource.TrySetResult();
				releaseFirstEffect.Wait(TestContext.Current.CancellationToken);
				Volatile.Write(ref isFirstEffectRunning, 0);
			}
			else
			{
				didEffectsOverlap = Volatile.Read(ref isFirstEffectRunning) != 0;
			}

			return photo;
		});

		try
		{
			var firstTask = cameraView.CaptureImage(_ => Deliver(firstPhoto), cancellation.Token);
			await firstEffectStartedSource.Task.WaitAsync(TestContext.Current.CancellationToken);
			cancellation.Cancel();
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => firstTask);

			var secondTask = cameraView.CaptureImage(_ => Deliver(secondPhoto), TestContext.Current.CancellationToken);
			Assert.False(secondTask.IsCompleted);
			releaseFirstEffect.Set();
			Assert.Same(secondPhoto, await secondTask);
			Assert.False(didEffectsOverlap);
		}
		finally
		{
			releaseFirstEffect.Set();
		}

		ValueTask Deliver(Stream photo)
		{
			((ICameraView)cameraView).OnMediaCaptured(photo);
			return ValueTask.CompletedTask;
		}
	}

	sealed class PassthroughPhotoEffect : CameraEffectScenario
	{
		public override Stream ApplyPhotoEffect(Stream photo) => photo;
	}

	[Fact]
	public void VerifyDefaults()
	{
		Assert.Equal(CameraViewDefaults.IsAvailable, cameraView.IsAvailable);
		Assert.Equal(CameraViewDefaults.IsTorchOn, cameraView.IsTorchOn);
		Assert.Equal(CameraViewDefaults.IsCameraBusy, cameraView.IsBusy);
		Assert.Equal(CameraViewDefaults.ZoomFactor, cameraView.ZoomFactor);
		Assert.Equal(CameraViewDefaults.ImageCaptureResolution, cameraView.ImageCaptureResolution);
		Assert.Equal(CameraViewDefaults.CameraFlashMode, cameraView.CameraFlashMode);
		Assert.Null(mockCameraProvider.AvailableCameras);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ZoomFactor_WithSelectedCamera_IsCoercedToRange()
	{
		if (mockCameraProvider.AvailableCameras is null)
		{
			await mockCameraProvider.RefreshAvailableCameras(TestContext.Current.CancellationToken);

			if (mockCameraProvider.AvailableCameras is null)
			{
				throw new InvalidOperationException();
			}
		}

		cameraView.SelectedCamera = mockCameraProvider.AvailableCameras[0];
		cameraView.ZoomFactor = 0.5f; // Below minimum
		Assert.Equal(1.0f, cameraView.ZoomFactor);

		cameraView.ZoomFactor = 6.0f; // Above maximum
		Assert.Equal(5.0f, cameraView.ZoomFactor);
	}

	[Fact]
	public void OnMediaCaptured_RaisesMediaCapturedEvent()
	{
		bool eventRaised = false;
		cameraView.MediaCaptured += (sender, args) => eventRaised = true;

		var imageData = new MemoryStream();
		((ICameraView)cameraView).OnMediaCaptured(imageData);

		Assert.True(eventRaised);
	}

	[Fact]
	public void OnMediaCaptured_WithAThrowingSubscriber_RaisesMediaCaptureFailedOnceWithItsMessageAndThrowsNothing()
	{
		var failures = new List<string>();
		EventHandler<MediaCaptureFailedEventArgs> failureHandler = (_, e) => failures.Add(e.FailureReason);
		cameraView.MediaCaptureFailed += failureHandler;
		cameraView.MediaCaptured += ThrowingSubscriber;

		var exception = Record.Exception(() => ((ICameraView)cameraView).OnMediaCaptured(new MemoryStream()));

		Assert.Null(exception);
		Assert.Equal(["The subscriber failed."], failures);
		GC.KeepAlive(failureHandler);
	}

	[Fact]
	public void OnMediaCaptured_WithoutAThrowingSubscriber_RaisesNoMediaCaptureFailed()
	{
		var failures = new List<string>();
		EventHandler<MediaCaptureFailedEventArgs> failureHandler = (_, e) => failures.Add(e.FailureReason);
		cameraView.MediaCaptureFailed += failureHandler;
		cameraView.MediaCaptured += (_, _) => { };

		((ICameraView)cameraView).OnMediaCaptured(new MemoryStream());

		Assert.Empty(failures);
		GC.KeepAlive(failureHandler);
	}

	[Fact]
	public void OnMediaCaptured_WithAThrowingSubscriber_DoesNotCallTheSubscribersAfterIt()
	{
		var wasLaterSubscriberCalled = false;
		EventHandler<MediaCapturedEventArgs> laterSubscriber = (_, _) => wasLaterSubscriberCalled = true;
		cameraView.MediaCaptured += ThrowingSubscriber;
		cameraView.MediaCaptured += laterSubscriber;

		((ICameraView)cameraView).OnMediaCaptured(new MemoryStream());

		Assert.False(wasLaterSubscriberCalled);
		GC.KeepAlive(laterSubscriber);
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CaptureImage_WhenAMediaCapturedSubscriberThrows_ReturnsTheImageAndRaisesMediaCaptureFailedOnce(bool answersLaterOnAnotherThread)
	{
		var failures = new List<string>();
		EventHandler<MediaCaptureFailedEventArgs> failureHandler = (_, e) => failures.Add(e.FailureReason);
		cameraView.MediaCaptureFailed += failureHandler;
		cameraView.MediaCaptured += ThrowingSubscriber;
		var image = new MemoryStream();
		Exception? answerException = null;
		var answered = new TaskCompletionSource();

		ValueTask TakePlatformPicture(CancellationToken token)
		{
			if (answersLaterOnAnotherThread)
			{
				_ = Task.Run(() =>
				{
					answerException = Record.Exception(() => ((ICameraView)cameraView).OnMediaCaptured(image));
					answered.SetResult();
				}, CancellationToken.None);
			}
			else
			{
				answerException = Record.Exception(() => ((ICameraView)cameraView).OnMediaCaptured(image));
				answered.SetResult();
			}

			return ValueTask.CompletedTask;
		}

		var captured = await cameraView.CaptureImage(TakePlatformPicture, TestContext.Current.CancellationToken);
		await answered.Task.WaitAsync(TestContext.Current.CancellationToken);

		Assert.Same(image, captured);
		Assert.Null(answerException);
		Assert.Equal(["The subscriber failed."], failures);
		GC.KeepAlive(failureHandler);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CaptureImage_AfterAMediaCapturedSubscriberThrew_CapturesAgain()
	{
		cameraView.MediaCaptured += ThrowingSubscriber;

		ValueTask TakePlatformPicture(CancellationToken token)
		{
			((ICameraView)cameraView).OnMediaCaptured(new MemoryStream());
			return ValueTask.CompletedTask;
		}

		var first = await cameraView.CaptureImage(TakePlatformPicture, TestContext.Current.CancellationToken);
		var second = await cameraView.CaptureImage(TakePlatformPicture, TestContext.Current.CancellationToken);

		Assert.NotSame(first, second);
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[InlineData(true)]
	[InlineData(false)]
	public async Task CaptureImage_AfterSubscriberReadsToEnd_ReturnsUnreadImage(bool isSeekable)
	{
		using var source = isSeekable ? new MemoryStream([0, 42, 17]) : new NonSeekablePhoto([0, 42, 17]);
		source.ReadByte();
		Stream? eventStream = null;
		using var eventBytes = new MemoryStream();
		EventHandler<MediaCapturedEventArgs> handler = (_, args) =>
		{
			eventStream = args.Media;
			args.Media.CopyTo(eventBytes);
		};
		cameraView.MediaCaptured += handler;

		using var captured = await cameraView.CaptureImage(_ =>
		{
			((ICameraView)cameraView).OnMediaCaptured(source);
			return ValueTask.CompletedTask;
		}, TestContext.Current.CancellationToken);

		Assert.Equal(new byte[] { 42, 17 }, eventBytes.ToArray());
		Assert.Equal(isSeekable, ReferenceEquals(eventStream, captured));
		Assert.Equal(42, captured.ReadByte());
		Assert.Equal(17, captured.ReadByte());
		Assert.Equal(-1, captured.ReadByte());
		Assert.Equal(isSeekable, source.CanRead);
		eventStream?.Dispose();
		GC.KeepAlive(handler);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CancelingWhileBufferingAllowsAnotherCaptureAndDiscardsTheLatePhoto()
	{
		using var cancellation = new CancellationTokenSource();
		using var source = new BlockedPhoto();
		var eventCount = 0;
		EventHandler<MediaCapturedEventArgs> handler = (_, _) => eventCount++;
		cameraView.MediaCaptured += handler;
		var captureTask = cameraView.CaptureImage(_ =>
		{
			((ICameraView)cameraView).OnMediaCaptured(source);
			return ValueTask.CompletedTask;
		}, cancellation.Token);

		try
		{
			Assert.Equal(cancellation.Token, source.CopyToken);
			cancellation.Cancel();
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => captureTask);
			using var next = new MemoryStream([42]);
			using var captured = await cameraView.CaptureImage(_ =>
			{
				((ICameraView)cameraView).OnMediaCaptured(next);
				return ValueTask.CompletedTask;
			}, TestContext.Current.CancellationToken);
			Assert.Same(next, captured);
		}
		finally
		{
			source.FinishCopy();
		}
		await source.DisposedTask.WaitAsync(TestContext.Current.CancellationToken);
		Assert.Equal(1, eventCount);
		GC.KeepAlive(handler);
	}

	sealed class BlockedPhoto : MemoryStream
	{
		readonly TaskCompletionSource releaseSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
		readonly TaskCompletionSource disposedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public override bool CanSeek => false;
		public CancellationToken CopyToken { get; private set; }
		public Task DisposedTask => disposedSource.Task;
		public void FinishCopy() => releaseSource.TrySetResult();
		public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
		{
			CopyToken = cancellationToken;
			return releaseSource.Task;
		}
		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);
			disposedSource.TrySetResult();
		}
	}

	sealed class NonSeekablePhoto(byte[] bytes) : MemoryStream(bytes)
	{
		public override bool CanSeek => false;
		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CaptureImage_WithPhotoEffect_DeliversTheEffectResult(bool replacesPhoto)
	{
		using var original = new MemoryStream([1]);
		using var replacement = new MemoryStream([2]);
		var expected = replacesPhoto ? replacement : original;
		using var effect = new PhotoEffect(_ => expected);
		cameraView.Scenario = effect;
		Stream? eventPhoto = null;
		EventHandler<MediaCapturedEventArgs> handler = (_, args) => eventPhoto = args.Media;
		cameraView.MediaCaptured += handler;

		ValueTask TakePlatformPicture(CancellationToken token)
		{
			cameraView.Scenario = null;
			((ICameraView)cameraView).OnMediaCaptured(original);
			return ValueTask.CompletedTask;
		}

		var photo = await cameraView.CaptureImage(TakePlatformPicture, TestContext.Current.CancellationToken);

		Assert.Same(expected, photo);
		Assert.Same(expected, eventPhoto);
		Assert.Equal(!replacesPhoto, original.CanRead);
		Assert.True(photo.CanRead);
		GC.KeepAlive(handler);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CaptureImage_WhenPhotoEffectThrows_ReportsCaptureFailure()
	{
		using var original = new MemoryStream([1]);
		using var effect = new PhotoEffect(_ => throw new InvalidOperationException("The photo effect failed."));
		cameraView.Scenario = effect;
		var failures = new List<string>();
		var captured = false;
		EventHandler<MediaCaptureFailedEventArgs> failureHandler = (_, args) => failures.Add(args.FailureReason);
		EventHandler<MediaCapturedEventArgs> capturedHandler = (_, _) => captured = true;
		cameraView.MediaCaptureFailed += failureHandler;
		cameraView.MediaCaptured += capturedHandler;

		ValueTask TakePlatformPicture(CancellationToken token)
		{
			((ICameraView)cameraView).OnMediaCaptured(original);
			return ValueTask.CompletedTask;
		}

		var exception = await Assert.ThrowsAsync<CameraException>(() => cameraView.CaptureImage(TakePlatformPicture, TestContext.Current.CancellationToken));

		Assert.Equal("The photo effect failed.", exception.Message);
		Assert.Equal(["The photo effect failed."], failures);
		Assert.False(captured);
		Assert.False(original.CanRead);
		GC.KeepAlive(failureHandler);
		GC.KeepAlive(capturedHandler);
	}

	static void ThrowingSubscriber(object? sender, MediaCapturedEventArgs e) => throw new InvalidOperationException("The subscriber failed.");

	[Fact]
	public async Task StartVideoRecording_ShouldThrowException()
	{
		var imageData = new MemoryStream();

		await Assert.ThrowsAsync<InvalidOperationException>(() => cameraView.StartVideoRecording(imageData, TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task StopVideoRecording_ShouldThrowException()
	{
		var imageData = new MemoryStream();

		await Assert.ThrowsAsync<InvalidOperationException>(() => cameraView.StopVideoRecording(TestContext.Current.CancellationToken));
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task OnMediaCapturedFailed_RaisesMediaCaptureFailedEvent()
	{
		const string failureMessage = "Proof that this test passes";

		bool wasEventRaised = false;
		var mediaCaptureFailedTcs = new TaskCompletionSource<MediaCaptureFailedEventArgs>();
		cameraView.MediaCaptureFailed += HandleMediaCaptureFailed;

		((ICameraView)cameraView).OnMediaCapturedFailed(failureMessage);

		var mediaCaptureFailedEventArgs = await mediaCaptureFailedTcs.Task.WaitAsync(TestContext.Current.CancellationToken);

		Assert.True(wasEventRaised);
		Assert.Equal(failureMessage, mediaCaptureFailedEventArgs.FailureReason);

		void HandleMediaCaptureFailed(object? sender, MediaCaptureFailedEventArgs e)
		{
			cameraView.MediaCaptureFailed -= HandleMediaCaptureFailed;
			wasEventRaised = true;
			mediaCaptureFailedTcs.SetResult(e);
		}
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task OnErrorOccurred_RaisesErrorOccurredEvent()
	{
		Exception failureException = new CameraException("Proof that this test passes");

		bool wasEventRaised = false;
		var errorOccurredTcs = new TaskCompletionSource<ErrorOccurredEventArgs>();
		cameraView.ErrorOccurred += HandleErrorOccurred;

		((ICameraView)cameraView).OnErrorOccurred(failureException);

		var errorOccurredEventArgs = await errorOccurredTcs.Task.WaitAsync(TestContext.Current.CancellationToken);

		Assert.True(wasEventRaised);
		Assert.Equal(failureException, errorOccurredEventArgs.Exception);

		void HandleErrorOccurred(object? sender, ErrorOccurredEventArgs e)
		{
			cameraView.ErrorOccurred -= HandleErrorOccurred;
			wasEventRaised = true;
			errorOccurredTcs.SetResult(e);
		}
	}

	// ICommand.Execute cannot return the task of the work that a command starts: an exception that escaped a command would reach no caller and
	// end the app, and an app that binds the command in XAML cannot catch it. Without a handler (a view that is not shown, or whose handler was
	// disconnected) every command fails: the failure must reach the app once, through the event that describes it.
	[Fact]
	public void CaptureImageCommand_WithoutHandler_RaisesMediaCaptureFailedOnceAndLetsNothingEscape()
	{
		var failures = new List<string>();
		EventHandler<MediaCaptureFailedEventArgs> handleMediaCaptureFailed = (_, e) => failures.Add(e.FailureReason);
		cameraView.MediaCaptureFailed += handleMediaCaptureFailed;

		var escaped = ExecuteRecordingEscapedExceptions(() => cameraView.CaptureImageCommand.Execute(CancellationToken.None));

		Assert.Empty(escaped);
		Assert.Equal("Unable to retrieve Handler", Assert.Single(failures));
		GC.KeepAlive(handleMediaCaptureFailed);
	}

	[Fact]
	public void CaptureImageCommand_WithCancelledToken_EndsWithoutEventAndLetsNothingEscape()
	{
		var failures = new List<string>();
		EventHandler<MediaCaptureFailedEventArgs> handleMediaCaptureFailed = (_, e) => failures.Add(e.FailureReason);
		cameraView.MediaCaptureFailed += handleMediaCaptureFailed;
		using var cancellationTokenSource = new CancellationTokenSource();
		cancellationTokenSource.Cancel();

		var escaped = ExecuteRecordingEscapedExceptions(() => cameraView.CaptureImageCommand.Execute(cancellationTokenSource.Token));

		Assert.Empty(escaped);
		Assert.Empty(failures);
		GC.KeepAlive(handleMediaCaptureFailed);
	}

	[Fact]
	public void StartCameraPreviewCommand_WithoutHandler_RaisesErrorOccurredOnceAndLetsNothingEscape()
	{
		var errors = new List<Exception>();
		EventHandler<ErrorOccurredEventArgs> handleErrorOccurred = (_, e) => errors.Add(e.Exception);
		cameraView.ErrorOccurred += handleErrorOccurred;

		var escaped = ExecuteRecordingEscapedExceptions(() => cameraView.StartCameraPreviewCommand.Execute(CancellationToken.None));

		Assert.Empty(escaped);
		Assert.Equal("Unable to retrieve Handler", Assert.IsType<InvalidOperationException>(Assert.Single(errors)).Message);
		GC.KeepAlive(handleErrorOccurred);
	}

	[Fact]
	public void StopCameraPreviewCommand_WithoutHandler_RaisesErrorOccurredOnceAndLetsNothingEscape()
	{
		var errors = new List<Exception>();
		EventHandler<ErrorOccurredEventArgs> handleErrorOccurred = (_, e) => errors.Add(e.Exception);
		cameraView.ErrorOccurred += handleErrorOccurred;

		var escaped = ExecuteRecordingEscapedExceptions(() => cameraView.StopCameraPreviewCommand.Execute(null));

		Assert.Empty(escaped);
		Assert.Equal("Unable to retrieve Handler", Assert.IsType<InvalidOperationException>(Assert.Single(errors)).Message);
		GC.KeepAlive(handleErrorOccurred);
	}

	[Fact]
	public void StartVideoRecordingCommand_WithoutHandler_RaisesMediaCaptureFailedOnceAndLetsNothingEscape()
	{
		var failures = new List<string>();
		EventHandler<MediaCaptureFailedEventArgs> handleMediaCaptureFailed = (_, e) => failures.Add(e.FailureReason);
		cameraView.MediaCaptureFailed += handleMediaCaptureFailed;
		using var stream = new MemoryStream();

		var escaped = ExecuteRecordingEscapedExceptions(() => cameraView.StartVideoRecordingCommand.Execute(stream));

		Assert.Empty(escaped);
		Assert.Equal("Unable to retrieve Handler", Assert.Single(failures));
		GC.KeepAlive(handleMediaCaptureFailed);
	}

	[Fact]
	public void StopVideoRecordingCommand_WithoutHandler_RaisesMediaCaptureFailedOnceAndLetsNothingEscape()
	{
		var failures = new List<string>();
		EventHandler<MediaCaptureFailedEventArgs> handleMediaCaptureFailed = (_, e) => failures.Add(e.FailureReason);
		cameraView.MediaCaptureFailed += handleMediaCaptureFailed;

		var escaped = ExecuteRecordingEscapedExceptions(() => cameraView.StopVideoRecordingCommand.Execute(CancellationToken.None));

		Assert.Empty(escaped);
		Assert.Equal("Unable to retrieve Handler", Assert.Single(failures));
		GC.KeepAlive(handleMediaCaptureFailed);
	}

	// An async void command posts its exceptions to the SynchronizationContext that was current when it started, which rethrows them in an
	// app, and the app ends.
	internal static IReadOnlyList<Exception> ExecuteRecordingEscapedExceptions(Action execute)
	{
		var recorder = new AsyncVoidExceptionRecorder();
		var previous = SynchronizationContext.Current;
		SynchronizationContext.SetSynchronizationContext(recorder);

		try
		{
			execute();
		}
		catch (Exception ex)
		{
			recorder.Add(ex);
		}
		finally
		{
			SynchronizationContext.SetSynchronizationContext(previous);
		}

		return recorder.Exceptions;
	}

	sealed class PhotoEffect(Func<Stream, Stream> apply) : CameraEffectScenario
	{
		public override Stream ApplyPhotoEffect(Stream photo) => apply(photo);
	}

	sealed class AsyncVoidExceptionRecorder : SynchronizationContext
	{
		readonly List<Exception> exceptions = [];

		public IReadOnlyList<Exception> Exceptions
		{
			get
			{
				lock (exceptions)
				{
					return [.. exceptions];
				}
			}
		}

		public void Add(Exception exception)
		{
			lock (exceptions)
			{
				exceptions.Add(exception);
			}
		}

		public override void Post(SendOrPostCallback d, object? state)
		{
			try
			{
				d(state);
			}
			catch (Exception ex)
			{
				Add(ex);
			}
		}

		public override void Send(SendOrPostCallback d, object? state) => Post(d, state);

		public override SynchronizationContext CreateCopy() => this;
	}
}