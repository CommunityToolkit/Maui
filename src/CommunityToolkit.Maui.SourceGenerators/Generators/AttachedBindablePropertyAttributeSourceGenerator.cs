using System.Collections.Immutable;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using CommunityToolkit.Maui.SourceGenerators.Helpers;
using CommunityToolkit.Maui.SourceGenerators.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace CommunityToolkit.Maui.SourceGenerators;

[Generator]
public class AttachedBindablePropertyAttributeSourceGenerator : IIncrementalGenerator
{
	static readonly AttachedBindablePropertySemanticValues emptyAttachedBindablePropertySemanticValues = new(default, ImmutableArray<AttachedBindablePropertyModel>.Empty);

	const string typeOutputsTrackingName = "AttachedBindablePropertyTypes";
	const string classModelsTrackingName = "AttachedBindablePropertyModels";
	const string constructorModelsTrackingName = "AttachedBindablePropertyConstructorModels";
	const string bindablePropertyFullName = "global::Microsoft.Maui.Controls.BindableProperty";
	const string bindableObjectFullName = "global::Microsoft.Maui.Controls.BindableObject";

	public void Initialize(IncrementalGeneratorInitializationContext context)
	{
#if DEBUG
		if (!Debugger.IsAttached)
		{
			// To debug this SG, uncomment the line below and rebuild the SourceGenerator project.
			//Debugger.Launch();
		}
#endif

		var classProvider = context.SyntaxProvider.ForAttributeWithMetadataName("CommunityToolkit.Maui.AttachedBindablePropertyAttribute`1",
				IsNonEmptyClassOrRecordDeclarationSyntax, SemanticTransform)
			.Where(static x => x.ClassInformation != default || !x.BindableProperties.IsEmpty)
			.WithTrackingName(classModelsTrackingName)
			.Collect();

		var constructorProvider = context.SyntaxProvider.ForAttributeWithMetadataName("CommunityToolkit.Maui.AttachedBindablePropertyAttribute`1",
				IsNonEmptyConstructorDeclarationSyntax, SemanticTransformConstructor)
			.Where(static x => x.ClassInformation != default || !x.BindableProperties.IsEmpty)
			.WithTrackingName(constructorModelsTrackingName)
			.Collect();

		var typeOutputs = classProvider.Combine(constructorProvider)
			.SelectMany(static (providers, _) => CreateTypeOutputs(MergeByDeclaringType(providers.Left.AddRange(providers.Right))))
			.WithTrackingName(typeOutputsTrackingName);

		context.RegisterSourceOutput(typeOutputs, ExecuteTypeOutput);
	}

	// A type can declare attached properties on the class and on several constructors; all of them belong into one generated file.
	static ImmutableArray<AttachedBindablePropertySemanticValues> MergeByDeclaringType(ImmutableArray<AttachedBindablePropertySemanticValues> semanticValues)
	{
		var mergedValues = new List<AttachedBindablePropertySemanticValues>(semanticValues.Length);
		var indexByTypeIdentity = new Dictionary<string, int>(StringComparer.Ordinal);

		foreach (var semanticValue in semanticValues)
		{
			var typeIdentity = semanticValue.ClassInformation.TypeIdentity;
			if (typeIdentity.Length > 0 && indexByTypeIdentity.TryGetValue(typeIdentity, out var index))
			{
				var properties = mergedValues[index].BindableProperties.AsImmutableArray().AddRange(semanticValue.BindableProperties.AsImmutableArray());
				var diagnostics = mergedValues[index].Diagnostics.AsSpan().ToArray().Concat(semanticValue.Diagnostics.AsSpan().ToArray()).ToImmutableArray();
				mergedValues[index] = new AttachedBindablePropertySemanticValues(mergedValues[index].ClassInformation, properties.AsEquatableArray(), diagnostics.AsEquatableArray());
				continue;
			}

			if (typeIdentity.Length > 0)
			{
				indexByTypeIdentity[typeIdentity] = mergedValues.Count;
			}

			mergedValues.Add(semanticValue);
		}

		return [.. mergedValues];
	}

	static ImmutableArray<AttachedBindablePropertyTypeOutput> CreateTypeOutputs(ImmutableArray<AttachedBindablePropertySemanticValues> semanticValues)
	{
		var hintNames = GeneratedTypeNames.GetUniqueHintNames(semanticValues.Select(static values => values.ClassInformation.TypeIdentity));
		var typeOutputs = ImmutableArray.CreateBuilder<AttachedBindablePropertyTypeOutput>(semanticValues.Length);

		foreach (var attachedBindablePropertySemanticValues in semanticValues)
		{
			var classInformation = attachedBindablePropertySemanticValues.ClassInformation;
			if (string.IsNullOrEmpty(classInformation.ClassName) || string.IsNullOrEmpty(classInformation.ContainingNamespace))
			{
				continue;
			}

			typeOutputs.Add(new AttachedBindablePropertyTypeOutput(hintNames[classInformation.TypeIdentity], attachedBindablePropertySemanticValues));
		}

		return typeOutputs.ToImmutable();
	}

	static void ExecuteTypeOutput(SourceProductionContext context, AttachedBindablePropertyTypeOutput typeOutput)
	{
		BindablePropertyGeneratorDiagnostics.Report(context, typeOutput.SemanticValues.Diagnostics);

		if (typeOutput.SemanticValues.BindableProperties.AsSpan().IsEmpty)
		{
			return;
		}

		var source = GenerateSource(typeOutput.SemanticValues);
		SourceStringService.FormatText(ref source);
		context.AddSource($"{typeOutput.HintName}.g.cs", SourceText.From(source, Encoding.UTF8));
	}

