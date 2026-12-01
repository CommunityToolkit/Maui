using System.Globalization;
using Android.Content;
using Android.Graphics.Drawables;
using Android.Text;
using Android.Views;
using Android.Widget;
using Microsoft.Maui.Platform;
using AColor = Android.Graphics.Color;
using AlertDialog = Android.App.AlertDialog;
using AView = Android.Views.View;
using Orientation = Android.Widget.Orientation;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// The Android view of a ColorWell: a swatch button that opens a dialog in which the user picks a color with labeled sliders or a hexadecimal value.
/// </summary>
/// <remarks>Android has no color picker in the framework or in Material Components.</remarks>
public class MauiColorWell : Android.Widget.Button
{
	const int minimumSizeInDp = 48;

	readonly GradientDrawable swatch = new();

	Color color = Colors.Black;
	bool supportsAlpha = true;
	string? title;
	AlertDialog? dialog;

	/// <summary>
	/// Initializes a new instance of <see cref="MauiColorWell"/>.
	/// </summary>
	/// <param name="context">The Android context.</param>
	public MauiColorWell(Context context) : base(context)
	{
		swatch.SetCornerRadius(ConvertDpToPixels(6));
		swatch.SetStroke((int)ConvertDpToPixels(1), AColor.Gray);
		Background = swatch;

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

	/// <summary>Gets or sets the color that the swatch shows and that the dialog starts with.</summary>
	public Color Color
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

	internal void RaiseColorPicked(Color pickedColor) => ColorPicked?.Invoke(this, pickedColor);

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			Click -= OnClick;
			dialog?.Dismiss();
			dialog = null;
		}

		base.Dispose(disposing);
	}

	void OnClick(object? sender, EventArgs e) => ShowPickerDialog();

	void ShowPickerDialog()
	{
		if (dialog?.IsShowing is true || Context is not Context context)
		{
			return;
		}

		var editor = new ColorEditor(context, color, supportsAlpha);
		var builder = new AlertDialog.Builder(context);
		builder.SetView(editor.Layout);
		builder.SetPositiveButton(Android.Resource.String.Ok, (_, _) => RaiseColorPicked(editor.Color));
		builder.SetNegativeButton(Android.Resource.String.Cancel, (_, _) => { });

		if (title is not null)
		{
			builder.SetTitle(title);
		}

		dialog = builder.Create();
		if (dialog is null)
		{
			editor.Dispose();
			return;
		}

		dialog.DismissEvent += (_, _) => editor.Dispose();
		dialog.Show();
	}

	void UpdateSwatch()
	{
		swatch.SetColor(color.ToPlatform());

		// API 30 added StateDescription, which TalkBack reads after the name; before that the value goes in the name
		var hex = ColorWellHex.Format(color, supportsAlpha);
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
		readonly GradientDrawable preview = new();
		readonly ChannelSlider red;
		readonly ChannelSlider green;
		readonly ChannelSlider blue;
		readonly ChannelSlider? alpha;
		readonly EditText hexEditor;

		bool isUpdating;

		public ColorEditor(Context context, Color initialColor, bool supportsAlpha)
		{
			this.supportsAlpha = supportsAlpha;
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

			hexEditor = new EditText(context)
			{
				Hint = supportsAlpha ? "#AARRGGBB" : "#RRGGBB",
				InputType = InputTypes.ClassText | InputTypes.TextFlagNoSuggestions,
				ContentDescription = "Hexadecimal value",
			};
			hexEditor.SetSingleLine(true);
			hexEditor.TextChanged += OnHexChanged;
			Layout.AddView(hexEditor);

			UpdatePreviewAndHex();
		}

		public LinearLayout Layout { get; }

		public Color Color { get; private set; }

		public void Dispose()
		{
			hexEditor.TextChanged -= OnHexChanged;
			hexEditor.Dispose();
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
			if (isUpdating || !ColorWellHex.TryParse(hexEditor.Text, supportsAlpha, out var parsedColor))
			{
				return;
			}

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
			hexEditor.Text = ColorWellHex.Format(Color, supportsAlpha);
			isUpdating = false;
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