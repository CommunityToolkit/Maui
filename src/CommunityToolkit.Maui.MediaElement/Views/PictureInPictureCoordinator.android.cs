using System.Runtime.CompilerServices;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Util;
using AndroidX.Core.App;
using AndroidX.Lifecycle;
using Microsoft.Extensions.Logging;
using Rect = Android.Graphics.Rect;

namespace CommunityToolkit.Maui.Core.Views;

// Picture-in-picture belongs to the activity: its listeners, its settings (PictureInPictureParams) and its window. One coordinator per activity
// decides which media element they serve: the one whose button was pressed, or the one that is shown full screen and playing, which enters
// picture-in-picture when the user leaves the app.
sealed class PictureInPictureCoordinator : Java.Lang.Object, AndroidX.Core.Util.IConsumer, Java.Lang.IRunnable
{
	// Android refuses aspect ratios outside 1:2.39 to 2.39:1 (config_pictureInPictureMinAspectRatio and MaxAspectRatio). The lower limit is
	// rounded up: Rational(418, 1000) is just below 1 / 2.39 and would throw.
	const int aspectRatioDenominator = 1000;
	const int minimumAspectRatioNumerator = 419;
	const int maximumAspectRatioNumerator = 2390;

	static readonly ConditionalWeakTable<Activity, PictureInPictureCoordinator> coordinators = [];

	readonly Activity activity;
	readonly ILogger logger;

	bool? isPictureInPictureAvailable;
	bool isAutoEnterApplied;
	Rational? appliedAspectRatio;

	PictureInPictureCoordinator(Activity activity, ILogger logger)
	{
		this.activity = activity;
		this.logger = logger;

		((IOnPictureInPictureModeChangedProvider)activity).AddOnPictureInPictureModeChangedListener(this);
		((IOnUserLeaveHintProvider)activity).AddOnUserLeaveHintListener(this);
	}

	public Activity Activity => activity;

	// The element that is in picture-in-picture, or whose start the coordinator has asked for
	MauiMediaElement? PictureInPictureElement { get; set; }

	// The element that enters picture-in-picture when the user leaves the app
	MauiMediaElement? AutoEnterElement { get; set; }

	bool IsActivityStarted => activity is ILifecycleOwner lifecycleOwner
		&& lifecycleOwner.Lifecycle.CurrentState.IsAtLeast(Lifecycle.State.Started ?? throw new InvalidOperationException("Lifecycle.State.Started cannot be null"));

	public static bool TryGetOrCreate(Context? context, ILogger logger, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out PictureInPictureCoordinator? coordinator)
	{
		// MAUI's MauiAppCompatActivity is an AndroidX ComponentActivity, which has both listeners; an activity that isn't has no picture-in-picture
		if (GetActivity(context) is not Activity activity
			|| activity is not (IOnPictureInPictureModeChangedProvider and IOnUserLeaveHintProvider))
		{
			coordinator = null;
			return false;
		}

		coordinator = coordinators.GetValue(activity, key => new PictureInPictureCoordinator(key, logger));
		return true;
	}

	// The device must have the feature, and the app must have declared SupportsPictureInPicture on the activity. That flag isn't public API, so
	// the coordinator asks Android once: SetPictureInPictureParams throws IllegalStateException for an activity that didn't declare it. Params
	// without an aspect ratio can't fail any other check.
	public bool IsPictureInPictureAvailable()
	{
		if (isPictureInPictureAvailable is bool isAvailable)
		{
			return isAvailable;
		}

		if (activity.PackageManager?.HasSystemFeature(PackageManager.FeaturePictureInPicture) is not true)
		{
			isPictureInPictureAvailable = false;
			return false;
		}

		try
		{
			activity.SetPictureInPictureParams(new PictureInPictureParams.Builder().Build() ?? throw new InvalidOperationException("PictureInPictureParams cannot be null"));
			isPictureInPictureAvailable = true;
		}
		catch (Java.Lang.IllegalStateException)
		{
			logger.LogInformation("{LogMessage}", "The activity doesn't declare SupportsPictureInPicture, so MediaElement shows no picture-in-picture button");
			isPictureInPictureAvailable = false;
		}

		return isPictureInPictureAvailable.Value;
	}

