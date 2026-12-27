using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators.DeclaredFields;

// Static field initializers run in textual order, so a default declared below the factory-initialized field is still unassigned when the factory runs.
// Each host is its own type because type initialization runs once per type, so one host cannot hide the result of another.
public class GeneratedBindablePropertyFactoryFieldOrderTests : BaseTest
{
	[Fact]
	public void FactoryInitializedField_WithStringDefaultDeclaredLater_DefaultsToThatValue()
	{
		var host = new FactoryHostWithLaterStringDefault();

		Assert.Equal("ab", host.Tint);
		Assert.Equal("ab", host.GetValue(FactoryHostWithLaterStringDefault.TintProperty));
	}

	[Fact]
	public void FactoryInitializedField_WithIntDefaultDeclaredLater_DefaultsToThatValue()
	{
		var host = new FactoryHostWithLaterIntDefault();

		Assert.Equal(7, host.Count);
		Assert.Equal(7, host.GetValue(FactoryHostWithLaterIntDefault.CountProperty));
	}

	[Fact]
	public void FactoryInitializedField_WithDefaultDeclaredEarlier_KeepsTheSharedDefault()
	{
		var host = new FactoryHostWithEarlierDefault();

		Assert.Equal(7, host.Count);
		Assert.Equal(7, host.GetValue(FactoryHostWithEarlierDefault.CountProperty));
		Assert.Equal(7, FactoryHostWithEarlierDefault.CountProperty.DefaultValue);
	}

	[Fact]
	public void FactoryInitializedReadOnlyField_WithDefaultDeclaredLater_DefaultsToThatValue()
	{
		var host = new FactoryReadOnlyHostWithLaterDefault();

		Assert.True(FactoryReadOnlyHostWithLaterDefault.ScoreProperty.IsReadOnly);
		Assert.Equal(5, host.Score);
		Assert.Equal(5, host.GetValue(FactoryReadOnlyHostWithLaterDefault.ScoreProperty));
	}
}

public partial class FactoryHostWithLaterStringDefault : View
{
	public static readonly BindableProperty TintProperty = CreateTintProperty();

	static readonly string defaultTint = string.Concat("a", "b");

	[BindableProperty]
	public partial string Tint { get; set; } = defaultTint;
}

public partial class FactoryHostWithLaterIntDefault : View
{
	public static readonly BindableProperty CountProperty = CreateCountProperty();

	static readonly int defaultCount = 7;

	[BindableProperty]
	public partial int Count { get; set; } = defaultCount;
}

public partial class FactoryReadOnlyHostWithLaterDefault : View
{
	public static readonly BindableProperty ScoreProperty = CreateScoreProperty();

	static readonly int defaultScore = 5;

	[BindableProperty]
	public partial int Score { get; private set; } = defaultScore;
}

public partial class FactoryHostWithEarlierDefault : View
{
#pragma warning disable SA1201, SA1202, SA1204, SA1214, SA1215 // The generated CreateCountProperty() reads defaultCount, so it must initialize first
	static readonly int defaultCount = 7;

	public static readonly BindableProperty CountProperty = CreateCountProperty();
#pragma warning restore SA1201, SA1202, SA1204, SA1214, SA1215

	[BindableProperty]
	public partial int Count { get; set; } = defaultCount;
}