using Android.Content;
using Android.Content.Res;
using Android.OS;
using CommunityToolkit.Maui.Core.Views;
using Google.Android.Material.Button;
using Microsoft.Maui.Platform;
using AView = Android.Views.View;

namespace CommunityToolkit.Maui.Core.Handlers;

public partial class SegmentedControlHandler
{
	static readonly int[] checkedDisabledState = [Android.Resource.Attribute.StateChecked, -Android.Resource.Attribute.StateEnabled];
	static readonly int[] disabledState = [-Android.Resource.Attribute.StateEnabled];
	static readonly int[] checkedState = [Android.Resource.Attribute.StateChecked];
	static readonly int[] defaultState = [];

	// The states of an enabled segment, to read the colors of the palette: its catch-all color can be the disabled color
	static readonly int[] checkedEnabledState = [Android.Resource.Attribute.StateChecked, Android.Resource.Attribute.StateEnabled, Android.Resource.Attribute.StateCheckable];
	static readonly int[] uncheckedEnabledState = [Android.Resource.Attribute.StateEnabled, Android.Resource.Attribute.StateCheckable];

	readonly List<SegmentButton> segmentButtons = [];

	bool isUpdatingPlatformSegments;
	bool isApplyingPlatformSelection;

	/// <inheritdoc/>
	protected override MaterialButtonToggleGroup CreatePlatformView()
	{
		if (MauiContext?.Context is null)
		{
			throw new InvalidOperationException("Android Context is null, please ensure your MauiApplication is initialized.");
		}

		return new MaterialButtonToggleGroup(MauiContext.Context)
		{
			SingleSelection = true,

			// Like UISegmentedControl, tapping the selected segment keeps it selected; SelectedIndex = -1 still clears the selection
			SelectionRequired = true,
		};
	}

	/// <inheritdoc/>
	protected override void ConnectHandler(MaterialButtonToggleGroup platformView)
	{
		base.ConnectHandler(platformView);

		platformView.AddOnButtonCheckedListener(new ButtonCheckedListener(this));
	}

	/// <inheritdoc/>
	protected override void DisconnectHandler(MaterialButtonToggleGroup platformView)
	{
		platformView.ClearOnButtonCheckedListeners();

		base.DisconnectHandler(platformView);
	}

	static ColorStateList CreateColorStateList(ColorStateList? defaultColors, Color? checkedColor, Color? uncheckedColor)
	{
		var defaultColor = defaultColors?.DefaultColor ?? 0;
		var disabledArgb = defaultColors?.GetColorForState(disabledState, new Android.Graphics.Color(defaultColor)) ?? defaultColor;

		// The first matching state wins, so the checked and disabled state comes before the disabled state: a disabled control still shows its selection
		var checkedDisabledArgb = defaultColors?.GetColorForState(checkedDisabledState, new Android.Graphics.Color(disabledArgb)) ?? disabledArgb;
		var checkedArgb = checkedColor?.ToPlatform().ToArgb() ?? defaultColors?.GetColorForState(checkedEnabledState, new Android.Graphics.Color(defaultColor)) ?? defaultColor;
		var uncheckedArgb = uncheckedColor?.ToPlatform().ToArgb() ?? defaultColors?.GetColorForState(uncheckedEnabledState, new Android.Graphics.Color(defaultColor)) ?? defaultColor;

		return new ColorStateList([checkedDisabledState, disabledState, checkedState, defaultState], [checkedDisabledArgb, disabledArgb, checkedArgb, uncheckedArgb]);
	}

	// MaterialButton reads these colors through AndroidX, whose cache can return the previous theme's colors. Remove this workaround once
	// androidx.core is 1.20.0 or later, which fixes the cache: https://github.com/androidx/androidx/commit/53a91534c3e4eb497acb99f5e55eedb0751423e5
	static void UseColorsOfCurrentTheme(MaterialButton button)
	{
		var context = button.Context ?? throw new InvalidOperationException("The segment has no Android Context.");

		button.BackgroundTintList = GetColorsOfCurrentTheme(context, Resource.Attribute.backgroundTint);
		button.StrokeColor = GetColorsOfCurrentTheme(context, Resource.Attribute.strokeColor);
		button.RippleColor = GetColorsOfCurrentTheme(context, Resource.Attribute.rippleColor);
	}

