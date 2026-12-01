using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace CommunityToolkit.Maui.Views;

/// <summary>
/// A view that appears next to an anchor view, above the page, and that the user can dismiss by tapping outside of it.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="Popover"/> uses the native anchored popover of each platform: a popover presentation on iOS and Mac Catalyst, a <c>PopupWindow</c> on Android and a <c>Flyout</c> on Windows.
/// </para>
/// <para>
/// While it is open, the <see cref="Popover"/> is a logical child of its anchor, so it inherits the <see cref="BindableObject.BindingContext"/>, the resources and the styles of the anchor.
/// Do not add a <see cref="Popover"/> to a layout.
/// </para>
/// <para>
/// One <see cref="Popover"/> at a time can be open in a window.
/// </para>
/// </remarks>
public partial class Popover : ContentView
{
	static readonly ConditionalWeakTable<Window, Popover> openPopoverByWindow = new();

	TaskCompletionSource<PopoverResult>? closedSource;
	IPopoverPresenter? presenter;
	View? anchor;
	Window? window;
	bool isClosing;

	/// <summary>
	/// Occurs when the <see cref="Popover"/> has appeared next to its anchor.
	/// </summary>
	public event EventHandler? Opened;

	/// <summary>
	/// Occurs when the <see cref="Popover"/> has closed, before the <see cref="Task"/> returned by <see cref="ShowAsync(View, PopoverOptions?, CancellationToken)"/> completes.
	/// </summary>
	public event EventHandler<PopoverResult>? Closed;

	/// <summary>
	/// Gets a value indicating whether the <see cref="Popover"/> is open.
	/// </summary>
	public bool IsOpen => closedSource is not null;

	internal Func<IPopoverPresenter> CreatePresenter { get; set; } = CreatePlatformPresenter;

	/// <summary>
	/// Shows the <see cref="Popover"/> next to <paramref name="anchor"/>, and returns when it has closed.
	/// </summary>
	/// <param name="anchor">The view next to which the <see cref="Popover"/> appears. It must be in a window.</param>
	/// <param name="options">How the <see cref="Popover"/> is shown, or <see langword="null"/> to use the default <see cref="PopoverOptions"/>.</param>
	/// <param name="token">Stops waiting for the <see cref="Popover"/> to close. Canceling it does not close the <see cref="Popover"/>.</param>
	/// <returns>The <see cref="PopoverResult"/> that says why the <see cref="Popover"/> closed.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="anchor"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// The <see cref="Popover"/> is already open or has a parent, <paramref name="anchor"/> is not in a window, or another <see cref="Popover"/> is open in that window.
	/// </exception>
	public Task<PopoverResult> ShowAsync(View anchor, PopoverOptions? options = null, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(anchor);
		token.ThrowIfCancellationRequested();

		if (IsOpen)
		{
			throw new InvalidOperationException("The popover is already open.");
		}

		if (Parent is not null)
		{
			throw new InvalidOperationException("A popover cannot be shown while it has a parent. Do not add a popover to a layout.");
		}

		var anchorWindow = anchor.Window ?? throw new InvalidOperationException("The anchor must be in a window.");
		if (openPopoverByWindow.TryGetValue(anchorWindow, out _))
		{
			throw new InvalidOperationException("Another popover is already open in the window of the anchor.");
		}

		return ShowAndWaitUntilClosedAsync(anchor, anchorWindow, options ?? new PopoverOptions(), token);
	}

	/// <summary>
	/// Closes the <see cref="Popover"/>.
	/// </summary>
	/// <param name="token">Cancels the close.</param>
	/// <returns>A <see cref="Task"/> that completes when the <see cref="Popover"/> has closed.</returns>
	/// <exception cref="InvalidOperationException">The <see cref="Popover"/> is not open, or is already closing.</exception>
	public Task CloseAsync(CancellationToken token = default)
	{
		token.ThrowIfCancellationRequested();
		ThrowIfNotOpenOrAlreadyClosing();

		return HideAndCompleteAsync(PopoverCloseReason.ClosedByApp, token);
	}

	private protected virtual PopoverResult CreateResult(PopoverCloseReason closeReason) => new(closeReason);

	private protected void ThrowIfNotOpenOrAlreadyClosing()
	{
		if (!IsOpen || isClosing)
		{
			throw new InvalidOperationException("The popover is not open.");
		}
	}

	static IPopoverPresenter CreatePlatformPresenter() => new PopoverPresenter();

	async Task<PopoverResult> ShowAndWaitUntilClosedAsync(View anchor, Window anchorWindow, PopoverOptions options, CancellationToken token)
	{
		var popoverPresenter = CreatePresenter();
		var source = new TaskCompletionSource<PopoverResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		closedSource = source;
		presenter = popoverPresenter;
		this.anchor = anchor;
		window = anchorWindow;
		openPopoverByWindow.AddOrUpdate(anchorWindow, this);

		// The anchor gives the popover its BindingContext, resources and styles, as a parent in a layout would
		anchor.AddLogicalChild(this);
		anchor.Unloaded += OnAnchorUnloaded;
		anchorWindow.Destroying += OnWindowDestroying;

		try
		{
			await popoverPresenter.ShowAsync(this, anchor, options, CompleteDismissedByUser, token);
		}
		catch
		{
			ReleaseAnchorAndWindow();
			closedSource = null;
			throw;
		}

		if (closedSource == source)
		{
			Opened?.Invoke(this, EventArgs.Empty);
		}

		// Like ShowPopupAsync, a canceled token stops the wait only: the popover stays open until it is closed
		return await source.Task.WaitAsync(token);
	}

