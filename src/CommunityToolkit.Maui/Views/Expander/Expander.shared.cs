using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Input;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Extensions;
using Microsoft.Maui.Layouts;

namespace CommunityToolkit.Maui.Views;

/// <inheritdoc cref="IExpander"/>
/// <remarks>
/// <para>
/// The <see cref="Expander"/> lays out its <see cref="Header"/> and <see cref="Content"/> in a <see cref="Grid"/> of its own. An implicit
/// <see cref="Style"/> for <see cref="Grid"/>, for example one in App.xaml, does not apply to that <see cref="Grid"/> unless the
/// <see cref="Style"/> sets <see cref="Style.ApplyToDerivedTypes"/>, and even then the <see cref="VisualElement.Background"/> and
/// <see cref="VisualElement.BackgroundColor"/> of that <see cref="Grid"/> stay <see langword="null"/>, so the background of the
/// <see cref="Expander"/> shows behind the <see cref="Header"/> and the <see cref="Content"/>.
/// </para>
/// <para>
/// Keyboard and screen reader users can expand and collapse the <see cref="Expander"/> through its <see cref="Header"/> whenever a tap on the
/// <see cref="Header"/> can: while the <see cref="Header"/> is visible, enabled and not input transparent.
/// On Windows, Tab stops at the <see cref="Expander"/>, Enter and Space toggle it, and UI Automation exposes it as a button with the
/// ExpandCollapse and Invoke patterns, with the name and the help text of the <see cref="Header"/>.
/// On Android, TalkBack announces the <see cref="Header"/> as collapsed or expanded and offers its expand or collapse action.
/// On iOS and Mac Catalyst, VoiceOver reads the whole <see cref="Header"/> as one button that a double tap toggles, and announces it as
/// collapsed or expanded from version 18. A <see cref="Header"/> that holds a control, such as a <see cref="Button"/>, a <see cref="Microsoft.Maui.Controls.Switch"/>
/// or an <see cref="Entry"/>, is not read as one button, so that VoiceOver still reaches the control.
/// </para>
/// </remarks>
[ContentProperty(nameof(Content))]
public partial class Expander : ContentView, IExpander
{
	readonly WeakEventManager expandedChangingEventManager = new();
	readonly WeakEventManager expandedChangedEventManager = new();

	// Each IsExpanded change is a transition, and only the latest one may show the expansion state
	int latestTransitionNumber;

	// The next change, or a new BindingContext, cancels the latest transition's token, so that a controller that is still animating stops before the next state shows.
	// A delegate, not the CancellationTokenSource: the Expander would own a disposable field (CA1001) without being IDisposable
	Action? cancelTheLatestTransition;

	Task latestTransitionTask = Task.CompletedTask;

	// The fraction that a replaced transition reached belongs to its controller: the same controller goes on from it, another one gets the whole Content
	IExpansionController? latestTransitionController;

	// The Content's IsVisible follows IsExpanded through a binding, as in v17. Only an animated collapse sets a local value on it, so that the
	// Content stays visible while it shrinks; the end of the latest transition clears that value, and the binding applies again
	View? contentHeldVisible;

	// Read just before IsExpanded changes. Content that the app hides or keeps shown with an IsVisible value of its own ignores the binding, and a hold would overwrite that value
	bool wasContentVisibleBeforeTheChange;

	// Every tap's resize request takes a number, also one that resizes at once, so a request still waiting for a transition resizes only if no tap came after it
	int latestResizeRequestNumber;

	// MAUI applies the bindings of a new BindingContext before OnBindingContextChanged, so an IsExpanded change made while the two differ
	// comes from a rebind, such as a recycled list item
	object? bindingContextSeenByOnBindingContextChanged;

	// Read by unit tests: a list's rows resize on a platform view that the tests don't have
	internal int ItemsViewResizeCount { get; private set; }

	/// <summary>
	/// Initialize a new instance of <see cref="Expander"/>.
	/// </summary>
	public Expander()
	{
		HandleHeaderTapped = ResizeExpanderInItemsView;
		HeaderTapGestureRecognizer.Tapped += OnHeaderTapGestureRecognizerTapped;

		base.Content = new ExpanderLayout
		{
			RowDefinitions =
			{
				new RowDefinition(GridLength.Auto),
				new RowDefinition(GridLength.Auto)
			}
		};
	}

