namespace CommunityToolkit.Maui.Sample.Views;

[AttachedBindableProperty<int>("Emphasis", DefaultValue = 0, PropertyChangedMethodName = nameof(OnEmphasisChanged))]
[AttachedBindableProperty<double>("AppliedFontSize", SetterAccessibility = AccessModifier.Private)]
public static partial class BindablePropertyDemoEmphasis
{
	// The XAML source generator cannot see members that another generator writes, and this class is used from XAML in the same project.
	// Declaring the property fields and getters lets the generator fill them in. A class used from another project needs none of this.
	public static readonly BindableProperty EmphasisProperty;
	public static readonly BindableProperty AppliedFontSizeProperty;

	const double baseFontSize = 12;
	const double fontSizePerEmphasisStep = 4;

	public static partial int GetEmphasis(BindableObject bindable);
	public static partial double GetAppliedFontSize(BindableObject bindable);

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