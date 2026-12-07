using CommunityToolkit.Maui.Behaviors;
using AEditText = Android.Widget.EditText;
using PlatformView = Android.Views.View;

namespace CommunityToolkit.Maui.DeviceTests;

// The binding has no getter for the flag that EditText.SetSelectAllOnFocus sets, so the tests focus the EditText and read the selection
// that Android makes.
public partial class SelectAllTextBehaviorTests
{
	static bool CanAssertPlatformViewIsCollected => false;

	static partial void ReplaceSoftwareKeyboard(InputView input) => SoftKeyboardHelpers.KeepFocusFromShowingTheKeyboard(input);

	static (int Start, int Length) GetNativeSelection(PlatformView platformView)
	{
		var editText = GetEditText(platformView);

		return (editText.SelectionStart, editText.SelectionEnd - editText.SelectionStart);
	}

	static void CollapseNativeSelection(PlatformView platformView) => GetEditText(platformView).SetSelection(0);

	// Under Material 3 the platform view is a TextInputLayout that hosts the EditText
	static AEditText GetEditText(PlatformView platformView) => platformView switch
	{
		AEditText editText => editText,
		Google.Android.Material.TextField.TextInputLayout { EditText: { } editText } => editText,
		_ => throw new InvalidOperationException($"Unexpected platform view {platformView.GetType()}")
	};

	[Fact]
	public async Task BehaviorDoesNothingForAPlatformViewWithoutAnEditText()
	{
		SetupBuilder();

		// A SearchBar is an InputView, but its platform view is a SearchView: it has neither an EditText nor a TextInputLayout to configure,
		// so the behavior attaches and detaches without throwing.
		var behavior = new CountingSelectAllTextBehavior();
		var searchBar = new SearchBar { Text = text, WidthRequest = 200 };
		searchBar.Behaviors.Add(behavior);

		await AttachAndRun(searchBar, async handler =>
		{
			await searchBar.OnLoadedAsync();

			Assert.IsNotType<AEditText>(handler.PlatformView);
			Assert.Equal(1, behavior.AttachedCount);
		});

		await searchBar.OnUnloadedAsync();

		Assert.Equal(1, behavior.DetachedCount);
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