	public bool TryEnterPictureInPicture(MauiMediaElement element, int mediaWidth, int mediaHeight, Rect? sourceRectHint)
	{
		PictureInPictureElement = element;

		try
		{
			var pictureInPictureParams = CreateParams(mediaWidth, mediaHeight, sourceRectHint, isAutoEnterEnabled: isAutoEnterApplied);
			if (activity.EnterPictureInPictureMode(pictureInPictureParams))
			{
				appliedAspectRatio = CreateAspectRatio(mediaWidth, mediaHeight) ?? appliedAspectRatio;
				return true;
			}

			logger.LogWarning("{LogMessage}", "Android refused to enter picture-in-picture");
		}
		catch (Java.Lang.IllegalStateException exception)
		{
			// Thrown when the activity isn't resumed, or doesn't support picture-in-picture
			logger.LogWarning(exception, "{LogMessage}", "Android refused to enter picture-in-picture");
		}

		PictureInPictureElement = null;
		return false;
	}

	// Called whenever what decides the automatic start changes: the element's full screen, its playback, the setting or the size of its video.
	// Android 12 and later start picture-in-picture on their own when auto-enter is on, so it's on only while an element can use it.
	public void UpdateAutoEnter(MauiMediaElement element, bool canAutoEnter, int mediaWidth, int mediaHeight, Rect? sourceRectHint)
	{
		if (canAutoEnter)
		{
			AutoEnterElement = element;
		}
		else if (AutoEnterElement == element)
		{
			AutoEnterElement = null;
		}
		else
		{
			return;
		}

		if (!OperatingSystem.IsAndroidVersionAtLeast(31))
		{
			return;
		}

		var isAutoEnterEnabled = AutoEnterElement is not null;
		var aspectRatio = isAutoEnterEnabled ? CreateAspectRatio(mediaWidth, mediaHeight) : appliedAspectRatio;

		// Android limits how often the aspect ratio may change, so the params are set only when they change
		if (isAutoEnterEnabled == isAutoEnterApplied && Equals(aspectRatio, appliedAspectRatio))
		{
			return;
		}

		try
		{
			var builder = new PictureInPictureParams.Builder();
			builder.SetAutoEnterEnabled(isAutoEnterEnabled);
			if (aspectRatio is not null)
			{
				builder.SetAspectRatio(aspectRatio);
			}

			if (sourceRectHint is not null)
			{
				builder.SetSourceRectHint(sourceRectHint);
			}

			activity.SetPictureInPictureParams(builder.Build() ?? throw new InvalidOperationException("PictureInPictureParams cannot be null"));
			isAutoEnterApplied = isAutoEnterEnabled;
			appliedAspectRatio = aspectRatio;
		}
		catch (Java.Lang.IllegalStateException exception)
		{
			logger.LogWarning(exception, "{LogMessage}", "Android refused the picture-in-picture settings");
		}
	}

	// Android sizes the picture-in-picture window from the params' aspect ratio, not from the video: a next video of another shape needs new params
	public void UpdatePictureInPictureAspectRatio(MauiMediaElement element, int mediaWidth, int mediaHeight)
	{
		if (PictureInPictureElement != element
			|| CreateAspectRatio(mediaWidth, mediaHeight) is not Rational aspectRatio
			|| Equals(aspectRatio, appliedAspectRatio))
		{
			return;
		}

		try
		{
			// Android keeps the settings that these params don't set, such as auto-enter and the source rect hint
			activity.SetPictureInPictureParams(new PictureInPictureParams.Builder().SetAspectRatio(aspectRatio)?.Build() ?? throw new InvalidOperationException("PictureInPictureParams cannot be null"));
			appliedAspectRatio = aspectRatio;
		}
		catch (Java.Lang.IllegalStateException exception)
		{
			logger.LogWarning(exception, "{LogMessage}", "Android refused the picture-in-picture aspect ratio");
		}
	}