	static ColorStateList? GetColorsOfCurrentTheme(Context context, int colorAttribute)
	{
		using var buttonStyle = context.ObtainStyledAttributes(null, [colorAttribute], Resource.Attribute.materialButtonOutlinedStyle, Resource.Style.Widget_MaterialComponents_Button);

		try
		{
			return buttonStyle.GetColorStateList(0);
		}
		finally
		{
			buttonStyle.Recycle();
		}
	}

	static bool IsAccessibilityFocused(AView view)
	{
		using var accessibilityNodeInfo = view.CreateAccessibilityNodeInfo();
		return accessibilityNodeInfo?.AccessibilityFocused is true;
	}

	void RestoreFocus(string[] previousSegments, int focusedSegmentIndex, int accessibilityFocusedSegmentIndex, IReadOnlyList<string> segments, SegmentsChange[] changes)
	{
		var segmentIndexToFocus = SegmentedControlSegments.GetFocusedIndexAfterChanges(previousSegments, focusedSegmentIndex, segments, changes);
		if (segmentIndexToFocus >= 0)
		{
			segmentButtons[segmentIndexToFocus].Button.RequestFocus();
		}

		var segmentIndexToAccessibilityFocus = SegmentedControlSegments.GetFocusedIndexAfterChanges(previousSegments, accessibilityFocusedSegmentIndex, segments, changes);
		if (segmentIndexToAccessibilityFocus >= 0)
		{
			segmentButtons[segmentIndexToAccessibilityFocus].Button.PerformAccessibilityAction(Android.Views.Accessibility.Action.AccessibilityFocus, null);
		}
	}

	// The segments took the colors of the theme when they were created, and the app handles a theme change itself instead of recreating
	// the activity, so rebuilding them is what gives them the colors of the new theme
	partial void RebuildSegmentsForAppTheme() => PostPlatformUpdate(UpdateSegments);

	void OnPlatformButtonChecked(int buttonId, bool isChecked)
	{
		if (isUpdatingPlatformSegments || VirtualView is not ISegmentedControl view)
		{
			return;
		}

		isApplyingPlatformSelection = true;

		try
		{
			if (isChecked)
			{
				view.SelectedIndex = segmentButtons.FindIndex(segmentButton => segmentButton.Button.Id == buttonId);
			}
			else if (PlatformView.CheckedButtonId == AView.NoId)
			{
				view.SelectedIndex = -1;
			}
		}
		finally
		{
			isApplyingPlatformSelection = false;
		}
	}

	// MaterialButtonToggleGroup calls its listener while it loops over its buttons to check and uncheck them. Changing the buttons then, as a
	// SelectionChanged handler that edits Segments or SelectedIndex does, would let that loop uncheck them with stale ids, so the change waits
	// until the loop has returned. It goes to the main looper, not View.Post, which holds the action until a detached view is attached.
	void PostPlatformUpdate(Action<ISegmentedControl> updatePlatformView)
	{
		var mainLooper = Looper.MainLooper ?? throw new InvalidOperationException("Android has no main looper.");

		new Handler(mainLooper).Post(() =>
		{
			// The handler may have been disconnected before the posted update runs, or its Java peer already disposed, as when the MauiApp that created it was disposed while the control stays alive
			if (((IElementHandler)this).VirtualView is ISegmentedControl view && ((IElementHandler)this).PlatformView is MaterialButtonToggleGroup platformView && platformView.Handle != IntPtr.Zero)
			{
				updatePlatformView(view);
			}
		});
	}