	static string GenerateSource(AttachedBindablePropertySemanticValues value)
	{
		// Pre-calculate StringBuilder capacity to avoid resizing
		var estimatedCapacity = 500 + (value.BindableProperties.AsImmutableArray().Length * 500);
		var sb = new StringBuilder(estimatedCapacity);

		sb.Append("// <auto-generated>\n// See: CommunityToolkit.Maui.SourceGenerators.AttachedBindablePropertyAttributeSourceGenerator\n\n").Append(GeneratedCodePragmas.Header).Append("\n\n");

		if (!IsGlobalNamespace(value.ClassInformation))
		{
			sb.Append("namespace ").Append(value.ClassInformation.ContainingNamespace).Append(";\n\n");
		}

		// Generate nested class hierarchy
		if (!string.IsNullOrEmpty(value.ClassInformation.ContainingTypes))
		{
			var containingTypeNames = value.ClassInformation.ContainingTypes.Split('.');
			var containingTypeKeywords = value.ClassInformation.GetContainingTypeKeywords(containingTypeNames.Length).ToArray();
			for (var i = 0; i < containingTypeNames.Length; i++)
			{
				// Partial parts may omit the accessibility; stating the inner class's accessibility conflicts with a containing type that is declared differently.
				sb.Append("partial ").Append(containingTypeKeywords[i]).Append(' ').Append(containingTypeNames[i]).Append("\n{\n\n");
			}
		}

		// Get the class name with generic parameters
		var classNameWithGenerics = GeneratedTypeNames.EscapeIdentifier(value.ClassInformation.ClassName);
		if (!string.IsNullOrEmpty(value.ClassInformation.GenericTypeParameters))
		{
			classNameWithGenerics = string.Concat(classNameWithGenerics, "<", value.ClassInformation.GenericTypeParameters, ">");
		}

		sb.Append(value.ClassInformation.DeclaredAccessibility).Append(" partial ").Append(value.ClassInformation.EffectiveHostKeyword).Append(' ').Append(classNameWithGenerics).Append("\n{\n\n");

		// Build fully-qualified declaring type name
		var fullDeclaringType = BuildFullyQualifiedTypeName(value.ClassInformation, classNameWithGenerics);

		foreach (var info in value.BindableProperties.AsImmutableArray())
		{
			if (info.IsReadOnlyBindableProperty)
			{
				GenerateAttachedReadOnlyBindableProperty(sb, in info, fullDeclaringType);
			}
			else
			{
				GenerateAttachedBindableProperty(sb, in info, fullDeclaringType);
			}
		}

		sb.Append('}');

		// Close nested class hierarchy
		if (!string.IsNullOrEmpty(value.ClassInformation.ContainingTypes))
		{
			var containingTypeNames = value.ClassInformation.ContainingTypes.Split('.');
			for (int i = 0; i < containingTypeNames.Length; i++)
			{
				sb.Append("\n}");
			}
		}

		return sb.ToString();
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static string BuildFullyQualifiedTypeName(ClassInformation classInfo, string classNameWithGenerics)
	{
		if (IsGlobalNamespace(classInfo))
		{
			return string.IsNullOrEmpty(classInfo.ContainingTypes)
				? $"global::{classNameWithGenerics}"
				: $"global::{classInfo.ContainingTypes}.{classNameWithGenerics}";
		}

		return string.IsNullOrEmpty(classInfo.ContainingTypes)
			? $"global::{classInfo.ContainingNamespace}.{classNameWithGenerics}"
			: $"global::{classInfo.ContainingNamespace}.{classInfo.ContainingTypes}.{classNameWithGenerics}";
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static void GenerateAttachedReadOnlyBindableProperty(StringBuilder sb, in AttachedBindablePropertyModel info, in string fullDeclaringType)
	{
		var formattedReturnType = info.FormattedReturnTypeName;
		var nonNullableFormattedType = info.NonNullableTypeOfName;

		sb.Append("/// <summary>\r\n/// Key that sets the read-only ")
			.Append(info.PropertyName)
			.Append(" attached property, for example bindable.SetValue(")
			.Append(info.BindablePropertyKeyName)
			.Append(", value).\r\n/// </summary>\r\n")
			.Append("static readonly global::Microsoft.Maui.Controls.BindablePropertyKey ")
			.Append(info.BindablePropertyKeyName)
			.Append(" = \n")
			.Append(bindablePropertyFullName)
			.Append(".CreateAttachedReadOnly(\"")
			.Append(info.PropertyName)
			.Append("\", typeof(")
			.Append(nonNullableFormattedType)
			.Append("), typeof(")
			.Append(fullDeclaringType)
			.Append("),")
			.Append(info.DefaultValue)
			.Append(", ")
			.Append(info.DefaultBindingMode)
			.Append(", ")
			.Append(info.ValidateValueMethodName)
			.Append(", ")
			.Append(info.PropertyChangedMethodName)
			.Append(", ")
			.Append(info.PropertyChangingMethodName)
			.Append(", ")
			.Append(info.CoerceValueMethodName)
			.Append(", ");

		sb.Append(info.DefaultValueCreatorMethodName)
			.Append(");\n");

		sb.Append(info.EffectiveBindablePropertyXmlDocumentation)
			.Append("\r\n");

		// Generate public BindableProperty from the key
		sb.Append(info.BindablePropertyAccessibility)
			.Append("static readonly ")
			.Append(bindablePropertyFullName)
			.Append(' ')
			.Append(info.BindablePropertyName)
			.Append(" = ")
			.Append(info.BindablePropertyKeyName)
			.Append(".BindableProperty;\n");

		// Generate Get method
		if (info.GetterAccessibility is not null)
		{
			GenerateGetter(sb, info.EffectiveGetterMethodXmlDocumentation, info.GetterAccessibility, formattedReturnType, info.PropertyName, info.BindablePropertyName);
		}

		// Generate Set method
		if (info.SetterAccessibility is not null)
		{
			GenerateSetter(sb, info.EffectiveSetterMethodXmlDocumentation, info.SetterAccessibility, formattedReturnType, info.PropertyName, info.BindablePropertyName, info.BindablePropertyKeyName, info.IsReadOnlyBindableProperty);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static void GenerateAttachedBindableProperty(StringBuilder sb, in AttachedBindablePropertyModel info, string fullDeclaringType)
	{
		var formattedReturnType = info.FormattedReturnTypeName;
		var nonNullableFormattedType = info.NonNullableTypeOfName;

		// Generate BindableProperty
		sb.Append(info.EffectiveBindablePropertyXmlDocumentation)
			.Append("\r\n");

		sb.Append(info.BindablePropertyAccessibility)
			.Append("static readonly ")
			.Append(bindablePropertyFullName)
			.Append(' ')
			.Append(info.BindablePropertyName)
			.Append(" = ")
			.Append(bindablePropertyFullName)
			.Append(".CreateAttached(\"")
			.Append(info.PropertyName)
			.Append("\", typeof(")
			.Append(nonNullableFormattedType)
			.Append("), typeof(")
			.Append(fullDeclaringType)
			.Append("), ")
			.Append(info.DefaultValue)
			.Append(", ")
			.Append(info.DefaultBindingMode)
			.Append(", ")
			.Append(info.ValidateValueMethodName)
			.Append(", ")
			.Append(info.PropertyChangedMethodName)
			.Append(", ")
			.Append(info.PropertyChangingMethodName)
			.Append(", ")
			.Append(info.CoerceValueMethodName)
			.Append(", ")
			.Append(info.DefaultValueCreatorMethodName)
			.Append(");\n\n");

		// Generate Get method
		if (info.GetterAccessibility is not null)
		{

			GenerateGetter(sb, info.EffectiveGetterMethodXmlDocumentation, info.GetterAccessibility, formattedReturnType, info.PropertyName, info.BindablePropertyName);
		}

		// Generate Set method
		if (info.SetterAccessibility is not null)
		{
			GenerateSetter(sb, info.EffectiveSetterMethodXmlDocumentation, info.SetterAccessibility, formattedReturnType, info.PropertyName, info.BindablePropertyName, info.BindablePropertyKeyName, info.IsReadOnlyBindableProperty);
		}
	}

	const string nullBindableGuard = "global::System.ArgumentNullException.ThrowIfNull(bindable);\n";

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static void GenerateGetter(in StringBuilder sb, in string getterMethodXmlDocumentation, in string getterAccessibility, in string returnType, in string propertyName, in string bindablePropertyName)
	{
		sb.Append(getterMethodXmlDocumentation)
			.Append("\r\n");

		sb.Append(getterAccessibility)
			.Append("static ")
			.Append(returnType)
			.Append(" Get")
			.Append(propertyName)
			.Append("(")
			.Append(bindableObjectFullName)
			.Append(" bindable)\n{\n")
			.Append(nullBindableGuard)
			.Append("return (")
			.Append(returnType)
			.Append(")bindable.GetValue(")
			.Append(bindablePropertyName)
			.Append(");\n}\n\n");
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static void GenerateSetter(in StringBuilder sb, in string setterMethodXmlDocumentation, in string setterAccessibility, in string returnType, in string propertyName, in string bindablePropertyName, in string bindablePropertyKeyName, in bool isReadyOnlyBindableProperty)
	{
		sb.Append(setterMethodXmlDocumentation)
			.Append("\r\n");

		sb.Append(setterAccessibility)
			.Append("static void Set")
			.Append(propertyName)
			.Append("(")
			.Append(bindableObjectFullName)
			.Append(" bindable, ")
			.Append(returnType)
			.Append(" value)\n{\n")
			.Append(nullBindableGuard)
			.Append("bindable.SetValue(");

		if (isReadyOnlyBindableProperty)
		{
			sb.Append(bindablePropertyKeyName);
		}
		else
		{
			sb.Append(bindablePropertyName);
		}

		sb.Append(", value);\n}\n\n");
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static AttachedBindablePropertySemanticValues SemanticTransform(GeneratorAttributeSyntaxContext context, CancellationToken cancellationToken)
	{
		var typeDeclarationSyntax = (TypeDeclarationSyntax)context.TargetNode;
		var semanticModel = context.SemanticModel;
		var classSymbol = (INamedTypeSymbol?)ModelExtensions.GetDeclaredSymbol(semanticModel, typeDeclarationSyntax, cancellationToken);

		if (classSymbol is null)
		{
			return emptyAttachedBindablePropertySemanticValues;
		}

		return ExtractAttachedBindableProperties(classSymbol, context.Attributes, semanticModel, true, cancellationToken);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static AttachedBindablePropertySemanticValues SemanticTransformConstructor(GeneratorAttributeSyntaxContext context, CancellationToken cancellationToken)
	{
		var constructorDeclarationSyntax = (ConstructorDeclarationSyntax)context.TargetNode;
		var semanticModel = context.SemanticModel;
		var constructorSymbol = (IMethodSymbol?)ModelExtensions.GetDeclaredSymbol(semanticModel, constructorDeclarationSyntax, cancellationToken);

		if (constructorSymbol is null || constructorSymbol.ContainingType is null)
		{
			return emptyAttachedBindablePropertySemanticValues;
		}

		return ExtractAttachedBindableProperties(constructorSymbol.ContainingType, context.Attributes, semanticModel, false, cancellationToken);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static AttachedBindablePropertySemanticValues ExtractAttachedBindableProperties(INamedTypeSymbol classSymbol, ImmutableArray<AttributeData> attributes, SemanticModel semanticModel, bool skipNonPartialRecord, CancellationToken cancellationToken)
	{
		var @namespace = classSymbol.ContainingNamespace.ToDisplayString();
		var className = classSymbol.Name;
		var classAccessibility = SyntaxFacts.GetText(classSymbol.DeclaredAccessibility);

		// Build containing types hierarchy
		var containingTypes = GetContainingTypes(classSymbol);

		// Extract generic type parameters
		var genericTypeParameters = GetGenericTypeParameters(classSymbol);

		var classInfo = new ClassInformation(className, classAccessibility, @namespace, containingTypes, genericTypeParameters, GeneratedTypeNames.GetContainingTypeKeywords(classSymbol), GeneratedTypeNames.GetTypeIdentity(classSymbol), GeneratedTypeNames.GetKeyword(classSymbol));

		var attachedBindablePropertyModels = ImmutableArray.CreateBuilder<AttachedBindablePropertyModel>(attributes.Length);
		var diagnostics = ImmutableArray.CreateBuilder<DiagnosticInfo>();

		// Class-level attributes on a non-partial record compiled in 17.0.0 without a generated partial, so emitting one would break that build with CS0260.
		// Constructor-level attributes already failed to build, so they keep generating and surface CS0260 on the user's declaration.
		if (skipNonPartialRecord && IsRecordWithNonPartialDeclaration(classSymbol, cancellationToken))
		{
			diagnostics.Add(DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.NonPartialAttachedPropertyRecordHost, classSymbol.Locations.FirstOrDefault(), classSymbol.Name));
			return new(classInfo, ImmutableArray<AttachedBindablePropertyModel>.Empty, diagnostics.ToImmutable());
		}

		var allHostAttributes = GetAllAttachedAttributesOfHost(classSymbol);

		foreach (var attributeData in attributes)
		{
			if (TryCreateAttachedBindablePropertyModel(attributeData, classSymbol, allHostAttributes, semanticModel, cancellationToken, out var model, diagnostics))
			{
				attachedBindablePropertyModels.Add(model);
			}
		}

		return new(classInfo, attachedBindablePropertyModels.ToImmutable(), diagnostics.ToImmutable());
	}

	static bool ShouldPostpendNullableToType(ITypeSymbol typeSymbol, bool isDeclaringTypeNullable)
		=> isDeclaringTypeNullable && typeSymbol.OriginalDefinition.SpecialType is not SpecialType.System_Nullable_T;

	// The attributes of the class and of all its constructors end up in one generated file, so names must be unique across all of them.
	static ImmutableArray<AttachedAttributeIdentity> GetAllAttachedAttributesOfHost(INamedTypeSymbol hostSymbol)
	{
		var identities = ImmutableArray.CreateBuilder<AttachedAttributeIdentity>();

		foreach (var attributeData in hostSymbol.GetAttributes().Concat(hostSymbol.Constructors.SelectMany(static constructor => constructor.GetAttributes())))
		{
			if (!IsAttachedBindablePropertyAttribute(attributeData) || attributeData.ApplicationSyntaxReference is not SyntaxReference reference || attributeData.ConstructorArguments.Length is 0 || attributeData.ConstructorArguments[0].Value is not string name || !IsValidAttachedPropertyName(name))
			{
				continue;
			}

			identities.Add(new AttachedAttributeIdentity(reference.SyntaxTree.FilePath, reference.Span.Start, name, BindablePropertyKeyNames.Create(name), GetIsReadOnlyBindableProperty(attributeData)));
		}

		return identities.ToImmutable();
	}

	static bool IsAttachedBindablePropertyAttribute(AttributeData attributeData) =>
		attributeData.AttributeClass?.OriginalDefinition is { MetadataName: "AttachedBindablePropertyAttribute`1", ContainingNamespace: { Name: "Maui", ContainingNamespace.Name: "CommunityToolkit" } };

	// A containing type that is not partial gets a second, partial declaration from the generated file, which is CS0260 on the user's own type.
	static bool IsRecordWithNonPartialDeclaration(INamedTypeSymbol hostSymbol, CancellationToken cancellationToken)
	{
		if (!hostSymbol.IsRecord)
		{
			return false;
		}

		for (var current = hostSymbol; current is not null; current = current.ContainingType)
		{
			foreach (var reference in current.DeclaringSyntaxReferences)
			{
				if (reference.GetSyntax(cancellationToken) is TypeDeclarationSyntax declaration && !declaration.Modifiers.Any(static modifier => modifier.IsKind(SyntaxKind.PartialKeyword)))
				{
					return true;
				}
			}
		}

		return false;
	}

	static bool IsHostFileLocal(INamedTypeSymbol hostSymbol)
	{
		for (var current = hostSymbol; current is not null; current = current.ContainingType)
		{
			if (current.IsFileLocal)
			{
				return true;
			}
		}

		return false;
	}

	static bool IsProtectedFamily(AttributeData attributeData, string argumentName, out int modifierValue)
	{
		var argument = attributeData.NamedArguments.FirstOrDefault(namedArgument => namedArgument.Key == argumentName).Value;
		modifierValue = argument.Value is int value ? value : -1;
		return modifierValue is protectedInternalAccessModifierValue or protectedAccessModifierValue or privateProtectedAccessModifierValue;
	}

	static string GetAccessModifierName(int modifierValue) => modifierValue switch
	{
		protectedInternalAccessModifierValue => "ProtectedInternal",
		protectedAccessModifierValue => "Protected",
		_ => "PrivateProtected"
	};

	// An attribute the compiler already rejects (missing argument or type) yields no model and no diagnostic of ours, because the compiler error is the better message.
	static bool TryCreateAttachedBindablePropertyModel(AttributeData attributeData, INamedTypeSymbol hostSymbol, ImmutableArray<AttachedAttributeIdentity> allHostAttributes, SemanticModel semanticModel, CancellationToken cancellationToken, [NotNullWhen(true)] out AttachedBindablePropertyModel? model, ImmutableArray<DiagnosticInfo>.Builder diagnostics)
	{
		model = null;

		if (attributeData.AttributeClass is null || attributeData.ConstructorArguments.Length is 0)
		{
			return false;
		}

		var attributeLocation = attributeData.ApplicationSyntaxReference?.GetSyntax(cancellationToken).GetLocation();

		var propertyName = attributeData.ConstructorArguments[0].Value as string;
		if (propertyName is null || !IsValidAttachedPropertyName(propertyName))
		{
			diagnostics.Add(DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.InvalidAttachedPropertyName, attributeLocation, propertyName is null ? "null" : $"'{propertyName}'"));
			return false;
		}

		if (TryFindInvalidAccessibilityArgument(attributeData, out var invalidArgumentName, out var invalidArgumentValue))
		{
			var validNames = invalidArgumentName is bindablePropertyAccessibilityArgumentName ? validBindablePropertyAccessModifierNames : validAccessModifierNames;
			diagnostics.Add(DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.InvalidAttachedPropertyAccessibility, attributeLocation, invalidArgumentName, invalidArgumentValue, propertyName, validNames));
			return false;
		}

		if (hostSymbol.IsStatic)
		{
			foreach (var name in accessibilityArgumentNames)
			{
				if (IsProtectedFamily(attributeData, name, out var modifierValue))
				{
					diagnostics.Add(DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.ProtectedAccessibilityOnStaticHost, attributeLocation, name, GetAccessModifierName(modifierValue), propertyName, hostSymbol.Name, name is bindablePropertyAccessibilityArgumentName ? "Public, Internal or Private" : "Public, Internal, Private or None"));
					return false;
				}
			}
		}

		if (TryCreateNameCollisionDiagnostic(attributeData, allHostAttributes, propertyName, hostSymbol.Name, attributeLocation, out var collisionDiagnostic))
		{
			diagnostics.Add(collisionDiagnostic);
			return false;
		}

		var callbacks = CallbackMethodResolver.ResolveAll(semanticModel, attributeData, hostSymbol.Name, IsHostFileLocal(hostSymbol) ? hostSymbol.Name : null, cancellationToken);
		if (!callbacks.Diagnostics.IsEmpty)
		{
			diagnostics.AddRange(callbacks.Diagnostics);
			return false;
		}

		if (IsHostFileLocal(hostSymbol))
		{
			diagnostics.Add(DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.FileLocalAttachedPropertyHost, attributeLocation, hostSymbol.Name));
		}

		var typeArg = attributeData.AttributeClass.TypeArguments.FirstOrDefault();
		if (typeArg is null)
		{
			return false;
		}

		var defaultValueArgument = attributeData.NamedArguments.FirstOrDefault(static argument => argument.Key is "DefaultValue").Value;
		var fileLocalType = FindFileLocalType(typeArg) ?? (defaultValueArgument.IsNull ? null : FindFileLocalType(defaultValueArgument));
		if (fileLocalType is not null)
		{
			diagnostics.Add(DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.FileLocalTypeInAttachedProperty, attributeLocation, propertyName, fileLocalType.Name));
			return false;
		}

		var isDeclaringTypeNullable = (bool)(attributeData.NamedArguments.FirstOrDefault(kvp => kvp.Key == "IsNullable").Value.Value ?? false);

		var shouldPostpendNullable = ShouldPostpendNullableToType(typeArg, isDeclaringTypeNullable);
		var defaultValue = GetDefaultValueString(attributeData, typeArg, shouldPostpendNullable);
		var isReadOnly = GetIsReadOnlyBindableProperty(attributeData);
		var defaultBindingMode = attributeData.GetNamedTypeArgumentsAttributeValueForDefaultBindingMode("DefaultBindingMode", isReadOnly ? AttributeExtensions.ReadOnlyDefaultBindingMode : AttributeExtensions.WritableDefaultBindingMode);
		var validateValueMethodName = callbacks.GetExpression("ValidateValueMethodName");
		var propertyChangedMethodName = callbacks.GetExpression("PropertyChangedMethodName");
		var propertyChangingMethodName = callbacks.GetExpression("PropertyChangingMethodName");
		var coerceValueMethodName = callbacks.GetExpression("CoerceValueMethodName");
		var defaultValueCreatorMethodName = callbacks.GetExpression("DefaultValueCreatorMethodName");
		if (defaultValueCreatorMethodName is "null" && HasNonEmptyArrayDefaultValue(attributeData))
		{
			// An array is mutable, so targets must not share the one instance that DefaultValue holds.
			defaultValueCreatorMethodName = $"static _ => {defaultValue}";
		}

		var getterAccessibility = GetAccessibilityString(attributeData, "GetterAccessibility");
		var setterAccessibility = GetAccessibilityString(attributeData, "SetterAccessibility");
		var bindablePropertyAccessibility = GetAccessibilityString(attributeData, "BindablePropertyAccessibility") ?? string.Empty;

		var getterMethodXMLDocumentation = GetXMLDocumenation(attributeData, "GetterMethodXmlDocumentation");
		var setterMethodXMLDocumentation = GetXMLDocumenation(attributeData, "SetterMethodXmlDocumentation");
		var bindablePropertyXMLDocumentation = GetXMLDocumenation(attributeData, "BindablePropertyXmlDocumentation");

		// Nullable Reference Types cannot be used in the `typeof()` operator; a nullable value type can, and BindableProperty needs it to accept null.
		var isNullableValueType = typeArg.IsValueType && (shouldPostpendNullable || typeArg.OriginalDefinition.SpecialType is SpecialType.System_Nullable_T);
		var nonNullableReturnType = ConvertToNonNullableTypeSymbol(typeArg);
		var typeOfName = isNullableValueType ? GetFormattedReturnType(nonNullableReturnType, true) : GetFormattedTypeForTypeOf(nonNullableReturnType);

		model = new AttachedBindablePropertyModel(
			propertyName,
			GetFormattedReturnType(typeArg, shouldPostpendNullable),
			typeOfName,
			defaultValue,
			defaultBindingMode,
			validateValueMethodName,
			propertyChangedMethodName,
			propertyChangingMethodName,
			coerceValueMethodName,
			defaultValueCreatorMethodName,
			getterAccessibility,
			setterAccessibility,
			bindablePropertyAccessibility,
			bindablePropertyXMLDocumentation,
			getterMethodXMLDocumentation,
			setterMethodXMLDocumentation,
			isReadOnly
		);

		return true;
	}

	// Of two attributes with the same name, or two read-only ones with the same key name, the one declared later (file path, then position) is reported, so the result does not depend on visiting order.
	static bool TryCreateNameCollisionDiagnostic(AttributeData attributeData, ImmutableArray<AttachedAttributeIdentity> allHostAttributes, string propertyName, string hostName, Location? attributeLocation, [NotNullWhen(true)] out DiagnosticInfo? diagnostic)
	{
		diagnostic = null;
		if (attributeData.ApplicationSyntaxReference is not SyntaxReference reference)
		{
			return false;
		}

		var keyName = BindablePropertyKeyNames.Create(propertyName);
		var isReadOnly = GetIsReadOnlyBindableProperty(attributeData);

		foreach (var other in allHostAttributes)
		{
			var pathComparison = string.CompareOrdinal(other.FilePath, reference.SyntaxTree.FilePath);
			var isDeclaredBefore = pathComparison < 0 || (pathComparison is 0 && other.SpanStart < reference.Span.Start);
			if (!isDeclaredBefore)
			{
				continue;
			}

			if (other.Name.Equals(propertyName, StringComparison.Ordinal))
			{
				diagnostic = DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.DuplicateAttachedPropertyName, attributeLocation, propertyName, hostName);
				return true;
			}

			if (isReadOnly && other.IsReadOnly && other.KeyName.Equals(keyName, StringComparison.Ordinal))
			{
				diagnostic = DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.ReadOnlyKeyNameCollision, attributeLocation, propertyName, keyName, hostName);
				return true;
			}
		}

		return false;
	}

