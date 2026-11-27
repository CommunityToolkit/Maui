using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators;

public class GeneratedBindablePropertyNamedConstructorArgumentTests : BaseTest
{
	[Fact]
	public void StructInitializerWithReorderedNamedArguments_DefaultMatchesTheInitializer()
	{
		var bindable = new ReorderedPairBindable();

		Assert.Equal(new NamedArgumentPair(First: 2, Second: 1), bindable.ReorderedPair);
		Assert.Equal(new NamedArgumentPair(First: 2, Second: 1), ReorderedPairBindable.ReorderedPairProperty.DefaultValue);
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
		var bindable = new ReorderedThicknessBindable();

		Assert.Equal(new Thickness(left: 2, top: 1, right: 3, bottom: 4), bindable.ReorderedThickness);
	}

	[Fact]
	public void StructInitializerWithNamedArgumentSkippingAnOptionalParameter_DefaultKeepsTheSkippedParameterDefault()
	{
		var bindable = new SkippedOptionalTripleBindable();

		Assert.Equal(new OptionalArgumentTriple(First: 1, Second: 20, Third: 3), bindable.SkippedOptionalTriple);
	}

	[Fact]
	public void StructInitializerWithAnInArgument_DefaultComesFromTheInConstructor()
	{
		var bindable = new InArgumentBindable();

		Assert.Equal(new InArgumentPair(10, 2), bindable.Created);
		Assert.Equal(new InArgumentPair(10, 2), InArgumentBindable.CreatedProperty.DefaultValue);
	}
}

public readonly record struct InArgumentPair(int First, int Second)
{
	public InArgumentPair(in int first, int second) : this(first * 10, second)
	{
	}
}

public partial class InArgumentBindable : BindableObject
{
	static readonly int seed = 1;

	[BindableProperty]
	public partial InArgumentPair Created { get; set; } = new InArgumentPair(in seed, 2);
}

public partial class ReadOnlyNamedConstructorArgumentsBindable : BindableObject
{
	[BindableProperty]
	public partial NamedArgumentPair ReorderedPair { get; private set; } = new NamedArgumentPair(Second: 1, First: 2);
}

public readonly record struct NamedArgumentPair(int First, int Second);

public readonly record struct OptionalArgumentTriple(int First, int Second = 20, int Third = 30);

public partial class ReorderedPairBindable : BindableObject
{
	[BindableProperty]
	public partial NamedArgumentPair ReorderedPair { get; set; } = new NamedArgumentPair(Second: 1, First: 2);
}

public partial class ReorderedThicknessBindable : BindableObject
{
	[BindableProperty]
	public partial Thickness ReorderedThickness { get; set; } = new Thickness(top: 1, left: 2, right: 3, bottom: 4);
}

public partial class SkippedOptionalTripleBindable : BindableObject
{
	[BindableProperty]
	public partial OptionalArgumentTriple SkippedOptionalTriple { get; set; } = new OptionalArgumentTriple(First: 1, Third: 3);
}