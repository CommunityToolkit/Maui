using Android.Content;
using CommunityToolkit.Maui.Core.Views;
using Microsoft.Maui.Handlers;

namespace CommunityToolkit.Maui.Core.Handlers;

public partial class RangeSliderHandler
{
	/// <inheritdoc/>
	public override Size GetDesiredSize(double widthConstraint, double heightConstraint) =>
		base.GetDesiredSize(double.IsInfinity(widthConstraint) ? RangeSliderDefaults.WidthWithoutLimit : widthConstraint, heightConstraint);

	// The view keeps the colors of the theme it was created in
	internal void OnAppThemeChanged()
	{
		if (((IElementHandler)this).PlatformView is MauiRangeSlider platformView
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

		platformView.ThumbMoved += HandleThumbMoved;
		platformView.DragStarted += HandleDragStarted;
		platformView.DragCompleted += HandleDragCompleted;
		platformView.DragCanceled += HandleDragCanceled;
	}

	/// <inheritdoc/>
	protected override void DisconnectHandler(MauiRangeSlider platformView)
	{
		platformView.ThumbMoved -= HandleThumbMoved;
		platformView.DragStarted -= HandleDragStarted;
		platformView.DragCompleted -= HandleDragCompleted;
		platformView.DragCanceled -= HandleDragCanceled;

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
		UpdateRange(view);
	}

	void HandleThumbMoved(object? sender, RangeSliderThumbMovedEventArgs e)
	{
		if (sender is MauiRangeSlider platformView)
		{
			var view = VirtualView;
			UserInput.MoveThumb(view, e.Thumb, e.Value);

			// Puts the thumb on its step, and follows an app that corrects a value in its change handler
			platformView.ShowRange(RangeSliderValues.Create(view));
		}
	}

	void HandleDragStarted(object? sender, EventArgs e) => UserInput.StartDrag(VirtualView);

	void HandleDragCompleted(object? sender, EventArgs e) => UserInput.CompleteDrag(VirtualView);

	void HandleDragCanceled(object? sender, EventArgs e)
	{
		if (sender is MauiRangeSlider platformView)
		{
			var view = VirtualView;
			UserInput.CancelDrag(view);
			platformView.ShowRange(RangeSliderValues.Create(view));
		}
	}
}
