namespace CommunityToolkit.Maui.Sample.Controls;

[AttachedBindableProperty<int>("Emphasis", DefaultValue = 1, PropertyChangedMethodName = nameof(OnEmphasisChanged))]
[AttachedBindableProperty<int>("StampedOrder", SetterAccessibility = AccessModifier.Private)]
public partial class BindablePropertyDemoEmphasis : BindableObject
{
	const double baseFontSize = 12;
	const double fontSizePerEmphasisStep = 4;

	static void OnEmphasisChanged(BindableObject bindable, object oldValue, object newValue)
	{
		var emphasis = (int)newValue;

		if (bindable is Label label)
		{
			label.FontSize = baseFontSize + (emphasis * fontSizePerEmphasisStep);
		}

		bindable.SetValue(stampedOrderPropertyKey, emphasis * 10);
	}
}
