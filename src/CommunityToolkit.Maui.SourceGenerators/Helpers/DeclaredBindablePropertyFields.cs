using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

/// <summary>
/// The XAML source generator cannot see members that other generators write, so a host may declare the <c>{Name}Property</c> field itself and let the generators assign it.
/// These rules are shared by both generators and the analyzer.
/// </summary>
static class DeclaredBindablePropertyFields
{
	const string bindablePropertyMetadataName = "Microsoft.Maui.Controls.BindableProperty";
	const string generatedFileExtension = ".g.cs";
	static readonly char[] directorySeparators = ['/', '\\'];

	static readonly string[] generatorFolderNames =
	[
		"CommunityToolkit.Maui.SourceGenerators.BindablePropertyAttributeSourceGenerator",
		"CommunityToolkit.Maui.SourceGenerators.AttachedBindablePropertyAttributeSourceGenerator",
	];

	public static IFieldSymbol? Find(INamedTypeSymbol host, string propertyName) =>
		host.GetMembers(propertyName + "Property").OfType<IFieldSymbol>().FirstOrDefault(static field => !IsDeclaredInGeneratorOutput(field));

	/// <summary>
	/// A member of another kind named <c>{Name}Property</c> (a static property, for example) cannot be assigned by the generators, and the field they would write beside it fails with CS0102 inside the generated file.
	/// </summary>
	public static Diagnostic? GetNonFieldMemberDiagnostic(INamedTypeSymbol host, string propertyName, Location? location)
	{
		var member = host.GetMembers(propertyName + "Property").FirstOrDefault(static candidate => candidate is not IFieldSymbol && !IsDeclaredInGeneratorOutput(candidate));
		return member is null
			? null
			: Diagnostic.Create(BindablePropertyGeneratorDiagnostics.DeclaredBindablePropertyFieldHasWrongShape, location, GetSourceLocations(member), properties: null, member.Name, propertyName);
	}

	/// <summary>
	/// The declaration that a code fix edits can be in another file than the property or attribute the diagnostic is reported on.
	/// </summary>
	public static Location[] GetSourceLocations(ISymbol symbol) =>
		symbol.Locations.FirstOrDefault(static location => location.IsInSource) is Location location ? [location] : [];

	/// <summary>
	/// The generators write <c>Create{Name}Property</c> whenever the declared field is initialized and, for attached properties, also whenever the regular generator owns the static constructor.
	/// The name is reserved for every declared field, so adding <c>= Create{Name}Property()</c> to an uninitialized field later stays safe; a second parameterless member fails with CS0111 (a method) or CS0102 (any other kind) inside the generated file.
	/// Overloads with parameters or type parameters are legal.
	/// </summary>
	static Diagnostic? GetReservedFactoryNameDiagnostic(INamedTypeSymbol host, IFieldSymbol field, string propertyName, Location? location)
	{
		var factoryName = GetFactoryName(field);
		var clashingMember = host.GetMembers(factoryName).FirstOrDefault(static member => !IsDeclaredInGeneratorOutput(member) && member is not IMethodSymbol { Parameters.Length: > 0 } and not IMethodSymbol { TypeParameters.Length: > 0 });
		return clashingMember is null
			? null
			: Diagnostic.Create(BindablePropertyGeneratorDiagnostics.DeclaredFactoryNameIsReserved, location, GetSourceLocations(clashingMember), properties: null, factoryName, propertyName);
	}

	public static string GetFactoryName(IFieldSymbol field) => "Create" + field.Name;

	public static bool HasExpectedShape(IFieldSymbol field) =>
		field.IsStatic && field.IsReadOnly && IsBindablePropertyType(field.Type);

	public static bool IsBindablePropertyType(ITypeSymbol type) => SymbolMatching.IsNamedType(type, bindablePropertyMetadataName);

	public static bool IsInitialized(IFieldSymbol field, CancellationToken cancellationToken) =>
		GetDeclarator(field, cancellationToken)?.Initializer is not null;

	public static VariableDeclaratorSyntax? GetInitializedDeclarator(IFieldSymbol field, CancellationToken cancellationToken) =>
		GetDeclarator(field, cancellationToken) is VariableDeclaratorSyntax { Initializer: not null } declarator ? declarator : null;

