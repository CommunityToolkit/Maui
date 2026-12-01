using System.ComponentModel;
using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// A TranslateToAsync keeps running under a keyframe animation that animates the same axis, and writes the axis as an absolute value too
public class KeyframeAnimationTranslationWithTranslateToAsyncTests : BaseAnimationTest
{
	const double translationDistance = 100;
	const uint shortRunLength = 96;
	const uint longRunLength = 320;

	public static TheoryData<string, bool> KeyframeAnimationsAndWhetherTheyOutlastTheTranslation { get; } = new()
	{
		{ nameof(BounceAnimation), false }, { nameof(BounceAnimation), true },
		{ nameof(ShakeAnimation), false }, { nameof(ShakeAnimation), true },
		{ nameof(WobbleAnimation), false }, { nameof(WobbleAnimation), true },
	};

	public static TheoryData<string> TranslatingKeyframeAnimationNames { get; } = [nameof(BounceAnimation), nameof(ShakeAnimation), nameof(WobbleAnimation)];

	public static TheoryData<string, bool> KeyframeAnimationsAndWhetherAPropertyChangedHandlerBatchesTheView { get; } = new()
	{
		{ nameof(BounceAnimation), false }, { nameof(BounceAnimation), true },
		{ nameof(ShakeAnimation), false }, { nameof(ShakeAnimation), true },
		{ nameof(WobbleAnimation), false }, { nameof(WobbleAnimation), true },
	};

