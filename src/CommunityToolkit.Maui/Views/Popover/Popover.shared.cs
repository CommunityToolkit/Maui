using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Extensions;

namespace CommunityToolkit.Maui.Views;

/// <summary>
/// A view that appears next to an anchor view, above the page, and that the user can dismiss by tapping outside of it.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="Popover"/> uses the native anchored popover of each platform: a popover presentation on iOS and Mac Catalyst, a <c>PopupWindow</c> on Android and a <c>Flyout</c> on Windows.
/// </para>
/// <para>
/// While it is open, the <see cref="Popover"/> is in the logical tree of its anchor, so it inherits the <see cref="BindableObject.BindingContext"/>, the resources and the styles of the anchor, but not its <see cref="VisualElement.IsEnabled"/> or <see cref="VisualElement.InputTransparent"/>: a disabled anchor, such as a Button whose command is running, doesn't disable the popover.
/// Do not add a <see cref="Popover"/> to a layout.
/// </para>
/// <para>
/// One <see cref="Popover"/> at a time can be open in a window.
/// </para>
/// <para>
/// Calls from any thread run on the dispatcher of the anchor.
/// </para>
/// <para>
/// Large content needs a ScrollView, because the popover shrinks when it doesn't fit; see <see cref="PopoverOptions.Placement"/>.
/// </para>
/// </remarks>
public partial class Popover : ContentView
{
	static readonly ConditionalWeakTable<Window, Popover> openPopoverByWindow = new();

	Presentation? presentation;
	IPopoverResult? closedResult;

	/// <summary>
	/// Occurs when the <see cref="Popover"/> has appeared next to its anchor. Not raised when the popover closes before it finishes appearing.
	/// </summary>
	public event EventHandler? Opened;

	/// <summary>
	/// Occurs when the <see cref="Popover"/> has closed, with the <see cref="IPopoverResult"/> that says why, before the <see cref="Task"/> returned by <see cref="ShowAsync(View, PopoverOptions?, CancellationToken)"/> or <see cref="TryShowAsync(View, PopoverOptions?, CancellationToken)"/> completes.
	/// </summary>
	public event EventHandler<IPopoverResult>? Closed;

	/// <summary>
	/// Gets a value indicating whether the <see cref="Popover"/> is open: <see langword="true"/> from the call to <see cref="ShowAsync(View, PopoverOptions?, CancellationToken)"/> or <see cref="TryShowAsync(View, PopoverOptions?, CancellationToken)"/> until <see cref="Closed"/> is raised, or until the show fails, including while it appears and while it closes. Raises <see cref="BindableObject.PropertyChanged"/> when it changes, so it can be the source of a binding.
	/// </summary>
	public bool IsOpen => presentation is not null;

	internal Func<IPopoverPresenter> CreatePresenter { get; set; } = CreatePlatformPresenter;

	/// <summary>
	/// Shows the <see cref="Popover"/> next to <paramref name="anchor"/>, and returns why it closed once it has closed.
	/// </summary>
	/// <param name="anchor">The view the popover points at. It must be in a window, visible, with a width and height greater than zero, and at least partly inside the window. An anchor that has not been arranged yet, for example in its Loaded event, is waited for.</param>
	/// <param name="options">How the <see cref="Popover"/> is shown, or <see langword="null"/> for the default <see cref="PopoverOptions"/>.</param>
	/// <param name="token">Stops waiting for the <see cref="Popover"/> to close, without closing it. Canceled before the popover starts to appear, for example while an anchor that has not been arranged yet is waited for, it also keeps the popover from showing. Canceled while the popover appears, the wait ends once the popover has appeared, and the popover stays open.</param>
	/// <returns>The <see cref="IPopoverResult"/> that says why the <see cref="Popover"/> closed.</returns>
	/// <exception cref="ArgumentNullException">Thrown at the call when <paramref name="anchor"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The returned <see cref="Task"/> faults with <see cref="PopoverAnchorUnavailableException"/> when the anchor can't be used,
	/// <see cref="InvalidPopoverOperationException"/> when the popover is already open, has a parent, or another popover is open in that window,
	/// <see cref="OperationCanceledException"/> when <paramref name="token"/> is canceled, <see cref="PlatformNotSupportedException"/> on platforms without a native popover, and with the platform's exception when the native popover can't be shown.
	/// </remarks>
	public Task<IPopoverResult> ShowAsync(View anchor, PopoverOptions? options = null, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(anchor);
		var popoverOptions = options ?? new PopoverOptions();

		// UIKit and WinUI throw when a native popover is shown off the UI thread
		if (anchor.Dispatcher is IDispatcher dispatcher && dispatcher.IsDispatchRequired)
		{
			return dispatcher.DispatchAsync<IPopoverResult>(() => ShowAndWaitUntilClosedAsync(anchor, popoverOptions, token));
		}

		return ShowAndWaitUntilClosedAsync(anchor, popoverOptions, token);
	}

