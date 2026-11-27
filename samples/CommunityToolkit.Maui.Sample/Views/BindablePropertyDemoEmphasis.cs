namespace CommunityToolkit.Maui.Sample.Views;

[AttachedBindableProperty<int>("Emphasis", DefaultValue = 0, PropertyChangedMethodName = nameof(OnEmphasisChanged))]
[AttachedBindableProperty<double>("AppliedFontSize", SetterAccessibility = AccessModifier.Private)]
public static partial class BindablePropertyDemoEmphasis
{
	const double baseFontSize = 12;
	const double fontSizePerEmphasisStep = 4;

	static void OnEmphasisChanged(BindableObject bindable, object oldValue, object newValue)
	{
		var appliedFontSize = baseFontSize + ((int)newValue * fontSizePerEmphasisStep);

		if (bindable is Label label)
		{
			label.FontSize = appliedFontSize;
		}

		SetAppliedFontSize(bindable, appliedFontSize);
	}
}