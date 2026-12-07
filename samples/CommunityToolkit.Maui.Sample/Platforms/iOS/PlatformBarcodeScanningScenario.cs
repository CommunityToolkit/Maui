using System.Windows.Input;
using AVFoundation;
using CommunityToolkit.Maui.Core;
using CoreFoundation;

namespace CommunityToolkit.Maui.Sample;

/// <summary>
/// Apple based implementation of <see cref="PlatformBarcodeScanningScenario"/>.
/// </summary>
public sealed partial class PlatformBarcodeScanningScenario : IDisposable
{
	AVCaptureMetadataOutput? output;
	BarcodeDetectionDelegate? outputDelegate;

	/// <inheritdoc/>
	protected override AVCaptureOutput CreateCaptureOutput(PlatformCameraSession session) => output = new AVCaptureMetadataOutput();

	/// <inheritdoc/>
	protected override void OnAttached()
	{
		if (output is null)
		{
			return;
		}

		outputDelegate = new BarcodeDetectionDelegate(() => Command);
		output.SetDelegate(outputDelegate, DispatchQueue.MainQueue);
		output.MetadataObjectTypes = output.AvailableMetadataObjectTypes;
	}

	/// <inheritdoc/>
	protected override void OnDetached() => Dispose();

	/// <summary>
	/// Releases the output, which <see cref="OnDetached"/> does at the end of every preview session.
	/// </summary>
	public void Dispose()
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