	/// <summary>
	/// Shows the <see cref="Popover"/> next to <paramref name="anchor"/>, and returns a <see cref="PopoverResultOrException"/>: the <see cref="IPopoverResult"/> once it has closed, or the exception that kept it from showing, instead of throwing it.
	/// </summary>
	/// <param name="anchor">The view the popover points at. It must be in a window, visible, with a width and height greater than zero, and at least partly inside the window. An anchor that has not been arranged yet, for example in its Loaded event, is waited for.</param>
	/// <param name="options">How the <see cref="Popover"/> is shown, or <see langword="null"/> for the default <see cref="PopoverOptions"/>.</param>
	/// <param name="token">Stops waiting for the <see cref="Popover"/> to close, without closing it. Canceled before the popover starts to appear, for example while an anchor that has not been arranged yet is waited for, it also keeps the popover from showing. Canceled while the popover appears, the wait ends once the popover has appeared, and the popover stays open.</param>
	/// <returns>The <see cref="IPopoverResult"/> that says why the <see cref="Popover"/> closed, or the exception that the operation failed with.</returns>
	/// <exception cref="ArgumentNullException">Thrown at the call when <paramref name="anchor"/> is <see langword="null"/>. Invalid arguments still throw.</exception>
	public Task<PopoverResultOrException> TryShowAsync(View anchor, PopoverOptions? options = null, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(anchor);

		return TryShowCoreAsync(anchor, options, token);
	}

	/// <summary>
	/// Closes the <see cref="Popover"/>. The <see cref="Task"/> completes when the native popover has closed.
	/// </summary>
	/// <param name="token">Cancels this call until it starts to close the popover. A close that has already started is not stopped.</param>
	/// <returns>A <see cref="Task"/> that completes when the <see cref="Popover"/> has closed.</returns>
	/// <remarks>
	/// <para>
	/// It is safe to call this method more than once, for example when the user taps a close button twice, or taps outside of the popover right before the app closes it.
	/// While the popover is closing, this method waits until it has closed. After the popover has closed, this method does nothing.
	/// The code after every call runs, so do work that must happen once, such as navigating to another page, after the task that <c>ShowAsync</c> returned completes.
	/// </para>
	/// <para>
	/// The <see cref="Task"/> faults with <see cref="InvalidPopoverOperationException"/> when the popover has not been shown or could not be shown,
	/// with <see cref="OperationCanceledException"/> when <paramref name="token"/> is canceled,
	/// and with the platform's exception when the native popover fails to close (the popover is closed anyway).
	/// </para>
	/// </remarks>
	public Task CloseAsync(CancellationToken token = default) => CloseAndGetResultAsync(null, token);

	/// <summary>
	/// Closes the <see cref="Popover"/> and returns a <see cref="PopoverResultOrException"/>: the <see cref="IPopoverResult"/> of the closed popover, or the exception that kept it from closing, instead of throwing it.
	/// </summary>
	/// <param name="token">Cancels this call until it starts to close the popover. A close that has already started is not stopped.</param>
	/// <returns>The <see cref="IPopoverResult"/> of the closed popover, or the exception that the operation failed with.</returns>
	/// <remarks>When the popover is already closing, this method waits until it has closed. It then returns the result that the popover closed with, as it does when the popover has already closed. The code after every call runs, so do work that must happen once, such as navigating to another page, after the task that <c>ShowAsync</c> returned completes.</remarks>
	public Task<PopoverResultOrException> TryCloseAsync(CancellationToken token = default) => TryCloseCoreAsync(null, token);

