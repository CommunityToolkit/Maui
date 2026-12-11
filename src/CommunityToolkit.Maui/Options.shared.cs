using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.Converters;
using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Maui.Views;
#if WINDOWS
using Microsoft.Maui.LifecycleEvents;
#endif

namespace CommunityToolkit.Maui;

/// <summary>
/// .NET MAUI Community Toolkit Options.
/// </summary>
public class Options : Core.Options
{
	const string windowsAppRuntimeInsightsResourceDll = "Microsoft.WindowsAppRuntime.Insights.Resource.dll";
	const int moduleNotFoundHResult = unchecked((int)0x8007007E);
#if WINDOWS
	static bool isSnackbarNotificationManagerRegistered;
#endif
	readonly MauiAppBuilder? builder;

	internal Options(in MauiAppBuilder builder) : this()
	{
		this.builder = builder;
	}

	internal Options()
	{

	}

	internal static bool ShouldSuppressExceptionsInAnimations { get; private set; }
	internal static bool ShouldSuppressExceptionsInConverters { get; private set; }
	internal static bool ShouldSuppressExceptionsInBehaviors { get; private set; }
	internal static bool ShouldEnableSnackbarOnWindows { get; private set; }
	internal static DefaultPopupSettings DefaultPopupSettings { get; private set; } = new();
	internal static DefaultPopupOptionsSettings DefaultPopupOptionsSettings { get; private set; } = new();

	/// <summary>
	/// Catches exceptions thrown when using <see cref="BaseConverter{TFrom,TTo}"/>, reports them to <see cref="System.Diagnostics.Trace"/>, and returns <see cref="ICommunityToolkitValueConverter.DefaultConvertReturnValue"/> (<see cref="ICommunityToolkitValueConverter.DefaultConvertBackReturnValue"/> for ConvertBack) instead of throwing.
	/// </summary>
	/// <remarks>
	/// Default value is false.
	/// </remarks>
	public void SetShouldSuppressExceptionsInConverters(bool value) => ShouldSuppressExceptionsInConverters = value;

	/// <summary>
	/// Catches exceptions thrown when using <see cref="AnimationBehavior"/> and reports it to <see cref="System.Diagnostics.Trace"/>.
	/// </summary>
	/// <remarks>
	/// Default value is false.
	/// Covers the exceptions that the animation's <see cref="Task"/> reports, such as one that a PropertyChanged handler or the animation's Easing throws during the animation.
	/// Cancelling the token passed to <see cref="AnimationBehavior.AnimateCommand"/> never throws, with or without this option.
	/// </remarks>
	public void SetShouldSuppressExceptionsInAnimations(bool value) => ShouldSuppressExceptionsInAnimations = value;

	/// <summary>
	/// Catches exceptions thrown by the toolkit's behaviors, such as the validation behaviors, and reports them to <see cref="System.Diagnostics.Trace"/> instead of throwing.
	/// </summary>
	/// <remarks>
	/// Default value is false.
	/// Covers the exceptions that a behavior throws while it handles a property change of its view, or while it validates a value (the value is then not valid).
	/// When <see cref="ValidationBehavior.ValuePropertyName"/> names no <see cref="BindableProperty"/> on the view, the behavior writes a trace message instead of throwing an <see cref="ArgumentException"/>, and leaves <see cref="ValidationBehavior.Value"/> unbound.
	/// Exceptions of <see cref="AnimationBehavior"/> animations are covered by <see cref="SetShouldSuppressExceptionsInAnimations"/>.
	/// </remarks>
	public void SetShouldSuppressExceptionsInBehaviors(bool value) => ShouldSuppressExceptionsInBehaviors = value;

