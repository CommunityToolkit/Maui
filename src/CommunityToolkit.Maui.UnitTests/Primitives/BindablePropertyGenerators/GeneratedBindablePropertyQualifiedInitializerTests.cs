using System.Collections.Immutable;
using Xunit;
using Gfx = Microsoft.Maui.Graphics;

namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators;

// The unqualified spelling of each field is the control: it already becomes the shared DefaultValue, so a qualified spelling of the same field must too.
public class GeneratedBindablePropertyQualifiedInitializerTests : BaseTest
{
	[Fact]
	public void GlobalQualifiedStaticReadonlyField_BecomesTheSharedDefaultValue()
	{
		var host = new QualifiedInitializerHost();

		Assert.Equal(Colors.Red, QualifiedInitializerHost.UnqualifiedTintProperty.DefaultValue);
		Assert.Equal(Colors.Red, QualifiedInitializerHost.GlobalQualifiedTintProperty.DefaultValue);
		Assert.Equal(TimeSpan.MaxValue, (TimeSpan)QualifiedInitializerHost.GlobalQualifiedDurationProperty.DefaultValue);
		Assert.Equal(Colors.Red, host.GlobalQualifiedTint);
		Assert.Equal(TimeSpan.MaxValue, host.GlobalQualifiedDuration);
	}

	[Fact]
	public void NamespaceAliasQualifiedStaticReadonlyField_BecomesTheSharedDefaultValue()
	{
		var host = new QualifiedInitializerHost();

		Assert.Equal(Colors.Red, QualifiedInitializerHost.AliasQualifiedTintProperty.DefaultValue);
		Assert.Equal(Colors.Red, host.AliasQualifiedTint);
	}

	[Fact]
	public void StaticReadonlyFieldOfAConstructedGenericType_BecomesTheSharedDefaultValue()
	{
		var host = new QualifiedInitializerHost();

		Assert.Equal(7, (int)QualifiedInitializerHost.UnqualifiedCountProperty.DefaultValue);
		Assert.Equal(7, (int)QualifiedInitializerHost.GenericReceiverCountProperty.DefaultValue);
		Assert.Equal(7, host.GenericReceiverCount);
	}

	[Fact]
	public void ImmutableArrayEmpty_BecomesTheSharedDefaultValueInsteadOfADefaultArray()
	{
		var host = new QualifiedInitializerHost();

		var defaultValue = (ImmutableArray<string>)QualifiedInitializerHost.NamesProperty.DefaultValue;

		Assert.False(defaultValue.IsDefault);
		Assert.Equal(ImmutableArray<string>.Empty, defaultValue);
		Assert.Equal(ImmutableArray<string>.Empty, host.Names);
	}
}

static class SevenHolder
{
	public static readonly int Seven = 7;
}

static class GenericSevenHolder<T>
{
	public static readonly int Seven = 7;
}

public partial class QualifiedInitializerHost : BindableObject
{
	[BindableProperty]
	public partial Color UnqualifiedTint { get; set; } = Colors.Red;

	[BindableProperty]
	public partial Color GlobalQualifiedTint { get; set; } = global::Microsoft.Maui.Graphics.Colors.Red;

	[BindableProperty]
	public partial TimeSpan GlobalQualifiedDuration { get; set; } = global::System.TimeSpan.MaxValue;

	[BindableProperty]
	public partial Color AliasQualifiedTint { get; set; } = Gfx::Colors.Red;

	[BindableProperty]
	public partial int UnqualifiedCount { get; set; } = SevenHolder.Seven;

	[BindableProperty]
	public partial int GenericReceiverCount { get; set; } = GenericSevenHolder<int>.Seven;

	[BindableProperty]
	public partial ImmutableArray<string> Names { get; set; } = ImmutableArray<string>.Empty;
}