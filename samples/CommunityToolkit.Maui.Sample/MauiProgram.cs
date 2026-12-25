using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Maui.ApplicationModel;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Markup;
using CommunityToolkit.Maui.Media;
using CommunityToolkit.Maui.Sample.Pages;
using CommunityToolkit.Maui.Sample.Pages.Alerts;
using CommunityToolkit.Maui.Sample.Pages.Behaviors;
using CommunityToolkit.Maui.Sample.Pages.Converters;
using CommunityToolkit.Maui.Sample.Pages.Essentials;
using CommunityToolkit.Maui.Sample.Pages.Extensions;
using CommunityToolkit.Maui.Sample.Pages.ImageSources;
using CommunityToolkit.Maui.Sample.Pages.Layouts;
using CommunityToolkit.Maui.Sample.Pages.PlatformSpecific;
using CommunityToolkit.Maui.Sample.Pages.Views;
using CommunityToolkit.Maui.Sample.Resources.Fonts;
using CommunityToolkit.Maui.Sample.ViewModels;
using CommunityToolkit.Maui.Sample.ViewModels.Alerts;
using CommunityToolkit.Maui.Sample.ViewModels.Behaviors;
using CommunityToolkit.Maui.Sample.ViewModels.Converters;
using CommunityToolkit.Maui.Sample.ViewModels.Essentials;
using CommunityToolkit.Maui.Sample.ViewModels.Extensions;
using CommunityToolkit.Maui.Sample.ViewModels.ImageSources;
using CommunityToolkit.Maui.Sample.ViewModels.Layouts;
using CommunityToolkit.Maui.Sample.ViewModels.PlatformSpecific;
using CommunityToolkit.Maui.Sample.ViewModels.Views;
using CommunityToolkit.Maui.Sample.Views.Popups;
using CommunityToolkit.Maui.Storage;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.LifecycleEvents;
using Polly;

#if WINDOWS10_0_17763_0_OR_GREATER
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Media;
using Microsoft.Maui.Platform;
#endif

namespace CommunityToolkit.Maui.Sample;

public static class MauiProgram
{
	// Full trim removes the template properties that WinUI binds by reflection in CarouselView and the legacy CollectionView handler: dotnet/maui#31227
#if WINDOWS
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(Microsoft.Maui.Controls.Platform.ItemTemplateContext))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, "Microsoft.Maui.Controls.Platform.GroupTemplateContext", "Microsoft.Maui.Controls")]
#endif
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder()
#if DEBUG
								.UseMauiCommunityToolkit(static options =>
								{
									options.SetShouldEnableSnackbarOnWindows(true);
									options.SetPopupDefaults(new DefaultPopupSettings());
									options.SetPopupOptionsDefaults(new DefaultPopupOptionsSettings());
									options.SetShouldUseStatusBarBehaviorOnAndroidModalPage(true);
								})
#else
								.UseMauiCommunityToolkit(static options =>
								{
									options.SetShouldEnableSnackbarOnWindows(true);
									options.SetShouldSuppressExceptionsInConverters(true);
									options.SetShouldSuppressExceptionsInBehaviors(true);
									options.SetShouldSuppressExceptionsInAnimations(true);
									options.SetShouldUseStatusBarBehaviorOnAndroidModalPage(true);
								})
