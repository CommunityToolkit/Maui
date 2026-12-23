using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Maui.Animations;

namespace CommunityToolkit.Maui.DeviceTests;

// Every keyframe animation runs under one animation handle, so starting one aborts the running one, which returns the view first
[Category(TestCategory.KeyframeAnimationExtensions)]
[Collection(TestCollections.DisableParallelization)]
public class KeyframeAnimationExtensionsTests : AnimationTestBase
{
	const double valueTolerance = 0.001;
	const double originalRotation = 10;
	const double originalAnchorY = 0.25;
	const double originalTranslationX = 5;
	const double originalTranslationY = 5;
	const double swingAngle = 15;
	const double wobbleDistance = 25;
	const double wobbleRotationAngle = 5;
	const double rotateAngle = 180;
	const double translateTargetX = 60;
	const double translateTargetY = 45;
	const double bounceDistance = 30;
	const double originalScale = 0.8;
	const double originalScaleX = 0.9;
	const double originalScaleY = 1.2;
	const double scaleOfTheReplacingScaleAnimation = 1.2;
	const string throwingHandlerMessage = "Thrown by a PropertyChanged handler.";

	// So long that only the test ends the keyframe animation within the wait, never the keyframe animation's own end, also when the UI thread stalls for seconds
	const uint keyframeAnimationLengthFarBeyondTheWait = 60_000;

	// Far longer than any run it times
	const uint tickerTimeSamplerLength = 60_000;

	// A run that has had its whole length may have ended on its own; a frame can arrive this late on a slow emulator
	static readonly TimeSpan slowestFrameInterval = TimeSpan.FromMilliseconds(100);

	// Swing animates Rotation and AnchorY, Wobble TranslationX and Rotation: each run has a property of its own and one they share
	static readonly IReadOnlyList<(BindableProperty Property, double Value)> originalValues =
		[(VisualElement.RotationProperty, originalRotation), (VisualElement.AnchorYProperty, originalAnchorY), (VisualElement.TranslationXProperty, originalTranslationX)];

	static readonly IReadOnlyList<(BindableProperty Property, double Value)> rotationAndAnchor =
		[(VisualElement.RotationProperty, originalRotation), (VisualElement.AnchorYProperty, originalAnchorY)];

	static readonly IReadOnlyList<(BindableProperty Property, double Value)> rotationAnchorAndScale =
		[(VisualElement.RotationProperty, originalRotation), (VisualElement.AnchorYProperty, originalAnchorY), (VisualElement.ScaleProperty, originalScale)];

	static readonly IReadOnlyList<(BindableProperty Property, double Value)> scaleAndRotation =
		[(VisualElement.ScaleProperty, originalScale), (VisualElement.RotationProperty, originalRotation)];

	static readonly IReadOnlyList<(BindableProperty Property, double Value)> scaleOnly =
		[(VisualElement.ScaleProperty, originalScale)];

	static readonly IReadOnlyList<(BindableProperty Property, double Value)> scaleXAndScaleY =
		[(VisualElement.ScaleXProperty, originalScaleX), (VisualElement.ScaleYProperty, originalScaleY)];

	static readonly IReadOnlyList<(BindableProperty Property, double Value)> translationXAndRotation =
		[(VisualElement.TranslationXProperty, originalTranslationX), (VisualElement.RotationProperty, originalRotation)];

	static readonly IReadOnlyList<(BindableProperty Property, double Value)> scaleRotationAndTranslationY =
		[(VisualElement.ScaleProperty, originalScale), (VisualElement.RotationProperty, originalRotation), (VisualElement.TranslationYProperty, originalTranslationY)];

