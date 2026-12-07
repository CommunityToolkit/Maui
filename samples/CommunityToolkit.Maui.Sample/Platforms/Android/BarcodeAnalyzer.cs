using System.Diagnostics;
using System.Windows.Input;
using Android.Gms.Tasks;
using Android.Runtime;
using AndroidX.Camera.Core;
using Xamarin.Google.MLKit.Vision.Barcode.Common;
using Xamarin.Google.MLKit.Vision.BarCode;
using Xamarin.Google.MLKit.Vision.Common;

using Scanner = Xamarin.Google.MLKit.Vision.BarCode.BarcodeScanning;

namespace CommunityToolkit.Maui.Sample;

sealed class BarcodeAnalyzer(Func<ICommand?> commandProvider) : Java.Lang.Object, ImageAnalysis.IAnalyzer
{
	readonly IBarcodeScanner scanner = Scanner.GetClient(new BarcodeScannerOptions.Builder()
		.SetBarcodeFormats(Barcode.FormatAllFormats)
		.Build());

	volatile bool stopped;

	public void Stop() => stopped = true;

	public void Analyze(IImageProxy? proxy)
	{
		if (proxy is null)
		{
			return;
		}

		try
		{
			if (stopped)
			{
				return;
			}

			using var imageInfo = proxy.ImageInfo;
			using var mediaImage = proxy.Image;
			if (mediaImage is null)
			{
				return;
			}

			using var inputImage = InputImage.FromMediaImage(mediaImage, imageInfo?.RotationDegrees ?? 0);
			using var task = scanner.Process(inputImage);
			using var result = TasksClass.Await(task);
			if (result is null)
			{
				return;
			}

			using var barcodes = result.JavaCast<JavaList>();
			foreach (var item in barcodes)
			{
				if (item is not Java.Lang.Object javaObject)
				{
					continue;
				}

				using var barcode = javaObject.JavaCast<Barcode>();
				var code = barcode.RawValue;
				if (!string.IsNullOrEmpty(code))
				{
					MainThread.BeginInvokeOnMainThread(() =>
					{
						if (!stopped && commandProvider() is ICommand command && command.CanExecute(code))
						{
							command.Execute(code);
						}
					});
				}
			}
		}
		catch (Exception exception)
		{
			Trace.TraceError($"Barcode processing failed: {exception}");
		}
		finally
		{
			// Close returns the frame to CameraX; Dispose releases this frame's JNI reference now instead of at the next GC
			try
			{
				proxy.Close();
			}
			finally
			{
				proxy.Dispose();
			}
		}
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			scanner.Close();
			scanner.Dispose();
		}

		base.Dispose(disposing);
	}
}
