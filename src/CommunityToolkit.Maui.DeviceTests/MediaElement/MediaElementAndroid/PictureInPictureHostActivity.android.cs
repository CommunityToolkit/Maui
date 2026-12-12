using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using AndroidX.AppCompat.App;

namespace CommunityToolkit.Maui.DeviceTests;

// The runner's activity doesn't declare SupportsPictureInPicture, and its attribute is generated, so the picture-in-picture tests show their
// view in this AndroidX activity, which declares it like an app's MainActivity does (issue #3556)
[Activity(
	Name = "com.communitytoolkit.maui.devicetests.mediaelement.PictureInPictureHostActivity",
	Exported = false,
	Theme = "@style/Maui.MainTheme.NoActionBar",
	SupportsPictureInPicture = true,
	LaunchMode = LaunchMode.SingleTop,
	ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
public sealed class PictureInPictureHostActivity : AppCompatActivity
{
	const string launchIdExtra = "com.communitytoolkit.maui.devicetests.mediaelement.PictureInPictureLaunchId";

	static readonly Dictionary<string, TaskCompletionSource<PictureInPictureHostActivity>> launches = [];

	readonly TaskCompletionSource destroyedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public PictureInPictureHostActivity()
	{
	}

	public PictureInPictureHostActivity(IntPtr handle, JniHandleOwnership transfer)
		: base(handle, transfer)
	{
	}

	public Task DestroyedTask => destroyedSource.Task;

	/// <summary>Starts the activity in front of <paramref name="runnerActivity"/> and waits until it is resumed. Call on the UI thread.</summary>
	public static async Task<PictureInPictureHostActivity> StartAsync(Activity runnerActivity, int timeout)
	{
		var launchId = Guid.NewGuid().ToString("N");
		var resumedSource = new TaskCompletionSource<PictureInPictureHostActivity>(TaskCreationOptions.RunContinuationsAsynchronously);
		launches.Add(launchId, resumedSource);

		runnerActivity.StartActivity(new Intent(runnerActivity, typeof(PictureInPictureHostActivity)).PutExtra(launchIdExtra, launchId));
		try
		{
			return await resumedSource.Task.WaitAsync(TimeSpan.FromMilliseconds(timeout));
		}
		finally
		{
			launches.Remove(launchId);

			// As in MediaElementHostActivity: the test app's OnCreate lifecycle event made this activity the context that every later test
			// builds its views with, and it must stay the runner's activity, which outlives this one
			AndroidHostContext.Restore(runnerActivity);
		}
	}

	/// <summary>Finishes the activity and waits until it is destroyed.</summary>
	public async Task FinishAndWaitAsync(int timeout)
	{
		if (!IsFinishing)
		{
			Finish();
		}

		await DestroyedTask.WaitAsync(TimeSpan.FromMilliseconds(timeout));
	}

	protected override void OnResume()
	{
		base.OnResume();

		if (Intent?.GetStringExtra(launchIdExtra) is string launchId && launches.TryGetValue(launchId, out var resumedSource))
		{
			resumedSource.TrySetResult(this);
		}
	}

	protected override void OnDestroy()
	{
		base.OnDestroy();
		destroyedSource.TrySetResult();
	}
}
