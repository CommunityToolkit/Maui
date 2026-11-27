using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators;

// A read-only property defaults to OneWayToSource like BindableProperty.CreateReadOnly and CreateAttachedReadOnly,
// (MAUI ignores a SetValue on the public field of a read-only property and logs a warning), and its private {camel}PropertyKey is the documented way to set it.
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
	public void WritableProperty_KeepsDefaultBindingModeForWritableProperties()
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

	[BindableProperty]
	public partial int Writable { get; set; }

	public void SetCountThroughKey(int value) => SetValue(countPropertyKey, value);

	public void SetCount(int value) => Count = value;
}

[AttachedBindableProperty<int>("Level", SetterAccessibility = AccessModifier.Private)]
[AttachedBindableProperty<int>("ExplicitOneWay", SetterAccessibility = AccessModifier.Private, DefaultBindingMode = BindingMode.OneWay)]
[AttachedBindableProperty<int>("Writable")]
public partial class ReadOnlyContractAttachedHost : View
{
	public static void SetLevelThroughKey(BindableObject bindable, int value) => bindable.SetValue(levelPropertyKey, value);
}