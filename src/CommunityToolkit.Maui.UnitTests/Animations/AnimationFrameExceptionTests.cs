using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.UnitTests.Mocks;
using FluentAssertions;
using FluentAssertions.Execution;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// The mock ticker catches an exception that escapes a frame and writes it with Trace.WriteLine; MAUI's platform tickers do not catch it, so on a device it crashes the app
public class AnimationFrameExceptionTests : BaseAnimationTest
{
	const double rotationOfTheAnimatedView = 30;

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task TadaAnimation_WhenAPropertyChangedHandlerThrowsWhileTheLastKeyframeReturnsTheScale_FaultsTheReturnedTaskInsteadOfThrowingIntoTheTicker() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalRotation = view.Rotation;
		var grownScale = view.Scale * TadaAnimationDefaults.MaximumScale;
		var exceptionMessage = CreateUniqueExceptionMessage();
		var hasThrown = ThrowOnTheFirstChangeAfterReachingAndGetHasThrown(view, VisualElement.ScaleProperty, grownScale, exceptionMessage);
		using var traceRecorder = new FrameExceptionTraceRecorder(exceptionMessage);

		var runException = await Record.ExceptionAsync(() => new TadaAnimation { Length = functionalTestLength }.Animate(view, token).WaitAsync(waitTimeout, token));

