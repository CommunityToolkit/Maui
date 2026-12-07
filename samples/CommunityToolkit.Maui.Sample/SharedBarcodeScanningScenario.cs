using System.Windows.Input;
using CommunityToolkit.Maui.Core;
using ZXing;

namespace CommunityToolkit.Maui.Sample;

/// <summary>
/// A <see cref="FrameAnalysisCameraScenario"/> implementation that provides barcode scanning using raw frame data.
/// </summary>
public partial class SharedBarcodeScanningScenario : FrameAnalysisCameraScenario
{
	readonly BarcodeReaderGeneric barcodeReader = new()
	{
		Options = new ZXing.Common.DecodingOptions
		{
			PossibleFormats = [BarcodeFormat.QR_CODE, BarcodeFormat.CODE_128, BarcodeFormat.EAN_13, BarcodeFormat.EAN_8],
			TryHarder = true
		}
	};

	byte[] grayscale = [];
	PlanarYUVLuminanceSource? luminance;
	object? attachment;
	TimeSpan? lastRateReportTimestamp;
	int framesSinceRateReport;

	/// <summary>
	/// Backing BindableProperty for the <see cref="Command"/> property.
	/// </summary>
	public static readonly BindableProperty CommandProperty =
		BindableProperty.Create(nameof(Command), typeof(ICommand), typeof(SharedBarcodeScanningScenario));

	/// <summary>
	/// The Command that should be executed when a barcode is detected.
	/// </summary>
	public ICommand? Command
	{
		get => (ICommand?)GetValue(CommandProperty);
		set => SetValue(CommandProperty, value);
	}

	/// <summary>
	/// Backing BindableProperty for the <see cref="FrameInfoCommand"/> property.
	/// </summary>
	public static readonly BindableProperty FrameInfoCommandProperty =
		BindableProperty.Create(nameof(FrameInfoCommand), typeof(ICommand), typeof(SharedBarcodeScanningScenario));

	/// <summary>
	/// The Command that receives the latest frame's rotation and the analysis rate, about once per second.
	/// </summary>
	public ICommand? FrameInfoCommand
	{
		get => (ICommand?)GetValue(FrameInfoCommandProperty);
		set => SetValue(FrameInfoCommandProperty, value);
	}

	/// <inheritdoc/>
	protected override void OnAttached()
	{
		lastRateReportTimestamp = null;
		framesSinceRateReport = 0;
		Volatile.Write(ref attachment, new object());
	}

	/// <inheritdoc/>
	protected override void OnDetached() => Volatile.Write(ref attachment, null);

	/// <inheritdoc/>
	public override void AnalyzeFrame(CameraFrame frame)
	{
		var frameAttachment = Volatile.Read(ref attachment);
		ReportFrameInfo(frame, frameAttachment);

		if (luminance is null || luminance.Width != frame.Width || luminance.Height != frame.Height)
		{
			grayscale = new byte[checked(frame.Width * frame.Height)];
			luminance = new PlanarYUVLuminanceSource(grayscale, frame.Width, frame.Height, 0, 0, frame.Width, frame.Height, false);
		}

		frame.CopyPixelsTo(grayscale, CameraFrameFormat.Gray8);
		var code = barcodeReader.Decode(luminance)?.Text;
		if (code is not null)
		{
			MainThread.BeginInvokeOnMainThread(() =>
			{
				// A posted callback can run after OnDetached, or in a later session, so it only acts for the session that found the code
				if (ReferenceEquals(frameAttachment, Volatile.Read(ref attachment)) && Command is ICommand command && command.CanExecute(code))
				{
					command.Execute(code);
				}
			});
		}
	}

	void ReportFrameInfo(CameraFrame frame, object? frameAttachment)
	{
		framesSinceRateReport++;
		var rateStart = lastRateReportTimestamp ??= frame.Timestamp;
		var elapsed = frame.Timestamp - rateStart;
		if (elapsed < TimeSpan.FromSeconds(1))
		{
			return;
		}

		var framesPerSecond = framesSinceRateReport / elapsed.TotalSeconds;
		lastRateReportTimestamp = frame.Timestamp;
		framesSinceRateReport = 0;
		var frameInfo = $"Rotation: {frame.Rotation}, {framesPerSecond:0.#} frames per second";
		MainThread.BeginInvokeOnMainThread(() =>
		{
			if (ReferenceEquals(frameAttachment, Volatile.Read(ref attachment)) && FrameInfoCommand is ICommand command && command.CanExecute(frameInfo))
			{
				command.Execute(frameInfo);
			}
		});
	}
}