	internal Color? GetSolidBackgroundColor() => Background is SolidColorBrush { Color: Color color } ? color : BackgroundColor;

	private protected Task<IPopoverResult> CloseAndGetResultAsync(object? closeResult, CancellationToken token)
	{
		if (Dispatcher is IDispatcher dispatcher && dispatcher.IsDispatchRequired)
		{
			return dispatcher.DispatchAsync<IPopoverResult>(() => CloseAndWaitUntilClosedAsync(closeResult, token));
		}

		return CloseAndWaitUntilClosedAsync(closeResult, token);
	}

	async Task<PopoverResultOrException> TryCloseCoreAsync(object? closeResult, CancellationToken token)
	{
		try
		{
			return await CloseAndGetResultAsync(closeResult, token);
		}
		catch (Exception exception)
		{
			return exception;
		}
	}

	private protected virtual IPopoverResult CreateResult(PopoverCloseReason closeReason, object? closeResult) => new PopoverResult(closeReason);

	static IPopoverPresenter CreatePlatformPresenter() => new PopoverPresenter();

	static bool IsRightToLeft(View anchor) => ((IVisualElementController)anchor).EffectiveFlowDirection.HasFlag(EffectiveFlowDirection.RightToLeft);

	static async Task HideAfterShowAsync(Presentation current)
	{
		try
		{
			await current.ShowTask;
		}
		catch (Exception)
		{
			// ShowAndWaitUntilClosedAsync reports the failed show; a popover that never appeared has nothing to hide
			return;
		}

		await current.Presenter.HideAsync();
	}

	async Task<PopoverResultOrException> TryShowCoreAsync(View anchor, PopoverOptions? options, CancellationToken token)
	{
		try
		{
			return await ShowAsync(anchor, options, token);
		}
		catch (Exception exception)
		{
			return exception;
		}
	}

	async Task<IPopoverResult> ShowAndWaitUntilClosedAsync(View anchor, PopoverOptions options, CancellationToken token)
	{
		// Cleared before the checks below, so that a close after a show that fails them does not return the result of an earlier show
		closedResult = null;

		token.ThrowIfCancellationRequested();

		if (presentation is not null)
		{
			throw new InvalidPopoverOperationException("The popover is already open.");
		}

		if (Parent is not null)
		{
			throw new InvalidPopoverOperationException("A popover cannot be shown while it has a parent. Do not add a popover to a layout.");
		}

		var mustWaitForFirstArrange = PopoverAnchorAvailabilityExtensions.IsWaitingForFirstArrange(anchor);
		var sharedAvailability = PopoverAnchorAvailabilityExtensions.GetSharedAnchorAvailability(anchor);
		if (!mustWaitForFirstArrange && sharedAvailability is not PopoverAnchorAvailability.Available)
		{
			throw sharedAvailability.CreateException();
		}

		var anchorWindow = anchor.Window ?? throw PopoverAnchorAvailability.NotInWindow.CreateException();
		if (openPopoverByWindow.TryGetValue(anchorWindow, out _))
		{
			throw new InvalidPopoverOperationException("Another popover is already open in the window of the anchor.");
		}

		var popoverPresenter = CreatePresenter();
		if (!mustWaitForFirstArrange)
		{
			ThrowIfAnchorUnavailable(anchor, popoverPresenter);
		}

		var current = new Presentation(anchor, anchorWindow, popoverPresenter);
		presentation = current;
		openPopoverByWindow.AddOrUpdate(anchorWindow, this);

		try
		{
			// The anchor gives the popover its BindingContext, resources and styles, as a parent in a layout would
			anchor.AddLogicalChild(current.LogicalParent);
			current.LogicalParent.AddLogicalChild(this);

			// Raised once the window and the anchor are taken, inside this try, so a handler that throws or closes the popover leaves nothing taken
			OnPropertyChanged(nameof(IsOpen));

			// An app handler raised by AddLogicalChild can close the popover before the presenter starts, and a closed popover must not be watched
			if (ReferenceEquals(presentation, current))
			{
				WatchAnchor(current);

				if (mustWaitForFirstArrange)
				{
					await WaitForFirstArrangeAsync(current, token);
				}

				// A close, or the destruction of the window, can complete the presentation during the wait or between the anchor's arrange and this continuation
				if (ReferenceEquals(presentation, current))
				{
					// The token can be canceled after the anchor's arrange ends the wait, or by an IsOpen handler, before the popover starts to appear
					token.ThrowIfCancellationRequested();

					if (mustWaitForFirstArrange)
					{
						ThrowIfAnchorUnavailable(anchor, popoverPresenter);
					}

					current.ShowTask = popoverPresenter.ShowAsync(new PopoverPresentationRequest(
						this,
						anchor,
						options,
						IsRightToLeft(anchor),
						closeReason => CompleteAfterNativePopoverClosed(current, closeReason),
						() => CloseAutomatically(current, PopoverCloseReason.AnchorUnavailable),
						token));
					await current.ShowTask;
				}
			}
		}
		catch (Exception exception) when (current.ClosedSource.Task.IsCompleted)
		{
			// The popover closed while it was being shown, for example because its window was destroyed: its result says how, so the failed show is only traced
			Trace.WriteLine($"The popover closed while it was being shown: {exception}");
		}
		catch
		{
			try
			{
				ReleaseAnchorAndWindow(current);
			}
			finally
			{
				// Ends the wait of every CloseAsync that was called while the popover was being shown
				current.ClosedSource.TrySetResult(null);
			}

			throw;
		}

		if (ReferenceEquals(presentation, current) && current.CloseReason is null)
		{
			Opened?.Invoke(this, EventArgs.Empty);
		}

		// Like ShowPopupAsync, a canceled token stops the wait only: the popover stays open until it is closed
		return await WaitUntilClosedAsync(current, token);
	}

