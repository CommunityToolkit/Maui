using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Microsoft.Maui.Animations;
using Microsoft.Maui.Handlers;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// No run writes a NaN or an infinity (AnimationWriteContract.md P0-e). Android's ticker fires inside Start with no time passed, so .NET MAUI reports the progress
// of a 0 ms animation as 0 / 0, and an app's Easing can return a value that is not finite
public class NonFiniteFrameTests : BaseAnimationTest
{
	public enum Starter
	{
		Direct,
		AnimationBehavior,
	}

	public enum NonFiniteValue
	{
		NaN,
		PositiveInfinity,
		NegativeInfinity,
	}

	public static TheoryData<string, uint, Starter, string> ShortLengthsOnTheRealAnimationManager { get; } = BuildShortLengthsOnTheRealAnimationManager();

	public static TheoryData<string, uint> ShortLengths { get; } = BuildShortLengths();

	public static TheoryData<string, NonFiniteValue, string> NonFiniteEasings { get; } = BuildNonFiniteEasings();

	public static TheoryData<string, string> EveryAnimationWithEveryTickerTiming { get; } = BuildEveryAnimationWithEveryTickerTiming();

	// .NET MAUI's own AnimationManager, which measures the time between frames with the system clock, as on a device
	[Theory]
	[MemberData(nameof(ShortLengthsOnTheRealAnimationManager))]
	public void Animate_WithAShortLengthOnTheRealAnimationManager_NeverShowsANonFiniteValueAndEndsAtTheOriginalValues(string animationName, uint length, Starter starter, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		using var rig = new RealAnimationManagerRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var originalValues = MatrixValues.AnimatableProperties.ToDictionary(property => property, rig.GetValue);
		var nonFiniteValues = RecordTheNonFiniteValues(rig.View);
		var created = MatrixAnimations.Create(animation);
		created.Length = length;
		Task? runTask = null;

		if (starter is Starter.Direct)
		{
			runTask = created.Animate(rig.View, TestContext.Current.CancellationToken);
		}
		else
		{
			var behavior = new AnimationBehavior { AnimationType = new MatrixBehaviorAnimation((view, token) => runTask = created.Animate(view, token)) };
			rig.View.Behaviors.Add(behavior);
			behavior.AnimateCommand.Execute(TestContext.Current.CancellationToken);
		}

		rig.PumpUntil(() => runTask?.IsCompleted is true && !rig.Ticker.IsRunning);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation}, Length {length}, {starter}: non-finite PropertyChanged values [{string.Join(", ", nonFiniteValues)}]; {string.Join("; ", MatrixAnimations.GetAnimatedProperties(animation).Select(rig.DescribeSync))}; {runTask?.Status}");
		Assert.Empty(rig.EscapedExceptions);
		Assert.Equal(TaskStatus.RanToCompletion, runTask?.Status);
		Assert.True(nonFiniteValues.Count is 0, description);
		AssertAtTheOriginalValuesInSync(MatrixAnimations.GetAnimatedProperties(animation), originalValues, rig.GetValue, rig.IsInSync, description);
	}

	// The same rows on the mock ticker, whose frame inside Start sees no time pass as Android's does, so 0 / 0 comes every time
	[Theory]
	[MemberData(nameof(ShortLengths))]
	public void Animate_WithAShortLengthOnATickerWhoseFrameInsideStartSeesNoTimePass_NeverShowsANonFiniteValueAndPlaysItsLastFrame(string animationName, uint length)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		using var rig = new ManualFrameRig(TickerTiming.TickerRestartsInsideStart, doesTheFrameInsideStartSeeNoTimePass: true);
		var originalValues = MatrixValues.AnimatableProperties.ToDictionary(property => property, rig.GetValue);
		var nonFiniteValues = RecordTheNonFiniteValues(rig.View);
		var primaryProperty = MatrixAnimations.GetPrimaryProperty(animation);
		var shownValues = RecordTheShownValues(rig.View, primaryProperty);
		var created = MatrixAnimations.Create(animation);
		created.Length = length;

		var runTask = created.Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation}, Length {length}: non-finite PropertyChanged values [{string.Join(", ", nonFiniteValues)}], {primaryProperty.PropertyName} showed [{string.Join(", ", shownValues)}]; {string.Join("; ", MatrixAnimations.GetAnimatedProperties(animation).Select(rig.DescribeSync))}; {runTask.Status}");
		Assert.Empty(rig.EscapedExceptions);
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);
		Assert.True(nonFiniteValues.Count is 0, description);
		AssertAtTheOriginalValuesInSync(MatrixAnimations.GetAnimatedProperties(animation), originalValues, rig.GetValue, rig.IsInSync, description);

		// A frame that .NET MAUI reports as NaN progress is not its last frame, which still plays: the Fade, Scale or Rotate runs reach their target first,
		// as .NET MAUI's own FadeToAsync does, up to the round-off of start + (target - start) * 1 (AnimationWriteContract.md P2-defined)
		if (GetTargetOfTheFirstHalf(created, originalValues[primaryProperty]) is double target)
		{
			Assert.True(shownValues.Exists(shownValue => Math.Abs(shownValue - target) <= 1e-9), FormattableString.Invariant($"the run never showed its target {target}: ") + description);
		}
	}

	[Theory]
	[MemberData(nameof(NonFiniteEasings))]
	public void Animate_WithAnEasingThatReturnsANonFiniteValueOnce_NeverShowsANonFiniteValueAndEndsAtTheOriginalValues(string animationName, NonFiniteValue nonFiniteValue, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var originalValues = MatrixValues.AnimatableProperties.ToDictionary(property => property, rig.GetValue);
		var nonFiniteValues = RecordTheNonFiniteValues(rig.View);
		var created = MatrixAnimations.Create(animation);
		var hasReturnedTheNonFiniteValue = false;
		created.Easing = new Easing(progress =>
		{
			if (!hasReturnedTheNonFiniteValue && progress > 0.3)
			{
				hasReturnedTheNonFiniteValue = true;

				return nonFiniteValue switch
				{
					NonFiniteValue.NaN => double.NaN,
					NonFiniteValue.PositiveInfinity => double.PositiveInfinity,
					_ => double.NegativeInfinity
				};
			}

			return progress;
		});

		var runTask = created.Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation}, Easing returned {nonFiniteValue} once ({hasReturnedTheNonFiniteValue}): non-finite PropertyChanged values [{string.Join(", ", nonFiniteValues)}]; {string.Join("; ", MatrixAnimations.GetAnimatedProperties(animation).Select(rig.DescribeSync))}; {runTask.Status}");
		Assert.True(hasReturnedTheNonFiniteValue, description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);
		Assert.True(nonFiniteValues.Count is 0, description);
		AssertAtTheOriginalValuesInSync(MatrixAnimations.GetAnimatedProperties(animation), originalValues, rig.GetValue, rig.IsInSync, description);
	}

	// The frame at progress 1 still ends the run's frames, as a finite last frame does, and the run returns the view itself
	[Theory]
	[MemberData(nameof(EveryAnimationWithEveryTickerTiming))]
	public void Animate_WithAnEasingThatReturnsNaNAtTheEnd_NeverShowsANonFiniteValueAndEndsAtTheOriginalValues(string animationName, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var originalValues = MatrixValues.AnimatableProperties.ToDictionary(property => property, rig.GetValue);
		var nonFiniteValues = RecordTheNonFiniteValues(rig.View);
		var created = MatrixAnimations.Create(animation);
		created.Easing = new Easing(progress => progress >= 1 ? double.NaN : progress);

		var runTask = created.Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation}: non-finite PropertyChanged values [{string.Join(", ", nonFiniteValues)}]; {string.Join("; ", MatrixAnimations.GetAnimatedProperties(animation).Select(rig.DescribeSync))}; {runTask.Status}");
		Assert.Empty(rig.EscapedExceptions);
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);
		Assert.True(nonFiniteValues.Count is 0, description);
		AssertAtTheOriginalValuesInSync(MatrixAnimations.GetAnimatedProperties(animation), originalValues, rig.GetValue, rig.IsInSync, description);
	}

	static double? GetTargetOfTheFirstHalf(BaseAnimation animation, double originalValue) => animation switch
	{
		FadeAnimation fade => fade.Opacity,
		ScaleAnimation scale => scale.Scale,
		FlipHorizontalAnimation flip => flip.Rotation,
		FlipVerticalAnimation flip => flip.Rotation,
		RotateAnimation rotate => originalValue + rotate.Rotation,
		_ => null
	};

	static void AssertAtTheOriginalValuesInSync(IEnumerable<BindableProperty> animatedProperties, IReadOnlyDictionary<BindableProperty, double> originalValues, Func<BindableProperty, double> getValue, Func<BindableProperty, bool> isInSync, string description)
	{
		foreach (var property in animatedProperties)
		{
			Assert.True(getValue(property).Equals(originalValues[property]), FormattableString.Invariant($"{property.PropertyName} ends at {getValue(property)}, expected {originalValues[property]}: ") + description);
			Assert.True(isInSync(property), description);
		}
	}

	static List<string> RecordTheNonFiniteValues(VisualElement view)
	{
		var nonFiniteValues = new List<string>();
		view.PropertyChanged += (_, e) =>
		{
			if (MatrixValues.AnimatableProperties.FirstOrDefault(property => property.PropertyName == e.PropertyName) is BindableProperty changed && !double.IsFinite((double)view.GetValue(changed)))
			{
				nonFiniteValues.Add(FormattableString.Invariant($"{changed.PropertyName}={(double)view.GetValue(changed)}"));
			}
		};

		return nonFiniteValues;
	}

	static List<double> RecordTheShownValues(VisualElement view, BindableProperty property)
	{
		var shownValues = new List<double>();
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == property.PropertyName)
			{
				shownValues.Add((double)view.GetValue(property));
			}
		};

		return shownValues;
	}

	static TheoryData<string, uint, Starter, string> BuildShortLengthsOnTheRealAnimationManager()
	{
		var rows = new TheoryData<string, uint, Starter, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var length in new uint[] { 0, 1 })
			{
				foreach (var starter in Enum.GetValues<Starter>())
				{
					foreach (var timing in Enum.GetValues<TickerTiming>())
					{
						rows.Add(animation.ToString(), length, starter, timing.ToString());
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, uint> BuildShortLengths()
	{
		var rows = new TheoryData<string, uint>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var length in new uint[] { 0, 1 })
			{
				rows.Add(animation.ToString(), length);
			}
		}

		return rows;
	}

	static TheoryData<string, NonFiniteValue, string> BuildNonFiniteEasings()
	{
		var rows = new TheoryData<string, NonFiniteValue, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var nonFiniteValue in Enum.GetValues<NonFiniteValue>())
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(animation.ToString(), nonFiniteValue, timing.ToString());
				}
			}
		}

		return rows;
	}

	static TheoryData<string, string> BuildEveryAnimationWithEveryTickerTiming()
	{
		var rows = new TheoryData<string, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var timing in Enum.GetValues<TickerTiming>())
			{
				rows.Add(animation.ToString(), timing.ToString());
			}
		}

		return rows;
	}

	// MAUI's own AnimationManager with the matrix's manual ticker: it reads the system clock in Start and in every frame, so the frame that Android's ticker fires
	// inside Start sees no time pass. Frames wait one frame's time on the clock between them
	internal sealed class RealAnimationManagerRig : IDisposable
	{
		const int frameMilliseconds = 17;
		const int maximumFrames = 400;

		readonly SynchronizationContext? previousContext = SynchronizationContext.Current;
		readonly ManualFrameLoop loop = new();
		readonly PlatformViewRecorder platformView = new();
		readonly Dictionary<string, double> lastNotifiedValues = new(StringComparer.Ordinal);

		public RealAnimationManagerRig(TickerTiming timing)
		{
			SynchronizationContext.SetSynchronizationContext(loop);
			Ticker = new ManualFrameTicker(timing is TickerTiming.TickerRestartsInsideStart);
			View.Handler = new RealAnimationManagerHandler(platformView.Mapper, new RealAnimationManagerContext(new AnimationManager(Ticker)));

			foreach (var property in MatrixValues.AnimatableProperties)
			{
				View.SetValue(property, MatrixValues.GetLocalStartValue(property));
				lastNotifiedValues[property.PropertyName] = (double)View.GetValue(property);
			}

			View.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName is string propertyName && lastNotifiedValues.ContainsKey(propertyName))
				{
					lastNotifiedValues[propertyName] = (double)View.GetValue(MatrixValues.AnimatableProperties.First(property => property.PropertyName == propertyName));
				}
			};
		}

		public Label View { get; } = new();

		public ManualFrameTicker Ticker { get; }

		public IEnumerable<Exception> EscapedExceptions => Ticker.EscapedExceptions.Concat(loop.EscapedExceptions);

		public double GetValue(BindableProperty property) => (double)View.GetValue(property);

		public bool IsInSync(BindableProperty property) => GetValue(property).Equals(platformView.GetPlatformValue(property)) && GetValue(property).Equals(lastNotifiedValues[property.PropertyName]);

		public string DescribeSync(BindableProperty property) =>
			FormattableString.Invariant($"{property.PropertyName}: view {GetValue(property)}, platform view {platformView.GetPlatformValue(property)}, last PropertyChanged {lastNotifiedValues[property.PropertyName]}");

		public void PumpUntil(Func<bool> isDone)
		{
			for (var frame = 0; frame < maximumFrames; frame++)
			{
				RunPostedWork();

				if (isDone())
				{
					return;
				}

				if (Ticker.IsRunning)
				{
					FireFrameAfterAFramesTime();
				}
				else if (!loop.HasPostedWork)
				{
					throw new InvalidOperationException("No frame or continuation is left to run, but the awaited condition never came true");
				}
			}

			throw new InvalidOperationException(FormattableString.Invariant($"The awaited condition did not come true within {maximumFrames} frames"));
		}

		// A run that kept going after its Task ended would still move the view in these frames
		public void PumpQuietFrames()
		{
			for (var frame = 0; frame < 4; frame++)
			{
				RunPostedWork();

				if (Ticker.IsRunning)
				{
					FireFrameAfterAFramesTime();
				}
			}

			RunPostedWork();
		}

		public void Dispose() => SynchronizationContext.SetSynchronizationContext(previousContext);

		void RunPostedWork() => loop.RunPostedWork(static () => { });

		void FireFrameAfterAFramesTime()
		{
			Thread.Sleep(frameMilliseconds);
			Ticker.FireFrame();
		}
	}

	sealed class RealAnimationManagerHandler : ViewHandler<IView, object>
	{
		public RealAnimationManagerHandler(IPropertyMapper mapper, IMauiContext context) : base(mapper) => SetMauiContext(context);

		protected override object CreatePlatformView() => new();
	}

	sealed class RealAnimationManagerContext(IAnimationManager animationManager) : IMauiContext, IServiceProvider
	{
		readonly MockDispatcher dispatcher = new();

		public IServiceProvider Services => this;

		IMauiHandlersFactory IMauiContext.Handlers => throw new NotSupportedException();

		public object? GetService(Type serviceType) =>
			serviceType == typeof(IAnimationManager) ? animationManager
			: serviceType == typeof(IDispatcher) ? dispatcher
			: null;
	}
}