		using var assertionScope = new AssertionScope();
		hasThrown().Should().BeTrue();
		traceRecorder.ExceptionsThatReachedTheTicker.Should().BeEmpty("an exception thrown inside a frame must fault the run's Task, where AnimationBehavior applies ShouldSuppressExceptionsInAnimations");
		runException.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Be(exceptionMessage);
		view.Rotation.Should().BeApproximately(originalRotation, precision, "the properties whose handlers did not throw return to their original values");
		view.AnimationIsRunning(KeyframeAnimationExtensions.AnimationHandle).Should().BeFalse();
	}, TestContext.Current.CancellationToken);

	// The mock ticker's 16 ms frame at 208 ms falls 99.5 % into this run, within 0.001 of the original scale but before the last keyframe's end, as a device frame can
	[Fact(Timeout = (int)TestDuration.Long)]
	public Task TadaAnimation_WhenAPropertyChangedHandlerThrowsOnAFrameJustBeforeTheLast_KeepsThatFramesScaleReturnsTheRotationAndFaultsTheTask() => RunOnSingleThreadAsync(async token =>
	{
		const uint lengthWithAFrameJustBeforeTheLast = 209;
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalScale = view.Scale;
		var originalRotation = view.Rotation;
		var grownScale = originalScale * TadaAnimationDefaults.MaximumScale;
		var exceptionMessage = CreateUniqueExceptionMessage();
		var hasReachedTheGrownScale = false;
		var scaleOfTheThrowingFrame = double.NaN;
		view.PropertyChanged += (_, e) =>
		{
			if (!double.IsNaN(scaleOfTheThrowingFrame) || e.PropertyName != nameof(VisualElement.Scale))
			{
				return;
			}

			if (Math.Abs(view.Scale - grownScale) < precision)
			{
				hasReachedTheGrownScale = true;
			}
			else if (hasReachedTheGrownScale && Math.Abs(view.Scale - originalScale) < precision)
			{
				scaleOfTheThrowingFrame = view.Scale;
				throw new InvalidOperationException(exceptionMessage);
			}
		};
		using var traceRecorder = new FrameExceptionTraceRecorder(exceptionMessage);

		var runException = await Record.ExceptionAsync(() => new TadaAnimation { Length = lengthWithAFrameJustBeforeTheLast }.Animate(view, token).WaitAsync(waitTimeout, token));

		using var assertionScope = new AssertionScope();
		double.IsNaN(scaleOfTheThrowingFrame).Should().BeFalse("the handler must throw on a frame of the last keyframe");
		scaleOfTheThrowingFrame.Should().NotBe(originalScale, "the frame the handler threw on must come before the last keyframe's end");
		traceRecorder.ExceptionsThatReachedTheTicker.Should().BeEmpty();
		runException.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Be(exceptionMessage);
		view.Scale.Should().Be(scaleOfTheThrowingFrame, "MAUI leaves the property whose handler threw unable to change");
		view.Rotation.Should().Be(originalRotation, "the properties whose handlers did not throw return to their original values");
		view.AnimationIsRunning(KeyframeAnimationExtensions.AnimationHandle).Should().BeFalse();
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(ScaleAnimation))]
	[InlineData(nameof(FadeAnimation))]
	[InlineData(nameof(FlipHorizontalAnimation))]
	[InlineData(nameof(FlipVerticalAnimation))]
	[InlineData(nameof(RotateAnimation))]
	public Task ToolkitAnimation_WhenAPropertyChangedHandlerThrowsWhileTheViewReturnsToItsOriginalValue_FaultsTheReturnedTaskInsteadOfThrowingIntoTheTicker(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var (animation, property, valueToReach) = CreateAnimationThatReturnsTheView(animationName);
		var exceptionMessage = CreateUniqueExceptionMessage();
		var hasThrown = ThrowOnTheFirstChangeAfterReachingAndGetHasThrown(view, property, valueToReach, exceptionMessage);
		using var traceRecorder = new FrameExceptionTraceRecorder(exceptionMessage);

		var runException = await Record.ExceptionAsync(() => animation.Animate(view, token).WaitAsync(waitTimeout, token));

		using var assertionScope = new AssertionScope();
		hasThrown().Should().BeTrue();
		traceRecorder.ExceptionsThatReachedTheTicker.Should().BeEmpty("an exception thrown inside a frame must fault the run's Task, where AnimationBehavior applies ShouldSuppressExceptionsInAnimations");
		runException.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Be(exceptionMessage);
		view.AnimationIsRunning(GetMauiHandle(animationName)).Should().BeFalse();
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(ScaleAnimation))]
	[InlineData(nameof(FadeAnimation))]
	[InlineData(nameof(FlipHorizontalAnimation))]
	[InlineData(nameof(FlipVerticalAnimation))]
	[InlineData(nameof(RotateAnimation))]
	public Task ToolkitAnimation_WhenAPropertyChangedHandlerThrowsOnTheFirstChange_FaultsTheReturnedTaskLeavesNoAnimationRunningAndKeepsTheThrowingFramesValue(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var (animation, property, _) = CreateAnimationThatReturnsTheView(animationName);
		var exceptionMessage = CreateUniqueExceptionMessage();
		var valueOfTheThrowingFrame = double.NaN;
		view.PropertyChanged += (_, e) => valueOfTheThrowingFrame = double.IsNaN(valueOfTheThrowingFrame) && e.PropertyName == property.PropertyName ? (double)view.GetValue(property) : valueOfTheThrowingFrame;
		var hasThrown = ThrowOnTheFirstChangeAfterReachingAndGetHasThrown(view, property, double.NaN, exceptionMessage, shouldCountTheValueAlreadyReached: true);
		using var traceRecorder = new FrameExceptionTraceRecorder(exceptionMessage);

		var runException = await Record.ExceptionAsync(() => animation.Animate(view, token).WaitAsync(waitTimeout, token));

		using var assertionScope = new AssertionScope();
		hasThrown().Should().BeTrue();
		traceRecorder.ExceptionsThatReachedTheTicker.Should().BeEmpty();
		runException.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Be(exceptionMessage);
		view.AnimationIsRunning(GetMauiHandle(animationName)).Should().BeFalse();
		((double)view.GetValue(property)).Should().Be(valueOfTheThrowingFrame, "MAUI leaves the property whose handler threw unable to change");
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(ScaleAnimation))]
	[InlineData(nameof(FadeAnimation))]
	[InlineData(nameof(FlipHorizontalAnimation))]
	[InlineData(nameof(FlipVerticalAnimation))]
	[InlineData(nameof(RotateAnimation))]
	public Task ToolkitAnimation_WithSystemAnimationsOff_WhenAPropertyChangedHandlerThrows_FaultsTheTaskLeavesNoAnimationRunningAndLetsTheNextRunEnd(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		view.DisableSystemAnimations();
		var (animation, property, _) = CreateAnimationThatReturnsTheView(animationName);
		var exceptionMessage = CreateUniqueExceptionMessage();
		var hasThrown = ThrowOnTheFirstChangeAfterReachingAndGetHasThrown(view, property, double.NaN, exceptionMessage, shouldCountTheValueAlreadyReached: true);
		using var traceRecorder = new FrameExceptionTraceRecorder(exceptionMessage);

		var runException = await Record.ExceptionAsync(() => animation.Animate(view, token).WaitAsync(waitTimeout, token));
		var nextRunException = await Record.ExceptionAsync(() => CreateAnimationThatReturnsTheView(animationName).Animation.Animate(view, token).WaitAsync(waitTimeout, token));

		using var assertionScope = new AssertionScope();
		hasThrown().Should().BeTrue();
		traceRecorder.ExceptionsThatReachedTheTicker.Should().BeEmpty();
		runException.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Be(exceptionMessage);
		view.AnimationIsRunning(GetMauiHandle(animationName)).Should().BeFalse();
		nextRunException.Should().BeNull("the failed run must not leave a state that breaks the next run");
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task ScaleAnimation_WhenAPropertyChangedHandlerStartsTheAppsScaleToAsyncAndThenThrows_DoesNotAbortTheAppsAnimationAndFaultsTheRun() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var exceptionMessage = CreateUniqueExceptionMessage();
		Task<bool>? appsScaleTask = null;
		view.PropertyChanged += (_, e) =>
		{
			if (appsScaleTask is null && e.PropertyName == nameof(VisualElement.Scale))
			{
				appsScaleTask = view.ScaleToAsync(1.7, 64);
				throw new InvalidOperationException(exceptionMessage);
			}
		};
		using var traceRecorder = new FrameExceptionTraceRecorder(exceptionMessage);

		var runException = await Record.ExceptionAsync(() => new ScaleAnimation { Length = functionalTestLength }.Animate(view, token).WaitAsync(waitTimeout, token));
		var appsScaleWasAborted = await (appsScaleTask ?? throw new InvalidOperationException("The handler did not run")).WaitAsync(waitTimeout, token);

		using var assertionScope = new AssertionScope();
		appsScaleWasAborted.Should().BeFalse("the app's animation got the handle and the toolkit's exception handling must not abort it");
		runException.Should().BeOfType<InvalidOperationException>("the run's Task was still pending when its own write threw, even though the app's animation had just stopped it").Which.Message.Should().Be(exceptionMessage);
		traceRecorder.ExceptionsThatReachedTheTicker.Should().BeEmpty();
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public void AnimationBehavior_WhenAPropertyChangedHandlerThrowsInsideAFrameAndTheOptionIsSet_SuppressesTheExceptionAndReportsItToTheTrace()
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var behavior = new AnimationBehavior { AnimationType = new TadaAnimation { Length = functionalTestLength } };
		view.Behaviors.Add(behavior);
		var exceptionMessage = CreateUniqueExceptionMessage();
		var hasThrown = ThrowOnTheFirstChangeAfterReachingAndGetHasThrown(view, VisualElement.ScaleProperty, view.Scale * TadaAnimationDefaults.MaximumScale, exceptionMessage);
		using var traceRecorder = new FrameExceptionTraceRecorder(exceptionMessage);

		new Options().SetShouldSuppressExceptionsInAnimations(true);
		Exception? escapedException;
		try
		{
			escapedException = Record.Exception(() => UndisposedAsyncContext.Run(() => behavior.AnimateCommand.Execute(TestContext.Current.CancellationToken)));
		}
		finally
		{
			new Options().SetShouldSuppressExceptionsInAnimations(false);
		}

		using var assertionScope = new AssertionScope();
		hasThrown().Should().BeTrue();
		escapedException.Should().BeNull();
		traceRecorder.ExceptionsThatReachedTheTicker.Should().BeEmpty("with the option set, AnimationBehavior must catch the exception; a platform ticker would crash the app");
		traceRecorder.SuppressedExceptionReports.Should().ContainSingle();
	}

	[Fact(Timeout = (int)TestDuration.Long)]
	public void AnimationBehavior_WhenAPropertyChangedHandlerThrowsInsideAFrameAndTheOptionIsOff_ThrowsTheExceptionOutOfTheCommandAndNotIntoTheTicker()
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var behavior = new AnimationBehavior { AnimationType = new TadaAnimation { Length = functionalTestLength } };
		view.Behaviors.Add(behavior);
		var exceptionMessage = CreateUniqueExceptionMessage();
		var hasThrown = ThrowOnTheFirstChangeAfterReachingAndGetHasThrown(view, VisualElement.ScaleProperty, view.Scale * TadaAnimationDefaults.MaximumScale, exceptionMessage);
		using var traceRecorder = new FrameExceptionTraceRecorder(exceptionMessage);

		new Options().SetShouldSuppressExceptionsInAnimations(false);
		var escapedException = Record.Exception(() => UndisposedAsyncContext.Run(() => behavior.AnimateCommand.Execute(TestContext.Current.CancellationToken)));

		using var assertionScope = new AssertionScope();
		hasThrown().Should().BeTrue();
		traceRecorder.ExceptionsThatReachedTheTicker.Should().BeEmpty();
		traceRecorder.SuppressedExceptionReports.Should().BeEmpty();
		escapedException.Should().NotBeNull().And.Match<Exception>(exception => exception.ToString().Contains(exceptionMessage, StringComparison.Ordinal));
	}

	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(WobbleAnimation))]
	[InlineData(nameof(HeartbeatAnimation))]
	public Task KeyframeAnimation_WhenAPropertyChangedHandlerThrowsInsideAFrame_FaultsTheReturnedTaskKeepsTheThrowingFramesValueReturnsTheOtherPropertiesAndLeavesNoAnimationRunning(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var (animation, throwingProperty, otherAnimatedProperties) = CreateKeyframeAnimationWithItsThrowingAndOtherAnimatedProperties(animationName);
		var originalValuesOfTheOtherProperties = otherAnimatedProperties.Select(property => (double)view.GetValue(property)).ToArray();
		var exceptionMessage = CreateUniqueExceptionMessage();
		var valueOfTheThrowingFrame = double.NaN;
		view.PropertyChanged += (_, e) => valueOfTheThrowingFrame = double.IsNaN(valueOfTheThrowingFrame) && e.PropertyName == throwingProperty.PropertyName ? (double)view.GetValue(throwingProperty) : valueOfTheThrowingFrame;
		var hasThrown = ThrowOnTheFirstChangeAfterReachingAndGetHasThrown(view, throwingProperty, (double)view.GetValue(throwingProperty), exceptionMessage, shouldCountTheValueAlreadyReached: true);
		using var traceRecorder = new FrameExceptionTraceRecorder(exceptionMessage);

		var runException = await Record.ExceptionAsync(() => animation.Animate(view, token).WaitAsync(waitTimeout, token));

		using var assertionScope = new AssertionScope();
		hasThrown().Should().BeTrue();
		traceRecorder.ExceptionsThatReachedTheTicker.Should().BeEmpty();
		runException.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Be(exceptionMessage);
		((double)view.GetValue(throwingProperty)).Should().Be(valueOfTheThrowingFrame, "MAUI leaves the property whose handler threw unable to change");
		otherAnimatedProperties.Select(property => (double)view.GetValue(property)).Should().Equal(originalValuesOfTheOtherProperties, (actual, expected) => Math.Abs(actual - expected) < precision, "the properties whose handlers did not throw return to their original values");
		view.AnimationIsRunning(KeyframeAnimationExtensions.AnimationHandle).Should().BeFalse();
	}, TestContext.Current.CancellationToken);

	// With the system's animations off, MAUI plays the last frame and the finished callback inside Commit
	[Fact(Timeout = (int)TestDuration.Long)]
	public Task TadaAnimation_WithSystemAnimationsOff_WhenAPropertyChangedHandlerThrows_FaultsTheTaskAndLeavesNoAnimationRunning() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		view.DisableSystemAnimations();
		var exceptionMessage = CreateUniqueExceptionMessage();
		var hasThrown = ThrowOnTheFirstChangeAfterReachingAndGetHasThrown(view, VisualElement.ScaleProperty, view.Scale, exceptionMessage, shouldCountTheValueAlreadyReached: true);
		using var traceRecorder = new FrameExceptionTraceRecorder(exceptionMessage);

		var runException = await Record.ExceptionAsync(() => new TadaAnimation { Length = functionalTestLength }.Animate(view, token).WaitAsync(waitTimeout, token));

		using var assertionScope = new AssertionScope();
		hasThrown().Should().BeTrue();
		traceRecorder.ExceptionsThatReachedTheTicker.Should().BeEmpty();
		runException.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Be(exceptionMessage);
		view.AnimationIsRunning(KeyframeAnimationExtensions.AnimationHandle).Should().BeFalse("a run that ended must not leave its animation registered under the shared handle");
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task TadaAnimation_AfterARunWithSystemAnimationsOffFailedOnAThrowingHandler_TheNextRunKeepsTheRotationTheAppSetMeanwhile() => RunOnSingleThreadAsync(async token =>
	{
		const double rotationSetByTheApp = 45;
		var view = CreateAnimatedViewWithNonDefaultValues();
		view.DisableSystemAnimations();
		var exceptionMessage = CreateUniqueExceptionMessage();
		ThrowOnTheFirstChangeAfterReachingAndGetHasThrown(view, VisualElement.ScaleProperty, view.Scale, exceptionMessage, shouldCountTheValueAlreadyReached: true);
		using var traceRecorder = new FrameExceptionTraceRecorder(exceptionMessage);
		await Record.ExceptionAsync(() => new TadaAnimation { Length = functionalTestLength }.Animate(view, token).WaitAsync(waitTimeout, token));

		view.Rotation = rotationSetByTheApp;
		await new TadaAnimation { Length = functionalTestLength }.Animate(view, token).WaitAsync(waitTimeout, token);

		view.Rotation.Should().BeApproximately(rotationSetByTheApp, precision, "the failed run must not restore its own original rotation when the next run starts");
	}, TestContext.Current.CancellationToken);

	// Only the translation composer writes outside a batch: it handles BatchCommitted, which VisualElement raises after the batch count returned to 0
	[Fact(Timeout = (int)TestDuration.Long)]
	public Task ShakeAnimation_WhenAPropertyChangedHandlerThrowsOnTheComposersWriteAfterTheAppsTranslateToAsyncFrame_FaultsTheReturnedTaskInsteadOfThrowingIntoTheTicker() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingTranslationX = view.TranslationX;
		var exceptionMessage = CreateUniqueExceptionMessage();
		var hasThrown = false;
		view.PropertyChanged += (_, e) =>
		{
			if (!hasThrown && e.PropertyName == nameof(VisualElement.TranslationX) && !view.Batched)
			{
				hasThrown = true;
				throw new InvalidOperationException(exceptionMessage);
			}
		};
		using var traceRecorder = new FrameExceptionTraceRecorder(exceptionMessage);

		var shakingTask = WaitForPropertyAsync(view, VisualElement.TranslationXProperty, token, translationX => Math.Abs(translationX - startingTranslationX) > precision);
		var shakeRunTask = new ShakeAnimation { Length = 4000 }.Animate(view, token);
		await shakingTask;
		var translationTask = view.TranslateToAsync(startingTranslationX + 100, view.TranslationY, functionalTestLength, Easing.Linear, token);

		var runException = await Record.ExceptionAsync(() => shakeRunTask.WaitAsync(waitTimeout, token));
		await translationTask.WaitAsync(waitTimeout, token);

		using var assertionScope = new AssertionScope();
		hasThrown.Should().BeTrue();
		traceRecorder.ExceptionsThatReachedTheTicker.Should().BeEmpty("the composer's write runs inside the app's TranslateToAsync frame, whose exception reaches MAUI's ticker");
		runException.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Be(exceptionMessage);
	}, TestContext.Current.CancellationToken);

	// How .NET MAUI's own animations, and v17.0.0's FadeAnimation (two awaited FadeToAsync calls), handle the same exception
	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(Microsoft.Maui.Controls.ViewExtensions.FadeToAsync))]
	[InlineData(nameof(Microsoft.Maui.Controls.ViewExtensions.ScaleToAsync))]
	[InlineData(nameof(Microsoft.Maui.Controls.ViewExtensions.RotateYToAsync))]
	public Task MauiAnimation_WhenAPropertyChangedHandlerThrowsInsideAFrame_ThrowsIntoTheTickerCompletesItsTaskAndLeavesThePropertyUnableToChange(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var (property, startValue, targetValue, startAnimation) = CreateMauiAnimation(view, animationName);
		var exceptionMessage = CreateUniqueExceptionMessage();
		var hasThrown = ThrowOnTheFirstChangeAfterReachingAndGetHasThrown(view, property, startValue, exceptionMessage, shouldCountTheValueAlreadyReached: true);
		using var traceRecorder = new FrameExceptionTraceRecorder(exceptionMessage);

		var runTask = startAnimation();
		var runException = await Record.ExceptionAsync(() => runTask.WaitAsync(waitTimeout, token));

		hasThrown().Should().BeTrue();
		traceRecorder.ExceptionsThatReachedTheTicker.Should().ContainSingle("MAUI's frame callback does not catch the handler's exception");
		runException.Should().BeNull("the exception never reaches the Task MAUI returns");
		runTask.Result.Should().BeFalse("the animation keeps ticking after the exception and ends normally");

		var valueLeftByTheThrowingWrite = (double)view.GetValue(property);
		valueLeftByTheThrowingWrite.Should().NotBeApproximately(targetValue, precision, "MAUI's BindableObject queues every later write of the property and never applies it");
		view.SetValue(property, startValue);
		((double)view.GetValue(property)).Should().Be(valueLeftByTheThrowingWrite);
	}, TestContext.Current.CancellationToken);

	static string GetMauiHandle(string animationName) => animationName switch
	{
		nameof(ScaleAnimation) => nameof(Microsoft.Maui.Controls.ViewExtensions.ScaleToAsync),
		nameof(FadeAnimation) => nameof(Microsoft.Maui.Controls.ViewExtensions.FadeToAsync),
		nameof(FlipHorizontalAnimation) => nameof(Microsoft.Maui.Controls.ViewExtensions.RotateYToAsync),
		nameof(FlipVerticalAnimation) => nameof(Microsoft.Maui.Controls.ViewExtensions.RotateXToAsync),
		nameof(RotateAnimation) => nameof(Microsoft.Maui.Controls.ViewExtensions.RotateToAsync),
		_ => throw new ArgumentOutOfRangeException(nameof(animationName), animationName, null)
	};

	static (BaseAnimation Animation, BindableProperty Property, double ValueToReach) CreateAnimationThatReturnsTheView(string animationName) => animationName switch
	{
		nameof(ScaleAnimation) => (new ScaleAnimation { Length = functionalTestLength }, VisualElement.ScaleProperty, ScaleAnimationDefaults.Scale),
		nameof(FadeAnimation) => (new FadeAnimation { Length = functionalTestLength }, VisualElement.OpacityProperty, FadeAnimationDefaults.Opacity),
		nameof(FlipHorizontalAnimation) => (new FlipHorizontalAnimation { Length = functionalTestLength }, VisualElement.RotationYProperty, FlipHorizontalAnimationDefaults.Rotation),
		nameof(FlipVerticalAnimation) => (new FlipVerticalAnimation { Length = functionalTestLength }, VisualElement.RotationXProperty, FlipVerticalAnimationDefaults.Rotation),
		nameof(RotateAnimation) => (new RotateAnimation { Length = functionalTestLength }, VisualElement.RotationProperty, rotationOfTheAnimatedView + RotateAnimationDefaults.Rotation),
		_ => throw new ArgumentOutOfRangeException(nameof(animationName), animationName, null)
	};

	static (BindableProperty Property, double StartValue, double TargetValue, Func<Task<bool>> StartAnimation) CreateMauiAnimation(VisualElement view, string animationName) => animationName switch
	{
		nameof(Microsoft.Maui.Controls.ViewExtensions.FadeToAsync) => (VisualElement.OpacityProperty, view.Opacity, 0.3, () => view.FadeToAsync(0.3, functionalTestLength)),
		nameof(Microsoft.Maui.Controls.ViewExtensions.ScaleToAsync) => (VisualElement.ScaleProperty, view.Scale, 1.2, () => view.ScaleToAsync(1.2, functionalTestLength)),
		nameof(Microsoft.Maui.Controls.ViewExtensions.RotateYToAsync) => (VisualElement.RotationYProperty, view.RotationY, 90, () => view.RotateYToAsync(90, functionalTestLength)),
		_ => throw new ArgumentOutOfRangeException(nameof(animationName), animationName, null)
	};

	static (BaseAnimation Animation, BindableProperty ThrowingProperty, BindableProperty[] OtherAnimatedProperties) CreateKeyframeAnimationWithItsThrowingAndOtherAnimatedProperties(string animationName) => animationName switch
	{
		nameof(WobbleAnimation) => (new WobbleAnimation { Length = functionalTestLength }, VisualElement.RotationProperty, [VisualElement.TranslationXProperty]),
		nameof(HeartbeatAnimation) => (new HeartbeatAnimation { Length = functionalTestLength }, VisualElement.ScaleProperty, []),
		_ => throw new ArgumentOutOfRangeException(nameof(animationName), animationName, null)
	};

	// Trace listeners are process-wide, so the message tells this test's exception apart from those of tests that run at the same time
	static string CreateUniqueExceptionMessage() => string.Create(CultureInfo.InvariantCulture, $"Thrown by a PropertyChanged handler inside a frame ({Guid.NewGuid():N}).");

	// Throws once: MAUI leaves a property whose PropertyChanged handler threw unable to change, so no later write raises the handler again
	static Func<bool> ThrowOnTheFirstChangeAfterReachingAndGetHasThrown(VisualElement view, BindableProperty property, double valueToReach, string exceptionMessage, bool shouldCountTheValueAlreadyReached = false)
	{
		var hasReachedTheValue = shouldCountTheValueAlreadyReached;
		var hasThrown = false;
		view.PropertyChanged += (_, e) =>
		{
			if (hasThrown || e.PropertyName != property.PropertyName)
			{
				return;
			}

			if (!hasReachedTheValue)
			{
				hasReachedTheValue = Math.Abs((double)view.GetValue(property) - valueToReach) < precision;
				return;
			}

			hasThrown = true;
			throw new InvalidOperationException(exceptionMessage);
		};

		return () => hasThrown;
	}

	// The mock ticker reports an exception that escaped a frame with Trace.WriteLine, AnimationBehavior one that it suppressed with Trace.TraceInformation
	sealed class FrameExceptionTraceRecorder : TraceListener
	{
		readonly string exceptionMessage;
		readonly List<string> exceptionsThatReachedTheTicker = [];
		readonly List<string> suppressedExceptionReports = [];

		public FrameExceptionTraceRecorder(string exceptionMessage)
		{
			this.exceptionMessage = exceptionMessage;
			Trace.Listeners.Add(this);
		}

		public IReadOnlyList<string> ExceptionsThatReachedTheTicker
		{
			get
			{
				lock (exceptionsThatReachedTheTicker)
				{
					return [.. exceptionsThatReachedTheTicker];
				}
			}
		}

		public IReadOnlyList<string> SuppressedExceptionReports
		{
			get
			{
				lock (suppressedExceptionReports)
				{
					return [.. suppressedExceptionReports];
				}
			}
		}

		public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? format, params object?[]? args)
		{
			if (format is not null && args is not null)
			{
				RecordIfMatching(suppressedExceptionReports, string.Format(CultureInfo.InvariantCulture, format, args));
			}
		}

		public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? message) =>
			RecordIfMatching(suppressedExceptionReports, message);

		public override void Write(string? message)
		{
		}

		public override void WriteLine(string? message) => RecordIfMatching(exceptionsThatReachedTheTicker, message);

		protected override void Dispose(bool disposing)
		{
			Trace.Listeners.Remove(this);
			base.Dispose(disposing);
		}

		void RecordIfMatching(List<string> messages, string? message)
		{
			if (message?.Contains(exceptionMessage, StringComparison.Ordinal) is true)
			{
				lock (messages)
				{
					messages.Add(message);
				}
			}
		}
	}
}