	/// <summary>
	/// The shape rules of one declared field: MCTSG030, MCTSG032 and MCTSG034. The location is the property or attribute, because the field may be in another file than the one being analyzed.
	/// </summary>
	public static Diagnostic? GetBlockingDiagnostic(INamedTypeSymbol host, IFieldSymbol field, string propertyName, Location? location, CancellationToken cancellationToken)
	{
		if (!HasExpectedShape(field))
		{
			return Diagnostic.Create(BindablePropertyGeneratorDiagnostics.DeclaredBindablePropertyFieldHasWrongShape, location, GetSourceLocations(field), properties: null, field.Name, propertyName);
		}

		return GetBlockingDiagnosticIgnoringShape(host, field, propertyName, location, cancellationToken);
	}

	/// <summary>
	/// What would still block the field once its shape is fixed, so the code fix for MCTSG030 is only offered when its result is clean.
	/// </summary>
	public static Diagnostic? GetBlockingDiagnosticIgnoringShape(INamedTypeSymbol host, IFieldSymbol field, string propertyName, Location? location, CancellationToken cancellationToken)
	{
		if (GetReservedFactoryNameDiagnostic(host, field, propertyName, location) is Diagnostic reservedFactoryNameDiagnostic)
		{
			return reservedFactoryNameDiagnostic;
		}

		if (HasInitializerOtherThanFactoryCall(field, cancellationToken))
		{
			return Diagnostic.Create(BindablePropertyGeneratorDiagnostics.DeclaredBindablePropertyFieldInitializerIsNotTheFactory, location, GetSourceLocations(field), properties: null, field.Name, propertyName, GetFactoryName(field));
		}

		return !IsInitialized(field, cancellationToken) && HasStaticConstructorWrittenByUser(host)
			? Diagnostic.Create(BindablePropertyGeneratorDiagnostics.DeclaredFieldNeedsInitializerBecauseOfStaticConstructor, location, GetSourceLocations(field), properties: null, host.Name, field.Name, GetFactoryName(field))
			: null;
	}

	public static bool IsAssignedByStaticConstructor(IFieldSymbol field, CancellationToken cancellationToken) =>
		HasExpectedShape(field) && !IsInitialized(field, cancellationToken);

	/// <summary>
	/// Whether the regular generator writes the host's one static constructor, which the attached generator then leaves to it.
	/// A property counts only when the regular generator really generates it.
	/// </summary>
	public static bool DoRegularPropertiesNeedStaticConstructor(INamedTypeSymbol host, SemanticModel semanticModel, CancellationToken cancellationToken)
	{
		foreach (var property in host.GetMembers().OfType<IPropertySymbol>())
		{
			if (Find(host, property.Name) is IFieldSymbol field && IsAssignedByStaticConstructor(field, cancellationToken) && DoesRegularGeneratorGenerate(property, semanticModel, cancellationToken))
			{
				return true;
			}
		}

		return false;
	}

	public static ImmutableArray<string> GetSortedNames(List<IFieldSymbol> fields)
	{
		var names = fields.Select(static field => field.Name).ToList();
		names.Sort(StringComparer.Ordinal);
		return [.. names];
	}

	public static bool IsObsolete(IFieldSymbol field) => SymbolMatching.HasAttribute(field, "System.ObsoleteAttribute");

	/// <summary>
	/// The attached fields that the regular generator's static constructor assigns, because a type has only one.
	/// An attribute counts only when the attached generator really generates it.
	/// </summary>
	public static List<IFieldSymbol> FindAttachedFieldsAssignedByStaticConstructor(INamedTypeSymbol host, SemanticModel semanticModel, CancellationToken cancellationToken)
	{
		var allHostAttributes = AttachedBindablePropertyRules.GetAllAttachedAttributesOfHost(host, cancellationToken);
		var fields = new List<IFieldSymbol>();
		foreach (var attributeData in host.GetAttributes().Concat(host.Constructors.SelectMany(static constructor => constructor.GetAttributes())))
		{
			if (SymbolMatching.IsAttribute(attributeData, SymbolMatching.AttachedBindablePropertyAttributeMetadataName)
				&& GeneratorTargetDeclarations.DoesAttachedGeneratorUse(attributeData, host, cancellationToken)
				&& AttachedBindablePropertyRules.TryValidate(attributeData, host, allHostAttributes, cancellationToken, () => CanAttachedCallbacksBeGenerated(semanticModel, host, attributeData, cancellationToken), [], out var propertyName, out _)
				&& Find(host, propertyName) is IFieldSymbol field
				&& IsAssignedByStaticConstructor(field, cancellationToken))
			{
				fields.Add(field);
			}
		}

		return fields;
	}

