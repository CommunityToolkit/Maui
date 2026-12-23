using Android.Widget;
using CommunityToolkit.Maui.Behaviors;
using Microsoft.Maui.Handlers;
using PlatformView = Android.Views.View;

namespace CommunityToolkit.Maui.DeviceTests;

// The binding has no getter for the flag that EditText.SetSelectAllOnFocus sets, so the tests focus the EditText and read the selection
// that Android makes.
public partial class SelectAllTextBehaviorTests
{
	static bool CanAssertPlatformViewIsCollected => false;

	private static partial Func<Task> ObservePlatformTextChanged(InputView input) => static () => Task.CompletedTask;

	static partial void ReplaceSoftwareKeyboard(InputView input) => SoftKeyboardHelpers.KeepFocusFromShowingTheKeyboard(input);

	public static TheoryData<InputKind> InputKinds =>
		[InputKind.Entry, InputKind.Editor, InputKind.SearchBar, InputKind.Material3Entry, InputKind.Material3Editor, InputKind.Material3SearchBar];

	static partial void RegisterTheHandlersOf(InputKind kind, MauiAppBuilder builder)
	{
		switch (kind)
		{
			case InputKind.Material3Entry:
				builder.ConfigureMauiHandlers(static handlers => handlers.AddHandler<Entry, EntryHandler2>());
				break;

			case InputKind.Material3Editor:
				builder.ConfigureMauiHandlers(static handlers => handlers.AddHandler<Editor, EditorHandler2>());
				break;

			case InputKind.Material3SearchBar:
				builder.ConfigureMauiHandlers(static handlers => handlers.AddHandler<SearchBar, SearchBarHandler2>());
				break;
		}
	}

	static (int Start, int Length) GetNativeSelection(PlatformView platformView)
	{
		var editText = EditTextHelpers.GetEditText(platformView);

		return (editText.SelectionStart, editText.SelectionEnd - editText.SelectionStart);
	}

	static void CollapseNativeSelection(PlatformView platformView) => EditTextHelpers.GetEditText(platformView).SetSelection(0);

	[Fact]
	public async Task AttachingAndDetachingDoNothingForAPlatformViewWithoutAnEditText()
	{
		SetupBuilder();

		var probe = new SelectAllTextBehaviorProbe();
		var entry = new Entry { Text = text };

		await InvokeOnMainThreadAsync(() =>
		{
			using var plainView = new PlatformView(MauiContext.Context!);
			using var emptyLayout = new FrameLayout(MauiContext.Context!);

			foreach (var platformView in new PlatformView[] { plainView, emptyLayout })
			{
				Assert.Null(Record.Exception(() => probe.AttachTo(entry, platformView)));
				Assert.Null(Record.Exception(() => probe.DetachFrom(entry, platformView)));
			}
		});
	}

	// Safety net: a keyboard that something else still brought up must not outlive the test.
	protected override async ValueTask DisposeAsyncCore()
	{
		try
		{
			await base.DisposeAsyncCore();
		}
		finally
		{
			_ = await SoftKeyboardHelpers.HideAsync();
		}
	}
}