	static async Task<IPopoverResult> WaitUntilClosedAsync(Presentation current, CancellationToken token) =>
		await current.ClosedSource.Task.WaitAsync(token) ?? throw new InvalidPopoverOperationException("The popover closed because it could not be shown.");

	static void ThrowIfAnchorUnavailable(View anchor, IPopoverPresenter popoverPresenter)
	{
		var sharedAvailability = PopoverAnchorAvailabilityExtensions.GetSharedAnchorAvailability(anchor);
		if (sharedAvailability is not PopoverAnchorAvailability.Available)
		{
			throw sharedAvailability.CreateException();
		}

		var nativeAvailability = popoverPresenter.GetAnchorAvailability(anchor);
		if (nativeAvailability is not PopoverAnchorAvailability.Available)
		{
			throw nativeAvailability.CreateException();
		}
	}

	static async Task WaitForFirstArrangeAsync(Presentation current, CancellationToken token)
	{
		var arrangedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		current.FirstArrangeSource = arrangedSource;

		void OnAnchorSizeChanged(object? sender, EventArgs e)
		{
			if (current.Anchor.Width >= 0 && current.Anchor.Height >= 0)
			{
				arrangedSource.TrySetResult();
			}
		}

		current.Anchor.SizeChanged += OnAnchorSizeChanged;
		using var tokenRegistration = token.Register(() => arrangedSource.TrySetCanceled(token));

		try
		{
			// The arrange can finish between the availability check and the subscription
			OnAnchorSizeChanged(current.Anchor, EventArgs.Empty);
			await arrangedSource.Task;
		}
		finally
		{
			current.Anchor.SizeChanged -= OnAnchorSizeChanged;
			current.FirstArrangeSource = null;
		}
	}

	async Task<IPopoverResult> CloseAndWaitUntilClosedAsync(object? closeResult, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();

		// Closing a popover again is not an error: users tap a button twice, or tap outside right before the app closes the popover, and an exception would crash an async void caller
		if (presentation is not Presentation current)
		{
			return closedResult ?? throw new InvalidPopoverOperationException("The popover is not open.");
		}

		if (current.CloseReason is not null)
		{
			return await WaitUntilClosedAsync(current, token);
		}

		current.CloseReason = PopoverCloseReason.ClosedByApp;
		current.CloseResult = closeResult;

		if (current.FirstArrangeSource is not null)
		{
			// Nothing is shown yet, so there is nothing to hide
			Complete(current, PopoverCloseReason.ClosedByApp);
		}
		else
		{
			await HideAndCompleteAsync(current);
		}

		return await WaitUntilClosedAsync(current, CancellationToken.None);
	}

