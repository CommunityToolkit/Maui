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

	// The generated BindableProperty fields are static field initializers, which C# runs before this constructor's body.
	static StaticConstructorAssignedFieldsBindable()
	{
		title = TitleAssignedInStaticConstructor;
		inset = new Thickness(InsetAssignedInStaticConstructor);
	}

	[BindableProperty]
	public partial string Title { get; set; } = title;

	[BindableProperty]
	public partial string QualifiedTitle { get; set; } = StaticConstructorAssignedFieldsBindable.title;

	[BindableProperty]
	public partial string ReadOnlyTitle { get; private set; } = title;

	[BindableProperty]
	public partial Thickness Inset { get; set; } = inset;
}
