using System.Collections.Immutable;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text;
using CommunityToolkit.Maui.SourceGenerators.Helpers;
using CommunityToolkit.Maui.SourceGenerators.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using static CommunityToolkit.Maui.SourceGenerators.Helpers.AttachedBindablePropertyRules;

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

		var classProvider = context.SyntaxProvider.ForAttributeWithMetadataName(SymbolMatching.AttachedBindablePropertyAttributeMetadataName,
				IsNonEmptyClassOrRecordDeclarationSyntax, SemanticTransform)
			.Where(static x => x.ClassInformation != default || !x.BindableProperties.IsEmpty)
			.WithTrackingName(classModelsTrackingName)
			.Collect();

		var constructorProvider = context.SyntaxProvider.ForAttributeWithMetadataName(SymbolMatching.AttachedBindablePropertyAttributeMetadataName,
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
				var mergedClassInformation = mergedValues[index].ClassInformation;

				// A file-local host reports 'internal', which would clash with the accessibility of a regular host of the same name that shares this generated part (CS0262).
				if (mergedClassInformation.IsFileLocalHost && !semanticValue.ClassInformation.IsFileLocalHost)
				{
					mergedClassInformation = semanticValue.ClassInformation;
				}

				var stubs = mergedValues[index].SkippedAccessorStubs.AsImmutableArray().AddRange(semanticValue.SkippedAccessorStubs.AsImmutableArray());
				mergedValues[index] = new AttachedBindablePropertySemanticValues(mergedClassInformation, properties.AsEquatableArray(), stubs.AsEquatableArray());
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
		if (typeOutput.SemanticValues.BindableProperties.AsSpan().IsEmpty && typeOutput.SemanticValues.SkippedAccessorStubs.AsSpan().IsEmpty)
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
			if (info.IsBindablePropertyFieldDeclared)
			{
				GenerateAttachedBindablePropertyForDeclaredField(sb, in info, fullDeclaringType);
			}
			else if (info.IsReadOnlyBindableProperty)
			{
				GenerateAttachedReadOnlyBindableProperty(sb, in info, fullDeclaringType);
			}
			else
			{
				GenerateAttachedBindableProperty(sb, in info, fullDeclaringType);
			}
		}

		foreach (var skippedAccessorStub in value.SkippedAccessorStubs)
		{
			sb.Append(skippedAccessorStub.Declaration).Append("\n\n");
		}

		AppendStaticConstructorAssigningDeclaredFields(sb, value, fullDeclaringType);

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

	static void AppendKeyDocumentation(StringBuilder sb, in AttachedBindablePropertyModel info)
	{
		sb.Append("/// <summary>\r\n/// Key that sets the read-only ")
			.Append(info.PropertyName)
			.Append(" attached property, for example bindable.SetValue(")
			.Append(info.BindablePropertyKeyName)
			.Append(", value).\r\n/// </summary>\r\n");
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static void GenerateAttachedReadOnlyBindableProperty(StringBuilder sb, in AttachedBindablePropertyModel info, in string fullDeclaringType)
	{
		AppendKeyDocumentation(sb, in info);
		sb.Append("static readonly global::Microsoft.Maui.Controls.BindablePropertyKey ")
			.Append(info.BindablePropertyKeyName)
			.Append(" = \n");
		AppendCreateAttachedReadOnlyExpression(sb, in info, fullDeclaringType);
		sb.Append(";\n");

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

		AppendAccessors(sb, in info);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static void GenerateAttachedBindableProperty(StringBuilder sb, in AttachedBindablePropertyModel info, string fullDeclaringType)
	{
		// Generate BindableProperty
		sb.Append(info.EffectiveBindablePropertyXmlDocumentation)
			.Append("\r\n");

		sb.Append(info.BindablePropertyAccessibility)
			.Append("static readonly ")
			.Append(bindablePropertyFullName)
			.Append(' ')
			.Append(info.BindablePropertyName)
			.Append(" = ");
		AppendCreateAttachedExpression(sb, in info, fullDeclaringType);
		sb.Append(";\n\n");

		AppendAccessors(sb, in info);
	}

	static void AppendCreateAttachedExpression(StringBuilder sb, in AttachedBindablePropertyModel info, string fullDeclaringType)
	{
		sb.Append(bindablePropertyFullName).Append(".CreateAttached");
		AppendCreateAttachedArguments(sb, in info, fullDeclaringType);
	}

	static void AppendCreateAttachedReadOnlyExpression(StringBuilder sb, in AttachedBindablePropertyModel info, string fullDeclaringType)
	{
		sb.Append(bindablePropertyFullName).Append(".CreateAttachedReadOnly");
		AppendCreateAttachedArguments(sb, in info, fullDeclaringType);
	}

	static void AppendCreateAttachedArguments(StringBuilder sb, in AttachedBindablePropertyModel info, string fullDeclaringType)
	{
		sb.Append("(\"")
			.Append(info.PropertyName)
			.Append("\", typeof(")
			.Append(info.NonNullableTypeOfName)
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
			.Append(')');
	}

	// The field and the partial accessors are the user's, so only what they leave out is written.
	static void GenerateAttachedBindablePropertyForDeclaredField(StringBuilder sb, in AttachedBindablePropertyModel info, string fullDeclaringType)
	{
		if (info.IsReadOnlyBindableProperty && info.ShouldUseFactoryForDeclaredField)
		{
			// Static field initializers of a partial type run in an undefined order across files, so the key lives in a holder class that initializes on first use.
			var keyHolderName = $"__{info.PropertyName}PropertyKeyHolder";
			sb.Append("private static class ").Append(keyHolderName).Append("\n{\n")
				.Append("public static readonly global::Microsoft.Maui.Controls.BindablePropertyKey Key = \n");
			AppendCreateAttachedReadOnlyExpression(sb, in info, fullDeclaringType);
			sb.Append(";\n}\n\n");
			AppendKeyDocumentation(sb, in info);
			sb.Append("static global::Microsoft.Maui.Controls.BindablePropertyKey ").Append(info.BindablePropertyKeyName).Append(" => ").Append(keyHolderName).Append(".Key;\n\n");
			sb.Append("static ").Append(bindablePropertyFullName).Append(" Create").Append(info.BindablePropertyName).Append("() => ").Append(info.BindablePropertyKeyName).Append(".BindableProperty;\n\n");
		}
		else if (info.IsReadOnlyBindableProperty)
		{
			AppendKeyDocumentation(sb, in info);
			sb.Append("static readonly global::Microsoft.Maui.Controls.BindablePropertyKey ").Append(info.BindablePropertyKeyName).Append(" = \n");
			AppendCreateAttachedReadOnlyExpression(sb, in info, fullDeclaringType);
			sb.Append(";\n\n");
		}
		else if (info.ShouldUseFactoryForDeclaredField)
		{
			sb.Append("static ").Append(bindablePropertyFullName).Append(" Create").Append(info.BindablePropertyName).Append("() =>\n");
			AppendCreateAttachedExpression(sb, in info, fullDeclaringType);
			sb.Append(";\n\n");
		}

		AppendAccessors(sb, in info);
	}

	// A partial accessor the user declared is implemented with the declaration's own accessibility and types; one the user wrote in full is left alone.
	static void AppendAccessors(StringBuilder sb, in AttachedBindablePropertyModel info)
	{
		// The accessors read the field through an [Obsolete] helper, so a declared field with an error-level [Obsolete] does not break them (CS0619).
		var bindablePropertyExpression = info.BindablePropertyName;
		if (info.IsDeclaredFieldObsolete)
		{
			var readerName = $"__Read{info.BindablePropertyName}";
			sb.Append("[global::System.Obsolete]\nprivate static ").Append(bindablePropertyFullName).Append(' ').Append(readerName).Append("() => ").Append(info.BindablePropertyName).Append(";\n\n");
			bindablePropertyExpression = readerName + "()";
		}

		var getterAccessibility = info.DeclaredGetterAccessibility ?? info.GetterAccessibility;
		if (getterAccessibility is not null && !info.IsGetterImplementedByUser)
		{
			if (info.DeclaredGetterAccessibility is not null)
			{
				var returnType = info.DeclaredGetterTypeName;
				sb.Append(getterAccessibility).Append("static ").Append(info.DeclaredGetterNewKeywordText).Append("partial ").Append(returnType).Append(" Get").Append(info.PropertyName).Append('(').Append(info.IsDeclaredGetterAnExtension ? "this " : string.Empty).Append(bindableObjectFullName).Append(" bindable)\n{\n").Append(nullBindableGuard).Append("return (").Append(returnType).Append(")bindable.GetValue(").Append(bindablePropertyExpression).Append(");\n}\n\n");
			}
			else
			{
				GenerateGetter(sb, info.EffectiveGetterMethodXmlDocumentation, getterAccessibility, info.FormattedReturnTypeName, info.PropertyName, bindablePropertyExpression);
			}
		}

		var setterAccessibility = info.DeclaredSetterAccessibility ?? info.SetterAccessibility;
		if (setterAccessibility is not null && !info.IsSetterImplementedByUser)
		{
			if (info.DeclaredSetterAccessibility is not null)
			{
				sb.Append(setterAccessibility).Append("static ").Append(info.DeclaredSetterNewKeywordText).Append("partial void Set").Append(info.PropertyName).Append('(').Append(info.IsDeclaredSetterAnExtension ? "this " : string.Empty).Append(bindableObjectFullName).Append(" bindable, ").Append(info.DeclaredSetterTypeName).Append(" value)\n{\n").Append(nullBindableGuard).Append("bindable.SetValue(").Append(info.IsReadOnlyBindableProperty ? info.BindablePropertyKeyName : bindablePropertyExpression).Append(", value);\n}\n\n");
			}
			else
			{
				GenerateSetter(sb, info.EffectiveSetterMethodXmlDocumentation, setterAccessibility, info.FormattedReturnTypeName, info.PropertyName, bindablePropertyExpression, info.BindablePropertyKeyName, info.IsReadOnlyBindableProperty);
			}
		}
	}

	// A readonly field can only be assigned in the static constructor.
	static void AppendStaticConstructorAssigningDeclaredFields(StringBuilder sb, AttachedBindablePropertySemanticValues value, string fullDeclaringType)
	{
		var assignments = value.BindableProperties.AsImmutableArray().Where(static info => info.IsAssignedInStaticConstructor).ToArray();
		if (assignments.Length is 0)
		{
			return;
		}

		if (assignments.Any(static info => info.IsDeclaredFieldObsolete))
		{
			sb.Append("[global::System.Obsolete]\n");
		}

		sb.Append("static ").Append(GeneratedTypeNames.EscapeIdentifier(value.ClassInformation.ClassName)).Append("()\n{\n");

		foreach (var info in assignments)
		{
			sb.Append(info.BindablePropertyName).Append(" = ");
			if (info.IsReadOnlyBindableProperty)
			{
				sb.Append(info.BindablePropertyKeyName).Append(".BindableProperty");
			}
			else
			{
				AppendCreateAttachedExpression(sb, in info, fullDeclaringType);
			}

			sb.Append(";\n");
		}

		sb.Append("}\n\n");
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

		return ExtractAttachedBindableProperties(classSymbol, context.Attributes, semanticModel, cancellationToken);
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

		return ExtractAttachedBindableProperties(constructorSymbol.ContainingType, context.Attributes, semanticModel, cancellationToken);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static AttachedBindablePropertySemanticValues ExtractAttachedBindableProperties(INamedTypeSymbol classSymbol, ImmutableArray<AttributeData> attributes, SemanticModel semanticModel, CancellationToken cancellationToken)
	{
		var @namespace = classSymbol.ContainingNamespace.ToDisplayString();
		var className = classSymbol.Name;
		var classAccessibility = SyntaxFacts.GetText(classSymbol.DeclaredAccessibility);

		// Build containing types hierarchy
		var containingTypes = GetContainingTypes(classSymbol);

		// Extract generic type parameters
		var genericTypeParameters = GetGenericTypeParameters(classSymbol);

		var classInfo = new ClassInformation(className, classAccessibility, @namespace, containingTypes, genericTypeParameters, GeneratedTypeNames.GetContainingTypeKeywords(classSymbol), GeneratedTypeNames.GetTypeIdentity(classSymbol), GeneratedTypeNames.GetKeyword(classSymbol), GeneratedTypeNames.FindFileLocalType(classSymbol) is not null);

		var attachedBindablePropertyModels = ImmutableArray.CreateBuilder<AttachedBindablePropertyModel>(attributes.Length);
		var allHostAttributes = GetAllAttachedAttributesOfHost(classSymbol, cancellationToken);

		var skippedAccessorStubs = ImmutableArray.CreateBuilder<SkippedPropertyStub>();

		foreach (var attributeData in attributes)
		{
			if (!GeneratorTargetDeclarations.DoesAttachedGeneratorUse(attributeData, classSymbol, cancellationToken))
			{
				continue;
			}

			if (TryCreateAttachedBindablePropertyModel(attributeData, classSymbol, allHostAttributes, semanticModel, cancellationToken, out var model))
			{
				attachedBindablePropertyModels.Add(model);
			}
			else if (attributeData.ConstructorArguments.FirstOrDefault().Value is string skippedPropertyName && AttachedBindablePropertyRules.IsValidAttachedPropertyName(skippedPropertyName))
			{
				skippedAccessorStubs.AddRange(SkippedAccessorStubs.Create(classSymbol, skippedPropertyName, allHostAttributes, cancellationToken));
			}
		}

		return new(classInfo, attachedBindablePropertyModels.ToImmutable(), skippedAccessorStubs.ToImmutable());
	}

	static bool ShouldPostpendNullableToType(ITypeSymbol typeSymbol, bool isDeclaringTypeNullable)
		=> isDeclaringTypeNullable && typeSymbol.OriginalDefinition.SpecialType is not SpecialType.System_Nullable_T;

	static bool TryCreateAttachedBindablePropertyModel(AttributeData attributeData, INamedTypeSymbol hostSymbol, ImmutableArray<AttachedAttributeIdentity> allHostAttributes, SemanticModel semanticModel, CancellationToken cancellationToken, [NotNullWhen(true)] out AttachedBindablePropertyModel? model)
	{
		model = null;

		var fileLocalHostType = GeneratedTypeNames.FindFileLocalType(hostSymbol);
		CallbackResolution? callbacks = null;
		if (!TryValidate(attributeData, hostSymbol, allHostAttributes, cancellationToken, ResolveCallbacksAndCheckTheyCanBeGenerated, [], out var propertyName, out var typeArg) || callbacks is null)
		{
			return false;
		}

		var isDeclaringTypeNullable = (bool)(attributeData.NamedArguments.FirstOrDefault(kvp => kvp.Key == "IsNullable").Value.Value ?? false);
		var declaredField = DeclaredBindablePropertyFields.Find(hostSymbol, propertyName);

		Func<IMethodSymbol, bool> getterMatches = method => IsGetterSignatureValid(method, typeArg, isDeclaringTypeNullable);
		Func<IMethodSymbol, bool> setterMatches = method => IsSetterSignatureValid(method, typeArg, isDeclaringTypeNullable);
		var declaredGetter = GetDeclaredPartialAccessor(hostSymbol, "Get" + propertyName, getterMatches, static method => method.ReturnType, cancellationToken);
		var declaredSetter = GetDeclaredPartialAccessor(hostSymbol, "Set" + propertyName, setterMatches, static method => method.Parameters[1].Type, cancellationToken);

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
			isReadOnly,
			declaredField is not null,
			declaredField is not null && DeclaredBindablePropertyFields.IsInitialized(declaredField, cancellationToken),
			declaredGetter?.Accessibility,
			declaredSetter?.Accessibility,
			IsUserImplemented(declaredGetter, hostSymbol, "Get" + propertyName, getterMatches),
			IsUserImplemented(declaredSetter, hostSymbol, "Set" + propertyName, setterMatches),
			declaredField is not null && DeclaredBindablePropertyFields.DoRegularPropertiesNeedStaticConstructor(hostSymbol, semanticModel, cancellationToken),
			declaredGetter?.IsExtension ?? false,
			declaredSetter?.IsExtension ?? false,
			declaredGetter?.TypeName ?? string.Empty,
			declaredSetter?.TypeName ?? string.Empty,
			declaredGetter?.NewKeywordText ?? string.Empty,
			declaredSetter?.NewKeywordText ?? string.Empty,
			declaredField is not null && DeclaredBindablePropertyFields.IsObsolete(declaredField)
		);

		return true;

		bool ResolveCallbacksAndCheckTheyCanBeGenerated()
		{
			callbacks = CallbackMethodResolver.ResolveAll(semanticModel, attributeData, hostSymbol.Name, fileLocalHostType?.Name, needsExpressions: true, cancellationToken);
			return callbacks.CanBeGenerated;
		}
	}

	// Other overloads of the same name are the user's own and neither replace nor need the generated accessor.
	static bool IsUserImplemented(DeclaredPartialAccessor? declaredPartial, INamedTypeSymbol hostSymbol, string methodName, Func<IMethodSymbol, bool> matchesGeneratedSignature) =>
		declaredPartial?.IsImplementedByUser is true || hostSymbol.GetMembers(methodName).OfType<IMethodSymbol>().Any(method => !method.IsPartialDefinition && matchesGeneratedSignature(method));

	static DeclaredPartialAccessor? GetDeclaredPartialAccessor(INamedTypeSymbol hostSymbol, string methodName, Func<IMethodSymbol, bool> matchesGeneratedSignature, Func<IMethodSymbol, ITypeSymbol> getValueType, CancellationToken cancellationToken)
	{
		var declaration = hostSymbol.GetMembers(methodName).OfType<IMethodSymbol>().FirstOrDefault(method => method.IsPartialDefinition && matchesGeneratedSignature(method));
		if (declaration is null)
		{
			return null;
		}

		// A partial method without an access modifier is implicitly private and its implementation must not state one either.
		var modifiers = declaration.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancellationToken) is MethodDeclarationSyntax methodSyntax ? methodSyntax.Modifiers : default;
		var hasExplicitAccessibility = modifiers.Any(static modifier => modifier.Kind() is SyntaxKind.PublicKeyword or SyntaxKind.InternalKeyword or SyntaxKind.ProtectedKeyword or SyntaxKind.PrivateKeyword);
		var accessibility = hasExplicitAccessibility ? SyntaxFacts.GetText(declaration.DeclaredAccessibility) + " " : string.Empty;
		var newKeywordText = modifiers.Any(static modifier => modifier.IsKind(SyntaxKind.NewKeyword)) ? "new " : string.Empty;
		return new DeclaredPartialAccessor(accessibility, declaration.IsExtensionMethod, declaration.PartialImplementationPart is not null, newKeywordText, getValueType(declaration).ToDisplayString(declaredTypeDisplayFormat));
	}

	// The implementation must repeat the declaration's type exactly, including nullable annotations, or the compiler reports a mismatch inside the generated file.
	static readonly SymbolDisplayFormat declaredTypeDisplayFormat = SymbolDisplayFormat.FullyQualifiedFormat.AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

	sealed record DeclaredPartialAccessor(string Accessibility, bool IsExtension, bool IsImplementedByUser, string NewKeywordText, string TypeName);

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
		return GeneratorTargetDeclarations.IsAttributedAttachedHostTypeDeclaration(node);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static bool IsNonEmptyConstructorDeclarationSyntax(SyntaxNode node, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		return GeneratorTargetDeclarations.IsAttributedConstructorDeclaration(node);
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

	static string GetFormattedConstantValue(TypedConstant constant)
	{
		if (constant.IsNull)
		{
			return "null";
		}

		return constant.Value switch
		{
			ITypeSymbol typeSymbol => $"typeof({typeSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)})",
			null => "null",
			var value => ConstantFormatter.Format(value),
		};
	}
}