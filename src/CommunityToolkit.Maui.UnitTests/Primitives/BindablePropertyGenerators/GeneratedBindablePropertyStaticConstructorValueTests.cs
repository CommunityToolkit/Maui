using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Primitives;

public class GeneratedBindablePropertyStaticConstructorValueTests : BaseTest
{
	[Fact]
	public void StringPropertyInitializedFromFieldAssignedInStaticConstructor_ReturnsTheStaticConstructorValue()
	{
		var bindable = new StaticConstructorAssignedFieldsBindable();

		Assert.Equal(StaticConstructorAssignedFieldsBindable.TitleAssignedInStaticConstructor, bindable.Title);
	}

	[Fact]
	public void StringPropertyInitializedFromTypeQualifiedFieldAssignedInStaticConstructor_ReturnsTheStaticConstructorValue()
	{
		var bindable = new StaticConstructorAssignedFieldsBindable();

		Assert.Equal(StaticConstructorAssignedFieldsBindable.TitleAssignedInStaticConstructor, bindable.QualifiedTitle);
	}

	[Fact]
	public void ReadOnlyStringPropertyInitializedFromFieldAssignedInStaticConstructor_ReturnsTheStaticConstructorValue()
	{
		var bindable = new StaticConstructorAssignedFieldsBindable();

		Assert.Equal(StaticConstructorAssignedFieldsBindable.TitleAssignedInStaticConstructor, bindable.ReadOnlyTitle);
	}

	[Fact]
	public void ClearValueOnPropertyInitializedFromStaticConstructorField_RestoresTheStaticConstructorValue()
	{
		var bindable = new StaticConstructorAssignedFieldsBindable { Title = "changed" };

		bindable.ClearValue(StaticConstructorAssignedFieldsBindable.TitleProperty);

		Assert.Equal(StaticConstructorAssignedFieldsBindable.TitleAssignedInStaticConstructor, bindable.Title);
	}

	[Fact]
	public void StringPropertyInitializedFromFieldWithInitializerThatTheStaticConstructorNeverAssigns_ReturnsTheInitializerValue()
	{
		var bindable = new StaticConstructorAssignedFieldsBindable();

		Assert.Equal("untouched value", bindable.Untouched);
	}

	[Fact]
	public void StringPropertyInitializedFromFieldWithInitializerThatTheStaticConstructorReassigns_ReturnsTheStaticConstructorValue()
	{
		var bindable = new StaticConstructorAssignedFieldsBindable();

		Assert.Equal(StaticConstructorAssignedFieldsBindable.TitleAssignedInStaticConstructor, bindable.Reassigned);
	}

	[Fact]
	public void ClearValueOnPropertyInitializedFromReassignedField_RestoresTheStaticConstructorValue()
	{
		var bindable = new StaticConstructorAssignedFieldsBindable { Reassigned = "changed" };

		bindable.ClearValue(StaticConstructorAssignedFieldsBindable.ReassignedProperty);

		Assert.Equal(StaticConstructorAssignedFieldsBindable.TitleAssignedInStaticConstructor, bindable.Reassigned);
	}

	[Fact]
	public void ThicknessPropertyInitializedFromFieldAssignedInStaticConstructor_ReturnsTheStaticConstructorValue()
	{
		var bindable = new StaticConstructorAssignedFieldsBindable();

		Assert.Equal(new Thickness(StaticConstructorAssignedFieldsBindable.InsetAssignedInStaticConstructor), bindable.Inset);
	}
}

public partial class StaticConstructorAssignedFieldsBindable : BindableObject
{
	public const string TitleAssignedInStaticConstructor = "set in static constructor";
	public const double InsetAssignedInStaticConstructor = 4;

	static readonly string title;
	static readonly Thickness inset;
	static readonly string untouched = "untouched value";
	static readonly string reassigned = "before";

	// The generated BindableProperty fields are static field initializers, which C# runs before this constructor's body.
	static StaticConstructorAssignedFieldsBindable()
	{
		title = TitleAssignedInStaticConstructor;
		inset = new Thickness(InsetAssignedInStaticConstructor);
		reassigned = TitleAssignedInStaticConstructor;
	}

	[BindableProperty]
	public partial string Title { get; set; } = title;

	[BindableProperty]
	public partial string QualifiedTitle { get; set; } = StaticConstructorAssignedFieldsBindable.title;

	[BindableProperty]
	public partial string ReadOnlyTitle { get; private set; } = title;

	[BindableProperty]
	public partial string Untouched { get; set; } = untouched;

	[BindableProperty]
	public partial string Reassigned { get; set; } = reassigned;

	[BindableProperty]
	public partial Thickness Inset { get; set; } = inset;
}