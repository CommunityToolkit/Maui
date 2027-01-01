using Android.App;
using CommunityToolkit.Maui.Core.Platform;
using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using Application = Microsoft.Maui.Controls.Application;
using AView = Android.Views.View;
using SoftInput = Android.Views.SoftInput;
using Window = Microsoft.Maui.Controls.Window;

namespace CommunityToolkit.Maui.DeviceTests;

// https://github.com/CommunityToolkit/Maui/issues/3239
[Category(TestCategory.Popup)]
[Collection(TestCollections.DisableParallelization)]
public class PopupKeyboardTests : CommunityToolkitHandlerTestBase
{
	const int timeout = 10000;
	static readonly TimeSpan activityTimeout = TimeSpan.FromSeconds(10);

	[Fact]
	public async Task PopupWithScrollableEntriesFitsAboveTheKeyboardAndGoesBackWhenTheKeyboardCloses()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var popup = CreatePopupWithScrollableEntries(out var entries, out var button);

		await RunInMauiActivityAsync(async (page, _) =>
		{
			await ShowPopupAsync(page, popup);
			var buttonBottomWithoutKeyboard = GetBottomOnScreen(button);

			// Act
			var keyboardTop = await ShowKeyboardAsync(entries[0]);

			// Assert
			Assert.True(buttonBottomWithoutKeyboard > keyboardTop, $"The keyboard at {keyboardTop} does not reach the popup's button, which ends at {buttonBottomWithoutKeyboard}, so the test cannot fail.");
			await AssertEventually(() => GetBottomOnScreen(button) <= keyboardTop, timeout, message: $"The button below the entries of the popup stayed behind the keyboard at {keyboardTop}.");
			Assert.True(GetBottomOnScreen(entries[0]) <= keyboardTop, "The focused entry is behind the keyboard.");

			// Act
			await entries[0].HideKeyboardAsync();

			// Assert
			await AssertEventually(() => GetBottomOnScreen(button) == buttonBottomWithoutKeyboard, timeout, message: $"The popup did not go back to its place, where its button ends at {buttonBottomWithoutKeyboard}.");
		});
	}

	// Only a pan of the window shows this entry: the popup cannot get small enough, and has nothing to scroll. A popup that also resizes cuts the entry off
	[Fact]
	public async Task FocusedEntryOfATallPopupThatCannotScrollStaysAboveTheKeyboard()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var layout = new VerticalStackLayout();
		var entry = new Entry { Text = "Low" };
		var popup = new Popup { Content = layout };

		await RunInMauiActivityAsync(async (page, _) =>
		{
			layout.Add(new BoxView { HeightRequest = page.Height * 0.7, WidthRequest = 200 });
			layout.Add(entry);
			await ShowPopupAsync(page, popup);
			var popupHeightWithoutKeyboard = GetPlatformView(popup).Height;

			// Act
			var keyboardTop = await ShowKeyboardAsync(entry);

			// Assert
			await AssertEventually(() => GetBottomOnScreen(entry) <= keyboardTop, timeout, message: $"The focused entry stayed behind the keyboard at {keyboardTop}.");
			Assert.Equal(popupHeightWithoutKeyboard, GetPlatformView(popup).Height);
			Assert.True(GetEditText(entry).Height > 0 && GetEditText(entry).GetGlobalVisibleRect(new Android.Graphics.Rect()), "The popup cut the focused entry off.");
		});
	}

	[Fact]
	public async Task PopupShownAfterOneThatClosedWithTheKeyboardOpenIsInItsPlace()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var firstPopup = CreatePopupWithScrollableEntries(out var entries, out var firstButton);
		var secondPopup = CreatePopupWithScrollableEntries(out _, out var secondButton);

		await RunInMauiActivityAsync(async (page, activity) =>
		{
			var softInputModeOfThePage = GetSoftInputMode(activity);
			await ShowPopupAsync(page, firstPopup);
			var buttonBottomWithoutKeyboard = GetBottomOnScreen(firstButton);
			await ShowKeyboardAsync(entries[0]);

			// Act
			await firstPopup.CloseAsync();

			// Assert
			Assert.Equal(softInputModeOfThePage, GetSoftInputMode(activity));

			// Act
			await ShowPopupAsync(page, secondPopup);

			// Assert
			await AssertEventually(() => GetBottomOnScreen(secondButton) == buttonBottomWithoutKeyboard, timeout, message: $"The second popup is not in its place, where its button ends at {buttonBottomWithoutKeyboard}.");
		});
	}

	static Popup CreatePopupWithScrollableEntries(out Entry[] entries, out Button button)
	{
		entries = [.. Enumerable.Range(1, 12).Select(static number => new Entry { Text = $"Entry {number}" })];
		button = new Button { Text = "Button below the entries" };
		var layout = new VerticalStackLayout { WidthRequest = 200 };
		foreach (var entry in entries)
		{
			layout.Add(entry);
		}

		var grid = new Grid { RowDefinitions = [new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto)] };
		grid.Add(new ScrollView { Content = layout });
		grid.Add(button, 0, 1);

		return new Popup { Content = grid };
	}

	static async Task ShowPopupAsync(Page page, Popup popup)
	{
		var openedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		popup.Opened += (_, _) => openedSource.TrySetResult();
		page.ShowPopup(popup);
		await openedSource.Task.WaitAsync(activityTimeout);
		await SoftKeyboardHelpers.EnsureWindowHasFocusAsync(GetPlatformView(popup));
		await WaitUntilSteadyAsync(popup);
	}

	// Returns where the keyboard starts on the screen
	static async Task<int> ShowKeyboardAsync(Entry entry)
	{
		SoftKeyboardHelpers.KeepFocusFromShowingTheKeyboard(entry);
		entry.Focus();
		Assert.True(await SoftKeyboardHelpers.TryShowAsync(entry), "The keyboard could not be asked for.");

		var view = GetPlatformView(entry);
		var previousBottom = 0;
		await AssertEventually(() =>
		{
			var bottom = GetVisibleBottom(view);
			var isSteady = bottom == previousBottom;
			previousBottom = bottom;
			return isSteady && SoftKeyboardHelpers.InsetsShowKeyboard(view);
		}, timeout, interval: 300, message: "The keyboard did not open.");

		return previousBottom;
	}

	static async Task WaitUntilSteadyAsync(Popup popup)
	{
		var previousBottom = -1;
		await AssertEventually(() =>
		{
			var bottom = GetBottomOnScreen(popup);
			var isSteady = GetPlatformView(popup).Height > 0 && bottom == previousBottom;
			previousBottom = bottom;
			return isSteady;
		}, timeout, interval: 300, message: "The popup was never laid out.");
	}

	static AView GetPlatformView(VisualElement view) => view.Handler?.PlatformView as AView ?? throw new InvalidOperationException("The view has no platform view.");

	static AView GetEditText(Entry entry) => EditTextHelpers.GetEditText(entry);

	static SoftInput GetSoftInputMode(Activity activity) => activity.Window?.Attributes?.SoftInputMode ?? throw new InvalidOperationException("The activity has no window.");

	static int GetVisibleBottom(AView view)
	{
		using var frame = new Android.Graphics.Rect();
		view.GetWindowVisibleDisplayFrame(frame);
		return frame.Bottom;
	}

	static int GetBottomOnScreen(VisualElement view)
	{
		var platformView = GetPlatformView(view);
		var location = new int[2];
		platformView.GetLocationOnScreen(location);
		return location[1] + platformView.Height;
	}

	async Task RunInMauiActivityAsync(Func<ContentPage, Activity, Task> runTest)
	{
		await InvokeOnMainThreadAsync(async () =>
		{
			var previousApplication = Application.Current;
			var activity = await PopupHostActivity.StartAsync(SoftKeyboardHelpers.RunnerActivity, activityTimeout);
			var page = new ContentPage { Content = new Label { Text = nameof(PopupKeyboardTests) } };
			IWindow? window = null;
			try
			{
				var application = new SinglePageApplication(page);
				application.Handler = new StubApplicationHandler(MauiContext);
				window = ((IApplication)application).CreateWindow(null);
				var handler = new WindowHandler();
				handler.SetMauiContext(new ActivityMauiContext(MauiContext, activity));
				window.Handler = handler;
				handler.SetVirtualView(window);
				window.Created();
				window.Activated();
				await page.OnLoadedAsync(activityTimeout);

				await runTest(page, activity);
			}
			finally
			{
				window?.Deactivated();
				window?.Destroying();
				activity.Finish();
				await activity.DestroyedTask.WaitAsync(activityTimeout);
				Application.Current = previousApplication;
			}
		});

		await SoftKeyboardHelpers.EnsureHiddenAsync();
	}

	sealed class SinglePageApplication(Page page) : Application
	{
		protected override Window CreateWindow(IActivationState? activationState) => new(page);
	}

	// What .NET MAUI adds to the services of an app for each of its activities
	sealed class ActivityMauiContext : IMauiContext, IServiceProvider
	{
		readonly IMauiContext context;
		readonly Activity activity;
		readonly NavigationRootManager navigationRootManager;

		public ActivityMauiContext(IMauiContext context, Activity activity)
		{
			this.context = context;
			this.activity = activity;
			navigationRootManager = new NavigationRootManager(this);
		}

		public IServiceProvider Services => this;

		public IMauiHandlersFactory Handlers => context.Handlers;

		public Android.Content.Context Context => activity;

		public object? GetService(Type serviceType)
		{
			if (serviceType == typeof(Activity) || serviceType == typeof(Android.Content.Context))
			{
				return activity;
			}

			return serviceType == typeof(NavigationRootManager) ? navigationRootManager : context.Services.GetService(serviceType);
		}
	}
}