	/// <summary>
	/// Raised just before <see cref="IsExpanded"/> changes, saying whether the Expander is about to expand or to collapse. Its <see cref="ExpandedChangingEventArgs.State"/> says which. <see cref="IsExpanded"/> still has its old value inside the handler. It runs on the thread that sets <see cref="IsExpanded"/>
	/// and can't cancel the change.
	/// </summary>
	public event EventHandler<ExpandedChangingEventArgs> ExpandedChanging
	{
		add => expandedChangingEventManager.AddEventHandler(value);
		remove => expandedChangingEventManager.RemoveEventHandler(value);
	}

	/// <summary>
	/// Raised when <see cref="IsExpanded"/> has changed, with the new value. It runs on the thread that sets <see cref="IsExpanded"/>, before
	/// the setter returns, so it never waits for an <see cref="ExpansionController"/> to finish animating the change.
	/// </summary>
	public event EventHandler<ExpandedChangedEventArgs> ExpandedChanged
	{
		add => expandedChangedEventManager.AddEventHandler(value);
		remove => expandedChangedEventManager.RemoveEventHandler(value);
	}

	/// <summary>
	/// Gets or sets the direction in which the expander expands.
	/// </summary>
	[BindableProperty(PropertyChangingMethodName = nameof(OnExpandDirectionChanging), PropertyChangedMethodName = nameof(OnDirectionPropertyChanged))]
	public partial ExpandDirection Direction { get; set; } = ExpanderDefaults.Direction;

	/// <summary>
	/// Gets or sets the command to execute when the expander is expanded or collapsed.
	/// </summary>
	[BindableProperty]
	public partial ICommand? Command { get; set; }

	/// <summary>
	/// Gets or sets the parameter to pass to the <see cref="Command"/> property.
	/// </summary>
	[BindableProperty]
	public partial object? CommandParameter { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the expander is expanded.
	/// </summary>
	[BindableProperty(PropertyChangingMethodName = nameof(OnIsExpandedPropertyChanging), PropertyChangedMethodName = nameof(OnIsExpandedPropertyChanged))]
	public partial bool IsExpanded { get; set; }

	/// <summary>
	/// Gets or sets the content to be expanded or collapsed.
	/// </summary>
	[BindableProperty(PropertyChangedMethodName = nameof(OnContentPropertyChanged))]
	public new partial IView Content { get; set; }

	/// <summary>
	/// Gets or sets the header view of the expander.
	/// </summary>
	[BindableProperty(PropertyChangedMethodName = nameof(OnHeaderPropertyChanged))]
	public partial IView Header { get; set; }

	/// <summary>
	/// Gets or sets the component that animates the <see cref="Content"/> when <see cref="IsExpanded"/> changes. It is <see langword="null"/>
	/// by default, and then the <see cref="Content"/> appears and disappears at once. Add an <see cref="Behaviors.ExpanderAnimationBehavior"/>
	/// to the <see cref="Expander"/> to animate it: the behavior sets this property itself.
	/// </summary>
	[BindableProperty]
	public partial IExpansionController? ExpansionController { get; set; }