	async Task HideAndCompleteAsync(Presentation current)
	{
		try
		{
			await GetOrStartHideAsync(current);
		}
		finally
		{
			// ShowAndWaitUntilClosedAsync releases and reports a failed show, whichever continuation of ShowTask runs first
			if (current.ShowTask.IsCompletedSuccessfully)
			{
				// A close that has started always ends closed: a failed native hide would otherwise keep the window slot taken
				Complete(current, current.CloseReason ?? PopoverCloseReason.Unknown);
			}
		}
	}

	// Faults are not left to SafeFireAndForget, which can't catch them on iOS and Mac Catalyst when this library is built in Debug (dotnet/runtime#137632)
	static async Task WaitForHideAndTraceFaultAsync(Task hideTask, PopoverCloseReason closeReason)
	{
		try
		{
			await hideTask.ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			Trace.WriteLine($"The popover could not be hidden after it closed with {closeReason}: {exception}");
		}
	}

	Task GetOrStartHideAsync(Presentation current) => current.HideTask ??= HideAfterShowAsync(current);

	void WatchAnchor(Presentation current)
	{
		current.Anchor.Unloaded += OnAnchorUnloaded;
		current.Window.Destroying += OnWindowDestroying;

		for (Element? element = current.Anchor; element is not null; element = element.Parent)
		{
			if (element is VisualElement visualElement)
			{
				visualElement.PropertyChanged += OnWatchedElementPropertyChanged;
				current.WatchedElements.Add(visualElement);
			}
		}
	}

	void CloseAutomatically(Presentation current, PopoverCloseReason closeReason)
	{
		if (!ReferenceEquals(presentation, current) || current.CloseReason is not null)
		{
			return;
		}

		current.CloseReason = closeReason;
		WaitForHideAndTraceFaultAsync(HideAndCompleteAsync(current), closeReason).SafeFireAndForget(static exception => Trace.WriteLine(exception));
	}

	void CompleteAfterNativePopoverClosed(Presentation current, PopoverCloseReason closeReason)
	{
		// A close that is already running completes with its own reason, and its hide succeeds on a native popover that is already gone
		if (ReferenceEquals(presentation, current) && current.CloseReason is null)
		{
			Complete(current, closeReason);
		}
	}

	void Complete(Presentation current, PopoverCloseReason closeReason)
	{
		if (!ReferenceEquals(presentation, current))
		{
			return;
		}

		var result = CreateResult(closeReason, closeReason is PopoverCloseReason.ClosedByApp ? current.CloseResult : null);

		// Before the IsOpen and Closed handlers run, so that a CloseAsync in one of them finds the popover closed
		closedResult = result;

		try
		{
			ReleaseAnchorAndWindow(current);
			Closed?.Invoke(this, result);
		}
		finally
		{
			// Ends the wait without an error: the show finds the popover released and awaits this result, so it doesn't matter when its continuation runs
			current.FirstArrangeSource?.TrySetResult();
			current.ClosedSource.TrySetResult(result);
		}
	}

	void ReleaseAnchorAndWindow(Presentation current)
	{
		if (ReferenceEquals(presentation, current))
		{
			presentation = null;
		}

		current.Window.Destroying -= OnWindowDestroying;
		if (openPopoverByWindow.TryGetValue(current.Window, out var openPopover) && openPopover == this)
		{
			openPopoverByWindow.Remove(current.Window);
		}

		current.Anchor.Unloaded -= OnAnchorUnloaded;
		foreach (var watchedElement in current.WatchedElements)
		{
			watchedElement.PropertyChanged -= OnWatchedElementPropertyChanged;
		}

		current.WatchedElements.Clear();

		// The native popover holds the platform view of the content: without disconnecting, the handlers would keep the popover and the anchor alive
		this.DisconnectHandlers();

		current.LogicalParent.RemoveLogicalChild(this);
		current.Anchor.RemoveLogicalChild(current.LogicalParent);

		// Raised once everything is released, so a handler can show this or another popover in the window again
		OnPropertyChanged(nameof(IsOpen));
	}

