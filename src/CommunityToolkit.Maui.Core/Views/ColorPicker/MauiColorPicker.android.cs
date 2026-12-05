using System.Globalization;
using Android.Content;
using Android.Graphics.Drawables;
using Android.Text;
using Android.Views;
using Android.Widget;
using Microsoft.Maui.Platform;
using AccessibilityNodeInfo = Android.Views.Accessibility.AccessibilityNodeInfo;
using AColor = Android.Graphics.Color;
using AlertDialog = Android.App.AlertDialog;
using AScrollView = Android.Widget.ScrollView;
using AView = Android.Views.View;
using Orientation = Android.Widget.Orientation;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// The Android view of a ColorPicker: a swatch button that opens a dialog in which the user picks a color with labeled sliders or a hexadecimal value.
/// </summary>
/// <remarks>Android has no color picker in the framework or in Material Components.</remarks>
public class MauiColorPicker : Android.Widget.Button
{
	const int minimumSizeInDp = 48;
	const int swatchInsetInDp = 4;

	readonly GradientDrawable swatch = new();

	Color color = Colors.Black;
	bool supportsAlpha = true;
	string? title;
	AlertDialog? dialog;

	/// <summary>
	/// Initializes a new instance of <see cref="MauiColorPicker"/>.
	/// </summary>
	/// <param name="context">The Android context.</param>
	public MauiColorPicker(Context context) : base(context)
	{
		swatch.SetCornerRadius(ConvertDpToPixels(6));
		swatch.SetStroke((int)ConvertDpToPixels(1), AColor.Gray);

		// The swatch is the foreground, not the background: .NET MAUI replaces the background drawable when the app sets a gradient Background,
		// which would leave the swatch, and every later color, off screen. The inset lets a Background show around the swatch.
		Foreground = new InsetDrawable(swatch, (int)ConvertDpToPixels(swatchInsetInDp));
		Background = null;

		// A foreground is drawn inside the padding, and the padding of the button style would shrink the swatch to a sliver
		SetPadding(0, 0, 0, 0);

		var minimumSize = (int)ConvertDpToPixels(minimumSizeInDp);
		SetMinimumWidth(minimumSize);
		SetMinimumHeight(minimumSize);
		SetMinWidth(minimumSize);
		SetMinHeight(minimumSize);

		Click += OnClick;
		UpdateSwatch();
	}

	/// <summary>Occurs when the user confirms a color in the dialog.</summary>
	public event EventHandler<Color>? ColorPicked;

	/// <summary>Gets or sets the selected color, which the swatch shows and the dialog starts with.</summary>
	public Color SelectedColor
	{
		get => color;
		set
		{
			color = value;
			UpdateSwatch();
		}
	}

	/// <summary>Gets or sets whether the dialog lets the user choose the opacity.</summary>
	public bool SupportsAlpha
	{
		get => supportsAlpha;
		set
		{
			supportsAlpha = value;
			UpdateSwatch();
		}
	}

	/// <summary>Gets or sets the title of the dialog, also the accessible name of the swatch.</summary>
	public string? Title
	{
		get => title;
		set
		{
			title = value;
			UpdateSwatch();
		}
	}

	internal AlertDialog? PickerDialog => dialog;

	// The handler passes SemanticProperties here: CreateAccessibilityNodeInfo composes the accessible name from them
	internal string? SemanticDescription { get; set; }

	internal string? SemanticHint { get; set; }

	/// <summary>Closes the color picker dialog, if it is open, without picking a color.</summary>
	public void DismissPickerDialog()
	{
		dialog?.Dismiss();
		dialog = null;
	}

	/// <inheritdoc/>
	public override AccessibilityNodeInfo? CreateAccessibilityNodeInfo()
	{
		var nodeInfo = base.CreateAccessibilityNodeInfo();
		if (nodeInfo is null)
		{
			return null;
		}

		// .NET MAUI writes the AutomationId to ContentDescription, which the ColorPicker otherwise owns, and its accessibility delegate replaces the
		// name with SemanticProperties.Description or removes the AutomationId, so a name that comes from the view or from .NET MAUI is composed
		// again from the state of the ColorPicker. A name that another accessibility delegate gives the node is kept.
		var nodeName = nodeInfo.ContentDescription;
		var isNodeNamedByTheColorPicker = string.IsNullOrEmpty(nodeName)
			|| string.Equals(nodeName, ContentDescription, StringComparison.Ordinal)
			|| string.Equals(nodeName, SemanticDescription, StringComparison.Ordinal);
		var name = isNodeNamedByTheColorPicker ? (string.IsNullOrEmpty(SemanticDescription) ? title : SemanticDescription) : nodeName;
		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			nodeInfo.ContentDescription = string.IsNullOrEmpty(name) ? null : name;
			return nodeInfo;
		}

