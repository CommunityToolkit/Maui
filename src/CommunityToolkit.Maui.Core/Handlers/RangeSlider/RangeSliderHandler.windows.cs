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
		platformView.GotFocus += OnPlatformGotFocus;
		platformView.LostFocus += OnPlatformLostFocus;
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
		platformView.GotFocus -= OnPlatformGotFocus;
		platformView.LostFocus -= OnPlatformLostFocus;

		base.DisconnectHandler(platformView);
	}

	// .NET MAUI waits for an answer to its focus request, and a Grid can't take the focus itself
	static void MapFocus(RangeSliderHandler handler, IRangeSlider view, object? args) => (args as FocusRequest)?.TrySetResult(handler.PlatformView.FocusLowerThumb());

	// .NET MAUI takes the focus only from a platform view that is a WinUI Control, and a Grid isn't one
	static void MapUnfocus(RangeSliderHandler handler, IRangeSlider view, object? args) => handler.PlatformView.RemoveFocus();

	static string GetThumbName(string? description, string thumbDescription) =>
		string.Join(", ", new[] { description, thumbDescription }.Where(static text => !string.IsNullOrEmpty(text)));

	// .NET MAUI follows only the focus of the platform view itself, and here a native slider inside it has the focus
	void OnPlatformGotFocus(object sender, Microsoft.UI.Xaml.RoutedEventArgs e) => VirtualView.IsFocused = PlatformView.IsAnyThumbFocused();

	// A slider keeps its FocusState when the user leaves the window, so its own state doesn't count here
	void OnPlatformLostFocus(object sender, Microsoft.UI.Xaml.RoutedEventArgs e) => VirtualView.IsFocused = PlatformView.IsAnyThumbFocused(ignoredSlider: e.OriginalSource);

	void OnPlatformDragStarted(object? sender, EventArgs e) => UserInput.StartDrag(VirtualView);

	void OnPlatformThumbMoved(object? sender, RangeSliderThumbMovedEventArgs e)
	{
		if (sender is MauiRangeSlider platformView)
		{
			var view = VirtualView;
			UserInput.MoveThumb(view, e.Thumb, e.Value);

			// Also when nothing was written, so that the thumb goes back to its place.
			// Not through the handler, which an app disconnects when it removes the control in its change handler.
			platformView.SetRange(RangeSliderValues.Create(view));
		}
	}

	void OnPlatformDragCompleted(object? sender, EventArgs e) => UserInput.CompleteDrag(VirtualView);

	void OnPlatformDragCanceled(object? sender, EventArgs e)
	{
		if (sender is MauiRangeSlider platformView)
		{
			var view = VirtualView;
			UserInput.CancelDrag(view);
			platformView.SetRange(RangeSliderValues.Create(view));
		}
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