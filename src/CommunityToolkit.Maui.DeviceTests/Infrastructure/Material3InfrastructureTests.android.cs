using System.Reflection;
using Android.Util;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.DeviceTestsInfrastructure)]
public class Material3InfrastructureTests : CommunityToolkitHandlerTestBase
{
	// A Material 3 leg that ran the default handlers, or a default leg that ran the Material 3 ones, would pass and prove nothing.
	[Fact]
	public async Task AppRunsTheMaterial3HandlersAndThemeExactlyWhenItWasBuiltForMaterial3()
	{
		SetupBuilder();

		var wasBuiltForMaterial3 = typeof(Material3InfrastructureTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
			.Any(static attribute => attribute.Key == "CtmDeviceTestsMaterial3" && attribute.Value == "true");
		var isMaterial3Enabled = AppContext.TryGetSwitch("Microsoft.Maui.RuntimeFeature.IsMaterial3Enabled", out var isEnabled) && isEnabled;

		Assert.Equal(wasBuiltForMaterial3, isMaterial3Enabled);

		var (entryHandler, editorHandler, searchBarHandler, isMaterial3Theme) = await InvokeOnMainThreadAsync(() =>
			(new Entry().ToHandler(MauiContext), new Editor().ToHandler(MauiContext), new SearchBar().ToHandler(MauiContext), IsMaterial3Theme()));

		if (wasBuiltForMaterial3)
		{
			Assert.IsType<EntryHandler2>(entryHandler);
			Assert.IsType<EditorHandler2>(editorHandler);
			Assert.IsType<SearchBarHandler2>(searchBarHandler);
		}
		else
		{
			Assert.IsType<EntryHandler>(entryHandler);
			Assert.IsType<EditorHandler>(editorHandler);
			Assert.IsType<SearchBarHandler>(searchBarHandler);
		}

		Assert.Equal(wasBuiltForMaterial3, isMaterial3Theme);
	}

	static bool IsMaterial3Theme()
	{
		using var value = new TypedValue();

		return SoftKeyboardHelpers.RunnerActivity.Theme?.ResolveAttribute(Resource.Attribute.isMaterial3Theme, value, true) is true && value.Data != 0;
	}
}