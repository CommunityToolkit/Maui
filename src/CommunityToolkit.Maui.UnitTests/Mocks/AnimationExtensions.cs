using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Maui.Animations;
using Microsoft.Maui.Handlers;
using Animation = Microsoft.Maui.Animations.Animation;

namespace CommunityToolkit.Maui.UnitTests.Mocks;

// Android's ticker fires a frame inside Start, right after .NET MAUI's AnimationManager read the clock, so that frame advances the animations by no time at all
interface ITickerThatMeasuresItsFrames
{
	int MillisecondsSinceTheLastFrame { get; }
}

static class AnimationExtensions
{
	public static void EnableAnimations(this IView view) => MockAnimationHandler.Prepare(view);

	// The test fires the ticker itself, so frames run only when it says, and the mapper sees every value .NET MAUI hands to the platform view
	public static void EnableAnimationsWithTicker(this IView view, ITicker ticker, IPropertyMapper platformViewMapper) => MockAnimationHandler.Prepare(view, ticker, platformViewMapper);

	// What MAUI's ticker reports when the system's animations are off (iOS Reduce Motion, Android's "Remove animations"): every animation jumps to its end
	public static void DisableSystemAnimations(this IView view) =>
		(view.Handler as MockAnimationHandler ?? throw new InvalidOperationException($"Call {nameof(EnableAnimations)} first")).DisableSystemAnimations();

	public static long GetElapsedAnimationMilliseconds(this IView view) =>
		view.Handler is MockAnimationHandler handler ? handler.ElapsedAnimationMilliseconds : throw new InvalidOperationException($"Call {nameof(EnableAnimations)} first");

	// Counts the animations the ticker still advances, including one that no animation handle owns any more
	public static int GetTickingAnimationCount(this IView view) =>
		view.Handler is MockAnimationHandler handler ? handler.TickingAnimationCount : throw new InvalidOperationException($"Call {nameof(EnableAnimations)} first");

	// Reports the mock clock once per ticker frame, after every animation has been ticked, so a test sees values that held still as well as values that changed
	public static IDisposable ObserveAnimationFrames(this IView view, Action<long> handleFrame) =>
		view.Handler is MockAnimationHandler handler ? handler.ObserveFrames(handleFrame) : throw new InvalidOperationException($"Call {nameof(EnableAnimations)} first");

	// Paces the frames of every mock ticker on one thread that spins on the Stopwatch: slow CI runners and macOS background QoS coalesce
	// every timed wait (Task.Delay, Thread.Sleep, a wait with a timeout), which stretched each 16 ms frame to 75-115 ms
	static class FramePacer
	{
		static readonly object gate = new();
		static readonly List<WaitingFrame> waitingFrames = [];
		static Thread? pacingThread;

		public static Task WaitForNextFrameAsync(TimeSpan frameLength, CancellationToken token)
		{
			var frame = new WaitingFrame(Stopwatch.GetTimestamp() + (long)(frameLength.TotalSeconds * Stopwatch.Frequency), token);

			lock (gate)
			{
				waitingFrames.Add(frame);

				if (pacingThread is null)
				{
					pacingThread = new Thread(PaceFrames) { IsBackground = true, Name = nameof(FramePacer) };
					pacingThread.Start();
				}

				Monitor.Pulse(gate);
			}

			return frame.Task;
		}

		static void PaceFrames()
		{
			while (true)
			{
				long nextDueTimestamp;

				lock (gate)
				{
					// Untimed, so no timer coalescing: the next waiting frame pulses the gate
					while (waitingFrames.Count is 0)
					{
						Monitor.Wait(gate);
					}

					var now = Stopwatch.GetTimestamp();
					waitingFrames.RemoveAll(frame => frame.TryFinishWaiting(now));
					nextDueTimestamp = waitingFrames.Count is 0 ? now : waitingFrames.Min(frame => frame.DueTimestamp);
				}

				while (Stopwatch.GetTimestamp() < nextDueTimestamp)
				{
					Thread.Yield();
				}
			}
		}

