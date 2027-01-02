using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using AndroidX.AppCompat.App;
using AndroidX.Core.View;

namespace CommunityToolkit.Maui.DeviceTests;

// An activity that a .NET MAUI Window can own: .NET MAUI replaces the content of the activity of a Window, and the runner needs the content of its own activity.
// Only in such a Window does .NET MAUI show a popup in the dialog window that it has in an app.
[Activity(
	Name = "com.communitytoolkit.maui.devicetests.popup.PopupHostActivity",
	Exported = false,
	Theme = "@style/Maui.MainTheme.NoActionBar",
	ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public sealed class PopupHostActivity : AppCompatActivity
{
	const string launchIdExtra = "com.communitytoolkit.maui.devicetests.popup.PopupHostLaunchId";

	static readonly Dictionary<string, TaskCompletionSource<PopupHostActivity>> launches = [];

	readonly TaskCompletionSource destroyedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

	bool isLaunchCompleted;

	public PopupHostActivity()
	{
	}

	public PopupHostActivity(IntPtr handle, JniHandleOwnership transfer)
		: base(handle, transfer)
	{
	}

	public Task DestroyedTask => destroyedSource.Task;

	public static async Task<PopupHostActivity> StartAsync(Activity runnerActivity, TimeSpan timeout)
	{
		var launchId = Guid.NewGuid().ToString("N");
		var resumedSource = new TaskCompletionSource<PopupHostActivity>(TaskCreationOptions.RunContinuationsAsynchronously);
		launches.Add(launchId, resumedSource);
		runnerActivity.StartActivity(new Intent(runnerActivity, typeof(PopupHostActivity)).PutExtra(launchIdExtra, launchId));

		try
		{
			return await resumedSource.Task.WaitAsync(timeout);
		}
		finally
		{
			launches.Remove(launchId);
		}
	}

	protected override void OnCreate(Bundle? savedInstanceState)
	{
		var runnerContext = MauiProgramDefaults.DefaultContext;
		if (TestActivity.Material3ThemeWhenEnabled is int material3Theme)
		{
			SetTheme(material3Theme);
		}

		// No saved fragments: a popup belongs to the test that showed it
		base.OnCreate(null);

		// .NET MAUI lays the activity of an app out edge to edge
		if (Window is Android.Views.Window window)
		{
			WindowCompat.SetDecorFitsSystemWindows(window, false);
		}

		// The test app's OnCreate lifecycle event made this activity the context that later tests create their views with
		AndroidHostContext.Restore(runnerContext);
	}

	protected override void OnResume()
	{
		base.OnResume();

		if (Intent?.GetStringExtra(launchIdExtra) is string launchId && launches.TryGetValue(launchId, out var resumedSource))
		{
			isLaunchCompleted = true;
			resumedSource.TrySetResult(this);
		}
		else if (!isLaunchCompleted)
		{
			// Its StartAsync timed out, so no test finishes it: it must not stay in front of the runner
			Finish();
		}
	}

	protected override void OnDestroy()
	{
		base.OnDestroy();
		destroyedSource.TrySetResult();
	}
}