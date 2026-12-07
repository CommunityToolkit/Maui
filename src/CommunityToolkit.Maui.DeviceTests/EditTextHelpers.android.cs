using Android.Widget;
using Google.Android.Material.TextField;
using Microsoft.Maui.Platform;
using AView = Android.Views.View;
using AViewGroup = Android.Views.ViewGroup;

namespace CommunityToolkit.Maui.DeviceTests;

// At the app root because the tests of several behaviors and the keyboard helpers share it. Material 3 hosts the EditText of an Entry or a
// SearchBar in a TextInputLayout, and the SearchView of the default SearchBar keeps its query editor among its children.
static class EditTextHelpers
{
	public static EditText GetEditText(InputView input) =>
		GetEditText((input.Handler as IPlatformViewHandler)?.PlatformView ?? throw new InvalidOperationException("The view has no platform view."));

	public static EditText GetEditText(AView platformView) => platformView switch
	{
		EditText editText => editText,
		TextInputLayout { EditText: EditText editText } => editText,
		AViewGroup viewGroup when viewGroup.GetFirstChildOfType<EditText>() is EditText editText => editText,
		_ => throw new InvalidOperationException($"The platform view {platformView.GetType().FullName} has no EditText.")
	};
}