		sealed class WaitingFrame
		{
			// Continuations run on the ticker's own SynchronizationContext or the thread pool, never on the pacing thread, which keeps the frames of other tickers on time
			readonly TaskCompletionSource startedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
			readonly CancellationTokenRegistration cancellationRegistration;

			public WaitingFrame(long dueTimestamp, CancellationToken token)
			{
				DueTimestamp = dueTimestamp;
				cancellationRegistration = token.Register(() => startedSource.TrySetCanceled(token));
			}

			public long DueTimestamp { get; }

			public Task Task => startedSource.Task;

			public bool TryFinishWaiting(long now)
			{
				if (startedSource.Task.IsCompleted)
				{
					cancellationRegistration.Dispose();
					return true;
				}

				if (now < DueTimestamp)
				{
					return false;
				}

				cancellationRegistration.Dispose();
				startedSource.TrySetResult();
				return true;
			}
		}
	}

	// Inspired by Microsoft.Maui.Controls.Core.UnitTests.AnimationReadyHandler
	sealed class MockAnimationHandler : ViewHandler<IView, object>
	{
		const int millisecondTickIncrement = 16;

		readonly TestAnimationManager animationManager;

		MockAnimationHandler(TestAnimationManager animationManager, IDispatcherProvider dispatcherProvider, IPropertyMapper mapper) : base(mapper)
		{
			this.animationManager = animationManager;
			SetMauiContext(new AnimationEnabledMauiContext(animationManager, dispatcherProvider));
		}

		MockAnimationHandler() : this(new TestAnimationManager(new AsyncTicker()), new MockDispatcherProvider(), new PropertyMapper<IView>())
		{
		}

		// The ticker advances animations a fixed 16 ms per tick however long a tick really takes, so this clock does not depend on the speed of the machine
		public long ElapsedAnimationMilliseconds => animationManager.ElapsedMilliseconds;

		public int TickingAnimationCount => animationManager.TickingAnimationCount;

		public static T Prepare<T>(T view) where T : IView
		{
			view.Handler = new MockAnimationHandler();

			return view;
		}

		public static T Prepare<T>(T view, ITicker ticker, IPropertyMapper mapper) where T : IView
		{
			view.Handler = new MockAnimationHandler(new TestAnimationManager(ticker), new MockDispatcherProvider(), mapper);

			return view;
		}

		public IDisposable ObserveFrames(Action<long> handleFrame) => animationManager.ObserveFrames(handleFrame);

		public void DisableSystemAnimations() => ((AsyncTicker)animationManager.Ticker).DisableSystemAnimations();

		protected override object CreatePlatformView() => new();

		class AnimationEnabledMauiContext(IAnimationManager manager, IDispatcherProvider dispatcherProvider) : IMauiContext, IServiceProvider
		{
			public IServiceProvider Services => this;

			public IAnimationManager AnimationManager { get; } = manager;

			public IDispatcherProvider DispatcherProvider { get; } = dispatcherProvider;

			IMauiHandlersFactory IMauiContext.Handlers => throw new NotSupportedException();

			public object? GetService(Type serviceType)
			{
				if (serviceType == typeof(IAnimationManager))
				{
					return AnimationManager;
				}
				else if (serviceType == typeof(IDispatcher))
				{
					return DispatcherProvider.GetForCurrentThread() ?? throw new NullReferenceException();
				}

				return null;
			}
		}

		sealed class AsyncTicker : Ticker, IDisposable
		{
			CancellationTokenSource? cancellationTokenSource;
			bool isRunning;

			// Base Ticker.IsRunning reports on a private Timer this mock's Start never creates, so it stays false;
			// starting an animation (`Tweener.Start`) then launches a second Fire loop per animation segment and ticks run at double speed.
			public override bool IsRunning => isRunning;

			public void DisableSystemAnimations() => SystemEnabled = false;

