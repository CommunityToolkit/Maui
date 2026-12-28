// eng/format.ps1 runs this on the files whose members it moved. StyleCop's order fixes move members without looking at what
// runs when, so a move that compiles can still behave differently.
// Arguments: a folder with the files as they were (same relative paths), then the folder with the files as they are now.
// Prints "<file>: <reason>" for each problem. A non-zero exit code means that the files weren't checked.
// Dependabot doesn't find the package version below, so update it by hand.
#:package Microsoft.CodeAnalysis.CSharp@5.9.0
#:property PublishAot=false

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// A file is parsed once per platform, because the members inside an inactive #if are invisible to the parser.
string[][] symbolSets = [[], ["ANDROID"], ["IOS", "MACIOS"], ["MACCATALYST", "MACIOS"], ["WINDOWS"]];

var originalFolder = args[0];
var currentFolder = args[1];

foreach (var originalFile in Directory.EnumerateFiles(originalFolder, "*.cs", SearchOption.AllDirectories))
{
	var relativePath = Path.GetRelativePath(originalFolder, originalFile).Replace('\\', '/');
	var original = File.ReadAllText(originalFile);
	var current = File.ReadAllText(Path.Combine(currentFolder, relativePath));

	var problems = symbolSets.SelectMany(symbols => FindProblems(Parse(original, symbols), Parse(current, symbols))).ToHashSet();

	if (current.Contains("Unmerged change from project", StringComparison.Ordinal))
	{
		problems.Add("dotnet format left an 'Unmerged change from project' comment, because target frameworks got different fixes");
	}

	foreach (var problem in problems)
	{
		Console.WriteLine($"{relativePath}: {problem}");
	}
}

return 0;

static Dictionary<string, List<TypeDeclarationSyntax>> Parse(string code, string[] symbols)
{
	var options = new CSharpParseOptions(LanguageVersion.Preview, preprocessorSymbols: symbols);

	return CSharpSyntaxTree.ParseText(code, options).GetRoot()
		.DescendantNodes()
		.OfType<TypeDeclarationSyntax>()
		.GroupBy(GetFullName)
		.ToDictionary(group => group.Key, group => group.ToList());
}

static string GetFullName(TypeDeclarationSyntax type) => string.Join('.', type.AncestorsAndSelf().Select(node => node switch
{
	TypeDeclarationSyntax declaration => $"{declaration.Identifier.ValueText}`{declaration.Arity}",
	BaseNamespaceDeclarationSyntax declaration => declaration.Name.ToString(),
	_ => null
}).OfType<string>().Reverse());

static IEnumerable<string> FindProblems(Dictionary<string, List<TypeDeclarationSyntax>> before, Dictionary<string, List<TypeDeclarationSyntax>> after)
{
	foreach (var (name, declarations) in before)
	{
		if (!after.TryGetValue(name, out var newDeclarations))
		{
			continue;
		}

		if (HasFixedLayout(declarations) && !GetInstanceFieldNames(declarations).SequenceEqual(GetInstanceFieldNames(newDeclarations)))
		{
			yield return $"the fields of {declarations[0].Identifier.ValueText} changed order, which changes its memory layout";
		}

		var oldOrder = GetStaticInitializers(declarations).Select(member => member.Name).ToList();
		var newOrder = GetStaticInitializers(newDeclarations).Select(member => member.Name).ToList();

		foreach (var (member, initializer) in GetStaticInitializers(declarations))
		{
			foreach (var dependency in FindDependencies(declarations, oldOrder, initializer))
			{
				var wasEarlier = oldOrder.IndexOf(dependency) < oldOrder.IndexOf(member);
				var isEarlier = newOrder.IndexOf(dependency) < newOrder.IndexOf(member);

				if (dependency != member && wasEarlier != isEarlier)
				{
					yield return $"{declarations[0].Identifier.ValueText}.{member} and {dependency} changed order, and the initializer of {member} uses {dependency}";
				}
			}
		}
	}
}

// Structs are sequential unless they say otherwise, and native code and unsafe code rely on that.
static bool HasFixedLayout(List<TypeDeclarationSyntax> declarations) => declarations.Any(type =>
	type is StructDeclarationSyntax
	|| type is RecordDeclarationSyntax { ClassOrStructKeyword.RawKind: (int)SyntaxKind.StructKeyword }
	|| type.AttributeLists.SelectMany(list => list.Attributes).Any(attribute => attribute.Name.ToString().Contains("StructLayout", StringComparison.Ordinal)));

static IEnumerable<string> GetInstanceFieldNames(List<TypeDeclarationSyntax> declarations) => declarations.SelectMany(type => type.Members).SelectMany(member => member switch
{
	BaseFieldDeclarationSyntax field when !IsStatic(field) => field.Declaration.Variables.Select(variable => variable.Identifier.ValueText),
	PropertyDeclarationSyntax property when !IsStatic(property) && IsAutoProperty(property) => [property.Identifier.ValueText],
	_ => []
});

