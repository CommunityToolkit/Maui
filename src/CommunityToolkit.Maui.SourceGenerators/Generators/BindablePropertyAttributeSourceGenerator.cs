using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using CommunityToolkit.Maui.SourceGenerators.Helpers;
using CommunityToolkit.Maui.SourceGenerators.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using static CommunityToolkit.Maui.SourceGenerators.Helpers.BindablePropertyRules;

namespace CommunityToolkit.Maui.SourceGenerators;

[Generator]
public class BindablePropertyAttributeSourceGenerator : IIncrementalGenerator
{
	static readonly BindablePropertySemanticValues emptyBindablePropertySemanticValues = new(default, ImmutableArray<BindablePropertyModel>.Empty);

	const string typeOutputsTrackingName = "BindablePropertyTypes";
	const string modelsTrackingName = "BindablePropertyModels";
	const string globalAliasPrefix = "global::";
	const string bindablePropertyFullName = "global::Microsoft.Maui.Controls.BindableProperty";

	// The casts through object compile for every base class, so they add no error of their own when the host turns out to be no BindableObject and MCTSG037 reports it.
	const string bindableObjectReceiverForUnknownBaseClass = "((global::Microsoft.Maui.Controls.BindableObject)(object)this).";
	const string objectCastForUnknownBaseClass = "(object)";