	/// <summary>
	/// Enables <see cref="Alerts.Snackbar"/> and <see cref="Alerts.Toast"/> for Windows
	/// </summary>
	/// <remarks>
	/// This option registers the Windows notification manager used by both alerts.
	/// Packaged Windows apps require additional setup in Package.appxmanifest. See the
	/// <a href="https://learn.microsoft.com/dotnet/communitytoolkit/maui/alerts/toast">Toast Platform Specific Initialization Documentation</a>
	/// and <a href="https://learn.microsoft.com/dotnet/communitytoolkit/maui/alerts/snackbar">Snackbar Platform Specific Initialization Documentation</a>
	/// for more information. Default value is false.
	/// </remarks>
	public void SetShouldEnableSnackbarOnWindows(bool value)
	{
#if WINDOWS
		if (value is true && builder is null)
		{
			throw new InvalidOperationException($"{nameof(SetShouldEnableSnackbarOnWindows)} must be called using the {nameof(AppBuilderExtensions.UseMauiCommunityToolkit)} extension method. See the Platform Specific Initialization section of the {nameof(Alerts.Snackbar)} documentaion for more inforamtion: https://learn.microsoft.com/dotnet/communitytoolkit/maui/alerts/snackbar)")
			{
				HelpLink = "https://learn.microsoft.com/dotnet/communitytoolkit/maui/alerts/snackbar"
			};
		}
		else if (value is true && builder is not null)
		{
			builder.ConfigureLifecycleEvents(events =>
			{
				events.AddWindows(windows => windows
					.OnLaunched((_, _) =>
					{
						if (Application.Current is null)
						{
							throw new InvalidOperationException($"{nameof(Application)}.{nameof(Application.Current)} cannot be null when Windows are launched");
						}

						else if (Application.Current.Windows.Count is 1)
						{
							var notificationManager = Microsoft.Windows.AppNotifications.AppNotificationManager.Default;
							var registrationSucceeded = false;

							try
							{
								// Windows App SDK requires event handlers to be subscribed before Register is called.
								notificationManager.NotificationInvoked += OnSnackbarNotificationInvoked;
								notificationManager.Register();
								registrationSucceeded = true;
								isSnackbarNotificationManagerRegistered = true;
							}
							// Windows App SDK can omit the Insights resource DLL from self-contained unpackaged apps.
							// Registration then fails, but notifications can still be shown without action callbacks. See https://github.com/microsoft/WindowsAppSDK/issues/6071.
							catch (System.Runtime.InteropServices.COMException exception) when (IsWindowsAppRuntimeModuleUnavailable(exception))
							{
								System.Diagnostics.Trace.WriteLine(
									$"{nameof(Alerts.Snackbar)} action callbacks could not be registered because a Windows App Runtime module is unavailable. Snackbar notifications remain enabled. {exception}");
							}
							finally
							{
								if (registrationSucceeded is false)
								{
									notificationManager.NotificationInvoked -= OnSnackbarNotificationInvoked;
								}
							}
						}
					})
					.OnClosed((_, _) =>
					{
						if (Application.Current is null)
						{
							throw new InvalidOperationException($"{nameof(Application)}.{nameof(Application.Current)} cannot be null when Windows are closed");
						}
						else if (Application.Current.Windows.Count is 0 && isSnackbarNotificationManagerRegistered)
						{
							Microsoft.Windows.AppNotifications.AppNotificationManager.Default.NotificationInvoked -= OnSnackbarNotificationInvoked;
							Microsoft.Windows.AppNotifications.AppNotificationManager.Default.Unregister();
							isSnackbarNotificationManagerRegistered = false;
						}
					}));
			});

			static void OnSnackbarNotificationInvoked(Microsoft.Windows.AppNotifications.AppNotificationManager sender,
														Microsoft.Windows.AppNotifications.AppNotificationActivatedEventArgs args)
			{
				Alerts.Snackbar.HandleSnackbarAction(args);
			}
		}
#endif

		ShouldEnableSnackbarOnWindows = value;
	}

	/// <summary>
	/// Sets the default settings for <see cref="Popup"/>
	/// </summary>
	/// <param name="globalPopupSettings"></param>
	/// <remarks>The settings passed in here apply to every <see cref="Popup"/>. <see cref="CommunityToolkit.Maui.DefaultPopupSettings"/> describes the values that take precedence over them.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="globalPopupSettings"/> is <see langword="null"/>.</exception>
	public void SetPopupDefaults(DefaultPopupSettings globalPopupSettings)
	{
		ArgumentNullException.ThrowIfNull(globalPopupSettings);

		DefaultPopupSettings = globalPopupSettings;
	}

	/// <summary>
	/// Sets the default settings for <see cref="PopupOptions"/>
	/// </summary>
	/// <param name="globalPopupOptionsSettings"></param>
	/// <remarks>The settings passed in here are the <see cref="IPopupOptions"/> of a <see cref="Popup"/> displayed with <see langword="null"/> options, for example by <see cref="PopupExtensions.ShowPopup(Microsoft.Maui.Controls.Page,Microsoft.Maui.Controls.View,CommunityToolkit.Maui.IPopupOptions?)"/>, and the initial values of every <see cref="PopupOptions"/> created afterwards.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="globalPopupOptionsSettings"/> is <see langword="null"/>.</exception>
	public void SetPopupOptionsDefaults(DefaultPopupOptionsSettings globalPopupOptionsSettings)
	{
		ArgumentNullException.ThrowIfNull(globalPopupOptionsSettings);

		DefaultPopupOptionsSettings = globalPopupOptionsSettings;
	}

	internal static bool IsWindowsAppRuntimeModuleUnavailable(System.Runtime.InteropServices.COMException exception)
		=> exception.HResult is moduleNotFoundHResult
			&& exception.Message.Contains(windowsAppRuntimeInsightsResourceDll, StringComparison.OrdinalIgnoreCase);
}