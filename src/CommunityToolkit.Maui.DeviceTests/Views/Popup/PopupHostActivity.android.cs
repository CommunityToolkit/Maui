using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using AndroidX.AppCompat.App;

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
	static TaskCompletionSource<PopupHostActivity>? resumedSource;

	readonly TaskCompletionSource destroyedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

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
		var source = resumedSource = new TaskCompletionSource<PopupHostActivity>(TaskCreationOptions.RunContinuationsAsynchronously);
		runnerActivity.StartActivity(new Intent(runnerActivity, typeof(PopupHostActivity)));

		try
		{
			return await source.Task.WaitAsync(timeout);
		}
		finally
		{
			// An activity that comes up after the timeout finds no source and finishes itself
			resumedSource = null;
		}
	}

	protected override void OnCreate(Bundle? savedInstanceState)
	{
		var runnerContext = MauiProgramDefaults.DefaultContext;

		// No saved fragments: a popup belongs to the test that showed it
		base.OnCreate(null);

		// The test app's OnCreate lifecycle event made this activity the context that later tests create their views with
		AndroidHostContext.Restore(runnerContext);

		if (resumedSource is null)
		{
			Finish();
		}
	}

	protected override void OnResume()
	{
		base.OnResume();
		resumedSource?.TrySetResult(this);
	}

	protected override void OnDestroy()
	{
		base.OnDestroy();
		destroyedSource.TrySetResult();
	}
}
