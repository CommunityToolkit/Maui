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
// decides which media element they serve: the one whose button was pressed, or the one that is full screen, which enters picture-in-picture
// when the user leaves the app while it plays.
sealed class PictureInPictureCoordinator : Java.Lang.Object, AndroidX.Core.Util.IConsumer, Java.Lang.IRunnable, IDefaultLifecycleObserver
{
	// Android refuses aspect ratios outside 1:2.39 to 2.39:1 (config_pictureInPictureMinAspectRatio and MaxAspectRatio). The lower limit is
	// rounded up: Rational(418, 1000) is just below 1 / 2.39 and would throw.
	const int aspectRatioDenominator = 1000;
	const int minimumAspectRatioNumerator = 419;
	const int maximumAspectRatioNumerator = 2390;

	// Android restarts an activity that doesn't handle these itself when picture-in-picture starts or ends: the video would be gone
	// https://developer.android.com/develop/ui/views/picture-in-picture#declaring
	const ConfigChanges pictureInPictureConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.Orientation;

	static readonly ConditionalWeakTable<Activity, PictureInPictureCoordinator> coordinators = [];

	readonly Activity activity;
	readonly ILogger logger;

	bool? isPictureInPictureAvailable;
	bool isAutoEnterApplied;
	Rational? appliedAspectRatio;

	// None once other params were set: from Android 14, every set moves the hint that Android holds by the window's position
	Rect? appliedSourceRectHint;

	PictureInPictureCoordinator(Activity activity, ILogger logger)
	{
		this.activity = activity;
		this.logger = logger;

		((IOnPictureInPictureModeChangedProvider)activity).AddOnPictureInPictureModeChangedListener(this);
		((IOnUserLeaveHintProvider)activity).AddOnUserLeaveHintListener(this);
		((ILifecycleOwner)activity).Lifecycle.AddObserver(this);
	}

	public Activity Activity => activity;

	// The element that is in picture-in-picture, or whose start the coordinator has asked for
	MauiMediaElement? PictureInPictureElement { get; set; }

	// The element whose picture-in-picture ended while the activity still ran: expanded, unless the activity stops before the user has it back
	MauiMediaElement? PresumablyExpandedElement { get; set; }

	// The element whose video covers the window: the one that shows when Android starts picture-in-picture on its own
	MauiMediaElement? FullScreenElement { get; set; }

	bool IsAutoEnterWanted { get; set; }

	bool IsActivityStarted => ((ILifecycleOwner)activity).Lifecycle.CurrentState.IsAtLeast(Lifecycle.State.Started ?? throw new InvalidOperationException("Lifecycle.State.Started cannot be null"));

	public static bool TryGetOrCreate(Context? context, ILogger logger, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out PictureInPictureCoordinator? coordinator)
	{
		// MAUI's MauiAppCompatActivity is an AndroidX ComponentActivity, which has both listeners and a lifecycle; an activity that isn't has no
		// picture-in-picture
		if (GetActivity(context) is not Activity activity
			|| activity is not (IOnPictureInPictureModeChangedProvider and IOnUserLeaveHintProvider and ILifecycleOwner))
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

		if (isPictureInPictureAvailable is true && !HandlesPictureInPictureConfigurationChanges())
		{
			logger.LogWarning("{LogMessage}", $"MediaElement shows no picture-in-picture button: Android would restart the activity when picture-in-picture starts. Add {pictureInPictureConfigurationChanges} to ConfigurationChanges in the [Activity] attribute of MainActivity");
			isPictureInPictureAvailable = false;
		}

		return isPictureInPictureAvailable.Value;
	}

	bool HandlesPictureInPictureConfigurationChanges() =>
		activity.ComponentName is ComponentName componentName
		&& activity.PackageManager?.GetActivityInfo(componentName, 0)?.ConfigChanges is ConfigChanges handledChanges
		&& (handledChanges & pictureInPictureConfigurationChanges) is pictureInPictureConfigurationChanges;

	public bool TryEnterPictureInPicture(MauiMediaElement element, int mediaWidth, int mediaHeight, Rect? sourceRectHint)
	{
		PictureInPictureElement = element;

		try
		{
			var pictureInPictureParams = CreateParams(mediaWidth, mediaHeight, sourceRectHint);
			if (activity.EnterPictureInPictureMode(pictureInPictureParams))
			{
				appliedAspectRatio = CreateAspectRatio(mediaWidth, mediaHeight) ?? appliedAspectRatio;
				return true;
			}

			logger.LogWarning("{LogMessage}", "Android refused to enter picture-in-picture");
		}
		catch (Exception exception) when (exception is Java.Lang.IllegalStateException or Java.Lang.IllegalArgumentException)
		{
			// IllegalStateException: the activity isn't resumed, or doesn't support picture-in-picture. IllegalArgumentException: Android 9 and 10
			// throw it while the small window of an activity that finished, also another app's, still fades out.
			logger.LogWarning(exception, "{LogMessage}", "Android refused to enter picture-in-picture");
		}

		PictureInPictureElement = null;
		return false;
	}

