using System.ComponentModel;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.UnitTests.Mocks;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Handlers;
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
		var scenario = new NoOpScenario();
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
	public void PhotoEffectInheritsTheCameraViewBindingContext()
	{
		var initialContext = new object();
		var nextContext = new object();
		var explicitContext = new object();
		var photoEffect = new TestPhotoEffect(static photo => photo);
		cameraView.BindingContext = initialContext;
		cameraView.PhotoEffect = photoEffect;
		Assert.Same(initialContext, photoEffect.BindingContext);

		cameraView.BindingContext = nextContext;
		Assert.Same(nextContext, photoEffect.BindingContext);

		photoEffect.BindingContext = explicitContext;
		cameraView.BindingContext = initialContext;
		cameraView.PhotoEffect = null;
		Assert.Same(explicitContext, photoEffect.BindingContext);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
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
		cameraView.PhotoEffect = new TestPhotoEffect(photo =>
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

	[Fact]
	public void VerifyDefaults()
	{
		Assert.Equal(CameraViewDefaults.IsAvailable, cameraView.IsAvailable);
		Assert.Equal(CameraViewDefaults.IsTorchOn, cameraView.IsTorchOn);
		Assert.Equal(CameraViewDefaults.IsCameraBusy, cameraView.IsBusy);
		Assert.Equal(CameraViewDefaults.ZoomFactor, cameraView.ZoomFactor);
		Assert.Equal(CameraViewDefaults.ImageCaptureResolution, cameraView.ImageCaptureResolution);
		Assert.Equal(CameraViewDefaults.CameraFlashMode, cameraView.CameraFlashMode);
		Assert.Equal(CameraViewDefaults.PreviewAspect, cameraView.PreviewAspect);
		Assert.Null(mockCameraProvider.AvailableCameras);
	}

	[Fact]
	public void PreviewAspectShowsTheWholePictureByDefault()
	{
		// Arrange
		var view = new CameraView();

		// Act
		var previewAspect = view.PreviewAspect;

		// Assert
		Assert.Equal(Aspect.AspectFit, previewAspect);
		Assert.False(view.IsSet(CameraView.PreviewAspectProperty));
	}

	[Fact]
	public void PreviewAspectFollowsItsBinding()
	{
		// Arrange
		var source = new PreviewAspectSource(Aspect.AspectFill);
		var binding = Binding.Create(static (PreviewAspectSource viewModel) => viewModel.PreviewAspect, source: source);

		// Act
		cameraView.SetBinding(CameraView.PreviewAspectProperty, binding);

		// Assert
		Assert.Equal(Aspect.AspectFill, cameraView.PreviewAspect);
		Assert.Equal(Aspect.AspectFill, ((ICameraView)cameraView).PreviewAspect);
		Assert.True(cameraView.IsSet(CameraView.PreviewAspectProperty));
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

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task IsBusy_WhileACaptureRuns_IsTrueUntilTheCaptureReturnsItsImage()
	{
		// Arrange
		var isBusyValues = RecordIsBusyValues(cameraView);
		using var image = new MemoryStream([1]);

		// Act
		var captureTask = cameraView.CaptureImage(static _ => ValueTask.CompletedTask, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(cameraView.IsBusy);

		// Act
		((ICameraView)cameraView).OnMediaCaptured(image);
		await captureTask;

		// Assert
		Assert.False(cameraView.IsBusy);
		Assert.Equal([true, false], isBusyValues);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task IsBusy_WhenThePlatformReportsAFailure_BecomesFalse()
	{
		// Arrange
		var isBusyValues = RecordIsBusyValues(cameraView);

		// Act
		var captureTask = cameraView.CaptureImage(_ =>
		{
			((ICameraView)cameraView).OnMediaCapturedFailed("The platform failed.");
			return ValueTask.CompletedTask;
		}, TestContext.Current.CancellationToken);
		await Assert.ThrowsAsync<CameraException>(() => captureTask);

		// Assert
		Assert.False(cameraView.IsBusy);
		Assert.Equal([true, false], isBusyValues);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task IsBusy_WhenThePlatformCaptureThrows_BecomesFalse()
	{
		// Arrange
		var isBusyValues = RecordIsBusyValues(cameraView);

		// Act
		var captureTask = cameraView.CaptureImage(static _ => throw new CameraException("The capture could not start."), TestContext.Current.CancellationToken);
		await Assert.ThrowsAsync<CameraException>(() => captureTask);

		// Assert
		Assert.False(cameraView.IsBusy);
		Assert.Equal([true, false], isBusyValues);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task IsBusy_WhenTheCaptureIsCanceled_BecomesFalse()
	{
		// Arrange
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		var isBusyValues = RecordIsBusyValues(cameraView);
		var captureTask = cameraView.CaptureImage(static _ => ValueTask.CompletedTask, cancellation.Token);

		// Act
		cancellation.Cancel();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => captureTask);

		// Assert
		Assert.False(cameraView.IsBusy);
		Assert.Equal([true, false], isBusyValues);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task IsBusy_WhenAWaitingCaptureIsCanceled_StaysTrueForTheRunningCapture()
	{
		// Arrange
		using var cancellation = new CancellationTokenSource();
		using var image = new MemoryStream([1]);
		var isBusyValues = RecordIsBusyValues(cameraView);
		var runningCaptureTask = cameraView.CaptureImage(static _ => ValueTask.CompletedTask, TestContext.Current.CancellationToken);
		var waitingCaptureTask = cameraView.CaptureImage(static _ => ValueTask.CompletedTask, cancellation.Token);

		// Act
		cancellation.Cancel();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waitingCaptureTask);

		// Assert
		Assert.True(cameraView.IsBusy);
		Assert.Equal([true], isBusyValues);

		// Act
		((ICameraView)cameraView).OnMediaCaptured(image);
		await runningCaptureTask;

		// Assert
		Assert.False(cameraView.IsBusy);
		Assert.Equal([true, false], isBusyValues);
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[InlineData(true)]
	[InlineData(false)]
	public async Task CaptureImage_AfterAnIsBusyChangedHandlerThrew_CapturesAgain(bool isBusyValueThatThrows)
	{
		// Arrange
		using var firstImage = new MemoryStream([1]);
		using var secondImage = new MemoryStream([2]);
		cameraView.PropertyChanged += ThrowOnIsBusyChanged;
		var exception = await Record.ExceptionAsync(() => cameraView.CaptureImage(DeliverPhoto(firstImage), TestContext.Current.CancellationToken));
		cameraView.PropertyChanged -= ThrowOnIsBusyChanged;

		// Act
		var captured = await cameraView.CaptureImage(DeliverPhoto(secondImage), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("The IsBusy handler failed.", Assert.IsType<InvalidOperationException>(exception).Message);
		Assert.Same(secondImage, captured);

		void ThrowOnIsBusyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == nameof(CameraView.IsBusy) && cameraView.IsBusy == isBusyValueThatThrows)
			{
				throw new InvalidOperationException("The IsBusy handler failed.");
			}
		}
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task IsBusy_WhenTheCaptureRunsOffTheMainThread_ChangesOnTheMainThreadToTheCurrentState()
	{
		// Arrange
		var dispatchedActions = new Queue<Action>();
		DispatcherProvider.SetCurrent(new QueueingDispatcherProvider(dispatchedActions));
		var view = new CameraView();
		var isBusyValues = RecordIsBusyValues(view);
		using var firstImage = new MemoryStream([1]);
		using var secondImage = new MemoryStream([2]);

		// Act
		var firstCaptureTask = view.CaptureImage(static _ => ValueTask.CompletedTask, TestContext.Current.CancellationToken);

		// Assert
		Assert.False(view.IsBusy);

		// Act
		dispatchedActions.Dequeue().Invoke();

		// Assert
		Assert.True(view.IsBusy);

		// Act
		((ICameraView)view).OnMediaCaptured(firstImage);
		await firstCaptureTask;
		var secondCaptureTask = view.CaptureImage(static _ => ValueTask.CompletedTask, TestContext.Current.CancellationToken);
		dispatchedActions.Dequeue().Invoke();

		// Assert
		Assert.True(view.IsBusy);

		// Act
		((ICameraView)view).OnMediaCaptured(secondImage);
		await secondCaptureTask;
		while (dispatchedActions.TryDequeue(out var updateIsBusy))
		{
			updateIsBusy();
		}

		// Assert
		Assert.False(view.IsBusy);
		Assert.Equal([true, false], isBusyValues);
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

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CaptureImage_UsesThePhotoEffectThatWasSetWhenTheCaptureStarted()
	{
		using var original = new MemoryStream([1]);
		using var resultOfFirstEffect = new MemoryStream([2]);
		var didSecondEffectRun = false;
		cameraView.PhotoEffect = new TestPhotoEffect(_ => resultOfFirstEffect);

		ValueTask TakePlatformPicture(CancellationToken token)
		{
			cameraView.PhotoEffect = new TestPhotoEffect(photo =>
			{
				didSecondEffectRun = true;
				return photo;
			});
			((ICameraView)cameraView).OnMediaCaptured(original);
			return ValueTask.CompletedTask;
		}

		var photo = await cameraView.CaptureImage(TakePlatformPicture, TestContext.Current.CancellationToken);

		Assert.Same(resultOfFirstEffect, photo);
		Assert.False(didSecondEffectRun);
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CaptureImage_WithPhotoEffect_DeliversTheEffectResult(bool replacesPhoto)
	{
		using var original = new MemoryStream([1]);
		using var replacement = new MemoryStream([2]);
		var expected = replacesPhoto ? replacement : original;
		var effect = new TestPhotoEffect(_ => expected);
		cameraView.PhotoEffect = effect;
		Stream? eventPhoto = null;
		EventHandler<MediaCapturedEventArgs> handler = (_, args) => eventPhoto = args.Media;
		cameraView.MediaCaptured += handler;

		ValueTask TakePlatformPicture(CancellationToken token)
		{
			cameraView.PhotoEffect = null;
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
	public async Task CaptureImage_WhenPhotoEffectThrows_ThrowsCameraExceptionWithTheEffectException()
	{
		using var original = new MemoryStream([1]);
		var effectException = new InvalidOperationException("The photo effect failed.");
		cameraView.PhotoEffect = new TestPhotoEffect(_ => throw effectException);
		var failures = new List<string>();
		var captured = false;
		EventHandler<MediaCaptureFailedEventArgs> failureHandler = (_, args) => failures.Add(args.FailureReason);
		EventHandler<MediaCapturedEventArgs> capturedHandler = (_, _) => captured = true;
		cameraView.MediaCaptureFailed += failureHandler;
		cameraView.MediaCaptured += capturedHandler;

		var exception = await Assert.ThrowsAsync<CameraException>(() => cameraView.CaptureImage(DeliverPhoto(original), TestContext.Current.CancellationToken));

		Assert.Equal("The photo effect failed.", exception.Message);
		Assert.Same(effectException, exception.InnerException);
		Assert.Equal(["The photo effect failed."], failures);
		Assert.False(captured);
		Assert.False(original.CanRead);
		GC.KeepAlive(failureHandler);
		GC.KeepAlive(capturedHandler);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CaptureImage_AppliesThePhotoEffectWhileAScenarioIsSet()
	{
		using var original = new MemoryStream([1]);
		using var replacement = new MemoryStream([2]);
		cameraView.Scenario = new NoOpScenario();
		cameraView.PhotoEffect = new TestPhotoEffect(_ => replacement);

		var photo = await cameraView.CaptureImage(DeliverPhoto(original), TestContext.Current.CancellationToken);

		Assert.Same(replacement, photo);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CaptureImage_PassesTheCaptureTokenToThePhotoEffect()
	{
		using var cancellation = new CancellationTokenSource();
		using var original = new MemoryStream([1]);
		var effectStartedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var effectCanceledSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var effectToken = CancellationToken.None;
		cameraView.PhotoEffect = new AsyncTestPhotoEffect(async (photo, token) =>
		{
			effectToken = token;
			effectStartedSource.TrySetResult();
			try
			{
				await Task.Delay(Timeout.Infinite, token);
			}
			catch (OperationCanceledException)
			{
				effectCanceledSource.TrySetResult();
				throw;
			}

			return photo.Stream;
		});

		var captureTask = cameraView.CaptureImage(DeliverPhoto(original), cancellation.Token);
		await effectStartedSource.Task.WaitAsync(TestContext.Current.CancellationToken);
		Assert.Equal(cancellation.Token, effectToken);
		cancellation.Cancel();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => captureTask);
		await effectCanceledSource.Task.WaitAsync(TestContext.Current.CancellationToken);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CaptureImage_WhenThePhotoEffectEndsWithTheCanceledToken_ThrowsOperationCanceledExceptionAndRaisesNoFailure()
	{
		using var cancellation = new CancellationTokenSource();
		using var original = new DisposalSignalingPhoto();
		var failures = new List<string>();
		EventHandler<MediaCaptureFailedEventArgs> failureHandler = (_, args) => failures.Add(args.FailureReason);
		cameraView.MediaCaptureFailed += failureHandler;
		var effectStartedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		Task? capture = null;
		cameraView.PhotoEffect = CreateEffectThatEndsInsideTheTokenCancel(effectStartedSource, () => capture?.IsCompleted is true);

		capture = cameraView.CaptureImage(DeliverPhoto(original), cancellation.Token);
		await effectStartedSource.Task.WaitAsync(TestContext.Current.CancellationToken);
		await Task.Run(cancellation.Cancel, TestContext.Current.CancellationToken);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => capture);
		Assert.Empty(failures);
		Assert.True(original.DisposedTask.IsCompleted);
		GC.KeepAlive(failureHandler);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CaptureImageCommand_WhenThePhotoEffectEndsWithTheCanceledToken_RaisesNoFailure()
	{
		using var view = new DeliveringCameraView();
		using var cancellation = new CancellationTokenSource();
		using var original = new DisposalSignalingPhoto();
		var failures = new List<string>();
		EventHandler<MediaCaptureFailedEventArgs> failureHandler = (_, args) => failures.Add(args.FailureReason);
		view.MediaCaptureFailed += failureHandler;
		var effectStartedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		view.PictureDelivery = _ =>
		{
			((ICameraView)view).OnMediaCaptured(original);
			return ValueTask.CompletedTask;
		};
		view.PhotoEffect = CreateEffectThatEndsInsideTheTokenCancel(effectStartedSource, () => !view.IsCapturePending);

		view.CaptureImageCommand.Execute(cancellation.Token);
		await effectStartedSource.Task.WaitAsync(TestContext.Current.CancellationToken);
		await Task.Run(cancellation.Cancel, TestContext.Current.CancellationToken);
		await Task.Run(() => SpinWait.SpinUntil(() => !view.IsCapturePending, TimeSpan.FromSeconds(5)), TestContext.Current.CancellationToken);

		Assert.False(view.IsCapturePending);
		Assert.Empty(failures);
		Assert.True(original.DisposedTask.IsCompleted);
		GC.KeepAlive(failureHandler);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CaptureImage_WhenACanceledCaptureWaitsForTheRunningPhotoEffect_DisposesItsPhotoAtOnceAndNeverRunsItsEffect()
	{
		using var cancelFirstCapture = new CancellationTokenSource();
		using var cancelSecondCapture = new CancellationTokenSource();
		using var releaseFirstEffect = new ManualResetEventSlim();
		var firstEffectStartedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var effectRunCount = 0;
		cameraView.PhotoEffect = new TestPhotoEffect(photo =>
		{
			if (Interlocked.Increment(ref effectRunCount) == 1)
			{
				firstEffectStartedSource.TrySetResult();
				releaseFirstEffect.Wait();
			}

			return photo;
		});

		try
		{
			using var firstPhoto = new MemoryStream([1]);
			var firstCaptureTask = cameraView.CaptureImage(DeliverPhoto(firstPhoto), cancelFirstCapture.Token);
			await firstEffectStartedSource.Task.WaitAsync(TestContext.Current.CancellationToken);
			cancelFirstCapture.Cancel();
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => firstCaptureTask);

			using var secondPhoto = new DisposalSignalingPhoto();
			var secondCaptureTask = cameraView.CaptureImage(DeliverPhoto(secondPhoto), cancelSecondCapture.Token);
			cancelSecondCapture.Cancel();
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => secondCaptureTask);

			await secondPhoto.DisposedTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		}
		finally
		{
			releaseFirstEffect.Set();
		}

		Assert.Equal(1, effectRunCount);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CaptureImage_WhenPhotoEffectReturnsNull_ThrowsCameraExceptionAndDisposesThePhoto()
	{
		using var original = new MemoryStream([1]);
		cameraView.PhotoEffect = new TestPhotoEffect(_ => null!);
		var failures = new List<string>();
		var captured = false;
		EventHandler<MediaCaptureFailedEventArgs> failureHandler = (_, args) => failures.Add(args.FailureReason);
		EventHandler<MediaCapturedEventArgs> capturedHandler = (_, _) => captured = true;
		cameraView.MediaCaptureFailed += failureHandler;
		cameraView.MediaCaptured += capturedHandler;

		var exception = await Assert.ThrowsAsync<CameraException>(() => cameraView.CaptureImage(DeliverPhoto(original), TestContext.Current.CancellationToken));

		Assert.Equal("The photo effect returned no stream.", exception.Message);
		Assert.Equal(["The photo effect returned no stream."], failures);
		Assert.False(captured);
		Assert.False(original.CanRead);
		GC.KeepAlive(failureHandler);
		GC.KeepAlive(capturedHandler);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CaptureImage_RewindsTheEffectResult()
	{
		using var original = new MemoryStream([1]);
		cameraView.PhotoEffect = new TestPhotoEffect(_ =>
		{
			var result = new MemoryStream();
			result.Write([1, 2, 3]);
			return result;
		});

		using var photo = await cameraView.CaptureImage(DeliverPhoto(original), TestContext.Current.CancellationToken);

		Assert.Equal(0, photo.Position);
		Assert.Equal([1, 2, 3], ReadAll(photo));
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CaptureImage_WithPhotoEffect_RaisesMediaCapturedOnTheCapturingContext(bool hasPhotoEffect)
	{
		using var context = new SingleThreadSynchronizationContext();
		using var original = new MemoryStream([1]);
		if (hasPhotoEffect)
		{
			cameraView.PhotoEffect = new TestPhotoEffect(static photo => photo);
		}

		var mediaCapturedThreadId = -1;
		EventHandler<MediaCapturedEventArgs> handler = (_, _) => mediaCapturedThreadId = Environment.CurrentManagedThreadId;
		cameraView.MediaCaptured += handler;

		using var photo = await context.RunAsync(() => cameraView.CaptureImage(DeliverPhoto(original), TestContext.Current.CancellationToken));

		Assert.Equal(context.ThreadId, mediaCapturedThreadId);
		GC.KeepAlive(handler);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CanceledCaptureDropsALatePhotoFromAPlatformThatStopsWaitingOnCancel()
	{
		using var cancellation = new CancellationTokenSource();
		using var latePhoto = new MemoryStream([1]);
		var answerSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var mediaCapturedCount = 0;
		EventHandler<MediaCapturedEventArgs> handler = (_, _) => mediaCapturedCount++;
		cameraView.MediaCaptured += handler;

		async ValueTask TakePlatformPicture(CancellationToken token)
		{
			await answerSource.Task.WaitAsync(token);
			((ICameraView)cameraView).OnMediaCaptured(latePhoto);
		}

		var captureTask = cameraView.CaptureImage(TakePlatformPicture, cancellation.Token);
		cancellation.Cancel();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => captureTask.WaitAsync(TestContext.Current.CancellationToken));
		answerSource.TrySetResult();

		Assert.Equal(0, mediaCapturedCount);
		GC.KeepAlive(handler);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CanceledCaptureDropsALatePhotoFromAPlatformThatAnswersAfterTheCancel()
	{
		using var cancellation = new CancellationTokenSource();
		var latePhoto = new MemoryStream([1]);
		var answerSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var mediaCapturedCount = 0;
		EventHandler<MediaCapturedEventArgs> handler = (_, _) => mediaCapturedCount++;
		cameraView.MediaCaptured += handler;

		async ValueTask TakePlatformPicture(CancellationToken token)
		{
			await answerSource.Task;
			((ICameraView)cameraView).OnMediaCaptured(latePhoto);
		}

		var captureTask = cameraView.CaptureImage(TakePlatformPicture, cancellation.Token);
		cancellation.Cancel();
		answerSource.TrySetResult();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => captureTask.WaitAsync(TestContext.Current.CancellationToken));

		Assert.Equal(0, mediaCapturedCount);
		Assert.False(latePhoto.CanRead);
		GC.KeepAlive(handler);
	}

	[Fact]
	public void ScenarioFailureRaisesErrorOccurredWithTheSameException()
	{
		var scenario = new NoOpScenario();
		var failure = new CameraScenarioException("The scenario failed.", scenario, new InvalidOperationException("inner"));
		var raised = new List<Exception>();
		EventHandler<ErrorOccurredEventArgs> recordingHandler = (_, args) => raised.Add(args.Exception);
		cameraView.ErrorOccurred += recordingHandler;

		((ICameraView)cameraView).ReportScenarioFailure(failure);

		Assert.Same(failure, Assert.Single(raised));

		EventHandler<ErrorOccurredEventArgs> throwingHandler = (_, _) => throw new InvalidOperationException("The ErrorOccurred handler failed.");
		cameraView.ErrorOccurred += throwingHandler;
		var exception = Record.Exception(() => ((ICameraView)cameraView).ReportScenarioFailure(failure));

		Assert.Null(exception);
		GC.KeepAlive(recordingHandler);
		GC.KeepAlive(throwingHandler);
	}

	[Fact]
	public void ScenarioFailureReportedFromAnotherThreadIsDroppedWithoutExceptionWhenTheViewHasNoHandler()
	{
		var dispatchedActions = new Queue<Action>();
		DispatcherProvider.SetCurrent(new QueueingDispatcherProvider(dispatchedActions));
		var viewWithoutHandler = new CameraView();
		var failure = new CameraScenarioException("The scenario failed.", new NoOpScenario(), new InvalidOperationException("inner"));
		var errorCount = 0;
		EventHandler<ErrorOccurredEventArgs> countingHandler = (_, _) => errorCount++;
		viewWithoutHandler.ErrorOccurred += countingHandler;

		((ICameraView)viewWithoutHandler).ReportScenarioFailure(failure);
		var dispatchedAction = Assert.Single(dispatchedActions);
		var exception = Record.Exception(dispatchedAction);

		Assert.Null(exception);
		Assert.Equal(0, errorCount);
		GC.KeepAlive(countingHandler);
	}

	[Fact]
	public void ScenarioFailureReportedFromAnotherThreadIsDeliveredWhenTheViewHasAHandler()
	{
		var dispatchedActions = new Queue<Action>();
		DispatcherProvider.SetCurrent(new QueueingDispatcherProvider(dispatchedActions));
		var viewWithHandler = new CameraView();
		((Element)viewWithHandler).Handler = new MockCameraViewHandler();
		var failure = new CameraScenarioException("The scenario failed.", new NoOpScenario(), new InvalidOperationException("inner"));
		var raised = new List<Exception>();
		EventHandler<ErrorOccurredEventArgs> recordingHandler = (_, args) => raised.Add(args.Exception);
		viewWithHandler.ErrorOccurred += recordingHandler;

		((ICameraView)viewWithHandler).ReportScenarioFailure(failure);
		Assert.Empty(raised);
		Assert.Single(dispatchedActions).Invoke();

		Assert.Same(failure, Assert.Single(raised));

		((ICameraView)viewWithHandler).ReportScenarioFailure(failure);
		((Element)viewWithHandler).Handler = null;
		dispatchedActions.Dequeue().Invoke();

		Assert.Single(raised);
		GC.KeepAlive(recordingHandler);
	}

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

	// The effect ends inside the token's cancel, like a callback-based encoder wrapped in a source. Its callback is registered after the capture's own,
	// so it runs first. It then waits until the capture has ended, which proves that the view handled the canceled effect before the capture's own cancel ran.
	static CameraPhotoEffect CreateEffectThatEndsInsideTheTokenCancel(TaskCompletionSource effectStartedSource, Func<bool> hasCaptureEnded) =>
		new AsyncTestPhotoEffect(async (_, token) =>
		{
			var encodedPhotoSource = new TaskCompletionSource<Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
			token.Register(() =>
			{
				encodedPhotoSource.TrySetCanceled(token);
				SpinWait.SpinUntil(hasCaptureEnded, TimeSpan.FromSeconds(5));
			});
			effectStartedSource.TrySetResult();
			return await encodedPhotoSource.Task;
		});

	static void ThrowingSubscriber(object? sender, MediaCapturedEventArgs e) => throw new InvalidOperationException("The subscriber failed.");

	static List<bool> RecordIsBusyValues(CameraView view)
	{
		var isBusyValues = new List<bool>();
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == nameof(CameraView.IsBusy))
			{
				isBusyValues.Add(view.IsBusy);
			}
		};

		return isBusyValues;
	}

	static byte[] ReadAll(Stream stream)
	{
		using var buffer = new MemoryStream();
		stream.CopyTo(buffer);
		return buffer.ToArray();
	}

	Func<CancellationToken, ValueTask> DeliverPhoto(Stream photo) => _ =>
	{
		((ICameraView)cameraView).OnMediaCaptured(photo);
		return ValueTask.CompletedTask;
	};

	internal sealed class MockCameraViewHandler() : ViewHandler<IView, object>(new PropertyMapper<IView>())
	{
		protected override object CreatePlatformView() => new();
	}

	internal sealed record PreviewAspectSource(Aspect PreviewAspect);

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

	sealed class DisposalSignalingPhoto : MemoryStream
	{
		readonly TaskCompletionSource disposedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task DisposedTask => disposedSource.Task;

		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);
			disposedSource.TrySetResult();
		}
	}

	sealed class DeliveringCameraView : CameraView
	{
		public Func<CancellationToken, ValueTask>? PictureDelivery { get; set; }

		internal override ValueTask TakePlatformPicture(CancellationToken token) => PictureDelivery?.Invoke(token) ?? ValueTask.CompletedTask;
	}

	sealed class NoOpScenario : FrameAnalysisCameraScenario
	{
		public override void AnalyzeFrame(CameraFrame frame)
		{
		}
	}

	sealed class TestPhotoEffect(Func<Stream, Stream> apply) : CameraPhotoEffect
	{
		public override ValueTask<Stream> ApplyPhotoEffect(CameraPhoto photo, CancellationToken token = default) =>
			ValueTask.FromResult(apply(photo.Stream));
	}

	sealed class AsyncTestPhotoEffect(Func<CameraPhoto, CancellationToken, Task<Stream>> apply) : CameraPhotoEffect
	{
		public override async ValueTask<Stream> ApplyPhotoEffect(CameraPhoto photo, CancellationToken token = default) =>
			await apply(photo, token);
	}

	sealed class SingleThreadSynchronizationContext : SynchronizationContext, IDisposable
	{
		readonly System.Collections.Concurrent.BlockingCollection<(SendOrPostCallback Callback, object? State)> work = [];
		readonly Thread thread;

		public SingleThreadSynchronizationContext()
		{
			thread = new Thread(Run) { IsBackground = true };
			thread.Start();
			ThreadId = thread.ManagedThreadId;
		}

		public int ThreadId { get; }

		public Task<T> RunAsync<T>(Func<Task<T>> start)
		{
			var resultSource = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
			Post(_ =>
			{
				try
				{
					start().ContinueWith(
						static (task, state) => CompleteFrom(task, (TaskCompletionSource<T>)state!),
						resultSource,
						TaskScheduler.Default);
				}
				catch (Exception exception)
				{
					resultSource.TrySetException(exception);
				}
			}, null);
			return resultSource.Task;
		}

		public override void Post(SendOrPostCallback d, object? state) => work.Add((d, state));

		public void Dispose()
		{
			work.CompleteAdding();
			thread.Join();
			work.Dispose();
		}

		static void CompleteFrom<T>(Task<T> task, TaskCompletionSource<T> source)
		{
			if (task.IsCanceled)
			{
				source.TrySetCanceled();
			}
			else if (task.IsFaulted)
			{
				source.TrySetException(task.Exception!.InnerExceptions);
			}
			else
			{
				source.TrySetResult(task.Result);
			}
		}

		void Run()
		{
			SetSynchronizationContext(this);
			foreach (var (callback, state) in work.GetConsumingEnumerable())
			{
				callback(state);
			}
		}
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