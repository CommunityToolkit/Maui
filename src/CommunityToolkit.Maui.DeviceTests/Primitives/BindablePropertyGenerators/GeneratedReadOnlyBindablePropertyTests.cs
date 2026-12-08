namespace CommunityToolkit.Maui.DeviceTests;

// The generated key and default binding mode are emitted code, so running them covers the trimmed and NativeAOT output.
[Category(TestCategory.BindablePropertyGenerators)]
public sealed class GeneratedReadOnlyBindablePropertyTests : CommunityToolkitHandlerTestBase
{
	[Fact]
	public void ReadOnlyProperties_AreReadOnlyAndDefaultToOneWayToSource()
	{
		Assert.True(DeviceReadOnlyHost.CountProperty.IsReadOnly);
		Assert.Equal(BindingMode.OneWayToSource, DeviceReadOnlyHost.CountProperty.DefaultBindingMode);
		Assert.True(DeviceReadOnlyHost.TotalProperty.IsReadOnly);
		Assert.Equal(BindingMode.OneWayToSource, DeviceReadOnlyHost.TotalProperty.DefaultBindingMode);
		Assert.True(DeviceReadOnlyAttachedHost.LevelProperty.IsReadOnly);
		Assert.Equal(BindingMode.OneWayToSource, DeviceReadOnlyAttachedHost.LevelProperty.DefaultBindingMode);
		Assert.Equal(BindingMode.OneWay, DeviceReadOnlyHost.WritableProperty.DefaultBindingMode);
	}

	[Fact]
	public void ReadOnlyProperty_KeepsExplicitDefaultBindingMode()
	{
		Assert.Equal(BindingMode.OneWay, DeviceReadOnlyHost.ExplicitOneWayProperty.DefaultBindingMode);
	}

	[Fact]
	public void ReadOnlyProperty_CanBeSetThroughItsPropertyKeyButNotThroughThePublicField()
	{
		var host = new DeviceReadOnlyHost();

		host.SetValue(DeviceReadOnlyHost.CountProperty, 3);
		host.SetValue(DeviceReadOnlyHost.TotalProperty, 3);
		Assert.Equal(0, host.Count);
		Assert.Equal(0, host.Total);

		host.SetCountThroughKey(4);
		host.SetTotalThroughKey(5);
		Assert.Equal(4, host.Count);
		Assert.Equal(5, host.Total);
	}

	[Fact]
	public void ReadOnlyProperty_BoundWithDefaultMode_PushesItsValueToTheSourceAndIgnoresSourceChanges()
	{
		var host = new DeviceReadOnlyHost();
		var source = new DeviceReadOnlySource { Value = 5 };
		host.BindingContext = source;
		host.SetBinding(DeviceReadOnlyHost.CountProperty, BindingBase.Create(static (DeviceReadOnlySource source) => source.Value));

		source.Value = 9;
		Assert.Equal(0, host.Count);

		host.SetCountThroughKey(7);
		Assert.Equal(7, source.Value);
	}

	[Fact]
	public void ReadOnlyAttachedProperty_BoundWithDefaultMode_PushesItsValueToTheSource()
	{
		var host = new DeviceReadOnlyAttachedHost();
		var source = new DeviceReadOnlySource { Value = 1 };
		host.BindingContext = source;
		host.SetBinding(DeviceReadOnlyAttachedHost.LevelProperty, BindingBase.Create(static (DeviceReadOnlySource source) => source.Value));

		DeviceReadOnlyAttachedHost.SetLevelThroughKey(host, 4);

		Assert.Equal(4, source.Value);
	}
}

public class DeviceReadOnlySource : BindableObject
{
	public static readonly BindableProperty ValueProperty = BindableProperty.Create(nameof(Value), typeof(int), typeof(DeviceReadOnlySource), 0, BindingMode.TwoWay);

	public int Value
	{
		get => (int)GetValue(ValueProperty);
		set => SetValue(ValueProperty, value);
	}
}

public partial class DeviceReadOnlyHost : BindableObject
{
	[BindableProperty]
	public partial int Count { get; private set; }

	[BindableProperty(DefaultBindingMode = BindingMode.OneWay)]
	public partial int ExplicitOneWay { get; private set; }

	[BindableProperty]
	public partial int Writable { get; set; }

	[BindableProperty]
	public partial int Total { get; }

	public void SetTotalThroughKey(int value) => SetValue(totalPropertyKey, value);

	public void SetCountThroughKey(int value) => SetValue(countPropertyKey, value);
}

[AttachedBindableProperty<int>("Level", SetterAccessibility = AccessModifier.Private)]
public partial class DeviceReadOnlyAttachedHost : View
{
	public static void SetLevelThroughKey(BindableObject bindable, int value) => bindable.SetValue(levelPropertyKey, value);
}