	// The user can turn picture-in-picture off for the app (Settings > Apps > Special app access). Android then refuses EnterPictureInPictureMode
	// but still accepts SetPictureInPictureParams, so the cached probe can't see it; it's read every time, because the user can change it while
	// the app runs.
	public bool IsAllowedByUser() =>
		activity.GetSystemService(Context.AppOpsService) is not AppOpsManager appOpsManager
		|| activity.ApplicationInfo is not ApplicationInfo applicationInfo
		|| activity.PackageName is not string packageName
		|| appOpsManager.CheckOpNoThrow(AppOpsManager.OpstrPictureInPicture, applicationInfo.Uid, packageName) is AppOpsManagerMode.Allowed;

	public void Remove(MauiMediaElement element)
	{
		if (PictureInPictureElement == element)
		{
			PictureInPictureElement = null;
		}

		if (AutoEnterElement == element)
		{
			UpdateAutoEnter(element, canAutoEnter: false, 0, 0, null);
		}
	}

	// IConsumer: the picture-in-picture mode changed, once its animation has ended
	public void Accept(Java.Lang.Object? value)
	{
		if (value is not PictureInPictureModeChangedInfo info)
		{
			return;
		}

		if (info.IsInPictureInPictureMode)
		{
			// The automatic start tells the app nothing before it happens (before Android 15), so the element learns about it only here.
			// Picture-in-picture that the app started with its own code belongs to no element and changes nothing.
			PictureInPictureElement ??= AutoEnterElement;
			PictureInPictureElement?.OnPictureInPictureStarted();
			return;
		}

		// Closing the window stops the activity before this listener runs, and expanding it keeps the activity started: the lifecycle tells
		// them apart without a timer, on every API level from 26 to 36 (issue #3556)
		var element = PictureInPictureElement;
		PictureInPictureElement = null;
		element?.OnPictureInPictureEnded(wasClosed: !IsActivityStarted);
	}

	// IRunnable: the user leaves the app (the Home button or the recent apps). Android 12 and later enter picture-in-picture on their own
	// with auto-enter; before, the app has to enter it now.
	public void Run()
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(31) && AutoEnterElement is MauiMediaElement element)
		{
			element.EnterPictureInPictureAutomatically();
		}
	}

	internal static Rational? CreateAspectRatio(int mediaWidth, int mediaHeight)
	{
		if (mediaWidth <= 0 || mediaHeight <= 0)
		{
			return null;
		}

		var numerator = (long)Math.Round((double)mediaWidth / mediaHeight * aspectRatioDenominator, MidpointRounding.AwayFromZero);
		return new Rational((int)Math.Clamp(numerator, minimumAspectRatioNumerator, maximumAspectRatioNumerator), aspectRatioDenominator);
	}

	static PictureInPictureParams CreateParams(int mediaWidth, int mediaHeight, Rect? sourceRectHint, bool isAutoEnterEnabled)
	{
		var builder = new PictureInPictureParams.Builder();
		if (CreateAspectRatio(mediaWidth, mediaHeight) is Rational aspectRatio)
		{
			builder.SetAspectRatio(aspectRatio);
		}

		if (sourceRectHint is not null)
		{
			builder.SetSourceRectHint(sourceRectHint);
		}

		// The params of EnterPictureInPictureMode replace the activity's, so the automatic start stays as it was
		if (OperatingSystem.IsAndroidVersionAtLeast(31))
		{
			builder.SetAutoEnterEnabled(isAutoEnterEnabled);
		}

		return builder.Build() ?? throw new InvalidOperationException("PictureInPictureParams cannot be null");
	}

	static Activity? GetActivity(Context? context)
	{
		while (context is not null)
		{
			if (context is Activity activity)
			{
				return activity;
			}

			context = context is ContextWrapper contextWrapper ? contextWrapper.BaseContext : null;
		}

		return null;
	}
}
