using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators;

public class GeneratedAttachedDefaultsTests : BaseTest
{
	[Fact]
	public void NegativeZeroDefault_OnDoubleProperty_KeepsTheSignOfZero()
	{
		var host = new NegativeZeroDoubleHost();

		var defaultValue = Assert.IsType<double>(NegativeZeroDoubleHost.ZeroProperty.DefaultValue);

		Assert.True(double.IsNegative(defaultValue));
		Assert.True(double.IsNegative(NegativeZeroDoubleHost.GetZero(host)));
	}

	[Fact]
	public void NegativeZeroDefault_OnObjectProperty_IsABoxedNegativeZeroDouble()
	{
		var host = new NegativeZeroObjectHost();

		var defaultValue = Assert.IsType<double>(NegativeZeroObjectHost.GetZero(host));

		Assert.True(double.IsNegative(defaultValue));
	}

	[Fact]
	public void NegativeZeroDefault_OnFloatProperty_KeepsTheSignOfZero()
	{
		var host = new NegativeZeroFloatHost();

		Assert.True(float.IsNegative(NegativeZeroFloatHost.GetZero(host)));
	}

	[Fact]
	public void NegativeZeroDefault_InDoubleArray_KeepsTheSignOfZero()
	{
		var host = new NegativeZeroArrayHost();

		var elements = NegativeZeroArrayHost.GetZeros(host);

		Assert.True(double.IsNegative(elements[0]));
		Assert.False(double.IsNegative(elements[1]));
	}

	[Fact]
	public void PositiveZeroDefault_StaysPositiveZero()
	{
		var host = new PositiveZeroHost();

		Assert.False(double.IsNegative(PositiveZeroHost.GetZero(host)));
	}

	[Fact]
	public void NonEmptyArrayDefault_GivesEachTargetItsOwnArray()
	{
		var firstTarget = new Label();
		var secondTarget = new Label();

		Assert.NotSame(ArrayDefaultHost.GetTags(firstTarget), ArrayDefaultHost.GetTags(secondTarget));
		Assert.Equal(["a"], ArrayDefaultHost.GetTags(firstTarget));
	}

	[Fact]
	public void NonEmptyArrayDefault_StillExposesTheValueOnTheBindableProperty()
	{
		var defaultValue = Assert.IsType<string[]>(ArrayDefaultHost.TagsProperty.DefaultValue);

		Assert.Equal(["a"], defaultValue);
	}

	[Fact]
	public void MutatingOneTargetsArrayDefault_LeavesOtherTargetsDefaultUnchanged()
	{
		var mutatedTarget = new Label();
		var untouchedTarget = new Label();

		ArrayDefaultHost.GetTags(mutatedTarget)[0] = "changed";

		Assert.Equal(["a"], ArrayDefaultHost.GetTags(untouchedTarget));
	}

	[Fact]
	public void ArrayDefault_ReadFromTheSameTargetTwice_ReturnsTheSameInstance()
	{
		var target = new Label();

		Assert.Same(ArrayDefaultHost.GetTags(target), ArrayDefaultHost.GetTags(target));
	}

	[Fact]
	public void ClearingAValue_RestoresTheArrayDefault()
	{
		var target = new Label();
		ArrayDefaultHost.SetTags(target, ["set"]);

		target.ClearValue(ArrayDefaultHost.TagsProperty);

		Assert.Equal(["a"], ArrayDefaultHost.GetTags(target));
	}

	[Fact]
	public void ObjectTypedArrayDefault_GivesEachTargetItsOwnArray()
	{
		var firstTarget = new Label();
		var secondTarget = new Label();

		Assert.NotSame(ArrayDefaultHost.GetBoxedTags(firstTarget), ArrayDefaultHost.GetBoxedTags(secondTarget));
	}

	[Fact]
	public void ReadOnlyArrayDefault_GivesEachTargetItsOwnArray()
	{
		var firstTarget = new Label();
		var secondTarget = new Label();

		Assert.NotSame(ArrayDefaultHost.GetReadOnlyTags(firstTarget), ArrayDefaultHost.GetReadOnlyTags(secondTarget));
	}

	[Fact]
	public void ArrayDefault_WithUserCreator_UsesTheUserCreator()
	{
		var target = new Label();

		Assert.Equal(["from creator"], ArrayDefaultHost.GetCreatedTags(target));
	}

