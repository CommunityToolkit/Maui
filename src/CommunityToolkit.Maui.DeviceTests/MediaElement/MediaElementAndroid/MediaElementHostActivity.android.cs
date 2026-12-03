using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Runtime;
using MauiPlatform = Microsoft.Maui.ApplicationModel.Platform;

namespace CommunityToolkit.Maui.DeviceTests;

// A second activity in front of the runner's, for MauiMediaElement code that must tell the activity holding the view apart from
// Platform.CurrentActivity: when this activity finishes, Android resumes the runner's activity, which becomes the current one, before it
// destroys this one (https://github.com/CommunityToolkit/Maui/issues/3471).
[Activity(
	Name = "com.communitytoolkit.maui.devicetests.mediaelement.MediaElementHostActivity",
	Exported = false,
	ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
public sealed class MediaElementHostActivity : Activity
{
	static TaskCompletionSource<MediaElementHostActivity>? resumed;

	readonly TaskCompletionSource destroyed = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public MediaElementHostActivity()
	{
	}

	public MediaElementHostActivity(IntPtr handle, JniHandleOwnership transfer)
		: base(handle, transfer)
	{
	}

	/// <summary>Completes after OnDestroy. Android tears the window down after OnDestroy returns, in the same message.</summary>
	public Task Destroyed => destroyed.Task;

	public Activity? CurrentActivityWhenDestroyed { get; private set; }

	/// <summary>Call on the UI thread.</summary>
	public static async Task<MediaElementHostActivity> StartAsync(Activity runnerActivity, int timeout)
	{
		var started = new TaskCompletionSource<MediaElementHostActivity>(TaskCreationOptions.RunContinuationsAsynchronously);
		resumed = started;
		try
		{
			runnerActivity.StartActivity(new Intent(runnerActivity, typeof(MediaElementHostActivity)));

			return await started.Task.WaitAsync(TimeSpan.FromMilliseconds(timeout));
		}
		finally
		{
			// The test app's OnCreate lifecycle event makes every new activity MauiProgramDefaults.DefaultContext, the context that every later
			// test builds and hosts its views with: it must stay the runner's activity, which outlives this one.
			AndroidHostContext.Restore(runnerActivity);
		}
	}

	protected override void OnResume()
	{
		base.OnResume();
		Interlocked.Exchange(ref resumed, null)?.TrySetResult(this);
	}

	protected override void OnDestroy()
	{
		CurrentActivityWhenDestroyed = MauiPlatform.CurrentActivity;
		base.OnDestroy();
		destroyed.TrySetResult();
	}
}