using CommunityToolkit.Maui.Core.Views;

namespace CommunityToolkit.Maui.Core.Handlers;

public partial class RangeSliderHandler
{
	/// <inheritdoc/>
	protected override MauiRangeSlider CreatePlatformView() => new();

	/// <inheritdoc/>
	protected override void ConnectHandler(MauiRangeSlider platformView)
	{
		base.ConnectHandler(platformView);

		platformView.DragStarted += OnPlatformDragStarted;
		platformView.ThumbMoved += OnPlatformThumbMoved;
		platformView.DragCompleted += OnPlatformDragCompleted;
		platformView.DragCanceled += OnPlatformDragCanceled;
	}

	/// <inheritdoc/>
	protected override void DisconnectHandler(MauiRangeSlider platformView)
	{
		// While still subscribed, so that a drag ends with DragCompleted
		platformView.CompleteDrag();

		platformView.DragStarted -= OnPlatformDragStarted;
		platformView.ThumbMoved -= OnPlatformThumbMoved;
		platformView.DragCompleted -= OnPlatformDragCompleted;
		platformView.DragCanceled -= OnPlatformDragCanceled;

		base.DisconnectHandler(platformView);
	}

	// .NET MAUI waits for an answer to its focus request, and a Grid can't take the focus itself
	static void MapFocus(RangeSliderHandler handler, IRangeSlider view, object? args) => (args as FocusRequest)?.TrySetResult(handler.PlatformView.FocusLowerThumb());

	static string GetThumbName(string? description, string thumbDescription) =>
		string.IsNullOrEmpty(description) ? thumbDescription : $"{description}, {thumbDescription}";

	void OnPlatformDragStarted(object? sender, EventArgs e) => UserInput.StartDrag(VirtualView);

	void OnPlatformThumbMoved(object? sender, RangeSliderThumbMovedEventArgs e)
	{
		UserInput.MoveThumb(VirtualView, e.Thumb, e.Value);

		// Also when nothing was written, so that the thumb goes back to its place
		UpdateRange(VirtualView);
	}

	void OnPlatformDragCompleted(object? sender, EventArgs e) => UserInput.CompleteDrag(VirtualView);

	void OnPlatformDragCanceled(object? sender, EventArgs e)
	{
		UserInput.CancelDrag(VirtualView);
		UpdateRange(VirtualView);
	}

	partial void UpdateRange(IRangeSlider view)
	{
		PlatformView.SetRange(RangeSliderValues.Create(view));
	}

	partial void UpdateTracks(IRangeSlider view)
	{
		PlatformView.SetTrackColors(view.TrackColor, view.SelectedRangeColor);
		PlatformView.SetTrackShapes(view);
	}

	partial void UpdateThumbColors(IRangeSlider view)
	{
		PlatformView.SetThumbColors(view.LowerThumbColor, view.UpperThumbColor);
	}

	partial void UpdateSemantics(IRangeSlider view)
	{
		var description = view.Semantics?.Description;

		PlatformView.SetThumbSemantics(
			GetThumbName(description, view.LowerThumbDescription ?? RangeSliderDefaults.LowerThumbDescription),
			GetThumbName(description, view.UpperThumbDescription ?? RangeSliderDefaults.UpperThumbDescription),
			view.Semantics?.Hint);
	}

	partial void UpdateIsEnabled(IRangeSlider view)
	{
		PlatformView.AreSlidersEnabled = view.IsEnabled;
	}
}
