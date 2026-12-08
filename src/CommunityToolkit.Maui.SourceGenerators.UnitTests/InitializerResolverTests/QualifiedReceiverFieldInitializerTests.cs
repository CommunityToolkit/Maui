using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class QualifiedReceiverFieldInitializerTests
{
	const string externAliasLibrarySource =
		/* language=C#-test */
		//lang=csharp
		"""
		namespace Lib;

		public static class Shared
		{
			public static readonly int Count = 3;
		}
		""";

	public static TheoryData<string, string, string, string> QualifiedReceivers => new()
	{
		{ "global-qualified static readonly field of a type", "global::Microsoft.Maui.Graphics.Colors.Red", "Microsoft.Maui.Graphics.Color", "global::Microsoft.Maui.Graphics.Colors.Red" },
		{ "global-qualified static readonly field of TimeSpan", "global::System.TimeSpan.MaxValue", "System.TimeSpan", "global::System.TimeSpan.MaxValue" },
		{ "namespace-alias-qualified static readonly field", "Gfx::Colors.Red", "Microsoft.Maui.Graphics.Color", "global::Microsoft.Maui.Graphics.Colors.Red" },
		{ "static readonly field of a constructed generic type", "GenericSevenHolder<int>.Seven", "int", "global::TestNamespace.GenericSevenHolder<int>.Seven" },
		{ "static readonly field of a generic framework type", "ImmutableArray<string>.Empty", "System.Collections.Immutable.ImmutableArray<string>", "global::System.Collections.Immutable.ImmutableArray<string>.Empty" },
	};

	[Theory]
	[CultureMemberData(nameof(QualifiedReceivers))]
	public void QualifiedOrGenericReceiver_KeepsTheSharedDefaultValue(string cultureName, string _, string initializer, string propertyType, string expectedDefaultValue)
	{
		var source = CreateSource(initializer, propertyType);

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		AssertNoCrashOrError(result);
		var createCall = FindCreateCall(result.GetSource("TestNamespace.Host.g.cs"));
		var arguments = createCall.ArgumentList.Arguments;
		Assert.Equal(expectedDefaultValue, arguments[GeneratedCreateCallLookup.DefaultValueArgumentIndex].Expression.ToString());
		Assert.True(arguments[GeneratedCreateCallLookup.DefaultValueCreatorArgumentIndex].Expression.IsKind(SyntaxKind.NullLiteralExpression), createCall.ToString());
	}

	[Theory]
	[CultureMemberData(nameof(ExternAliasRows))]
	public void ExternAliasReceiver_StaysOnTheCreatorPathAndCompiles(string cultureName, string source)
	{
		var libraryCompilation = CSharpCompilation.Create(
			"Lib",
			[CSharpSyntaxTree.ParseText(externAliasLibrarySource, cancellationToken: TestContext.Current.CancellationToken)],
			GeneratorCultureTests.GetReferences(),
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
		IReadOnlyList<MetadataReference> references = [libraryCompilation.ToMetadataReference(aliases: ["Ext"])];

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, references);

		AssertNoCrashOrError(result);
		AssertStaysOnCreatorPath(result);
	}

	[Theory]
	[CultureMemberData(nameof(FileLocalRows))]
	public void FileLocalTypeArgument_StaysOnTheCreatorPathAndCompiles(string cultureName, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		AssertNoCrashOrError(result);
		AssertStaysOnCreatorPath(result);
	}

	public static TheoryData<string> ExternAliasRows => new()
	{
		{
			/* language=C#-test */
			//lang=csharp
			"""
			extern alias Ext;
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace TestNamespace;

			public partial class Host : View
			{
				[BindableProperty]
				public partial int Value { get; set; } = Ext::Lib.Shared.Count;
			}
			"""
		},
	};

	public static TheoryData<string> FileLocalRows => new()
	{
		{
			/* language=C#-test */
			//lang=csharp
			"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace TestNamespace;

			file class FileLocalThing;

			file static class Holder<T>
			{
				public static readonly int Seven = 7;
			}

			public partial class Host : View
			{
				[BindableProperty]
				public partial int Value { get; set; } = Holder<FileLocalThing>.Seven;
			}
			"""
		},
	};

	static string CreateSource(string initializer, string propertyType) =>
		$$"""
		using System.Collections.Immutable;
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;
		using Gfx = Microsoft.Maui.Graphics;

		namespace TestNamespace;

		public static class GenericSevenHolder<T>
		{
			public static readonly int Seven = 7;
		}

		public partial class Host : View
		{
			[BindableProperty]
			public partial {{propertyType}} Value { get; set; } = {{initializer}};
		}
		""";

	static void AssertNoCrashOrError(GeneratedCodeResult result)
	{
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "CS8785" or "AD0001");
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal));
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error);
	}

	static void AssertStaysOnCreatorPath(GeneratedCodeResult result)
	{
		var createArguments = FindCreateCall(result.GetSource("TestNamespace.Host.g.cs")).ArgumentList.Arguments;
		Assert.False(createArguments[GeneratedCreateCallLookup.DefaultValueCreatorArgumentIndex].Expression.IsKind(SyntaxKind.NullLiteralExpression));
	}

	static InvocationExpressionSyntax FindCreateCall(string generatedSource) =>
		CSharpSyntaxTree.ParseText(generatedSource, cancellationToken: TestContext.Current.CancellationToken)
			.GetRoot(TestContext.Current.CancellationToken)
			.DescendantNodes()
			.OfType<InvocationExpressionSyntax>()
			.First(static invocation => invocation.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Create" or "CreateReadOnly" }
				&& invocation.ArgumentList.Arguments.Count > GeneratedCreateCallLookup.DefaultValueCreatorArgumentIndex);
}