#endif
								.UseMauiCommunityToolkitMarkup()
								.UseMauiCommunityToolkitCamera()
								.UseMauiCommunityToolkitMediaElement(isAndroidForegroundServiceEnabled: true, static options =>
								{
									options.SetDefaultAndroidViewType(AndroidViewType.TextureView);
								})
								.ConfigureMauiHandlers(static handlers =>
								{
#if IOS || MACCATALYST
									handlers.AddHandler<CollectionView, Microsoft.Maui.Controls.Handlers.Items2.CollectionViewHandler2>();
									handlers.AddHandler<CarouselView, Microsoft.Maui.Controls.Handlers.Items2.CarouselViewHandler2>();
#elif ANDROID
									// Material Components limit a button to 320dp (mtrl_btn_max_width). MAUI measures a Button within that limit, so a long
									// caption wraps at 320dp even when the Button is laid out wider, and a full-width Button keeps the height of the wrapped caption
									Microsoft.Maui.Handlers.ButtonHandler.Mapper.AppendToMapping("RemoveMaterialMaximumWidth", static (handler, _) => handler.PlatformView.SetMaxWidth(int.MaxValue));
#endif
								})

								.UseMauiApp<App>()
								.ConfigureFonts(static fonts =>
								{
									fonts.AddFont("Font Awesome 6 Brands-Regular-400.otf", FontFamilies.FontAwesomeBrands);
								});

		builder.ConfigureLifecycleEvents(events =>
		{
#if WINDOWS10_0_17763_0_OR_GREATER
				events.AddWindows(static windowLifeCycleBuilder =>
				{
					windowLifeCycleBuilder.OnWindowCreated(window =>
					{
						window.SystemBackdrop = new MicaBackdrop { Kind = MicaKind.Base };

						var titleBar = window.GetAppWindow()?.TitleBar ?? throw new InvalidOperationException("App Window Cannot be Null");

						titleBar.PreferredHeightOption = TitleBarHeightOption.Tall;

						window.ExtendsContentIntoTitleBar = false;

						IntPtr nativeWindowHandle = WinRT.Interop.WindowNative.GetWindowHandle(window);
						WindowId win32WindowsId = Win32Interop.GetWindowIdFromWindow(nativeWindowHandle);
						AppWindow winuiAppWindow = AppWindow.GetFromWindowId(win32WindowsId);

						if (winuiAppWindow.Presenter is OverlappedPresenter p)
						{
							p.SetBorderAndTitleBar(true, true);
						}
					});
				});
#endif
		});

		// Typed-client registrations don't work here: AddTransientWithShellRoute later re-registers each page and view model, replacing the typed client, so they would get a plain HttpClient without this handler
		builder.Services.ConfigureHttpClientDefaults(static http => http.AddStandardResilienceHandler(static options => options.Retry = new MobileHttpRetryStrategyOptions()));

		RegisterViewsAndViewModels(builder.Services);
		RegisterEssentials(builder.Services);

#if DEBUG
		builder.Logging.AddDebug().SetMinimumLevel(LogLevel.Trace);