	static bool DoesRegularGeneratorGenerate(IPropertySymbol property, SemanticModel semanticModel, CancellationToken cancellationToken)
	{
		var attributeData = property.GetAttributes().FirstOrDefault(static attribute => SymbolMatching.IsAttribute(attribute, SymbolMatching.BindablePropertyAttributeMetadataName));
		if (attributeData is null || !GeneratorTargetDeclarations.DoesBindablePropertyGeneratorUse(attributeData, cancellationToken) || attributeData.ApplicationSyntaxReference?.GetSyntax(cancellationToken).Parent?.Parent is not PropertyDeclarationSyntax propertyDeclaration)
		{
			return false;
		}

		return BindablePropertyRules.GetBlockingDiagnostic(property, propertyDeclaration, cancellationToken) is null
			&& CallbackMethodResolver.ResolveAll(semanticModel.Compilation.GetSemanticModel(propertyDeclaration.SyntaxTree), attributeData, property.ContainingType.Name, null, needsExpressions: true, cancellationToken).CanBeGenerated;
	}

	static bool CanAttachedCallbacksBeGenerated(SemanticModel semanticModel, INamedTypeSymbol host, AttributeData attributeData, CancellationToken cancellationToken)
	{
		var attributeSemanticModel = attributeData.ApplicationSyntaxReference is SyntaxReference reference ? semanticModel.Compilation.GetSemanticModel(reference.SyntaxTree) : semanticModel;
		return CallbackMethodResolver.ResolveAll(attributeSemanticModel, attributeData, host.Name, GeneratedTypeNames.FindFileLocalType(host), needsExpressions: true, cancellationToken).CanBeGenerated;
	}

	public static bool HasInitializerOtherThanFactoryCall(IFieldSymbol field, CancellationToken cancellationToken)
	{
		if (GetDeclarator(field, cancellationToken)?.Initializer is not EqualsValueClauseSyntax initializer)
		{
			return false;
		}

		return initializer.Value is not InvocationExpressionSyntax { ArgumentList.Arguments.Count: 0, Expression: IdentifierNameSyntax identifier }
			|| !identifier.Identifier.ValueText.Equals(GetFactoryName(field), StringComparison.Ordinal);
	}

	public static bool HasStaticConstructorWrittenByUser(INamedTypeSymbol host) =>
		host.StaticConstructors.Any(static constructor => constructor.DeclaringSyntaxReferences.Length > 0 && !constructor.DeclaringSyntaxReferences.Any(static reference => IsGeneratorOutput(reference.SyntaxTree)));

	// The analyzer sees the generators' own output, whose members are no declaration of the user's.
	public static bool IsDeclaredInGeneratorOutput(ISymbol symbol) =>
		symbol.DeclaringSyntaxReferences.Length > 0 && symbol.DeclaringSyntaxReferences.All(static reference => IsGeneratorOutput(reference.SyntaxTree));

	// A user file may be named *.g.cs too, so the folder of the path must be exactly one of the generators'.
	internal static bool IsGeneratorOutput(SyntaxTree tree)
	{
		var path = tree.FilePath;
		if (!path.EndsWith(generatedFileExtension, StringComparison.Ordinal))
		{
			return false;
		}

		var folderPath = path.AsSpan(0, Math.Max(path.LastIndexOfAny(directorySeparators), 0));
		var folderName = folderPath.Slice(folderPath.LastIndexOfAny(directorySeparators) + 1);
		foreach (var generatorFolderName in generatorFolderNames)
		{
			if (folderName.SequenceEqual(generatorFolderName.AsSpan()))
			{
				return true;
			}
		}

		return false;
	}

	static VariableDeclaratorSyntax? GetDeclarator(IFieldSymbol field, CancellationToken cancellationToken) =>
		field.DeclaringSyntaxReferences.Length > 0 ? field.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken) as VariableDeclaratorSyntax : null;
}