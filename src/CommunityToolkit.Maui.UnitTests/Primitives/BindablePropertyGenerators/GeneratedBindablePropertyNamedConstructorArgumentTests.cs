using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Primitives;

public class GeneratedBindablePropertyNamedConstructorArgumentTests : BaseTest
{
	[Fact]
	public void StructInitializerWithReorderedNamedArguments_DefaultMatchesTheInitializer()
	{
		var bindable = new NamedConstructorArgumentsBindable();

		Assert.Equal(new NamedArgumentPair(First: 2, Second: 1), bindable.ReorderedPair);
		Assert.Equal(new NamedArgumentPair(First: 2, Second: 1), NamedConstructorArgumentsBindable.ReorderedPairProperty.DefaultValue);
	}

	[Fact]
	public void ReadOnlyStructInitializerWithReorderedNamedArguments_DefaultMatchesTheInitializer()
	{
		var bindable = new ReadOnlyNamedConstructorArgumentsBindable();

		Assert.Equal(new NamedArgumentPair(First: 2, Second: 1), bindable.ReorderedPair);
	}

	[Fact]
	public void ThicknessInitializerWithReorderedNamedArguments_DefaultMatchesTheInitializer()
	{
		var bindable = new NamedConstructorArgumentsBindable();

		Assert.Equal(new Thickness(left: 2, top: 1, right: 3, bottom: 4), bindable.ReorderedThickness);
	}

	[Fact]
	public void StructInitializerWithNamedArgumentSkippingAnOptionalParameter_DefaultKeepsTheSkippedParameterDefault()
	{
		var bindable = new NamedConstructorArgumentsBindable();

		Assert.Equal(new OptionalArgumentTriple(First: 1, Second: 20, Third: 3), bindable.SkippedOptionalTriple);
	}
}

public partial class ReadOnlyNamedConstructorArgumentsBindable : BindableObject
{
	[BindableProperty]
	public partial NamedArgumentPair ReorderedPair { get; private set; } = new NamedArgumentPair(Second: 1, First: 2);
}

public readonly record struct NamedArgumentPair(int First, int Second);

public readonly record struct OptionalArgumentTriple(int First, int Second = 20, int Third = 30);

public partial class NamedConstructorArgumentsBindable : BindableObject
{
	[BindableProperty]
	public partial NamedArgumentPair ReorderedPair { get; set; } = new NamedArgumentPair(Second: 1, First: 2);

	[BindableProperty]
	public partial Thickness ReorderedThickness { get; set; } = new Thickness(top: 1, left: 2, right: 3, bottom: 4);

	[BindableProperty]
	public partial OptionalArgumentTriple SkippedOptionalTriple { get; set; } = new OptionalArgumentTriple(First: 1, Third: 3);
}