	static readonly SymbolDisplayFormat returnTypeFormat = SymbolDisplayFormat.CSharpErrorMessageFormat.RemoveMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.UseAsterisksInMultiDimensionalArrays).WithGlobalNamespaceStyle(SymbolDisplayGlobalNamespaceStyle.Included);

	public void Initialize(IncrementalGeneratorInitializationContext context)
	{
#if DEBUG

		if (!Debugger.IsAttached)
		{
			// To debug this SG, uncomment the line below and rebuild the SourceGenerator project.

			//Debugger.Launch();
		}
#endif

		var provider = context.SyntaxProvider.ForAttributeWithMetadataName(SymbolMatching.BindablePropertyAttributeMetadataName,
				IsNonEmptyPropertyDeclarationSyntax, SemanticTransform)
			.Where(static x => x.ClassInformation != default || !x.BindableProperties.IsEmpty)
			.WithTrackingName(modelsTrackingName)
			.Collect()
			.SelectMany(static (semanticValues, _) => GroupByDeclaringType(semanticValues))
			.WithTrackingName(typeOutputsTrackingName);

		context.RegisterSourceOutput(provider, ExecuteTypeOutput);
	}

	static ImmutableArray<BindablePropertyTypeOutput> GroupByDeclaringType(ImmutableArray<BindablePropertySemanticValues> semanticValues)
	{
		// Pre-allocate dictionary with expected capacity
		var groupedValues = new Dictionary<(string, string, string, string, string), List<BindablePropertySemanticValues>>(semanticValues.Length);

		// Single-pass grouping without LINQ
		foreach (var sv in semanticValues)
		{
			var key = (sv.ClassInformation.ClassName, sv.ClassInformation.ContainingNamespace, sv.ClassInformation.ContainingTypes, sv.ClassInformation.GenericTypeParameters, sv.ClassInformation.TypeIdentity);

			if (!groupedValues.TryGetValue(key, out var list))
			{
				list = [];
				groupedValues[key] = list;
			}
			list.Add(sv);
		}

		var hintNames = GeneratedTypeNames.GetUniqueHintNames(groupedValues.Keys.Select(static key => key.Item5));
		var typeOutputs = ImmutableArray.CreateBuilder<BindablePropertyTypeOutput>(groupedValues.Count);

		foreach (var keyValuePair in groupedValues)
		{
			var (className, containingNamespace, containingTypes, genericTypeParameters, typeIdentity) = keyValuePair.Key;
			var values = keyValuePair.Value;

			if (values.Count is 0 || string.IsNullOrEmpty(className) || string.IsNullOrEmpty(containingNamespace))
			{
				continue;
			}

			var bindableProperties = ImmutableArray.CreateBuilder<BindablePropertyModel>();
			var skippedPropertyStubs = ImmutableArray.CreateBuilder<SkippedPropertyStub>();
			foreach (var value in values)
			{
				bindableProperties.AddRange(value.BindableProperties.AsImmutableArray());
				skippedPropertyStubs.AddRange(value.SkippedPropertyStubs.AsImmutableArray());
			}

			var combinedClassInfo = new ClassInformation(className, values[0].ClassInformation.DeclaredAccessibility, containingNamespace, containingTypes, genericTypeParameters, values[0].ClassInformation.ContainingTypeKeywords, values[0].ClassInformation.TypeIdentity, values[0].ClassInformation.HostKeyword);
			typeOutputs.Add(new BindablePropertyTypeOutput(hintNames[typeIdentity], new BindablePropertySemanticValues(combinedClassInfo, bindableProperties.ToImmutable(), skippedPropertyStubs.ToImmutable())));
		}

		return typeOutputs.ToImmutable();
	}

	static void ExecuteTypeOutput(SourceProductionContext context, BindablePropertyTypeOutput typeOutput)
	{
		if (typeOutput.SemanticValues.BindableProperties.AsSpan().IsEmpty && typeOutput.SemanticValues.SkippedPropertyStubs.AsSpan().IsEmpty)
		{
			return;
		}

		var source = GenerateSource(typeOutput.SemanticValues);
		SourceStringService.FormatText(ref source);
		context.AddSource($"{typeOutput.HintName}.g.cs", SourceText.From(source, Encoding.UTF8));

		var inlineCallbacks = typeOutput.SemanticValues.BindableProperties.SelectMany(static info => info.InlineCallbacks);
		InlineCallbackSources.AddSources(context, nameof(BindablePropertyAttributeSourceGenerator), typeOutput.HintName, typeOutput.SemanticValues.ClassInformation, inlineCallbacks);
	}

	static string GenerateSource(BindablePropertySemanticValues value)
	{
		// Pre-calculate StringBuilder capacity to avoid resizing
		var estimatedCapacity = 500 + (value.BindableProperties.Count() * 400);
		var sb = new StringBuilder(estimatedCapacity);

		// Use string concatenation for simple cases
		sb.Append("// <auto-generated>\n// See: CommunityToolkit.Maui.SourceGenerators.BindablePropertyAttributeSourceGenerator\n\n").Append(GeneratedCodePragmas.Header).Append("\n\n");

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

		var unsafeKeyword = value.SkippedPropertyStubs.Any(static stub => stub.NeedsUnsafeHost) ? "unsafe " : string.Empty;
		sb.Append(value.ClassInformation.DeclaredAccessibility).Append(' ').Append(unsafeKeyword).Append("partial ").Append(value.ClassInformation.EffectiveHostKeyword).Append(' ').Append(classNameWithGenerics).Append("\n{\n\n");

		var helperClassMembers = new StringBuilder(256);
		var helperNames = new HashSet<string>();

		var bindablePropertyInitHelpersClassName = $"__{value.ClassInformation.ClassName}BindablePropertyInitHelpers";

		foreach (var info in value.BindableProperties)
		{
			if (info.IsBindablePropertyFieldDeclared)
			{
				GenerateDeclaredBindableProperty(sb, in info, bindablePropertyInitHelpersClassName);
			}
			else if (info.IsReadOnlyBindableProperty)
			{
				GenerateReadOnlyBindableProperty(sb, in info, bindablePropertyInitHelpersClassName);
			}
			else
			{
				GenerateBindableProperty(sb, in info, bindablePropertyInitHelpersClassName);
			}

			if (info.ShouldUsePropertyInitializer)
			{
				if (helperNames.Add(info.InitializingPropertyName))
				{
					AppendInitializingField(sb, in info);
				}
				if (helperNames.Add(info.EffectiveDefaultValueCreatorMethodName))
				{
					AppendHelperDefaultValueMethod(helperClassMembers, in info);
				}
			}

			GenerateProperty(sb, in info);
		}

		foreach (var skippedPropertyStub in value.SkippedPropertyStubs)
		{
			sb.Append(skippedPropertyStub.Declaration).Append("\n\n");
		}

		AppendStaticConstructor(sb, value, bindablePropertyInitHelpersClassName);

		// Nested in the host so the helper can reach private and protected hosts, private members and the host's type parameters.
		if (helperClassMembers.Length > 0)
		{
			AppendHelperClass(sb, bindablePropertyInitHelpersClassName, helperClassMembers);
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

	static void AppendKeyDocumentation(StringBuilder sb, in BindablePropertyModel info)
	{
		sb.Append("/// <summary>\r\n/// Key that sets the read-only <see cref=\"")
			.Append(GeneratedTypeNames.EscapeIdentifier(info.PropertyName))
			.Append("\"/> property, for example SetValue(")
			.Append(info.BindablePropertyKeyName)
			.Append(", value).\r\n/// </summary>\r\n");
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static void GenerateReadOnlyBindableProperty(StringBuilder sb, in BindablePropertyModel info, in string helperClassName)
	{
		var sanitizedPropertyName = GeneratedTypeNames.EscapeIdentifier(info.PropertyName);

		AppendKeyDocumentation(sb, in info);
		sb.Append("static readonly global::Microsoft.Maui.Controls.BindablePropertyKey ")
			.Append(info.BindablePropertyKeyName)
			.Append(" = \n");
		AppendCreateExpression(sb, in info, helperClassName, "CreateReadOnly");
		sb.Append(";\n");

		sb.Append("/// <summary>\r\n/// BindableProperty for the <see cref=\"")
			.Append(sanitizedPropertyName)
			.Append("\"/> property.\r\n/// </summary>\r\n");

		sb.Append(info.ForwardedAttributes)
			.Append(info.PropertyAccessibility)
			.Append(" ")
			.Append(info.NewKeywordText)
			.Append("static readonly ")
			.Append(bindablePropertyFullName)
			.Append(' ')
			.Append(info.BindablePropertyName)
			.Append(" = ")
			.Append(info.BindablePropertyKeyName)
			.Append(".BindableProperty;\n");

		sb.Append('\n');
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static void GenerateBindableProperty(StringBuilder sb, in BindablePropertyModel info, in string helperClassName)
	{
		var sanitizedPropertyName = GeneratedTypeNames.EscapeIdentifier(info.PropertyName);

		sb.Append("/// <summary>\r\n/// BindableProperty for the <see cref=\"")
			.Append(sanitizedPropertyName)
			.Append("\"/> property.\r\n/// </summary>\r\n");

		sb.Append(info.ForwardedAttributes)
			.Append(info.PropertyAccessibility)
			.Append(" ")
			.Append(info.NewKeywordText)
			.Append("static readonly ")
			.Append(bindablePropertyFullName)
			.Append(' ')
			.Append(info.BindablePropertyName)
			.Append(" = \n");
		AppendCreateExpression(sb, in info, helperClassName, "Create");
		sb.Append(";\n\n");
	}

	static void AppendCreateExpression(StringBuilder sb, in BindablePropertyModel info, in string helperClassName, string factoryMethodName)
	{
		sb.Append(bindablePropertyFullName)
			.Append('.')
			.Append(factoryMethodName)
			.Append("(\"")
			.Append(info.PropertyName)
			.Append("\", typeof(")
			.Append(info.NonNullableReturnTypeName)
			.Append("), typeof(")
			.Append(info.DeclaringTypeName)
			.Append("), ")
			.Append(info.ResolvedInitializerExpression ?? "null")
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

		if (info.ShouldUsePropertyInitializer)
		{
			sb.Append(helperClassName)
				.Append('.');
		}

		sb.Append(info.EffectiveDefaultValueCreatorMethodName)
			.Append(')');
	}

	static void GenerateDeclaredBindableProperty(StringBuilder sb, in BindablePropertyModel info, in string helperClassName)
	{
		if (info.IsReadOnlyBindableProperty && info.IsDeclaredBindablePropertyFieldInitialized)
		{
			// Static field initializers of a partial type run in an undefined order across files, so the key lives in a holder class that initializes on first use.
			var keyHolderName = $"__{info.PropertyName}PropertyKeyHolder";
			sb.Append("private static class ").Append(keyHolderName).Append("\n{\n")
				.Append("public static readonly global::Microsoft.Maui.Controls.BindablePropertyKey Key = \n");
			AppendCreateExpression(sb, in info, helperClassName, "CreateReadOnly");
			sb.Append(";\n}\n\n");
			AppendKeyDocumentation(sb, in info);
			sb.Append("static global::Microsoft.Maui.Controls.BindablePropertyKey ").Append(info.BindablePropertyKeyName).Append(" => ").Append(keyHolderName).Append(".Key;\n\n");
			sb.Append("static ").Append(bindablePropertyFullName).Append(" Create").Append(info.BindablePropertyName).Append("() => ").Append(info.BindablePropertyKeyName).Append(".BindableProperty;\n\n");
		}
		else if (info.IsReadOnlyBindableProperty)
		{
			AppendKeyDocumentation(sb, in info);
			sb.Append("static readonly global::Microsoft.Maui.Controls.BindablePropertyKey ").Append(info.BindablePropertyKeyName).Append(" = \n");
			AppendCreateExpression(sb, in info, helperClassName, "CreateReadOnly");
			sb.Append(";\n\n");
		}
		else if (info.IsDeclaredBindablePropertyFieldInitialized)
		{
			sb.Append("static ").Append(bindablePropertyFullName).Append(" Create").Append(info.BindablePropertyName).Append("() =>\n");
			AppendCreateExpression(sb, in info, helperClassName, "Create");
			sb.Append(";\n\n");
		}
	}

	// A readonly field can only be assigned in the static constructor, and a type has only one, so this one also assigns the attached fields that have no initializer.
	static void AppendStaticConstructor(StringBuilder sb, BindablePropertySemanticValues value, string helperClassName)
	{
		var assignedProperties = value.BindableProperties.AsImmutableArray().Where(static info => info.IsAssignedInStaticConstructor).ToArray();
		if (assignedProperties.Length is 0)
		{
			return;
		}

		// A warning-level [Obsolete] on the constructor exempts its assignments to error-level obsolete fields (CS0619).
		if (assignedProperties.Any(static info => info.IsDeclaredFieldObsolete || info.IsAnyAttachedFieldAssignedByStaticConstructorObsolete))
		{
			sb.Append("[global::System.Obsolete]\n");
		}

		sb.Append("static ").Append(GeneratedTypeNames.EscapeIdentifier(value.ClassInformation.ClassName)).Append("()\n{\n");
		foreach (var info in assignedProperties)
		{
			sb.Append(info.BindablePropertyName).Append(" = ");
			if (info.IsReadOnlyBindableProperty)
			{
				sb.Append(info.BindablePropertyKeyName).Append(".BindableProperty");
			}
			else
			{
				AppendCreateExpression(sb, in info, helperClassName, "Create");
			}

			sb.Append(";\n");
		}

		foreach (var fieldName in assignedProperties[0].AttachedFieldNamesAssignedByStaticConstructor)
		{
			sb.Append(fieldName).Append(" = Create").Append(fieldName).Append("();\n");
		}

		sb.Append("}\n\n");
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static void GenerateProperty(StringBuilder sb, in BindablePropertyModel info)
	{
		var sanitizedPropertyName = GeneratedTypeNames.EscapeIdentifier(info.PropertyName);
		var formattedReturnType = info.ReturnTypeName;

		// The accessors read the field through an [Obsolete] helper, so a declared field with an error-level [Obsolete] does not break them (CS0619).
		var bindablePropertyExpression = info.BindablePropertyName;
		if (info.IsDeclaredFieldObsolete)
		{
			var readerName = $"__Read{info.BindablePropertyName}";
			sb.Append("[global::System.Obsolete]\nprivate static ").Append(bindablePropertyFullName).Append(' ').Append(readerName).Append("() => ").Append(info.BindablePropertyName).Append(";\n\n");
			bindablePropertyExpression = readerName + "()";
		}

		sb.Append(info.PropertyAccessibility)
			.Append(" ")
			.Append(info.NewKeywordText)
			.Append(info.ModifierText)
			.Append("partial ")
			.Append(formattedReturnType)
			.Append(' ')
			.Append(sanitizedPropertyName)
			.Append("\n{\n")
			.Append(info.GetterAccessibility)
			.Append("get => ");

		if (info.HasInitializer)
		{
			if (info.ShouldUsePropertyInitializer)
			{
				sb.Append(info.InitializingPropertyName);
			}
			else
			{
				sb.Append("false");
			}

			sb.Append(" ? field : ");
		}

		var bindableObjectReceiver = info.IsBaseClassUnknown ? bindableObjectReceiverForUnknownBaseClass : string.Empty;
		sb.Append("(")
			.Append(formattedReturnType)
			.Append(")")
			.Append(bindableObjectReceiver)
			.Append("GetValue(")
			.Append(bindablePropertyExpression)
			.Append(");\n");

		if (info.SetterAccessibility is not null)
		{
			// A dynamic argument would bind SetValue through the C# runtime binder, which is not trim-safe or NativeAOT-safe.
			sb.Append(info.SetterAccessibility)
				.Append(info.IsInitOnly ? "init => " : "set => ")
				.Append(bindableObjectReceiver)
				.Append("SetValue(")
				.Append(info.IsReadOnlyBindableProperty ? info.BindablePropertyKeyName : bindablePropertyExpression)
				.Append(info.IsDynamicReturnType ? ", (object?)value);\n" : ", value);\n");
		}
		// else Do not create a Setter because the property is read-only

		sb.Append("}\n");
	}

	static BindablePropertySemanticValues SemanticTransform(GeneratorAttributeSyntaxContext context, CancellationToken cancellationToken)
	{
		var propertyDeclarationSyntax = Unsafe.As<PropertyDeclarationSyntax>(context.TargetNode);
		var semanticModel = context.SemanticModel;
		var propertySymbol = (IPropertySymbol?)ModelExtensions.GetDeclaredSymbol(semanticModel, propertyDeclarationSyntax, cancellationToken);
		var hasInitializer = propertyDeclarationSyntax.Initializer is not null;

		if (propertySymbol is null)
		{
			return emptyBindablePropertySemanticValues;
		}

		var @namespace = propertySymbol.ContainingNamespace.ToDisplayString();
		var className = propertySymbol.ContainingType.Name;
		var classAccessibility = SyntaxFacts.GetText(propertySymbol.ContainingSymbol.DeclaredAccessibility);
		var returnType = propertySymbol.Type;

		// Build containing types hierarchy
		var containingTypes = GetContainingTypes(propertySymbol.ContainingType);

		// Extract generic type parameters
		var genericTypeParameters = GetGenericTypeParameters(propertySymbol.ContainingType);

		var propertyInfo = new ClassInformation(className, classAccessibility, @namespace, containingTypes, genericTypeParameters, GeneratedTypeNames.GetContainingTypeKeywords(propertySymbol.ContainingType), GeneratedTypeNames.GetTypeIdentity(propertySymbol.ContainingType), GeneratedTypeNames.GetKeyword(propertySymbol.ContainingType));

		if (!BindablePropertyRules.CanBeGenerated(propertySymbol, propertyDeclarationSyntax, cancellationToken))
		{
			return CreateSkippedValues(propertyInfo, propertySymbol, propertyDeclarationSyntax);
		}

		var doesContainNewKeyword = HasNewKeyword(propertyDeclarationSyntax);
		var (isReadOnlyBindableProperty, setterAccessibility) = GetSetterAccessibility(propertySymbol);
		var propertyAccessibility = GetPropertyAccessibility(propertySymbol.DeclaredAccessibility);

		// A duplicated attribute is already a compiler error (CS0579); the first one is enough to keep generating the rest of the type.
		var attributeData = context.Attributes[0];

		var callbacks = CallbackMethodResolver.ResolveAll(semanticModel, attributeData, propertySymbol.ContainingType.Name, null, cancellationToken);
		if (!callbacks.CanBeGenerated)
		{
			return CreateSkippedValues(propertyInfo, propertySymbol, propertyDeclarationSyntax);
		}

		var declaredField = DeclaredBindablePropertyFields.Find(propertySymbol.ContainingType, propertySymbol.Name);
		var declaredFieldInitializedByFactory = declaredField is null ? null : DeclaredBindablePropertyFields.GetInitializedDeclarator(declaredField, cancellationToken);

		// Resolve initializer expression to a fully qualified string for use as defaultValue
		string? resolvedInitializer = null;
		if (hasInitializer && propertyDeclarationSyntax.Initializer is not null)
		{
			InitializerExpressionResolver.TryResolve(propertyDeclarationSyntax.Initializer.Value, semanticModel, out resolvedInitializer, declaredFieldInitializedByFactory);
		}

		var bindablePropertyModel = CreateBindablePropertyModel(callbacks, attributeData, propertySymbol, propertyDeclarationSyntax, doesContainNewKeyword, isReadOnlyBindableProperty, setterAccessibility, hasInitializer, propertyAccessibility, resolvedInitializer);
		var isPropertyOrFieldObsolete = bindablePropertyModel.IsObsolete || (declaredField is not null && DeclaredBindablePropertyFields.IsObsolete(declaredField));
		bindablePropertyModel = bindablePropertyModel with
		{
			AttachedFieldNamesAssignedByStaticConstructor = ImmutableArray<string>.Empty,
			InlineCallbacks = InlineCallbackSources.CreateCallbacks(callbacks, semanticModel, attributeData, propertySymbol.Name, isPropertyOrFieldObsolete, cancellationToken),
			IsBaseClassUnknown = CanAnotherGeneratorAddBaseClass(propertySymbol.ContainingType, cancellationToken)
		};
		if (declaredField is not null)
		{
			var isInitialized = DeclaredBindablePropertyFields.IsInitialized(declaredField, cancellationToken);
			var attachedFieldsAssignedByStaticConstructor = isInitialized ? [] : DeclaredBindablePropertyFields.FindAttachedFieldsAssignedByStaticConstructor(propertySymbol.ContainingType, semanticModel, cancellationToken);
			bindablePropertyModel = bindablePropertyModel with
			{
				IsBindablePropertyFieldDeclared = true,
				IsDeclaredBindablePropertyFieldInitialized = isInitialized,
				IsDeclaredFieldObsolete = DeclaredBindablePropertyFields.IsObsolete(declaredField),
				IsAnyAttachedFieldAssignedByStaticConstructorObsolete = attachedFieldsAssignedByStaticConstructor.Any(static field => DeclaredBindablePropertyFields.IsObsolete(field)),
				AttachedFieldNamesAssignedByStaticConstructor = DeclaredBindablePropertyFields.GetSortedNames(attachedFieldsAssignedByStaticConstructor)
			};
		}

		return new(propertyInfo, ImmutableArray.Create(bindablePropertyModel));
	}

	static BindablePropertySemanticValues CreateSkippedValues(in ClassInformation propertyInfo, IPropertySymbol propertySymbol, PropertyDeclarationSyntax propertyDeclarationSyntax) =>
		SkippedPropertyStubs.TryCreate(propertySymbol, propertyDeclarationSyntax, out var stub)
			? new(propertyInfo, ImmutableArray<BindablePropertyModel>.Empty, ImmutableArray.Create(stub))
			: new(propertyInfo, ImmutableArray<BindablePropertyModel>.Empty);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static bool HasNewKeyword(PropertyDeclarationSyntax syntax)
	{
		foreach (var modifier in syntax.Modifiers)
		{
			if (modifier.IsKind(SyntaxKind.NewKeyword))
			{
				return true;
			}
		}
		return false;
	}

	static string GetModifierText(IPropertySymbol propertySymbol, PropertyDeclarationSyntax propertyDeclarationSyntax)
	{
		var modifiers = new StringBuilder();
		if (propertyDeclarationSyntax.Modifiers.Any(static modifier => modifier.IsKind(SyntaxKind.UnsafeKeyword)))
		{
			modifiers.Append("unsafe ");
		}

		if (propertySymbol.IsRequired)
		{
			modifiers.Append("required ");
		}

		if (propertySymbol.IsVirtual)
		{
			modifiers.Append("virtual ");
		}

		if (propertySymbol.IsSealed)
		{
			modifiers.Append("sealed ");
		}

		if (propertySymbol.IsOverride)
		{
			modifiers.Append("override ");
		}

		return modifiers.ToString();
	}

	// A partial implementation must repeat a restricted getter exactly, otherwise the compiler reports CS8799.
	static string GetGetterAccessibility(IPropertySymbol propertySymbol)
	{
		var getterAccessibility = propertySymbol.GetMethod?.DeclaredAccessibility;
		if (getterAccessibility is null || getterAccessibility == propertySymbol.DeclaredAccessibility)
		{
			return string.Empty;
		}

		return GetRestrictedGetterKeywords(getterAccessibility.Value);
	}

	internal static string GetRestrictedGetterKeywords(Accessibility getterAccessibility)
	{
		return getterAccessibility switch
		{
			Accessibility.Private => "private ",
			Accessibility.ProtectedAndInternal => "private protected ",
			Accessibility.Protected => "protected ",
			Accessibility.Internal => "internal ",
			Accessibility.ProtectedOrInternal => "protected internal ",
			_ => string.Empty
		};
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal static string GetPropertyAccessibility(Accessibility declaredAccessibility) => declaredAccessibility switch
	{
		Accessibility.Internal => "internal",
		Accessibility.ProtectedOrInternal => "protected internal",
		_ => "public" // Public, and unreachable for the rest: GetDeclarationDiagnostic rejects every other accessibility before this runs.
	};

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

	static string GetGenericTypeParameters(INamedTypeSymbol typeSymbol)
	{
		if (!typeSymbol.IsGenericType || typeSymbol.TypeParameters.IsEmpty)
		{
			return string.Empty;
		}

		return GeneratedTypeNames.GetEscapedTypeParameterNames(typeSymbol);
	}

	static BindablePropertyModel CreateBindablePropertyModel(CallbackResolution callbacks, in AttributeData attributeData, IPropertySymbol propertySymbol, PropertyDeclarationSyntax propertyDeclarationSyntax, in bool doesContainNewKeyword, in bool isReadOnly, in string? setterAccessibility, in bool hasInitializer, in string? propertyAccessibility, in string? resolvedInitializerExpression)
	{
		var declaringType = propertySymbol.ContainingType;
		var propertyName = propertySymbol.Name;
		var returnType = propertySymbol.Type;

		var coerceValueMethodName = callbacks.GetCreateArgument("CoerceValueMethodName", propertyName);
		var defaultBindingMode = attributeData.GetNamedTypeArgumentsAttributeValueForDefaultBindingMode(nameof(BindablePropertyModel.DefaultBindingMode), isReadOnly ? AttributeExtensions.ReadOnlyDefaultBindingMode : AttributeExtensions.WritableDefaultBindingMode);
		var defaultValueCreatorMethodName = callbacks.GetCreateArgument("DefaultValueCreatorMethodName", propertyName);
		var propertyChangedMethodName = callbacks.GetCreateArgument("PropertyChangedMethodName", propertyName);
		var propertyChangingMethodName = callbacks.GetCreateArgument("PropertyChangingMethodName", propertyName);
		var validateValueMethodName = callbacks.GetCreateArgument("ValidateValueMethodName", propertyName);
		var newKeywordText = doesContainNewKeyword ? "new " : string.Empty;

		// Only use the resolved initializer when there's no explicit DefaultValueCreatorMethodName
		var effectiveResolvedInitializer = defaultValueCreatorMethodName is "null" ? resolvedInitializerExpression : null;

		// Nullable Reference Types cannot be used in the `typeof()` operator
		var nonNullableReturnTypeName = GetFormattedTypeOfOperandType(ConvertToNonNullableTypeSymbol(returnType));

		return new BindablePropertyModel(propertyName, GetFormattedReturnType(returnType), nonNullableReturnTypeName, GetFormattedReturnType(declaringType), defaultBindingMode, validateValueMethodName, propertyChangedMethodName, propertyChangingMethodName, coerceValueMethodName, defaultValueCreatorMethodName, newKeywordText, isReadOnly, setterAccessibility, hasInitializer, propertyAccessibility, effectiveResolvedInitializer, IsObsolete(propertySymbol), GetModifierText(propertySymbol, propertyDeclarationSyntax), propertySymbol.SetMethod?.IsInitOnly is true, GetGetterAccessibility(propertySymbol), IsOverridable(propertySymbol), propertySymbol.GetForwardedAttributesText(), returnType.TypeKind is TypeKind.Dynamic);
	}

	static bool IsOverridable(IPropertySymbol propertySymbol) => propertySymbol.IsVirtual || (propertySymbol.IsOverride && !propertySymbol.IsSealed);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static ITypeSymbol ConvertToNonNullableTypeSymbol(in ITypeSymbol typeSymbol)
	{
		// Check for Nullable<T>
		if (typeSymbol is INamedTypeSymbol { IsGenericType: true, ConstructedFrom.SpecialType: SpecialType.System_Nullable_T })
		{
			return typeSymbol;
		}

		// Check for Nullable Reference Type
		if (typeSymbol.NullableAnnotation is NullableAnnotation.Annotated)
		{
			// For reference types, NullableAnnotation.None indicates non-nullable.
			return typeSymbol.WithNullableAnnotation(NullableAnnotation.None);
		}

		return typeSymbol;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static bool IsNonEmptyPropertyDeclarationSyntax(SyntaxNode node, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		return GeneratorTargetDeclarations.IsAttributedPropertyDeclaration(node);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static bool IsGlobalNamespace(in ClassInformation classInformation)
	{
		return classInformation.ContainingNamespace is "<global namespace>";
	}

	// Roslyn writes the ranks of nested arrays in the right order (int[][,] is not int[,][]), which concatenating element type and rank gets wrong; the error message format would write multi-dimensional arrays as int[*,*].
	// Roslyn's display does not escape contextual keywords (file, required, scoped) used as a type parameter name.
	internal static string GetFormattedReturnType(ITypeSymbol typeSymbol) =>
		string.Concat(typeSymbol.ToDisplayParts(returnTypeFormat).Select(static part => part.Kind is SymbolDisplayPartKind.TypeParameterName && !part.ToString().StartsWith("@", StringComparison.Ordinal) ? GeneratedTypeNames.EscapeIdentifier(part.ToString()) : part.ToString()));

	// typeof(dynamic) is CS1962: at run time a dynamic property is an object property
	static string GetFormattedTypeOfOperandType(ITypeSymbol typeSymbol) => typeSymbol.TypeKind is TypeKind.Dynamic ? "object" : GetFormattedReturnType(typeSymbol);

	static bool IsObsolete(IPropertySymbol propertySymbol) => SymbolMatching.HasAttribute(propertySymbol, "System.ObsoleteAttribute");

	static void AppendInitializingField(StringBuilder sb, in BindablePropertyModel info)
	{
		sb.Append("[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]\nprivate bool ")
			.Append(info.InitializingPropertyName)
			.Append(";\n\n");
	}

	static void AppendHelperClass(StringBuilder sb, string helperClassName, StringBuilder helperMembers)
	{
		sb.Append("[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]\n")
			.Append("private static class ").Append(helperClassName).Append("\n{\n")
			.Append(helperMembers)
			.Append("}\n\n");
	}

	/// <summary>
	/// Appends a default value creator that reads the property's initializer value through the property getter.
	/// The flag lives on the instance being created, so other instances and threads keep reading their own values, and the finally block clears it even when the getter throws.
	/// </summary>
	static void AppendHelperDefaultValueMethod(StringBuilder helperMembers, in BindablePropertyModel info)
	{
		var sanitizedPropertyName = GeneratedTypeNames.EscapeIdentifier(info.PropertyName);

		// A warning-level [Obsolete] on the creator exempts its use of an error-level obsolete property (CS0619). An obsolete host or outer type already exempts the nested helper.
		if (info.IsObsolete)
		{
			helperMembers.Append("[global::System.Obsolete]\n");
		}

		helperMembers.Append("public static object? ")
			.Append(info.EffectiveDefaultValueCreatorMethodName)
			.Append("(global::Microsoft.Maui.Controls.BindableObject bindable)\n")
			.Append("{\n")
			.Append("var host = (")
			.Append(info.DeclaringTypeName)
			.Append(")")
			.Append(info.IsBaseClassUnknown ? objectCastForUnknownBaseClass : string.Empty)
			.Append("bindable;\n")
			.Append(GetReentrancyGuard(info))
			.Append("host.")
			.Append(info.InitializingPropertyName)
			.Append(" = true;\n")
			.Append("try\n{\n")
			.Append("return host.")
			.Append(sanitizedPropertyName)
			.Append(";\n}\n")
			.Append("finally\n{\n")
			.Append("host.")
			.Append(info.InitializingPropertyName)
			.Append(" = false;\n}\n")
			.Append("}\n\n");
	}

	// The alias is for code; the message names the type the way the user wrote it.
	static string GetDeclaringTypeNameWithoutGlobalAlias(in BindablePropertyModel info) =>
		info.DeclaringTypeName.StartsWith(globalAliasPrefix, StringComparison.Ordinal) ? info.DeclaringTypeName[globalAliasPrefix.Length..] : info.DeclaringTypeName;

	// An override that reads GetValue instead of calling base re-enters this creator before MAUI stores the context, which would overflow the stack and kill the process.
	static string GetReentrancyGuard(in BindablePropertyModel info)
	{
		if (!info.IsOverridable)
		{
			return string.Empty;
		}

		return $"if (host.{info.InitializingPropertyName})\n{{\nthrow new global::System.InvalidOperationException(\"{GetDeclaringTypeNameWithoutGlobalAlias(info)}.{info.PropertyName} must return its default value from base.{info.PropertyName} or a field, not from GetValue({info.BindablePropertyName}), because the default value is still being created.\");\n}}\n";
	}
}