	public static TheoryData<string, bool> KeyframeAnimationsAndWhetherTheAppWritesTheTranslationFirst { get; } = new()
	{
		{ nameof(BounceAnimation), false }, { nameof(BounceAnimation), true },
		{ nameof(ShakeAnimation), false }, { nameof(ShakeAnimation), true },
		{ nameof(WobbleAnimation), false }, { nameof(WobbleAnimation), true },
	};

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(KeyframeAnimationsAndWhetherTheyOutlastTheTranslation))]
	public Task KeyframeAnimation_StartedWhileTranslateToAsyncRuns_LeavesBothAxesAtTheAppsTarget(string keyframeAnimationName, bool doesTheKeyframeAnimationOutlastTheTranslation) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var (targetX, targetY) = (view.TranslationX + translationDistance, view.TranslationY + translationDistance);

		var keyframeAnimationRun = await StartTranslationThenKeyframeAnimationAsync(view, keyframeAnimationName, doesTheKeyframeAnimationOutlastTheTranslation ? longRunLength : shortRunLength, doesTheKeyframeAnimationOutlastTheTranslation ? shortRunLength : longRunLength, token);

		await keyframeAnimationRun.KeyframeAnimation.WaitAsync(waitTimeout, token);
		var wasTranslationInterrupted = await keyframeAnimationRun.Translation.WaitAsync(waitTimeout, token);

		wasTranslationInterrupted.Should().BeFalse();
		view.TranslationX.Should().BeApproximately(targetX, precision);
		view.TranslationY.Should().BeApproximately(targetY, precision);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task BounceAnimation_OutlastingTheTranslation_HopsOnTopOfTheTranslationsTarget() => RunOnSingleThreadAsync(async token =>
	{
		const double distance = 30;
		var view = CreateAnimatedViewWithNonDefaultValues();
		var targetY = view.TranslationY + translationDistance;

		var run = await StartTranslationThenKeyframeAnimationAsync(view, nameof(BounceAnimation), 2 * longRunLength, shortRunLength, token, distance);
		await run.Translation.WaitAsync(waitTimeout, token);
		using var translationYRecorder = new ExtremeValueRecorder(view, VisualElement.TranslationYProperty);
		await run.KeyframeAnimation.WaitAsync(waitTimeout, token);

		translationYRecorder.Min.Should().BeApproximately(targetY - distance, 0.01, "the first hop rises by the distance from the translation's target");
		view.TranslationY.Should().BeApproximately(targetY, precision);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(TranslatingKeyframeAnimationNames))]
	public Task KeyframeAnimation_CancelledAfterTheTranslationEnded_RestoresWithoutItsOffset(string keyframeAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		using var keyframeAnimationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var (targetX, targetY) = (view.TranslationX + translationDistance, view.TranslationY + translationDistance);

		var run = await StartTranslationThenKeyframeAnimationAsync(view, keyframeAnimationName, 10 * longRunLength, shortRunLength, keyframeAnimationTokenSource.Token);
		await run.Translation.WaitAsync(waitTimeout, token);
		await WaitForFramesAsync(view, 8, token);
		keyframeAnimationTokenSource.Cancel();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.KeyframeAnimation.WaitAsync(waitTimeout, token));
		view.TranslationX.Should().BeApproximately(targetX, precision);
		view.TranslationY.Should().BeApproximately(targetY, precision);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(TranslatingKeyframeAnimationNames))]
	public Task KeyframeAnimation_RetriggeredAfterTheTranslationEnded_EndsAtTheAppsTarget(string keyframeAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var (targetX, targetY) = (view.TranslationX + translationDistance, view.TranslationY + translationDistance);

		var run = await StartTranslationThenKeyframeAnimationAsync(view, keyframeAnimationName, 10 * longRunLength, shortRunLength, token);
		await run.Translation.WaitAsync(waitTimeout, token);
		await WaitForFramesAsync(view, 8, token);
		var retriggeredRun = CreateKeyframeAnimation(keyframeAnimationName, shortRunLength).Animate(view, token);

		await Task.WhenAll(run.KeyframeAnimation, retriggeredRun).WaitAsync(waitTimeout, token);
		view.TranslationX.Should().BeApproximately(targetX, precision);
		view.TranslationY.Should().BeApproximately(targetY, precision);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(TranslatingKeyframeAnimationNames))]
	public Task KeyframeAnimation_CancelledInTheTurnTheAppSetsTheTranslation_KeepsTheAppsTranslation(string keyframeAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		const double appTranslation = 55;
		using var keyframeAnimationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var translationProperty = GetTranslationProperty(keyframeAnimationName);
		var startingTranslation = (double)view.GetValue(translationProperty);

		var movedTask = WaitForPropertyAsync(view, translationProperty, token, translation => Math.Abs(translation - startingTranslation) > precision);
		var run = CreateKeyframeAnimation(keyframeAnimationName, longRunLength).Animate(view, keyframeAnimationTokenSource.Token);
		await movedTask;

		view.SetValue(translationProperty, appTranslation);
		keyframeAnimationTokenSource.Cancel();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(waitTimeout, token));
		((double)view.GetValue(translationProperty)).Should().Be(appTranslation, "the app wrote the translation after the keyframe animation's last frame, so nothing but the app's value is left to keep");
	}, TestContext.Current.CancellationToken);

	// The handler runs inside the keyframe animation's own write, so the cancelled run picks the value to restore before that write has returned.
	// .NET MAUI queues the restoring write until the keyframe animation's write ends, so only the value after the run shows what was restored
	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(KeyframeAnimationsAndWhetherTheAppWritesTheTranslationFirst))]
	public Task KeyframeAnimation_CancelledFromAPropertyChangedHandlerOfItsOwnWrite_RestoresTheUnderlyingTranslation(string keyframeAnimationName, bool doesTheAppWriteTheTranslationFirst) => RunOnSingleThreadAsync(async token =>
	{
		const double appTranslation = 55;
		using var keyframeAnimationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var translationProperty = GetTranslationProperty(keyframeAnimationName);
		var originalRotation = view.Rotation;
		var underlyingTranslation = (double)view.GetValue(translationProperty);

		var movedTask = WaitForPropertyAsync(view, translationProperty, token, translation => Math.Abs(translation - underlyingTranslation) > precision);
		var runTask = CreateKeyframeAnimation(keyframeAnimationName, longRunLength).Animate(view, keyframeAnimationTokenSource.Token);
		await movedTask;

		if (doesTheAppWriteTheTranslationFirst)
		{
			view.SetValue(translationProperty, appTranslation);
			underlyingTranslation = appTranslation;
		}

		view.PropertyChanged += CancelFromTheKeyframeAnimationsNextWrite;

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runTask.WaitAsync(waitTimeout, token));
		await WaitForTickerFramesAsync(view, 3, token);
		((double)view.GetValue(translationProperty)).Should().BeApproximately(underlyingTranslation, precision, "the cancelled run restores the translation without the keyframe animation's offset");

		if (keyframeAnimationName is nameof(WobbleAnimation))
		{
			view.Rotation.Should().BeApproximately(originalRotation, precision, "the tilt keyframes that MAUI still plays in the frame that ended the run must not move the restored rotation");
		}

		void CancelFromTheKeyframeAnimationsNextWrite(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName != translationProperty.PropertyName)
			{
				return;
			}

			view.PropertyChanged -= CancelFromTheKeyframeAnimationsNextWrite;
			keyframeAnimationTokenSource.Cancel();
		}
	}, TestContext.Current.CancellationToken);

	// The new run's start aborts the running one inside that run's own write, so the aborted run picks the value to restore before that write has returned
	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(TranslatingKeyframeAnimationNames))]
	public Task KeyframeAnimation_RestartedFromAPropertyChangedHandlerOfItsOwnWrite_EndsAtTheOriginalTranslation(string keyframeAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		const string tickerKeepAliveHandle = "CommunityToolkit.Maui.UnitTests.TickerKeepAlive";
		var view = CreateAnimatedViewWithNonDefaultValues();
		var translationProperty = GetTranslationProperty(keyframeAnimationName);
		var originalTranslation = (double)view.GetValue(translationProperty);
		Task? restartedRunTask = null;

		// The mock ticker stops when the aborted run leaves it nothing to tick, and restarting it ticks once inside Start, which no platform ticker does
		new Microsoft.Maui.Controls.Animation(_ => { }).Commit(view, tickerKeepAliveHandle, length: 60_000);

		try
		{
			var movedTask = WaitForPropertyAsync(view, translationProperty, token, translation => Math.Abs(translation - originalTranslation) > precision);
			var firstRunTask = CreateKeyframeAnimation(keyframeAnimationName, longRunLength).Animate(view, token);
			await movedTask;

			view.PropertyChanged += RestartFromTheKeyframeAnimationsNextWrite;

			await firstRunTask.WaitAsync(waitTimeout, token);
			await (restartedRunTask ?? throw new InvalidOperationException("No write restarted the keyframe animation")).WaitAsync(waitTimeout, token);
		}
		finally
		{
			view.AbortAnimation(tickerKeepAliveHandle);
		}

		await WaitForTickerFramesAsync(view, 3, token);
		((double)view.GetValue(translationProperty)).Should().BeApproximately(originalTranslation, precision, "neither run leaves its offset behind");

		void RestartFromTheKeyframeAnimationsNextWrite(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName != translationProperty.PropertyName)
			{
				return;
			}

			view.PropertyChanged -= RestartFromTheKeyframeAnimationsNextWrite;
			restartedRunTask = CreateKeyframeAnimation(keyframeAnimationName, shortRunLength).Animate(view, token);
		}
	}, TestContext.Current.CancellationToken);

	// The keyframe animation puts its offset back on the translation's write when the translation's batch commits, outside every animation's batch,
	// so a handler that sees an unbatched write cancels inside that second write of the keyframe animation
	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(TranslatingKeyframeAnimationNames))]
	public Task KeyframeAnimation_CancelledFromAPropertyChangedHandlerOfItsWriteOnTopOfTheTranslation_RestoresTheTranslationsValue(string keyframeAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		using var keyframeAnimationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var translationProperty = GetTranslationProperty(keyframeAnimationName);
		var startingTranslation = (double)view.GetValue(translationProperty);
		var (targetX, targetY) = (view.TranslationX + translationDistance, view.TranslationY + translationDistance);
		var lastBatchedWrite = double.NaN;
		var translationAfterTheCancellingCommit = double.NaN;
		var hasCancelled = false;

		var movedTask = WaitForPropertyAsync(view, translationProperty, token, translation => Math.Abs(translation - startingTranslation) > precision);
		var runTask = CreateKeyframeAnimation(keyframeAnimationName, 2 * longRunLength).Animate(view, keyframeAnimationTokenSource.Token);
		await movedTask;

		var translationTask = view.TranslateToAsync(targetX, targetY, longRunLength, Easing.Linear, token);
		view.PropertyChanged += CancelFromTheFirstUnbatchedWrite;

		// Subscribed after the keyframe animation's own BatchCommitted handler, so it runs once that handler's write and the restore it caused have landed
		view.BatchCommitted += RecordTheTranslationAfterTheCancellingCommit;

		try
		{
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runTask.WaitAsync(waitTimeout, token));
			var wasTranslationInterrupted = await translationTask.WaitAsync(waitTimeout, token);
			wasTranslationInterrupted.Should().BeFalse();
		}
		finally
		{
			view.PropertyChanged -= CancelFromTheFirstUnbatchedWrite;
			view.BatchCommitted -= RecordTheTranslationAfterTheCancellingCommit;
		}

		hasCancelled.Should().BeTrue();
		translationAfterTheCancellingCommit.Should().BeApproximately(lastBatchedWrite, precision, "the cancelled run restores the translation's own write without the keyframe animation's offset");
		view.TranslationX.Should().BeApproximately(targetX, precision);
		view.TranslationY.Should().BeApproximately(targetY, precision);

		// The translation ticks after the keyframe animation in every frame, so the last batched write before the keyframe animation's unbatched one is the translation's
		void CancelFromTheFirstUnbatchedWrite(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName != translationProperty.PropertyName || hasCancelled)
			{
				return;
			}

			if (view.Batched)
			{
				lastBatchedWrite = (double)view.GetValue(translationProperty);
				return;
			}

			hasCancelled = true;
			keyframeAnimationTokenSource.Cancel();
		}

		void RecordTheTranslationAfterTheCancellingCommit(object? sender, EventArgs e)
		{
			if (hasCancelled && double.IsNaN(translationAfterTheCancellingCommit))
			{
				translationAfterTheCancellingCommit = (double)view.GetValue(translationProperty);
			}
		}
	}, TestContext.Current.CancellationToken);

	// The Bounce's hop puts the view at -105 on the third frame, so the translation's last write of -105 changes nothing and raises no PropertyChanged
	[Fact(Timeout = (int)TestDuration.Long)]
	public Task BounceAnimation_WhenTheTranslationsLastWriteEqualsTheBouncedValue_EndsAtTheTranslationsTarget() => RunOnSingleThreadAsync(async token =>
	{
		const double targetTranslationY = -105;
		var view = new Label();
		view.EnableAnimations();
		var translationYAtEachFrame = new List<double>();
		Task? bounceRun = null;

		using (view.ObserveAnimationFrames(_ =>
		{
			translationYAtEachFrame.Add(view.TranslationY);
			bounceRun ??= new BounceAnimation { Distance = 30, Length = 256 }.Animate(view, token);
		}))
		{
			var wasTranslationInterrupted = await view.TranslateToAsync(0, targetTranslationY, 64, Easing.Linear, token).WaitAsync(waitTimeout, token);
			wasTranslationInterrupted.Should().BeFalse();
			await (bounceRun ?? throw new InvalidOperationException("No frame started the Bounce")).WaitAsync(waitTimeout, token);
		}

		translationYAtEachFrame[2].Should().Be(targetTranslationY, "the third frame's hop already puts the view where the translation's last write does");
		view.TranslationY.Should().Be(targetTranslationY);
	}, TestContext.Current.CancellationToken);

	// A translation that starts during a keyframe animation ticks after it in every frame, so its absolute write is the last one before the frame shows.
	// A PropertyChanged handler that batches the view raises BatchCommitted inside the keyframe animation's own write, which must not count as an external write
	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(KeyframeAnimationsAndWhetherAPropertyChangedHandlerBatchesTheView))]
	public Task TranslateToAsync_StartedWhileAKeyframeAnimationRuns_ShowsItsOffsetOnTopOfTheTranslationEveryFrame(string keyframeAnimationName, bool doesAPropertyChangedHandlerBatchTheView) => RunOnSingleThreadAsync(async token =>
	{
		const int framesBeforeTheTranslation = 3;
		const uint keyframeAnimationLength = 320;
		const uint translationLength = 160;
		var property = GetTranslationProperty(keyframeAnimationName);
		var keyframeAnimationOffsets = await RecordKeyframeAnimationOffsetsAtEachFrameAsync(keyframeAnimationName, keyframeAnimationLength, property, token);

		var view = CreateAnimatedViewWithNonDefaultValues();
		if (doesAPropertyChangedHandlerBatchTheView)
		{
			view.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == property.PropertyName)
				{
					using (view.Batch())
					{
					}
				}
			};
		}

		var targetTranslation = (double)view.GetValue(property) + translationDistance;
		var (targetX, targetY) = (view.TranslationX + translationDistance, view.TranslationY + translationDistance);
		var valuesAtEachFrame = new List<double>();
		var translationStart = double.NaN;
		Task<bool>? translation = null;

		using (view.ObserveAnimationFrames(_ =>
		{
			valuesAtEachFrame.Add((double)view.GetValue(property));
			if (valuesAtEachFrame.Count == framesBeforeTheTranslation)
			{
				translationStart = (double)view.GetValue(property);
				translation = view.TranslateToAsync(targetX, targetY, translationLength, Easing.Linear, token);
			}
		}))
		{
			await CreateKeyframeAnimation(keyframeAnimationName, keyframeAnimationLength).Animate(view, token).WaitAsync(waitTimeout, token);
		}

		var wasTranslationInterrupted = await (translation ?? throw new InvalidOperationException("No frame started the translation")).WaitAsync(waitTimeout, token);
		wasTranslationInterrupted.Should().BeFalse();
		valuesAtEachFrame.Should().HaveCount(keyframeAnimationOffsets.Count);
		for (var frame = framesBeforeTheTranslation; frame < keyframeAnimationOffsets.Count; frame++)
		{
			var translationProgress = Math.Min(1, (frame - framesBeforeTheTranslation + 1) * 16 / (double)translationLength);
			var translationValue = translationStart + ((targetTranslation - translationStart) * translationProgress);
			valuesAtEachFrame[frame].Should().BeApproximately(translationValue + keyframeAnimationOffsets[frame], precision, $"frame {frame} shows the translation plus the keyframe animation's offset");
		}

		((double)view.GetValue(property)).Should().BeApproximately(targetTranslation, precision);
	}, TestContext.Current.CancellationToken);

	// A translation that moves only the other axis writes the keyframe animation's axis too, with the same value in every frame, after the keyframe animation's own write
	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(TranslatingKeyframeAnimationNames))]
	public Task TranslateToAsync_StartedWhileAKeyframeAnimationRunsAndHoldingItsAxisStill_ShowsItsOffsetOnTopOfTheTranslationEveryFrame(string keyframeAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		const int framesBeforeTheTranslation = 3;
		const uint keyframeAnimationLength = 320;
		const uint translationLength = 160;
		var property = GetTranslationProperty(keyframeAnimationName);
		var keyframeAnimationOffsets = await RecordKeyframeAnimationOffsetsAtEachFrameAsync(keyframeAnimationName, keyframeAnimationLength, property, token);

		var view = CreateAnimatedViewWithNonDefaultValues();
		var valuesAtEachFrame = new List<double>();
		var translationStart = double.NaN;
		Task<bool>? translationTask = null;

		using (view.ObserveAnimationFrames(_ =>
		{
			valuesAtEachFrame.Add((double)view.GetValue(property));
			if (valuesAtEachFrame.Count == framesBeforeTheTranslation)
			{
				translationStart = (double)view.GetValue(property);
				var (targetX, targetY) = property == VisualElement.TranslationYProperty ? (view.TranslationX + translationDistance, translationStart) : (translationStart, view.TranslationY + translationDistance);
				translationTask = view.TranslateToAsync(targetX, targetY, translationLength, Easing.Linear, token);
			}
		}))
		{
			await CreateKeyframeAnimation(keyframeAnimationName, keyframeAnimationLength).Animate(view, token).WaitAsync(waitTimeout, token);
		}

		var wasTranslationInterrupted = await (translationTask ?? throw new InvalidOperationException("No frame started the translation")).WaitAsync(waitTimeout, token);
		wasTranslationInterrupted.Should().BeFalse();
		valuesAtEachFrame.Should().HaveCount(keyframeAnimationOffsets.Count);
		for (var frame = framesBeforeTheTranslation; frame < keyframeAnimationOffsets.Count; frame++)
		{
			valuesAtEachFrame[frame].Should().BeApproximately(translationStart + keyframeAnimationOffsets[frame], precision, $"frame {frame} shows the translation that holds the axis still plus the keyframe animation's offset");
		}

		((double)view.GetValue(property)).Should().BeApproximately(translationStart, precision);
	}, TestContext.Current.CancellationToken);

	// Cancelled mid-hop, the keyframe animation must stop adding its last offset to the frames the translation still writes
	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(TranslatingKeyframeAnimationNames))]
	public Task KeyframeAnimation_CancelledWhileTheTranslationRuns_LeavesTheTranslationToReachItsTarget(string keyframeAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		const int keyframeAnimationFramesBeforeCancelling = 4;
		using var keyframeAnimationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var (targetX, targetY) = (view.TranslationX + translationDistance, view.TranslationY + translationDistance);
		var translation = view.TranslateToAsync(targetX, targetY, longRunLength, Easing.Linear, token);
		await WaitForFramesAsync(view, 2, token);

		var keyframeAnimationFrames = 0;
		using var midRunCancellation = view.ObserveAnimationFrames(_ =>
		{
			if (++keyframeAnimationFrames == keyframeAnimationFramesBeforeCancelling)
			{
				keyframeAnimationTokenSource.Cancel();
			}
		});
		var keyframeAnimationRun = CreateKeyframeAnimation(keyframeAnimationName, 2 * longRunLength).Animate(view, keyframeAnimationTokenSource.Token);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => keyframeAnimationRun.WaitAsync(waitTimeout, token));
		var wasTranslationInterrupted = await translation.WaitAsync(waitTimeout, token);
		wasTranslationInterrupted.Should().BeFalse();
		view.TranslationX.Should().BeApproximately(targetX, precision);
		view.TranslationY.Should().BeApproximately(targetY, precision);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(TranslatingKeyframeAnimationNames))]
	public Task KeyframeAnimation_RetriggeredWhileTheTranslationRuns_LeavesTheTranslationToReachItsTarget(string keyframeAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		const int keyframeAnimationFramesBeforeRetriggering = 4;
		var view = CreateAnimatedViewWithNonDefaultValues();
		var (targetX, targetY) = (view.TranslationX + translationDistance, view.TranslationY + translationDistance);
		var translation = view.TranslateToAsync(targetX, targetY, 2 * longRunLength, Easing.Linear, token);
		await WaitForFramesAsync(view, 2, token);

		var keyframeAnimationFrames = 0;
		Task? retriggeredRun = null;
		using var midRunRetrigger = view.ObserveAnimationFrames(_ =>
		{
			if (++keyframeAnimationFrames == keyframeAnimationFramesBeforeRetriggering)
			{
				retriggeredRun = CreateKeyframeAnimation(keyframeAnimationName, longRunLength).Animate(view, token);
			}
		});
		var firstRun = CreateKeyframeAnimation(keyframeAnimationName, longRunLength).Animate(view, token);

		await firstRun.WaitAsync(waitTimeout, token);
		var wasTranslationInterrupted = await translation.WaitAsync(waitTimeout, token);
		await (retriggeredRun ?? throw new InvalidOperationException("No frame retriggered the keyframe animation")).WaitAsync(waitTimeout, token);
		wasTranslationInterrupted.Should().BeFalse();
		view.TranslationX.Should().BeApproximately(targetX, precision);
		view.TranslationY.Should().BeApproximately(targetY, precision);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(TranslatingKeyframeAnimationNames))]
	public Task AnimationBehavior_TriggeredWhileTranslateToAsyncRuns_StopsTheTranslateToAsync(string keyframeAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var (startX, startY) = (view.TranslationX, view.TranslationY);
		var (targetX, targetY) = (startX + translationDistance, startY + translationDistance);
		var behaviorAnimation = new ObservedAnimation(new FadeAnimation { Opacity = 0.2, Length = shortRunLength });
		var behavior = new AnimationBehavior { AnimationType = behaviorAnimation };
		view.Behaviors.Add(behavior);

		var run = await StartTranslationThenKeyframeAnimationAsync(view, keyframeAnimationName, 10 * longRunLength, 2 * longRunLength, token);
		await WaitForFramesAsync(view, 4, token);
		behavior.AnimateCommand.Execute(token);

		var wasTranslationInterrupted = await run.Translation.WaitAsync(waitTimeout, token);
		await run.KeyframeAnimation.WaitAsync(waitTimeout, token);
		await behaviorAnimation.WaitForEndedAnimationsAsync(1, token);
		var (stoppedX, stoppedY) = (view.TranslationX, view.TranslationY);
		await WaitForTickerFramesAsync(view, 8, token);

		wasTranslationInterrupted.Should().BeTrue();
		stoppedX.Should().BeGreaterThan(startX + precision).And.BeLessThan(targetX - precision);
		stoppedY.Should().BeGreaterThan(startY + precision).And.BeLessThan(targetY - precision);
		view.TranslationX.Should().BeApproximately(stoppedX, precision);
		view.TranslationY.Should().BeApproximately(stoppedY, precision);
	}, TestContext.Current.CancellationToken);

	// The composer reads an external write of an equal value from the boxed value BindableObject stores, because an equal write raises no PropertyChanged
	[Fact]
	public void BindableObject_WriteOfTheCurrentValue_StoresANewBoxWithoutRaisingPropertyChanged()
	{
		var view = new Label { TranslationY = 5 };
		var storedValue = view.GetValue(VisualElement.TranslationYProperty);
		var translationYChanges = 0;
		view.PropertyChanged += (_, e) => translationYChanges += e.PropertyName == nameof(VisualElement.TranslationY) ? 1 : 0;

		view.GetValue(VisualElement.TranslationYProperty).Should().BeSameAs(storedValue, "reading twice returns the one stored box");
		view.TranslationY = 5;

		translationYChanges.Should().Be(0);
		view.GetValue(VisualElement.TranslationYProperty).Should().NotBeSameAs(storedValue);
	}

	static async Task<IReadOnlyList<double>> RecordKeyframeAnimationOffsetsAtEachFrameAsync(string keyframeAnimationName, uint keyframeAnimationLength, BindableProperty property, CancellationToken token)
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalValue = (double)view.GetValue(property);
		var offsets = new List<double>();

		using (view.ObserveAnimationFrames(_ => offsets.Add((double)view.GetValue(property) - originalValue)))
		{
			await CreateKeyframeAnimation(keyframeAnimationName, keyframeAnimationLength).Animate(view, token).WaitAsync(waitTimeout, token);
		}

		return offsets;
	}

	static async Task<(Task KeyframeAnimation, Task<bool> Translation)> StartTranslationThenKeyframeAnimationAsync(Label view, string keyframeAnimationName, uint keyframeAnimationLength, uint translationLength, CancellationToken token, double distance = 30)
	{
		var startingTranslationX = view.TranslationX;
		var translatingTask = WaitForPropertyAsync(view, VisualElement.TranslationXProperty, token, translationX => translationX - startingTranslationX > 5);
		var translation = view.TranslateToAsync(startingTranslationX + translationDistance, view.TranslationY + translationDistance, translationLength, Easing.Linear, token);
		await translatingTask;

		return (CreateKeyframeAnimation(keyframeAnimationName, keyframeAnimationLength, distance).Animate(view, token), translation);
	}

	static BindableProperty GetTranslationProperty(string keyframeAnimationName) => keyframeAnimationName is nameof(BounceAnimation) ? VisualElement.TranslationYProperty : VisualElement.TranslationXProperty;

	static BaseAnimation CreateKeyframeAnimation(string keyframeAnimationName, uint length, double distance = 30) => keyframeAnimationName switch
	{
		nameof(BounceAnimation) => new BounceAnimation { Distance = distance, Length = length },
		nameof(ShakeAnimation) => new ShakeAnimation { Length = length },
		nameof(WobbleAnimation) => new WobbleAnimation { Length = length },
		_ => throw new NotSupportedException(keyframeAnimationName)
	};
}