	[Fact]
	public async Task KeyframeAnimationStartedWhileAnotherRunsReturnsBothPropertySetsToTheirOriginalValues()
	{
		SetupBuilder();

		var view = CreateAnimatedView(originalValues);
		var swing = new SwingAnimation { RotationAngle = swingAngle, Length = runLength };
		var wobble = new WobbleAnimation { Distance = wobbleDistance, RotationAngle = wobbleRotationAngle, Length = runLength };

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			Task? wobblePeakTask = null;
			Task? wobbleTiltPeakTask = null;
			Task? wobbleRunTask = null;
			var rotationsWrittenByStartingWobble = new List<double>();
			try
			{
				var swingRunTask = await StartAndActMidRunAsync(view, VisualElement.RotationProperty, rotation => rotation >= originalRotation + (swingAngle / 3), () => swing.Animate(view), () =>
				{
					wobblePeakTask = WaitForValueAsync(view, VisualElement.TranslationXProperty, translationX => Math.Abs(translationX - (originalTranslationX - wobbleDistance)) <= valueTolerance);
					wobbleTiltPeakTask = WaitForValueAsync(view, VisualElement.RotationProperty, rotation => Math.Abs(rotation - (originalRotation - wobbleRotationAngle)) <= valueTolerance);
					view.PropertyChanged += RecordRotation;
					wobbleRunTask = wobble.Animate(view);
					view.PropertyChanged -= RecordRotation;

					// Android's ValueAnimator.start() ticks the new run inside Animate, so Rotation may already be a few milliseconds into Wobble.
					// The first write is exact: Swing's abort returned the view before Wobble read its original values.
					Assert.True(rotationsWrittenByStartingWobble.Count > 0 && rotationsWrittenByStartingWobble[0] == originalRotation, $"Swing's abort wrote the rotations {string.Join(", ", rotationsWrittenByStartingWobble)}; the first must be the original {originalRotation}.");
					Assert.True(view.AnchorY == originalAnchorY, $"AnchorY is {view.AnchorY} right after Wobble started, expected the original {originalAnchorY}, which only Swing's abort restores.");
				});

				await swingRunTask.WaitAsync(waitTimeout);
				Assert.True(swingRunTask.IsCompletedSuccessfully, $"Swing ended {swingRunTask.Status}; a replaced keyframe animation completes normally.");

				Assert.NotNull(wobbleRunTask);
				Assert.NotNull(wobblePeakTask);
				Assert.NotNull(wobbleTiltPeakTask);
				await wobbleRunTask.WaitAsync(waitTimeout);
				await Task.WhenAll(wobblePeakTask, wobbleTiltPeakTask);
				AssertAtOriginalValues(handler, view, originalValues, nativeStateAtRest, "after Wobble completed");
			}
			finally
			{
				view.PropertyChanged -= RecordRotation;
			}

			void RecordRotation(object? sender, PropertyChangedEventArgs e)
			{
				if (e.PropertyName == VisualElement.RotationProperty.PropertyName)
				{
					rotationsWrittenByStartingWobble.Add(view.Rotation);
				}
			}
		});
	}

	[Fact]
	public async Task KeyframeAnimationStartedWhileALongerRotateAnimationRunsStopsItAndReturnsTheViewToItsOriginalValues()
	{
		SetupBuilder();

		var view = CreateAnimatedView(rotationAndAnchor);
		var rotateAnimation = new RotateAnimation { Rotation = rotateAngle, Length = 2 * runLength };
		var swing = new SwingAnimation { RotationAngle = swingAngle, Length = runLength };

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			Task? swingPeakTask = null;
			Task? swingRunTask = null;
			var restoreWrites = 0;
			var wasSwingPeakReached = false;
			var hasSwingAnimateReturned = false;
			try
			{
				var rotateRunTask = await StartAndActMidRunAsync(view, VisualElement.RotationProperty, rotation => rotation >= originalRotation + 20 && rotation < originalRotation + rotateAngle, () => rotateAnimation.Animate(view), () =>
				{
					swingPeakTask = WaitForValueAsync(view, VisualElement.RotationProperty, rotation => Math.Abs(rotation - (originalRotation + swingAngle)) <= valueTolerance);
					view.PropertyChanged += CountRestoreWritesUntilSwingPeaks;
					swingRunTask = swing.Animate(view);
					hasSwingAnimateReturned = true;
				});

				Assert.NotNull(swingRunTask);
				Assert.NotNull(swingPeakTask);
				await Task.WhenAll(rotateRunTask, swingRunTask).WaitAsync(waitTimeout);
				await swingPeakTask;
			}
			finally
			{
				view.PropertyChanged -= CountRestoreWritesUntilSwingPeaks;
			}

			Assert.True(restoreWrites is 0, $"The Rotate animation wrote its original rotation {restoreWrites} time(s) after Swing replaced it; Swing must replace it without a restore write.");

			await AssertStaysAtOriginalValuesAsync(handler, view, rotationAndAnchor, nativeStateAtRest, "after Swing replaced the Rotate animation");

			// A restore the Rotate animation made after Swing replaced it would be posted, landing after Animate returned; Swing's own frames reach the original rotation only at its end.
			void CountRestoreWritesUntilSwingPeaks(object? sender, PropertyChangedEventArgs e)
			{
				if (!hasSwingAnimateReturned || wasSwingPeakReached || e.PropertyName != VisualElement.RotationProperty.PropertyName)
				{
					return;
				}

				var rotation = view.Rotation;
				if (rotation == originalRotation)
				{
					restoreWrites++;
				}

				wasSwingPeakReached = Math.Abs(rotation - (originalRotation + swingAngle)) <= valueTolerance;
			}
		});
	}

	[Fact]
	public async Task BounceStartedWhileTranslateToRunsLeavesTheTranslateRunningToItsTarget()
	{
		SetupBuilder();

		var view = CreateAnimatedView([(VisualElement.TranslationXProperty, originalTranslationX), (VisualElement.TranslationYProperty, originalTranslationY)]);
		var bounce = new BounceAnimation { Distance = bounceDistance, Length = runLength };

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			Task? bounceHopsAboveTheTranslationTask = null;
			Task? bounceRunTask = null;
			var translateRunTask = (Task<bool>)await StartAndActMidRunAsync(view, VisualElement.TranslationXProperty, IsTranslatingX,
				() => StartTranslateToFromTheOriginalTranslation(view, translateTargetX, translateTargetY, 3 * runLength), () =>
				{
					// The hops are added on top of the translation, wherever a stalled UI thread has let it get to when the first hop peaks
					bounceHopsAboveTheTranslationTask = WaitForValueAsync(view, VisualElement.TranslationYProperty, translationY => CalculateTranslationYOfTheTranslationAt(view.TranslationX) - translationY >= bounceDistance / 2);
					bounceRunTask = bounce.Animate(view);
				});

			Assert.NotNull(bounceRunTask);
			Assert.NotNull(bounceHopsAboveTheTranslationTask);
			await bounceRunTask.WaitAsync(waitTimeout);
			await bounceHopsAboveTheTranslationTask;

			// TranslateToAsync reports true when something interrupted it
			var wasTranslationInterrupted = await translateRunTask.WaitAsync(waitTimeout);
			Assert.False(wasTranslationInterrupted, "Bounce interrupted the TranslateToAsync that was running.");

			AssertTranslationAtTheAppsTarget(view, "after Bounce ended and the TranslateToAsync reached its target");

			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, mismatch);
		});
	}

	[Fact]
	public async Task BounceOutlastingTranslateToHopsOnTopOfTheTranslationsTargetAndLeavesBothAxesThere()
	{
		SetupBuilder();

		var view = CreateAnimatedView([(VisualElement.TranslationXProperty, originalTranslationX), (VisualElement.TranslationYProperty, originalTranslationY)]);
		var bounce = new BounceAnimation { Distance = bounceDistance, Length = 2 * runLength };

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			Task? firstHopPeakTask = null;
			Task? bounceRunTask = null;
			var translateRunTask = (Task<bool>)await StartAndActMidRunAsync(view, VisualElement.TranslationXProperty, IsTranslatingX,
				() => StartTranslateToFromTheOriginalTranslation(view, translateTargetX, translateTargetY, runLength / 3), () =>
				{
					firstHopPeakTask = WaitForValueAsync(view, VisualElement.TranslationYProperty, translationY => Math.Abs(translationY - (translateTargetY - bounceDistance)) <= valueTolerance);
					bounceRunTask = bounce.Animate(view);
				});

			var wasTranslationInterrupted = await translateRunTask.WaitAsync(waitTimeout);
			Assert.NotNull(bounceRunTask);
			Assert.NotNull(firstHopPeakTask);
			await bounceRunTask.WaitAsync(waitTimeout);
			await firstHopPeakTask;

			Assert.False(wasTranslationInterrupted, "Bounce interrupted the TranslateToAsync that was running.");
			AssertTranslationAtTheAppsTarget(view, "after Bounce, which outlasted the TranslateToAsync, ended");

			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, mismatch);
		});
	}

	[Fact]
	public async Task BounceDuringAHorizontalTranslateToHoldsTheFirstHopsPeakUntilItFalls()
	{
		const string frameSamplerHandle = "CommunityToolkit.Maui.DeviceTests.BounceHeightSampler";

		SetupBuilder();

		var view = CreateAnimatedView([(VisualElement.TranslationXProperty, originalTranslationX), (VisualElement.TranslationYProperty, originalTranslationY)]);
		// The bounce is long enough for its pause at the peak to catch a frame on a slow device
		var bounce = new BounceAnimation { Distance = bounceDistance, Length = 2 * runLength };
		var timesNearTheFirstHopsPeak = FindTimesAHopIsAtLeast(0.9, bounce.Length, riseStart: 0, peakStart: 0.25, fallStart: 0.2875, fallEnd: 0.4125);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var frames = new List<BounceFrame>();

			await RepeatAttemptsThatMissedTheRunAsync(async () =>
			{
				frames.Clear();
				Task? bounceRunTask = null;

				// With half the translation ahead, the TranslateToAsync still writes TranslationY every frame while the bounce pauses at its first peak
				var translateRunTask = (Task<bool>)await StartAndActMidRunAsync(view, VisualElement.TranslationXProperty, translationX => translationX >= originalTranslationX + 10 && translationX <= (originalTranslationX + translateTargetX) / 2,
					() => StartTranslateToFromTheOriginalTranslation(view, translateTargetX, originalTranslationY, 4 * runLength), () =>
					{
						bounceRunTask = bounce.Animate(view);

						// Committed right after the bounce, in its turn, the sampler reads the bounce's time; ticking last in every frame, it sees the height that frame shows
						CommitTickerTimeSampler(view, frameSamplerHandle, timeSinceTheBounceStarted =>
							frames.Add(new(timeSinceTheBounceStarted, originalTranslationY - view.TranslationY, view.TranslationX < translateTargetX)));
					});

				try
				{
					Assert.NotNull(bounceRunTask);
					await bounceRunTask.WaitAsync(waitTimeout);
				}
				finally
				{
					view.AbortAnimation(frameSamplerHandle);
				}

				// A stalled UI thread can carry the bounce past its peak in one frame; only a frame in that span shows whether the peak holds under the TranslateToAsync
				if (!frames.Any(frame => frame.IsTranslating && timesNearTheFirstHopsPeak.Contains(frame.Time)))
				{
					await AssertTheTranslateToEndedAtTheAppsTargetAsync();
					return false;
				}

				var heightPerFrame = frames.Select(frame => frame.Height).ToList();
				var framesAtTheFirstHopsPeak = heightPerFrame.Select((height, frame) => (height, frame)).Where(sample => sample.height >= 0.9 * bounceDistance).Select(sample => sample.frame).ToList();

				Assert.NotEmpty(framesAtTheFirstHopsPeak);
				Assert.True(framesAtTheFirstHopsPeak[^1] - framesAtTheFirstHopsPeak[0] == framesAtTheFirstHopsPeak.Count - 1,
					$"The view left the first hop's peak and came back to it. Height per frame: {string.Join(", ", heightPerFrame.Select(FormatNativeValue))}");

				await AssertTheTranslateToEndedAtTheAppsTargetAsync();
				return true;

				async Task AssertTheTranslateToEndedAtTheAppsTargetAsync()
				{
					var wasTranslationInterrupted = await translateRunTask.WaitAsync(waitTimeout);
					Assert.False(wasTranslationInterrupted, "Bounce interrupted the TranslateToAsync that was running.");
					Assert.True(Math.Abs(view.TranslationX - translateTargetX) <= valueTolerance, $"TranslationX is {view.TranslationX}, expected the app's target {translateTargetX}.");
					Assert.True(Math.Abs(view.TranslationY - originalTranslationY) <= valueTolerance, $"TranslationY is {view.TranslationY}, expected the app's target {originalTranslationY}.");

					var mismatch = FindNativeMismatch(handler, view);
					Assert.True(mismatch is null, mismatch);
				}
			}, () => $"no frame fell within {timesNearTheFirstHopsPeak} of the bounce while the TranslateToAsync ran. Frames: {DescribeFrames(frames)}");
		});
	}

	[Fact]
	public async Task TranslateToStartedDuringABounceKeepsTheHopsVisibleOnTopOfTheTranslation()
	{
		const string bounceClockHandle = "CommunityToolkit.Maui.DeviceTests.BounceClock";
		const string frameSamplerHandle = "CommunityToolkit.Maui.DeviceTests.HeightAboveTheTranslationSampler";

		SetupBuilder();

		var view = CreateAnimatedView([(VisualElement.TranslationXProperty, originalTranslationX), (VisualElement.TranslationYProperty, originalTranslationY)]);
		var bounce = new BounceAnimation { Distance = bounceDistance, Length = 2 * runLength };

		// The third hop never reaches a quarter of the first hop's height
		TimeSpanOfTheBounce[] timesTheHopsShowAQuarterOfTheFirstHop =
		[
			FindTimesAHopIsAtLeast(0.25, bounce.Length, riseStart: 0, peakStart: 0.25, fallStart: 0.2875, fallEnd: 0.4125),
			FindTimesAHopIsAtLeast(0.5, bounce.Length, riseStart: 0.4125, peakStart: 0.625, fallStart: 0.625, fallEnd: 0.75)
		];

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var frames = new List<BounceFrame>();

			await RepeatAttemptsThatMissedTheRunAsync(async () =>
			{
				frames.Clear();
				var timeSinceTheBounceStarted = 0.0;
				var translateTargetYNow = double.NaN;
				Task<bool>? translateRunTask = null;
				Task? bounceRunOfThisAttemptTask = null;
				Task bounceRunTask;

				try
				{
					// Still rising to the first hop's peak, so the first two hops, the high ones, are still ahead
					bounceRunTask = await StartAndActMidRunAsync(view, VisualElement.TranslationYProperty,
						translationYs => translationYs[^1] <= originalTranslationY - 1 && translationYs.All(translationY => translationY > originalTranslationY - bounceDistance + valueTolerance),
						() =>
						{
							bounceRunOfThisAttemptTask = StartBounceFromTheOriginalTranslation(view, bounce);
							CommitTickerTimeSampler(view, bounceClockHandle, time => timeSinceTheBounceStarted = time);
							return bounceRunOfThisAttemptTask;
						}, () =>
						{
							// Translating to the height the view has now keeps the translation's own TranslationY still, so any height a frame shows comes from the hops
							translateTargetYNow = view.TranslationY;
							translateRunTask = view.TranslateToAsync(translateTargetX, translateTargetYNow, 2 * runLength, Easing.Linear);

							// Committed after both runs, the sampler ticks last in every frame and so sees the height that frame shows; the clock ticked earlier in the same frame
							new Microsoft.Maui.Controls.Animation(_ =>
							{
								if (bounceRunOfThisAttemptTask?.IsCompleted is false)
								{
									frames.Add(new(timeSinceTheBounceStarted, translateTargetYNow - view.TranslationY, view.TranslationX < translateTargetX));
								}
							}).Commit(view, frameSamplerHandle, length: tickerTimeSamplerLength);
						});

					await bounceRunTask.WaitAsync(waitTimeout);
				}
				finally
				{
					view.AbortAnimation(frameSamplerHandle);
					view.AbortAnimation(bounceClockHandle);
				}

				// A stalled UI thread can carry the bounce past the hops in one frame; only a frame in their span shows whether they stay on top of the translation
				if (!frames.Any(frame => frame.IsTranslating && timesTheHopsShowAQuarterOfTheFirstHop.Any(times => times.Contains(frame.Time))))
				{
					await AssertTheTranslateToEndedAtTheAppsTargetAsync();
					return false;
				}

				var didTheHopsShow = frames.Any(frame => frame.Height >= bounceDistance / 4);
				Assert.True(didTheHopsShow,
					$"The hops never showed while TranslateToAsync ran. Height above the translation per frame: {string.Join(", ", frames.Select(frame => FormatNativeValue(frame.Height)))}");

				await AssertTheTranslateToEndedAtTheAppsTargetAsync();
				return true;

				async Task AssertTheTranslateToEndedAtTheAppsTargetAsync()
				{
					Assert.NotNull(translateRunTask);
					var wasTranslationInterrupted = await translateRunTask.WaitAsync(waitTimeout);
					Assert.False(wasTranslationInterrupted, "Bounce interrupted the TranslateToAsync that started during it.");
					Assert.True(Math.Abs(view.TranslationX - translateTargetX) <= valueTolerance, $"TranslationX is {view.TranslationX}, expected the app's target {translateTargetX}.");
					Assert.True(Math.Abs(view.TranslationY - translateTargetYNow) <= valueTolerance, $"TranslationY is {view.TranslationY}, expected the app's target {translateTargetYNow}.");

					var mismatch = FindNativeMismatch(handler, view);
					Assert.True(mismatch is null, mismatch);
				}
			}, () => $"no frame fell within {string.Join(" or ", timesTheHopsShowAQuarterOfTheFirstHop)} of the bounce while the TranslateToAsync ran. Frames: {DescribeFrames(frames)}");
		});
	}

	[Fact]
	public async Task KeyframeAnimationCancelledWhileItsStartWaitsOnTheBusyUIThreadDoesNotStopTheRunningOneOrAnimateTheView()
	{
		SetupBuilder();

		var view = CreateAnimatedView(scaleRotationAndTranslationY);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			using var runningTokenSource = new CancellationTokenSource();
			using var cancelledTokenSource = new CancellationTokenSource();
			var midRunTask = WaitForValueAsync(view, VisualElement.ScaleProperty, scale => Math.Abs(scale - originalScale) > 0.02);
			var runningRunTask = new TadaAnimation { Length = keyframeAnimationLengthFarBeyondTheWait }.Animate(view, runningTokenSource.Token);
			await midRunTask;

			var translationYChanges = 0;
			view.PropertyChanged += CountTranslationYChanges;
			try
			{
				// The pool thread's dispatch only queues the start, and this turn keeps the UI thread from running it until the token is cancelled
				Task? cancelledRunTask = null;
				var didQueueTheStart = Task.Run(() =>
				{
					cancelledRunTask = new BounceAnimation { Distance = bounceDistance, Length = runLength }.Animate(view, cancelledTokenSource.Token);
				}).Wait(waitTimeout);
				Assert.True(didQueueTheStart, "The pool thread did not queue the start.");
				cancelledTokenSource.Cancel();

				Assert.NotNull(cancelledRunTask);
				var exception = await Record.ExceptionAsync(() => cancelledRunTask.WaitAsync(waitTimeout));
				Assert.True(exception is OperationCanceledException && cancelledRunTask.IsCanceled, $"The cancelled run ended {cancelledRunTask.Status} ({exception?.GetType().Name}), expected Canceled.");
				Assert.False(runningRunTask.IsCompleted, "The cancelled run's start stopped the animation that was running.");

				await WaitForTickerFramesAsync(view);
				Assert.True(view.AnimationIsRunning(KeyframeAnimationExtensions.AnimationHandle), "The animation that was running no longer runs.");
				Assert.True(translationYChanges is 0, $"The cancelled run changed TranslationY {translationYChanges} time(s).");
			}
			finally
			{
				view.PropertyChanged -= CountTranslationYChanges;
			}

			runningTokenSource.Cancel();
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runningRunTask.WaitAsync(waitTimeout));
			await AssertStaysAtOriginalValuesAsync(handler, view, scaleRotationAndTranslationY, nativeStateAtRest, "after the animation that was running was cancelled");

			void CountTranslationYChanges(object? sender, PropertyChangedEventArgs e)
			{
				if (e.PropertyName == VisualElement.TranslationYProperty.PropertyName)
				{
					translationYChanges++;
				}
			}
		});
	}

	[Fact]
	public async Task ScaleAnimationStartedWhileHeartbeatRunsStopsItAndReturnsTheViewToItsOriginalValues()
	{
		SetupBuilder();

		var view = CreateAnimatedView(scaleOnly);
		var heartbeat = new HeartbeatAnimation { MaximumScale = 1.25, Length = 3 * runLength };
		var scaleAnimation = new ScaleAnimation { Scale = 1.6, Length = runLength };

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			Task? scaleRunTask = null;
			var heartbeatRunTask = await StartAndActMidRunAsync(view, VisualElement.ScaleProperty, currentScale => currentScale >= originalScale + 0.05, () => heartbeat.Animate(view),
				() => scaleRunTask = scaleAnimation.Animate(view));

			await heartbeatRunTask.WaitAsync(waitTimeout);
			Assert.True(heartbeatRunTask.IsCompletedSuccessfully, $"Heartbeat ended {heartbeatRunTask.Status}; a stopped keyframe animation completes normally.");
			Assert.NotNull(scaleRunTask);
			Assert.False(scaleRunTask.IsCompleted, "Heartbeat did not end when Scale started, but at its own end.");

			await scaleRunTask.WaitAsync(waitTimeout);
			await AssertStaysAtOriginalValuesAsync(handler, view, scaleOnly, nativeStateAtRest, "after Scale stopped Heartbeat");
		});
	}

	[Fact]
	public async Task ScaleAnimationWhoseStartAbortsTheAppsScaleToAsyncStopsTheHeartbeatThatItsContinuationStarted()
	{
		SetupBuilder();

		var view = CreateAnimatedView(scaleOnly);
		var heartbeat = new HeartbeatAnimation { MaximumScale = 1.25, Length = 3 * runLength };
		var scaleAnimation = new ScaleAnimation { Scale = 1.6, Length = runLength };

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			Task? heartbeatRunTask = null;
			var appScaleTask = view.ScaleToAsync(originalScale, 3 * runLength, Easing.Linear);
			var appCodeTask = appScaleTask.ContinueWith(_ => heartbeatRunTask = heartbeat.Animate(view), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

			// Scale's start aborts the app's ScaleToAsync, whose continuation starts Heartbeat inside that abort
			var scaleRunTask = scaleAnimation.Animate(view);
			Assert.True(heartbeatRunTask is not null, "The app's continuation did not run inside the abort of its ScaleToAsync.");

			await heartbeatRunTask.WaitAsync(waitTimeout);
			Assert.True(heartbeatRunTask.IsCompletedSuccessfully, $"Heartbeat ended {heartbeatRunTask.Status}; a stopped keyframe animation completes normally.");
			Assert.False(scaleRunTask.IsCompleted, "Heartbeat did not end when Scale started, but at its own end.");

			await Task.WhenAll(scaleRunTask, appCodeTask).WaitAsync(waitTimeout);
			await AssertStaysAtOriginalValuesAsync(handler, view, scaleOnly, nativeStateAtRest, "after Scale stopped Heartbeat");
		});
	}

	// The keyframe animation runs far longer than the wait, so only the app's animation, which stops it, ends it in time
	[Theory]
	[InlineData(nameof(HeartbeatAnimation))]
	[InlineData(nameof(TadaAnimation))]
	[InlineData(nameof(RubberBandAnimation))]
	[InlineData(nameof(SwingAnimation))]
	[InlineData(nameof(WobbleAnimation))]
	public async Task AppsMauiAnimationStartedWhileAKeyframeAnimationAnimatesItsPropertyBringsTheViewToItsTarget(string keyframeAnimationName)
	{
		SetupBuilder();

		var (keyframeAnimation, keyframeAnimationValues, appsProperty, appsTarget, startAppsAnimation) = CreateKeyframeAnimationAndAppsMauiAnimation(keyframeAnimationName, keyframeAnimationLengthFarBeyondTheWait);
		var view = CreateAnimatedView(keyframeAnimationValues);
		var originalAppsValue = keyframeAnimationValues.Single(value => value.Property == appsProperty).Value;
		IReadOnlyList<(BindableProperty Property, double Value)> expectedValues = [.. keyframeAnimationValues.Select(value => value.Property == appsProperty ? (value.Property, appsTarget) : value)];

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var keyframeAnimationMovedTask = WaitForValueAsync(view, appsProperty, value => Math.Abs(value - originalAppsValue) > valueTolerance);
			var keyframeAnimationRunTask = keyframeAnimation.Animate(view);
			await keyframeAnimationMovedTask;

			var appsRunTask = startAppsAnimation(view, appsTarget);

			await keyframeAnimationRunTask.WaitAsync(waitTimeout);
			Assert.True(keyframeAnimationRunTask.IsCompletedSuccessfully, $"{keyframeAnimationName} ended {keyframeAnimationRunTask.Status}; a keyframe animation that the app's animation stops completes normally.");

			// .NET MAUI's own animations, such as ScaleToAsync, report true when something interrupted them
			var wasAppsRunInterrupted = await appsRunTask.WaitAsync(waitTimeout);
			Assert.False(wasAppsRunInterrupted, $"{keyframeAnimationName} interrupted the app's animation that started during it.");

			await AssertStaysAtValuesAsync(handler, view, expectedValues, $"after the app's animation stopped {keyframeAnimationName}");
		});
	}

	// Swing moves the anchor while it creates its keyframes, so a PropertyChanged handler can start a keyframe animation that Swing's own animation then aborts
	[Fact]
	public async Task RotateAnimationStopsASwingWhoseAnchorChangeStartedAnotherKeyframeAnimation()
	{
		SetupBuilder();

		var view = CreateAnimatedView(rotationAnchorAndScale);
		var swing = new SwingAnimation { RotationAngle = swingAngle, Length = keyframeAnimationLengthFarBeyondTheWait };
		var rotateAnimation = new RotateAnimation { Rotation = rotateAngle, Length = runLength };

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			Task? heartbeatStartedByTheAnchorChangeTask = null;
			view.PropertyChanged += StartHeartbeatWhenTheAnchorMovesToTheTopEdge;
			Task swingRunTask;

			try
			{
				swingRunTask = swing.Animate(view);
			}
			finally
			{
				view.PropertyChanged -= StartHeartbeatWhenTheAnchorMovesToTheTopEdge;
			}

			await (heartbeatStartedByTheAnchorChangeTask ?? throw new InvalidOperationException("The anchor change did not start Heartbeat.")).WaitAsync(waitTimeout);
			await WaitForTickerFramesAsync(view);
			Assert.True(view.AnchorY == 0, $"AnchorY is {view.AnchorY} while Swing runs, expected its top-edge anchor 0.");

			var rotateRunTask = rotateAnimation.Animate(view);

			Assert.True(view.AnchorY == originalAnchorY, $"AnchorY is {view.AnchorY} right after Rotate started, expected the original {originalAnchorY}: Rotate must stop the running Swing.");

			// Swing runs twice as long as the wait, so only Rotate can have ended it in time, however long the UI thread stalls (and lets Rotate end too)
			await swingRunTask.WaitAsync(waitTimeout);
			Assert.True(swingRunTask.IsCompletedSuccessfully, $"Swing ended {swingRunTask.Status}; a stopped keyframe animation completes normally.");

			await rotateRunTask.WaitAsync(waitTimeout);
			await AssertStaysAtOriginalValuesAsync(handler, view, rotationAnchorAndScale, nativeStateAtRest, "after Rotate stopped the Swing");

			void StartHeartbeatWhenTheAnchorMovesToTheTopEdge(object? sender, PropertyChangedEventArgs e)
			{
				if (heartbeatStartedByTheAnchorChangeTask is null && e.PropertyName == VisualElement.AnchorYProperty.PropertyName && view.AnchorY == 0)
				{
					heartbeatStartedByTheAnchorChangeTask = new HeartbeatAnimation { Length = runLength }.Animate(view);
				}
			}
		});
	}

	// Swing's start aborts the app's RotateToAsync, whose continuation starts a Swing that the first Swing's own animation then aborts
	[Fact]
	public async Task SwingWhoseStartAbortsARotateToWhoseContinuationStartsAnotherSwingKeepsTheTopEdgeAnchorUntilItEnds()
	{
		SetupBuilder();

		var view = CreateAnimatedView(rotationAndAnchor);
		var swing = new SwingAnimation { RotationAngle = swingAngle, Length = 3 * runLength };

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var timeTheLastSwingRan = TimeSpan.Zero;

			await RepeatAttemptsThatMissedTheRunAsync(async () =>
			{
				Task? swingStartedByTheContinuationTask = null;
				var appRotationTask = view.RotateToAsync(originalRotation, 2 * runLength);
				_ = appRotationTask.ContinueWith(_ => swingStartedByTheContinuationTask = new SwingAnimation { RotationAngle = swingAngle, Length = runLength }.Animate(view), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

				var swingStopwatch = Stopwatch.StartNew();
				var swingRunTask = swing.Animate(view);

				await (swingStartedByTheContinuationTask ?? throw new InvalidOperationException("The aborted RotateToAsync did not start a Swing.")).WaitAsync(waitTimeout);
				await WaitForTickerFramesAsync(view);

				// Only a Swing that had its whole length can have reached its own end by now, which a stalled UI thread allows
				timeTheLastSwingRan = swingStopwatch.Elapsed;
				if (!view.AnimationIsRunning(KeyframeAnimationExtensions.AnimationHandle) && timeTheLastSwingRan >= TimeSpan.FromMilliseconds(swing.Length) - slowestFrameInterval)
				{
					await swingRunTask.WaitAsync(waitTimeout);
					await AssertStaysAtOriginalValuesAsync(handler, view, rotationAndAnchor, nativeStateAtRest, "after the surviving Swing, which ended before the test looked, completed");
					return false;
				}

				Assert.False(swingRunTask.IsCompleted, "The surviving Swing ended before its length.");
				Assert.True(view.AnchorY == 0, $"AnchorY is {view.AnchorY} while the surviving Swing runs, expected its top-edge anchor 0.");
				AssertPlatformViewFollows(handler, view, nativeStateAtRest, "while the surviving Swing runs");

				await swingRunTask.WaitAsync(waitTimeout);
				await AssertStaysAtOriginalValuesAsync(handler, view, rotationAndAnchor, nativeStateAtRest, "after the surviving Swing completed");
				return true;
			}, () => $"the surviving Swing had ended after {timeTheLastSwingRan.TotalMilliseconds:F0} ms when the test looked.");
		});
	}

	// MAUI calls the finished callback from its ticker, so an exception escaping the run's end write there would crash the app
	[Fact]
	public async Task KeyframeAnimationWhoseEndWriteThrowsFaultsItsTaskAndEndsEveryPropertyAtTheValueTheAppWroteMidRun()
	{
		const double scaleTheAppWritesMidRun = 3;
		const double rotationTheAppWritesMidRun = 99;

		SetupBuilder();

		var view = CreateAnimatedView(scaleAndRotation);
		var tada = new TadaAnimation { Length = runLength };
		IReadOnlyList<(BindableProperty Property, double Value)> valuesTheAppWroteMidRun = [(VisualElement.ScaleProperty, scaleTheAppWritesMidRun), (VisualElement.RotationProperty, rotationTheAppWritesMidRun)];

		await RunLoadedAsync(view, async (handler, _) =>
		{
			var hasWrittenMidRun = false;
			var hasThrown = false;
			view.PropertyChanged += WriteBothPropertiesMidRunThenThrowWhenTheRunEndsTheScaleThere;

			try
			{
				await RepeatAttemptsThatMissedTheRunAsync(async () =>
				{
					var exception = await Record.ExceptionAsync(() => tada.Animate(view).WaitAsync(waitTimeout));

					// Only a UI thread that stalled for the whole run leaves no frame that tilted the view, and such a run ends at the original values
					if (!hasWrittenMidRun)
					{
						Assert.True(exception is null, $"The run ended with {exception}, expected it to complete.");
						return false;
					}

					Assert.True(exception is InvalidOperationException { Message: throwingHandlerMessage }, $"The run ended with {exception?.GetType().Name ?? "no exception"}, expected the exception of the PropertyChanged handler.");
					Assert.True(hasThrown, "The PropertyChanged handler did not throw while Tada ended the scale at the value the app wrote.");
					return true;
				}, () => "no frame tilted the view while Tada ran.");
			}
			finally
			{
				view.PropertyChanged -= WriteBothPropertiesMidRunThenThrowWhenTheRunEndsTheScaleThere;
			}

			Assert.False(view.AnimationIsRunning(KeyframeAnimationExtensions.AnimationHandle), "The keyframe animation still runs after the run's end write threw.");
			await AssertStaysAtValuesAsync(handler, view, valuesTheAppWroteMidRun, "after the run's end write threw");

			// Tada's later frames move the view off the app's values, so the end write changes the scale. The handle is gone only while the run ends the view,
			// and the handler throws once: .NET MAUI leaves a property whose PropertyChanged handler threw unable to change
			void WriteBothPropertiesMidRunThenThrowWhenTheRunEndsTheScaleThere(object? sender, PropertyChangedEventArgs e)
			{
				var isKeyframeAnimationRunning = view.AnimationIsRunning(KeyframeAnimationExtensions.AnimationHandle);

				if (isKeyframeAnimationRunning && !hasWrittenMidRun && e.PropertyName == VisualElement.RotationProperty.PropertyName && view.Rotation != originalRotation)
				{
					hasWrittenMidRun = true;
					view.Scale = scaleTheAppWritesMidRun;
					view.Rotation = rotationTheAppWritesMidRun;
				}
				else if (!isKeyframeAnimationRunning && hasWrittenMidRun && !hasThrown && e.PropertyName == VisualElement.ScaleProperty.PropertyName && view.Scale == scaleTheAppWritesMidRun)
				{
					hasThrown = true;
					throw new InvalidOperationException(throwingHandlerMessage);
				}
			}
		});
	}

	[Fact]
	public async Task KeyframeAnimationCancelledWhileItsRestoreThrowsFaultsItsTaskWithoutThrowingIntoCancel()
	{
		SetupBuilder();

		var view = CreateAnimatedView(scaleAndRotation);
		var tada = new TadaAnimation { Length = runLength };

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			using var cancellation = new CancellationTokenSource();
			var hasThrown = false;

			try
			{
				// On the UI thread, as from a button's Clicked handler: the cancelled run restores the view inside Cancel
				var runTask = await StartAndActMidRunAsync(view, VisualElement.ScaleProperty, scale => Math.Abs(scale - originalScale) > 0.02, () => tada.Animate(view, cancellation.Token), () =>
				{
					view.PropertyChanged += ThrowWhenTheScaleIsRestored;
					var cancelException = Record.Exception(cancellation.Cancel);
					Assert.True(cancelException is null, $"Cancel threw {cancelException}; the exception of the handler belongs to the run's Task.");
				});

				var exception = await Record.ExceptionAsync(() => runTask.WaitAsync(waitTimeout));
				Assert.True(exception is InvalidOperationException { Message: throwingHandlerMessage }, $"The run ended with {exception?.GetType().Name ?? "no exception"}, expected the exception of the PropertyChanged handler.");
				Assert.True(hasThrown, "The PropertyChanged handler did not throw while the cancelled run restored the view.");
			}
			finally
			{
				view.PropertyChanged -= ThrowWhenTheScaleIsRestored;
			}

			await AssertRestoredAfterTheThrowingPropertyAsync(handler, view, nativeStateAtRest, "after the cancelled run's restore threw");

			void ThrowWhenTheScaleIsRestored(object? sender, PropertyChangedEventArgs e)
			{
				if (!hasThrown && e.PropertyName == VisualElement.ScaleProperty.PropertyName && view.Scale == originalScale)
				{
					hasThrown = true;
					throw new InvalidOperationException(throwingHandlerMessage);
				}
			}
		});
	}

	// MAUI plays the rest of a frame's keyframes after a write aborts the run, and those must not move the view the cancelled run has restored
	[Theory]
	[InlineData(nameof(TadaAnimation))]
	[InlineData(nameof(RubberBandAnimation))]
	[InlineData(nameof(WobbleAnimation))]
	public async Task KeyframeAnimationCancelledFromAPropertyChangedHandlerInsideAFrameReturnsEveryPropertyToItsOriginalValue(string keyframeAnimationName)
	{
		SetupBuilder();

		var (keyframeAnimation, keyframeAnimationValues, cancellingProperty, isMidRun) = CreateKeyframeAnimationAndItsMidRunCondition(keyframeAnimationName, 3 * runLength);
		var view = CreateAnimatedView(keyframeAnimationValues);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			using var cancellation = new CancellationTokenSource();
			var isArmed = false;
			view.PropertyChanged += CancelOnTheNextWrite;

			try
			{
				var runTask = await StartAndActMidRunAsync(view, cancellingProperty, isMidRun, () => keyframeAnimation.Animate(view, cancellation.Token), () => isArmed = true);

				await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runTask.WaitAsync(waitTimeout));
				Assert.True(runTask.IsCanceled, $"The run ended {runTask.Status}, expected Canceled.");
			}
			finally
			{
				view.PropertyChanged -= CancelOnTheNextWrite;
			}

			await AssertStaysAtValuesAsync(handler, view, keyframeAnimationValues, "after the run was cancelled from a PropertyChanged handler inside a frame");

			void CancelOnTheNextWrite(object? sender, PropertyChangedEventArgs e)
			{
				if (isArmed && e.PropertyName == cancellingProperty.PropertyName)
				{
					isArmed = false;
					cancellation.Cancel();
				}
			}
		});
	}

	// BindableObject applies the ended run's restore only after the handler returns, so the replacing run starts while the view still shows the ended run's last frame
	[Theory]
	[InlineData(nameof(TadaAnimation), nameof(HeartbeatAnimation))]
	[InlineData(nameof(TadaAnimation), nameof(ScaleAnimation))]
	[InlineData(nameof(RubberBandAnimation), nameof(RubberBandAnimation))]
	[InlineData(nameof(WobbleAnimation), nameof(ShakeAnimation))]
	public async Task KeyframeAnimationReplacedFromAPropertyChangedHandlerInsideAFrameReturnsEveryPropertyToItsOriginalValue(string keyframeAnimationName, string replacingAnimationName)
	{
		SetupBuilder();

		var (keyframeAnimation, keyframeAnimationValues, sharedProperty, isMidRun) = CreateKeyframeAnimationAndItsMidRunCondition(keyframeAnimationName, 3 * runLength);
		var view = CreateAnimatedView(keyframeAnimationValues);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			Task? replacingRunTask = null;
			var isArmed = false;
			view.PropertyChanged += StartTheReplacingRunOnTheNextWrite;

			try
			{
				var runTask = await StartAndActMidRunAsync(view, sharedProperty, isMidRun, () => keyframeAnimation.Animate(view), () => isArmed = true);

				await runTask.WaitAsync(waitTimeout);
				await (replacingRunTask ?? throw new InvalidOperationException($"The {sharedProperty.PropertyName} PropertyChanged handler did not start {replacingAnimationName}.")).WaitAsync(waitTimeout);
			}
			finally
			{
				view.PropertyChanged -= StartTheReplacingRunOnTheNextWrite;
			}

			await AssertStaysAtValuesAsync(handler, view, keyframeAnimationValues, $"after {replacingAnimationName}, started from a PropertyChanged handler inside a frame, replaced {keyframeAnimationName}");

			void StartTheReplacingRunOnTheNextWrite(object? sender, PropertyChangedEventArgs e)
			{
				if (isArmed && e.PropertyName == sharedProperty.PropertyName)
				{
					isArmed = false;
					replacingRunTask = CreateReplacingAnimation(replacingAnimationName).Animate(view);
				}
			}
		});
	}

	// BindableObject applies the replacing run's start only after the handler returns, and that write must not count as external, or the binding would lose the view
	[Theory]
	[InlineData(nameof(TadaAnimation), nameof(ScaleAnimation))]
	[InlineData(nameof(TadaAnimation), nameof(HeartbeatAnimation))]
	[InlineData(nameof(TadaAnimation), nameof(TadaAnimation))]
	public async Task KeyframeAnimationReplacedFromAPropertyChangedHandlerInsideAFrameLetsLaterSourceChangesOfAOneWayBindingReachThePlatformView(string keyframeAnimationName, string replacingAnimationName)
	{
		SetupBuilder();

		var (keyframeAnimation, keyframeAnimationValues, sharedProperty, isMidRun) = CreateKeyframeAnimationAndItsMidRunCondition(keyframeAnimationName, 3 * runLength);
		var view = CreateAnimatedView(keyframeAnimationValues);
		var source = BindScaleOneWayAndGetSource(view);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			Task? replacingRunTask = null;
			var isArmed = false;
			var hasReplacingRunStarted = false;
			var scaleOfTheKeyframeAnimationsLastFrame = double.NaN;
			var scalesWrittenByTheReplacingRun = new List<double>();
			view.PropertyChanged += HandlePropertyChanged;

			try
			{
				var runTask = await StartAndActMidRunAsync(view, sharedProperty, isMidRun, () => keyframeAnimation.Animate(view), () => isArmed = true);

				await runTask.WaitAsync(waitTimeout);
				await (replacingRunTask ?? throw new InvalidOperationException($"The {sharedProperty.PropertyName} PropertyChanged handler did not start {replacingAnimationName}.")).WaitAsync(waitTimeout);
			}
			finally
			{
				view.PropertyChanged -= HandlePropertyChanged;
			}

			await AssertOneWayBindingReachesThePlatformViewAsync(handler, view, source, "after the replacing run ended");

			// Replaced inside its own write, the keyframe animation hands the view over without returning it first: returning it later would undo the new run's start.
			// So the ScaleAnimation grows from the scale of that frame, as a ScaleAnimation that replaces a running one does
			if (replacingAnimationName is nameof(ScaleAnimation))
			{
				var scalesUpToThePeak = scalesWrittenByTheReplacingRun.TakeWhile(scale => Math.Abs(scale - scaleOfTheReplacingScaleAnimation) > valueTolerance).ToList();
				var scalesWritten = string.Join(", ", scalesWrittenByTheReplacingRun.Select(FormatNativeValue));

				Assert.True(scalesUpToThePeak.Count < scalesWrittenByTheReplacingRun.Count, $"The replacing ScaleAnimation never reached its peak {scaleOfTheReplacingScaleAnimation}: it wrote {scalesWritten}.");
				var originalScaleWrites = scalesUpToThePeak.Count(scale => scale == originalScale);
				Assert.True(originalScaleWrites is 0, $"{keyframeAnimationName} wrote its original scale {originalScale} {originalScaleWrites} time(s) after the ScaleAnimation replaced it; it must hand the view over. Scales written: {scalesWritten}.");
				Assert.True(scalesUpToThePeak.All(scale => scale >= scaleOfTheKeyframeAnimationsLastFrame - valueTolerance) && scalesUpToThePeak.SequenceEqual(scalesUpToThePeak.Order()),
					$"The ScaleAnimation did not grow from the scale {scaleOfTheKeyframeAnimationsLastFrame} of {keyframeAnimationName}'s last frame: it wrote {scalesWritten}.");
			}

			void HandlePropertyChanged(object? sender, PropertyChangedEventArgs e)
			{
				if (e.PropertyName != sharedProperty.PropertyName)
				{
					return;
				}

				if (hasReplacingRunStarted)
				{
					scalesWrittenByTheReplacingRun.Add(view.Scale);
				}
				else if (isArmed)
				{
					isArmed = false;
					hasReplacingRunStarted = true;
					scaleOfTheKeyframeAnimationsLastFrame = view.Scale;
					replacingRunTask = CreateReplacingAnimation(replacingAnimationName).Animate(view);
				}
			}
		});
	}

	[Fact]
	public async Task KeyframeAnimationCancelledFromAPropertyChangedHandlerInsideAFrameLetsLaterSourceChangesOfAOneWayBindingReachThePlatformViewAfterAnotherRun()
	{
		SetupBuilder();

		var (keyframeAnimation, keyframeAnimationValues, cancellingProperty, isMidRun) = CreateKeyframeAnimationAndItsMidRunCondition(nameof(TadaAnimation), 3 * runLength);
		var view = CreateAnimatedView(keyframeAnimationValues);
		var source = BindScaleOneWayAndGetSource(view);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			using var cancellation = new CancellationTokenSource();
			var isArmed = false;
			view.PropertyChanged += CancelOnTheNextWrite;

			try
			{
				var runTask = await StartAndActMidRunAsync(view, cancellingProperty, isMidRun, () => keyframeAnimation.Animate(view, cancellation.Token), () => isArmed = true);

				await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runTask.WaitAsync(waitTimeout));
				Assert.True(runTask.IsCanceled, $"The run ended {runTask.Status}, expected Canceled.");
			}
			finally
			{
				view.PropertyChanged -= CancelOnTheNextWrite;
			}

			await new HeartbeatAnimation { Length = runLength }.Animate(view).WaitAsync(waitTimeout);
			await AssertOneWayBindingReachesThePlatformViewAsync(handler, view, source, "after a run played once the first was cancelled from a PropertyChanged handler");

			void CancelOnTheNextWrite(object? sender, PropertyChangedEventArgs e)
			{
				if (isArmed && e.PropertyName == cancellingProperty.PropertyName)
				{
					isArmed = false;
					cancellation.Cancel();
				}
			}
		});
	}

	// The composer handles BatchCommitted from the invocation list MAUI read before an earlier handler ended the run, so it must not write once the run has ended
	[Theory]
	[InlineData(nameof(ShakeAnimation))]
	[InlineData(nameof(BounceAnimation))]
	public async Task TranslatingKeyframeAnimationCancelledFromABatchCommittedHandlerReturnsTheTranslationToItsOriginalValueAndLeavesItToTheApp(string keyframeAnimationName)
	{
		const double translationWrittenByTheApp = 55;
		SetupBuilder();

		var isShake = keyframeAnimationName is nameof(ShakeAnimation);
		var translationProperty = isShake ? VisualElement.TranslationXProperty : VisualElement.TranslationYProperty;
		BaseAnimation keyframeAnimation = isShake ? new ShakeAnimation { Length = 3 * runLength } : new BounceAnimation { Distance = bounceDistance, Length = 3 * runLength };
		var originalTranslation = isShake ? originalTranslationX : originalTranslationY;
		var keyframeAnimationValues = new[] { (translationProperty, originalTranslation) };
		var view = CreateAnimatedView(keyframeAnimationValues);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			using var cancellation = new CancellationTokenSource();
			var isArmed = false;

			// Subscribed before the run's composer, so MAUI's invocation list still holds the composer after this handler ended the run
			view.BatchCommitted += CancelOnTheNextBatchCommitted;

			try
			{
				var runTask = await StartAndActMidRunAsync(view, translationProperty, translation => Math.Abs(translation - originalTranslation) > 2, () => keyframeAnimation.Animate(view, cancellation.Token), () => isArmed = true);

				await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runTask.WaitAsync(waitTimeout));
				Assert.True(runTask.IsCanceled, $"The run ended {runTask.Status}, expected Canceled.");
			}
			finally
			{
				view.BatchCommitted -= CancelOnTheNextBatchCommitted;
			}

			await AssertStaysAtValuesAsync(handler, view, keyframeAnimationValues, "after the run was cancelled from a BatchCommitted handler");

			view.SetValue(translationProperty, translationWrittenByTheApp);
			view.BatchBegin();
			view.BatchCommit();
			await WaitForTickerFramesAsync(view);
			Assert.True(Math.Abs((double)view.GetValue(translationProperty) - translationWrittenByTheApp) <= valueTolerance, $"The cancelled run moved the translation the app wrote: it is {view.GetValue(translationProperty)}, expected {translationWrittenByTheApp}.");

			void CancelOnTheNextBatchCommitted(object? sender, EventArgs e)
			{
				if (isArmed)
				{
					isArmed = false;
					cancellation.Cancel();
				}
			}
		});
	}

	// The frame callback has no catch in MAUI, so an exception of a PropertyChanged handler there would crash the app
	[Fact]
	public async Task KeyframeAnimationWhoseHandlerThrowsOnTheFinalScaleWriteFaultsItsTaskAndReturnsEveryProperty()
	{
		SetupBuilder();

		var view = CreateAnimatedView(scaleAndRotation);
		var tada = new TadaAnimation { Length = runLength };
		var grownScale = originalScale * tada.MaximumScale;

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var hasReachedTheGrownScale = false;
			var hasThrown = false;
			view.PropertyChanged += ThrowOnTheScaleWriteThatEndsTheRun;

			try
			{
				var exception = await Record.ExceptionAsync(() => tada.Animate(view).WaitAsync(waitTimeout));

				Assert.True(exception is InvalidOperationException { Message: throwingHandlerMessage }, $"The run ended with {exception?.GetType().Name ?? "no exception"}, expected the exception of the PropertyChanged handler.");
				Assert.True(hasThrown, "The PropertyChanged handler did not throw while Tada ran.");
			}
			finally
			{
				view.PropertyChanged -= ThrowOnTheScaleWriteThatEndsTheRun;
			}

			await AssertRestoredAfterTheThrowingPropertyAsync(handler, view, nativeStateAtRest, "after the run's frame threw");

			// MAUI keeps the value a throwing handler saw and applies no later write, so a throw on a frame before the last would leave the view off its original scale
			void ThrowOnTheScaleWriteThatEndsTheRun(object? sender, PropertyChangedEventArgs e)
			{
				if (hasThrown || e.PropertyName != VisualElement.ScaleProperty.PropertyName || !view.AnimationIsRunning(KeyframeAnimationExtensions.AnimationHandle))
				{
					return;
				}

				// Tada also passes the original scale on its way up to the grown scale, which its last keyframe brings back to exactly the original
				if (Math.Abs(view.Scale - grownScale) <= valueTolerance)
				{
					hasReachedTheGrownScale = true;
				}
				else if (hasReachedTheGrownScale && view.Scale == originalScale)
				{
					hasThrown = true;
					throw new InvalidOperationException(throwingHandlerMessage);
				}
			}
		});
	}

	// An app's handler can throw on any frame, and MAUI leaves that property unable to change, so the run can return only the other properties
	[Fact]
	public async Task KeyframeAnimationWhoseHandlerThrowsMidRunFaultsItsTaskKeepsThatFramesScaleAndReturnsTheRotation()
	{
		SetupBuilder();

		var view = CreateAnimatedView(scaleAndRotation);
		var tada = new TadaAnimation { Length = runLength };

		await RunLoadedAsync(view, async (handler, _) =>
		{
			var hasThrown = false;
			var scaleOfTheThrowingFrame = originalScale;
			view.PropertyChanged += ThrowOnTheFirstScaleWriteThatMovedTheView;

			try
			{
				var exception = await Record.ExceptionAsync(() => tada.Animate(view).WaitAsync(waitTimeout));

				Assert.True(exception is InvalidOperationException { Message: throwingHandlerMessage }, $"The run ended with {exception?.GetType().Name ?? "no exception"}, expected the exception of the PropertyChanged handler.");
				Assert.True(hasThrown, "The PropertyChanged handler did not throw while Tada ran.");
			}
			finally
			{
				view.PropertyChanged -= ThrowOnTheFirstScaleWriteThatMovedTheView;
			}

			Assert.False(view.AnimationIsRunning(KeyframeAnimationExtensions.AnimationHandle), "The keyframe animation still runs after its frame threw.");

			// .NET MAUI itself skips the platform update of a write whose PropertyChanged handler threw
			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} (after a PropertyChanged handler threw inside a frame)");

			await WaitForTickerFramesAsync(view);
			Assert.Equal(scaleOfTheThrowingFrame, view.Scale);
			Assert.Equal(originalRotation, view.Rotation);
			mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} (a few frames after a PropertyChanged handler threw inside a frame)");

			// The first frame after a stall still plays the first keyframe to its end, so this throws however late the frames come
			void ThrowOnTheFirstScaleWriteThatMovedTheView(object? sender, PropertyChangedEventArgs e)
			{
				if (!hasThrown && e.PropertyName == VisualElement.ScaleProperty.PropertyName && Math.Abs(view.Scale - originalScale) > 0.02)
				{
					hasThrown = true;
					scaleOfTheThrowingFrame = view.Scale;
					throw new InvalidOperationException(throwingHandlerMessage);
				}
			}
		});
	}

	// The composer's write after the app's TranslateToAsync frame runs inside that animation's frame, outside the keyframe animation's own catch
	[Fact]
	public async Task ShakeWhoseHandlerThrowsOnTheTranslationWriteAfterTheAppsTranslateToAsyncFaultsItsTask()
	{
		SetupBuilder();

		var view = CreateAnimatedView([(VisualElement.TranslationXProperty, originalTranslationX), (VisualElement.TranslationYProperty, originalTranslationY)]);
		var shake = new ShakeAnimation { Length = keyframeAnimationLengthFarBeyondTheWait };

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var isArmed = false;
			var hasThrown = false;
			Task<bool>? translateRunTask = null;
			view.PropertyChanged += ThrowOnTheUnbatchedTranslationWrite;

			try
			{
				var shakeRunTask = await StartAndActMidRunAsync(view, VisualElement.TranslationXProperty, translationX => Math.Abs(translationX - originalTranslationX) > 2, () => shake.Animate(view), () =>
				{
					translateRunTask = StartTranslateToFromTheOriginalTranslation(view, translateTargetX, translateTargetY, 3 * runLength);
					isArmed = true;
				});

				var exception = await Record.ExceptionAsync(() => shakeRunTask.WaitAsync(waitTimeout));
				await (translateRunTask ?? throw new InvalidOperationException("No attempt started the TranslateToAsync")).WaitAsync(waitTimeout);

				Assert.True(exception is InvalidOperationException { Message: throwingHandlerMessage }, $"The run ended with {exception?.GetType().Name ?? "no exception"}, expected the exception of the PropertyChanged handler.");
				Assert.True(hasThrown, "The PropertyChanged handler did not throw on the composer's write.");
				Assert.False(view.AnimationIsRunning(KeyframeAnimationExtensions.AnimationHandle), "The keyframe animation still runs after its Task faulted.");
			}
			finally
			{
				view.PropertyChanged -= ThrowOnTheUnbatchedTranslationWrite;
			}

			// .NET MAUI itself skips the platform update of a write whose PropertyChanged handler threw, and queues every later write of that translation for good
			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} (after a PropertyChanged handler threw on the keyframe animation's translation write and the TranslateToAsync ended)");

			void ThrowOnTheUnbatchedTranslationWrite(object? sender, PropertyChangedEventArgs e)
			{
				if (isArmed && !hasThrown && e.PropertyName == VisualElement.TranslationXProperty.PropertyName && !view.Batched)
				{
					hasThrown = true;
					throw new InvalidOperationException(throwingHandlerMessage);
				}
			}
		});
	}

	// With the system's animations off MAUI plays the last frame and the finished callback inside Commit, where a run left registered would outlive its Task
	[Fact]
	public async Task KeyframeAnimationWhoseHandlerThrowsWithTheSystemsAnimationsOffFaultsItsTaskAndLeavesNoAnimationRunning()
	{
		SetupBuilder();

		var view = CreateAnimatedView(scaleAndRotation);
		var tada = new TadaAnimation { Length = runLength };

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			await DisableSystemAnimationsAsync(handler);

			var hasThrown = false;
			view.PropertyChanged += ThrowOnTheFirstScaleChange;

			try
			{
				var exception = await Record.ExceptionAsync(() => tada.Animate(view).WaitAsync(waitTimeout));

				Assert.True(exception is InvalidOperationException { Message: throwingHandlerMessage }, $"The run ended with {exception?.GetType().Name ?? "no exception"}, expected the exception of the PropertyChanged handler.");
				Assert.True(hasThrown, "The PropertyChanged handler did not throw while Tada ran.");
			}
			finally
			{
				view.PropertyChanged -= ThrowOnTheFirstScaleChange;
			}

			Assert.False(view.AnimationIsRunning(KeyframeAnimationExtensions.AnimationHandle), "The failed run is still registered with MAUI.");
			Assert.True(Math.Abs(view.Rotation - originalRotation) <= valueTolerance, $"The view's Rotation is {view.Rotation} after the failed run, expected the original {originalRotation}.");

			// .NET MAUI itself skips the platform update of a write whose PropertyChanged handler threw
			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} (after a PropertyChanged handler threw with the system's animations off)");

			void ThrowOnTheFirstScaleChange(object? sender, PropertyChangedEventArgs e)
			{
				if (!hasThrown && e.PropertyName == VisualElement.ScaleProperty.PropertyName)
				{
					hasThrown = true;
					throw new InvalidOperationException(throwingHandlerMessage);
				}
			}
		});
	}

	// Short of the target, so a translation that already ended cannot pass for one in progress
	static bool IsTranslatingX(double translationX) => translationX >= originalTranslationX + 10 && translationX < translateTargetX;

	// TranslateToAsync moves both axes with one linear animation, so the TranslationX of a frame tells the TranslationY the translation itself has in it
	static double CalculateTranslationYOfTheTranslationAt(double translationX) =>
		originalTranslationY + ((translationX - originalTranslationX) * (translateTargetY - originalTranslationY) / (translateTargetX - originalTranslationX));

	// A missed attempt's TranslateToAsync left the view at its target
	static Task<bool> StartTranslateToFromTheOriginalTranslation(VisualElement view, double targetX, double targetY, uint length)
	{
		view.TranslationX = originalTranslationX;
		view.TranslationY = originalTranslationY;
		return view.TranslateToAsync(targetX, targetY, length, Easing.Linear);
	}

	// A missed attempt's TranslateToAsync left the view translated
	static Task StartBounceFromTheOriginalTranslation(VisualElement view, BounceAnimation bounce)
	{
		view.TranslationX = originalTranslationX;
		view.TranslationY = originalTranslationY;
		return bounce.Animate(view);
	}

	// MAUI gives every animation committed in the same turn the same milliseconds in each frame, and a linear animation's progress is its time: a sampler
	// committed with a run reads that run's time, which a stopwatch cannot, because platforms differ in how much of a stall before the first frame their ticker credits
	static void CommitTickerTimeSampler(VisualElement view, string handle, Action<double> readTimeSinceCommitted) =>
		new Microsoft.Maui.Controls.Animation(progress => readTimeSinceCommitted(progress * tickerTimeSamplerLength)).Commit(view, handle, length: tickerTimeSamplerLength);

	// From Bounce's keyframes: a hop rises with CubicOut (1 - (1 - x)³), may hold, then falls with CubicIn (x³); the times are fractions of the bounce
	static TimeSpanOfTheBounce FindTimesAHopIsAtLeast(double shareOfItsHeight, uint bounceLength, double riseStart, double peakStart, double fallStart, double fallEnd)
	{
		var shareOfTheRiseOrFallAboveIt = Math.Cbrt(1 - shareOfItsHeight);
		return new(bounceLength * (peakStart - ((peakStart - riseStart) * shareOfTheRiseOrFallAboveIt)), bounceLength * (fallStart + ((fallEnd - fallStart) * shareOfTheRiseOrFallAboveIt)));
	}

	static string DescribeFrames(IEnumerable<BounceFrame> frames) =>
		string.Join(", ", frames.Select(frame => string.Create(CultureInfo.InvariantCulture, $"{frame.Time:F0} ms: {FormatNativeValue(frame.Height)}{(frame.IsTranslating ? string.Empty : " (translation ended)")}")));

	static void AssertTranslationAtTheAppsTarget(VisualElement view, string moment)
	{
		Assert.True(Math.Abs(view.TranslationX - translateTargetX) <= valueTolerance, $"TranslationX is {view.TranslationX} {moment}, expected the app's target {translateTargetX}.");
		Assert.True(Math.Abs(view.TranslationY - translateTargetY) <= valueTolerance, $"TranslationY is {view.TranslationY} {moment}, expected the app's target {translateTargetY}.");
	}

	static (BaseAnimation KeyframeAnimation, IReadOnlyList<(BindableProperty Property, double Value)> KeyframeAnimationValues, BindableProperty AppsProperty, double AppsTarget, Func<VisualElement, double, Task<bool>> StartAppsAnimation)
		CreateKeyframeAnimationAndAppsMauiAnimation(string keyframeAnimationName, uint keyframeAnimationLength) => keyframeAnimationName switch
		{
			nameof(HeartbeatAnimation) => (new HeartbeatAnimation { Length = keyframeAnimationLength }, scaleOnly, VisualElement.ScaleProperty, 1.5,
				(view, target) => view.ScaleToAsync(target, runLength / 2, Easing.Linear)),
			nameof(TadaAnimation) => (new TadaAnimation { Length = keyframeAnimationLength }, scaleAndRotation, VisualElement.RotationProperty, originalRotation + 90,
				(view, target) => view.RotateToAsync(target, runLength / 2, Easing.Linear)),
			nameof(RubberBandAnimation) => (new RubberBandAnimation { Length = keyframeAnimationLength }, scaleXAndScaleY, VisualElement.ScaleYProperty, 1.5,
				(view, target) => view.ScaleYToAsync(target, runLength / 2, Easing.Linear)),
			nameof(SwingAnimation) => (new SwingAnimation { RotationAngle = swingAngle, Length = keyframeAnimationLength }, rotationAndAnchor, VisualElement.RotationProperty, originalRotation + 90,
				(view, target) => view.RotateToAsync(target, runLength / 2, Easing.Linear)),
			nameof(WobbleAnimation) => (new WobbleAnimation { Distance = wobbleDistance, RotationAngle = wobbleRotationAngle, Length = keyframeAnimationLength }, translationXAndRotation, VisualElement.RotationProperty, originalRotation + 90,
				(view, target) => view.RotateToAsync(target, runLength / 2, Easing.Linear)),
			_ => throw new NotSupportedException(keyframeAnimationName)
		};

	static async Task AssertStaysAtValuesAsync(IPlatformViewHandler handler, VisualElement view, IReadOnlyList<(BindableProperty Property, double Value)> expectedValues, string moment)
	{
		AssertAtValues(handler, view, expectedValues, moment);
		await WaitForTickerFramesAsync(view);
		AssertAtValues(handler, view, expectedValues, $"a few frames {moment}");
	}

	static void AssertAtValues(IPlatformViewHandler handler, VisualElement view, IReadOnlyList<(BindableProperty Property, double Value)> expectedValues, string moment)
	{
		foreach (var (property, expectedValue) in expectedValues)
		{
			var value = (double)view.GetValue(property);
			Assert.True(Math.Abs(value - expectedValue) <= valueTolerance, $"The view's {property.PropertyName} is {value} {moment}, expected {expectedValue}.");
		}

		var mismatch = FindNativeMismatch(handler, view);
		Assert.True(mismatch is null, $"{mismatch} ({moment})");
	}

	static (BaseAnimation KeyframeAnimation, IReadOnlyList<(BindableProperty Property, double Value)> KeyframeAnimationValues, BindableProperty CancellingProperty, Func<double, bool> IsMidRun)
		CreateKeyframeAnimationAndItsMidRunCondition(string keyframeAnimationName, uint keyframeAnimationLength) => keyframeAnimationName switch
		{
			nameof(TadaAnimation) => (new TadaAnimation { Length = keyframeAnimationLength }, scaleAndRotation, VisualElement.ScaleProperty, scale => Math.Abs(scale - originalScale) > 0.02),
			nameof(RubberBandAnimation) => (new RubberBandAnimation { Length = keyframeAnimationLength }, scaleXAndScaleY, VisualElement.ScaleXProperty, scaleX => Math.Abs(scaleX - originalScaleX) > 0.02),
			nameof(WobbleAnimation) => (new WobbleAnimation { Distance = wobbleDistance, RotationAngle = wobbleRotationAngle, Length = keyframeAnimationLength }, translationXAndRotation, VisualElement.TranslationXProperty, translationX => Math.Abs(translationX - originalTranslationX) > 2),
			_ => throw new NotSupportedException(keyframeAnimationName)
		};

	static ScaleSource BindScaleOneWayAndGetSource(VisualElement view)
	{
		var source = new ScaleSource { Value = view.Scale };
		view.SetBinding(VisualElement.ScaleProperty, new Binding(nameof(ScaleSource.Value), BindingMode.OneWay, source: source));

		return source;
	}

	static async Task AssertOneWayBindingReachesThePlatformViewAsync(IPlatformViewHandler handler, VisualElement view, ScaleSource source, string moment)
	{
		source.Value = originalScale + 0.2;
		await WaitForTickerFramesAsync(view);

		Assert.True(Math.Abs(view.Scale - source.Value) <= valueTolerance, $"The view's Scale is {view.Scale} {moment}, expected the source's {source.Value}.");
		var mismatch = FindNativeMismatch(handler, view);
		Assert.True(mismatch is null, $"{mismatch} ({moment})");
	}

	static BaseAnimation CreateReplacingAnimation(string animationName) => animationName switch
	{
		nameof(HeartbeatAnimation) => new HeartbeatAnimation { Length = runLength },
		nameof(TadaAnimation) => new TadaAnimation { Length = runLength },
		nameof(ScaleAnimation) => new ScaleAnimation { Scale = scaleOfTheReplacingScaleAnimation, Length = runLength },
		nameof(RubberBandAnimation) => new RubberBandAnimation { Length = runLength },
		nameof(ShakeAnimation) => new ShakeAnimation { Length = runLength },
		_ => throw new NotSupportedException(animationName)
	};

	// .NET MAUI itself skips the platform update of a write whose PropertyChanged handler threw, and the run writes that property no more
	static async Task AssertRestoredAfterTheThrowingPropertyAsync(IPlatformViewHandler handler, VisualElement view, string nativeStateAtRest, string moment)
	{
		Assert.True(Math.Abs(view.Rotation - originalRotation) <= valueTolerance, $"The view's Rotation is {view.Rotation} {moment}, expected the original {originalRotation}, which the run writes after the property whose handler threw.");
		Assert.True(Math.Abs(view.Scale - originalScale) <= valueTolerance, $"The view's Scale is {view.Scale} {moment}, expected the original {originalScale}.");
		Assert.False(view.AnimationIsRunning(KeyframeAnimationExtensions.AnimationHandle), $"The keyframe animation still runs {moment}.");

		await AssertStaysAtOriginalValuesAsync(handler, view, scaleAndRotation, nativeStateAtRest, moment);
	}

	readonly record struct BounceFrame(double Time, double Height, bool IsTranslating);

	readonly record struct TimeSpanOfTheBounce(double Start, double End)
	{
		// Android's ticker can play a frame inside the Commit that starts it, which the run committed first gets alone
		const double tickerMismatchMilliseconds = 20;

		public bool Contains(double time) => time >= Start + tickerMismatchMilliseconds && time <= End - tickerMismatchMilliseconds;

		public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Start:F0}-{End:F0} ms");
	}

	sealed class ScaleSource : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public double Value
		{
			get;
			set
			{
				field = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
			}
		}
	}
}