	void OnAnchorUnloaded(object? sender, EventArgs e)
	{
		if (presentation is not Presentation current)
		{
			return;
		}

		if (current.FirstArrangeSource is TaskCompletionSource firstArrangeSource)
		{
			firstArrangeSource.TrySetException(PopoverAnchorAvailability.NotInWindow.CreateException());
		}
		else
		{
			CloseAutomatically(current, PopoverCloseReason.AnchorUnloaded);
		}
	}

	void OnWatchedElementPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (presentation is not Presentation current)
		{
			return;
		}

		var isHidden = e.PropertyName == VisualElement.IsVisibleProperty.PropertyName && sender is VisualElement { IsVisible: false };

		if (current.FirstArrangeSource is TaskCompletionSource firstArrangeSource)
		{
			// A hidden anchor is never arranged, so the wait would never end
			if (isHidden)
			{
				firstArrangeSource.TrySetException(PopoverAnchorAvailability.Hidden.CreateException());
			}

			return;
		}

		var isAnchorWithoutSize = ReferenceEquals(sender, current.Anchor)
			&& (e.PropertyName == VisualElement.WidthProperty.PropertyName || e.PropertyName == VisualElement.HeightProperty.PropertyName)
			&& (current.Anchor.Width <= 0 || current.Anchor.Height <= 0);

		if (isHidden || isAnchorWithoutSize)
		{
			CloseAutomatically(current, PopoverCloseReason.AnchorUnavailable);
		}
	}

	void OnWindowDestroying(object? sender, EventArgs e)
	{
		if (presentation is not Presentation current)
		{
			return;
		}

		var hideTask = current.FirstArrangeSource is null ? GetOrStartHideAsync(current) : Task.CompletedTask;

		// The window is going away, so complete now rather than after a hide that the platform may never finish
		Complete(current, PopoverCloseReason.WindowDestroyed);

		WaitForHideAndTraceFaultAsync(hideTask, PopoverCloseReason.WindowDestroyed).SafeFireAndForget(static exception => Trace.WriteLine(exception));
	}

	// One per ShowAsync call: comparing it with the current one is the generation guard
	sealed class Presentation(View anchor, Window window, IPopoverPresenter presenter)
	{
		public View Anchor { get; } = anchor;

		public Window Window { get; } = window;

		public IPopoverPresenter Presenter { get; } = presenter;

		// The result is null when the popover could not be shown
		public TaskCompletionSource<IPopoverResult?> ClosedSource { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task ShowTask { get; set; } = Task.CompletedTask;

		public Task? HideTask { get; set; }

		public TaskCompletionSource? FirstArrangeSource { get; set; }

		public PopoverCloseReason? CloseReason { get; set; }

		public object? CloseResult { get; set; }

		public List<VisualElement> WatchedElements { get; } = [];

		public PopoverLogicalParent LogicalParent { get; } = new();
	}

	// MAUI passes a disabled parent's IsEnabled, and a layout's cascading InputTransparent, to its children: this parent is always enabled and is not a layout.
	// A VisualElement, because Window and FlowDirection pass only through VisualElements
	sealed partial class PopoverLogicalParent : VisualElement
	{
		protected override bool IsEnabledCore => true;
	}
}

/// <summary>
/// A <see cref="Popover"/> that returns a value of type <typeparamref name="T"/> when the app closes it.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
public partial class Popover<T> : Popover
{
	/// <summary>
	/// Shows the <see cref="Popover{T}"/> next to <paramref name="anchor"/>, and returns why it closed and its value once it has closed.
	/// </summary>
	/// <param name="anchor">The view the popover points at. It must be in a window, visible, with a width and height greater than zero, and at least partly inside the window. An anchor that has not been arranged yet, for example in its Loaded event, is waited for.</param>
	/// <param name="options">How the <see cref="Popover{T}"/> is shown, or <see langword="null"/> for the default <see cref="PopoverOptions"/>.</param>
	/// <param name="token">Stops waiting for the <see cref="Popover{T}"/> to close, without closing it. Canceled before the popover starts to appear, for example while an anchor that has not been arranged yet is waited for, it also keeps the popover from showing. Canceled while the popover appears, the wait ends once the popover has appeared, and the popover stays open.</param>
	/// <returns>The <see cref="IPopoverResult{T}"/> that says why the <see cref="Popover{T}"/> closed, with the value passed to <c>CloseAsync(T result)</c>.</returns>
	/// <exception cref="ArgumentNullException">Thrown at the call when <paramref name="anchor"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The returned <see cref="Task"/> faults with <see cref="PopoverAnchorUnavailableException"/> when the anchor can't be used,
	/// <see cref="InvalidPopoverOperationException"/> when the popover is already open, has a parent, or another popover is open in that window,
	/// <see cref="OperationCanceledException"/> when <paramref name="token"/> is canceled, <see cref="PlatformNotSupportedException"/> on platforms without a native popover, and with the platform's exception when the native popover can't be shown.
	/// </remarks>
	public new Task<IPopoverResult<T>> ShowAsync(View anchor, PopoverOptions? options = null, CancellationToken token = default)
	{
		var resultTask = base.ShowAsync(anchor, options, token);
		return CastResultAsync(resultTask);
	}