		// Before API 30 there is no StateDescription, so the value is part of the name
		var hex = ColorPickerHex.Format(color, supportsAlpha);
		var nameAndValue = string.IsNullOrEmpty(name) ? hex : $"{name}, {hex}";

		// Before API 26 TalkBack doesn't read HintText, and .NET MAUI moves the hint to the text of the node, which TalkBack doesn't read over a name
		var isHintReadFromTheName = !OperatingSystem.IsAndroidVersionAtLeast(26) && !string.IsNullOrEmpty(SemanticHint);
		nodeInfo.ContentDescription = isHintReadFromTheName ? $"{nameAndValue}, {SemanticHint}" : nameAndValue;

		return nodeInfo;
	}

	internal void RaiseColorPicked(Color pickedColor) => ColorPicked?.Invoke(this, pickedColor);

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			Click -= OnClick;
			DismissPickerDialog();
		}

		base.Dispose(disposing);
	}

	static void EnableConfirmation(AlertDialog? pickerDialog, bool isEnabled)
	{
		if (pickerDialog?.GetButton((int)DialogButtonType.Positive) is Android.Widget.Button confirmButton)
		{
			confirmButton.Enabled = isEnabled;
		}
	}

	void OnClick(object? sender, EventArgs e) => ShowPickerDialog();

	void ShowPickerDialog()
	{
		if (dialog?.IsShowing is true || Context is not Context context)
		{
			return;
		}

		AlertDialog? pickerDialog = null;
		var editor = new ColorEditor(context, color, supportsAlpha, isValid => EnableConfirmation(pickerDialog, isValid));

		// In a short window, such as landscape, split screen or with the keyboard open, the sliders and the hexadecimal field would not fit
		var scrollView = new AScrollView(context);
		scrollView.AddView(editor.Layout);

		var builder = new AlertDialog.Builder(context);
		builder.SetView(scrollView);
		builder.SetPositiveButton(Android.Resource.String.Ok, (_, _) => RaiseColorPicked(editor.Color));
		builder.SetNegativeButton(Android.Resource.String.Cancel, (_, _) => { });

		if (title is not null)
		{
			builder.SetTitle(title);
		}

		pickerDialog = builder.Create();
		if (pickerDialog is null)
		{
			editor.Dispose();
			scrollView.Dispose();
			return;
		}

		dialog = pickerDialog;
		pickerDialog.DismissEvent += (_, _) =>
		{
			editor.Dispose();
			scrollView.Dispose();
		};
		pickerDialog.Show();
	}

	void UpdateSwatch()
	{
		swatch.SetColor(color.ToPlatform());

		// API 30 added StateDescription, which TalkBack reads after the name; before that the value goes in the name
		var hex = ColorPickerHex.Format(color, supportsAlpha);
		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			ContentDescription = title;
			StateDescription = hex;
		}
		else
		{
			ContentDescription = title is null ? hex : $"{title}, {hex}";
		}
	}

	float ConvertDpToPixels(float dp) => dp * (Resources?.DisplayMetrics?.Density ?? 1f);

	sealed class ColorEditor : IDisposable
	{
		readonly bool supportsAlpha;
		readonly Action<bool> handleValidityChanged;
		readonly GradientDrawable preview = new();
		readonly ChannelSlider red;
		readonly ChannelSlider green;
		readonly ChannelSlider blue;
		readonly ChannelSlider? alpha;
		readonly TextView hexLabel;
		readonly EditText hexEditor;

		bool isUpdating;

		public ColorEditor(Context context, Color initialColor, bool supportsAlpha, Action<bool> handleValidityChanged)
		{
			this.supportsAlpha = supportsAlpha;
			this.handleValidityChanged = handleValidityChanged;
			Color = supportsAlpha ? initialColor : initialColor.WithAlpha(1f);

			var padding = (int)(16 * (context.Resources?.DisplayMetrics?.Density ?? 1f));
			Layout = new LinearLayout(context) { Orientation = Orientation.Vertical };
			Layout.SetPadding(padding, padding, padding, 0);

			var previewView = new AView(context)
			{
				Background = preview,
				ImportantForAccessibility = ImportantForAccessibility.No,
			};
			preview.SetCornerRadius(padding / 2f);
			Layout.AddView(previewView, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, padding * 3));

			Color.ToRgba(out var r, out var g, out var b, out var a);
			red = new ChannelSlider(context, Layout, "Red", r, OnSliderChanged);
			green = new ChannelSlider(context, Layout, "Green", g, OnSliderChanged);
			blue = new ChannelSlider(context, Layout, "Blue", b, OnSliderChanged);
			if (supportsAlpha)
			{
				alpha = new ChannelSlider(context, Layout, "Opacity", a, OnSliderChanged);
			}

			// A ContentDescription would replace the text of the field in TalkBack, so a label names it, as it names the sliders
			hexEditor = new EditText(context)
			{
				Id = AView.GenerateViewId(),
				Hint = HexFormat,
				InputType = InputTypes.ClassText | InputTypes.TextFlagNoSuggestions,
			};
			hexLabel = new TextView(context)
			{
				Text = "Hexadecimal value",
				LabelFor = hexEditor.Id,
			};
			hexEditor.SetSingleLine(true);
			hexEditor.TextChanged += OnHexChanged;
			Layout.AddView(hexLabel);
			Layout.AddView(hexEditor);

			UpdatePreviewAndHex();
		}

		public LinearLayout Layout { get; }

		public Color Color { get; private set; }

		string HexFormat => supportsAlpha ? "#AARRGGBB" : "#RRGGBB";

		public void Dispose()
		{
			hexEditor.TextChanged -= OnHexChanged;
			hexEditor.Dispose();
			hexLabel.Dispose();
			red.Dispose();
			green.Dispose();
			blue.Dispose();
			alpha?.Dispose();
			preview.Dispose();
			Layout.Dispose();
		}

		void OnSliderChanged()
		{
			if (isUpdating)
			{
				return;
			}

			Color = Color.FromRgba(red.Value, green.Value, blue.Value, alpha?.Value ?? 255);
			UpdatePreviewAndHex();
		}

		void OnHexChanged(object? sender, TextChangedEventArgs e)
		{
			if (isUpdating)
			{
				return;
			}

			// TalkBack reads the error of the field, and OK stays disabled, so the user can't confirm a color that differs from the text shown
			if (!ColorPickerHex.TryParse(hexEditor.Text, supportsAlpha, out var parsedColor))
			{
				hexEditor.Error = $"Enter a {HexFormat} value";
				handleValidityChanged(false);
				return;
			}

			hexEditor.Error = null;
			handleValidityChanged(true);

			Color = parsedColor;
			parsedColor.ToRgba(out var r, out var g, out var b, out var a);

			isUpdating = true;
			red.Value = r;
			green.Value = g;
			blue.Value = b;
			if (alpha is not null)
			{
				alpha.Value = a;
			}

			isUpdating = false;
			preview.SetColor(Color.ToPlatform());
		}

		void UpdatePreviewAndHex()
		{
			preview.SetColor(Color.ToPlatform());

			isUpdating = true;
			hexEditor.Text = ColorPickerHex.Format(Color, supportsAlpha);
			isUpdating = false;

			hexEditor.Error = null;
			handleValidityChanged(true);
		}
	}

	sealed class ChannelSlider : IDisposable
	{
		readonly string name;
		readonly TextView label;
		readonly SeekBar seekBar;
		readonly Action handleValueChanged;

		public ChannelSlider(Context context, LinearLayout layout, string name, byte initialValue, Action handleValueChanged)
		{
			this.name = name;
			this.handleValueChanged = handleValueChanged;

			seekBar = new SeekBar(context)
			{
				Id = AView.GenerateViewId(),
				Max = byte.MaxValue,
				Progress = initialValue,
			};
			label = new TextView(context) { LabelFor = seekBar.Id };

			seekBar.ProgressChanged += OnProgressChanged;

			layout.AddView(label);
			layout.AddView(seekBar);
			UpdateDescriptions();
		}

		public int Value
		{
			get => seekBar.Progress;
			set => seekBar.Progress = value;
		}

		public void Dispose()
		{
			seekBar.ProgressChanged -= OnProgressChanged;
			seekBar.Dispose();
			label.Dispose();
		}

		void OnProgressChanged(object? sender, SeekBar.ProgressChangedEventArgs e)
		{
			UpdateDescriptions();
			handleValueChanged();
		}

		void UpdateDescriptions()
		{
			var valueText = seekBar.Progress.ToString(CultureInfo.CurrentCulture);
			label.Text = $"{name}: {valueText}";

			// Without a state description TalkBack reads the progress as a percentage, which is not how color channels are described
			if (OperatingSystem.IsAndroidVersionAtLeast(30))
			{
				seekBar.StateDescription = valueText;
			}
		}
	}
}