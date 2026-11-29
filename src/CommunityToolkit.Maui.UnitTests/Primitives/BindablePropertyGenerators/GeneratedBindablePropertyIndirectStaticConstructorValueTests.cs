using System.Runtime.CompilerServices;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators;

public class GeneratedBindablePropertyIndirectStaticConstructorValueTests : BaseTest
{
	[Fact]
	public void PropertyInitializedFromNestedTypeFieldThatReadsAHostFieldAssignedInStaticConstructor_ReturnsTheStaticConstructorValue()
	{
		var bindable = new IndirectReaderNestedReaderHost();

		Assert.Equal(IndirectReaderNestedReaderHost.ValueAssignedInStaticConstructor, bindable.Count);
	}

	[Fact]
	public void ClearValueOnPropertyInitializedFromNestedTypeFieldThatReadsAHostFieldAssignedInStaticConstructor_RestoresTheStaticConstructorValue()
	{
		var bindable = new IndirectReaderNestedReaderClearValueHost { Count = 99 };

		bindable.ClearValue(IndirectReaderNestedReaderClearValueHost.CountProperty);

		Assert.Equal(IndirectReaderNestedReaderClearValueHost.ValueAssignedInStaticConstructor, bindable.Count);
	}

	[Fact]
	public void PropertyInitializedFromOtherTypeFieldThatReadsAHostFieldAssignedInStaticConstructor_ReturnsTheStaticConstructorValue()
	{
		var bindable = new IndirectReaderOtherTypeReaderHost();

		Assert.Equal(IndirectReaderOtherTypeReaderHost.ValueAssignedInStaticConstructor, bindable.Count);
	}

	[Fact]
	public void ConstructingTheHost_DoesNotFreezeTheReferencedFieldAtItsPreStaticConstructorValue()
	{
		_ = new IndirectReaderReferencedFieldHost();

		Assert.Equal(IndirectReaderReferencedFieldHost.ValueAssignedInStaticConstructor, ReadReferencedField());
	}

	// A separate method keeps the JIT from initializing the nested type before the host's static constructor has run.
	[MethodImpl(MethodImplOptions.NoInlining)]
	static int ReadReferencedField() => IndirectReaderReferencedFieldHost.Defaults.Count;
}

// One host per test: each host's type initializer runs once per process, and the tests must not see each other's ordering.
public partial class IndirectReaderNestedReaderHost : BindableObject
{
	public const int ValueAssignedInStaticConstructor = 7;

	static readonly int count;

	// The generated CountProperty is a static field initializer, which C# runs before this constructor's body.
	static IndirectReaderNestedReaderHost()
	{
		count = ValueAssignedInStaticConstructor;
	}

	public static class Defaults
	{
		public static readonly int Count = count;
	}

	[BindableProperty]
	public partial int Count { get; set; } = Defaults.Count;
}

public partial class IndirectReaderNestedReaderClearValueHost : BindableObject
{
	public const int ValueAssignedInStaticConstructor = 7;

	static readonly int count;

	static IndirectReaderNestedReaderClearValueHost()
	{
		count = ValueAssignedInStaticConstructor;
	}

	public static class Defaults
	{
		public static readonly int Count = count;
	}

	[BindableProperty]
	public partial int Count { get; set; } = Defaults.Count;
}

public partial class IndirectReaderOtherTypeReaderHost : BindableObject
{
	public const int ValueAssignedInStaticConstructor = 7;

	internal static readonly int CountAssignedInStaticConstructor;

	static IndirectReaderOtherTypeReaderHost()
	{
		CountAssignedInStaticConstructor = ValueAssignedInStaticConstructor;
	}

	[BindableProperty]
	public partial int Count { get; set; } = IndirectReaderOtherTypeReaderDefaults.Count;
}

public static class IndirectReaderOtherTypeReaderDefaults
{
	public static readonly int Count = IndirectReaderOtherTypeReaderHost.CountAssignedInStaticConstructor;
}

public partial class IndirectReaderReferencedFieldHost : BindableObject
{
	public const int ValueAssignedInStaticConstructor = 7;

	static readonly int count;

	static IndirectReaderReferencedFieldHost()
	{
		count = ValueAssignedInStaticConstructor;
	}

	public static class Defaults
	{
		public static readonly int Count = count;
	}

	[BindableProperty]
	public partial int Count { get; set; } = Defaults.Count;
}
