using System.Text;
using CommunityToolkit.Maui.SourceGenerators.Helpers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

sealed record CallbackSources(IReadOnlyList<UserSourceFile> Files, string OtherGeneratorSource = "", IReadOnlyList<MetadataReference>? References = null, bool AllowUnsafe = false);

/// <summary>
/// Compiles callback strings twice against the same host: as written, and as delegate fields with the same text in the developer's own file.
/// The fields are what the C# compiler itself makes of the text, so the generated callbacks must have the same text, and each name in it must be the same symbol.
/// Documentation attribute lines are compared the same way, with a hand-written member that carries them.
/// </summary>
static class HandWrittenCallbackComparison
{
	static readonly Dictionary<string, string> delegateNames = new(StringComparer.Ordinal)
	{
		["ValidateValueMethodName"] = "ValidateValueDelegate",
		["PropertyChangedMethodName"] = "BindingPropertyChangedDelegate",
		["PropertyChangingMethodName"] = "BindingPropertyChangingDelegate",
		["CoerceValueMethodName"] = "CoerceValueDelegate",
		["DefaultValueCreatorMethodName"] = "CreateDefaultValueDelegate",
	};

	/// <returns>The generators' result for the sources as written, and how many callbacks and documentation members were compared.</returns>
	public static (GeneratedCodeResult Result, int ComparedCount) AssertSameAsHandWritten(CallbackSources sources, string cultureName)
	{
		var handWritten = CreateHandWrittenVersion(sources);
		var handWrittenResult = Generate(sources, handWritten.Files, cultureName);
		var handWrittenErrors = handWrittenResult.CommandLineBuildDiagnostics.Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error).Select(static diagnostic => diagnostic.Text).ToList();
		Assert.True(handWrittenErrors.Count is 0, $"The hand-written control does not compile:{Environment.NewLine}{string.Join(Environment.NewLine, handWrittenErrors)}");

