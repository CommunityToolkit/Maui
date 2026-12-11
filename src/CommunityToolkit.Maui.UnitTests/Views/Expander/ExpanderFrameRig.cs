using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Animations;
using CommunityToolkit.Maui.UnitTests.Mocks;

namespace CommunityToolkit.Maui.UnitTests.Views;

// Plays the animations of an Expander's Grid frame by frame on the test's thread, and records what the Grid showed each time its fraction changed
sealed class ExpanderFrameRig : IDisposable
{
	public const double HeaderHeight = 30;
	public const double ContentHeight = 120;
	public const double Width = 300;
	public const uint AnimationLength = 160;

	const int maximumFrames = 1500;
	const int quietFrameCount = 6;

	readonly SynchronizationContext? previousContext = SynchronizationContext.Current;
	readonly ManualFrameLoop loop = new();

	public ExpanderFrameRig(TickerTiming timing, bool isExpanded = false, bool shouldAttachTheBehavior = true, bool isLaidOut = true)
	{
		SynchronizationContext.SetSynchronizationContext(loop);
		Ticker = new ManualFrameTicker(timing is TickerTiming.TickerRestartsInsideStart);
		Header = new FixedHeightView(HeaderHeight);
		Content = new FixedHeightView(ContentHeight);
		Expander = new Maui.Views.Expander { IsExpanded = isExpanded, Header = Header, Content = Content };

		if (shouldAttachTheBehavior)
		{
			Behavior = new ExpanderAnimationBehavior { ExpandingLength = AnimationLength, CollapsingLength = AnimationLength };
			Expander.Behaviors.Add(Behavior);
		}

		ContentGrid.EnableAnimationsWithTicker(Ticker, new PropertyMapper<IView>());
		if (isLaidOut)
		{
			((IView)ContentGrid).Arrange(new Rect(0, 0, Width, HeaderHeight));
		}

		ContentGrid.PropertyChanged += RecordFrame;
	}

	public Maui.Views.Expander Expander { get; }

	public ExpanderAnimationBehavior? Behavior { get; }

	public FixedHeightView Header { get; }

	public FixedHeightView Content { get; }

	public ManualFrameTicker Ticker { get; }

	public Maui.Views.Expander.ExpanderLayout ContentGrid => Expander.ContentGrid;

	public List<FrameOfTheGrid> Frames { get; } = [];

	public int FractionChangeCount { get; private set; }

	public IEnumerable<Exception> EscapedExceptions => Ticker.EscapedExceptions.Concat(loop.EscapedExceptions);

	public double MeasureHeight() => ((ICrossPlatformLayout)ContentGrid).CrossPlatformMeasure(Width, double.PositiveInfinity).Height;

	public void Tap() => Expander.HandleHeaderTap(new TappedEventArgs(Header));

	public void RunPostedWork() => loop.RunPostedWork(static () => { });

	public bool HasPostedWork() => loop.HasPostedWork;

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
				Ticker.FireFrame();
			}
			else if (!loop.HasPostedWork)
			{
				throw new InvalidOperationException("No frame or continuation is left to run, but the awaited condition never came true");
			}
		}

		throw new InvalidOperationException(FormattableString.Invariant($"The awaited condition did not come true within {maximumFrames} frames"));
	}

	public void PumpUntilTheTransitionEnds() => PumpUntil(() => !ContentGrid.IsInTransition);

	public void PumpFrames(int count)
	{
		var framesToFire = Ticker.FireCount + count;
		PumpUntil(() => Ticker.FireCount >= framesToFire || !ContentGrid.IsInTransition);
	}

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

	void RecordFrame(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
	{
		if (e.PropertyName != nameof(Maui.Views.Expander.ExpanderLayout.ShownContentFraction))
		{
			return;
		}

		FractionChangeCount++;

		// The change that clears the fraction at the end of a transition is not a frame
		if (ContentGrid.IsInTransition)
		{
			Frames.Add(new FrameOfTheGrid(ContentGrid.ShownContentFraction, MeasureHeight(), Content.IsVisible, ContentGrid.IsClippedToBounds, ContentGrid.VerticalOptions));
		}
	}
}

sealed record FrameOfTheGrid(double Fraction, double Height, bool IsContentVisible, bool IsClipped, LayoutOptions VerticalOptions);
