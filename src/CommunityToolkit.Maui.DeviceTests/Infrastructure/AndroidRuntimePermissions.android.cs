using Android.Content.PM;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.DeviceTests.Runners.HeadlessRunner;

namespace CommunityToolkit.Maui.DeviceTests;

static class AndroidRuntimePermissions
{
	static Android.Content.Context AppContext => MauiProgramDefaults.DefaultContext;

	public static bool IsGranted(string permission) =>
		AppContext.CheckSelfPermission(permission) == Permission.Granted;

	// Revoking a runtime permission kills the app process, so tests never revoke: the permissions stay granted until XHarness
	// uninstalls the app. Tests that need a denied permission use a Context whose permission checks are denied instead.
	public static void EnsureGranted(params string[] permissions)
	{
		foreach (var permission in permissions.Where(permission => !IsGranted(permission)))
		{
			TryGrant(permission);
		}

		Skip.IfNot(permissions.All(IsGranted),
			$"The app does not have {string.Join(" and ", permissions)} and the instrumentation could not grant it (start the tests through eng/devices/android.ps1, or grant it in the app settings).");
	}

	// The instrumentation's UiAutomation has the identity of the adb shell; AndroidX's GrantPermissionRule grants permissions the same way.
	public static string RunShellCommand(string command)
	{
		var uiAutomation = MauiTestInstrumentation.Current?.UiAutomation
			?? throw new InvalidOperationException("The app was not started by an instrumentation, so it has no UiAutomation to run shell commands.");

		using var descriptor = uiAutomation.ExecuteShellCommand(command);
		using var stream = new Android.Runtime.InputStreamInvoker(new Android.OS.ParcelFileDescriptor.AutoCloseInputStream(descriptor));
		using var reader = new StreamReader(stream);
		return reader.ReadToEnd();
	}

	static void TryGrant(string permission)
	{
		try
		{
			_ = RunShellCommand($"pm grant {AppContext.PackageName} {permission}");
		}
		catch (Exception ex)
		{
			Android.Util.Log.Warn("AndroidRuntimePermissions", $"Could not grant {permission}: {ex.Message}");
		}
	}
}