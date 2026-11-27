using System.Globalization;
using CommunityToolkit.Maui.SourceGenerators.Models;
using CommunityToolkit.Maui.SourceGenerators.UnitTests;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class BindablePropertyModelTests : BaseTest
{
	[Fact]
	public void BindablePropertyName_ReturnsCorrectPropertyName()
	{
		// Arrange
		var compilation = CreateCompilation("public class TestClass { public string TestProperty { get; set; } }");
		var typeSymbol = compilation.GetTypeByMetadataName("TestClass")!;
		var propertySymbol = typeSymbol.GetMembers("TestProperty").OfType<IPropertySymbol>().First();

		var model = new BindablePropertyModel(
			"TestProperty",
			"string",
			"string",
			"TestClass",
			"Microsoft.Maui.Controls.BindingMode.OneWay",
			"null",
			"null",
			"null",
			"null",
			"null",
			string.Empty,
			true, // IsReadOnlyBindableProperty
			string.Empty, // SetterAccessibility
			false,
			"null",
			null
		);

		// Act
		var bindablePropertyName = model.BindablePropertyName;

		// Assert
		Assert.Equal("TestPropertyProperty", bindablePropertyName);
	}

	[Fact]
	public void BindablePropertyModel_WithAllParameters_StoresCorrectValues()
	{
		// Arrange
		var compilation = CreateCompilation("public class TestClass { public string TestProperty { get; set; } }");
		var typeSymbol = compilation.GetTypeByMetadataName("TestClass")!;
		var propertySymbol = typeSymbol.GetMembers("TestProperty").OfType<IPropertySymbol>().First();

		const string propertyName = "TestProperty";
		const string defaultBindingMode = "Microsoft.Maui.Controls.BindingMode.TwoWay";
		const string validateValueMethodName = "ValidateValue";
		const string propertyChangedMethodName = "OnPropertyChanged";
		const string propertyChangingMethodName = "OnPropertyChanging";
		const string coerceValueMethodName = "CoerceValue";
		const string defaultValueCreatorMethodName = "CreateDefaultValue";
		const string newKeywordText = "new ";
		const bool hasInitializer = false;
		const string propertyAccessibility = "public";

		// Act
		var model = new BindablePropertyModel(
			propertyName,
			"string",
			"string",
			"TestClass",
			defaultBindingMode,
			validateValueMethodName,
			propertyChangedMethodName,
			propertyChangingMethodName,
			coerceValueMethodName,
			defaultValueCreatorMethodName,
			newKeywordText,
			true, // IsReadOnlyBindableProperty
			string.Empty, // SetterAccessibility
			hasInitializer,
			propertyAccessibility,
			null
		);

		// Assert
		Assert.Equal(propertyName, model.PropertyName);
		Assert.Equal("string", model.ReturnTypeName);
		Assert.Equal("string", model.NonNullableReturnTypeName);
		Assert.Equal("TestClass", model.DeclaringTypeName);
		Assert.Equal(defaultBindingMode, model.DefaultBindingMode);
		Assert.Equal(validateValueMethodName, model.ValidateValueMethodName);
		Assert.Equal(propertyChangedMethodName, model.PropertyChangedMethodName);
		Assert.Equal(propertyChangingMethodName, model.PropertyChangingMethodName);
		Assert.Equal(coerceValueMethodName, model.CoerceValueMethodName);
		Assert.Equal(defaultValueCreatorMethodName, model.DefaultValueCreatorMethodName);
		Assert.Equal(newKeywordText, model.NewKeywordText);
		Assert.Equal(hasInitializer, model.HasInitializer);
		Assert.Equal("TestPropertyProperty", model.BindablePropertyName);
		Assert.Equal(defaultValueCreatorMethodName, model.EffectiveDefaultValueCreatorMethodName);
		Assert.Equal("IsInitializingTestProperty", model.InitializingPropertyName);
		Assert.Equal(propertyAccessibility, model.PropertyAccessibility);
	}

	[Fact]
	public void ClassInformation_WithAllParameters_StoresCorrectValues()
	{
		// Arrange
		const string className = "TestClass";
		const string declaredAccessibility = "public";
		const string containingNamespace = "TestNamespace";

		// Act
		var classInfo = new ClassInformation(className, declaredAccessibility, containingNamespace);

		// Assert
		Assert.Equal(className, classInfo.ClassName);
		Assert.Equal(declaredAccessibility, classInfo.DeclaredAccessibility);
		Assert.Equal(containingNamespace, classInfo.ContainingNamespace);
	}

	[Fact]
	public void SemanticValues_WithClassInfoAndProperties_StoresCorrectValues()
	{
		// Arrange
		var compilation = CreateCompilation("public class TestClass { public string TestProperty { get; set; } }");
		var typeSymbol = compilation.GetTypeByMetadataName("TestClass")!;
		var propertySymbol = typeSymbol.GetMembers("TestProperty").OfType<IPropertySymbol>().First();

		var classInfo = new ClassInformation("TestClass", "public", "TestNamespace");
		var bindableProperty = new BindablePropertyModel(
			"TestProperty",
			"string",
			"string",
			"TestClass",
			"Microsoft.Maui.Controls.BindingMode.OneWay",
			"null",
			"null",
			"null",
			"null",
			"null",
			string.Empty,
			true, // IsReadOnlyBindableProperty
			string.Empty, // SetterAccessibilityText
			false,
			"public",
			null
		);

		var bindableProperties = new[] { bindableProperty }.ToImmutableArray();

		// Act
		var semanticValues = new BindablePropertySemanticValues(classInfo, bindableProperties);

		// Assert
		Assert.Equal(classInfo, semanticValues.ClassInformation);
		Assert.Equal(bindableProperties, semanticValues.BindableProperties);
		Assert.Single(semanticValues.BindableProperties);
	}

	[Fact]
	public void BindablePropertyName_WithInitializer_ReturnsCorrectEffectiveDefaultValueCreatorMethodName()
	{
		// Arrange
		var compilation = CreateCompilation(
			/* language=C#-test */
			//lang=csharp
			"""
			public class TestClass { public string TestProperty { get; set; } = "Initial Value"; }");
			""");
		var typeSymbol = compilation.GetTypeByMetadataName("TestClass")!;
		var propertySymbol = typeSymbol.GetMembers("TestProperty").OfType<IPropertySymbol>().First();

		const string propertyName = "TestProperty";
		const bool hasInitializer = true;

		var model = new BindablePropertyModel(
			propertyName,
			"string",
			"string",
			"TestClass",
			"Microsoft.Maui.Controls.BindingMode.OneWay",
			"null",
			"null",
			"null",
			"null",
			"null",
			string.Empty,
			true,
			string.Empty,
			hasInitializer,
			"public",
			null
		);

		// Act
		var effectiveDefaultValueCreatorMethodName = model.EffectiveDefaultValueCreatorMethodName;

		// Assert
		Assert.Equal("CreateDefault" + propertyName, effectiveDefaultValueCreatorMethodName);
	}

	[Fact]
	public void BindablePropertyName_WithInitializerAndDefaulValueCreator_ReturnsCorrectEffectiveDefaultValueCreatorMethodName()
	{
		// Arrange
		var compilation = CreateCompilation(
			/* language=C#-test */
			//lang=csharp
			"""
			public class TestClass { public string TestProperty { get; set; } = "Initial Value"; }
			""");
		var typeSymbol = compilation.GetTypeByMetadataName("TestClass")!;
		var propertySymbol = typeSymbol.GetMembers("TestProperty").OfType<IPropertySymbol>().First();

		const string propertyName = "TestProperty";
		const bool hasInitializer = true;

		var model = new BindablePropertyModel(
			propertyName,
			"string",
			"string",
			"TestClass",
			"Microsoft.Maui.Controls.BindingMode.OneWay",
			"null",
			"null",
			"null",
			"null",
			"CreateTextDefaultValue",
			string.Empty,
			true,
			string.Empty,
			hasInitializer,
			"public",
			null
		);

		// Act
		var effectiveDefaultValueCreatorMethodName = model.EffectiveDefaultValueCreatorMethodName;

		// Assert
		Assert.Equal("CreateTextDefaultValue", effectiveDefaultValueCreatorMethodName);
	}

	[Theory]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void BindablePropertyKeyName_IsCultureInvariant(string cultureName)
	{
		var originalCulture = CultureInfo.CurrentCulture;
		try
		{
			// The generators run inside the app developer's compiler, so a Turkish machine must not turn "IsBusy" into "ısBusyPropertyKey".
			CultureInfo.CurrentCulture = new CultureInfo(cultureName);

			var compilation = CreateCompilation("public class TestClass { public bool IsBusy { get; set; } }");
			var typeSymbol = compilation.GetTypeByMetadataName("TestClass") ?? throw new InvalidOperationException("TestClass was not found");
			var propertySymbol = typeSymbol.GetMembers("IsBusy").OfType<IPropertySymbol>().First();

			var model = new BindablePropertyModel("IsBusy", "bool", "bool", "TestClass", "Microsoft.Maui.Controls.BindingMode.OneWay", "null", "null", "null", "null", "null", string.Empty, true, string.Empty, false, "public", null);
			var attachedModel = new AttachedBindablePropertyModel("IsBusy", "bool", "bool", "global::System.Boolean", "TestClass", "null", "Microsoft.Maui.Controls.BindingMode.OneWay", "null", "null", "null", "null", "null", null, null, "public", false, null, null, null, true);

			Assert.Equal("isBusyPropertyKey", model.BindablePropertyKeyName);
			Assert.Equal("isBusyPropertyKey", attachedModel.BindablePropertyKeyName);
		}
		finally
		{
			CultureInfo.CurrentCulture = originalCulture;
		}
	}

	static Compilation CreateCompilation(string source)
	{
		var syntaxTree = CSharpSyntaxTree.ParseText(source);
		var references = new[]
		{
			MetadataReference.CreateFromFile(typeof(object).Assembly.Location)
		};

		return CSharpCompilation.Create(
			"TestAssembly",
			[syntaxTree],
			references,
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
	}
}