#if ANDROID || IOS || MACCATALYST
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

#if ANDROID
[Category(TestCategory.CameraManagerAndroid)]
[Collection(TestCollections.PermanentAndroidGrants)]
public partial class CameraPreviewEffectTests : CameraAndroidTestBase
#else
[Category(TestCategory.CameraApple)]
[Collection(TestCollections.DisableParallelization)]
public partial class CameraPreviewEffectTests : CameraHandlerTestBase
#endif
{
	[Fact]
	public async Task FrameAnalysisKeepsAnalyzingWhileAPreviewEffectRuns()
	{
		await RunAsync(async run =>
		{
			await WaitUntilAsync(() => run.Scenario.AnalyzedFrameCount >= 10, "Frame analysis did not analyze 10 frames next to the preview effect.", TimeSpan.FromSeconds(10), run.Token);
			await AssertPreviewEffectIsRunningAsync(run);

			AotSafeAssert.Equal((1, 0), (run.Scenario.AttachCount, run.Scenario.DetachCount));
			Assert.Equal(0, run.Effect.OffMainThreadCallCount);
			Assert.Empty(run.Reports.Snapshot());
		});
	}

	[Fact]
	public async Task ChangingThePreviewEffectWhileRunningKeepsTheScenarioAttached()
	{
		await RunAsync(async run =>
		{
			var effectA = run.Effect;
			await WaitUntilAsync(() => effectA.HookCallCount > 0, "The first preview effect never ran.", TimeSpan.FromSeconds(10), run.Token);

			var effectB = new RecordingPreviewEffect();
			await SetPreviewEffectAsync(run, effectB);
			await WaitUntilAsync(() => effectB.HookCallCount > 0, "The second preview effect never ran.", TimeSpan.FromSeconds(10), run.Token);
			var callsOfAAfterTheSwap = effectA.HookCallCount;
			await Task.Delay(500, run.Token);
			Assert.Equal(callsOfAAfterTheSwap, effectA.HookCallCount);

			await SetPreviewEffectAsync(run, null);
			await Task.Delay(300, run.Token);
			var callsOfBAfterRemoval = effectB.HookCallCount;
			var framesAfterRemoval = run.Scenario.AnalyzedFrameCount;
			await Task.Delay(500, run.Token);

			Assert.Equal(callsOfBAfterRemoval, effectB.HookCallCount);
			Assert.True(run.Scenario.AnalyzedFrameCount > framesAfterRemoval, "Frame analysis stopped after the preview effect was removed.");
			AotSafeAssert.Equal((1, 0), (run.Scenario.AttachCount, run.Scenario.DetachCount));
			Assert.Empty(run.Reports.Snapshot());
		});
	}

	[Fact]
	public async Task InvalidatePreviewEffectFromABackgroundThreadUpdatesOnTheMainThread()
	{
		await RunAsync(async run =>
		{
			await AssertInvalidationFromABackgroundThreadAsync(run);
			Assert.Equal(0, run.Effect.OffMainThreadCallCount);
		});
	}

	[Fact]
	public async Task ThrowingEffectReportsOnceAndKeepsThePreview()
	{
		await RunAsync(async run =>
		{
			var effect = run.Effect;
			await WaitUntilAsync(() => run.Reports.Snapshot().Count is 1, "The failing preview effect was not reported.", TimeSpan.FromSeconds(10), run.Token);

			var report = run.Reports.Snapshot()[0];
			Assert.True(report.IsMainThread);
			var exception = Assert.IsType<CameraPreviewEffectException>(report.Exception);
			Assert.Same(effect, exception.PreviewEffect);
			Assert.Equal("Test preview effect failure.", Assert.IsType<InvalidOperationException>(exception.InnerException).Message);

			var framesAfterTheReport = run.Scenario.AnalyzedFrameCount;
			await Task.Delay(1000, run.Token);
			Assert.Single(run.Reports.Snapshot());
			Assert.True(run.Scenario.AnalyzedFrameCount > framesAfterTheReport, "Frame analysis stopped after the preview effect failed.");

			run.Manager.StopCameraPreview();
			await run.Manager.StartCameraPreview(run.Token);
			await WaitUntilAsync(() => run.Reports.Snapshot().Count is 2, "The next session did not report the failing preview effect.", TimeSpan.FromSeconds(10), run.Token);
			run.Manager.StopCameraPreview();
		}, configureEffect: effect => effect.Throws = true);
	}

	[Fact]
	public async Task PreviewEffectHasNoSubscriberAfterThePreviewStopped()
	{
		await RunAsync(async run =>
		{
			var effect = run.Effect;
			await WaitUntilAsync(() => effect.HookCallCount > 0, "The preview effect never ran.", TimeSpan.FromSeconds(10), run.Token);
			Assert.Equal(1, CountInvalidationSubscribers(effect));

			run.Manager.StopCameraPreview();

			Assert.Equal(0, CountInvalidationSubscribers(effect));
		});
	}

	// A subscriber would keep the viewfinder, and through it the camera view, alive for as long as an app keeps the effect
	static int CountInvalidationSubscribers(CameraPreviewEffect previewEffect) => GetInvalidationDelegate(previewEffect)?.GetInvocationList().Length ?? 0;

	[System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.Field, Name = "PreviewEffectInvalidated")]
	static extern ref Action? GetInvalidationDelegate(CameraPreviewEffect previewEffect);

	static async Task WaitUntilAsync(Func<bool> condition, string message, TimeSpan timeout, CancellationToken token)
	{
		using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		timeoutSource.CancelAfter(timeout);
		while (!condition())
		{
			try
			{
				await Task.Delay(50, timeoutSource.Token);
			}
			catch (OperationCanceledException)
			{
				throw new Xunit.Sdk.XunitException(message);
			}
		}
	}

	sealed record EffectRun(CameraManager Manager, CameraView View, EffectReports Reports, CancellationToken Token)
	{
		public RecordingPreviewEffect Effect => (RecordingPreviewEffect)(View.PreviewEffect ?? throw new InvalidOperationException("The view has no preview effect."));

		public AnalyzingScenario Scenario => (AnalyzingScenario)(View.Scenario ?? throw new InvalidOperationException("The view has no scenario."));

		public object? PlatformView { get; init; }

#if ANDROID
		public ManagerSession? Session { get; init; }
#endif
	}

	sealed class EffectReports
	{
		readonly List<EffectReport> reports = [];

		public IReadOnlyList<EffectReport> Snapshot()
		{
			lock (reports)
			{
				return [.. reports];
			}
		}

		public void Record(object? sender, ErrorOccurredEventArgs e)
		{
			lock (reports)
			{
				reports.Add(new(e.Exception, MainThread.IsMainThread));
			}
		}
	}

	readonly record struct EffectReport(Exception Exception, bool IsMainThread);

	// Counts what the platform's hook was asked to do, so a test can tell that the toolkit used the effect
	sealed partial class RecordingPreviewEffect : CameraPreviewEffect
	{
		int hookCallCount;
		int offMainThreadCallCount;
		volatile bool throws;

		public int HookCallCount => Volatile.Read(ref hookCallCount);

		public int OffMainThreadCallCount => Volatile.Read(ref offMainThreadCallCount);

		public bool Throws
		{
			get => throws;
			set => throws = value;
		}

		public void Invalidate() => InvalidatePreviewEffect();

		void RecordHookCall()
		{
			Interlocked.Increment(ref hookCallCount);
			if (!MainThread.IsMainThread)
			{
				Interlocked.Increment(ref offMainThreadCallCount);
			}

			if (throws)
			{
				throw new InvalidOperationException("Test preview effect failure.");
			}
		}
	}

	sealed class AnalyzingScenario : FrameAnalysisCameraScenario
	{
		int analyzedFrameCount;

		public int AttachCount { get; private set; }
		public int DetachCount { get; private set; }
		public int AnalyzedFrameCount => Volatile.Read(ref analyzedFrameCount);
		public TimeSpan AnalysisDuration { get; set; }

		protected override void OnAttached() => AttachCount++;

		protected override void OnDetached() => DetachCount++;

		public override void AnalyzeFrame(CameraFrame frame)
		{
			if (AnalysisDuration > TimeSpan.Zero)
			{
				Thread.Sleep(AnalysisDuration);
			}

			Interlocked.Increment(ref analyzedFrameCount);
		}
	}
}
#endif