	readonly record struct AttachedAttributeIdentity(string FilePath, int SpanStart, string Name, string KeyName, bool IsReadOnly);

	static bool IsValidAttachedPropertyName(string propertyName) =>
		propertyName.Length > 0 && !char.IsLower(propertyName[0]) && SyntaxFacts.IsValidIdentifier(propertyName);

	const int protectedInternalAccessModifierValue = 2;
	const int protectedAccessModifierValue = 3;
	const int privateProtectedAccessModifierValue = 4;
	const string bindablePropertyAccessibilityArgumentName = "BindablePropertyAccessibility";
	static readonly string[] accessibilityArgumentNames = ["GetterAccessibility", "SetterAccessibility", bindablePropertyAccessibilityArgumentName];
	const string validBindablePropertyAccessModifierNames = "Public, Internal, ProtectedInternal, Protected, PrivateProtected, Private";
	const string validAccessModifierNames = validBindablePropertyAccessModifierNames + ", None";
	const int noneAccessModifierValue = 6;

	// None is only invalid for the property field itself: a getter or setter set to None is how the attribute asks for no such method.
	static bool TryFindInvalidAccessibilityArgument(AttributeData attributeData, [NotNullWhen(true)] out string? argumentName, [NotNullWhen(true)] out string? argumentValue)
	{
		foreach (var name in accessibilityArgumentNames)
		{
			var namedArgument = attributeData.NamedArguments.FirstOrDefault(argument => argument.Key == name).Value;
			if (namedArgument.IsNull || namedArgument.Value is not int enumValue)
			{
				continue;
			}

			var isOutOfRange = enumValue is < 0 or > noneAccessModifierValue;
			var isPropertyFieldWithoutAccessibility = enumValue is noneAccessModifierValue && name is bindablePropertyAccessibilityArgumentName;
			if (isOutOfRange || isPropertyFieldWithoutAccessibility)
			{
				argumentName = name;
				argumentValue = isOutOfRange ? enumValue.ToString(CultureInfo.InvariantCulture) : "AccessModifier.None";
				return true;
			}
		}

		argumentName = null;
		argumentValue = null;
		return false;
	}