		var result = Generate(sources, sources.Files, cultureName);
		var findings = result.Findings.Concat(result.AllDiagnostics.Where(static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal)))
			.Select(finding => $"{FindCallbackMethodName(result, finding)}: {finding.Text}")
			.Distinct(StringComparer.Ordinal)
			.ToList();
		Assert.True(findings.Count is 0, string.Join(Environment.NewLine, findings));

		var handWrittenCompilation = Compile(sources, handWritten.Files, handWrittenResult.Sources);
		var compilation = Compile(sources, sources.Files, result.Sources);
		var differences = handWritten.Callbacks.Select(callback => FindDifference(handWrittenCompilation, compilation, callback))
			.Concat(handWritten.AttributedMembers.Select(member => FindDifference(handWrittenCompilation, compilation, member)))
			.OfType<string>()
			.ToList();
		Assert.True(differences.Count is 0, string.Join(Environment.NewLine, differences));

		return (result, handWritten.Callbacks.Count + handWritten.AttributedMembers.Count);
	}

	public static CSharpCompilation Compile(CallbackSources sources, IReadOnlyList<UserSourceFile> files, IReadOnlyDictionary<string, string> generatedSources)
	{
		var parseOptions = new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.Diagnose);
		return CSharpCompilation.Create(
			"GeneratedCodeAssembly",
			files.Select(file => (file.Path, file.Text))
				.Concat(generatedSources.Select(static pair => (Path: pair.Key, Text: pair.Value)))
				.Select(file => CSharpSyntaxTree.ParseText(SourceText.From(file.Text, Encoding.UTF8), parseOptions, file.Path, TestContext.Current.CancellationToken)),
			[.. GeneratorCultureTests.GetReferences(), .. sources.References ?? []],
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable, allowUnsafe: sources.AllowUnsafe));
	}

	static string? FindDifference(CSharpCompilation handWritten, CSharpCompilation generated, CallbackPair callback)
	{
		var generatedMethodName = $"__Get{callback.PropertyName}{callback.ArgumentName.Replace("MethodName", string.Empty, StringComparison.Ordinal)}Callback";
		var expected = DescribeCode<VariableDeclaratorSyntax>(handWritten, callback.HostName, field => field.Identifier.ValueText == callback.FieldName ? field.Initializer?.Value : null);
		var actual = DescribeCode<MethodDeclarationSyntax>(generated, callback.HostName, method => method.Identifier.ValueText == generatedMethodName ? method.ExpressionBody?.Expression : null);
		var isPassed = generated.SyntaxTrees.SelectMany(static tree => tree.ToString().Split('\n')).Any(line => line.Contains("BindableProperty.Create", StringComparison.Ordinal) && line.Contains($", {generatedMethodName}()", StringComparison.Ordinal));
		return isPassed && expected == actual ? null : $"{callback.HostName}.{callback.PropertyName} {callback.ArgumentName}: passed to Create: {isPassed}, expected:{Environment.NewLine}{expected}{Environment.NewLine}but found:{Environment.NewLine}{actual}";
	}

	// The text and what each of its names stands for.
	static string DescribeCode<TMember>(CSharpCompilation compilation, string hostName, Func<TMember, ExpressionSyntax?> getCode) where TMember : SyntaxNode =>
		string.Join(Environment.NewLine,
			from tree in compilation.SyntaxTrees
			let semanticModel = compilation.GetSemanticModel(tree)
			from member in tree.GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<TMember>()
			let code = getCode(member)
			where code is not null && GetHostName(semanticModel, member.FirstAncestorOrSelf<TypeDeclarationSyntax>()!) == hostName
			from line in code.DescendantNodesAndSelf().OfType<SimpleNameSyntax>().Select(name => $"{name} = {FindSymbol(semanticModel, name)?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}").Prepend(code.ToString())
			select line);

	// Roslyn displays an extension method that is called on its receiver without the class that declares it.
	static ISymbol? FindSymbol(SemanticModel semanticModel, SimpleNameSyntax name)
	{
		var symbol = semanticModel.GetSymbolInfo(name, TestContext.Current.CancellationToken).Symbol;
		return symbol is IMethodSymbol { ReducedFrom: IMethodSymbol extensionMethod } ? extensionMethod : symbol;
	}

	static GeneratedCodeResult Generate(CallbackSources sources, IReadOnlyList<UserSourceFile> files, string cultureName) =>
		GeneratedCodeCompilation.Run(files, cultureName, TestContext.Current.CancellationToken, sources.References, allowUnsafe: sources.AllowUnsafe,
			extraGenerators: sources.OtherGeneratorSource.Length is 0 ? [] : [new BindablePropertyBaseClassFromAnotherGeneratorTests.OtherPartGenerator(sources.OtherGeneratorSource)]);

	static HandWrittenVersion CreateHandWrittenVersion(CallbackSources sources)
	{
		var callbacks = new List<CallbackPair>();
		var attributedMembers = new List<AttributedMemberPair>();
		var rewrittenFiles = new List<UserSourceFile>();
		var compilation = Compile(sources, sources.Files, new Dictionary<string, string>());
		foreach (var tree in compilation.SyntaxTrees)
		{
			var semanticModel = compilation.GetSemanticModel(tree);
			var changes = new List<TextChange>();
			foreach (var argument in tree.GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<AttributeArgumentSyntax>())
			{
				var argumentName = argument.NameEquals?.Name.Identifier.ValueText ?? string.Empty;
				var isCallback = delegateNames.TryGetValue(argumentName, out var delegateName);
				if ((!isCallback && !DocumentationAttributeLineResolver.OptionNames.Contains(argumentName))
					|| semanticModel.GetConstantValue(argument.Expression, TestContext.Current.CancellationToken).Value is not string text)
				{
					continue;
				}

				var attribute = Assert.IsType<AttributeSyntax>(argument.FirstAncestorOrSelf<AttributeSyntax>());
				var host = Assert.IsType<TypeDeclarationSyntax>(attribute.FirstAncestorOrSelf<TypeDeclarationSyntax>(), exactMatch: false);
				var hostName = GetHostName(semanticModel, host);
				var propertyName = attribute.FirstAncestorOrSelf<PropertyDeclarationSyntax>()?.Identifier.ValueText
					?? Assert.IsType<string>(semanticModel.GetConstantValue(attribute.ArgumentList!.Arguments[0].Expression, TestContext.Current.CancellationToken).Value);

				string handWrittenMember;
				if (isCallback)
				{
					var fieldName = $"HandWritten{propertyName}{argumentName}";
					callbacks.Add(new CallbackPair(hostName, propertyName, argumentName, fieldName));
					handWrittenMember = $"static readonly global::Microsoft.Maui.Controls.BindableProperty.{delegateName}? {fieldName} = {text}\n;";
				}
				else
				{
					var attributeLists = XmlDocumentationLines.FindAttributeLists(text);
					if (attributeLists.Count is 0)
					{
						continue;
					}

					var memberName = $"HandWritten{propertyName}{argumentName}";
					var (generatedMemberName, declaration) = argumentName switch
					{
						"BindablePropertyXmlDocumentation" => ($"{propertyName}Property", $"static readonly object? {memberName} = null;"),
						"GetterMethodXmlDocumentation" => ($"Get{propertyName}", $"static void {memberName}() {{ }}"),
						_ => ($"Set{propertyName}", $"static void {memberName}() {{ }}"),
					};
					attributedMembers.Add(new AttributedMemberPair(hostName, generatedMemberName, memberName));
					handWrittenMember = $"{string.Join("\n", attributeLists)}\n{declaration}";
				}

				changes.Add(new TextChange(argument.Expression.Span, "null!"));
				changes.Add(new TextChange(new TextSpan(host.CloseBraceToken.SpanStart, 0), $"\n{handWrittenMember}\n"));
			}

			rewrittenFiles.Add(new UserSourceFile(tree.FilePath, tree.GetText(TestContext.Current.CancellationToken).WithChanges(changes.OrderBy(static change => change.Span.Start)).ToString()));
		}

		return new HandWrittenVersion(rewrittenFiles, callbacks, attributedMembers);
	}

	public static string? FindDifference(CSharpCompilation handWritten, CSharpCompilation generated, AttributedMemberPair member)
	{
		var expected = DescribeMemberAttributes(handWritten, member.HostName, member.HandWrittenMemberName);
		var actual = DescribeMemberAttributes(generated, member.HostName, member.GeneratedMemberName);

		return expected.Length > 0 && !expected.Except(actual, StringComparer.Ordinal).Any()
			? null
			: $"{member.HostName}.{member.GeneratedMemberName}: expected attributes [{string.Join("; ", expected)}] but found [{string.Join("; ", actual)}]";
	}

	static string[] DescribeMemberAttributes(CSharpCompilation compilation, string hostName, string memberName) =>
	[
		.. compilation.GetSymbolsWithName(memberName, SymbolFilter.Member, TestContext.Current.CancellationToken)
			.Where(symbol => symbol.ContainingType?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == hostName)
			.SelectMany(static symbol => symbol.GetAttributes())
			.Select(DescribeAttribute)
	];

	static string GetHostName(SemanticModel semanticModel, TypeDeclarationSyntax host) =>
		semanticModel.GetDeclaredSymbol(host, TestContext.Current.CancellationToken)!.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

	static string FindCallbackMethodName(GeneratedCodeResult result, ReportedDiagnostic finding) =>
		result.Sources.FirstOrDefault(pair => finding.FilePath.EndsWith(pair.Key.Replace('/', Path.DirectorySeparatorChar), StringComparison.Ordinal)).Value is string source
			? source.Split('\n').Take(finding.LineSpan.Start.Line + 1).LastOrDefault(static line => line.Contains("Callback() =>", StringComparison.Ordinal))?.Trim() ?? finding.FilePath
			: finding.FilePath;

	static string DescribeAttribute(AttributeData attribute) => $"{attribute} ({attribute.AttributeClass?.ContainingAssembly?.Name})";

	sealed record HandWrittenVersion(IReadOnlyList<UserSourceFile> Files, IReadOnlyList<CallbackPair> Callbacks, IReadOnlyList<AttributedMemberPair> AttributedMembers);

	public sealed record AttributedMemberPair(string HostName, string GeneratedMemberName, string HandWrittenMemberName);

	public sealed record CallbackPair(string HostName, string PropertyName, string ArgumentName, string FieldName);
}