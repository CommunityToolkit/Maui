using Android.App;
using CommunityToolkit.Maui.Core.Platform;
using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Platform;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using Application = Microsoft.Maui.Controls.Application;
using AView = Android.Views.View;
using Button = Microsoft.Maui.Controls.Button;
using SoftInput = Android.Views.SoftInput;
using Window = Microsoft.Maui.Controls.Window;

namespace CommunityToolkit.Maui.DeviceTests;

// https://github.com/CommunityToolkit/Maui/issues/3239
[Category(TestCategory.Popup)]
[Collection(TestCollections.DisableParallelization)]
public partial class PopupKeyboardTests : PopupWindowHostTestBase
{
	const int timeout = 10000;
	const int pollInterval = 50;
	const int pollsBeforeAStateCounts = 10;
	static readonly TimeSpan activityTimeout = TimeSpan.FromSeconds(10);

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task PopupWithScrollableEntriesFitsAboveTheKeyboardAndGoesBackWhenTheKeyboardCloses(bool isShellRoot)
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var popup = CreatePopupWithScrollableEntries(out var entries, out var button);
		var page = CreatePage();
		Page root = page;
		if (isShellRoot)
		{
			root = PopupDismissedByNavigationScenarios.CreateShell(out page);
		}

		await RunInMauiWindowAsync(root, page, async _ =>
		{
			await ShowPopupAsync(page, popup);
			var buttonBottomWithoutKeyboard = GetBottomOnScreen(button);

			// Act
			var keyboardTop = await ShowKeyboardAndGetTopOnScreenAsync(entries[0]);

			// Assert
			Assert.True(buttonBottomWithoutKeyboard > keyboardTop, $"The keyboard at {keyboardTop} does not reach the popup's button, which ends at {buttonBottomWithoutKeyboard}, so the test cannot fail.");
			await AssertShowsWhollyAboveTheKeyboardAsync(button, keyboardTop);
			await AssertShowsWhollyAboveTheKeyboardAsync(entries[0], keyboardTop);

			// Act
			await entries[0].HideKeyboardAsync();

			// Assert
			await AssertEventually(() => GetBottomOnScreen(button) == buttonBottomWithoutKeyboard, timeout, message: $"The popup did not go back to its place, where its button ends at {buttonBottomWithoutKeyboard}.");
		});
	}

	[Fact]
	public async Task FocusedLastEntryOfAScrollablePopupIsScrolledAboveTheKeyboard()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var popup = CreatePopupWithScrollableEntries(out var entries, out _);
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async _ =>
		{
			await ShowPopupAsync(page, popup);
			var entryBottomWithoutKeyboard = GetBottomOnScreen(entries[^1]);

			// Act
			var keyboardTop = await ShowKeyboardAndGetTopOnScreenAsync(entries[^1]);

			// Assert
			Assert.True(entryBottomWithoutKeyboard > keyboardTop, $"The keyboard at {keyboardTop} does not reach the last entry, which ends at {entryBottomWithoutKeyboard}, so the test cannot fail.");
			await AssertShowsWhollyAboveTheKeyboardAsync(entries[^1], keyboardTop);
		});
	}

	// The popup cannot get small enough and has nothing to scroll, so only moving it up shows this entry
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
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async activity =>
		{
			layout.Add(new BoxView { HeightRequest = page.Height * 0.7, WidthRequest = 200 });
			layout.Add(entry);
			await ShowPopupAsync(page, popup);
			var entryBottomWithoutKeyboard = GetBottomOnScreen(entry);

			// Act
			var keyboardTop = await ShowKeyboardAndGetTopOnScreenAsync(entry);

			// Assert
			Assert.True(entryBottomWithoutKeyboard > keyboardTop, $"The keyboard at {keyboardTop} does not reach the entry, which ends at {entryBottomWithoutKeyboard}, so the test cannot fail.");
			await AssertShowsWhollyAboveTheKeyboardAsync(entry, keyboardTop);
			// A window that pans moves the dimmed page with the popup, and not in step with the keyboard
			AotSafeAssert.Equal(SoftInput.AdjustResize, GetAdjustMode(GetDialogWindow(activity, GetPlatformView(popup))));

			// Act
			await entry.HideKeyboardAsync();

			// Assert
			var isEntryBackInItsPlace = await Wait(() => GetBottomOnScreen(entry) == entryBottomWithoutKeyboard, timeout);
			Assert.True(isEntryBackInItsPlace, $"The popup did not go back to its place, where its entry ends at {entryBottomWithoutKeyboard}: the bounds of the entry on the screen are {DescribeBoundsOnScreen(GetPlatformView(entry))}.");

			// Act
			// The popup keeps sliding until it closes, so the keyboard that opens again must show the entry too
			var reopenedKeyboardTop = await ShowKeyboardAndGetTopOnScreenAsync(entry);

			// Assert
			await AssertShowsWhollyAboveTheKeyboardAsync(entry, reopenedKeyboardTop);
		});
	}

	// The keyboard is already open when the low entry gets the focus, so its animation cannot decide the result
	[Fact]
	public async Task LowEntryOfATallPopupThatCannotScrollSlidesAboveTheKeyboardWhenTheFocusMovesToIt()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var layout = new VerticalStackLayout();
		var topEntry = new Entry { Text = "Top" };
		var lowEntry = new Entry { Text = "Low" };
		var popup = new Popup { Content = layout };
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async _ =>
		{
			layout.Add(topEntry);
			layout.Add(new BoxView { HeightRequest = page.Height * 0.6, WidthRequest = 200 });
			layout.Add(lowEntry);
			await ShowPopupAsync(page, popup);
			var lowEntryBottomWithoutKeyboard = GetBottomOnScreen(lowEntry);

			// Act
			var keyboardTop = await ShowKeyboardAndGetTopOnScreenAsync(topEntry);

			// Assert
			Assert.True(lowEntryBottomWithoutKeyboard > keyboardTop, $"The keyboard at {keyboardTop} does not reach the low entry, which ends at {lowEntryBottomWithoutKeyboard}, so the test cannot fail.");
			await AssertShowsWhollyAboveTheKeyboardAsync(topEntry, keyboardTop);

			// Arrange
			var lowEditText = EditTextHelpers.GetEditText(lowEntry);
			var lowEntryBottomBeforeTheFocusMoved = GetBottomOnScreen(lowEditText);
			// The popup's own animation, which CI's emulators have off
			using var slowedAnimations = new SlowedAnimations(10);
			using var recorder = new DrawnFrameRecorder(lowEditText, () => GetBottomOnScreen(lowEditText));
			recorder.StartRecording();

			try
			{
				// Act
				SoftKeyboardHelpers.KeepFocusFromShowingTheKeyboard(lowEntry);
				lowEntry.Focus();

				// Assert
				await AssertShowsWhollyAboveTheKeyboardAsync(lowEntry, keyboardTop);
			}
			finally
			{
				recorder.StopRecording();
			}

			var lowEntryBottom = GetBottomOnScreen(lowEditText);
			Assert.True(
				recorder.Frames.Any(frame => frame.Position > lowEntryBottom + positionTolerance && frame.Position < lowEntryBottomBeforeTheFocusMoved - positionTolerance),
				$"The entry jumped from {lowEntryBottomBeforeTheFocusMoved} px to {lowEntryBottom} px, the drawn positions were {Describe(recorder.Frames)}.");
		});
	}

	[Fact]
	public async Task PopupWithAListShrinksToShowItsEntryAndButtonAboveTheKeyboard()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var entry = new Entry { Text = "Entry below the list" };
		var button = new Button { Text = "Button below the entry" };
		var grid = new Grid
		{
			WidthRequest = 200,
			RowDefinitions = [new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto)]
		};
		grid.Add(new CollectionView { ItemsSource = Enumerable.Range(1, 50).Select(static number => $"Item {number}").ToArray() });
		grid.Add(entry, 0, 1);
		grid.Add(button, 0, 2);
		var popup = new Popup { Content = grid };
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async _ =>
		{
			await ShowPopupAsync(page, popup);
			var buttonBottomWithoutKeyboard = GetBottomOnScreen(button);

			// Act
			var keyboardTop = await ShowKeyboardAndGetTopOnScreenAsync(entry);

			// Assert
			Assert.True(buttonBottomWithoutKeyboard > keyboardTop, $"The keyboard at {keyboardTop} does not reach the popup's button, which ends at {buttonBottomWithoutKeyboard}, so the test cannot fail.");
			await AssertShowsWhollyAboveTheKeyboardAsync(entry, keyboardTop);
			await AssertShowsWhollyAboveTheKeyboardAsync(button, keyboardTop);
		});
	}

	// The first page of an app appears before its Window has a handler, so the popup has no platform view yet when it is told that it opened
	[Fact]
	public async Task PopupShownFromOnAppearingOfTheFirstPageMakesRoomForTheKeyboard()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var popup = CreatePopupWithScrollableEntries(out var entries, out var button);
		var openedTask = GetOpenedTask(popup);
		var page = CreatePage();
		page.Appearing += OnPageAppearing;

		await RunInMauiWindowAsync(page, page, async _ =>
		{
			await WaitUntilShownAsync(popup, openedTask);
			var buttonBottomWithoutKeyboard = GetBottomOnScreen(button);

			// Act
			var keyboardTop = await ShowKeyboardAndGetTopOnScreenAsync(entries[0]);

			// Assert
			Assert.True(buttonBottomWithoutKeyboard > keyboardTop, $"The keyboard at {keyboardTop} does not reach the popup's button, which ends at {buttonBottomWithoutKeyboard}, so the test cannot fail.");
			await AssertShowsWhollyAboveTheKeyboardAsync(button, keyboardTop);
			await AssertShowsWhollyAboveTheKeyboardAsync(entries[0], keyboardTop);
		});

		void OnPageAppearing(object? sender, EventArgs e)
		{
			page.Appearing -= OnPageAppearing;
			page.ShowPopup(popup);
		}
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
		var page = CreatePage();

		await RunInMauiWindowAsync(page, page, async activity =>
		{
			var softInputModeOfThePage = GetSoftInputMode(activity);
			await ShowPopupAsync(page, firstPopup);
			var buttonBottomWithoutKeyboard = GetBottomOnScreen(firstButton);

			// Act
			await ShowKeyboardAndGetTopOnScreenAsync(entries[0]);

			// Assert
			AotSafeAssert.Equal(softInputModeOfThePage, GetSoftInputMode(activity));

			// Act
			await firstPopup.CloseAsync().WaitAsync(activityTimeout);

			// Assert
			AotSafeAssert.Equal(softInputModeOfThePage, GetSoftInputMode(activity));

			// Act
			await ShowPopupAsync(page, secondPopup);

			// Assert
			await AssertEventually(() => GetBottomOnScreen(secondButton) == buttonBottomWithoutKeyboard, timeout, message: $"The second popup is not in its place, where its button ends at {buttonBottomWithoutKeyboard}.");
		});
	}

	static ContentPage CreatePage() => new() { Content = new Label { Text = nameof(PopupKeyboardTests) } };

	static Popup CreatePopupWithScrollableEntries(out Entry[] entries, out Button button)
	{
		// More than a screen can show, so that the last entry and the button are behind where the keyboard opens on every emulator
		entries = [.. Enumerable.Range(1, 30).Select(static number => new Entry { Text = $"Entry {number}" })];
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

	static Task GetOpenedTask(Popup popup)
	{
		var openedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		popup.Opened += (_, _) => openedSource.TrySetResult();

		return openedSource.Task;
	}

	static async Task ShowPopupAsync(Page page, Popup popup, PopupOptions? options = null)
	{
		var openedTask = GetOpenedTask(popup);
		page.ShowPopup(popup, options);
		await WaitUntilShownAsync(popup, openedTask);
	}

	static async Task WaitUntilShownAsync(Popup popup, Task openedTask)
	{
		await openedTask.WaitAsync(activityTimeout);
		await AssertEventually(() => popup.Handler?.PlatformView is AView { IsAttachedToWindow: true }, timeout, message: "The popup never got a platform view in a window.");
		await SoftKeyboardHelpers.EnsureWindowHasFocusAsync(GetPlatformView(popup));
		await WaitUntilSteadyAsync(popup);
	}

	static async Task<int> ShowKeyboardAndGetTopOnScreenAsync(InputView input)
	{
		var view = GetPlatformView(input);
		SoftKeyboardHelpers.KeepFocusFromShowingTheKeyboard(input);
		var frame = await VisibleFrame.RecordWithoutKeyboardAsync(view);
		SoftKeyboardHelpers.EnsureFocused(input);
		Assert.True(await SoftKeyboardHelpers.TryShowAsync(input), "The keyboard could not be asked for.");
		Assert.True(await frame.WaitUntilTheKeyboardShowsSteadilyAsync(timeout), $"The keyboard did not open: {frame}.");

		return GetVisibleBottom(view);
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

	// Not the EditText: with Material 3 its GetGlobalVisibleRect answers for the taller TextInputLayout around it
	static Task AssertShowsWhollyAboveTheKeyboardAsync(Entry entry, int keyboardTop) =>
		AssertShowsWhollyAboveTheKeyboardAsync(GetPlatformView(entry), $"entry \"{entry.Text}\"", keyboardTop);

	static Task AssertShowsWhollyAboveTheKeyboardAsync(Button button, int keyboardTop) =>
		AssertShowsWhollyAboveTheKeyboardAsync(GetPlatformView(button), $"button \"{button.Text}\"", keyboardTop);

	// Both at once: a popup can keep a view above the keyboard and still cut it off
	static async Task AssertShowsWhollyAboveTheKeyboardAsync(AView view, string description, int keyboardTop)
	{
		var isWhollyShown = await WaitUntilItStaysTrueAsync(() => view.Height > 0 && GetVisibleHeight(view) == view.Height && GetBottomOnScreen(view) <= keyboardTop);

		Assert.True(isWhollyShown, $"The {description} does not show wholly above the keyboard, which starts at {keyboardTop}: {GetVisibleHeight(view)} of its {view.Height} px are visible, and its bounds on the screen are {DescribeBoundsOnScreen(view)}.");
	}

	// The room for the keyboard and a move of the popup can arrive in different frames, so a state only counts once it has lasted
	static Task<bool> WaitUntilItStaysTrueAsync(Func<bool> isStateReached)
	{
		var pollsInTheState = 0;

		return Wait(() =>
		{
			pollsInTheState = isStateReached() ? pollsInTheState + 1 : 0;
			return pollsInTheState >= pollsBeforeAStateCounts;
		}, timeout, pollInterval);
	}

	static AView GetPlatformView(VisualElement view) => view.Handler?.PlatformView as AView ?? throw new InvalidOperationException("The view has no platform view.");

	static SoftInput GetSoftInputMode(Activity activity) => activity.Window?.Attributes?.SoftInputMode ?? throw new InvalidOperationException("The activity has no window.");

	static int GetVisibleBottom(AView view)
	{
		using var frame = new Android.Graphics.Rect();
		view.GetWindowVisibleDisplayFrame(frame);
		return frame.Bottom;
	}

	static int GetVisibleHeight(AView view)
	{
		using var visibleBounds = new Android.Graphics.Rect();
		return view.GetGlobalVisibleRect(visibleBounds) ? visibleBounds.Height() : 0;
	}

	static int GetBottomOnScreen(VisualElement view) => GetBottomOnScreen(GetPlatformView(view));

	static int GetBottomOnScreen(AView view) => GetLocationOnScreen(view)[1] + view.Height;

	static int[] GetLocationOnScreen(AView view)
	{
		var location = new int[2];
		view.GetLocationOnScreen(location);
		return location;
	}

	static string DescribeBoundsOnScreen(AView view)
	{
		var location = GetLocationOnScreen(view);
		return $"left {location[0]}, top {location[1]}, right {location[0] + view.Width}, bottom {location[1] + view.Height}";
	}

	static async Task CloseModalPagesAsync(Window window)
	{
		while (window.Navigation.ModalStack.Count > 0)
		{
			await window.Navigation.PopModalAsync(false).WaitAsync(activityTimeout);
		}
	}

	// page is root or, with a Shell as root, the page that it shows first
	async Task RunInMauiWindowAsync(Page root, ContentPage page, Func<Activity, Task> runTest)
	{
		try
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var previousApplication = Application.Current;
				PopupHostActivity? activity = null;
				Window? window = null;
				var isActivated = false;
				try
				{
					activity = await PopupHostActivity.StartAsync(SoftKeyboardHelpers.RunnerActivity, activityTimeout);
					var application = new SinglePageApplication(root);
					application.Handler = new StubApplicationHandler(MauiContext);
					activity.CreatePlatformWindow(application);
					window = application.Windows[0];
					((IWindow)window).Created();
					((IWindow)window).Activated();
					isActivated = true;
					await page.OnLoadedAsync(activityTimeout);

					await runTest(activity);
				}
				catch (Exception testException)
				{
					try
					{
						await CleanUpAsync();
					}
					catch (Exception cleanupException)
					{
						// On its own, the failure of the cleanup would replace the failure of the test
						throw new AggregateException(testException, cleanupException);
					}

					throw;
				}

				await CleanUpAsync();

				async Task CleanUpAsync()
				{
					try
					{
						// Most tests end with their popup open
						if (window is not null)
						{
							await CloseModalPagesAsync(window);
						}
					}
					finally
					{
						try
						{
							if (window is not null && isActivated)
							{
								((IWindow)window).Deactivated();
								((IWindow)window).Destroying();
							}

							if (activity is not null)
							{
								activity.Finish();
								await activity.DestroyedTask.WaitAsync(activityTimeout);
							}
						}
						finally
						{
							Application.Current = previousApplication;
						}
					}
				}
			});
		}
		finally
		{
			// Not asserted: a failure here would replace the failure of the test, and the next keyboard test asserts it before it starts
			await SoftKeyboardHelpers.HideAsync();
		}
	}

	sealed class SinglePageApplication(Page page) : Application
	{
		protected override Window CreateWindow(IActivationState? activationState) => new(page);
	}
}