	static ITypeSymbol? FindFileLocalType(TypedConstant constant)
	{
		if (constant.Kind is TypedConstantKind.Array)
		{
			var fileLocalArrayType = constant.Type is not null ? FindFileLocalType(constant.Type) : null;
			return fileLocalArrayType ?? constant.Values.Select(FindFileLocalType).FirstOrDefault(static type => type is not null);
		}

		var isTypeOrEnum = constant.Kind is TypedConstantKind.Type or TypedConstantKind.Enum;
		var referencedType = constant.Kind is TypedConstantKind.Type ? constant.Value as ITypeSymbol : constant.Type;
		return isTypeOrEnum && referencedType is not null ? FindFileLocalType(referencedType) : null;
	}

	static ITypeSymbol? FindFileLocalType(ITypeSymbol type)
	{
		switch (type)
		{
			case IArrayTypeSymbol arrayType:
				return FindFileLocalType(arrayType.ElementType);
			case INamedTypeSymbol namedType:
				for (var current = namedType; current is not null; current = current.ContainingType)
				{
					if (current.IsFileLocal)
					{
						return current;
					}
				}

				return namedType.TypeArguments.Select(FindFileLocalType).FirstOrDefault(static found => found is not null);
			default:
				return null;
		}
	}

	static bool HasNonEmptyArrayDefaultValue(AttributeData attributeData)
	{
		var defaultValue = attributeData.NamedArguments.FirstOrDefault(static argument => argument.Key is "DefaultValue").Value;
		return !defaultValue.IsNull && defaultValue.Kind is TypedConstantKind.Array && defaultValue.Values.Length > 0;
	}

