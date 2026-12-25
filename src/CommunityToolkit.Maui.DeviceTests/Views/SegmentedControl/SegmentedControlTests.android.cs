using System.Collections.ObjectModel;
using Android.Content.Res;
using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Views;
using Google.Android.Material.Button;
using Microsoft.Maui.Platform;
using ABitmap = Android.Graphics.Bitmap;
using ACanvas = Android.Graphics.Canvas;
using AColor = Android.Graphics.Color;
using AView = Android.Views.View;
using ButtonAttribute = _Microsoft.Android.Resource.Designer.Resource.Attribute;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class SegmentedControlTests
{
	static readonly int[] checkedEnabledState = [Android.Resource.Attribute.StateChecked, Android.Resource.Attribute.StateEnabled, Android.Resource.Attribute.StateCheckable];
	static readonly int[] uncheckedEnabledState = [Android.Resource.Attribute.StateEnabled, Android.Resource.Attribute.StateCheckable];
	static readonly int[] checkedDisabledState = [Android.Resource.Attribute.StateChecked];
	static readonly int[] uncheckedDisabledState = [];

	[Fact]
	public async Task SegmentColorsFollowTheColorsAndRestoreTheDefaultColors()
	{
		SetupBuilder();
		var view = new SegmentedControl
		{
			Segments = ["Day", "Week"],
			SelectedIndex = 0,
		};
		var handler = await CreateHandlerAsync<SegmentedControlHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			var button = GetPlatformSegmentButtons(handler)[0];
			var defaultTextColors = Assert.IsType<ColorStateList>(button.TextColors);
			var defaultBackgroundTint = Assert.IsType<ColorStateList>(button.BackgroundTintList);

			view.TextColor = Colors.Blue;
			view.SelectedTextColor = Colors.White;
			view.SelectedSegmentColor = Colors.Red;

			button = GetPlatformSegmentButtons(handler)[0];
			var textColors = Assert.IsType<ColorStateList>(button.TextColors);
			var backgroundTint = Assert.IsType<ColorStateList>(button.BackgroundTintList);
			Assert.Equal(ToArgb(Colors.White), GetColor(textColors, checkedEnabledState));
			Assert.Equal(ToArgb(Colors.Blue), GetColor(textColors, uncheckedEnabledState));
			Assert.Equal(GetColor(defaultTextColors, uncheckedDisabledState), GetColor(textColors, uncheckedDisabledState));
			Assert.Equal(GetColor(defaultTextColors, checkedDisabledState), GetColor(textColors, checkedDisabledState));
			Assert.Equal(ToArgb(Colors.Red), GetColor(backgroundTint, checkedEnabledState));
			Assert.Equal(GetColor(defaultBackgroundTint, uncheckedEnabledState), GetColor(backgroundTint, uncheckedEnabledState));
			Assert.Equal(GetColor(defaultBackgroundTint, uncheckedDisabledState), GetColor(backgroundTint, uncheckedDisabledState));
			Assert.Equal(GetColor(defaultBackgroundTint, checkedDisabledState), GetColor(backgroundTint, checkedDisabledState));

			view.SelectedTextColor = null;
			Assert.Equal(ToArgb(Colors.Blue), GetColor(Assert.IsType<ColorStateList>(GetPlatformSegmentButtons(handler)[0].TextColors), checkedEnabledState));

			// Without TextColor, unselected segments keep the palette's enabled color, not its catch-all color
			view.TextColor = null;
			view.SelectedTextColor = Colors.White;
			textColors = Assert.IsType<ColorStateList>(GetPlatformSegmentButtons(handler)[0].TextColors);
			Assert.Equal(ToArgb(Colors.White), GetColor(textColors, checkedEnabledState));
			Assert.Equal(GetColor(defaultTextColors, uncheckedEnabledState), GetColor(textColors, uncheckedEnabledState));
			view.SelectedTextColor = null;

			view.TextColor = null;
			view.SelectedSegmentColor = null;
			button = GetPlatformSegmentButtons(handler)[0];
			Assert.Same(defaultTextColors, button.TextColors);
			Assert.Same(defaultBackgroundTint, button.BackgroundTintList);
		});

		static int ToArgb(Color color) => color.ToPlatform().ToArgb();
	}

	[Fact]
	public async Task FocusedSegmentKeepsTheFocusWhenTheSegmentsChange()
	{
		SetupBuilder();
		ObservableCollection<string> segments = ["Day", "Week"];
		var view = new SegmentedControl
		{
			Segments = segments,
			SelectedIndex = 0,
		};

		await AttachAndRun<SegmentedControlHandler>(view, handler =>
		{
			// A keyboard user isn't in touch mode, where a button can't take the focus; RequestFocusFromTouch leaves touch mode as a key press does
			Assert.True(GetPlatformSegmentButtons(handler)[1].RequestFocusFromTouch(), "The segment does not take the focus.");

			segments.Insert(0, "Hour");

			Assert.True(GetPlatformSegmentButtons(handler)[2].IsFocused, "The segment that replaced the focused segment, now third, does not have the focus.");
		});
	}

	[Fact]
	public async Task UnselectedSegmentsKeepTheThemeColorsWhenTheSegmentsAreReplacedWhileAttached()
	{
		SetupBuilder();
		var view = new SegmentedControl
		{
			Segments = ["Day", "Week"],
			SelectedIndex = 0,
		};
		var expectedColors = await GetColorsOfUnselectedSegmentAsync();

		await AttachAndRun<SegmentedControlHandler>(view, handler =>
		{
			view.Segments = ["Hour", "Day", "Week", "Month"];

			AssertUnselectedSegmentsHaveColors(handler, expectedColors);
		});
	}

	[Fact]
	public async Task UnselectedSegmentsKeepTheThemeColorsWhenASegmentIsAddedWhileAttached()
	{
		SetupBuilder();
		ObservableCollection<string> segments = ["Day", "Week"];
		var view = new SegmentedControl
		{
			Segments = segments,
			SelectedIndex = 0,
		};
		var expectedColors = await GetColorsOfUnselectedSegmentAsync();

		await AttachAndRun<SegmentedControlHandler>(view, handler =>
		{
			segments.Add("Month");

			AssertUnselectedSegmentsHaveColors(handler, expectedColors);
		});
	}

	[Fact]
	public async Task UnselectedSegmentsKeepTheThemeColorsAfterASelectionChange()
	{
		SetupBuilder();
		ObservableCollection<string> segments = ["Day", "Week"];
		var view = new SegmentedControl
		{
			Segments = segments,
			SelectedIndex = 0,
		};
		var expectedColors = await GetColorsOfUnselectedSegmentAsync();

		await AttachAndRun<SegmentedControlHandler>(view, handler =>
		{
			segments.Add("Month");
			view.SelectedIndex = 1;

			AssertUnselectedSegmentsHaveColors(handler, expectedColors);

			SelectPlatformSegmentAsUser(handler, 2);

			AssertUnselectedSegmentsHaveColors(handler, expectedColors);
			Assert.Equal(2, GetPlatformSelectedIndex(handler));
		});
	}

	[Fact]
	public async Task SegmentsFollowTheAppThemeWhenItChangesWhileAttached()
	{
		SetupBuilder();
		var view = new SegmentedControl
		{
			Segments = ["Day", "Week", "Month"],
			SelectedIndex = 1,
		};

		await AttachAndRun<SegmentedControlHandler>(view, async handler =>
		{
			try
			{
				Assert.True(GetPlatformSegmentButtons(handler)[1].RequestFocusFromTouch(), "The segment does not take the focus.");
				SegmentColors? lightColors = null;

				foreach (var theme in new[] { AppTheme.Light, AppTheme.Dark, AppTheme.Light })
				{
					Application.Current!.UserAppTheme = theme;
					var expectedColors = await GetColorsOfUnselectedSegmentAsync();

					// Without different colors for the two themes, the test would pass without any segment following the theme
					if (theme is AppTheme.Light)
					{
						lightColors ??= expectedColors;
					}
					else
					{
						Assert.NotEqual(lightColors, expectedColors);
					}

					await AssertionExtensions.AssertEventually(
						() => DoUnselectedSegmentsHaveColors(handler, expectedColors),
						timeout: 5000,
						message: $"The unselected segments did not take the colors of the {theme} theme.");
					Assert.Equal(1, GetPlatformSelectedIndex(handler));
					Assert.True(GetPlatformSegmentButtons(handler)[1].IsFocused, $"The segment that was focused before the {theme} theme did not keep the focus.");
					await AssertSelectedSegmentFollowsTheThemeAsync(handler);
				}
			}
			finally
			{
				Application.Current!.UserAppTheme = AppTheme.Unspecified;
			}
		});
	}

	[Fact]
	public async Task SegmentsCreatedAfterAThemeChangeHaveTheColorsOfTheCurrentTheme()
	{
		// Arrange
		const int themeChanges = 10;
		SetupBuilder();
		var application = Application.Current ?? throw new InvalidOperationException("The test app has no Application.");

		try
		{
			await InvokeOnMainThreadAsync(() => application.UserAppTheme = AppTheme.Light);
			var (_, previousThemeColors) = await GetColorsOfNewSegmentAsync();

			// One change could miss old colors: a Java garbage collection right before it clears them
			for (var themeChange = 0; themeChange < themeChanges; themeChange++)
			{
				// Act
				await InvokeOnMainThreadAsync(() => application.UserAppTheme = application.UserAppTheme is AppTheme.Light ? AppTheme.Dark : AppTheme.Light);
				var (segmentColors, themeColors) = await GetColorsOfNewSegmentAsync();

				// Assert
				Assert.True(previousThemeColors != themeColors, "The two themes have the same colors, so old colors would go unnoticed.");
				AotSafeAssert.Equal(themeColors, segmentColors);
				previousThemeColors = themeColors;
			}
		}
		finally
		{
			await InvokeOnMainThreadAsync(() => application.UserAppTheme = AppTheme.Unspecified);
		}
	}

	[Fact]
	public async Task SelectedSegmentIsDrawnWithTheBackgroundOfTheCurrentTheme()
	{
		// Arrange
		SetupBuilder();
		var application = Application.Current ?? throw new InvalidOperationException("The test app has no Application.");
		var view = new SegmentedControl
		{
			Segments = ["Day", "Week"],
			SelectedIndex = 1,
		};

		await AttachAndRun<SegmentedControlHandler>(view, async handler =>
		{
			try
			{
				foreach (var theme in new[] { AppTheme.Dark, AppTheme.Light, AppTheme.Dark })
				{
					// Act
					application.UserAppTheme = theme;
					var (_, themeColors) = await GetColorsOfNewSegmentAsync();
					Skip.If(AColor.GetAlphaComponent(themeColors.SelectedBackground) != byte.MaxValue, "The background of a selected Material 2 segment is translucent.");

					// Assert
					await AssertionExtensions.AssertEventually(
						() => GetDrawnBackground(GetPlatformSegmentButtons(handler)[1]) == themeColors.SelectedBackground,
						timeout: 5000,
						message: $"The selected segment is not drawn with the background of the {theme} theme.");
				}
			}
			finally
			{
				application.UserAppTheme = AppTheme.Unspecified;
			}
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ControlAndHandlerAreCollectedAfterTheAppThemeSubscriptionIsMade(bool isHandlerDisconnected)
	{
		SetupBuilder();

		var (viewReference, handlerReference) = await HostAndReleaseSegmentedControlAsync(isHandlerDisconnected);

		// The platform view is not asserted: an Android platform view is collected whenever the Java garbage collector gets to its
		// Java peer, which is not deterministic, so only the managed objects of the toolkit are required.
		await VisualBehaviorHelpers.WaitForGCAsync(viewReference, handlerReference);
	}

	async Task<(WeakReference View, WeakReference Handler)> HostAndReleaseSegmentedControlAsync(bool isHandlerDisconnected)
	{
		var view = new SegmentedControl
		{
			Segments = ["Day", "Week"],
			SelectedIndex = 0,
		};
		WeakReference? handlerReference = null;

		await AttachAndRun<SegmentedControlHandler>(view, handler => handlerReference = new WeakReference(handler));

		if (isHandlerDisconnected)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				((IElementHandler?)view.Handler)?.DisconnectHandler();
				view.Handler = null;
			});
		}

		Assert.NotNull(handlerReference);
		return (new WeakReference(view), handlerReference);
	}

	// The selected segment is checked against a checked reference button built after the switch, as the unselected ones are. The tint comes
	// from Android: the reference button can have the tint of the previous theme too, and the test would then pass with the wrong colors.
	async Task AssertSelectedSegmentFollowsTheThemeAsync(SegmentedControlHandler handler)
	{
		var referenceHandler = await CreateHandlerAsync<SegmentedControlHandler>(new SegmentedControl
		{
			Segments = ["Selected"],
			SelectedIndex = 0,
		});

		await AssertionExtensions.AssertEventually(
			() =>
			{
				var reference = GetPlatformSegmentButtons(referenceHandler)[0];
				var selected = GetPlatformSegmentButtons(handler).Single(static button => button.Checked);
				return selected.CurrentTextColor == reference.CurrentTextColor
					&& GetColor(Assert.IsType<ColorStateList>(selected.BackgroundTintList), checkedEnabledState) == GetColor(GetColorsOfCurrentTheme(reference, ButtonAttribute.backgroundTint), checkedEnabledState);
			},
			timeout: 5000,
			message: "The selected segment did not take the text color and background tint of the current theme.");
	}

	// A button that is built after the theme changed resolves the colors of the current theme, so its color lists are the reference for what a
	// rebuilt or theme-changed unselected segment must show
	async Task<SegmentColors> GetColorsOfUnselectedSegmentAsync()
	{
		var referenceHandler = await CreateHandlerAsync<SegmentedControlHandler>(new SegmentedControl
		{
			Segments = ["Unselected"],
		});

		return await InvokeOnMainThreadAsync(() =>
		{
			var button = GetPlatformSegmentButtons(referenceHandler)[0];
			var textColors = Assert.IsType<ColorStateList>(button.TextColors);
			var outlineColors = GetColorsOfCurrentTheme(button, ButtonAttribute.strokeColor);
			var unselectedColors = new SegmentColors(GetColor(textColors, uncheckedEnabledState), GetColor(outlineColors, uncheckedEnabledState));

			Assert.NotEqual(GetColor(textColors, checkedEnabledState), unselectedColors.TextColor);
			return unselectedColors;
		});
	}

	async Task<(NativeSegmentColors SegmentColors, NativeSegmentColors ThemeColors)> GetColorsOfNewSegmentAsync()
	{
		var handler = await CreateHandlerAsync<SegmentedControlHandler>(new SegmentedControl
		{
			Segments = ["New"],
			SelectedIndex = 0,
		});

		return await InvokeOnMainThreadAsync(() =>
		{
			var button = GetPlatformSegmentButtons(handler)[0];
			var segmentColors = new NativeSegmentColors(
				GetColor(Assert.IsType<ColorStateList>(button.BackgroundTintList), checkedEnabledState),
				GetColor(Assert.IsType<ColorStateList>(button.StrokeColor), uncheckedEnabledState),
				GetColor(Assert.IsType<ColorStateList>(button.RippleColor), uncheckedEnabledState));
			var themeColors = new NativeSegmentColors(
				GetColor(GetColorsOfCurrentTheme(button, ButtonAttribute.backgroundTint), checkedEnabledState),
				GetColor(GetColorsOfCurrentTheme(button, ButtonAttribute.strokeColor), uncheckedEnabledState),
				GetColor(GetColorsOfCurrentTheme(button, ButtonAttribute.rippleColor), uncheckedEnabledState));

			return (segmentColors, themeColors);
		});
	}

	static int GetDrawnBackground(MaterialButton button)
	{
		if (button.Width is 0 || button.Height is 0)
		{
			return AColor.Transparent;
		}

		using var bitmap = ABitmap.CreateBitmap(button.Width, button.Height, ABitmap.Config.Argb8888 ?? throw new InvalidOperationException("Android has no ARGB bitmaps."));
		using var canvas = new ACanvas(bitmap);
		button.Draw(canvas);

		// Between the outline and the text
		return bitmap.GetPixel(button.Width / 8, button.Height / 2);
	}

	static ColorStateList GetColorsOfCurrentTheme(MaterialButton button, int colorAttribute)
	{
		var context = button.Context ?? throw new InvalidOperationException("The segment has no Android Context.");
		using var buttonStyle = context.ObtainStyledAttributes(null, [colorAttribute], ButtonAttribute.materialButtonOutlinedStyle, 0);

		try
		{
			return Assert.IsType<ColorStateList>(buttonStyle.GetColorStateList(0));
		}
		finally
		{
			buttonStyle.Recycle();
		}
	}

	static int GetColor(ColorStateList colors, int[] state) => colors.GetColorForState(state, new Android.Graphics.Color(colors.DefaultColor));

	static void AssertUnselectedSegmentsHaveColors(SegmentedControlHandler handler, SegmentColors expectedColors)
	{
		foreach (var button in GetPlatformSegmentButtons(handler).Where(static button => !button.Checked))
		{
			var actualColors = new SegmentColors(button.CurrentTextColor, GetOutlineColor(button));
			Assert.True(expectedColors == actualColors, $"The unselected segment '{button.Text}' has {actualColors}, not the theme's {expectedColors}.");
		}
	}

	static bool DoUnselectedSegmentsHaveColors(SegmentedControlHandler handler, SegmentColors expectedColors) =>
		GetPlatformSegmentButtons(handler).Where(static button => !button.Checked).All(button => expectedColors == new SegmentColors(button.CurrentTextColor, GetOutlineColor(button)));

	static int GetOutlineColor(MaterialButton button) =>
		(button.StrokeColor ?? throw new InvalidOperationException("The segment has no outline color.")).GetColorForState(button.GetDrawableState(), new Android.Graphics.Color(0));

	readonly record struct SegmentColors(int TextColor, int OutlineColor)
	{
		public override string ToString() => $"text color {TextColor:X8} and outline color {OutlineColor:X8}";
	}

	readonly record struct NativeSegmentColors(int SelectedBackground, int Outline, int Ripple)
	{
		public override string ToString() => $"selected background {SelectedBackground:X8}, outline {Outline:X8} and ripple {Ripple:X8}";
	}

	static MaterialButton[] GetPlatformSegmentButtons(SegmentedControlHandler handler) =>
		[.. Enumerable.Range(0, handler.PlatformView.ChildCount).Select(index => Assert.IsType<MaterialButton>(handler.PlatformView.GetChildAt(index)))];

	static string[] GetPlatformSegmentTitles(SegmentedControlHandler handler) =>
		[.. GetPlatformSegmentButtons(handler).Select(button => button.Text ?? string.Empty)];

	static bool[] GetPlatformSegmentEnabledStates(SegmentedControlHandler handler) =>
		[.. GetPlatformSegmentButtons(handler).Select(button => button.Enabled)];

	// The group's CheckedButtonId can name a button that the group then unchecks, so the selection counts only when the buttons agree with it
	static int GetPlatformSelectedIndex(SegmentedControlHandler handler)
	{
		const int inconsistentSelection = -2;

		var buttons = GetPlatformSegmentButtons(handler);
		var checkedButtonId = handler.PlatformView.CheckedButtonId;
		int[] checkedIndexes = [.. Enumerable.Range(0, buttons.Length).Where(index => buttons[index].Checked)];

		return checkedIndexes switch
		{
			[] when checkedButtonId == AView.NoId => -1,
			[var checkedIndex] when buttons[checkedIndex].Id == checkedButtonId => checkedIndex,
			_ => inconsistentSelection,
		};
	}

	static void SelectPlatformSegmentAsUser(SegmentedControlHandler handler, int index) =>
		GetPlatformSegmentButtons(handler)[index].PerformClick();
}