	async Task HideAndCompleteAsync(PopoverCloseReason closeReason, CancellationToken token)
	{
		if (presenter is not IPopoverPresenter popoverPresenter)
		{
			return;
		}

		isClosing = true;
		try
		{
			await popoverPresenter.HideAsync(token);
		}
		catch
		{
			isClosing = false;
			throw;
		}

		Complete(closeReason);
	}

	void CompleteDismissedByUser() => Complete(PopoverCloseReason.DismissedByUser);

	void Complete(PopoverCloseReason closeReason)
	{
		if (closedSource is not TaskCompletionSource<PopoverResult> source)
		{
			return;
		}

		var result = CreateResult(closeReason);

		closedSource = null;
		isClosing = false;
		ReleaseAnchorAndWindow();

		try
		{
			Closed?.Invoke(this, result);
		}
		finally
		{
			source.TrySetResult(result);
		}
	}

	void ReleaseAnchorAndWindow()
	{
		if (window is Window anchorWindow)
		{
			anchorWindow.Destroying -= OnWindowDestroying;
			if (openPopoverByWindow.TryGetValue(anchorWindow, out var openPopover) && openPopover == this)
			{
				openPopoverByWindow.Remove(anchorWindow);
			}
		}

		// The native popover holds the platform view of the content: without disconnecting, the handlers would keep the popover and the anchor alive
		this.DisconnectHandlers();

		if (anchor is View popoverAnchor)
		{
			popoverAnchor.Unloaded -= OnAnchorUnloaded;
			popoverAnchor.RemoveLogicalChild(this);
		}

		anchor = null;
		window = null;
		presenter = null;
	}

	async void OnAnchorUnloaded(object? sender, EventArgs e)
	{
		if (!IsOpen || isClosing)
		{
			return;
		}

		try
		{
			await HideAndCompleteAsync(PopoverCloseReason.AnchorUnloaded, CancellationToken.None);
		}
		catch (Exception exception)
		{
			Trace.WriteLine($"The popover could not be hidden after its anchor was unloaded: {exception}");
			Complete(PopoverCloseReason.AnchorUnloaded);
		}
	}

	async void OnWindowDestroying(object? sender, EventArgs e)
	{
		if (!IsOpen || presenter is not IPopoverPresenter popoverPresenter)
		{
			return;
		}

		// The window is going away, so complete now rather than after a hide that the platform may never finish
		var hideTask = popoverPresenter.HideAsync(CancellationToken.None);
		Complete(PopoverCloseReason.WindowDestroyed);

		try
		{
			await hideTask;
		}
		catch (Exception exception)
		{
			Trace.WriteLine($"The popover could not be hidden while its window was destroyed: {exception}");
		}
	}
}

/// <summary>
/// A <see cref="Popover"/> that returns a result of type <typeparamref name="T"/> when it closes.
/// </summary>
/// <typeparam name="T">The type of the result.</typeparam>
public partial class Popover<T> : Popover
{
	T? result;

	/// <summary>
	/// Shows the <see cref="Popover{T}"/> next to <paramref name="anchor"/>, and returns when it has closed.
	/// </summary>
	/// <param name="anchor">The view next to which the <see cref="Popover{T}"/> appears. It must be in a window.</param>
	/// <param name="options">How the <see cref="Popover{T}"/> is shown, or <see langword="null"/> to use the default <see cref="PopoverOptions"/>.</param>
	/// <param name="token">Stops waiting for the <see cref="Popover{T}"/> to close. Canceling it does not close the <see cref="Popover{T}"/>.</param>
	/// <returns>The <see cref="PopoverResult{T}"/> that says why the <see cref="Popover{T}"/> closed, with the result passed to <see cref="CloseAsync(T, CancellationToken)"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="anchor"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// The <see cref="Popover{T}"/> is already open or has a parent, <paramref name="anchor"/> is not in a window, or another <see cref="Popover"/> is open in that window.
	/// </exception>
	public new Task<PopoverResult<T>> ShowAsync(View anchor, PopoverOptions? options = null, CancellationToken token = default)
	{
		var resultTask = base.ShowAsync(anchor, options, token);
		return CastResultAsync(resultTask);
	}

	/// <summary>
	/// Closes the <see cref="Popover{T}"/> with <paramref name="result"/>.
	/// </summary>
	/// <param name="result">The result returned in <see cref="PopoverResult{T}.Result"/>.</param>
	/// <param name="token">Cancels the close.</param>
	/// <returns>A <see cref="Task"/> that completes when the <see cref="Popover{T}"/> has closed.</returns>
	/// <exception cref="InvalidOperationException">The <see cref="Popover{T}"/> is not open, or is already closing.</exception>
	public Task CloseAsync(T result, CancellationToken token = default)
	{
		token.ThrowIfCancellationRequested();
		ThrowIfNotOpenOrAlreadyClosing();

		this.result = result;
		return CloseWithResultAsync(token);
	}

	private protected override PopoverResult CreateResult(PopoverCloseReason closeReason)
	{
		var popoverResult = new PopoverResult<T>(closeReason, result);
		result = default;
		return popoverResult;
	}

	static async Task<PopoverResult<T>> CastResultAsync(Task<PopoverResult> resultTask) => (PopoverResult<T>)await resultTask;

	async Task CloseWithResultAsync(CancellationToken token)
	{
		try
		{
			await CloseAsync(token);
		}
		catch
		{
			result = default;
			throw;
		}
	}
}