	/// <summary>
	/// Shows the <see cref="Popover{T}"/> next to <paramref name="anchor"/>, and returns a <see cref="PopoverResultOrException{T}"/>: the <see cref="IPopoverResult{T}"/> once it has closed, or the exception that kept it from showing, instead of throwing it.
	/// </summary>
	/// <param name="anchor">The view the popover points at. It must be in a window, visible, with a width and height greater than zero, and at least partly inside the window. An anchor that has not been arranged yet, for example in its Loaded event, is waited for.</param>
	/// <param name="options">How the <see cref="Popover{T}"/> is shown, or <see langword="null"/> for the default <see cref="PopoverOptions"/>.</param>
	/// <param name="token">Stops waiting for the <see cref="Popover{T}"/> to close, without closing it. Canceled before the popover starts to appear, for example while an anchor that has not been arranged yet is waited for, it also keeps the popover from showing. Canceled while the popover appears, the wait ends once the popover has appeared, and the popover stays open.</param>
	/// <returns>The <see cref="IPopoverResult{T}"/> that says why the <see cref="Popover{T}"/> closed, or the exception that the operation failed with.</returns>
	/// <exception cref="ArgumentNullException">Thrown at the call when <paramref name="anchor"/> is <see langword="null"/>. Invalid arguments still throw.</exception>
	public new Task<PopoverResultOrException<T>> TryShowAsync(View anchor, PopoverOptions? options = null, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(anchor);

		return TryShowCoreAsync(anchor, options, token);
	}

	/// <summary>
	/// Closes the <see cref="Popover{T}"/> with <paramref name="result"/>.
	/// </summary>
	/// <param name="result">The value that <see cref="IPopoverResult{T}.Result"/> returns.</param>
	/// <param name="token">Cancels this call until it starts to close the popover. A close that has already started is not stopped.</param>
	/// <returns>A <see cref="Task"/> that completes when the <see cref="Popover{T}"/> has closed.</returns>
	/// <remarks>
	/// <para>
	/// It is safe to call this method more than once, for example when the user taps a close button twice, or taps outside of the popover right before the app closes it.
	/// While the popover is closing, this method waits until it has closed. After the popover has closed, this method does nothing. The popover returns the result of the call that closed it, and ignores <paramref name="result"/> of the other calls.
	/// The code after every call runs, so do work that must happen once, such as navigating to another page, after the task that <c>ShowAsync</c> returned completes.
	/// </para>
	/// <para>
	/// The <see cref="Task"/> faults with <see cref="InvalidPopoverOperationException"/> when the popover has not been shown or could not be shown,
	/// with <see cref="OperationCanceledException"/> when <paramref name="token"/> is canceled,
	/// and with the platform's exception when the native popover fails to close (the popover is closed anyway).
	/// </para>
	/// </remarks>
	public Task CloseAsync(T result, CancellationToken token = default) => CloseAndGetResultAsync(result, token);

	/// <summary>
	/// Closes the <see cref="Popover{T}"/> without a value: <see cref="IPopoverResult{T}.Result"/> is <see langword="default"/>.
	/// </summary>
	/// <param name="token">Cancels this call until it starts to close the popover. A close that has already started is not stopped.</param>
	/// <returns>A <see cref="Task"/> that completes when the <see cref="Popover{T}"/> has closed.</returns>
	/// <remarks>It is safe to call this method more than once, as <see cref="Popover.CloseAsync(CancellationToken)"/> describes. Declared on <see cref="Popover{T}"/> so that a call with only a <see cref="CancellationToken"/>, for example on a <c>Popover&lt;object&gt;</c>, uses it as the token, not as the result.</remarks>
	public new Task CloseAsync(CancellationToken token = default) => base.CloseAsync(token);

