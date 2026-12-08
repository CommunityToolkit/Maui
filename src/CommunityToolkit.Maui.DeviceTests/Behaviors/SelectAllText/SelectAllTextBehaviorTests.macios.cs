using System.Diagnostics;
using System.Reflection;
using CommunityToolkit.Maui.Behaviors;
using Foundation;
using UIKit;
using PlatformView = UIKit.UIView;

namespace CommunityToolkit.Maui.DeviceTests;

// Mac Catalyst selects the text of a focused UITextField by itself, so for an Entry and a SearchBar the tests send the EditingDidBegin event that the
// behavior listens to, which tells the behavior's work from the platform's.
public partial class SelectAllTextBehaviorTests
{
	public static TheoryData<InputKind> InputKinds => [InputKind.Entry, InputKind.Editor, InputKind.SearchBar];

	static bool CanAssertPlatformViewIsCollected => true;

	private static partial Func<Task> ObservePlatformTextChanged(InputView input) => static () => Task.CompletedTask;

	static (int Start, int Length) GetNativeSelection(PlatformView platformView)
	{
		switch (platformView)
		{
			case UISearchBar searchBar:
				return GetNativeSelection(searchBar.SearchTextField);
			case UITextField { SelectedTextRange: UITextRange range } textField:
				return ((int)textField.GetOffsetFromPosition(textField.BeginningOfDocument, range.Start), (int)textField.GetOffsetFromPosition(range.Start, range.End));
			case UITextView textView:
				return ((int)textView.SelectedRange.Location, (int)textView.SelectedRange.Length);
			default:
				return (-1, -1);
		}
	}

	static void CollapseNativeSelection(PlatformView platformView)
	{
		switch (platformView)
		{
			case UISearchBar searchBar:
				CollapseNativeSelection(searchBar.SearchTextField);
				break;
			case UITextField textField:
				textField.SelectedTextRange = textField.GetTextRange(textField.BeginningOfDocument, textField.BeginningOfDocument);
				break;
			case UITextView textView:
				textView.SelectedRange = new NSRange(0, 0);
				break;
		}
	}

	static UITextField GetTextField(PlatformView platformView) => platformView switch
	{
		UITextField textField => textField,
		UISearchBar searchBar => searchBar.SearchTextField,
		_ => throw new InvalidOperationException($"Unexpected platform view {platformView.GetType()}")
	};

	[Theory]
	[InlineData(InputKind.Entry)]
	[InlineData(InputKind.SearchBar)]
	public async Task TextIsSelectedWhenEditingDidBeginWhileTheBehaviorIsAttached(InputKind kind)
	{
		SetupBuilder();

		var behavior = new CountingSelectAllTextBehavior();
		var input = CreateInput(kind);
		input.Behaviors.Add(behavior);

		await AttachAndRun(input, async handler =>
		{
			await input.OnLoadedAsync();
			var textField = GetTextField(handler.PlatformView!);

			Assert.Equal(1, behavior.AttachedCount);
			CollapseNativeSelection(textField);
			Assert.False(IsAllTextSelected(textField), DescribeNativeSelection(textField));

			textField.SendActionForControlEvents(UIControlEvent.EditingDidBegin);

			await AssertAllTextIsSelectedAsync(handler);
		});
	}

	[Theory]
	[InlineData(InputKind.Entry)]
	[InlineData(InputKind.SearchBar)]
	public async Task TextIsNotSelectedWhenEditingDidBeginAfterTheBehaviorIsRemoved(InputKind kind)
	{
		SetupBuilder();

		var behavior = new CountingSelectAllTextBehavior();
		var input = CreateInput(kind);
		input.Behaviors.Add(behavior);

		await AttachAndRun(input, async handler =>
		{
			await input.OnLoadedAsync();
			var textField = GetTextField(handler.PlatformView!);
			CollapseNativeSelection(textField);
			textField.SendActionForControlEvents(UIControlEvent.EditingDidBegin);
			await AssertAllTextIsSelectedAsync(handler);

			input.Behaviors.Remove(behavior);

			Assert.Equal(1, behavior.DetachedCount);
			CollapseNativeSelection(textField);
			textField.SendActionForControlEvents(UIControlEvent.EditingDidBegin);
			await AssertTextStaysUnselectedAsync(handler);
		});
	}