	/// <summary>
	/// The Action that fires when <see cref="Header"/> is tapped, and when the <see cref="Header"/> is activated without a tap: from the keyboard
	/// or by UI Automation on Windows, by the expand or collapse action of TalkBack on Android, and by VoiceOver on iOS and Mac Catalyst.
	/// By default, this <see cref="Action"/> makes an <see cref="Expander"/> inside a <see cref="ListView"/> on Windows, iOS and Mac Catalyst ask
	/// its row to resize. On Windows, in an app that sets <c>UseWindowsCollectionView2Handler</c> to <see langword="false"/>, after a tap or an activation that has a position, it also gives the tapped item of a <see cref="CollectionView"/>
	/// with a horizontal <see cref="LinearItemsLayout"/>, and each item in the tapped row of a <see cref="CollectionView"/> with a <see cref="GridItemsLayout"/>,
	/// the <see cref="Expander"/>'s height. On screen, WinUI lays out every item of a vertical grid as tall as its first item. Other <see cref="CollectionView"/> items resize themselves to the <see cref="Expander"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// While an <see cref="ExpansionController"/> animates the change, this <see cref="Action"/> waits for the animation to end before it
	/// asks the row to resize. On Windows, in a grid or horizontal list of the old <see cref="CollectionView"/> handler, it finds the tapped item before it
	/// waits, so a scroll meanwhile still resizes that item or its row.
	/// </para>
	/// <para>
	/// For an activation without a tap, <see cref="TappedEventArgs.Parameter"/> is <see langword="null"/> and
	/// <see cref="TappedEventArgs.GetPosition(Element)"/> returns the center of the <see cref="Header"/> on Windows and <see langword="null"/> on the other platforms.
	/// </para>
	/// <para>
	/// Warning: Overriding this <see cref="Action"/> may cause <see cref="Expander"/> to work improperly when placed inside a <see cref="ListView"/>, and on Windows, in an app that sets
	/// <c>UseWindowsCollectionView2Handler</c> to <see langword="false"/>, inside a <see cref="CollectionView"/> with a <see cref="GridItemsLayout"/> or a horizontal <see cref="LinearItemsLayout"/>.
	/// </para>
	/// </remarks>
	public Action<TappedEventArgs>? HandleHeaderTapped { get; set; }

	internal TapGestureRecognizer HeaderTapGestureRecognizer { get; } = new();

	// A header that a tap cannot toggle cannot be toggled from the keyboard or by assistive technology either.
	internal bool IsHeaderActivatable => Header is View { IsVisible: true, IsEnabled: true, InputTransparent: false };

	internal void HandleHeaderTap(TappedEventArgs tappedEventArgs)
	{
		IsExpanded = !IsExpanded;
		HandleHeaderTapped?.Invoke(tappedEventArgs);
	}

	// Goes through the tap, like every activation of the header, so that HandleHeaderTapped resizes the Expander inside a ListView or CollectionView.
	internal void SetIsExpandedFromHeader(bool isExpanded, TappedEventArgs tappedEventArgs)
	{
		if (IsExpanded != isExpanded)
		{
			HandleHeaderTap(tappedEventArgs);
		}
	}

	/// <inheritdoc/>
	protected override void OnBindingContextChanged()
	{
		base.OnBindingContextChanged();
		bindingContextSeenByOnBindingContextChanged = BindingContext;

		// A recycled list item shows its own state at once instead of finishing the animation of the item it showed before
		if (!latestTransitionTask.IsCompleted)
		{
			ShowExpansionStateAtOnce();
		}
	}

	internal ExpanderLayout ContentGrid => (ExpanderLayout)base.Content;

	// Validation only: BindableObject stores newValue after this callback. Setting Direction here as well would store it as a local
	// value, which outranks Bindings, Styles and DynamicResources, so they could change Direction only once.
	static void OnExpandDirectionChanging(BindableObject bindable, object oldValue, object newValue)
	{
		if (newValue is not ExpandDirection enumValue || !Enum.IsDefined(enumValue))
		{
			throw new InvalidEnumArgumentException(nameof(newValue), newValue is int intValue ? intValue : -1, typeof(ExpandDirection));
		}
	}

	static void OnContentPropertyChanged(BindableObject bindable, object oldValue, object newValue)
	{
		var expander = (Expander)bindable;

		if (oldValue is IView oldContent)
		{
			expander.ReleaseContentHeldVisible();
			expander.ContentGrid.Remove(oldContent);
		}

		if (newValue is View content)
		{
			content.SetBinding(IsVisibleProperty, static (Expander x) => x.IsExpanded, source: expander);
			expander.ContentGrid.Add(content);
			expander.ContentGrid.SetRow(content, expander.Direction switch
			{
				ExpandDirection.Down => 1,
				ExpandDirection.Up => 0,
				_ => throw new NotSupportedException($"{nameof(ExpandDirection)} {expander.Direction} is not yet supported")
			});
		}
	}

