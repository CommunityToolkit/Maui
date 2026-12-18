namespace CommunityToolkit.Maui.Sample.Views;

public partial class BindablePropertyDemoGauge : Label
{
	public const int MinimumLevel = 0;
	public const int MaximumLevel = 10;

	// Only here because the page sets Caption with a {DynamicResource}, which the XAML source generator cannot compile without the field.
	public static readonly BindableProperty CaptionProperty;

	public BindablePropertyDemoGauge()
	{
		UpdateText();
	}

	[BindableProperty(DefaultBindingMode = BindingMode.TwoWay, PropertyChangedMethodName = nameof(OnLevelChanged), CoerceValueMethodName = nameof(CoerceLevel))]
	public partial int Level { get; set; } = 5;

	[BindableProperty]
	public partial string Caption { get; set; } = string.Empty;

	[BindableProperty]
	public partial DateTime CreatedAt { get; set; } = DateTime.Now;

	[BindableProperty]
	public partial int ChangeCount { get; private set; }

	[BindableProperty]
	public partial string Summary { get; }

	static object CoerceLevel(BindableObject bindable, object value)
		=> Math.Clamp((int)value, MinimumLevel, MaximumLevel);

	static void OnLevelChanged(BindableObject bindable, object oldValue, object newValue)
	{
		var gauge = (BindablePropertyDemoGauge)bindable;
		gauge.ChangeCount++;
		gauge.UpdateText();
	}

	void UpdateText()
	{
		Text = new string('#', Level).PadRight(MaximumLevel, '.');
		SetValue(summaryPropertyKey, $"Level {Level} of {MaximumLevel}, created {CreatedAt:T}");
	}
}