			public override async void Start()
			{
				if (IsRunning)
				{
					return;
				}

				isRunning = true;

				// The loop keeps its own token even if Stop+Start replaces the field mid-Fire, so the
				// dying loop can never be resurrected by the successor loop's token.
				var cancellationTokenSource = this.cancellationTokenSource = new();

				try
				{
					while (!cancellationTokenSource.IsCancellationRequested)
					{
						try
						{
							Fire?.Invoke();
						}
						catch (Exception e)
						{
							Trace.WriteLine(e);
						}

						if (cancellationTokenSource.IsCancellationRequested)
						{
							break;
						}

						try
						{
							await FramePacer.WaitForNextFrameAsync(TimeSpan.FromMilliseconds(millisecondTickIncrement), cancellationTokenSource.Token);
						}
						catch (TaskCanceledException)
						{
							break;
						}
					}
				}
				finally
				{
					// Starting an animation (`Tweener.Start`) inside Fire may already have handed off to a fresh loop;
					// don't clear the flag that loop owns.
					if (ReferenceEquals(this.cancellationTokenSource, cancellationTokenSource))
					{
						isRunning = false;
					}
				}
			}

			// Clear the flag before cancelling: the next segment's animation start (`Tweener.Start`) often runs inline inside
			// Fire (via the finished callback), and must see the loop as dead so it launches a new one.
			public override void Stop()
			{
				isRunning = false;
				cancellationTokenSource?.Cancel();
			}

			public void Dispose()
			{
				cancellationTokenSource?.Dispose();
				cancellationTokenSource = null;
			}
		}

		class TestAnimationManager : IAnimationManager
		{
			readonly List<Microsoft.Maui.Animations.Animation> animations = [];

			readonly List<Action<long>> frameObservers = [];

			public TestAnimationManager(ITicker ticker)
			{
				Ticker = ticker;
				Ticker.Fire = OnFire;
			}

			public long ElapsedMilliseconds { get; private set; }

			public int TickingAnimationCount => animations.Count(animation => !animation.HasFinished);

			public double SpeedModifier { get; set; } = 1;

			public bool AutoStartTicker { get; set; } = false;

			public ITicker Ticker { get; }

			public void Add(Microsoft.Maui.Animations.Animation animation)
			{
				animations.Add(animation);
				if (AutoStartTicker && !Ticker.IsRunning)
				{
					Ticker.Start();
				}
			}

			public void Remove(Microsoft.Maui.Animations.Animation animation)
			{
				animations.Remove(animation);
				if (!animations.Any())
				{
					Ticker.Stop();
				}
			}

			public IDisposable ObserveFrames(Action<long> handleFrame)
			{
				frameObservers.Add(handleFrame);

				return new FrameObservation(() => frameObservers.Remove(handleFrame));
			}

			void OnFire()
			{
				var hasTicked = false;
				var millisecondsOfThisTick = Ticker is ITickerThatMeasuresItsFrames measuredTicker ? measuredTicker.MillisecondsSinceTheLastFrame : millisecondTickIncrement;
				var animationsList = this.animations.ToList();
				animationsList.ForEach(AnimationTick);

				if (hasTicked)
				{
					frameObservers.ToList().ForEach(observer => observer(ElapsedMilliseconds));
				}

				if (this.animations.Count <= 0)
				{
					Ticker.Stop();
				}

				void AnimationTick(Microsoft.Maui.Animations.Animation animation)
				{
					if (animation.HasFinished)
					{
						this.animations.Remove(animation);
						animation.RemoveFromParent();
						return;
					}

					// Counted before the tick: an animation that ends on it can resume its awaiter synchronously, which reads this clock
					if (!hasTicked)
					{
						hasTicked = true;
						ElapsedMilliseconds += millisecondsOfThisTick;
					}

					animation.Tick(millisecondsOfThisTick);
					if (animation.HasFinished)
					{
						this.animations.Remove(animation);
						animation.RemoveFromParent();
					}
				}
			}
		}
	}

	sealed class FrameObservation(Action stopObserving) : IDisposable
	{
		public void Dispose() => stopObserving();
	}
}