	static void OnHeaderPropertyChanged(BindableObject bindable, object oldValue, object newValue)
	{
		var expander = (Expander)bindable;
		if (oldValue is View oldHeader)
		{
			oldHeader.PropertyChanged -= expander.OnHeaderViewPropertyChanged;
		}

		// Before the header joins the layout, which gives it a handler when the Expander has one: Android waits for the header's handler.
		expander.OnHeaderChanged(oldValue as View, newValue as View);

		if (newValue is View view)
		{
			view.PropertyChanged += expander.OnHeaderViewPropertyChanged;
			expander.SetHeaderGestures(view);

			if (oldValue is IView oldView)
			{
				expander.ContentGrid.Remove(oldView);
			}

			expander.ContentGrid.Add(view);

			expander.ContentGrid.SetRow(view, expander.Direction switch
			{
				ExpandDirection.Down => 0,
				ExpandDirection.Up => 1,
				_ => throw new NotSupportedException($"{nameof(ExpandDirection)} {expander.Direction} is not yet supported")
			});
		}

		expander.UpdateHeaderAccessibility();
	}

	static void OnIsExpandedPropertyChanging(BindableObject bindable, object oldValue, object newValue)
	{
		var expander = (Expander)bindable;
		expander.expandedChangingEventManager.HandleEvent(expander, new ExpandedChangingEventArgs((bool)newValue ? ExpanderState.Expanding : ExpanderState.Collapsing), nameof(ExpandedChanging));
		expander.wasContentVisibleBeforeTheChange = expander.Content is View { IsVisible: true };
	}

	static void OnIsExpandedPropertyChanged(BindableObject bindable, object oldValue, object newValue)
	{
		((IExpander)bindable).ExpandedChanged(((IExpander)bindable).IsExpanded);
		((Expander)bindable).UpdateHeaderAccessibility();
	}

	static void OnDirectionPropertyChanged(BindableObject bindable, object oldValue, object newValue) =>
		((Expander)bindable).HandleDirectionChanged((ExpandDirection)newValue);

	void HandleDirectionChanged(ExpandDirection expandDirection)
	{
		if (Header is null || Content is null)
		{
			return;
		}

		switch (expandDirection)
		{
			case ExpandDirection.Down:
				ContentGrid.SetRow(Header, 0);
				ContentGrid.SetRow(Content, 1);
				break;

			case ExpandDirection.Up:
				ContentGrid.SetRow(Header, 1);
				ContentGrid.SetRow(Content, 0);
				break;

			default:
				throw new NotSupportedException($"{nameof(ExpandDirection)} {expandDirection} is not yet supported");
		}
	}

	void SetHeaderGestures(in IView header)
	{
		var headerView = (View)header;
		headerView.GestureRecognizers.Remove(HeaderTapGestureRecognizer);
		headerView.GestureRecognizers.Add(HeaderTapGestureRecognizer);
	}

	void OnHeaderTapGestureRecognizerTapped(object? sender, TappedEventArgs tappedEventArgs)
	{
		HandleHeaderTap(tappedEventArgs);
	}

