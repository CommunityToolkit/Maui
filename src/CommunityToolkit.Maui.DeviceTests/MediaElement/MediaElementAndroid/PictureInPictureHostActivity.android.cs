using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using AndroidX.AppCompat.App;
using AndroidX.Lifecycle;

namespace CommunityToolkit.Maui.DeviceTests;

// The runner's activity doesn't declare SupportsPictureInPicture, and its attribute is generated, so the picture-in-picture tests show their
// view in this AndroidX activity, which declares it like an app's MainActivity does (issue #3556).
// It runs in its own task, as an app's MainActivity is the root of its task. In the runner's task, picture-in-picture moves it to a new task,
// and when Android's window shell loses track of that move ("PipTransition did not find a PiP change", seen on the API 36.1 and 37 emulators)
// it removes the task the request came from: the runner's, so every later test has no activity to show its views in.
[Activity(
	Name = "com.communitytoolkit.maui.devicetests.mediaelement.PictureInPictureHostActivity",
	Exported = false,
	Theme = "@style/Maui.MainTheme.NoActionBar",
	SupportsPictureInPicture = true,
	LaunchMode = LaunchMode.SingleTop,
	TaskAffinity = "com.communitytoolkit.maui.devicetests.pictureinpicture",
	ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
public sealed class PictureInPictureHostActivity : AppCompatActivity
{
	const string launchIdExtra = "com.communitytoolkit.maui.devicetests.mediaelement.PictureInPictureLaunchId";

	static readonly Dictionary<string, TaskCompletionSource<PictureInPictureHostActivity>> launches = [];

	readonly TaskCompletionSource destroyedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

	AppCompatActivity? runnerActivity;

	public PictureInPictureHostActivity()
	{
	}

	public PictureInPictureHostActivity(IntPtr handle, JniHandleOwnership transfer)
		: base(handle, transfer)
	{
	}

	public Task DestroyedTask => destroyedSource.Task;

	/// <summary>Starts the activity in a task in front of <paramref name="runnerActivity"/>'s and waits until it is resumed. Call on the UI thread.</summary>
	public static async Task<PictureInPictureHostActivity> StartAsync(AppCompatActivity runnerActivity, int timeout)
	{
		var launchId = Guid.NewGuid().ToString("N");
		var resumedSource = new TaskCompletionSource<PictureInPictureHostActivity>(TaskCreationOptions.RunContinuationsAsynchronously);
		launches.Add(launchId, resumedSource);

		// Started from the runner's activity, the new task returns to the runner's when it ends
		runnerActivity.StartActivity(new Intent(runnerActivity, typeof(PictureInPictureHostActivity)).AddFlags(ActivityFlags.NewTask).PutExtra(launchIdExtra, launchId));
		try
		{
			var hostActivity = await resumedSource.Task.WaitAsync(TimeSpan.FromMilliseconds(timeout));
			hostActivity.runnerActivity = runnerActivity;
			return hostActivity;
		}
		finally
		{
			launches.Remove(launchId);

			// As in MediaElementHostActivity: the test app's OnCreate lifecycle event made this activity the context that every later test
			// builds its views with, and it must stay the runner's activity, which outlives this one
			AndroidHostContext.Restore(runnerActivity);
		}
	}

	/// <summary>Finishes the activity, waits until it is destroyed and the runner's activity is back in front, and makes the runner's activity the current one again.</summary>
	public async Task FinishAndWaitAsync(int timeout)
	{
		if (!IsFinishing)
		{
			Finish();
		}

		await DestroyedTask.WaitAsync(TimeSpan.FromMilliseconds(timeout));

		if (runnerActivity is AppCompatActivity runner)
		{
			// Fails here, not in every later test, when the runner's activity isn't shown any more
			await AssertHelpers.AssertEventually(
				() => runner.Lifecycle.CurrentState.IsAtLeast(Lifecycle.State.Resumed ?? throw new InvalidOperationException("Lifecycle.State.Resumed cannot be null")),
				timeout,
				message: "The runner's activity never came back to the front.");

			// The runner's activity resumed while this one was in picture-in-picture, so Android doesn't resume it again now, and
			// Platform.CurrentActivity can still name this destroyed activity (seen on API 27, where the next test started its activity from it
			// as from a context that isn't an activity): the library code of later tests uses the current activity
			Microsoft.Maui.ApplicationModel.Platform.OnResume(runner);
		}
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
