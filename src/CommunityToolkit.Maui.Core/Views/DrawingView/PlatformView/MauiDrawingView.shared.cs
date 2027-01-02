using System.Collections.ObjectModel;
using CommunityToolkit.Maui.Core.Extensions;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// DrawingView Platform Control
/// </summary>
public partial class MauiDrawingView
{
	readonly WeakEventManager weakEventManager = new();
	readonly MauiDrawingLinesLayer linesLayer = new();

	bool isDrawing;
	PointF previousPoint;
	PathF currentPath = new();
	MauiDrawingLine? currentLine;

	/// <summary>
	/// Event raised when drawing line completed 
	/// </summary>
	public event EventHandler<MauiDrawingLineCompletedEventArgs> DrawingLineCompleted
	{
		add => weakEventManager.AddEventHandler(value);
		remove => weakEventManager.RemoveEventHandler(value);
	}

	/// <summary>
	/// Event raised when drawing started 
	/// </summary>
	public event EventHandler<MauiDrawingStartedEventArgs> DrawingStarted
	{
		add => weakEventManager.AddEventHandler(value);
		remove => weakEventManager.RemoveEventHandler(value);
	}

	/// <summary>
	/// Event raised when drawing cancelled 
	/// </summary>
	public event EventHandler<MauiDrawingStartedEventArgs> DrawingCancelled
	{
		add => weakEventManager.AddEventHandler(value);
		remove => weakEventManager.RemoveEventHandler(value);
	}

	/// <summary>
	/// Event raised when drawing 
	/// </summary>
	public event EventHandler<MauiOnDrawingEventArgs> Drawing
	{
		add => weakEventManager.AddEventHandler(value);
		remove => weakEventManager.RemoveEventHandler(value);
	}

	// Lets DrawingViewHandler listen again after the DrawingView was unloaded (raised on iOS and Mac Catalyst). Weak, like the other events:
	// while the DrawingView is unloaded, the view must not keep its handler alive.
	internal event EventHandler AttachedToWindow
	{
		add => weakEventManager.AddEventHandler(value);
		remove => weakEventManager.RemoveEventHandler(value);
	}

	/// <summary>
	/// Drawing Lines
	/// </summary>
	public ObservableCollection<MauiDrawingLine> Lines { get; } = [];

	/// <summary>
	/// Enable or disable multiline mode
	/// </summary>
	public bool IsMultiLineModeEnabled { get; set; } = DrawingViewDefaults.IsMultiLineModeEnabled;

	/// <summary>
	/// Clear drawing on finish
	/// </summary>
	public bool ShouldClearOnFinish { get; set; } = DrawingViewDefaults.ShouldClearOnFinish;

	/// <summary>
	/// Line color
	/// </summary>
	public Color LineColor { get; set; } = DrawingViewDefaults.LineColor;

	/// <summary>
	/// Line width
	/// </summary>
	public float LineWidth { get; set; } = DrawingViewDefaults.LineWidth;

	/// <summary>
	/// Used to draw any shape on the canvas
	/// </summary>
	/// <remarks>
	/// <para>
	/// The action draws above the background and below the lines, in a canvas state of its own: the fill paint of the background is not set on
	/// the canvas that the action receives, and the canvas state is restored after the action, so the fill paint, stroke settings, transforms and
	/// other canvas state that the action sets do not apply to the lines.
	/// </para>
	/// <para>
	/// The action runs each time the view is drawn, so it should only draw and not change any state. On Windows, a view that is higher or wider
	/// than the largest bitmap of the graphics device (16,384 pixels at most) is drawn in parts: the action can run several times for one redraw,
	/// and again when scrolling shows a new part. Each time, it receives the rectangle of the whole view.
	/// </para>
	/// </remarks>
	public Action<ICanvas, RectF>? DrawAction
	{
		get;
		set
		{
			field = value;
			Redraw();
		}
	}

	/// <summary>
	/// Drawable background
	/// </summary>
	public Paint Paint
	{
		get;
		set
		{
			field = value;
			Redraw();
		}
	} = new SolidPaint(DrawingViewDefaults.BackgroundColor);

	// The native enabled state doesn't stop the input on every platform: Android delivers touches to a disabled view, and a UIView has no such state.
	internal bool IsDrawingEnabled
	{
		get;
		set
		{
			if (!value && isDrawing)
			{
				OnCancel();
			}

			field = value;
		}
	} = true;

	/// <summary>
	/// Clean up resources
	/// </summary>
	public void CleanUp()
	{
		currentPath.Dispose();
		linesLayer.Dispose();
		Lines.CollectionChanged -= OnLinesCollectionChanged;
	}

	internal void RaiseAttachedToWindow() =>
		weakEventManager.HandleEvent(this, EventArgs.Empty, nameof(AttachedToWindow));

	void OnStart(PointF point)
	{
		if (!IsDrawingEnabled)
		{
			return;
		}

		isDrawing = true;

		Lines.CollectionChanged -= OnLinesCollectionChanged;

		if (!IsMultiLineModeEnabled)
		{
			Lines.Clear();
			ClearPath();
		}

		previousPoint = point;
		currentPath.MoveTo(previousPoint.X, previousPoint.Y);
		currentLine = new MauiDrawingLine
		{
			Points =
			[
				new(previousPoint.X, previousPoint.Y)
			],
			LineColor = LineColor,
			LineWidth = LineWidth
		};

		Redraw();

		Lines.CollectionChanged += OnLinesCollectionChanged;
		OnDrawingStarted(point);
	}