	partial void UpdateSegments(ISegmentedControl view)
	{
		if (isApplyingPlatformSelection)
		{
			PostPlatformUpdate(UpdateSegments);
			return;
		}

		isUpdatingPlatformSegments = true;

		try
		{
			var context = PlatformView.Context ?? throw new InvalidOperationException("The segmented control is not attached to an Android Context.");

			// Rebuilding the segments removes the focused one: its replacement takes the keyboard and TalkBack focus back, so that the user
			// doesn't lose their place in the control
			var changes = TakeSegmentsChanges();
			string[] previousSegments = [.. segmentButtons.Select(static segmentButton => segmentButton.Button.Text ?? string.Empty)];
			var focusedSegmentIndex = segmentButtons.FindIndex(static segmentButton => segmentButton.Button.IsFocused);
			var accessibilityFocusedSegmentIndex = segmentButtons.FindIndex(static segmentButton => IsAccessibilityFocused(segmentButton.Button));

			PlatformView.ClearChecked();
			PlatformView.RemoveAllViews();
			segmentButtons.Clear();

			foreach (var segment in view.Segments)
			{
				// The outlined style is the Material segmented button
				var button = new MaterialButton(context, null, Resource.Attribute.materialButtonOutlinedStyle)
				{
					Id = AView.GenerateViewId(),
					Text = segment,
					Enabled = view.IsEnabled,

					// The group makes its buttons checkable only after AddView has attached them. A button that attaches as not checkable gets
					// the selector color of an action button (colorPrimary) for its text and keeps it until its state changes.
					Checkable = true,
				};

				UseColorsOfCurrentTheme(button);
				segmentButtons.Add(new SegmentButton(button, button.TextColors, button.BackgroundTintList));
				PlatformView.AddView(button);
			}

			SelectPlatformSegment(view);
			RestoreFocus(previousSegments, focusedSegmentIndex, accessibilityFocusedSegmentIndex, view.Segments, changes);
		}
		finally
		{
			isUpdatingPlatformSegments = false;
		}

		UpdateColors(view);
	}

	partial void UpdateSelectedIndex(ISegmentedControl view)
	{
		if (isApplyingPlatformSelection)
		{
			PostPlatformUpdate(UpdateSelectedIndex);
			return;
		}

		isUpdatingPlatformSegments = true;

		try
		{
			SelectPlatformSegment(view);
		}
		finally
		{
			isUpdatingPlatformSegments = false;
		}
	}

	partial void UpdateColors(ISegmentedControl view)
	{
		foreach (var segmentButton in segmentButtons)
		{
			var button = segmentButton.Button;

			button.SetTextColor(view.TextColor is null && view.SelectedTextColor is null
				? segmentButton.DefaultTextColors
				: CreateColorStateList(segmentButton.DefaultTextColors, view.SelectedTextColor ?? view.TextColor, view.TextColor));

			button.BackgroundTintList = view.SelectedSegmentColor is null
				? segmentButton.DefaultBackgroundTintList
				: CreateColorStateList(segmentButton.DefaultBackgroundTintList, view.SelectedSegmentColor, null);
		}
	}

	partial void UpdateIsEnabled(ISegmentedControl view)
	{
		foreach (var segmentButton in segmentButtons)
		{
			segmentButton.Button.Enabled = view.IsEnabled;
		}
	}

	void SelectPlatformSegment(ISegmentedControl view)
	{
		if (IsInRange(view.SelectedIndex, segmentButtons.Count))
		{
			PlatformView.Check(segmentButtons[view.SelectedIndex].Button.Id);
		}
		else
		{
			PlatformView.ClearChecked();
		}
	}

	sealed record SegmentButton(MaterialButton Button, ColorStateList? DefaultTextColors, ColorStateList? DefaultBackgroundTintList);

	sealed class ButtonCheckedListener(SegmentedControlHandler handler) : Java.Lang.Object, MaterialButtonToggleGroup.IOnButtonCheckedListener
	{
		public void OnButtonChecked(MaterialButtonToggleGroup? group, int checkedId, bool isChecked) => handler.OnPlatformButtonChecked(checkedId, isChecked);
	}
}