	/// <summary>
	/// Closes the <see cref="Popover{T}"/> with <paramref name="result"/> and returns a <see cref="PopoverResultOrException{T}"/> instead of throwing.
	/// </summary>
	/// <param name="result">The value that <see cref="IPopoverResult{T}.Result"/> returns.</param>
	/// <param name="token">Cancels this call until it starts to close the popover. A close that has already started is not stopped.</param>
	/// <returns>The <see cref="IPopoverResult{T}"/> of the closed popover, or the exception that the operation failed with.</returns>
	/// <remarks>When the popover is already closing, this method waits until it has closed. It then returns the result that the popover closed with, as it does when the popover has already closed, and ignores <paramref name="result"/>. The code after every call runs, so do work that must happen once, such as navigating to another page, after the task that <c>ShowAsync</c> returned completes.</remarks>
	public Task<PopoverResultOrException<T>> TryCloseAsync(T result, CancellationToken token = default) => TryCloseCoreAsync(result, token);

	/// <summary>
	/// Closes the <see cref="Popover{T}"/> without a value and returns a <see cref="PopoverResultOrException{T}"/> instead of throwing.
	/// </summary>
	/// <param name="token">Cancels this call until it starts to close the popover. A close that has already started is not stopped.</param>
	/// <returns>The <see cref="IPopoverResult{T}"/> of the closed popover, or the exception that the operation failed with.</returns>
	/// <remarks>When the popover is already closing, this method waits until it has closed. It then returns the result that the popover closed with, as it does when the popover has already closed. The code after every call runs, so do work that must happen once, such as navigating to another page, after the task that <c>ShowAsync</c> returned completes.</remarks>
	public new Task<PopoverResultOrException<T>> TryCloseAsync(CancellationToken token = default) => TryCloseCoreAsync(null, token);

	private protected override IPopoverResult CreateResult(PopoverCloseReason closeReason, object? closeResult) =>
		new PopoverResult<T>(closeReason, closeResult is T value ? value : default);

	static async Task<IPopoverResult<T>> CastResultAsync(Task<IPopoverResult> resultTask) => (IPopoverResult<T>)await resultTask;

	async Task<PopoverResultOrException<T>> TryShowCoreAsync(View anchor, PopoverOptions? options, CancellationToken token)
	{
		try
		{
			return await ShowAsync(anchor, options, token);
		}
		catch (Exception exception)
		{
			return exception;
		}
	}

	async Task<PopoverResultOrException<T>> TryCloseCoreAsync(object? closeResult, CancellationToken token)
	{
		try
		{
			return (IPopoverResult<T>)await CloseAndGetResultAsync(closeResult, token);
		}
		catch (Exception exception)
		{
			return exception;
		}
	}
}

/// <summary>
/// An <see cref="InvalidOperationException"/> thrown when an operation is not valid for the current state of a <see cref="Popover"/>, for example showing a popover that is already open.
/// </summary>
/// <param name="message">The message that describes the error.</param>
public class InvalidPopoverOperationException(in string message) : InvalidOperationException(message);

/// <summary>
/// Thrown when a <see cref="Popover"/> can't be shown because its anchor can't be used: it is not in a window, without a size, hidden, or entirely outside its window.
/// </summary>
/// <param name="message">The message that describes the error.</param>
public sealed class PopoverAnchorUnavailableException(in string message) : InvalidPopoverOperationException(message);

#if ANDROID || IOS || MACCATALYST || WINDOWS
public partial class Popover : IView
{
	// The presenter paints a solid color under the body and the arrow, so .NET MAUI painting it on the content too would make a translucent body more opaque than the arrow.
	// Gradients, which the presenter can't paint, stay with .NET MAUI
	Paint? IView.Background => Background is not SolidColorBrush && !Brush.IsNullOrEmpty(Background) ? Background : null;

	// The presenter fades the whole native popover, body and arrow included, so .NET MAUI fading the content too would fade it twice
	double IView.Opacity => 1;
}
#endif