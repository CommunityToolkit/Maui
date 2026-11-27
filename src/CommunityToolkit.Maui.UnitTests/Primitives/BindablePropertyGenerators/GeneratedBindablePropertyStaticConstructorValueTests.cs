using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Primitives;

public class GeneratedBindablePropertyStaticConstructorValueTests : BaseTest
{
	const string titleAssignedInStaticConstructor = "set in static constructor";
	const double insetAssignedInStaticConstructor = 4;

	[Fact]
	public void StringPropertyInitializedFromFieldAssignedInStaticConstructor_ReturnsTheStaticConstructorValue()
	{
		var bindable = new StaticConstructorTitleBindable();

		Assert.Equal(titleAssignedInStaticConstructor, bindable.Title);
	}

	[Fact]
	public void StringPropertyInitializedFromTypeQualifiedFieldAssignedInStaticConstructor_ReturnsTheStaticConstructorValue()
	{
		var bindable = new StaticConstructorQualifiedTitleBindable();

		Assert.Equal(titleAssignedInStaticConstructor, bindable.QualifiedTitle);
	}

	[Fact]
	public void ReadOnlyStringPropertyInitializedFromFieldAssignedInStaticConstructor_ReturnsTheStaticConstructorValue()
	{
		var bindable = new StaticConstructorReadOnlyTitleBindable();

		Assert.Equal(titleAssignedInStaticConstructor, bindable.ReadOnlyTitle);
	}

	[Fact]
	public void ClearValueOnPropertyInitializedFromStaticConstructorField_RestoresTheStaticConstructorValue()
	{
		var bindable = new StaticConstructorTitleBindable { Title = "changed" };

		bindable.ClearValue(StaticConstructorTitleBindable.TitleProperty);

		Assert.Equal(titleAssignedInStaticConstructor, bindable.Title);
	}

	[Fact]
	public void StringPropertyInitializedFromFieldWithInitializerThatTheStaticConstructorNeverAssigns_ReturnsTheInitializerValue()
	{
		var bindable = new StaticConstructorUntouchedBindable();

		Assert.Equal("untouched value", bindable.Untouched);
	}

	[Fact]
	public void StringPropertyInitializedFromFieldWithInitializerThatTheStaticConstructorReassigns_ReturnsTheStaticConstructorValue()
	{
		var bindable = new StaticConstructorReassignedBindable();

		Assert.Equal(titleAssignedInStaticConstructor, bindable.Reassigned);
	}

	[Fact]
	public void ClearValueOnPropertyInitializedFromReassignedField_RestoresTheStaticConstructorValue()
	{
		var bindable = new StaticConstructorReassignedBindable { Reassigned = "changed" };

		bindable.ClearValue(StaticConstructorReassignedBindable.ReassignedProperty);

		Assert.Equal(titleAssignedInStaticConstructor, bindable.Reassigned);
	}

	[Fact]
	public void ThicknessPropertyInitializedFromFieldAssignedInStaticConstructor_ReturnsTheStaticConstructorValue()
	{
		var bindable = new StaticConstructorInsetBindable();

		Assert.Equal(new Thickness(insetAssignedInStaticConstructor), bindable.Inset);
	}
}

// One host per property: a failing static constructor throws a TypeInitializationException for every test that shares the host.
public partial class StaticConstructorTitleBindable : BindableObject
{
	static readonly string title;

	// The generated BindableProperty fields are static field initializers, which C# runs before this constructor's body.
	static StaticConstructorTitleBindable()
	{
		title = "set in static constructor";
	}

	[BindableProperty]
	public partial string Title { get; set; } = title;
}

public partial class StaticConstructorQualifiedTitleBindable : BindableObject
{
	static readonly string title;

	static StaticConstructorQualifiedTitleBindable()
	{
		title = "set in static constructor";
	}

	[BindableProperty]
	public partial string QualifiedTitle { get; set; } = StaticConstructorQualifiedTitleBindable.title;
}

public partial class StaticConstructorReadOnlyTitleBindable : BindableObject
{
	static readonly string title;

	static StaticConstructorReadOnlyTitleBindable()
	{
		title = "set in static constructor";
	}

	[BindableProperty]
	public partial string ReadOnlyTitle { get; private set; } = title;
}

public partial class StaticConstructorUntouchedBindable : BindableObject
{
	static readonly string untouched = "untouched value";
	static readonly string unrelated;

	static StaticConstructorUntouchedBindable()
	{
		unrelated = "assigned";
	}

	[BindableProperty]
	public partial string Untouched { get; set; } = untouched;
}

public partial class StaticConstructorReassignedBindable : BindableObject
{
	static readonly string reassigned = "before";

	static StaticConstructorReassignedBindable()
	{
		reassigned = "set in static constructor";
	}

	[BindableProperty]
	public partial string Reassigned { get; set; } = reassigned;
}

public partial class StaticConstructorInsetBindable : BindableObject
{
	static readonly Thickness inset;

	static StaticConstructorInsetBindable()
	{
		inset = new Thickness(4);
	}

	[BindableProperty]
	public partial Thickness Inset { get; set; } = inset;
}