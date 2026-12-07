using AndroidX.Camera.Core;
using Java.Util.Concurrent;

namespace CommunityToolkit.Maui.Sample;

public partial class PlatformBarcodeScanningScenario
{
	ImageAnalysis? analysis;
	BarcodeAnalyzer? analyzer;
	IExecutor? executor;

	/// <inheritdoc/>
	protected override UseCase CreateUseCase(PlatformCameraSession session)
	{
		var builder = new ImageAnalysis.Builder();
		builder.SetBackpressureStrategy(ImageAnalysis.StrategyKeepOnlyLatest);
		analysis = builder.Build() ?? throw new InvalidOperationException("CameraX did not build image analysis.");
		executor = session.AnalysisExecutor;
		analyzer = new BarcodeAnalyzer(() => Command);
		analysis.SetAnalyzer(executor, analyzer);
		return analysis;
	}

	/// <inheritdoc/>
	protected override void OnDetached()
	{
		var previousAnalyzer = analyzer;
		analyzer = null;
		previousAnalyzer?.Stop();
		analysis?.ClearAnalyzer();
		analysis?.Dispose();
		analysis = null;

		if (previousAnalyzer is not null && executor is not null)
		{
			// The last callback can be waiting for ML Kit on this executor.
			executor.Execute(new Java.Lang.Runnable(previousAnalyzer.Dispose));
		}

		executor = null;
	}
}