	// Android 12 and later start picture-in-picture on their own when auto-enter is on, so it's on only while an element can use it.
	public void UpdateAutoEnter(MauiMediaElement element, bool canStartFromFullScreen, bool isPlaying, int mediaWidth, int mediaHeight, Rect? sourceRectHint)
	{
		if (canStartFromFullScreen)
		{
			FullScreenElement = element;
		}
		else if (FullScreenElement == element)
		{
			FullScreenElement = null;
		}
		else
		{
			return;
		}

		IsAutoEnterWanted = canStartFromFullScreen && isPlaying;

		if (!OperatingSystem.IsAndroidVersionAtLeast(31))
		{
			return;
		}

		var aspectRatio = IsAutoEnterWanted ? CreateAspectRatio(mediaWidth, mediaHeight) : appliedAspectRatio;

		// Android limits how often the aspect ratio may change, so the params are set only when they change. No hint means that the video waits for
		// its layout, which brings one.
		if (IsAutoEnterWanted == isAutoEnterApplied
			&& IsSameAspectRatio(aspectRatio, appliedAspectRatio)
			&& (sourceRectHint is null || sourceRectHint.Equals(appliedSourceRectHint)))
		{
			return;
		}

		try
		{
			var builder = new PictureInPictureParams.Builder();
			builder.SetAutoEnterEnabled(IsAutoEnterWanted);
			if (aspectRatio is not null)
			{
				builder.SetAspectRatio(aspectRatio);
			}

			if (sourceRectHint is not null)
			{
				builder.SetSourceRectHint(sourceRectHint);
			}

			activity.SetPictureInPictureParams(builder.Build() ?? throw new InvalidOperationException("PictureInPictureParams cannot be null"));
			isAutoEnterApplied = IsAutoEnterWanted;
			appliedAspectRatio = aspectRatio;
			appliedSourceRectHint = sourceRectHint;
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
			|| IsSameAspectRatio(aspectRatio, appliedAspectRatio))
		{
			return;
		}

		try
		{
			// Android keeps the settings that these params don't set, such as auto-enter. The hint that it keeps doesn't stay right (see
			// appliedSourceRectHint), so full screen sends a new one after picture-in-picture.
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

		if (PresumablyExpandedElement == element)
		{
			PresumablyExpandedElement = null;
		}

		if (FullScreenElement == element)
		{
			UpdateAutoEnter(element, canStartFromFullScreen: false, isPlaying: false, 0, 0, sourceRectHint: null);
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
			PresumablyExpandedElement = null;

			// The automatic start tells the app nothing before it happens (before Android 15), so the element learns about it only here.
			// The video can pause or buffer between the start and this call, so what counts is that it covers the window, not that it plays.
			// Picture-in-picture that the app started with its own code while no video covers the window belongs to no element.
			PictureInPictureElement ??= FullScreenElement;
			PictureInPictureElement?.OnPictureInPictureStarted();
			return;
		}

		if (PictureInPictureElement is not MauiMediaElement element)
		{
			return;
		}

		// A closed window's activity normally stops before this call. Up to Android 13 it can stop seconds later, while the Home screen
		// isn't drawn yet: OnStop finds that out.
		var wasClosed = !IsActivityStarted;
		PictureInPictureElement = null;

		// Set before the call: an app that disposes the element in its event handler removes it here again
		PresumablyExpandedElement = wasClosed ? null : element;
		element.OnPictureInPictureEnded(wasClosed);
	}

	// IRunnable: the user leaves the app (the Home button or the recent apps). Android 12 and later enter picture-in-picture on their own
	// with auto-enter; before, the app has to enter it now.
	public void Run()
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(31) && IsAutoEnterWanted && FullScreenElement is MauiMediaElement element)
		{
			element.EnterPictureInPictureAutomatically();
		}
	}

	// IDefaultLifecycleObserver: Android 12.1 and later pause the activity as their automatic start begins. Before Android 15 they tell the app nothing
	// else until the small window has settled. Android 12.0 doesn't pause it: the controls then stay until OnPictureInPictureStarted.
	public void OnPause(ILifecycleOwner owner)
	{
		if (OperatingSystem.IsAndroidVersionAtLeast(31) && IsAutoEnterWanted)
		{
			FullScreenElement?.HideControlsImmediately();
		}
	}

	// Only an expand resumes the activity, never a close
	public void OnResume(ILifecycleOwner owner) => PresumablyExpandedElement = null;

	// The activity stops before the user had it back: the window was closed. During picture-in-picture a stop is only a locked screen, and no
	// element is presumed expanded then.
	public void OnStop(ILifecycleOwner owner)
	{
		var element = PresumablyExpandedElement;
		PresumablyExpandedElement = null;
		element?.PauseAndLeaveFullScreen();
	}

	// A picture-in-picture window never has the focus, so the user has the app back. Android 12.0 doesn't resume the activity after its automatic
	// start, and Android 11 can report nothing when the user comes back before the start animation has ended.
	public void ConfirmExpansion()
	{
		PresumablyExpandedElement = null;

		if (PictureInPictureElement is MauiMediaElement element)
		{
			PictureInPictureElement = null;
			element.OnPictureInPictureEnded(wasClosed: false);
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

	// Equals(object, object) compares Java references, and CreateAspectRatio returns a new Rational every time
	static bool IsSameAspectRatio(Rational? first, Rational? second) => first is null ? second is null : first.Equals(second);

	// Android keeps the settings that params leave out, so the activity's automatic start stays as it is
	static PictureInPictureParams CreateParams(int mediaWidth, int mediaHeight, Rect? sourceRectHint)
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