using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators;

public class ReadOnlyPropertyContractTests : BaseTest
{
	[Fact]
	public void ReadOnlyBindableProperty_DefaultsToOneWayToSource()
	{
		Assert.Equal(BindingMode.OneWayToSource, ReadOnlyContractHost.CountProperty.DefaultBindingMode);
	}

	[Fact]
	public void ReadOnlyAttachedBindableProperty_DefaultsToOneWayToSource()
	{
		Assert.Equal(BindingMode.OneWayToSource, ReadOnlyContractAttachedHost.LevelProperty.DefaultBindingMode);
	}

	[Fact]
	public void ReadOnlyProperty_KeepsExplicitDefaultBindingMode()
	{
		Assert.Equal(BindingMode.OneWay, ReadOnlyContractHost.ExplicitOneWayProperty.DefaultBindingMode);
		Assert.Equal(BindingMode.OneWay, ReadOnlyContractAttachedHost.ExplicitOneWayProperty.DefaultBindingMode);
	}

	[Fact]
	public void ReadOnlyProperty_TreatsExplicitDefaultBindingModeAsOneWay()
	{
		Assert.Equal(BindingMode.OneWay, ReadOnlyContractHost.ExplicitDefaultProperty.DefaultBindingMode);
		Assert.Equal(BindingMode.OneWay, ReadOnlyContractAttachedHost.ExplicitDefaultProperty.DefaultBindingMode);
	}

	[Fact]
	public void WritableProperty_DefaultsToOneWay()
	{
		Assert.Equal(BindingMode.OneWay, ReadOnlyContractHost.WritableProperty.DefaultBindingMode);
		Assert.Equal(BindingMode.OneWay, ReadOnlyContractAttachedHost.WritableProperty.DefaultBindingMode);
	}

	[Fact]
	public void ReadOnlyBindableProperty_BoundWithDefaultMode_PushesItsValueToTheSource()
	{
		var host = new ReadOnlyContractHost();
		var source = new ReadOnlyContractSource { Value = 1 };
		host.BindingContext = source;
		host.SetBinding(ReadOnlyContractHost.CountProperty, new Binding(nameof(ReadOnlyContractSource.Value)));

		host.SetCount(7);

		Assert.Equal(7, source.Value);
	}

	[Fact]
	public void ReadOnlyBindableProperty_BoundWithDefaultMode_DoesNotPullTheSourceValue()
	{
		var host = new ReadOnlyContractHost();
		var source = new ReadOnlyContractSource { Value = 5 };
		host.BindingContext = source;
		host.SetBinding(ReadOnlyContractHost.CountProperty, new Binding(nameof(ReadOnlyContractSource.Value)));

		source.Value = 9;

		Assert.Equal(0, host.Count);
	}

	[Fact]
	public void ReadOnlyAttachedBindableProperty_BoundWithDefaultMode_PushesItsValueToTheSource()
	{
		var host = new ReadOnlyContractAttachedHost();
		var source = new ReadOnlyContractSource { Value = 1 };
		host.BindingContext = source;
		host.SetBinding(ReadOnlyContractAttachedHost.LevelProperty, new Binding(nameof(ReadOnlyContractSource.Value)));

		ReadOnlyContractAttachedHost.SetLevelThroughKey(host, 4);

		Assert.Equal(4, source.Value);
	}

	[Fact]
	public void ReadOnlyAttachedBindableProperty_IsReadOnly()
	{
		Assert.True(ReadOnlyContractAttachedHost.LevelProperty.IsReadOnly);
	}

	[Fact]
	public void GetOnlyBindableProperty_IsReadOnlyAndDefaultsToOneWayToSource()
	{
		Assert.True(ReadOnlyContractHost.TotalProperty.IsReadOnly);
		Assert.Equal(BindingMode.OneWayToSource, ReadOnlyContractHost.TotalProperty.DefaultBindingMode);
	}

	[Fact]
	public void GetOnlyBindableProperty_CanBeSetThroughItsPropertyKey()
	{
		var host = new ReadOnlyContractHost();

		host.SetTotalThroughKey(5);

		Assert.Equal(5, host.Total);
		Assert.Equal(5, host.GetValue(ReadOnlyContractHost.TotalProperty));
	}

	[Fact]
	public void GetOnlyBindableProperty_IgnoresSetValueFromOutsideThroughThePublicField()
	{
		var host = new ReadOnlyContractHost();

		host.SetValue(ReadOnlyContractHost.TotalProperty, 3);

		Assert.Equal(0, host.Total);
	}

	[Fact]
	public void ReadOnlyBindableProperty_IsReadOnly()
	{
		Assert.True(ReadOnlyContractHost.CountProperty.IsReadOnly);
	}

	[Fact]
	public void ReadOnlyBindableProperty_CanBeSetThroughItsPropertyKey()
	{
		var host = new ReadOnlyContractHost();

		host.SetCountThroughKey(3);

		Assert.Equal(3, host.Count);
		Assert.Equal(3, host.GetValue(ReadOnlyContractHost.CountProperty));
	}

	// MAUI only logs a warning for SetValue on a read-only property's public field instead of throwing.
	[Fact]
	public void ReadOnlyBindableProperty_IgnoresSetValueFromOutsideThroughThePublicField()
	{
		var host = new ReadOnlyContractHost();

		host.SetValue(ReadOnlyContractHost.CountProperty, 3);

		Assert.Equal(0, host.Count);
	}

	[Fact]
	public void ReadOnlyAttachedBindableProperty_IgnoresSetValueFromOutsideThroughThePublicField()
	{
		var host = new ReadOnlyContractAttachedHost();

		host.SetValue(ReadOnlyContractAttachedHost.LevelProperty, 3);

		Assert.Equal(0, ReadOnlyContractAttachedHost.GetLevel(host));
	}
}

public class ReadOnlyContractSource : BindableObject
{
	public static readonly BindableProperty ValueProperty = BindableProperty.Create(nameof(Value), typeof(int), typeof(ReadOnlyContractSource), 0, BindingMode.TwoWay);

	public int Value
	{
		get => (int)GetValue(ValueProperty);
		set => SetValue(ValueProperty, value);
	}
}

public partial class ReadOnlyContractHost : BindableObject
{
	[BindableProperty]
	public partial int Count { get; private set; }

	[BindableProperty(DefaultBindingMode = BindingMode.OneWay)]
	public partial int ExplicitOneWay { get; private set; }

	[BindableProperty(DefaultBindingMode = BindingMode.Default)]
	public partial int ExplicitDefault { get; private set; }

	[BindableProperty]
	public partial int Writable { get; set; }

	[BindableProperty]
	public partial int Total { get; }

	public void SetTotalThroughKey(int value) => SetValue(totalPropertyKey, value);

	public void SetCountThroughKey(int value) => SetValue(countPropertyKey, value);

	public void SetCount(int value) => Count = value;
}

[AttachedBindableProperty<int>("Level", SetterAccessibility = AccessModifier.Private)]
[AttachedBindableProperty<int>("ExplicitOneWay", SetterAccessibility = AccessModifier.Private, DefaultBindingMode = BindingMode.OneWay)]
[AttachedBindableProperty<int>("ExplicitDefault", SetterAccessibility = AccessModifier.Private, DefaultBindingMode = BindingMode.Default)]
[AttachedBindableProperty<int>("Writable")]
public partial class ReadOnlyContractAttachedHost : View
{
	public static void SetLevelThroughKey(BindableObject bindable, int value) => bindable.SetValue(levelPropertyKey, value);
}