#endif

		return builder.Build();
	}

	static void RegisterViewsAndViewModels(in IServiceCollection services)
	{
		// Add Gallery Pages + ViewModels
		services.AddTransient<AlertsGalleryPage, AlertsGalleryViewModel>();
		services.AddTransient<BehaviorsGalleryPage, BehaviorsGalleryViewModel>();
		services.AddTransient<ConvertersGalleryPage, ConvertersGalleryViewModel>();
		services.AddTransient<EssentialsGalleryPage, EssentialsGalleryViewModel>();
		services.AddTransient<ExtensionsGalleryPage, ExtensionsGalleryViewModel>();
		services.AddTransient<ImageSourcesGalleryPage, ImageSourcesGalleryViewModel>();
		services.AddTransient<LayoutsGalleryPage, LayoutsGalleryViewModel>();
		services.AddTransient<ViewsGalleryPage, ViewsGalleryViewModel>();
		services.AddTransient<PlatformSpecificGalleryPage, PlatformSpecificGalleryViewModel>();

		// Add Alerts Pages + ViewModels
		services.AddTransientWithShellRoute<SnackbarPage, SnackbarViewModel>();
		services.AddTransientWithShellRoute<ToastPage, ToastViewModel>();

		// Add AvatarView pages + ViewModels
		services.AddTransientWithShellRoute<AvatarViewsPage, AvatarViewsViewModel>();
		services.AddTransientWithShellRoute<AvatarViewBindablePropertiesPage, AvatarViewBindablePropertiesViewModel>();
		services.AddTransientWithShellRoute<AvatarViewBordersPage, AvatarViewBordersViewModel>();
		services.AddTransientWithShellRoute<AvatarViewColorsPage, AvatarViewColorsViewModel>();
		services.AddTransientWithShellRoute<AvatarViewDayOfWeekPage, AvatarViewDayOfWeekViewModel>();
		services.AddTransientWithShellRoute<AvatarViewGesturesPage, AvatarViewGesturesViewModel>();
		services.AddTransientWithShellRoute<AvatarViewImagesPage, AvatarViewImagesViewModel>();
		services.AddTransientWithShellRoute<AvatarViewKeyboardPage, AvatarViewKeyboardViewModel>();
		services.AddTransientWithShellRoute<AvatarViewRatingPage, AvatarViewRatingViewModel>();
		services.AddTransientWithShellRoute<AvatarViewShadowsPage, AvatarViewShadowsViewModel>();
		services.AddTransientWithShellRoute<AvatarViewShapesPage, AvatarViewShapesViewModel>();
		services.AddTransientWithShellRoute<AvatarViewSizesPage, AvatarViewSizesViewModel>();

		// Add Behaviors Pages + ViewModels
		services.AddTransientWithShellRoute<AnimationBehaviorPage, AnimationBehaviorViewModel>();
		services.AddTransientWithShellRoute<CharactersValidationBehaviorPage, CharactersValidationBehaviorViewModel>();
		services.AddTransientWithShellRoute<EmailValidationBehaviorPage, EmailValidationBehaviorViewModel>();
		services.AddTransientWithShellRoute<EventToCommandBehaviorPage, EventToCommandBehaviorViewModel>();
		services.AddTransientWithShellRoute<IconTintColorBehaviorPage, IconTintColorBehaviorViewModel>();
		services.AddTransientWithShellRoute<MaskedBehaviorPage, MaskedBehaviorViewModel>();
		services.AddTransientWithShellRoute<MaxLengthReachedBehaviorPage, MaxLengthReachedBehaviorViewModel>();
		services.AddTransientWithShellRoute<MultiValidationBehaviorPage, MultiValidationBehaviorViewModel>();
		services.AddTransientWithShellRoute<NumericValidationBehaviorPage, NumericValidationBehaviorViewModel>();
		services.AddTransientWithShellRoute<ProgressBarAnimationBehaviorPage, ProgressBarAnimationBehaviorViewModel>();
		services.AddTransientWithShellRoute<RequiredStringValidationBehaviorPage, RequiredStringValidationBehaviorViewModel>();
		services.AddTransientWithShellRoute<SelectAllTextBehaviorPage, SelectAllTextBehaviorViewModel>();
		services.AddTransientWithShellRoute<SetFocusOnEntryCompletedBehaviorPage, SetFocusOnEntryCompletedBehaviorViewModel>();
		services.AddTransientWithShellRoute<StatusBarBehaviorPage, StatusBarBehaviorViewModel>();
		services.AddTransientWithShellRoute<TextValidationBehaviorPage, TextValidationBehaviorViewModel>();
		services.AddTransientWithShellRoute<TouchBehaviorPage, TouchBehaviorViewModel>();
		services.AddTransientWithShellRoute<TouchBehaviorCollectionViewMultipleSelectionPage, TouchBehaviorCollectionViewMultipleSelectionViewModel>();
		services.AddTransientWithShellRoute<UriValidationBehaviorPage, UriValidationBehaviorViewModel>();
		services.AddTransientWithShellRoute<UserStoppedTypingBehaviorPage, UserStoppedTypingBehaviorViewModel>();
		services.AddTransientWithShellRoute<ValuePropertyNameValidationBehaviorPage, ValuePropertyNameValidationBehaviorViewModel>();

		// Add Converters Pages + ViewModels
		services.AddTransientWithShellRoute<BoolToObjectConverterPage, BoolToObjectConverterViewModel>();
		services.AddTransientWithShellRoute<ByteArrayToImageSourceConverterPage, ByteArrayToImageSourceConverterViewModel>();
		services.AddTransientWithShellRoute<ColorsConverterPage, ColorsConverterViewModel>();
		services.AddTransientWithShellRoute<CompareConverterPage, CompareConverterViewModel>();
		services.AddTransientWithShellRoute<DateTimeOffsetConverterPage, DateTimeOffsetConverterViewModel>();
		services.AddTransientWithShellRoute<DoubleToIntConverterPage, DoubleToIntConverterViewModel>();
		services.AddTransientWithShellRoute<EnumToBoolConverterPage, EnumToBoolConverterViewModel>();
		services.AddTransientWithShellRoute<EnumToIntConverterPage, EnumToIntConverterViewModel>();
		services.AddTransientWithShellRoute<ImageResourceConverterPage, ImageResourceConverterViewModel>();
		services.AddTransientWithShellRoute<IndexToArrayItemConverterPage, IndexToArrayItemConverterViewModel>();
		services.AddTransientWithShellRoute<IntToBoolConverterPage, IntToBoolConverterViewModel>();
		services.AddTransientWithShellRoute<InvertedBoolConverterPage, InvertedBoolConverterViewModel>();
		services.AddTransientWithShellRoute<IsEqualConverterPage, IsEqualConverterViewModel>();
		services.AddTransientWithShellRoute<IsInRangeConverterPage, IsInRangeConverterViewModel>();
		services.AddTransientWithShellRoute<IsListNotNullOrEmptyConverterPage, IsListNotNullOrEmptyConverterViewModel>();
		services.AddTransientWithShellRoute<IsListNullOrEmptyConverterPage, IsListNullOrEmptyConverterViewModel>();
		services.AddTransientWithShellRoute<IsNotEqualConverterPage, IsNotEqualConverterViewModel>();
		services.AddTransientWithShellRoute<IsNotNullConverterPage, IsNotNullConverterViewModel>();
		services.AddTransientWithShellRoute<IsNullConverterPage, IsNullConverterViewModel>();
		services.AddTransientWithShellRoute<IsStringNotNullOrEmptyConverterPage, IsStringNotNullOrEmptyConverterViewModel>();
		services.AddTransientWithShellRoute<IsStringNotNullOrWhiteSpaceConverterPage, IsStringNotNullOrWhiteSpaceConverterViewModel>();
		services.AddTransientWithShellRoute<IsStringNullOrEmptyConverterPage, IsStringNullOrEmptyConverterViewModel>();
		services.AddTransientWithShellRoute<IsStringNullOrWhiteSpaceConverterPage, IsStringNullOrWhiteSpaceConverterViewModel>();
		services.AddTransientWithShellRoute<ItemTappedEventArgsConverterPage, ItemTappedEventArgsConverterViewModel>();
		services.AddTransientWithShellRoute<ListToStringConverterPage, ListToStringConverterViewModel>();
		services.AddTransientWithShellRoute<MathExpressionConverterPage, MathExpressionConverterViewModel>();
		services.AddTransientWithShellRoute<MultiConverterPage, MultiConverterViewModel>();
		services.AddTransientWithShellRoute<MultiMathExpressionConverterPage, MultiMathExpressionConverterViewModel>();
		services.AddTransientWithShellRoute<SelectedItemEventArgsConverterPage, SelectedItemEventArgsConverterViewModel>();
		services.AddTransientWithShellRoute<StateToBooleanConverterPage, StateToBooleanConverterViewModel>();
		services.AddTransientWithShellRoute<StringToListConverterPage, StringToListConverterViewModel>();
		services.AddTransientWithShellRoute<TextCaseConverterPage, TextCaseConverterViewModel>();
		services.AddTransientWithShellRoute<VariableMultiValueConverterPage, VariableMultiValueConverterViewModel>();

		// Add Essentials Pages + ViewModels
		services.AddTransientWithShellRoute<AppThemePage, AppThemeViewModel>();
		services.AddTransientWithShellRoute<BadgePage, BadgeViewModel>();
		services.AddTransientWithShellRoute<FileSaverPage, FileSaverViewModel>();
		services.AddTransientWithShellRoute<FolderPickerPage, FolderPickerViewModel>();
		services.AddTransientWithShellRoute<SpeechToTextPage, SpeechToTextViewModel>();
		services.AddTransientWithShellRoute<OfflineSpeechToTextPage, OfflineSpeechToTextViewModel>();

		// Add Extensions Pages + ViewModels
		services.AddTransientWithShellRoute<ColorAnimationExtensionsPage, ColorAnimationExtensionsViewModel>();
		services.AddTransientWithShellRoute<KeyboardExtensionsPage, KeyboardExtensionsViewModel>();
		services.AddTransientWithShellRoute<BindablePropertySourceGeneratorsPage, BindablePropertySourceGeneratorsViewModel>();

		// Add ImageSources Pages + ViewModels
		services.AddTransientWithShellRoute<GravatarImageSourcePage, GravatarImageSourceViewModel>();

		// Add Layouts Pages + ViewModels
		services.AddTransientWithShellRoute<DockLayoutPage, DockLayoutViewModel>();
		services.AddTransientWithShellRoute<StateContainerPage, StateContainerViewModel>();
		services.AddTransientWithShellRoute<UniformItemsLayoutPage, UniformItemsLayoutViewModel>();

		// Add PlatformSpecific Pages + ViewModels
		services.AddTransientWithShellRoute<NavigationBarPage, NavigationBarAndroidViewModel>();

		// Add Views Pages + ViewModels
		services.AddTransientWithShellRoute<PlatformSpecificBarcodeScanningPage, PlatformSpecificBarcodeScanningViewModel>();
		services.AddTransientWithShellRoute<SharedBarcodeScanningPage, SharedBarcodeScanningViewModel>();
		services.AddTransientWithShellRoute<LivePreviewEffectPage, LivePreviewEffectViewModel>();
		services.AddTransientWithShellRoute<CameraViewsPage, CameraViewsViewModel>();
		services.AddTransientWithShellRoute<CameraViewPage, CameraViewViewModel>();
		services.AddTransientWithShellRoute<DrawingViewPage, DrawingViewViewModel>();
		services.AddTransientWithShellRoute<ColorPickerPage, ColorPickerViewModel>();
		services.AddTransientWithShellRoute<ExpanderPage, ExpanderViewModel>();
		services.AddTransientWithShellRoute<LazyViewPage, LazyViewViewModel>();
		services.AddTransientWithShellRoute<MediaElementsPage, MediaElementsViewModel>();
		services.AddTransientWithShellRoute<MediaElementPage, MediaElementViewModel>();
		services.AddTransientWithShellRoute<MediaElementFromStreamPage, MediaElementFromStreamViewModel>();
		services.AddTransientWithShellRoute<MediaElementCarouselViewPage, MediaElementCarouselViewViewModel>();
		services.AddTransientWithShellRoute<MediaElementCollectionViewPage, MediaElementCollectionViewViewModel>();
		services.AddTransientWithShellRoute<MediaElementMultipleWindowsPage, MediaElementMultipleWindowsViewModel>();
		services.AddTransientWithShellRoute<PopoverPage, PopoverViewModel>();
		services.AddTransientWithShellRoute<PopupsPage, PopupsViewModel>();
		services.AddTransientWithShellRoute<PopupLayoutAlignmentPage, PopupLayoutAlignmentViewModel>();
		services.AddTransientWithShellRoute<PopupPositionPage, PopupPositionViewModel>();
		services.AddTransientWithShellRoute<RangeSliderPage, RangeSliderViewModel>();
		services.AddTransientWithShellRoute<RatingViewsPage, RatingViewsViewModel>();
		services.AddTransientWithShellRoute<RatingViewCsharpPage, RatingViewCsharpViewModel>();
		services.AddTransientWithShellRoute<RatingViewShowcasePage, RatingViewShowcaseViewModel>();
		services.AddTransientWithShellRoute<RatingViewXamlPage, RatingViewXamlViewModel>();
		services.AddTransientWithShellRoute<SegmentedControlPage, SegmentedControlPageViewModel>();
		services.AddTransientWithShellRoute<SemanticOrderViewPage, SemanticOrderViewPageViewModel>();
		services.AddTransientWithShellRoute<ShowPopupInOnAppearingPage, ShowPopupInOnAppearingPageViewModel>();
		services.AddTransientWithShellRoute<StylePopupPage, StylePopupViewModel>();
		services.AddTransientWithShellRoute<PopupSizingIssuesPage, PopupSizingIssuesViewModel>();

		// Add Popups
		services.AddTransientPopup<ApplyToDerivedTypesPopup>();
		services.AddTransientPopup<ButtonPopup>();
		services.AddTransientPopup<CollectionViewPopup, CollectionViewPopupViewModel>();
		services.AddTransientPopup<ComplexPopup, ComplexPopupViewModel>();
		services.AddTransientPopup<CsharpBindingPopup, CsharpBindingPopupViewModel>();
		services.AddTransientPopup<DynamicStyleInheritancePopup>();
		services.AddTransientPopup<DynamicStylePopup>();
		services.AddTransientPopup<ExplicitStylePopup>();
		services.AddTransientPopup<ImplicitStylePopup>();
		services.AddTransientPopup<MultipleButtonPopup>();
		services.AddTransientPopup<NoOutsideTapDismissPopup>();
		services.AddTransientPopup<OpenedEventSimplePopup>();
		services.AddTransientPopup<PopupContentView, PopupContentViewModel>();
		services.AddTransientPopup<RedBlueBoxPopup>();
		services.AddTransientPopup<ReturnResultPopup>();
		services.AddTransientPopup<SimplePopup>();
		services.AddTransientPopup<StyleClassPopup>();
		services.AddTransientPopup<StyleInheritancePopup>();
		services.AddTransientPopup<ToggleSizePopup>();
		services.AddTransientPopup<TransparentPopup>();
		services.AddTransientPopup<UpdatingPopup, UpdatingPopupViewModel>();
		services.AddTransientPopup<XamlBindingPopup, XamlBindingPopupViewModel>();
		services.AddTransientPopup<SoftInputKeyboardPopup>();
		services.AddTransientPopup<AppThemePopup>();
		services.AddTransientPopup<BarcodeResultPopup, BarcodeResultPopupViewModel>();

	}

	static void RegisterEssentials(in IServiceCollection services)
	{
		services.AddSingleton<IDeviceDisplay>(DeviceDisplay.Current);
		services.AddSingleton<IDeviceInfo>(DeviceInfo.Current);
		services.AddSingleton<IFileSaver>(FileSaver.Default);
		services.AddSingleton<IFileSystem>(FileSystem.Current);
		services.AddSingleton<IFolderPicker>(FolderPicker.Default);
		services.AddSingleton<IBadge>(Badge.Default);
		services.AddKeyedSingleton<ISpeechToText, SpeechToTextImplementation>("Online");
		services.AddKeyedSingleton<ISpeechToText, OfflineSpeechToTextImplementation>("Offline");
		services.AddSingleton<ITextToSpeech>(TextToSpeech.Default);
	}

	static IServiceCollection AddTransientWithShellRoute<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TPage, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TViewModel>(this IServiceCollection services) where TPage : BasePage<TViewModel>
																												where TViewModel : BaseViewModel
	{
		return services.AddTransientWithShellRoute<TPage, TViewModel>(AppShell.GetPageRoute<TViewModel>());
	}

	sealed class MobileHttpRetryStrategyOptions : HttpRetryStrategyOptions
	{
		public MobileHttpRetryStrategyOptions()
		{
			BackoffType = DelayBackoffType.Exponential;
			MaxRetryAttempts = 3;
			UseJitter = true;
			Delay = TimeSpan.FromSeconds(2);
		}
	}
}