	[Theory]
	[InlineData(InputKind.Entry)]
	[InlineData(InputKind.SearchBar)]
	public async Task TextIsSelectedWhenEditingDidBeginAfterTheBehaviorAttachedAgain(InputKind kind)
	{
		SetupBuilder();

		var behavior = new CountingSelectAllTextBehavior();
		var input = CreateInput(kind);
		input.Behaviors.Add(behavior);

		await AttachAndRun(input, async handler =>
		{
			await input.OnLoadedAsync();
			var textField = GetTextField(handler.PlatformView!);

			input.Behaviors.Remove(behavior);
			input.Behaviors.Add(behavior);

			Assert.Equal(2, behavior.AttachedCount);
			CollapseNativeSelection(textField);
			textField.SendActionForControlEvents(UIControlEvent.EditingDidBegin);

			await AssertAllTextIsSelectedAsync(handler);
		});
	}

	[Theory]
	[InlineData(InputKind.Entry)]
	[InlineData(InputKind.Editor)]
	[InlineData(InputKind.SearchBar)]
	public async Task PlatformViewIsCollectedAfterTheBehaviorIsRemovedFromAnInputThatIsStillReferenced(InputKind kind)
	{
		SetupBuilder();

		var behavior = new SelectAllTextBehavior();
		var input = CreateInput(kind);
		input.Behaviors.Add(behavior);
		WeakReference? platformViewReference = null;

		await AttachAndRun(input, async handler =>
		{
			await input.OnLoadedAsync();
			platformViewReference = new WeakReference(handler.PlatformView);
		});

		await input.OnUnloadedAsync();

		await InvokeOnMainThreadAsync(() =>
		{
			input.Behaviors.Remove(behavior);
			((IElementHandler?)input.Handler)?.DisconnectHandler();
			input.Handler = null;
		});

		Assert.NotNull(platformViewReference);

		// The input is still referenced: only a handler that the behavior left subscribed to it can keep the platform view alive.
		await WaitForGCAsync(platformViewReference);

		GC.KeepAlive(input);
	}

	// MAUI raises Focused only with IsFocused true, so the behavior's handler is called directly to reach its "not focused" branch.
	// TextIsSelectedWhenTheViewIsFocusedWhileTheBehaviorIsAttached covers the handler's subscription to the real event.
	[Fact]
	public async Task EditorTextIsNotSelectedWhenTheFocusedEventReportsNoFocus()
	{
		SetupBuilder();

		var behavior = new CountingSelectAllTextBehavior();
		var editor = new Editor { Text = text, WidthRequest = 200, HeightRequest = 80 };
		editor.Behaviors.Add(behavior);

		await AttachAndRun(editor, async handler =>
		{
			await editor.OnLoadedAsync();

			Assert.Equal(1, behavior.AttachedCount);
			CollapseNativeSelection(handler.PlatformView!);

			SelectAllTextBehavior.OnTextViewFocussed(editor, new FocusEventArgs(editor, false));

			await AssertTextStaysUnselectedAsync(handler);

			// The same call with IsFocused true selects the text, so the handler was reached.
			SelectAllTextBehavior.OnTextViewFocussed(editor, new FocusEventArgs(editor, true));

			await AssertAllTextIsSelectedAsync(handler);
		});
	}

	// The behavior is attached directly, not through Behaviors, so that a platform view the behavior does not support fails this test
	// instead of ending the app from MAUI's Loaded callback.
	[Fact]
	public async Task SearchBarTextIsSelectedWhenEditingDidBeginOnlyWhileTheBehaviorIsAttached()
	{
		SetupBuilder();

		var searchBar = new SearchBar { Text = text, WidthRequest = 200 };
		var probe = new SelectAllTextBehaviorProbe();

		await AttachAndRun(searchBar, async handler =>
		{
			await searchBar.OnLoadedAsync();
			var platformView = handler.PlatformView!;
			var textField = GetTextField(platformView);

			probe.AttachTo(searchBar, platformView);

			try
			{
				CollapseNativeSelection(platformView);
				Assert.False(IsAllTextSelected(platformView), DescribeNativeSelection(platformView));

				textField.SendActionForControlEvents(UIControlEvent.EditingDidBegin);

				await AssertAllTextIsSelectedAsync(handler);
			}
			finally
			{
				probe.DetachFrom(searchBar, platformView);
			}

			CollapseNativeSelection(platformView);
			textField.SendActionForControlEvents(UIControlEvent.EditingDidBegin);

			await AssertTextStaysUnselectedAsync(handler);
		});
	}

