using System.Diagnostics;
using System.Runtime.InteropServices;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Microsoft.Maui.Animations;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Behaviors;

// UndisposedAsyncContext rethrows what an async void posts to its SynchronizationContext. In an app, that ends the app.
public class TouchBehaviorUnhandledExceptionTests : BaseTest
{
	public enum StateUpdate
	{
		Attach,
		Press,
		Hover
	}

	public enum AppCode
	{
		Command,
		LongPressCommand,
		CurrentTouchStateChanged,
		HoverStateChanged
	}

	// What .NET MAUI's handler does on Windows for a Label or Image that it can't wrap, for example in a SwipeView
	[Theory]
	[InlineData(StateUpdate.Attach)]
	[InlineData(StateUpdate.Press)]
	[InlineData(StateUpdate.Hover)]
	public void PlatformViewThatRejectsTheBackground_DoesNotEndTheApp(StateUpdate rejectedStateUpdate)
	{
		// Arrange
		const int elementAlreadyHasAParent = unchecked((int)0x800F1000);
		var rejection = new COMException($"Rejected during {rejectedStateUpdate}", elementAlreadyHasAParent);
		using var loggedErrors = new TraceErrorRecorder(rejection.Message);
		var isRejectingBackground = false;
		var rejectedBackgroundCount = 0;
		var commandExecutionCount = 0;
		var label = new Label();
		label.EnableAnimationsWithTicker(new Ticker(), new PropertyMapper<IView>
		{
			[nameof(VisualElement.Background)] = RejectBackground,
			[nameof(VisualElement.BackgroundColor)] = RejectBackground
		});
		var behavior = new TouchBehavior
		{
			Command = new Command(() => commandExecutionCount++),
			PressedBackgroundColor = Colors.Red,
			HoveredBackgroundColor = Colors.Green
		};

		// Act
		var exception = Record.Exception(() => UndisposedAsyncContext.Run(() =>
		{
			isRejectingBackground = rejectedStateUpdate is StateUpdate.Attach;
			AttachBehavior(label, behavior);

			isRejectingBackground = rejectedStateUpdate is not StateUpdate.Attach;
			if (rejectedStateUpdate is StateUpdate.Hover)
			{
				behavior.HandleHover(HoverStatus.Entered);
			}

			behavior.HandleTouch(TouchStatus.Started);
			behavior.HandleTouch(TouchStatus.Completed);
		}));

		// Assert
		Assert.Null(exception);
		Assert.NotEqual(0, rejectedBackgroundCount);
		Assert.NotEqual(0, loggedErrors.Count);
		Assert.Equal(1, commandExecutionCount);

		void RejectBackground(IElementHandler handler, IView view)
		{
			if (isRejectingBackground)
			{
				rejectedBackgroundCount++;
				throw rejection;
			}
		}
	}

	[Fact]
	public void PressThatLosesThePointerCapture_DoesNotEndTheApp()
	{
		// Arrange
		var behavior = new TouchBehavior { PressedBackgroundColor = Colors.LightGray, PressedAnimationDuration = 100 };
		var image = new Image { BindingContext = new Photo(null) };
		image.SetBinding(VisualElement.BackgroundColorProperty, static (Photo photo) => photo.HighlightColor);
		image.EnableAnimationsWithTicker(new Ticker(), new PropertyMapper<IView> { [nameof(VisualElement.Background)] = LosePointerCapture });

		// Act
		var exception = Record.Exception(() => UndisposedAsyncContext.Run(() =>
		{
			AttachBehavior(image, behavior);
			behavior.HandleHover(HoverStatus.Entered);
			behavior.HandleTouch(TouchStatus.Started);
		}));

		// Assert
		Assert.Null(exception);
		Assert.Equal(TouchStatus.Canceled, behavior.CurrentTouchStatus);

		// .NET MAUI on Windows moves an Image into a WrapperView for its first background. The pressed Image leaves the window, and WinUI raises
		// PointerCaptureLost before the property write returns: these are the calls of OnPointerCaptureLost in TouchBehavior.windows.cs
		void LosePointerCapture(IElementHandler handler, IView view)
		{
			if (view.Background is not null && behavior.CurrentTouchStatus is TouchStatus.Started)
			{
				behavior.HandleTouch(TouchStatus.Canceled);
				behavior.HandleUserInteraction(TouchInteractionStatus.Completed);
				behavior.HandleHover(HoverStatus.Exited);
			}
		}
	}

	[Theory]
	[InlineData(AppCode.Command)]
	[InlineData(AppCode.LongPressCommand)]
	[InlineData(AppCode.CurrentTouchStateChanged)]
	[InlineData(AppCode.HoverStateChanged)]
	public void ExceptionOfTheAppsOwnCode_StillReachesTheApp(AppCode throwingCode)
	{
		// Arrange
		var appException = new InvalidOperationException("A bug in the app");
		var label = new Label();
		label.EnableAnimations();
		var behavior = new TouchBehavior { LongPressDuration = 10 };

		switch (throwingCode)
		{
			case AppCode.Command:
				behavior.Command = new Command(() => throw appException);
				break;
			case AppCode.LongPressCommand:
				behavior.LongPressCommand = new Command(() => throw appException);
				break;
			case AppCode.CurrentTouchStateChanged:
				behavior.CurrentTouchStateChanged += (_, _) => throw appException;
				break;
			case AppCode.HoverStateChanged:
				behavior.HoverStateChanged += (_, _) => throw appException;
				break;
		}

		// Act
		var exception = Record.Exception(() => UndisposedAsyncContext.Run(() =>
		{
			AttachBehavior(label, behavior);
			behavior.HandleHover(HoverStatus.Entered);
			behavior.HandleUserInteraction(TouchInteractionStatus.Started);
			behavior.HandleTouch(TouchStatus.Started);
			if (throwingCode is not AppCode.LongPressCommand)
			{
				behavior.HandleTouch(TouchStatus.Completed);
			}
		}));

		// Assert
		Assert.Same(appException, exception?.GetBaseException());
	}

	static void AttachBehavior(VisualElement element, TouchBehavior behavior)
	{
		element.Behaviors.Add(behavior);
		behavior.Element = element;
	}

	internal sealed record Photo(Color? HighlightColor);

	sealed class TraceErrorRecorder : TraceListener
	{
		readonly string expectedText;
		int count;

		public TraceErrorRecorder(string expectedText)
		{
			this.expectedText = expectedText;
			Trace.Listeners.Add(this);
		}

		public int Count => Volatile.Read(ref count);

		public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? format, params object?[]? args)
		{
			if (eventType is TraceEventType.Error && args?.OfType<Exception>().Any(exception => exception.Message == expectedText) is true)
			{
				Interlocked.Increment(ref count);
			}
		}

		public override void Write(string? message)
		{
		}

		public override void WriteLine(string? message)
		{
		}

		protected override void Dispose(bool disposing)
		{
			Trace.Listeners.Remove(this);
			base.Dispose(disposing);
		}
	}
}