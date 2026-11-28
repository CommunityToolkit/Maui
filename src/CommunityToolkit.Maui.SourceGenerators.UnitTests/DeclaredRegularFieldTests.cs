using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class DeclaredRegularFieldTests
{
	const string fieldWithoutInitializerSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		public partial class PlainHost : BindableObject
		{
			public static readonly BindableProperty CaptionProperty;

			[BindableProperty]
			public partial string Caption { get; set; }
		}
		""";

	const string fieldWithInitializerSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		public partial class InitializedHost : BindableObject
		{
			static InitializedHost()
			{
			}

			public static readonly BindableProperty CaptionProperty = CreateCaptionProperty();

			[BindableProperty]
			public partial string Caption { get; set; }
		}
		""";

	const string privateSetterSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		public partial class PrivateSetHost : BindableObject
		{
			public static readonly BindableProperty ScoreProperty;

			[BindableProperty]
			public partial int Score { get; private set; }

			public void Assign(int value) => Score = value;
		}
		""";

	const string getOnlySource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		public partial class GetOnlyHost : BindableObject
		{
			public static readonly BindableProperty ScoreProperty;

			[BindableProperty]
			public partial int Score { get; }
		}
		""";

	const string readOnlyWithInitializerSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		public partial class ReadOnlyInitializedHost : BindableObject
		{
			public static readonly BindableProperty ScoreProperty = CreateScoreProperty();

			[BindableProperty]
			public partial int Score { get; private set; }

			public void Assign(int value) => Score = value;
		}
		""";

	const string defaultsAndCallbacksSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		public partial class DefaultsHost : BindableObject
		{
			public static readonly BindableProperty CaptionProperty;
			public static readonly BindableProperty CountProperty = CreateCountProperty();
			public static readonly BindableProperty TagProperty;

			[BindableProperty]
			public partial string Caption { get; set; } = "hello";

			[BindableProperty(DefaultBindingMode = BindingMode.TwoWay, PropertyChangedMethodName = nameof(OnCountChanged))]
			public partial int Count { get; set; } = 7;

			[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateTag))]
			public partial object Tag { get; set; }

			static object CreateTag(BindableObject bindable) => new object();

			static void OnCountChanged(BindableObject bindable, object oldValue, object newValue)
			{
			}
		}
		""";

	const string internalPropertySource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		public partial class InternalHost : BindableObject
		{
			internal static readonly BindableProperty CaptionProperty;

			[BindableProperty]
			internal partial string Caption { get; set; }
		}
		""";

	const string genericNestedSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		public partial class Outer
		{
			public partial class Inner<T> : BindableObject
			{
				public static readonly BindableProperty ItemProperty;
				public static readonly BindableProperty CountProperty = CreateCountProperty();

				[BindableProperty]
				public partial T? Item { get; set; }

				[BindableProperty]
				public partial int Count { get; set; }
			}
		}
		""";

	const string mixedHostSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		[AttachedBindableProperty<int>("Level")]
		public partial class MixedHost : BindableObject
		{
			public static readonly BindableProperty LevelProperty;
			public static partial int GetLevel(BindableObject bindable);

			public static readonly BindableProperty CaptionProperty;

			[BindableProperty]
			public partial string Caption { get; set; }
		}
		""";

	const string mixedHostReadOnlyAttachedSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		[AttachedBindableProperty<int>("Stage", SetterAccessibility = AccessModifier.Private)]
		public partial class MixedReadOnlyHost : BindableObject
		{
			public static readonly BindableProperty StageProperty;
			public static partial int GetStage(BindableObject bindable);

			public static readonly BindableProperty ScoreProperty;

			[BindableProperty]
			public partial int Score { get; private set; }
		}
		""";

	const string initializedRegularWithUndeclaredAttachedSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		[AttachedBindableProperty<int>("Level")]
		public partial class FactoryRegularHost : BindableObject
		{
			public static readonly BindableProperty LevelProperty;
			public static partial int GetLevel(BindableObject bindable);

			public static readonly BindableProperty CaptionProperty = CreateCaptionProperty();

			[BindableProperty]
			public partial string Caption { get; set; }
		}
		""";

	const string declaredAndUndeclaredSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		public partial class HalfDeclaredHost : BindableObject
		{
			public static readonly BindableProperty CaptionProperty;

			[BindableProperty]
			public partial string Caption { get; set; }

			[BindableProperty]
			public partial int Score { get; set; }
		}
		""";

	const string userDefinedCastSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		public readonly struct Token
		{
			public static explicit operator Token(string value) => default;
		}

		public partial class CastHost : BindableObject
		{
			public static readonly BindableProperty TokenValueProperty;

			[BindableProperty]
			public partial Token TokenValue { get; set; } = (Token)"x";
		}
		""";

	[Theory]
	[InlineData(fieldWithoutInitializerSource, "PlainHost")]
	[InlineData(fieldWithInitializerSource, "InitializedHost")]
	[InlineData(privateSetterSource, "PrivateSetHost")]
	[InlineData(getOnlySource, "GetOnlyHost")]
	[InlineData(readOnlyWithInitializerSource, "ReadOnlyInitializedHost")]
	[InlineData(defaultsAndCallbacksSource, "DefaultsHost")]
	[InlineData(internalPropertySource, "InternalHost")]
	[InlineData(genericNestedSource, "Outer")]
	[InlineData(mixedHostSource, "MixedHost")]
	[InlineData(mixedHostReadOnlyAttachedSource, "MixedReadOnlyHost")]
	[InlineData(initializedRegularWithUndeclaredAttachedSource, "FactoryRegularHost")]
	[InlineData(declaredAndUndeclaredSource, "HalfDeclaredHost")]
	[InlineData(userDefinedCastSource, "CastHost")]
	public void DeclaredField_CompilesCleanlyInEveryCulture(string source, string hostName)
	{
		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			GeneratedCodeCompilation.AssertCompilesCleanly(source, cultureName, hostName);
		}
	}

	[Fact]
	public void DeclaredFieldWithoutInitializer_IsAssignedInAStaticConstructorAndNotRedeclared()
	{
		var source = GetGenerated(fieldWithoutInitializerSource, "PlainHost");

		Assert.Contains("static PlainHost()", source, StringComparison.Ordinal);
		Assert.Contains("CaptionProperty = global::Microsoft.Maui.Controls.BindableProperty.Create(\"Caption\"", source, StringComparison.Ordinal);
		Assert.DoesNotContain("static readonly global::Microsoft.Maui.Controls.BindableProperty CaptionProperty", source, StringComparison.Ordinal);
		Assert.Contains("GetValue(CaptionProperty)", source, StringComparison.Ordinal);
	}

	[Fact]
	public void DeclaredFieldWithInitializer_GetsAFactoryAndNoStaticConstructor()
	{
		var source = GetGenerated(fieldWithInitializerSource, "InitializedHost");

		Assert.Contains("BindableProperty CreateCaptionProperty() =>", source, StringComparison.Ordinal);
		Assert.DoesNotContain("static InitializedHost()", source, StringComparison.Ordinal);
		Assert.DoesNotContain("static readonly global::Microsoft.Maui.Controls.BindableProperty CaptionProperty", source, StringComparison.Ordinal);
	}

	[Fact]
	public void DeclaredReadOnlyField_IsAssignedFromTheKeyAndTheSetterUsesTheKey()
	{
		var source = GetGenerated(privateSetterSource, "PrivateSetHost");

		Assert.Contains("ScoreProperty = scorePropertyKey.BindableProperty;", source, StringComparison.Ordinal);
		Assert.Contains("SetValue(scorePropertyKey, value)", source, StringComparison.Ordinal);
		Assert.Contains("static readonly global::Microsoft.Maui.Controls.BindablePropertyKey scorePropertyKey", source, StringComparison.Ordinal);
		Assert.DoesNotContain("static readonly global::Microsoft.Maui.Controls.BindableProperty ScoreProperty", source, StringComparison.Ordinal);
	}

	[Fact]
	public void DeclaredGetOnlyField_IsAssignedFromTheKey()
	{
		var source = GetGenerated(getOnlySource, "GetOnlyHost");

		Assert.Contains("static GetOnlyHost()", source, StringComparison.Ordinal);
		Assert.Contains("ScoreProperty = scorePropertyKey.BindableProperty;", source, StringComparison.Ordinal);
		Assert.DoesNotContain("static readonly global::Microsoft.Maui.Controls.BindableProperty ScoreProperty", source, StringComparison.Ordinal);
	}

	[Fact]
	public void DeclaredReadOnlyFieldWithInitializer_FactoryCreatesTheKeyAndNeedsNoStaticConstructor()
	{
		var source = GetGenerated(readOnlyWithInitializerSource, "ReadOnlyInitializedHost");

		Assert.Contains("class __ScorePropertyKeyHolder", source, StringComparison.Ordinal);
		Assert.Contains("BindablePropertyKey Key = global::Microsoft.Maui.Controls.BindableProperty.CreateReadOnly(\"Score\"", source, StringComparison.Ordinal);
		Assert.Contains("BindableProperty CreateScoreProperty() => scorePropertyKey.BindableProperty;", source, StringComparison.Ordinal);
		Assert.DoesNotContain("static ReadOnlyInitializedHost()", source, StringComparison.Ordinal);
		Assert.DoesNotContain("static readonly global::Microsoft.Maui.Controls.BindablePropertyKey scorePropertyKey", source, StringComparison.Ordinal);
	}

	[Fact]
	public void DefaultsAndCallbacks_FlowIntoTheDeclaredFieldsFactoryAndConstructor()
	{
		var source = GetGenerated(defaultsAndCallbacksSource, "DefaultsHost");

		Assert.Contains("CaptionProperty = global::Microsoft.Maui.Controls.BindableProperty.Create(\"Caption\", typeof(string), typeof(global::Declared.DefaultsHost), \"hello\"", source, StringComparison.Ordinal);
		Assert.Contains("CreateCountProperty() =>", source, StringComparison.Ordinal);
		Assert.Contains("(global::Microsoft.Maui.Controls.BindingMode)1", source, StringComparison.Ordinal);
		Assert.Contains("OnCountChanged", source, StringComparison.Ordinal);
		Assert.Contains("CreateTag", source, StringComparison.Ordinal);
	}

	[Fact]
	public void NestedAndGenericHost_AssignsTheFieldInTheHostsOwnStaticConstructor()
	{
		var source = DeclaredFieldTestHelpers.GetAllGeneratedInEveryCulture(genericNestedSource);

		Assert.Contains("static Inner()", source, StringComparison.Ordinal);
		Assert.Contains("ItemProperty = global::Microsoft.Maui.Controls.BindableProperty.Create(\"Item\"", source, StringComparison.Ordinal);
		Assert.Contains("CreateCountProperty() =>", source, StringComparison.Ordinal);
	}

	[Fact]
	public void HostWithBothGenerators_GetsExactlyOneStaticConstructorThatAssignsBothKindsOfField()
	{
		var all = DeclaredFieldTestHelpers.GetAllGeneratedInEveryCulture(mixedHostSource);

		Assert.Equal(1, CountOccurrences(all, "static MixedHost()"));
		Assert.Contains("CaptionProperty = global::Microsoft.Maui.Controls.BindableProperty.Create(\"Caption\"", all, StringComparison.Ordinal);
		Assert.Contains("LevelProperty = CreateLevelProperty();", all, StringComparison.Ordinal);
		Assert.Contains("BindableProperty CreateLevelProperty() =>", all, StringComparison.Ordinal);
	}

	[Fact]
	public void HostWithAnInitializedRegularFieldAndAnAttachedField_LetsTheAttachedGeneratorWriteTheStaticConstructor()
	{
		var all = DeclaredFieldTestHelpers.GetAllGeneratedInEveryCulture(initializedRegularWithUndeclaredAttachedSource);

		Assert.Equal(1, CountOccurrences(all, "static FactoryRegularHost()"));
		Assert.Contains("LevelProperty = global::Microsoft.Maui.Controls.BindableProperty.CreateAttached(\"Level\"", all, StringComparison.Ordinal);
		Assert.DoesNotContain("CreateLevelProperty", all, StringComparison.Ordinal);
		Assert.Contains("BindableProperty CreateCaptionProperty() =>", all, StringComparison.Ordinal);
	}

	[Fact]
	public void PropertyWithoutADeclaredField_IsGeneratedAsBeforeNextToADeclaredOne()
	{
		var generated = GetGenerated(declaredAndUndeclaredSource, "HalfDeclaredHost");

		Assert.Contains("CaptionProperty = global::Microsoft.Maui.Controls.BindableProperty.Create(\"Caption\"", generated, StringComparison.Ordinal);
		Assert.Contains("public static readonly global::Microsoft.Maui.Controls.BindableProperty ScoreProperty = ", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void DeclaredFieldWithAUserDefinedCastDefault_UsesTheDefaultValueCreator()
	{
		var generated = GetGenerated(userDefinedCastSource, "CastHost");

		Assert.Contains("typeof(global::Declared.CastHost), null,", generated, StringComparison.Ordinal);
		Assert.Contains("CreateDefaultTokenValue", generated, StringComparison.Ordinal);
		Assert.Contains("TokenValueProperty = global::Microsoft.Maui.Controls.BindableProperty.Create(\"TokenValue\"", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void DeclaredFieldInAnotherFile_IsFoundAndAssigned()
	{
		const string propertyFile =
			/* language=C#-test */
			//lang=csharp
			"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Declared;

			public partial class SplitHost : BindableObject
			{
				[BindableProperty]
				public partial string Caption { get; set; }
			}
			""";
		const string fieldFile =
			/* language=C#-test */
			//lang=csharp
			"""
			using Microsoft.Maui.Controls;

			namespace Declared;

			public partial class SplitHost
			{
				public static readonly BindableProperty CaptionProperty;
			}
			""";

		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			var result = GeneratedCodeCompilation.Run([new UserSourceFile("SplitHost.cs", propertyFile), new UserSourceFile("SplitHost.Fields.cs", fieldFile)], cultureName, TestContext.Current.CancellationToken);

			Assert.Empty(result.Diagnostics);
			Assert.Contains("static SplitHost()", result.GetSource("SplitHost.g.cs"), StringComparison.Ordinal);
		}
	}

	[Fact]
	public void UndeclaredField_IsStillGeneratedAsBefore()
	{
		const string source =
			/* language=C#-test */
			//lang=csharp
			"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Declared;

			public partial class UndeclaredHost : BindableObject
			{
				[BindableProperty]
				public partial string Caption { get; set; }

				[BindableProperty]
				public partial int Score { get; private set; }
			}
			""";

		var generated = GetGenerated(source, "UndeclaredHost");

		Assert.Contains("public static readonly global::Microsoft.Maui.Controls.BindableProperty CaptionProperty = global::Microsoft.Maui.Controls.BindableProperty.Create(\"Caption\"", generated, StringComparison.Ordinal);
		Assert.Contains("static readonly global::Microsoft.Maui.Controls.BindablePropertyKey scorePropertyKey = global::Microsoft.Maui.Controls.BindableProperty.CreateReadOnly(\"Score\"", generated, StringComparison.Ordinal);
		Assert.Contains("public static readonly global::Microsoft.Maui.Controls.BindableProperty ScoreProperty = scorePropertyKey.BindableProperty;", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("static UndeclaredHost()", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("CreateCaptionProperty", generated, StringComparison.Ordinal);
	}

	static string GetGenerated(string source, string hostName) =>
		DeclaredFieldTestHelpers.GetGeneratedInEveryCulture(source, $"{hostName}.g.cs");

	static int CountOccurrences(string text, string value)
	{
		var count = 0;
		for (var index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
		{
			count++;
		}

		return count;
	}
}
