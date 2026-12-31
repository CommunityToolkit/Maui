using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.Maui.Graphics.Win2D;
using Microsoft.UI.Xaml;
using WSize = Windows.Foundation.Size;

namespace CommunityToolkit.Maui.Core.Views;

// The W2DGraphicsView of .NET MAUI draws into one surface that is as large as the view. Win2D throws while the view is rendered, which ends the app,
// when that surface would be larger than the largest bitmap of the device (https://github.com/dotnet/maui/issues/3785). This view keeps surfaces for
// the visible part of the view only, so it has no such limit, and draws a part when it becomes visible.
sealed partial class VirtualGraphicsView : Microsoft.UI.Xaml.Controls.UserControl
{
	CanvasVirtualControl? virtualControl;

	public VirtualGraphicsView(IDrawable drawable)
	{
		Drawable = drawable;

		Loaded += OnLoaded;
		Unloaded += OnUnloaded;
	}

	public IDrawable Drawable { get; }

	public void Invalidate() => virtualControl?.Invalidate();

	void OnLoaded(object sender, RoutedEventArgs e)
	{
		ReleaseVirtualControl();

		virtualControl = new CanvasVirtualControl();
		virtualControl.RegionsInvalidated += OnRegionsInvalidated;
		Content = virtualControl;
	}

	// WinUI can raise Unloaded after the Loaded event of a new parent
	void OnUnloaded(object sender, RoutedEventArgs e)
	{
		if (!IsLoaded)
		{
			ReleaseVirtualControl();
		}
	}

	// Win2D controls are only garbage collected after RemoveFromVisualTree
	void ReleaseVirtualControl()
	{
		if (virtualControl is not null)
		{
			virtualControl.RegionsInvalidated -= OnRegionsInvalidated;
			virtualControl.RemoveFromVisualTree();
			virtualControl = null;
		}
	}

	void OnRegionsInvalidated(CanvasVirtualControl sender, CanvasRegionsInvalidatedEventArgs args)
	{
		var size = new SizeF((float)sender.ActualWidth, (float)sender.ActualHeight);

		// The canvas makes a bitmap of its size for shadows and blurs
		var maximumBitmapSize = sender.ConvertPixelsToDips(sender.Device.GetLargestUsefulBitmapSize());
		using var canvas = new W2DCanvas
		{
			CanvasSize = new WSize(Math.Min(size.Width, maximumBitmapSize), Math.Min(size.Height, maximumBitmapSize))
		};

		foreach (var region in args.InvalidatedRegions)
		{
			using var session = sender.CreateDrawingSession(region);
			canvas.Session = session;
			try
			{
				if (FlowDirection is Microsoft.UI.Xaml.FlowDirection.RightToLeft)
				{
					// Undoes the mirroring of WinUI, like W2DGraphicsView
					canvas.ConcatenateTransform(Matrix3x2.CreateScale(-1, 1) * Matrix3x2.CreateTranslation(size.Width, 0));
				}

				Drawable.Draw(canvas, new RectF(PointF.Zero, size));
			}
			finally
			{
				canvas.ResetState();
				canvas.Session = null;
			}
		}
	}
}
