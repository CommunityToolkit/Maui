using System.Diagnostics;
using CommunityToolkit.Maui.Core;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class FrameAnalysisCameraScenarioTests : BaseTest
{
	[Theory]
	[InlineData(CameraFrameFormat.Unknown)]
	[InlineData((CameraFrameFormat)3)]
	public void FrameFormatRejectsUnknownAndUndefinedValues(CameraFrameFormat format)
	{
		var scenario = new RecordingScenario();

		Assert.Throws<ArgumentOutOfRangeException>(() => scenario.FrameFormat = format);
		Assert.Equal(CameraFrameFormat.Gray8, scenario.FrameFormat);
	}

	[Fact]
	public void FrameFormatDefaultsToGray8AndAcceptsBgra8888()
	{
		var scenario = new RecordingScenario();
		Assert.Equal(CameraFrameFormat.Gray8, scenario.FrameFormat);

		scenario.FrameFormat = CameraFrameFormat.Bgra8888;

		Assert.Equal(CameraFrameFormat.Bgra8888, scenario.FrameFormat);
	}

	[Fact]
	public void AnalyzesFramesOnlyBetweenAttachAndDetach()
	{
		var scenario = new RecordingScenario();
		var reporter = CreateReporter(scenario, []);

		scenario.ProcessFrame(CreateFrame(1), reporter);
		Assert.Empty(scenario.AnalyzedPixels);

		scenario.AttachToSession();
		scenario.ProcessFrame(CreateFrame(2), reporter);
		Assert.Equal([2], scenario.AnalyzedPixels);

		scenario.DetachFromSession();
		scenario.ProcessFrame(CreateFrame(3), reporter);
		Assert.Equal([2], scenario.AnalyzedPixels);
	}

	[Fact]
	public void DoesNotAnalyzeAFrameThatArrivesDuringOnAttached()
	{
		var scenario = new RecordingScenario();
		var reporter = CreateReporter(scenario, []);
		scenario.ProcessFrameDuringOnAttached = frame => scenario.ProcessFrame(frame, reporter);

		scenario.AttachToSession();

		Assert.Empty(scenario.AnalyzedPixels);
		scenario.ProcessFrame(CreateFrame(7), reporter);
		Assert.Equal([7], scenario.AnalyzedPixels);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task OnDetachedWaitsForTheFrameBeingAnalyzed()
	{
		var scenario = new RecordingScenario();
		var reporter = CreateReporter(scenario, []);
		scenario.AttachToSession();
		using var releaseAnalysis = new ManualResetEventSlim();
		scenario.BlockAnalysisUntil = releaseAnalysis;
		var analysisTask = Task.Run(() => scenario.ProcessFrame(CreateFrame(1), reporter), TestContext.Current.CancellationToken);
		await scenario.AnalysisStartedSource.Task.WaitAsync(TestContext.Current.CancellationToken);

		try
		{
			var detachTask = Task.Run(scenario.DetachFromSession, TestContext.Current.CancellationToken);
			await Task.Delay(100, TestContext.Current.CancellationToken);
			Assert.DoesNotContain("detached", scenario.Events);
			Assert.False(detachTask.IsCompleted);

			releaseAnalysis.Set();
			await detachTask;
			await analysisTask;
		}
		finally
		{
			releaseAnalysis.Set();
		}

		Assert.Equal(["analysis ended", "detached"], scenario.Events.Where(static item => item is "analysis ended" or "detached"));
	}

	[Fact(Timeout = (int)TestDuration.Medium)]
	public async Task DetachRunsOnDetachedAfterTheWaitWhileAnalysisIsStillRunning()
	{
		var scenario = new RecordingScenario();
		var reporter = CreateReporter(scenario, []);
		scenario.AttachToSession();
		using var releaseAnalysis = new ManualResetEventSlim();
		scenario.BlockAnalysisUntil = releaseAnalysis;
		var analysisTask = Task.Run(() => scenario.ProcessFrame(CreateFrame(1), reporter), TestContext.Current.CancellationToken);
		await scenario.AnalysisStartedSource.Task.WaitAsync(TestContext.Current.CancellationToken);

		try
		{
			var stopwatch = Stopwatch.StartNew();
			await Task.Run(scenario.DetachFromSession, TestContext.Current.CancellationToken);
			var elapsed = stopwatch.Elapsed;

			Assert.Contains("detached", scenario.Events);
			Assert.DoesNotContain("analysis ended", scenario.Events);
			Assert.True(elapsed >= TimeSpan.FromSeconds(0.9), $"Detach returned after {elapsed}, before the 1 second wait ended.");
			Assert.True(elapsed < TimeSpan.FromSeconds(5), $"Detach returned after {elapsed}, so it waited for the analysis to end.");
		}
		finally
		{
			releaseAnalysis.Set();
		}

		await analysisTask;
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ClosingTheGateStopsWaitingAfterTheTimeout()
	{
		var scenario = new RecordingScenario();
		var reporter = CreateReporter(scenario, []);
		scenario.AttachToSession();
		using var releaseAnalysis = new ManualResetEventSlim();
		scenario.BlockAnalysisUntil = releaseAnalysis;
		var analysisTask = Task.Run(() => scenario.ProcessFrame(CreateFrame(1), reporter), TestContext.Current.CancellationToken);
		await scenario.AnalysisStartedSource.Task.WaitAsync(TestContext.Current.CancellationToken);

		try
		{
			var stopwatch = Stopwatch.StartNew();
			var didAnalysisEnd = scenario.TryCloseAnalysisGate(TimeSpan.FromMilliseconds(100));

			Assert.False(didAnalysisEnd);
			Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(1));
		}
		finally
		{
			releaseAnalysis.Set();
		}

		await analysisTask;
		Assert.True(scenario.TryCloseAnalysisGate(TimeSpan.FromMilliseconds(100)));
	}

	[Fact]
	public void DropsFramesWhileTheProcessorIsBusy()
	{
		var scenario = new RecordingScenario();
		var reporter = CreateReporter(scenario, []);
		scenario.ProcessNestedFrameDuringAnalysis = nested => scenario.ProcessFrame(nested, reporter);
		scenario.AttachToSession();

		scenario.ProcessFrame(CreateFrame(1), reporter);
		scenario.ProcessFrame(CreateFrame(2), reporter);

		Assert.Equal([1, 2], scenario.AnalyzedPixels);
		Assert.Equal(2, scenario.DroppedNestedFrameCount);
	}

	[Fact]
	public void ProcessorCanReceiveMoreFramesAfterThrowing()
	{
		var scenario = new RecordingScenario { ThrowOnFirstFrame = true };
		var reports = new List<CameraScenarioException>();
		var reporter = CreateReporter(scenario, reports);
		scenario.AttachToSession();

		scenario.ProcessFrame(CreateFrame(42), reporter);
		scenario.ProcessFrame(CreateFrame(42), reporter);

		Assert.Equal(2, scenario.FrameCount);
		Assert.Equal([42], scenario.AnalyzedPixels);
		var report = Assert.Single(reports);
		Assert.Same(scenario, report.Scenario);
		Assert.IsType<InvalidOperationException>(report.InnerException);
	}

	static CameraScenarioFailureReporter CreateReporter(CameraScenario scenario, List<CameraScenarioException> reports) =>
		new(scenario, reports.Add);

	static CameraFrame CreateFrame(byte pixel) => new(new[] { pixel }, 1, 1, CameraFrameFormat.Gray8, 1);

	sealed class RecordingScenario : FrameAnalysisCameraScenario
	{
		readonly object eventsGate = new();
		readonly List<string> events = [];

		public List<byte> AnalyzedPixels { get; } = [];

		public TaskCompletionSource AnalysisStartedSource { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public IReadOnlyList<string> Events
		{
			get
			{
				lock (eventsGate)
				{
					return [.. events];
				}
			}
		}

		public int FrameCount { get; private set; }

		public int DroppedNestedFrameCount { get; private set; }

		public bool ThrowOnFirstFrame { get; init; }

		public ManualResetEventSlim? BlockAnalysisUntil { get; set; }

		public Action<CameraFrame>? ProcessFrameDuringOnAttached { get; set; }

		public Action<CameraFrame>? ProcessNestedFrameDuringAnalysis { get; set; }

		public override void AnalyzeFrame(CameraFrame frame)
		{
			FrameCount++;
			if (ThrowOnFirstFrame && FrameCount == 1)
			{
				throw new InvalidOperationException("Test scenario failure.");
			}

			AnalyzedPixels.Add(frame.Pixels[0]);

			if (BlockAnalysisUntil is ManualResetEventSlim release)
			{
				AnalysisStartedSource.TrySetResult();
				release.Wait();
				AddEvent("analysis ended");
			}

			if (ProcessNestedFrameDuringAnalysis is Action<CameraFrame> processNestedFrame && frame.Pixels[0] != 0)
			{
				var countBefore = AnalyzedPixels.Count;
				processNestedFrame(new CameraFrame([0], 1, 1, CameraFrameFormat.Gray8, 1));
				if (AnalyzedPixels.Count == countBefore)
				{
					DroppedNestedFrameCount++;
				}
			}
		}

		protected override void OnAttached()
		{
			ProcessFrameDuringOnAttached?.Invoke(CreateFrame(9));
			AddEvent("attached");
		}

		protected override void OnDetached() => AddEvent("detached");

		void AddEvent(string name)
		{
			lock (eventsGate)
			{
				events.Add(name);
			}
		}
	}
}