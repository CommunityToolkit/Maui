namespace CommunityToolkit.Maui.DeviceTests;

// Array defaults are built in static initializers and creators, which the trimmer and NativeAOT compile differently from JIT code.
[Category(TestCategory.BindablePropertyGenerators)]
public sealed class GeneratedAttachedArrayDefaultTests : CommunityToolkitHandlerTestBase
{
	[Fact]
	public void NonEmptyArrayDefault_GivesEachTargetItsOwnArray()
	{
		var firstTarget = new Label();
		var secondTarget = new Label();

		Assert.NotSame(DeviceArrayDefaultHost.GetTags(firstTarget), DeviceArrayDefaultHost.GetTags(secondTarget));
		Assert.Equal(["a"], DeviceArrayDefaultHost.GetTags(firstTarget));
	}

	[Fact]
	public void MutatingOneTargetsArrayDefault_LeavesOtherTargetsDefaultUnchanged()
	{
		var mutatedTarget = new Label();
		var untouchedTarget = new Label();

		DeviceArrayDefaultHost.GetTags(mutatedTarget)[0] = "changed";

		Assert.Equal(["a"], DeviceArrayDefaultHost.GetTags(untouchedTarget));
	}

	[Fact]
	public void ArrayDefault_ReadFromTheSameTargetTwice_ReturnsTheSameInstance()
	{
		var target = new Label();

		Assert.Same(DeviceArrayDefaultHost.GetTags(target), DeviceArrayDefaultHost.GetTags(target));
	}

	[Fact]
	public void ClearingAValue_RestoresTheArrayDefault()
	{
		var target = new Label();
		DeviceArrayDefaultHost.SetTags(target, ["set"]);

		target.ClearValue(DeviceArrayDefaultHost.TagsProperty);

		Assert.Equal(["a"], DeviceArrayDefaultHost.GetTags(target));
	}

	[Fact]
	public void ObjectTypedArrayDefault_GivesEachTargetItsOwnArray()
	{
		Assert.NotSame(DeviceArrayDefaultHost.GetBoxedTags(new Label()), DeviceArrayDefaultHost.GetBoxedTags(new Label()));
	}

	[Fact]
	public void ReadOnlyArrayDefault_GivesEachTargetItsOwnArray()
	{
		Assert.NotSame(DeviceArrayDefaultHost.GetReadOnlyTags(new Label()), DeviceArrayDefaultHost.GetReadOnlyTags(new Label()));
	}

	[Fact]
	public void ArrayDefault_WithUserCreator_UsesTheUserCreator()
	{
		Assert.Equal(["from creator"], DeviceArrayDefaultHost.GetCreatedTags(new Label()));
	}

	[Fact]
	public void ArrayDefault_StaysAvailableAsDefaultValueOfTheBindableProperty()
	{
		Assert.Equal(["a"], Assert.IsType<string[]>(DeviceArrayDefaultHost.TagsProperty.DefaultValue));
	}

	[Fact]
	public void NegativeZeroDefault_InDoubleArray_KeepsTheSignOfZero()
	{
		var elements = DeviceArrayDefaultHost.GetZeros(new Label());

		Assert.True(double.IsNegative(elements[0]));
		Assert.False(double.IsNegative(elements[1]));
	}
}

[AttachedBindableProperty<string[]>("Tags", DefaultValue = new[] { "a" })]
[AttachedBindableProperty<object[]>("BoxedTags", DefaultValue = new object[] { "a" })]
[AttachedBindableProperty<string[]>("ReadOnlyTags", DefaultValue = new[] { "a" }, SetterAccessibility = AccessModifier.Private)]
[AttachedBindableProperty<string[]>("CreatedTags", DefaultValue = new[] { "a" }, DefaultValueCreatorMethodName = nameof(CreateTags))]
[AttachedBindableProperty<double[]>("Zeros", DefaultValue = new[] { -0.0, 0.0 })]
public partial class DeviceArrayDefaultHost : View
{
	static object CreateTags(BindableObject bindable) => new[] { "from creator" };
}