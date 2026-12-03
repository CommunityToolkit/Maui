using System.ComponentModel;
using CommunityToolkit.Maui.UnitTests.Mocks;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// Plays a view's animations frame by frame on the test's thread, with either ticker timing of the matrix, and records what the platform view and PropertyChanged saw
sealed class ManualFrameRig : IDisposable
{
	const int maximumFrames = 1500;
	const int quietFrameCount = 6;

	readonly SynchronizationContext? previousContext = SynchronizationContext.Current;
	readonly ManualFrameLoop loop = new();
	readonly PlatformViewRecorder platformView = new();
	readonly Dictionary<string, double> lastNotifiedValues = new(StringComparer.Ordinal);

	public ManualFrameRig(TickerTiming timing, bool shouldStartFromLocalValues = true, bool doesTheFrameInsideStartSeeNoTimePass = false)
	{
		SynchronizationContext.SetSynchronizationContext(loop);
		Ticker = new ManualFrameTicker(timing is TickerTiming.TickerRestartsInsideStart, doesTheFrameInsideStartSeeNoTimePass);
		View.EnableAnimationsWithTicker(Ticker, platformView.Mapper);

		foreach (var property in MatrixValues.AnimatableProperties)
		{
			if (shouldStartFromLocalValues)
			{
				View.SetValue(property, MatrixValues.GetLocalStartValue(property));
			}

			lastNotifiedValues[property.PropertyName] = (double)View.GetValue(property);
		}

		View.PropertyChanged += RecordNotification;
	}

	public Label View { get; } = new();

	public ManualFrameTicker Ticker { get; }

	public bool IsFiringAFrame => Ticker.FiringDepth > 0;

	public int FrameCount => Ticker.FireCount;

	public IEnumerable<Exception> EscapedExceptions => Ticker.EscapedExceptions.Concat(loop.EscapedExceptions);

	public double GetValue(BindableProperty property) => (double)View.GetValue(property);

	public double GetPlatformValue(BindableProperty property) => platformView.GetPlatformValue(property);

	public double GetLastNotifiedValue(BindableProperty property) => lastNotifiedValues[property.PropertyName];

	public bool IsInSync(BindableProperty property) => GetValue(property) == GetPlatformValue(property) && GetValue(property) == GetLastNotifiedValue(property);

	public string DescribeSync(BindableProperty property) =>
		FormattableString.Invariant($"{property.PropertyName}: view {GetValue(property)}, platform view {GetPlatformValue(property)}, last PropertyChanged {GetLastNotifiedValue(property)}");

	public void RunPostedWork() => loop.RunPostedWork(static () => { });

	public void FireFrame()
	{
		Ticker.FireFrame();
		RunPostedWork();
	}

	// Every continuation posted between two frames runs before the next frame, as on a UI thread
	public void PumpUntil(Func<bool> isDone, Action? actBetweenFrames = null)
	{
		for (var frame = 0; frame < maximumFrames; frame++)
		{
			RunPostedWork();
			actBetweenFrames?.Invoke();
			RunPostedWork();

			if (isDone())
			{
				return;
			}

			if (Ticker.IsRunning)
			{
				Ticker.FireFrame();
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
		for (var frame = 0; frame < quietFrameCount; frame++)
		{
			RunPostedWork();

			if (Ticker.IsRunning)
			{
				Ticker.FireFrame();
			}
		}

		RunPostedWork();
	}

	public void Dispose() => SynchronizationContext.SetSynchronizationContext(previousContext);

	void RecordNotification(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName is string propertyName && lastNotifiedValues.ContainsKey(propertyName))
		{
			lastNotifiedValues[propertyName] = (double)View.GetValue(MatrixValues.AnimatableProperties.First(property => property.PropertyName == propertyName));
		}
	}
}