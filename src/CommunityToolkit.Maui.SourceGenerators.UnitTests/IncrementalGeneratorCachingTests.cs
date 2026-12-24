using System.Collections;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class IncrementalGeneratorCachingTests
{
	const string attachedConstructorCaseName = "AttachedConstructorAndMerge";
	const string declaredRegularCaseName = "DeclaredRegularField";
	const string declaredAttachedCaseName = "DeclaredAttachedField";
	const string inlineCallbackCaseName = "InlineCallback";
	const string attachedInlineCallbackCaseName = "AttachedInlineCallback";
	const string unrelatedSourceBeforeEdit = "namespace Other; public class Unrelated { }";
	const string unrelatedSourceAfterEdit = "namespace Other; public class Unrelated { public int Edited; }";

	static readonly string[] pipelineStepNames =
	[
		"result_ForAttributeWithMetadataName",
		"BindablePropertyModels",
		"AttachedBindablePropertyModels",
		"AttachedBindablePropertyConstructorModels",
		"BindablePropertyTypes",
		"AttachedBindablePropertyTypes"
	];

	static readonly CSharpParseOptions parseOptions = new(LanguageVersion.Preview, DocumentationMode.Diagnose);

	static readonly Type[] forbiddenTypes =
	[
		typeof(ISymbol),
		typeof(SyntaxNode),
		typeof(SyntaxTree),
		typeof(Compilation),
		typeof(SemanticModel),
		typeof(Microsoft.CodeAnalysis.Location),
		typeof(AttributeData)
	];

	static GeneratorCase CreateCase(string generatorName) => generatorName switch
	{
		nameof(BindablePropertyAttributeSourceGenerator) => new GeneratorCase(static () => new BindablePropertyAttributeSourceGenerator(), BindablePropertyHostSource("HostOne", "Rank"), BindablePropertyHostSource("HostTwo", "Rank"), "Probe.HostOne.g.cs", "Probe.HostTwo.g.cs"),
		nameof(AttachedBindablePropertyAttributeSourceGenerator) => new GeneratorCase(static () => new AttachedBindablePropertyAttributeSourceGenerator(), AttachedHostSource("HostOne", "Rank"), AttachedHostSource("HostTwo", "Rank"), "Probe.HostOne.g.cs", "Probe.HostTwo.g.cs"),
		attachedConstructorCaseName => new GeneratorCase(static () => new AttachedBindablePropertyAttributeSourceGenerator(), AttachedConstructorHostSource("HostOne", "Rank"), AttachedMergedHostSource("HostTwo", "Rank"), "Probe.HostOne.g.cs", "Probe.HostTwo.g.cs"),
		declaredRegularCaseName => new GeneratorCase(static () => new BindablePropertyAttributeSourceGenerator(), DeclaredBindablePropertyHostSource("HostOne", "Rank"), DeclaredBindablePropertyHostSource("HostTwo", "Rank"), "Probe.HostOne.g.cs", "Probe.HostTwo.g.cs"),
		declaredAttachedCaseName => new GeneratorCase(static () => new AttachedBindablePropertyAttributeSourceGenerator(), DeclaredAttachedHostSource("HostOne", "Rank"), DeclaredAttachedHostSource("HostTwo", "Rank"), "Probe.HostOne.g.cs", "Probe.HostTwo.g.cs"),
		inlineCallbackCaseName => new GeneratorCase(static () => new BindablePropertyAttributeSourceGenerator(), InlineCallbackHostSource("HostOne", "Rank"), InlineCallbackHostSource("HostTwo", "Rank"), "Probe.HostOne.g.cs", "Probe.HostTwo.g.cs"),
		attachedInlineCallbackCaseName => new GeneratorCase(static () => new AttachedBindablePropertyAttributeSourceGenerator(), AttachedInlineCallbackHostSource("HostOne", "Rank"), AttachedInlineCallbackHostSource("HostTwo", "Rank"), "Probe.HostOne.g.cs", "Probe.HostTwo.g.cs"),
		_ => throw new ArgumentOutOfRangeException(nameof(generatorName), generatorName, null)
	};

	[Theory]
	[InlineData(nameof(BindablePropertyAttributeSourceGenerator))]
	[InlineData(nameof(AttachedBindablePropertyAttributeSourceGenerator))]
	[InlineData(attachedConstructorCaseName)]
	[InlineData(declaredRegularCaseName)]
	[InlineData(declaredAttachedCaseName)]
	[InlineData(inlineCallbackCaseName)]
	[InlineData(attachedInlineCallbackCaseName)]
	public void EditInUnrelatedFile_ServesEveryPipelineStepFromCache(string generatorName)
	{
		var generatorCase = CreateCase(generatorName);
		var cancellationToken = TestContext.Current.CancellationToken;
		var (compilationBeforeEdit, compilationAfterEdit) = CreateCompilations(generatorCase, unrelatedSourceBeforeEdit, unrelatedSourceAfterEdit, cancellationToken);

		var driver = CreateDriver(generatorCase);
		driver = driver.RunGenerators(compilationBeforeEdit, cancellationToken);
		driver = driver.RunGenerators(compilationAfterEdit, cancellationToken);
		var runAfterEdit = driver.GetRunResult().Results.Single();

		Assert.Null(runAfterEdit.Exception);
		foreach (var stepName in pipelineStepNames.Where(name => runAfterEdit.TrackedSteps.ContainsKey(name)))
		{
			AssertAllReasons(runAfterEdit.TrackedSteps[stepName], stepName, static reason => reason is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged);
		}

		AssertAllReasons(runAfterEdit.TrackedOutputSteps.Single(static pair => pair.Key is "SourceOutput").Value, "SourceOutput", static reason => reason is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged);
		Assert.Contains(runAfterEdit.TrackedSteps.Keys, name => name is not "result_ForAttributeWithMetadataName" && pipelineStepNames.Contains(name));
	}

	[Theory]
	[InlineData(nameof(BindablePropertyAttributeSourceGenerator))]
	[InlineData(nameof(AttachedBindablePropertyAttributeSourceGenerator))]
	[InlineData(attachedConstructorCaseName)]
	[InlineData(declaredRegularCaseName)]
	[InlineData(declaredAttachedCaseName)]
	[InlineData(inlineCallbackCaseName)]
	[InlineData(attachedInlineCallbackCaseName)]
	public void EditInsideAnnotatedType_RegeneratesOnlyThatType(string generatorName)
	{
		var generatorCase = CreateCase(generatorName);
		var cancellationToken = TestContext.Current.CancellationToken;
		var (compilationBeforeEdit, compilationAfterEdit) = CreateCompilations(generatorCase, generatorCase.FirstHostSource, generatorCase.FirstHostSource.Replace("Rank", "Position", StringComparison.Ordinal), cancellationToken, editedTreeName: "HostOne.cs");

		var driver = CreateDriver(generatorCase);
		driver = driver.RunGenerators(compilationBeforeEdit, cancellationToken);
		driver = driver.RunGenerators(compilationAfterEdit, cancellationToken);
		var runAfterEdit = driver.GetRunResult().Results.Single();

		Assert.Null(runAfterEdit.Exception);

		var outputReasonsByHintName = runAfterEdit.TrackedOutputSteps.Single(static pair => pair.Key is "SourceOutput").Value
			.SelectMany(static step => step.Outputs)
			.Select(static output => output.Reason)
			.ToList();
		Assert.Contains(IncrementalStepRunReason.Modified, outputReasonsByHintName);
		Assert.Contains(outputReasonsByHintName, static reason => reason is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged);

		var regeneratedSources = runAfterEdit.GeneratedSources.Select(static source => source.HintName).ToList();
		Assert.Contains(generatorCase.FirstHintName, regeneratedSources);
		Assert.Contains(generatorCase.SecondHintName, regeneratedSources);
		Assert.Contains("Position", runAfterEdit.GeneratedSources.Single(source => source.HintName == generatorCase.FirstHintName).SourceText.ToString(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(nameof(BindablePropertyAttributeSourceGenerator))]
	[InlineData(nameof(AttachedBindablePropertyAttributeSourceGenerator))]
	[InlineData(attachedConstructorCaseName)]
	[InlineData(declaredRegularCaseName)]
	[InlineData(declaredAttachedCaseName)]
	[InlineData(inlineCallbackCaseName)]
	[InlineData(attachedInlineCallbackCaseName)]
	public void TrackedPipelineOutputs_HoldNoSymbolsSyntaxOrCompilations(string generatorName)
	{
		var generatorCase = CreateCase(generatorName);
		var cancellationToken = TestContext.Current.CancellationToken;
		var (compilation, _) = CreateCompilations(generatorCase, unrelatedSourceBeforeEdit, unrelatedSourceAfterEdit, cancellationToken);

		var driver = CreateDriver(generatorCase).RunGenerators(compilation, cancellationToken);
		var run = driver.GetRunResult().Results.Single();

		var checkedStepNames = pipelineStepNames.Where(name => run.TrackedSteps.ContainsKey(name)).ToList();
		Assert.Contains("result_ForAttributeWithMetadataName", checkedStepNames);

		foreach (var stepName in checkedStepNames)
		{
			foreach (var output in run.TrackedSteps[stepName].SelectMany(static step => step.Outputs))
			{
				var offenders = new List<string>();
				FindForbiddenReferences(output.Value, stepName, new HashSet<object>(ReferenceEqualityComparer.Instance), offenders);
				Assert.True(offenders.Count is 0, $"Tracked step '{stepName}' holds Roslyn objects: {string.Join(", ", offenders)}");
			}
		}
	}

	[Fact]
	public void EditOfAUsingDirective_RewritesTheInlineCallbacksOfThatFileOnly()
	{
		// Arrange
		var generatorCase = CreateCase(inlineCallbackCaseName);
		var cancellationToken = TestContext.Current.CancellationToken;
		var (compilationBeforeEdit, compilationAfterEdit) = CreateCompilations(generatorCase, generatorCase.FirstHostSource, "using Probe.Colors;\n" + generatorCase.FirstHostSource, cancellationToken, "HostOne.cs");

		// Act
		var driver = CreateDriver(generatorCase).RunGenerators(compilationBeforeEdit, cancellationToken).RunGenerators(compilationAfterEdit, cancellationToken);
		var runAfterEdit = driver.GetRunResult().Results.Single();

		// Assert
		Assert.Null(runAfterEdit.Exception);
		Assert.Contains("using Probe.Colors;", GetSource("Probe.HostOne-InlineCallbacks.g.cs"), StringComparison.Ordinal);
		Assert.DoesNotContain("using Probe.Colors;", GetSource("Probe.HostTwo-InlineCallbacks.g.cs"), StringComparison.Ordinal);
		Assert.Contains(IncrementalStepRunReason.Cached, runAfterEdit.TrackedOutputSteps.Single(static pair => pair.Key is "SourceOutput").Value.SelectMany(static step => step.Outputs).Select(static output => output.Reason));

		string GetSource(string hintName) => runAfterEdit.GeneratedSources.Single(source => source.HintName == hintName).SourceText.ToString();
	}

	[Fact]
	public void EditOfTheDeclaredFieldInAnotherFile_RegeneratesTheHostWithTheFactoryInsteadOfTheStaticConstructor()
	{
		const string hostSource =
			"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Probe;

			[AttachedBindableProperty<int>("Rank")]
			public partial class HostOne : View
			{
				public static partial int GetRank(BindableObject bindable);
			}
			""";
		const string fieldSourceBeforeEdit =
			"""
			using Microsoft.Maui.Controls;

			namespace Probe;

			public partial class HostOne
			{
				public static readonly BindableProperty RankProperty;
			}
			""";
		var fieldSourceAfterEdit = fieldSourceBeforeEdit.Replace("RankProperty;", "RankProperty = CreateRankProperty();", StringComparison.Ordinal);
		var cancellationToken = TestContext.Current.CancellationToken;
		var hostTree = CSharpSyntaxTree.ParseText(hostSource, parseOptions, "HostOne.cs", cancellationToken: cancellationToken);
		var fieldTreeBeforeEdit = CSharpSyntaxTree.ParseText(fieldSourceBeforeEdit, parseOptions, "HostOne.Fields.cs", cancellationToken: cancellationToken);
		var compilationBeforeEdit = CSharpCompilation.Create(
			"IncrementalCachingAssembly",
			[hostTree, fieldTreeBeforeEdit],
			GeneratorCultureTests.GetReferences(),
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
		var compilationAfterEdit = compilationBeforeEdit.ReplaceSyntaxTree(fieldTreeBeforeEdit, CSharpSyntaxTree.ParseText(fieldSourceAfterEdit, parseOptions, "HostOne.Fields.cs", cancellationToken: cancellationToken));

		GeneratorDriver driver = CSharpGeneratorDriver.Create(
			[new AttachedBindablePropertyAttributeSourceGenerator().AsSourceGenerator()],
			parseOptions: parseOptions,
			driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));
		driver = driver.RunGenerators(compilationBeforeEdit, cancellationToken);
		var sourceBeforeEdit = driver.GetRunResult().Results.Single().GeneratedSources.Single().SourceText.ToString();
		driver = driver.RunGenerators(compilationAfterEdit, cancellationToken);
		var runAfterEdit = driver.GetRunResult().Results.Single();

		Assert.Null(runAfterEdit.Exception);
		Assert.Contains("static HostOne()", sourceBeforeEdit, StringComparison.Ordinal);
		var sourceAfterEdit = runAfterEdit.GeneratedSources.Single().SourceText.ToString();
		Assert.Contains("CreateRankProperty() =>", sourceAfterEdit, StringComparison.Ordinal);
		Assert.DoesNotContain("static HostOne()", sourceAfterEdit, StringComparison.Ordinal);
	}

	static void FindForbiddenReferences(object? value, string path, HashSet<object> visited, List<string> offenders)
	{
		if (value is null or string || value.GetType().IsPrimitive || value.GetType().IsEnum || !visited.Add(value))
		{
			return;
		}

		var type = value.GetType();
		if (forbiddenTypes.Any(forbidden => forbidden.IsAssignableFrom(type)))
		{
			offenders.Add($"{path}: {type.FullName}");
			return;
		}

		if (value is IEnumerable enumerable)
		{
			var index = 0;
			foreach (var element in enumerable)
			{
				FindForbiddenReferences(element, $"{path}[{index++}]", visited, offenders);
			}
		}

		for (var current = type; current is not null && current != typeof(object); current = current.BaseType)
		{
			foreach (var field in current.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
			{
				FindForbiddenReferences(field.GetValue(value), $"{path}.{field.Name}", visited, offenders);
			}
		}
	}

	static void AssertAllReasons(IEnumerable<IncrementalGeneratorRunStep> steps, string stepName, Func<IncrementalStepRunReason, bool> isExpected)
	{
		var reasons = steps.SelectMany(static step => step.Outputs).Select(static output => output.Reason).ToList();
		Assert.NotEmpty(reasons);
		Assert.True(reasons.All(isExpected), $"Unexpected run reasons for '{stepName}': {string.Join(", ", reasons)}");
	}

	static GeneratorDriver CreateDriver(GeneratorCase generatorCase) => CSharpGeneratorDriver.Create(
		[generatorCase.CreateGenerator().AsSourceGenerator()],
		parseOptions: parseOptions,
		driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

	static (Compilation BeforeEdit, Compilation AfterEdit) CreateCompilations(GeneratorCase generatorCase, string sourceBeforeEdit, string sourceAfterEdit, CancellationToken cancellationToken, string editedTreeName = "Unrelated.cs")
	{
		var firstHostTree = CSharpSyntaxTree.ParseText(generatorCase.FirstHostSource, parseOptions, "HostOne.cs", cancellationToken: cancellationToken);
		var secondHostTree = CSharpSyntaxTree.ParseText(generatorCase.SecondHostSource, parseOptions, "HostTwo.cs", cancellationToken: cancellationToken);
		var unrelatedTree = CSharpSyntaxTree.ParseText(unrelatedSourceBeforeEdit, parseOptions, "Unrelated.cs", cancellationToken: cancellationToken);

		var compilationBeforeEdit = CSharpCompilation.Create(
			"IncrementalCachingAssembly",
			[firstHostTree, secondHostTree, unrelatedTree],
			GeneratorCultureTests.GetReferences(),
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

		var treeToEdit = compilationBeforeEdit.SyntaxTrees.Single(tree => tree.FilePath == editedTreeName);
		var editedTree = CSharpSyntaxTree.ParseText(sourceAfterEdit, parseOptions, editedTreeName, cancellationToken: cancellationToken);
		return (compilationBeforeEdit, compilationBeforeEdit.ReplaceSyntaxTree(treeToEdit, editedTree));
	}

	static string BindablePropertyHostSource(string typeName, string propertyName) =>
		$$"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		public partial class {{typeName}} : View
		{
			[BindableProperty]
			public partial int {{propertyName}} { get; set; }
		}
		""";

	static string InlineCallbackHostSource(string typeName, string propertyName) =>
		$$"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		public partial class {{typeName}} : View
		{
			[BindableProperty(PropertyChangedMethodName = "(b, o, n) => Grid.SetRow(({{typeName}})b, 1)")]
			public partial int {{propertyName}} { get; set; }
		}
		""";

	static string AttachedInlineCallbackHostSource(string typeName, string propertyName) =>
		$$"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		[AttachedBindableProperty<int>("{{propertyName}}", PropertyChangedMethodName = "(b, o, n) => Grid.SetRow((View)b, 1)")]
		public partial class {{typeName}} : View { }
		""";

	static string DeclaredBindablePropertyHostSource(string typeName, string propertyName) =>
		$$"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		public partial class {{typeName}} : View
		{
			public static readonly BindableProperty {{propertyName}}Property;

			[BindableProperty]
			public partial int {{propertyName}} { get; set; }
		}
		""";

	static string DeclaredAttachedHostSource(string typeName, string propertyName) =>
		$$"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		[AttachedBindableProperty<int>("{{propertyName}}")]
		public partial class {{typeName}} : View
		{
			public static readonly BindableProperty {{propertyName}}Property;
			public static partial int Get{{propertyName}}(BindableObject bindable);
		}
		""";

	static string AttachedHostSource(string typeName, string propertyName) =>
		$$"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		[AttachedBindableProperty<int>("{{propertyName}}")]
		public partial class {{typeName}} : View { }
		""";

	static string AttachedConstructorHostSource(string typeName, string propertyName) =>
		$$"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		public partial class {{typeName}} : View
		{
			[AttachedBindableProperty<int>("{{propertyName}}")]
			public {{typeName}}() { }
		}
		""";

	static string AttachedMergedHostSource(string typeName, string propertyName) =>
		$$"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		[AttachedBindableProperty<int>("{{propertyName}}")]
		public partial class {{typeName}} : View
		{
			[AttachedBindableProperty<string>("Label")]
			public {{typeName}}() { }
		}
		""";

	sealed record GeneratorCase(Func<IIncrementalGenerator> CreateGenerator, string FirstHostSource, string SecondHostSource, string FirstHintName, string SecondHintName);
}