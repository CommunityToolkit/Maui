using CommunityToolkit.Maui.Behaviors;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class TouchBehaviorLifecycleTests
{
	// .NET MAUI gives a Label a WrapperView for its first background, but can't put one around SwipeView.Content: the property write throws
	// COMException 0x800F1000 (https://github.com/CommunityToolkit/Maui/issues/3375). An exception that escapes the behavior ends an app.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task LabelThatCannotTakeABackground_RaisesNoUnhandledException(bool doesTheAppBindTheBackgroundColor)
	{
		// Arrange
		SetupBuilder();
		var label = new Label { Text = "Swipe", BindingContext = new SwipedItem(null) };
		if (doesTheAppBindTheBackgroundColor)
		{
			// The behavior leaves a bound colour alone while it attaches, so its first background is the one of the press
			label.SetBinding(VisualElement.BackgroundColorProperty, BindingBase.Create(static (SwipedItem item) => item.HighlightColor));
		}

		var swipeView = new SwipeView { WidthRequest = HostSize, HeightRequest = HostSize, Content = label };
		var command = new CountingCommand();
		var behavior = new TouchBehavior { Command = command, PressedBackgroundColor = Colors.Red };

		await RunLoadedAsync(new Grid { Children = { swipeView } }, label, async _ =>
		{
			var context = new WindowsRecordingSynchronizationContext();

			// Act
			using (context.Install())
			{
				label.Behaviors.Add(behavior);
				SimulatePress(behavior);
				SimulateRelease(behavior);
			}

			var unhandledExceptions = await context.DrainUntilAsyncVoidMethodsEndAsync(EventTimeout);

			// Assert
			Assert.Empty(unhandledExceptions);
			Assert.Same(label, behavior.Element);
			Assert.Equal(1, command.ExecuteCount);
		});
	}

	// A pointer handler left on the element hands the next pointer event (a mouse moving over the element is enough) to the disposed behavior,
	// which throws ObjectDisposedException inside a WinUI event handler. WinUI offers no way to observe the event subscriptions of an element,
	// and a test cannot raise pointer events (see NativePointerInputUnavailableReason), but a subscription is a reference from the element to
	// the behavior: the disposed behavior must be collectable while the element lives.
	[Fact]
	public async Task DisposeRemovesThePointerHandlersFromTheElement()
	{
		SetupBuilder();

		var (parent, child) = await InvokeOnMainThreadAsync(() => CreateDetachedPlatformViews());
		var behaviorReference = await InvokeOnMainThreadAsync(() => AttachAndDispose(child));

		await AssertionExtensions.WaitForGC(behaviorReference);
		GC.KeepAlive(parent);
		GC.KeepAlive(child);
	}

	// A method of its own, so that no local of the test keeps the behavior alive.
	static WeakReference AttachAndDispose(Microsoft.UI.Xaml.FrameworkElement platformView)
	{
		var behavior = new DirectTouchBehavior();
		behavior.AttachDirect(new Grid(), platformView);
		DisposeWhileAttached(behavior);

		return new WeakReference(behavior);
	}

	internal sealed record SwipedItem(Color? HighlightColor);
}