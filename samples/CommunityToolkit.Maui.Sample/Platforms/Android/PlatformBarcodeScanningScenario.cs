using AndroidX.Camera.Core;
using AndroidX.Camera.Core.ResolutionSelector;
using Java.Util.Concurrent;

namespace CommunityToolkit.Maui.Sample;

public partial class PlatformBarcodeScanningScenario
{
	ImageAnalysis? analysis;
	BarcodeAnalyzer? analyzer;
	IExecutorService? executor;

	/// <inheritdoc/>
	public override UseCase UseCase => analysis ?? throw new InvalidOperationException("Barcode scanning is not attached.");

	/// <inheritdoc/>
	public override void OnAttached(IExecutorService executor, ResolutionSelector? resolutionSelector)
	{
		var builder = new ImageAnalysis.Builder();
		builder.SetBackpressureStrategy(ImageAnalysis.StrategyKeepOnlyLatest);
		analysis = builder.Build() ?? throw new InvalidOperationException("CameraX did not build image analysis.");
		this.executor = executor;
		analyzer = new BarcodeAnalyzer(() => Command);
		analysis.SetAnalyzer(executor, analyzer);
	}

	/// <inheritdoc/>
	public override void OnDetached()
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
