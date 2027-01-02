using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.Maui.Graphics.Win2D;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using WBrush = Microsoft.UI.Xaml.Media.Brush;
using WColor = Microsoft.UI.Colors;
using WSize = Windows.Foundation.Size;
using WSolidColorBrush = Microsoft.UI.Xaml.Media.SolidColorBrush;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// DrawingView Native Control
/// </summary>
public partial class MauiDrawingView : PlatformTouchGraphicsView, IDisposable
{
	bool isDisposed;

	// As on Android and iOS, a line follows the pointer that started it: while it is drawn, the other pointers start no line and neither extend,
	// end nor cancel it.
	uint linePointerId;

	// The view that MAUI puts in each PlatformTouchGraphicsView. It can't draw a view that is larger than the largest bitmap of the device: the
	// VirtualGraphicsView takes its place while the view has such a size.
	W2DGraphicsView? graphicsView;
	VirtualGraphicsView? virtualGraphicsView;
	XamlRoot? observedXamlRoot;

	/// <inheritdoc />
	~MauiDrawingView() => Dispose(false);

	/// <summary>
	/// Initialize resources
	/// </summary>
	public void Initialize()
	{
		if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18362))
		{
			graphicsView = (W2DGraphicsView)Content;
			graphicsView.Drawable = new DrawingViewDrawable(this);

			Loaded += OnLoaded;
			Unloaded += OnUnloaded;
		}
		else
		{
			System.Diagnostics.Trace.WriteLine("DrawingView requires Windows 10.0.18362 or higher.");
		}

		Lines.CollectionChanged += OnLinesCollectionChanged;
	}

	/// <summary>
	/// Requests a redraw of the view, for example after a value that <see cref="DrawAction"/> reads has changed.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Call this method on the main thread, and not from <see cref="DrawAction"/>. The view is drawn soon after this method returns. Setting
	/// <see cref="DrawAction"/> or <see cref="Paint"/>, or changing <see cref="Lines"/>, already redraws the view.
	/// </para>
	/// <para>
	/// Call it on a <see cref="MauiDrawingView"/>. On a variable of the base type <see cref="PlatformTouchGraphicsView"/>, the method of .NET MAUI runs
	/// instead. That method does nothing while the view is higher or wider than the largest bitmap of the graphics device (16,384 pixels at most).
	/// </para>
	/// </remarks>
	public new void Invalidate()
	{
		// The method of .NET MAUI isn't virtual and redraws only its own control, which isn't shown while the view is larger than a bitmap
		if (virtualGraphicsView is not null)
		{
			virtualGraphicsView.Invalidate();
		}
		else
		{
			base.Invalidate();
		}
	}

	/// <inheritdoc />
	public void Dispose()
	{
		// Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
		Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}

	/// <inheritdoc />
	protected virtual void Dispose(bool disposing)
	{
		if (!isDisposed)
		{
			if (disposing)
			{
				currentPath.Dispose();
				linesLayer.Dispose();
			}

			isDisposed = true;
		}
	}

	/// <inheritdoc />
	protected override WSize ArrangeOverride(WSize finalSize)
	{
		// Before the content gets the new size: Win2D throws when it renders a W2DGraphicsView that is too large
		ShowGraphicsViewForSize(finalSize);

		return base.ArrangeOverride(finalSize);
	}

	/// <inheritdoc />
	protected override void OnPointerPressed(PointerRoutedEventArgs e)
	{
		base.OnPointerPressed(e);

		// Without the capture, WinUI hands the moves and the release outside the view to other elements, so a line released outside would never
		// end. Android and iOS keep sending a touch to the view where it began.
		CapturePointer(e.Pointer);

		var wPoint = e.GetCurrentPoint(this).Position;
		OnPressed(e.Pointer.PointerId, new PointF(wPoint._x, wPoint._y));
	}

	/// <inheritdoc />
	protected override void OnPointerMoved(PointerRoutedEventArgs e)
	{
		base.OnPointerMoved(e);
		var wPoint = e.GetCurrentPoint(this).Position;
		OnMoved(e.Pointer.PointerId, new PointF(wPoint._x, wPoint._y));
	}

	/// <inheritdoc />
	protected override void OnPointerReleased(PointerRoutedEventArgs e)
	{
		base.OnPointerReleased(e);
		OnReleased(e.Pointer.PointerId);

		// Only after OnReleased: ReleasePointerCapture raises PointerCaptureLost at once, which cancels a line that is still being drawn.
		ReleasePointerCapture(e.Pointer);
	}

	/// <inheritdoc />
	protected override void OnPointerCanceled(PointerRoutedEventArgs e)
	{
		base.OnPointerCanceled(e);
		OnCanceled(e.Pointer.PointerId);
	}

	/// <inheritdoc />
	protected override void OnPointerCaptureLost(PointerRoutedEventArgs e)
	{
		base.OnPointerCaptureLost(e);
		OnCaptureLost(e.Pointer.PointerId);
	}

	void OnPressed(uint pointerId, PointF point)
	{
		if (isDrawing)
		{
			return;
		}

		linePointerId = pointerId;
		OnStart(point);
	}

	void OnMoved(uint pointerId, PointF point)
	{
		if (IsDrawingWith(pointerId))
		{
			OnMoving(point);
		}
	}

	// A release also reaches the view when the press began on another element. It ends no line, and OnFinish would clear the lines when
	// ShouldClearOnFinish is set.
	void OnReleased(uint pointerId)
	{
		if (IsDrawingWith(pointerId))
		{
			OnFinish();
		}
	}

	void OnCanceled(uint pointerId)
	{
		if (isDrawing && pointerId != linePointerId)
		{
			return;
		}

		OnCancel();
	}

	// WinUI ends the capture of a line that is still being drawn when the view leaves its window or the system takes the pointer. It also raises
	// PointerCaptureLost after each release, and for a pointer that only hovers over the view.
	void OnCaptureLost(uint pointerId)
	{
		if (IsDrawingWith(pointerId))
		{
			OnCancel();
		}
	}

	bool IsDrawingWith(uint pointerId) => isDrawing && pointerId == linePointerId;

	void OnLoaded(object sender, RoutedEventArgs e)
	{
		StopObservingXamlRoot();

		observedXamlRoot = XamlRoot;
		observedXamlRoot?.Changed += OnXamlRootChanged;
	}

	// WinUI can raise Unloaded after the Loaded event of a new parent
	void OnUnloaded(object sender, RoutedEventArgs e)
	{
		if (!IsLoaded)
		{
			StopObservingXamlRoot();
		}
	}

	void StopObservingXamlRoot()
	{
		observedXamlRoot?.Changed -= OnXamlRootChanged;
		observedXamlRoot = null;
	}

	// On a display with a higher scale, a view of the same size has more pixels
	void OnXamlRootChanged(XamlRoot sender, XamlRootChangedEventArgs args) => ShowGraphicsViewForSize(new WSize(ActualWidth, ActualHeight));

	void ShowGraphicsViewForSize(WSize size)
	{
		if (graphicsView is null)
		{
			return;
		}

		if (!IsLargerThanABitmap(size))
		{
			if (virtualGraphicsView is not null)
			{
				virtualGraphicsView = null;
				Content = graphicsView;
			}
		}
		else if (virtualGraphicsView is null)
		{
			// Win2D can render the replaced control once more, and throws if a higher display scale has just made it too large. Nobody sees that
			// frame, and the W2DGraphicsView makes a new control when it is shown again.
			if (graphicsView.Content is CanvasControl replacedControl)
			{
				const float smallestUsefulScale = 0.01f;
				replacedControl.DpiScale = smallestUsefulScale;
			}

			virtualGraphicsView = new VirtualGraphicsView(graphicsView.Drawable);
			Content = virtualGraphicsView;
		}
	}

	bool IsLargerThanABitmap(WSize size)
	{
		var pixels = Math.Max(size.Width, size.Height) * (XamlRoot?.RasterizationScale ?? 1);
		return Math.Ceiling(pixels) > CanvasDevice.GetSharedDevice().GetBitmapSizeLimitInPixels();
	}

	void Redraw()
	{
		Invalidate();
	}
}