	// DefaultValue can only be a primitive type, enum, typeof expression or array
	// In C#, attribute arguments are limited to compile-time constants, typeof expressions, and single-dimensional arrays
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static string GetDefaultValueString(AttributeData attributeData, ITypeSymbol typeArg, bool shouldPostpendNullableSymbol)
	{
		var defaultValueArg = attributeData.NamedArguments
			.FirstOrDefault(x => x.Key is "DefaultValue");

		if (defaultValueArg.Value.IsNull)
		{
			return "null";
		}

		var value = defaultValueArg.Value;

		// Handle Arrays
		if (typeArg.TypeKind is TypeKind.Array)
		{
			return GetFormattedArrayValue(value, GetFormattedReturnType(typeArg, shouldPostpendNullableSymbol), typeArg);
		}

		// An array constant has no Value (reading it throws); an object property gets the array under its own type.
		if (value.Kind is TypedConstantKind.Array)
		{
			return $"({GetFormattedReturnType(typeArg, shouldPostpendNullableSymbol)}){GetFormattedArrayValue(value, GetFormattedTypeForTypeOf(value.Type!), value.Type!)}";
		}

		// Handle null values
		if (value.Value is null)
		{
			return "null";
		}

		if (value.Value is ITypeSymbol)
		{
			return GetFormattedConstantValue(value);
		}

		var typeSymbol = GetFormattedReturnType(typeArg, shouldPostpendNullableSymbol);

		return value.Value switch
		{
			// Handle char
			char charVal => $"({typeSymbol}){SymbolDisplay.FormatLiteral(charVal, quote: true)}",

			// Handle string
			string stringVal => $"({typeSymbol}){SymbolDisplay.FormatLiteral(stringVal, quote: true)}",

			// Handle enums and all remaining compile-time constants
			_ => $"({typeSymbol}){GetFormattedValueWithOwnType(value, typeArg)}"
		};
	}

