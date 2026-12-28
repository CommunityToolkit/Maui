using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Maui.Core.Views;
using Microsoft.Maui.Platform;

namespace CommunityToolkit.Maui.Core.Handlers;

public partial class RangeSliderHandler
{
	readonly PlatformEventProxy platformEventProxy = new();

	/// <inheritdoc/>
	protected override MauiRangeSlider CreatePlatformView() => new();

	/// <inheritdoc/>
	protected override void ConnectHandler(MauiRangeSlider platformView)
	{
		base.ConnectHandler(platformView);
		platformEventProxy.Connect(this, platformView);
	}

	/// <inheritdoc/>
	protected override void DisconnectHandler(MauiRangeSlider platformView)
	{
		platformEventProxy.Disconnect(platformView);
		platformView.ForgetDrag();

		if (((IElementHandler)this).VirtualView is IRangeSlider view)
		{
			UserInput.CompleteDrag(view);
			view.IsFocused = false;
		}

		base.DisconnectHandler(platformView);
	}

	static string GetThumbLabel(string? description, string thumbDescription) =>
		string.Join(", ", new[] { description, thumbDescription }.Where(static text => !string.IsNullOrEmpty(text)));

	partial void UpdateRange(IRangeSlider view) => PlatformView.UpdateRange(RangeSliderValues.Create(view));

	partial void UpdateTracks(IRangeSlider view) => PlatformView.UpdateTracks(
		view.TrackColor?.ToPlatform(),
		view.SelectedRangeColor?.ToPlatform(),
		view.TrackThickness,
		view.SelectedRangeThickness,
		view.TrackCornerRadius,
		view.SelectedRangeCornerRadius);

	partial void UpdateThumbColors(IRangeSlider view) => PlatformView.UpdateThumbColors(view.LowerThumbColor?.ToPlatform(), view.UpperThumbColor?.ToPlatform());

	// ViewHandler.MapSemantics isn't called: it would make the container one accessibility element, which hides both thumbs
	partial void UpdateSemantics(IRangeSlider view)
	{
		var description = view.Semantics?.Description;
		var hint = view.Semantics?.Hint;

		PlatformView.UpdateThumbSemantics(RangeSliderThumb.Lower, GetThumbLabel(description, view.LowerThumbDescription ?? RangeSliderDefaults.LowerThumbDescription), hint);
		PlatformView.UpdateThumbSemantics(RangeSliderThumb.Upper, GetThumbLabel(description, view.UpperThumbDescription ?? RangeSliderDefaults.UpperThumbDescription), hint);
	}

	partial void UpdateIsEnabled(IRangeSlider view)
	{
		PlatformView.UpdateIsEnabled(view.IsEnabled);

		if (!view.IsEnabled)
		{
			UserInput.CompleteDrag(view);
		}
	}

	// The platform view keeps the delegates alive, so the handler must not be their target: the native view would keep the handler, the virtual
	// view and its binding context alive in a cycle that the garbage collector can't break
	sealed class PlatformEventProxy
	{
		WeakReference<RangeSliderHandler>? handlerReference;

		public void Connect(RangeSliderHandler handler, MauiRangeSlider platformView)
		{
			handlerReference = new(handler);
			platformView.ThumbDragStarted += OnThumbDragStarted;
			platformView.ThumbMoved += OnThumbMoved;
			platformView.ThumbDragCompleted += OnThumbDragCompleted;
			platformView.ThumbDragCanceled += OnThumbDragCanceled;
			platformView.FocusChanged += OnFocusChanged;
		}

		public void Disconnect(MauiRangeSlider platformView)
		{
			platformView.ThumbDragStarted -= OnThumbDragStarted;
			platformView.ThumbMoved -= OnThumbMoved;
			platformView.ThumbDragCompleted -= OnThumbDragCompleted;
			platformView.ThumbDragCanceled -= OnThumbDragCanceled;
			platformView.FocusChanged -= OnFocusChanged;
			handlerReference = null;
		}

		void OnThumbDragStarted(object? sender, EventArgs e)
		{
			if (TryGetHandler(out var handler, out var view))
			{
				handler.UserInput.StartDrag(view);
			}
		}

		void OnThumbMoved(object? sender, RangeSliderThumbMovedEventArgs e)
		{
			if (sender is MauiRangeSlider platformView && TryGetHandler(out var handler, out var view))
			{
				handler.UserInput.MoveThumb(view, e.Thumb, e.Value);

				// Not through the handler, which an app disconnects when it removes the control in its change handler
				platformView.UpdateRange(RangeSliderValues.Create(view));
			}
		}

		void OnThumbDragCompleted(object? sender, EventArgs e)
		{
			if (TryGetHandler(out var handler, out var view))
			{
				handler.UserInput.CompleteDrag(view);
			}
		}

		void OnThumbDragCanceled(object? sender, EventArgs e)
		{
			if (sender is MauiRangeSlider platformView && TryGetHandler(out var handler, out var view))
			{
				handler.UserInput.CancelDrag(view);
				platformView.UpdateRange(RangeSliderValues.Create(view));
			}
		}

		// .NET MAUI doesn't follow UIKit's focus for this view
		void OnFocusChanged(object? sender, EventArgs e)
		{
			if (sender is MauiRangeSlider platformView && TryGetHandler(out _, out var view))
			{
				view.IsFocused = platformView.Focused;
			}
		}

		bool TryGetHandler([NotNullWhen(true)] out RangeSliderHandler? handler, [NotNullWhen(true)] out IRangeSlider? view)
		{
			handler = handlerReference?.TryGetTarget(out var target) is true ? target : null;
			view = handler is null ? null : ((IElementHandler)handler).VirtualView as IRangeSlider;
			return view is not null;
		}
	}
}