	void OnMoving(PointF currentPoint)
	{
		if (!isDrawing)
		{
			return;
		}

#if !ANDROID
		AddPointToPath(currentPoint);
#endif

		Redraw();
		currentLine?.Points.Add(currentPoint);
		OnDrawing(currentPoint);
	}

	void OnFinish()
	{
		// Cleared before DrawingLineCompleted is raised: a handler that disables the view, or that removes it from its window (WinUI then raises
		// PointerCaptureLost), must not cancel the line that was just completed
		isDrawing = false;

		// The end of a gesture whose line was not started or was cancelled, because drawing is disabled, must not clear the finished lines
		if (currentLine is null)
		{
			return;
		}

		Lines.Add(currentLine);
		OnDrawingLineCompleted(currentLine);

		if (ShouldClearOnFinish)
		{
			Lines.Clear();
			ClearPath();
		}

		currentLine = null;
	}

	void OnCancel()
	{
		// Android sends ACTION_CANCEL when a DrawingLineCompleted handler removes the view, for example by replacing the content of the page
		var isLineBeingCompleted = currentLine is not null && !isDrawing;
		if (!IsDrawingEnabled || isLineBeingCompleted)
		{
			return;
		}

		currentLine = null;
		ClearPath();
		Redraw();
		isDrawing = false;
		OnDrawingCancelled();
	}

	void OnDrawingLineCompleted(MauiDrawingLine lastDrawingLine) =>
		weakEventManager.HandleEvent(this, new MauiDrawingLineCompletedEventArgs(lastDrawingLine), nameof(DrawingLineCompleted));

	void OnDrawing(PointF point) =>
		weakEventManager.HandleEvent(this, new MauiOnDrawingEventArgs(point), nameof(Drawing));

	void OnDrawingStarted(PointF point) =>
		weakEventManager.HandleEvent(this, new MauiDrawingStartedEventArgs(point), nameof(DrawingStarted));

	// DrawingCancelled is declared with MauiDrawingStartedEventArgs, so it is raised with them: the point where the cancelled drawing started
	void OnDrawingCancelled() =>
		weakEventManager.HandleEvent(this, new MauiDrawingStartedEventArgs(previousPoint), nameof(DrawingCancelled));

	void OnLinesCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => LoadLines();

	void AddPointToPath(PointF currentPoint) => currentPath.LineTo(currentPoint);

	void LoadLines()
	{
		ClearPath();
		Redraw();
	}

	void ClearPath()
	{
		currentPath = new PathF();
	}

	sealed class DrawingViewDrawable(MauiDrawingView drawingView) : IDrawable
	{
		readonly MauiDrawingView drawingView = drawingView;

		public void Draw(ICanvas canvas, RectF dirtyRect)
		{
			// The background and the DrawAction each draw in a canvas state of their own, so that the fill paint they set does not reach the strokes
			// that follow: while a gradient, pattern or image fill paint is set, MAUI's Android canvas (Microsoft.Maui.Graphics 10.0.70 and later)
			// strokes paths with that paint instead of the stroke color, so a gradient background painted the lines with the gradient and hid them.
			canvas.SaveState();
			canvas.SetFillPaint(drawingView.Paint, dirtyRect);
			canvas.FillRectangle(dirtyRect);
			canvas.RestoreState();

			if (drawingView.DrawAction is Action<ICanvas, RectF> drawAction)
			{
				canvas.SaveState();
				drawAction(canvas, dirtyRect);
				canvas.RestoreState();
			}

			if (!drawingView.linesLayer.TryDraw(drawingView, canvas, dirtyRect, drawingView.Lines, DrawLine))
			{
				foreach (var line in drawingView.Lines)
				{
					DrawLine(canvas, line);
				}
			}

			SetStroke(canvas, drawingView.LineWidth, drawingView.LineColor);
			canvas.DrawPath(drawingView.currentPath);
		}

		static void SetStroke(in ICanvas canvas, in float lineWidth, in Color lineColor)
		{
			canvas.StrokeColor = lineColor;
			canvas.StrokeSize = lineWidth;
			canvas.StrokeDashOffset = 0;
			canvas.StrokeLineCap = LineCap.Round;
			canvas.StrokeLineJoin = LineJoin.Round;
			canvas.StrokeDashPattern = [];
		}

		void DrawLine(ICanvas canvas, MauiDrawingLine line)
		{
			var path = new PathF();
			var points = line.ShouldSmoothPathWhenDrawn
				? line.Points.CreateSmoothedPathWithGranularity(line.Granularity)
				: line.Points;
#if ANDROID
			points = CreateCollectionWithNormalizedPoints(points, drawingView.Width, drawingView.Height, canvas.DisplayScale);
#endif
			if (points.Count > 0)
			{
				path.MoveTo(points[0].X, points[0].Y);
				foreach (var point in points)
				{
					path.LineTo(point);
				}

				SetStroke(canvas, line.LineWidth, line.LineColor);
				canvas.DrawPath(path);
			}
		}
	}
}