using AndroidX.Camera.Core;
using CommunityToolkit.Maui.Core;
using Java.Util.Concurrent;

namespace CommunityToolkit.Maui.Sample;

public partial class PlatformBarcodeScanningScenario
{
	ImageAnalysis? analysis;
	// Delegates instead of the analyzer: a field that owns a disposable would make this public scenario IDisposable (CA1001)
	Action? stopAnalyzer;
	Action? disposeAnalyzer;
	IExecutor? executor;

	/// <inheritdoc/>
	protected override UseCase CreateUseCase(PlatformCameraSession session)
	{
		var builder = new ImageAnalysis.Builder();
		builder.SetBackpressureStrategy(ImageAnalysis.StrategyKeepOnlyLatest);
		analysis = builder.Build() ?? throw new InvalidOperationException("CameraX did not build image analysis.");
		executor = session.AnalysisExecutor;
		var barcodeAnalyzer = new BarcodeAnalyzer(() => Command);
		stopAnalyzer = barcodeAnalyzer.Stop;
		disposeAnalyzer = barcodeAnalyzer.Dispose;
		analysis.SetAnalyzer(executor, barcodeAnalyzer);
		return analysis;
	}

	/// <inheritdoc/>
	protected override void OnDetached()
	{
		var disposePreviousAnalyzer = disposeAnalyzer;
		stopAnalyzer?.Invoke();
		stopAnalyzer = null;
		disposeAnalyzer = null;
		analysis?.ClearAnalyzer();
		analysis?.Dispose();
		analysis = null;

		if (disposePreviousAnalyzer is not null && executor is not null)
		{
			// The last callback can be waiting for ML Kit on this executor.
			executor.Execute(new Java.Lang.Runnable(disposePreviousAnalyzer));
		}

		executor = null;
	}
}