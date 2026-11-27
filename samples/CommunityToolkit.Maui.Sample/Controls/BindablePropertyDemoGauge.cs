namespace CommunityToolkit.Maui.Sample.Controls;

public partial class BindablePropertyDemoGauge : Label
{
	public const int MinimumLevel = 0;
	public const int MaximumLevel = 10;

	[BindableProperty(DefaultBindingMode = BindingMode.TwoWay, PropertyChangedMethodName = nameof(OnLevelChanged), CoerceValueMethodName = nameof(CoerceLevel))]
	public partial int Level { get; set; } = 5;

	[BindableProperty]
	public partial DateTime CreatedAt { get; set; } = DateTime.Now;

	[BindableProperty]
	public partial int ChangeCount { get; private set; }

	[BindableProperty]
	public partial string Summary { get; }

	public BindablePropertyDemoGauge()
	{
		UpdateText();
	}

	static object CoerceLevel(BindableObject bindable, object value)
		=> Math.Clamp((int)value, MinimumLevel, MaximumLevel);

	static void OnLevelChanged(BindableObject bindable, object oldValue, object newValue)
	{
		var gauge = (BindablePropertyDemoGauge)bindable;
		gauge.SetValue(changeCountPropertyKey, gauge.ChangeCount + 1);
		gauge.UpdateText();
	}

	void UpdateText()
	{
		Text = new string('#', Level).PadRight(MaximumLevel, '.');
		SetValue(summaryPropertyKey, $"Level {Level} of {MaximumLevel}, created {CreatedAt:T}");
	}
}