	[Fact]
	public async Task TextViewIsOnlySupportedForAnEditor()
	{
		SetupBuilder();

		var entry = new Entry { Text = text };
		var probe = new SelectAllTextBehaviorProbe();

		await InvokeOnMainThreadAsync(() =>
		{
			var textView = new UITextView();

			var exception = Assert.Throws<NotSupportedException>(() => probe.AttachTo(entry, textView));

			Assert.Equal($"Control of type: {nameof(UITextView)} is not supported by this effect.", exception.Message);
		});
	}

	// The two checks below are defensive: ApplyBehaviorToControl only passes a non-null UITextField to ApplyToTextField, and UIKit raises
	// EditingDidBegin with the UITextField as its sender. The private methods are called directly to reach them.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ApplyToTextFieldThrowsInvalidOperationExceptionForAMissingTextField(bool shouldApply)
	{
		SetupBuilder();

		var method = typeof(SelectAllTextBehavior).GetMethod("ApplyToTextField", BindingFlags.Static | BindingFlags.NonPublic);
		Assert.True(method is not null, "SelectAllTextBehavior.ApplyToTextField no longer exists: update the tests that call it.");

		await InvokeOnMainThreadAsync(() =>
		{
			var exception = Assert.Throws<TargetInvocationException>(() => method.Invoke(null, [null, shouldApply]));

			var innerException = Assert.IsType<InvalidOperationException>(exception.InnerException);
			Assert.Equal("The Platform View can't be null.", innerException.Message);
		});
	}

	[Fact]
	public async Task EditingDidBeginThrowsInvalidOperationExceptionForASenderThatIsNotATextField()
	{
		SetupBuilder();

		// The handler of EditingDidBegin is a static local function of ApplyToTextField: the compiler gives it a name that contains its own.
		var method = typeof(SelectAllTextBehavior).GetMethods(BindingFlags.Static | BindingFlags.NonPublic).SingleOrDefault(static candidate => candidate.Name.Contains("OnEditingDidBegin", StringComparison.Ordinal));
		Assert.True(method is not null, "The EditingDidBegin handler of SelectAllTextBehavior no longer exists: update the tests that call it.");

		await InvokeOnMainThreadAsync(() =>
		{
			using var notATextField = new UIView();

			var exception = Assert.Throws<TargetInvocationException>(() => method.Invoke(null, [notATextField, EventArgs.Empty]));

			var innerException = Assert.IsType<InvalidOperationException>(exception.InnerException);
			Assert.Equal($"The Platform View should be of the type {nameof(UITextField)}.", innerException.Message);
		});
	}

	[Fact]
	public async Task EditorTracesAWarningOnMacCatalystOnly()
	{
		SetupBuilder();

		var lines = new List<string>();
		var listener = new LineTraceListener(lines);
		var behavior = new SelectAllTextBehavior();
		var editor = new Editor { Text = text, WidthRequest = 200, HeightRequest = 80 };
		var entry = new Entry { Text = text, WidthRequest = 200 };

		Trace.Listeners.Add(listener);

		try
		{
			await AttachAndRun(new VerticalStackLayout { editor, entry }, async _ =>
			{
				await editor.OnLoadedAsync();
				await entry.OnLoadedAsync();

				entry.Behaviors.Add(behavior);
				entry.Behaviors.Remove(behavior);

				Assert.DoesNotContain(lines, static line => line.Contains(nameof(SelectAllTextBehavior), StringComparison.Ordinal));

				editor.Behaviors.Add(behavior);
				editor.Behaviors.Remove(behavior);
			});
		}
		finally
		{
			Trace.Listeners.Remove(listener);
		}

		var warnings = lines.Where(static line => line.Contains(nameof(SelectAllTextBehavior), StringComparison.Ordinal)).ToList();

		if (OperatingSystem.IsMacCatalyst())
		{
			// One warning when the behavior attaches to the Editor and one when it detaches.
			Assert.Equal(2, warnings.Count);
			Assert.All(warnings, static warning => Assert.Equal($"WARNING: {nameof(SelectAllTextBehavior)} does not support {typeof(Editor).FullName} on MacCatalyst. For more information, see https://github.com/CommunityToolkit/Maui/issues/432", warning));
		}
		else
		{
			Assert.Empty(warnings);
		}
	}

	sealed class LineTraceListener(List<string> lines) : TraceListener
	{
		public override void Write(string? message) => lines.Add(message ?? string.Empty);

		public override void WriteLine(string? message) => lines.Add(message ?? string.Empty);
	}
}