	[Fact]
	public void EmptyArrayDefault_StaysAvailableAsDefaultValue()
	{
		Assert.Empty(Assert.IsType<string[]>(ArrayDefaultHost.EmptyTagsProperty.DefaultValue));
	}

	[Fact]
	public void NullableValueTypeProperty_DefaultsToNull_AndStoresNullAndValues()
	{
		var target = new Label();

		Assert.Null(NullableValueHost.GetNullableViaFlag(target));
		NullableValueHost.SetNullableViaFlag(target, 5);
		Assert.Equal(5, NullableValueHost.GetNullableViaFlag(target));
		NullableValueHost.SetNullableViaFlag(target, null);
		Assert.Null(NullableValueHost.GetNullableViaFlag(target));
	}

	[Fact]
	public void NullableTypeArgument_DefaultsToNull_AndStoresNull()
	{
		var target = new Label();

		Assert.Null(NullableValueHost.GetNullableViaType(target));
		NullableValueHost.SetNullableViaType(target, 7);
		Assert.Equal(7, NullableValueHost.GetNullableViaType(target));
		NullableValueHost.SetNullableViaType(target, null);
		Assert.Null(NullableValueHost.GetNullableViaType(target));
	}

	[Fact]
	public void NullableValueTypeProperty_WithExplicitDefault_UsesIt()
	{
		var target = new Label();

		Assert.Equal(3, NullableValueHost.GetNullableWithDefault(target));
		NullableValueHost.SetNullableWithDefault(target, null);
		Assert.Null(NullableValueHost.GetNullableWithDefault(target));
	}

	[Fact]
	public void NonNullableValueTypeProperty_StillDefaultsToZero()
	{
		var target = new Label();

		Assert.Equal(0, NullableValueHost.GetPlain(target));
	}

	[Fact]
	public void GeneratedGetter_WithNullBindable_ThrowsArgumentNullException()
	{
		Assert.Throws<ArgumentNullException>("bindable", () => NullableValueHost.GetPlain(null!));
	}

	[Fact]
	public void GeneratedSetter_WithNullBindable_ThrowsArgumentNullException()
	{
		Assert.Throws<ArgumentNullException>("bindable", () => NullableValueHost.SetPlain(null!, 1));
	}

	[Fact]
	public void GeneratedReadOnlyGetter_WithNullBindable_ThrowsArgumentNullException()
	{
		Assert.Throws<ArgumentNullException>("bindable", () => ArrayDefaultHost.GetReadOnlyTags(null!));
	}
}

[AttachedBindableProperty<double>("Zero", DefaultValue = -0.0)]
public partial class NegativeZeroDoubleHost : View
{
}

[AttachedBindableProperty<object>("Zero", DefaultValue = -0.0)]
public partial class NegativeZeroObjectHost : View
{
}

[AttachedBindableProperty<float>("Zero", DefaultValue = -0f)]
public partial class NegativeZeroFloatHost : View
{
}

[AttachedBindableProperty<double[]>("Zeros", DefaultValue = new[] { -0.0, 0.0 })]
public partial class NegativeZeroArrayHost : View
{
}

[AttachedBindableProperty<double>("Zero", DefaultValue = 0.0)]
public partial class PositiveZeroHost : View
{
}

[AttachedBindableProperty<string[]>("Tags", DefaultValue = new[] { "a" })]
[AttachedBindableProperty<object[]>("BoxedTags", DefaultValue = new object[] { "a" })]
[AttachedBindableProperty<string[]>("ReadOnlyTags", DefaultValue = new[] { "a" }, SetterAccessibility = AccessModifier.Private)]
[AttachedBindableProperty<string[]>("CreatedTags", DefaultValue = new[] { "a" }, DefaultValueCreatorMethodName = nameof(CreateTags))]
[AttachedBindableProperty<string[]>("EmptyTags", DefaultValue = new string[0])]
public partial class ArrayDefaultHost : View
{
	static object CreateTags(BindableObject bindable) => new[] { "from creator" };
}

#pragma warning disable CS8714
[AttachedBindableProperty<int>("NullableViaFlag", IsNullable = true)]
[AttachedBindableProperty<int>("NullableWithDefault", IsNullable = true, DefaultValue = 3)]
[AttachedBindableProperty<int?>("NullableViaType")]
[AttachedBindableProperty<int>("Plain")]
public partial class NullableValueHost : View
{
}
#pragma warning restore CS8714