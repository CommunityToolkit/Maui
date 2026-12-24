using Android.Content;
using CommunityToolkit.Maui.Core.Views;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Layouts;
using Microsoft.Maui.Platform;

namespace CommunityToolkit.Maui.Core.Handlers;

public partial class RangeSliderHandler
{
	/// <inheritdoc/>
	public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
	{
		var size = base.GetDesiredSize(double.IsInfinity(widthConstraint) ? RangeSliderDefaults.WidthWithoutLimit : widthConstraint, heightConstraint);

		// Material always measures its own height, whatever the app requests
		return new Size(
			LayoutManager.ResolveConstraints(double.PositiveInfinity, VirtualView.Width, size.Width, VirtualView.MinimumWidth, VirtualView.MaximumWidth),
			LayoutManager.ResolveConstraints(double.PositiveInfinity, VirtualView.Height, size.Height, VirtualView.MinimumHeight, VirtualView.MaximumHeight));
	}

	/// <inheritdoc/>
	public override void PlatformArrange(Rect frame)
	{
		// Material draws at the top of a higher view, and every other platform shows the slider in the middle
		var height = PlatformView.Context.FromPixels(PlatformView.MeasuredHeight);
		var top = (frame.Height - height) / 2;
		base.PlatformArrange(new Rect(frame.X, frame.Y + top, frame.Width, height));

		// .NET MAUI has just measured the pivot of rotations and scales from the top of the whole frame
		(ContainerView ?? PlatformView).PivotY = PlatformView.Context.ToPixels(VirtualView.AnchorY * frame.Height - top);
	}

	// The view keeps the colors of the theme it was created in
	internal void OnAppThemeChanged()
	{
		if (((IElementHandler)this).PlatformView is MauiRangeSlider platformView
			&& platformView.Handle != IntPtr.Zero
			&& ((IElementHandler)this).VirtualView is IRangeSlider view
			&& MauiContext?.Context is Context context)
		{
			platformView.UseNativeColorsOfCurrentTheme(context);
			UpdateTracks(view);
			UpdateThumbColors(view);
		}
	}

	/// <inheritdoc/>
	protected override MauiRangeSlider CreatePlatformView() =>
		new(MauiContext?.Context ?? throw new InvalidOperationException("Android Context is null, please ensure your MauiApplication is initialized."));

	/// <inheritdoc/>
	protected override void ConnectHandler(MauiRangeSlider platformView)
	{
		base.ConnectHandler(platformView);

		platformView.ThumbMoved += OnPlatformThumbMoved;
		platformView.DragStarted += OnPlatformDragStarted;
		platformView.DragCompleted += OnPlatformDragCompleted;
		platformView.DragCanceled += OnPlatformDragCanceled;
	}

	/// <inheritdoc/>
	protected override void DisconnectHandler(MauiRangeSlider platformView)
	{
		platformView.ThumbMoved -= OnPlatformThumbMoved;
		platformView.DragStarted -= OnPlatformDragStarted;
		platformView.DragCompleted -= OnPlatformDragCompleted;
		platformView.DragCanceled -= OnPlatformDragCanceled;

		UserInput.CompleteDrag(VirtualView);

		base.DisconnectHandler(platformView);
	}

	partial void UpdateRange(IRangeSlider view) => PlatformView.ShowRange(RangeSliderValues.Create(view));

	partial void UpdateTracks(IRangeSlider view) => PlatformView.UpdateTracks(view);

	partial void UpdateThumbColors(IRangeSlider view) => PlatformView.UpdateThumbColors(view.LowerThumbColor, view.UpperThumbColor);

	partial void UpdateSemantics(IRangeSlider view)
	{
		ViewHandler.MapSemantics(this, view);
		PlatformView.RestoreAccessibilityDelegate();
		PlatformView.ShowThumbNames(view.Semantics?.Description, view.LowerThumbDescription, view.UpperThumbDescription, view.Semantics?.Hint);
	}

	partial void UpdateIsEnabled(IRangeSlider view)
	{
		if (!view.IsEnabled && UserInput.IsDragging)
		{
			PlatformView.CancelTouch();
			UserInput.CompleteDrag(view);
		}

		PlatformView.Enabled = view.IsEnabled;
		PlatformView.InvalidateThumbNodes();
		UpdateRange(view);
	}

	void OnPlatformThumbMoved(object? sender, RangeSliderThumbMovedEventArgs e)
	{
		if (sender is MauiRangeSlider platformView)
		{
			var view = VirtualView;
			UserInput.MoveThumb(view, e.Thumb, e.Value);

			// Puts the thumb on its step, and follows an app that corrects a value in its change handler
			platformView.ShowRange(RangeSliderValues.Create(view));
		}
	}

	void OnPlatformDragStarted(object? sender, EventArgs e) => UserInput.StartDrag(VirtualView);

	void OnPlatformDragCompleted(object? sender, EventArgs e) => UserInput.CompleteDrag(VirtualView);

	void OnPlatformDragCanceled(object? sender, EventArgs e)
	{
		if (sender is MauiRangeSlider platformView)
		{
			var view = VirtualView;
			UserInput.CancelDrag(view);
			platformView.ShowRange(RangeSliderValues.Create(view));
		}
	}
}