using System.Globalization;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Extensions;

namespace CommunityToolkit.Maui.DeviceTests;

// Callback strings that hold code compile next to the using directives above, so keep those imports in this file only.
// Only the XAML names the base class of the card: do not add it here.
public partial class GeneratedInlineCallbackCard
{
	public GeneratedInlineCallbackCard()
	{
		InitializeComponent();
	}

	[BindableProperty(PropertyChangedMethodName = "(bindable, _, newValue) => ((GeneratedInlineCallbackCard)bindable).TitleLabel.Text = (string)newValue")]
	public partial string Title { get; set; } = string.Empty;

	[BindableProperty(PropertyChangedMethodName = """
		(bindable, _, newValue) =>
		{
			if (newValue is MediaElementState state)
			{
				((GeneratedInlineCallbackCard)bindable).StateLabel.Text = $"{state}";
			}
		}
		""")]
	public partial MediaElementState State { get; set; }

	[BindableProperty(PropertyChangedMethodName = """
		delegate (BindableObject bindable, object oldValue, object newValue)
		{
			var card = (GeneratedInlineCallbackCard)bindable;
			card.BackgroundColor = (Color)newValue;
			card.TitleLabel.TextColor = ((Color)newValue).ToBlackOrWhiteForText();
		}
		""")]
	public partial Color AccentColor { get; set; } = Colors.Transparent;
}

public partial class GeneratedInlineCallbackMeter : ContentView
{
	public GeneratedInlineCallbackMeter()
	{
		Content = PercentLabel;
	}

	public Label PercentLabel { get; } = new();

	[BindableProperty(PropertyChangedMethodName = """
		(bindable, _, _) => ((GeneratedInlineCallbackMeter)bindable).PercentLabel.Text = $"{bindable.GetValue(PercentProperty)}{NumberFormatInfo.InvariantInfo.PercentSymbol}"
		""")]
	public partial int Percent { get; set; }
}

[AttachedBindableProperty<MediaElementState>("PlaybackState", PropertyChangedMethodName = """
	new BindableProperty.BindingPropertyChangedDelegate((bindable, _, newValue) =>
		((Label)bindable).TextColor = newValue is MediaElementState.Failed ? Colors.Red : Colors.Green)
	""")]
public static partial class GeneratedInlineCallbackPlayback;