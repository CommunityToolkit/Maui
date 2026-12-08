using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class ReferencedCompilationFieldTests
{
	const string librarySource =
		/* language=C#-test */
		//lang=csharp
		"""
		namespace Lib;

		public static class Shared
		{
			public static readonly int Count = 3;
		}
		""";

	const string hostWithStaticConstructorSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace TestNamespace;

		public partial class Host : View
		{
			static Host()
			{
			}

			[BindableProperty]
			public partial int Count { get; set; } = Lib.Shared.Count;
		}
		""";

	const string hostWithFactoryFieldSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace TestNamespace;

		public partial class Host : View
		{
			public static readonly BindableProperty CountProperty = CreateCountProperty();

			[BindableProperty]
			public partial int Count { get; set; } = Lib.Shared.Count;
		}
		""";

	public static TheoryData<string, string> Rows { get; } = CreateRows();

	[Theory]
	[MemberData(nameof(Rows))]
	public void FieldFromCompilationReference_KeepsSharedDefaultWithoutCrashing(string cultureName, string hostSource)
	{
		var libraryCompilation = CSharpCompilation.Create(
			"Lib",
			[CSharpSyntaxTree.ParseText(librarySource, cancellationToken: TestContext.Current.CancellationToken)],
			GeneratorCultureTests.GetReferences(),
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
		IReadOnlyList<MetadataReference> references = [libraryCompilation.ToMetadataReference()];

		var result = GeneratedCodeCompilation.Run(hostSource, cultureName, TestContext.Current.CancellationToken, references);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "CS8785" or "AD0001");
		var generated = result.Sources.Single(pair => pair.Key.EndsWith("TestNamespace.Host.g.cs", StringComparison.Ordinal)).Value;
		Assert.Contains("global::Lib.Shared.Count", generated, StringComparison.Ordinal);
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error);
	}

	static TheoryData<string, string> CreateRows()
	{
		var rows = new TheoryData<string, string>();
		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			rows.Add(cultureName, hostWithStaticConstructorSource);
			rows.Add(cultureName, hostWithFactoryFieldSource);
		}

		return rows;
	}
}