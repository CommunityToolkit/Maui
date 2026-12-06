using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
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
	const string launchIdExtra = "com.communitytoolkit.maui.devicetests.mediaelement.LaunchId";

	// Each StartAsync is a launch of its own, which the intent names: an activity that comes up after its launch timed out finishes itself and
	// cannot complete the launch of a later test. Only the UI thread uses the launches.
	static readonly Dictionary<string, Launch> launches = [];

	readonly TaskCompletionSource destroyed = new(TaskCreationOptions.RunContinuationsAsynchronously);

	Launch? launch;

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

	/// <summary>
	/// Runs in OnDestroy, where <see cref="Activity.IsDestroyed"/> is true already and the window is still whole: what an app, or Android when it
	/// relaunches the activity with its window preserved, does to the views of the activity before the window is torn down.
	/// </summary>
	public Action? HandleDestroy { get; set; }

	/// <summary>
	/// Starts the activity in front of <paramref name="runnerActivity"/> and waits until it is resumed. When that takes longer than
	/// <paramref name="timeout"/>, the activity finishes as soon as it is created, or at once if it was created already. Call on the UI thread.
	/// </summary>
	/// <param name="handleCreate">Runs at the end of OnCreate, before the window of the activity is attached.</param>
	public static async Task<MediaElementHostActivity> StartAsync(Activity runnerActivity, int timeout, Action<MediaElementHostActivity>? handleCreate = null)
	{
		var launch = new Launch(Guid.NewGuid().ToString("N"), runnerActivity, handleCreate);
		launches.Add(launch.Id, launch);

		runnerActivity.StartActivity(new Intent(runnerActivity, typeof(MediaElementHostActivity)).PutExtra(launchIdExtra, launch.Id));
		try
		{
			return await launch.Resumed.Task.WaitAsync(TimeSpan.FromMilliseconds(timeout));
		}
		catch (TimeoutException)
		{
			launch.IsAbandoned = true;
			if (launch.Activity is MediaElementHostActivity createdActivity)
			{
				launches.Remove(launch.Id);
				createdActivity.Finish();
			}

			throw;
		}
	}

	protected override void OnCreate(Bundle? savedInstanceState)
	{
		var contextBeforeCreate = MauiProgramDefaults.DefaultContext;
		base.OnCreate(savedInstanceState);

		var launchId = Intent?.GetStringExtra(launchIdExtra);
		launch = launchId is not null && launches.TryGetValue(launchId, out var startedLaunch) ? startedLaunch : null;

		// The test app's OnCreate lifecycle event, raised by base.OnCreate, made this activity MauiProgramDefaults.DefaultContext, the context
		// that every later test builds and hosts its views with: it must stay the runner's activity, which outlives this one. The activity
		// restores it itself, so that one created after its launch timed out restores it too. An activity that Android recreated after its
		// launch had ended has no launch any more, and restores the context it found.
		AndroidHostContext.Restore(launch?.RunnerActivity ?? contextBeforeCreate);

		// No StartAsync waits for this activity (its launch timed out, or Android recreated it): it must not stay in front of the runner.
		if (launch is null || launch.IsAbandoned)
		{
			if (launch is not null)
			{
				launches.Remove(launch.Id);
			}

			Finish();
			return;
		}

		launch.Activity = this;
		launch.HandleCreate?.Invoke(this);
	}

	protected override void OnResume()
	{
		base.OnResume();
		if (launch is { IsAbandoned: false } && launch.Resumed.TrySetResult(this))
		{
			launches.Remove(launch.Id);
		}
	}

	protected override void OnDestroy()
	{
		CurrentActivityWhenDestroyed = MauiPlatform.CurrentActivity;
		HandleDestroy?.Invoke();
		base.OnDestroy();
		destroyed.TrySetResult();
	}

	sealed class Launch(string id, Activity runnerActivity, Action<MediaElementHostActivity>? handleCreate)
	{
		public string Id { get; } = id;

		public Activity RunnerActivity { get; } = runnerActivity;

		public Action<MediaElementHostActivity>? HandleCreate { get; } = handleCreate;

		public TaskCompletionSource<MediaElementHostActivity> Resumed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public MediaElementHostActivity? Activity { get; set; }

		public bool IsAbandoned { get; set; }
	}
}