	void OnHeaderViewPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName == IsVisibleProperty.PropertyName
			|| e.PropertyName == IsEnabledProperty.PropertyName
			|| e.PropertyName == InputTransparentProperty.PropertyName)
		{
			UpdateHeaderAccessibility();
		}
	}

	partial void OnHeaderChanged(View? oldHeader, View? newHeader);

	partial void UpdateHeaderAccessibility();

	void IExpander.ExpandedChanged(bool isExpanded)
	{
		if (ExpansionController is IExpansionController controller && Content is View content && CanAnimateTheChange())
		{
			AnimateTheChange(controller, content, isExpanded);
		}
		else
		{
			ShowExpansionStateAtOnce();
		}

		// As in v17, inside the IsExpanded setter, so that their exceptions reach the code that set IsExpanded
		if (Command?.CanExecute(CommandParameter) is true)
		{
			Command.Execute(CommandParameter);
		}

		expandedChangedEventManager.HandleEvent(this, new ExpandedChangedEventArgs(isExpanded), nameof(ExpandedChanged));
	}

	// Before its first layout the Expander is not on screen yet, and a recycled list item shows its own state at once instead of animating away the previous item's.
	// Off the UI thread the change shows at once, as in v17, because a transition changes the layout. Read last: Dispatcher throws where there is none, as in an app's unit tests
	bool CanAnimateTheChange() => ContentGrid.Width > 0 && ReferenceEquals(BindingContext, bindingContextSeenByOnBindingContextChanged) && !Dispatcher.IsDispatchRequired;

	void AnimateTheChange(IExpansionController controller, View content, bool isExpanded)
	{
		// Before the cancel: the replaced transition's code after its await runs inside the cancel and must already see that it was replaced
		var transitionNumber = ++latestTransitionNumber;
		StopTheReplacedTransition();
		if (transitionNumber != latestTransitionNumber)
		{
			return;
		}

		if (!ReferenceEquals(controller, latestTransitionController))
		{
			ContentGrid.ClearValue(ExpanderLayout.ShownContentFractionProperty);
		}

		latestTransitionController = controller;

		var cancellationSource = new CancellationTokenSource();
		cancelTheLatestTransition = () =>
		{
			try
			{
				cancellationSource.Cancel();
			}
			catch (AggregateException exception)
			{
				// Thrown by the app controller's own cancellation callback: reported like its other faults, so the newer change still runs
				Trace.WriteLine(exception);
			}
			finally
			{
				cancellationSource.Dispose();
			}
		};

		latestTransitionTask = AnimateTransitionAsync(controller, content, transitionNumber, isExpanded, cancellationSource.Token);

		// A fault comes from the app's controller, after the Expander already shows the new state
		WaitAndTraceFaultAsync(latestTransitionTask).SafeFireAndForget(static exception => Trace.WriteLine(exception));
	}

	void ShowExpansionStateAtOnce()
	{
		var transitionNumber = ++latestTransitionNumber;
		StopTheReplacedTransition();
		if (transitionNumber != latestTransitionNumber)
		{
			return;
		}

		latestTransitionTask = Task.CompletedTask;

		// A change off the UI thread can interrupt a transition that the UI thread runs, and Android rejects layout changes from other threads.
		// Without a controller no transition runs, so Dispatcher is never read here, as in v17
		if (ContentGrid.IsInTransition && Dispatcher.IsDispatchRequired)
		{
			Dispatcher.Dispatch(() =>
			{
				if (transitionNumber == latestTransitionNumber)
				{
					EndTransitionAndShowExpansionState();
				}
			});
			return;
		}

		EndTransitionAndShowExpansionState();
	}

	// The cancellation runs the app controller's callbacks, which can start a newer change (for example by changing BindingContext); that change then owns the Expander, so callers check the transition number afterwards
	void StopTheReplacedTransition()
	{
		var cancelTheReplacedTransition = cancelTheLatestTransition;
		cancelTheLatestTransition = null;
		cancelTheReplacedTransition?.Invoke();
	}

	async Task AnimateTransitionAsync(IExpansionController controller, View content, int transitionNumber, bool isExpanded, CancellationToken token)
	{
		ContentGrid.StartTransition();

		try
		{
			if (isExpanded)
			{
				await controller.ExpandContentAsync(this, token);
			}
			else
			{
				var didTheBindingJustHideTheContent = wasContentVisibleBeforeTheChange && !content.IsVisible;

				if (didTheBindingJustHideTheContent)
				{
					HoldContentVisible(content);
				}

				await controller.CollapseContentAsync(this, token);
			}
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
			// Only the next change or a new BindingContext cancels the token, and each shows its own state
		}
		finally
		{
			// Also after the controller failed, so that the Expander never stays half open
			if (transitionNumber == latestTransitionNumber)
			{
				// A finished transition's token stays uncancelled, as IExpansionController documents
				cancelTheLatestTransition = null;
				EndTransitionAndShowExpansionState();
			}
		}
	}

	// At rest the layout has no fraction, alignment or clip of its own and the binding decides whether the Content is visible, as in v17, whatever the controller did
	void EndTransitionAndShowExpansionState()
	{
		latestTransitionController = null;
		ReleaseContentHeldVisible();
		ContentGrid.EndTransition();
	}

	// The binding already hid the Content when IsExpanded became false, and a local value outranks it
	void HoldContentVisible(View content)
	{
		ReleaseContentHeldVisible();
		contentHeldVisible = content;
		content.IsVisible = true;
	}

	void ReleaseContentHeldVisible()
	{
		contentHeldVisible?.ClearValue(IsVisibleProperty);
		contentHeldVisible = null;
	}

	void ResizeExpanderInItemsView(TappedEventArgs tappedEventArgs)
	{
		var resizeRequestNumber = ++latestResizeRequestNumber;

		// During the tap, as in v17: a grid or a horizontal list can scroll before a transition ends, which moves another item under the tap's position
		var tappedItems = FindTappedItemsOfTheCollectionViews(tappedEventArgs);

		if (latestTransitionTask.IsCompleted)
		{
			ResizeItemsViewsAroundTheExpander(tappedItems);
		}
		else
		{
			WaitAndTraceFaultAsync(ResizeAfterTheLatestTransitionAsync(resizeRequestNumber, tappedItems)).SafeFireAndForget(static exception => Trace.WriteLine(exception));
		}
	}

	// Faults are not left to SafeFireAndForget, which can't catch them on iOS and Mac Catalyst when this library is built in Debug (dotnet/runtime#137632)
	static async Task WaitAndTraceFaultAsync(Task task)
	{
		try
		{
			await task.ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			Trace.WriteLine(exception);
		}
	}

	async Task ResizeAfterTheLatestTransitionAsync(int resizeRequestNumber, IReadOnlyList<TappedItem> tappedItems)
	{
		// A change made meanwhile, by a tap or a binding, moves the rows again, and a binding's change resizes nothing by itself.
		// Forced to yield: a replaced transition completes inside the next one's start, before latestTransitionTask points at the next one
		Task transitionTask;
		do
		{
			transitionTask = latestTransitionTask;
			await transitionTask.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.ForceYielding);
		}
		while (transitionTask != latestTransitionTask);

		if (resizeRequestNumber == latestResizeRequestNumber)
		{
			ResizeItemsViewsAroundTheExpander(tappedItems);
		}
	}

	IReadOnlyList<TappedItem> FindTappedItemsOfTheCollectionViews(TappedEventArgs tappedEventArgs)
	{
#if WINDOWS
		List<TappedItem> tappedItems = [];

		for (var element = Parent; element is not null; element = element.Parent)
		{
			if (element is CollectionView collectionView && FindTappedPlatformItem(collectionView, tappedEventArgs.GetPosition(collectionView)) is object platformItem)
			{
				tappedItems.Add(new TappedItem(collectionView, platformItem));
			}
		}

		return tappedItems;
#else
		return [];
#endif
	}

	void ResizeItemsViewsAroundTheExpander(IReadOnlyList<TappedItem> tappedItems)
	{
		ItemsViewResizeCount++;

		if (Header is null)
		{
			return;
		}

		Element element = this;
#if WINDOWS
		// The items of a grid or a horizontal list get this height, so it is measured after the latest transition, as in v17
		var size = IsExpanded
					? Measure(double.PositiveInfinity, double.PositiveInfinity)
					: Header.Measure(double.PositiveInfinity, double.PositiveInfinity);

		foreach (var tappedItem in tappedItems)
		{
			ResizeTappedItemOrItsRow(tappedItem, size.Height);
		}
#endif
		while (element is not null)
		{
#if IOS || MACCATALYST
			if (element is ListView listView)
			{
				(listView.Handler?.PlatformView as UIKit.UITableView)?.ReloadData();
			}
#endif

#if WINDOWS
			if (element.Parent is ListView listView && element is Cell cell)
			{
				cell.ForceUpdateSize();
			}
#endif

			element = element.Parent;
		}
	}

	readonly record struct TappedItem(CollectionView CollectionView, object PlatformItem);

	// An implicit Style only applies to its exact TargetType unless it sets ApplyToDerivedTypes, so the app's implicit Grid Style does not reach this subclass.
	// The local null Background and BackgroundColor outrank any Style, so this Grid cannot paint over the Background and BackgroundColor of the Expander.
	// CsWinRT requires partial on Windows (CsWinRT1028).
	internal sealed partial class ExpanderLayout : Grid
	{
		public ExpanderLayout()
		{
			Background = BackgroundColor = null;
		}

		// How much of the Content's height ExpanderAnimationBehavior shows while a transition runs, from 0 (none) to 1 (all).
		// Unset at rest and with any other controller, which leaves the whole Content shown
		[BindableProperty(PropertyChangedMethodName = nameof(OnShownContentFractionChanged))]
		internal partial double ShownContentFraction { get; set; } = 1;

		// Only a transition makes the layout shorter than its rows on purpose; at rest it measures and arranges them as v17's Grid did.
		// The measure reads it, so StartTransition and EndTransition ask for a new measure
		internal bool IsInTransition { get; private set; }

		IView? ExpanderContent => Parent is Expander expander ? expander.Content : null;

		// Below 0 the header would lose part of its row. Above 1, an Easing that overshoots briefly grows the layout past the Content, as the app asked
		double HiddenContentHeight => ExpanderContent is IView content && content.Visibility is not Visibility.Collapsed
			? content.DesiredSize.Height * (1 - Math.Max(0, ShownContentFraction))
			: 0;

		// The row, not Direction, because the row is what the layout arranges
		bool IsContentAboveTheHeader => ExpanderContent is IView content && GetRow(content) is 0;

		internal void StartTransition()
		{
			IsInTransition = true;

			// The layout's own clip: Clip would wrap its platform view in a container, and the Expander's ContentViewHandler maps no ClipsToBounds
			IsClippedToBounds = true;

			// A Fill layout in a taller Expander gets the whole height, which would leave the clip nothing to cut off
			VerticalOptions = LayoutOptions.Start;

			InvalidateMeasure();
		}

		// Cleared, not reset, so that a Grid Style that applies to derived types reaches the layout again, as in v17
		internal void EndTransition()
		{
			// Without a controller no transition ever started, and the layout must not touch its own values or ask for a measure, as in v17
			if (!IsInTransition)
			{
				return;
			}

			IsInTransition = false;
			ClearValue(ShownContentFractionProperty);
			ClearValue(IsClippedToBoundsProperty);
			ClearValue(VerticalOptionsProperty);
			InvalidateMeasure();
		}

		protected override ILayoutManager CreateLayoutManager() => new ExpanderLayoutManager(this);

		static void OnShownContentFractionChanged(BindableObject bindable, object oldValue, object newValue) => ((ExpanderLayout)bindable).InvalidateMeasure();

		// While a transition runs, the layout measures the header and the shown part of the Content, and arranges the Content at its full
		// height so that it never reflows; the clip cuts off the rest
		sealed class ExpanderLayoutManager(ExpanderLayout layout) : GridLayoutManager(layout)
		{
			// The height of the rows with the whole Content, from the measure that comes before each arrange
			double rowsHeight;

			public override Size Measure(double widthConstraint, double heightConstraint)
			{
				var rowsSize = base.Measure(widthConstraint, heightConstraint);
				rowsHeight = rowsSize.Height;

				return layout.IsInTransition ? new Size(rowsSize.Width, rowsHeight - layout.HiddenContentHeight) : rowsSize;
			}

			public override Size ArrangeChildren(Rect bounds)
			{
				if (!layout.IsInTransition)
				{
					return base.ArrangeChildren(bounds);
				}

				// Content above the header keeps the header at the bottom edge, whatever height the layout gets
				var rowsTop = layout.IsContentAboveTheHeader ? bounds.Bottom - rowsHeight : bounds.Top;
				var arrangedRowsSize = base.ArrangeChildren(new Rect(bounds.X, rowsTop, bounds.Width, rowsHeight));

				return new Size(arrangedRowsSize.Width, bounds.Height);
			}
		}
	}
}