static IEnumerable<(string Name, ExpressionSyntax Initializer)> GetStaticInitializers(List<TypeDeclarationSyntax> declarations)
{
	foreach (var member in declarations.SelectMany(type => type.Members).Where(IsStatic))
	{
		if (member is BaseFieldDeclarationSyntax field)
		{
			foreach (var variable in field.Declaration.Variables)
			{
				if (variable.Initializer is EqualsValueClauseSyntax initializer)
				{
					yield return (variable.Identifier.ValueText, initializer.Value);
				}
			}
		}
		else if (member is PropertyDeclarationSyntax { Initializer: EqualsValueClauseSyntax initializer } property)
		{
			yield return (property.Identifier.ValueText, initializer.Value);
		}
	}
}

// Name-based on purpose: it follows every method, property, constructor and nested type of this type that the initializer
// can reach, so it can report a move that is safe, but it needs no compilation of any target framework.
static HashSet<string> FindDependencies(List<TypeDeclarationSyntax> declarations, List<string> initializedMembers, ExpressionSyntax initializer)
{
	var typeName = declarations[0].Identifier.ValueText;
	var members = declarations.SelectMany(type => type.Members).ToList();
	var membersByName = members.ToLookup(GetName);
	var dependencies = new HashSet<string>();
	var visited = new HashSet<SyntaxNode>();
	var nodesToVisit = new Queue<SyntaxNode>([initializer]);

	while (nodesToVisit.TryDequeue(out var root))
	{
		if (!visited.Add(root))
		{
			continue;
		}

		foreach (var node in root.DescendantNodesAndSelf(node => !RunsLater(node) && !IsNameOf(node) && node is not TypeOfExpressionSyntax))
		{
			if (node is ImplicitObjectCreationExpressionSyntax || (node is ObjectCreationExpressionSyntax creation && creation.Type.ToString() == typeName))
			{
				foreach (var construction in members.Where(member => member is ConstructorDeclarationSyntax || (member is BaseFieldDeclarationSyntax or PropertyDeclarationSyntax && !IsStatic(member))))
				{
					nodesToVisit.Enqueue(construction);
				}
			}

			// A source generator can declare the method in another file, where it can read any field.
			if (node is InvocationExpressionSyntax invocation && !IsNameOf(invocation) && GetCalledName(invocation, typeName) is string calledName && !membersByName.Contains(calledName))
			{
				dependencies.UnionWith(initializedMembers);
			}

			if (node is not SimpleNameSyntax simpleName || IsMemberOfAnotherType(simpleName, typeName, membersByName) || RunsLater(simpleName))
			{
				continue;
			}

			var name = simpleName.Identifier.ValueText;
			if (initializedMembers.Contains(name))
			{
				dependencies.Add(name);
				continue;
			}

			foreach (var member in membersByName[name])
			{
				var isMethodGroup = member is MethodDeclarationSyntax && simpleName.Parent is ArgumentSyntax && IsBindablePropertyCreation(simpleName);
				if (!isMethodGroup)
				{
					nodesToVisit.Enqueue(member);
				}
			}
		}
	}

	return dependencies;
}

// A BindableProperty keeps the delegates it is given and calls them only once an object uses the property.
static bool RunsLater(SyntaxNode node) => node is AnonymousFunctionExpressionSyntax && IsBindablePropertyCreation(node);

static bool IsBindablePropertyCreation(SyntaxNode argument) =>
	argument.Ancestors().OfType<InvocationExpressionSyntax>().FirstOrDefault()?.Expression.ToString().StartsWith("BindableProperty.Create", StringComparison.Ordinal) is true;

static bool IsNameOf(SyntaxNode node) => node is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } };

static string? GetCalledName(InvocationExpressionSyntax invocation, string typeName) => invocation.Expression switch
{
	SimpleNameSyntax name => name.Identifier.ValueText,
	MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax owner } access when owner.Identifier.ValueText == typeName => access.Name.Identifier.ValueText,
	_ => null
};

static bool IsMemberOfAnotherType(SimpleNameSyntax name, string typeName, ILookup<string, MemberDeclarationSyntax> membersByName) =>
	name.Parent is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax owner } access
	&& access.Name == name
	&& owner.Identifier.ValueText != typeName
	&& !membersByName.Contains(owner.Identifier.ValueText);

static string GetName(MemberDeclarationSyntax member) => member switch
{
	MethodDeclarationSyntax method => method.Identifier.ValueText,
	PropertyDeclarationSyntax property => property.Identifier.ValueText,
	BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
	BaseFieldDeclarationSyntax field => field.Declaration.Variables[0].Identifier.ValueText,
	_ => string.Empty
};

static bool IsStatic(MemberDeclarationSyntax member) => member.Modifiers.Any(SyntaxKind.StaticKeyword);

static bool IsAutoProperty(PropertyDeclarationSyntax property) =>
	property.AccessorList?.Accessors.All(accessor => accessor.Body is null && accessor.ExpressionBody is null) is true;
