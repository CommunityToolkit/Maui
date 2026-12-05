using System.Windows.Input;
using AVFoundation;
using CoreFoundation;

namespace CommunityToolkit.Maui.Sample;

/// <summary>
/// Apple based implementation of <see cref="PlatformBarcodeScanningScenario"/>.
/// </summary>
public partial class PlatformBarcodeScanningScenario
{
	AVCaptureMetadataOutput? output;
	BarcodeDetectionDelegate? outputDelegate;

	/// <inheritdoc/>
	public override AVCaptureOutput Output => output ??= new AVCaptureMetadataOutput();

	/// <inheritdoc/>
	public override void OnAttached()
	{
		var metadataOutput = (AVCaptureMetadataOutput)Output;
		outputDelegate = new BarcodeDetectionDelegate(() => Command);
		metadataOutput.SetDelegate(outputDelegate, DispatchQueue.MainQueue);
		metadataOutput.MetadataObjectTypes = metadataOutput.AvailableMetadataObjectTypes;
	}

	/// <inheritdoc/>
	public override void OnDetached()
	{
		outputDelegate?.Stop();
		output?.SetDelegate(null, null);
		output?.Dispose();
		output = null;
		outputDelegate = null;
	}
}

sealed class BarcodeDetectionDelegate(Func<ICommand?> commandProvider) : AVCaptureMetadataOutputObjectsDelegate
{
	bool stopped;

	public void Stop() => stopped = true;

	public override void DidOutputMetadataObjects(
		AVCaptureMetadataOutput captureOutput,
		AVMetadataObject[] metadataObjects,
		AVCaptureConnection connection)
	{
		foreach (var metadataObject in metadataObjects)
		{
			if (!stopped && metadataObject is AVMetadataMachineReadableCodeObject readableObject
				&& readableObject.StringValue is string code
				&& commandProvider() is ICommand command
				&& command.CanExecute(code))
			{
				command.Execute(code);
			}
		}
	}
}
