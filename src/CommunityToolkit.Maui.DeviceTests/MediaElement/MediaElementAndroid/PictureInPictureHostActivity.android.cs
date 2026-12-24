using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.OS;
using Android.Runtime;
using Android.Views;
using AndroidX.AppCompat.App;
using AndroidX.Lifecycle;
using CommunityToolkit.Maui.DeviceTests.Runners.HeadlessRunner;

namespace CommunityToolkit.Maui.DeviceTests;

// The runner's activity doesn't declare SupportsPictureInPicture, and its attribute is generated, so the picture-in-picture tests show their
// view in this AndroidX activity, which declares it like an app's MainActivity does (issue #3556).
// It runs in its own task, as an app's MainActivity is the root of its task. When a picture-in-picture start fails late, Android's window shell
// removes the task the request came from ("PipTransition did not find a PiP change"): in the runner's task, every later test would have no
// activity to show its views in.
[Activity(
	Name = "com.communitytoolkit.maui.devicetests.mediaelement.PictureInPictureHostActivity",
	Exported = false,
	Theme = "@style/Maui.MainTheme.NoActionBar",
	SupportsPictureInPicture = true,
	TaskAffinity = "com.communitytoolkit.maui.devicetests.pictureinpicture",
	ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
public sealed class PictureInPictureHostActivity : PictureInPictureTestActivity
{
	public PictureInPictureHostActivity()
	{
	}

	public PictureInPictureHostActivity(IntPtr handle, JniHandleOwnership transfer)
		: base(handle, transfer)
	{
	}

	/// <summary>Starts the activity in a task in front of <paramref name="runnerActivity"/>'s and waits until it is resumed. Call on the UI thread.</summary>
	public static Task<PictureInPictureHostActivity> StartAsync(AppCompatActivity runnerActivity, int timeout) =>
		StartInOwnTaskAsync<PictureInPictureHostActivity>(runnerActivity, timeout);
}

// An app that declares SupportsPictureInPicture and forgets the ConfigurationChanges that keep Android from restarting the activity
[Activity(
	Name = "com.communitytoolkit.maui.devicetests.mediaelement.PictureInPictureHostActivityWithoutConfigurationChanges",
	Exported = false,
	Theme = "@style/Maui.MainTheme.NoActionBar",
	SupportsPictureInPicture = true,
	TaskAffinity = "com.communitytoolkit.maui.devicetests.pictureinpicture")]
public sealed class PictureInPictureHostActivityWithoutConfigurationChanges : PictureInPictureTestActivity
{
	public PictureInPictureHostActivityWithoutConfigurationChanges()
	{
	}

	public PictureInPictureHostActivityWithoutConfigurationChanges(IntPtr handle, JniHandleOwnership transfer)
		: base(handle, transfer)
	{
	}

	/// <summary>Starts the activity in a task in front of <paramref name="runnerActivity"/>'s and waits until it is resumed. Call on the UI thread.</summary>
	public static Task<PictureInPictureHostActivityWithoutConfigurationChanges> StartAsync(AppCompatActivity runnerActivity, int timeout) =>
		StartInOwnTaskAsync<PictureInPictureHostActivityWithoutConfigurationChanges>(runnerActivity, timeout);
}

public abstract class PictureInPictureTestActivity : AppCompatActivity
{
	const string launchIdExtra = "com.communitytoolkit.maui.devicetests.mediaelement.PictureInPictureLaunchId";

	static readonly Dictionary<string, TaskCompletionSource<PictureInPictureTestActivity>> launches = [];

	readonly TaskCompletionSource destroyedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

	AppCompatActivity? runnerActivity;
	bool isLaunchCompleted;
	bool isPictureInPictureStartReported;

	protected PictureInPictureTestActivity()
	{
	}

	protected PictureInPictureTestActivity(IntPtr handle, JniHandleOwnership transfer)
		: base(handle, transfer)
	{
	}

	public Task DestroyedTask => destroyedSource.Task;

	/// <summary>Runs in OnDestroy, where the window of the activity is still whole.</summary>
	public Action? HandleDestroy { get; set; }

	/// <summary>Runs when Android pauses the activity, after the lifecycle observers of the library.</summary>
	public Action? HandlePause { get; set; }

	/// <summary>Runs when Android reports that the activity is in picture-in-picture, or no longer is, before any other listener.</summary>
	public Action<bool>? HandlePictureInPictureModeChange { get; set; }

	/// <summary>The settings the toolkit gave Android, in order. Android has no call that reads them back.</summary>
	public List<PictureInPictureParams> AppliedPictureInPictureParams { get; } = [];

	/// <summary>Whether a request to enter picture-in-picture is accepted without reaching Android, so that the test makes every call that Android would make next.</summary>
	public bool ShouldOnlyAcceptPictureInPicture { get; set; }

	/// <summary>Thrown by every request to enter picture-in-picture, which then doesn't reach Android.</summary>
	public Java.Lang.RuntimeException? PictureInPictureRequestException { get; set; }

	public int PictureInPictureRequestCount { get; private set; }

	/// <summary>
	/// Whether Android 8 or 9 put the activity in picture-in-picture and hasn't told it so. <see cref="Activity.IsInPictureInPictureMode"/> asks Android itself there, so it's
	/// <see langword="true"/> without that report. The report was never seen missing on Android 10.
	/// </summary>
	public bool IsPictureInPictureStartUnreported => !OperatingSystem.IsAndroidVersionAtLeast(29) && !isPictureInPictureStartReported && IsInPictureInPictureMode;

	protected static async Task<TActivity> StartInOwnTaskAsync<TActivity>(AppCompatActivity runnerActivity, int timeout)
		where TActivity : PictureInPictureTestActivity
	{
		var launchId = Guid.NewGuid().ToString("N");
		var resumedSource = new TaskCompletionSource<PictureInPictureTestActivity>(TaskCreationOptions.RunContinuationsAsynchronously);
		launches.Add(launchId, resumedSource);

		// Started from the runner's activity, the new task returns to the runner's when it ends. MultipleTask: with NewTask alone, Android hands the
		// start to an activity that a start that timed out left behind.
		runnerActivity.StartActivity(new Intent(runnerActivity, typeof(TActivity)).AddFlags(ActivityFlags.NewTask | ActivityFlags.MultipleTask).PutExtra(launchIdExtra, launchId));
		try
		{
			var hostActivity = (TActivity)await resumedSource.Task.WaitAsync(TimeSpan.FromMilliseconds(timeout));
			hostActivity.runnerActivity = runnerActivity;
			return hostActivity;
		}
		finally
		{
			launches.Remove(launchId);
		}
	}

	/// <summary>Finishes the activity, brings the runner's activity back to the front, waits until this one is destroyed, and makes the runner's activity the current one again.</summary>
	public async Task FinishAndWaitAsync(int timeout)
	{
		if (!IsFinishing)
		{
			Finish();
		}

		// The runner comes back before the wait for OnDestroy: API 31 never pauses an activity whose picture-in-picture it starts on its own, and may
		// destroy it only 10 seconds after another activity resumed. Fixed in API 32:
		// https://github.com/aosp-mirror/platform_frameworks_base/commit/e84bd0d141b31d9504edf2d73591b2b8266f02e3

		// After a test pressed Home, the launcher is in front, not the runner's task. Android 10 and 11 ignore the request to change that,
		// without an error, for 5 seconds after Home, so it's repeated. Fails here, not in every later test, when the runner's activity
		// isn't shown any more.
		await AssertHelpers.AssertEventually(
			() =>
			{
				var runner = GetRunnerActivity();
				var isRunnerInFront = runner.Lifecycle.CurrentState.IsAtLeast(Lifecycle.State.Resumed ?? throw new InvalidOperationException("Lifecycle.State.Resumed cannot be null"));
				if (!isRunnerInFront)
				{
					GetTask(runner).MoveToFront();
				}

				return isRunnerInFront;
			},
			timeout,
			interval: 500,
			message: "The runner's activity never came back to the front.");

		try
		{
			await AssertHelpers.AssertEventually(() => DestroyedTask.IsCompleted, timeout, message: "Android never destroyed the picture-in-picture activity.");
			await WaitUntilAndroidRemovedTheSmallWindowAsync(timeout);
		}
		finally
		{
			// Essentials also makes an activity current when it pauses, which this one can do after the runner resumed, and nothing resumes the runner
			// again. Restored even after a failed wait, because the library code of later tests uses Platform.CurrentActivity.
			CurrentActivityScope.Set(GetRunnerActivity());
		}
	}

	// The small window of a finished activity fades out after OnDestroy. A start before it's gone makes Android 9 and 10 throw, and breaks their window
	// manager until the device restarts: https://android.googlesource.com/platform/frameworks/base/+/refs/tags/android-10.0.0_r47/services/core/java/com/android/server/wm/RootActivityContainer.java#996
	static Task WaitUntilAndroidRemovedTheSmallWindowAsync(int timeout)
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(28) || OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			return Task.CompletedTask;
		}

		// The visual runner has no shell that could tell when the window is gone
		return MauiTestInstrumentation.Current is null
			? Task.Delay(1000)
			: Task.Run(() => AssertHelpers.AssertEventually(
				() => !AndroidRuntimePermissions.RunShellCommand("dumpsys window displays").Contains("pinnedStack=", StringComparison.Ordinal),
				timeout,
				message: "Android never removed the small window."));
	}

	public override void SetPictureInPictureParams(PictureInPictureParams @params)
	{
		base.SetPictureInPictureParams(@params);
		AppliedPictureInPictureParams.Add(@params);
	}

	public override bool EnterPictureInPictureMode(PictureInPictureParams @params)
	{
		PictureInPictureRequestCount++;
		AppliedPictureInPictureParams.Add(@params);
		if (PictureInPictureRequestException is Java.Lang.RuntimeException requestException)
		{
			throw requestException;
		}

		return ShouldOnlyAcceptPictureInPicture || base.EnterPictureInPictureMode(@params);
	}

	public override void OnPictureInPictureModeChanged(bool isInPictureInPictureMode, Configuration? newConfig)
	{
		isPictureInPictureStartReported |= isInPictureInPictureMode;

		// Before the base class, which tells the listeners of the library
		HandlePictureInPictureModeChange?.Invoke(isInPictureInPictureMode);
		base.OnPictureInPictureModeChanged(isInPictureInPictureMode, newConfig);
	}

	protected override void OnCreate(Bundle? savedInstanceState)
	{
		var contextBeforeCreate = MauiProgramDefaults.DefaultContext;
		base.OnCreate(savedInstanceState);

		// Before Android 15, a window without system bars is laid out below the display cutout, so full screen would change the window's height. The
		// tests expect the full-screen video in the middle of the window that the page had.
		if (OperatingSystem.IsAndroidVersionAtLeast(30) && Window?.Attributes is WindowManagerLayoutParams windowAttributes)
		{
			windowAttributes.LayoutInDisplayCutoutMode = LayoutInDisplayCutoutMode.Always;
			Window.Attributes = windowAttributes;
		}

		// As in MediaElementHostActivity: the test app's OnCreate lifecycle event made this activity the context that every later test builds its
		// views with, and it must stay the runner's activity, which outlives this one. Restored here, so that an activity created after its start
		// timed out restores it too.
		AndroidHostContext.Restore(contextBeforeCreate);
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

	protected override void OnPause()
	{
		base.OnPause();
		HandlePause?.Invoke();
	}

	protected override void OnDestroy()
	{
		HandleDestroy?.Invoke();
		base.OnDestroy();
		destroyedSource.TrySetResult();
	}

	// Not always the activity that started this one: when Android's System UI crashes, its restart recreates the runner's activity (seen on
	// API 33), and the old one, destroyed for good, never comes back to the front
	AppCompatActivity GetRunnerActivity() =>
		MauiTestInstrumentation.Current is MauiTestInstrumentation instrumentation && instrumentation.CurrentExecutionContext is AppCompatActivity currentRunnerActivity
			? currentRunnerActivity
			: runnerActivity ?? throw new InvalidOperationException("The runner has no activity.");

	static ActivityManager.AppTask GetTask(Activity activity)
	{
		var activityManager = activity.GetSystemService(ActivityService) as ActivityManager ?? throw new InvalidOperationException("ActivityManager cannot be null");
		return activityManager.AppTasks?.FirstOrDefault(task => GetTaskId(task) == activity.TaskId) ?? throw new InvalidOperationException("The task of the activity is gone.");
	}

	static int? GetTaskId(ActivityManager.AppTask task) =>
		OperatingSystem.IsAndroidVersionAtLeast(29) ? task.TaskInfo?.TaskId : task.TaskInfo?.Id;
}