	// A bare literal boxes as int, double, ... whatever the constant's type is, so (byte)1 in an object property needs its own cast; a negative number after a cast reads as a subtraction.
	static string GetFormattedValueWithOwnType(TypedConstant constant, ITypeSymbol targetType)
	{
		var formattedConstant = GetFormattedConstantValue(constant);
		var isBoxedNumber = constant.Kind is TypedConstantKind.Primitive or TypedConstantKind.Enum && constant.Value is not (string or char or bool) && !targetType.IsValueType;
		if (constant.Type is not null && isBoxedNumber)
		{
			return $"({GetFormattedTypeForTypeOf(constant.Type)})({formattedConstant})";
		}

		return formattedConstant.StartsWith("-", StringComparison.Ordinal) ? $"({formattedConstant})" : formattedConstant;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static string? GetXMLDocumenation(AttributeData attributeData, string parameterName)
	{
		var xmlDocumentation = attributeData.NamedArguments
			.FirstOrDefault(x => x.Key == parameterName)
			.Value;

		if (xmlDocumentation.IsNull || xmlDocumentation.Value is null)
		{
			return null;
		}

		return PrefixDocumentationLines(xmlDocumentation.Value.ToString());
	}

	// A line without the comment prefix is code to the compiler (CS1519 in the .g.cs). Attribute and directive lines compiled in 17.0.0, and block comment lines need no prefix, so all three stay as written.
	static string? PrefixDocumentationLines(string? documentation)
	{
		if (documentation is null)
		{
			return null;
		}

		var lines = documentation
			.Replace("\r\n", "\n")
			.Replace('\r', '\n')
			.Replace('\u0085', '\n')
			.Replace('\u2028', '\n')
			.Replace('\u2029', '\n')
			.Split('\n');
		var isInsideBlockComment = false;
		for (var i = 0; i < lines.Length; i++)
		{
			var trimmedLine = lines[i].Trim();
			if (isInsideBlockComment)
			{
				isInsideBlockComment = !trimmedLine.Contains("*/", StringComparison.Ordinal);
				continue;
			}

			if (trimmedLine.StartsWith("/*", StringComparison.Ordinal))
			{
				isInsideBlockComment = !trimmedLine.Contains("*/", StringComparison.Ordinal);
				continue;
			}

			var isAlreadyValidLine = trimmedLine.Length is 0 || trimmedLine.StartsWith("//", StringComparison.Ordinal) || trimmedLine[0] is '[' or '#';
			if (!isAlreadyValidLine)
			{
				lines[i] = $"/// {trimmedLine}";
			}
		}

		return string.Join("\n", lines);
	}

	static bool GetIsReadOnlyBindableProperty(AttributeData attributeData)
	{
		var accessibility = attributeData.NamedArguments
			.FirstOrDefault(x => x.Key == "SetterAccessibility")
			.Value;

		if (accessibility.IsNull || accessibility.Value is null)
		{
			return false;
		}

		var enumValue = (int)accessibility.Value;

		return enumValue switch
		{
			0 => false, // Public
			1 => false, // Internal
			2 => false, // ProtectedInternal
			3 => true, // Protected
			4 => true, // PrivateProtected
			5 => true, // Private
			_ => true // None; out-of-range values never get here because TryFindInvalidAccessibilityArgument rejects them first
		};
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static string? GetAccessibilityString(AttributeData attributeData, string parameterName)
	{
		var accessibility = attributeData.NamedArguments
			.FirstOrDefault(x => x.Key == parameterName)
			.Value;

		if (accessibility.IsNull || accessibility.Value is null)
		{
			return "public ";
		}

		var enumValue = (int)accessibility.Value;

		return enumValue switch
		{
			0 => "public ",
			1 => "internal ",
			2 => "protected internal ",
			3 => "protected ",
			4 => "private protected ",
			5 => "private ",
			_ => null // None; out-of-range values never get here because TryFindInvalidAccessibilityArgument rejects them first
		};
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static bool IsNonEmptyClassOrRecordDeclarationSyntax(SyntaxNode node, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		return node is ClassDeclarationSyntax { AttributeLists.Count: > 0 } or RecordDeclarationSyntax { RawKind: (int)SyntaxKind.RecordDeclaration, AttributeLists.Count: > 0 };
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static bool IsNonEmptyConstructorDeclarationSyntax(SyntaxNode node, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		return node is ConstructorDeclarationSyntax { AttributeLists.Count: > 0 };
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static bool IsGlobalNamespace(in ClassInformation classInformation) => classInformation.ContainingNamespace is "<global namespace>" or "";

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static string GetContainingTypes(INamedTypeSymbol typeSymbol)
	{
		var current = typeSymbol.ContainingType;
		if (current is null)
		{
			return string.Empty;
		}

		var sb = new StringBuilder(100);
		var stack = new Stack<string>(4);

		while (current is not null)
		{
			stack.Push(GeneratedTypeNames.GetEscapedNameWithTypeParameters(current));
			current = current.ContainingType;
		}

		var first = true;
		while (stack.Count > 0)
		{
			if (!first)
			{
				sb.Append('.');
			}

			sb.Append(stack.Pop());
			first = false;
		}

		return sb.ToString();
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static string GetGenericTypeParameters(INamedTypeSymbol typeSymbol)
	{
		if (!typeSymbol.IsGenericType || typeSymbol.TypeParameters.IsEmpty)
		{
			return string.Empty;
		}

		return GeneratedTypeNames.GetEscapedTypeParameterNames(typeSymbol);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static ITypeSymbol ConvertToNonNullableTypeSymbol(in ITypeSymbol typeSymbol)
	{
		// Check for Nullable<T>
		if (typeSymbol is INamedTypeSymbol { IsGenericType: true, ConstructedFrom.SpecialType: SpecialType.System_Nullable_T } nullableType)
		{
			return nullableType.TypeArguments[0];
		}

		// Check for Nullable Reference Type
		if (typeSymbol.NullableAnnotation is NullableAnnotation.Annotated)
		{
			return typeSymbol.WithNullableAnnotation(NullableAnnotation.None);
		}

		return typeSymbol;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static string GetFormattedReturnType(ITypeSymbol typeSymbol, bool shouldPostpendNullableSymbol)
	{
		var formattedType = GetFormattedTypeForTypeOf(typeSymbol);

		return shouldPostpendNullableSymbol ? $"{formattedType}?" : formattedType;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	// Roslyn writes the ranks of nested arrays in the right order (int[][,] is not int[,][]), which concatenating element type and rank gets wrong.
	static string GetFormattedTypeForTypeOf(ITypeSymbol typeSymbol) => typeSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static string GetFormattedArrayValue(TypedConstant arrayConstant, string typeSymbol, ITypeSymbol arrayType)
	{
		if (arrayConstant.Values.Length is 0)
		{
			return $"({typeSymbol})[]";
		}

		// An implicitly typed new[] has no best type for mixed elements such as { typeof(string), 1, null }, and cannot create an array of enums from their underlying values.
		var elementType = ((IArrayTypeSymbol)arrayType).ElementType;
		var hasNullElement = arrayConstant.Values.Any(static element => element.IsNull);
		var elementTypeName = GetFormattedTypeForTypeOf(elementType);
		if (hasNullElement && elementType.IsReferenceType)
		{
			elementTypeName += "?";
		}

		var sb = new StringBuilder();
		sb.Append("new ").Append(elementTypeName).Append("[] { ");

		for (int i = 0; i < arrayConstant.Values.Length; i++)
		{
			if (i > 0)
			{
				sb.Append(", ");
			}

			var element = arrayConstant.Values[i];
			sb.Append(GetFormattedArrayElement(element, elementType));
		}

		sb.Append(" }");
		return sb.ToString();
	}

	static string GetFormattedArrayElement(TypedConstant element, ITypeSymbol arrayElementType)
	{
		if (element.Type is null || element.IsNull)
		{
			return GetFormattedConstantValue(element);
		}

		if (element.Kind is TypedConstantKind.Array)
		{
			return GetFormattedArrayValue(element, GetFormattedTypeForTypeOf(element.Type), element.Type);
		}

		var isEnum = element.Kind is TypedConstantKind.Enum;
		var isNumberOfOtherTypeThanTheArray = element.Kind is TypedConstantKind.Primitive && element.Value is not string && !SymbolEqualityComparer.Default.Equals(arrayElementType, element.Type);
		return isEnum || isNumberOfOtherTypeThanTheArray
			? $"({GetFormattedTypeForTypeOf(element.Type)})({GetFormattedConstantValue(element)})"
			: GetFormattedConstantValue(element);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static string GetFormattedConstantValue(TypedConstant constant)
	{
		if (constant.IsNull)
		{
			return "null";
		}

		return constant.Value switch
		{
			true => "true",
			false => "false",
			int intVal => intVal.ToString(CultureInfo.InvariantCulture),
			byte byteVal => byteVal.ToString(CultureInfo.InvariantCulture),
			sbyte sbyteVal => sbyteVal.ToString(CultureInfo.InvariantCulture),
			short shortVal => shortVal.ToString(CultureInfo.InvariantCulture),
			ushort ushortVal => ushortVal.ToString(CultureInfo.InvariantCulture),
			long longVal => FormattableString.Invariant($"{longVal}L"),
			uint uintVal => FormattableString.Invariant($"{uintVal}U"),
			ulong ulongVal => FormattableString.Invariant($"{ulongVal}UL"),
			double doubleVal => doubleVal switch
			{
				double.NaN => "double.NaN",
				double.PositiveInfinity => "double.PositiveInfinity",
				double.NegativeInfinity => "double.NegativeInfinity",
				double.Epsilon => "double.Epsilon",
				double.MaxValue => "double.MaxValue",
				double.MinValue => "double.MinValue",
				0d when BitConverter.DoubleToInt64Bits(doubleVal) < 0 => "-0.0",
				_ => doubleVal.ToString("G17", CultureInfo.InvariantCulture)
			},
			float floatVal => floatVal switch
			{
				float.NaN => "float.NaN",
				float.PositiveInfinity => "float.PositiveInfinity",
				float.NegativeInfinity => "float.NegativeInfinity",
				float.Epsilon => "float.Epsilon",
				float.MaxValue => "float.MaxValue",
				float.MinValue => "float.MinValue",
				0f when BitConverter.DoubleToInt64Bits(floatVal) < 0 => "-0f",
				_ => FormattableString.Invariant($"{floatVal:G9}f")
			},
			char charVal => SymbolDisplay.FormatLiteral(charVal, quote: true),
			string stringVal => SymbolDisplay.FormatLiteral(stringVal, quote: true),
			ITypeSymbol typeSymbol => $"typeof({typeSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)})",
			_ => "null"
		};
	}
}