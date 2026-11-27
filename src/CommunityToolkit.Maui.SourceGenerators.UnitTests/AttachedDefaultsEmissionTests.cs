using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class AttachedDefaultsEmissionTests : BaseTest
{
	const string customDocumentationSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Docs;

		[AttachedBindableProperty<int>("Plain",
			BindablePropertyXmlDocumentation = "<summary>Property without slashes</summary>",
			GetterMethodXmlDocumentation = "<summary>\nGetter\nwithout slashes\n</summary>",
			SetterMethodXmlDocumentation = "/// <summary>Already prefixed</summary>")]
		[AttachedBindableProperty<int>("ReadOnlyOne",
			SetterAccessibility = AccessModifier.Private,
			BindablePropertyXmlDocumentation = "<summary>Read-only without slashes</summary>")]
		public partial class DocsHost : View
		{
		}
		""";

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void CustomDocumentationWithoutSlashes_CompilesWithoutDiagnostics(string cultureName)
	{
		GeneratedCodeCompilation.AssertCompilesCleanly(customDocumentationSource, cultureName, "DocsHost");
	}

	[Fact]
	public void CustomDocumentationWithoutSlashes_GetsTheCommentPrefixOnEveryLine()
	{
		var source = GeneratedCodeCompilation.Run(customDocumentationSource, "", TestContext.Current.CancellationToken).GetSource("DocsHost.g.cs");

		Assert.Contains("/// <summary>Property without slashes</summary>", source, StringComparison.Ordinal);
		Assert.Contains("/// Getter", source, StringComparison.Ordinal);
		Assert.Contains("/// without slashes", source, StringComparison.Ordinal);
		Assert.Contains("/// <summary>Already prefixed</summary>", source, StringComparison.Ordinal);
		Assert.DoesNotContain("/// ///", source, StringComparison.Ordinal);
	}

	const string defaultsSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Defaults;

		#pragma warning disable CS8714
		[AttachedBindableProperty<double>("NegativeZero", DefaultValue = -0.0)]
		[AttachedBindableProperty<object>("BoxedNegativeZero", DefaultValue = -0.0)]
		[AttachedBindableProperty<float>("NegativeFloatZero", DefaultValue = -0f)]
		[AttachedBindableProperty<double[]>("Zeros", DefaultValue = new[] { -0.0, 0.0 })]
		[AttachedBindableProperty<string[]>("Names", DefaultValue = new[] { "a" })]
		[AttachedBindableProperty<object[]>("Boxed", DefaultValue = new object[] { "a" })]
		[AttachedBindableProperty<string[]>("ReadOnlyNames", DefaultValue = new[] { "a" }, SetterAccessibility = AccessModifier.Private)]
		[AttachedBindableProperty<string[]>("Created", DefaultValue = new[] { "a" }, DefaultValueCreatorMethodName = nameof(Create))]
		[AttachedBindableProperty<string[]>("Empty", DefaultValue = new string[0])]
		[AttachedBindableProperty<int>("ViaFlag", IsNullable = true)]
		[AttachedBindableProperty<int?>("ViaType")]
		[AttachedBindableProperty<string>("Text", IsNullable = true)]
		public partial class DefaultsHost : View
		{
			static object Create(BindableObject bindable) => new[] { "created" };
		}
		#pragma warning restore CS8714
		""";

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void GeneratedCode_CompilesWithoutDiagnostics_ForDefaultsHost(string cultureName)
	{
		GeneratedCodeCompilation.AssertCompilesCleanly(defaultsSource, cultureName, "DefaultsHost");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void NegativeZeroDefaults_AreEmittedWithTheirSign(string cultureName)
	{
		var source = GeneratedCodeCompilation.Run(defaultsSource, cultureName, TestContext.Current.CancellationToken).GetSource("DefaultsHost.g.cs");

		Assert.Contains("(double)(-0.0)", source, StringComparison.Ordinal);
		Assert.Contains("(float)(-0f)", source, StringComparison.Ordinal);
		Assert.Contains("(object)(double)(-0.0)", source, StringComparison.Ordinal);
		Assert.Contains("new double[] { -0.0, 0 }", source, StringComparison.Ordinal);
	}

	[Fact]
	public void NonEmptyArrayDefaults_GetACreatorThatBuildsAFreshArray()
	{
		var source = GeneratedCodeCompilation.Run(defaultsSource, "", TestContext.Current.CancellationToken).GetSource("DefaultsHost.g.cs");

		Assert.Contains("static _ => new string[] { \"a\" }", source, StringComparison.Ordinal);
		Assert.Contains("static _ => new object[] { \"a\" }", source, StringComparison.Ordinal);
		Assert.Contains("static _ => new double[] { -0.0, 0 }", source, StringComparison.Ordinal);
		Assert.Equal(1, CountOccurrences(source, "null, null, null, null, Create)"));
	}

	static int CountOccurrences(string text, string fragment) => text.Split([fragment], StringSplitOptions.None).Length - 1;

	[Fact]
	public void EmptyArrayDefault_GetsNoCreator()
	{
		var source = GeneratedCodeCompilation.Run(defaultsSource, "", TestContext.Current.CancellationToken).GetSource("DefaultsHost.g.cs");

		Assert.DoesNotContain("static _ => (string[])[]", source, StringComparison.Ordinal);
	}

	[Fact]
	public void NullableValueTypes_RegisterTheNullableTypeOnlyForValueTypes()
	{
		var source = GeneratedCodeCompilation.Run(defaultsSource, "", TestContext.Current.CancellationToken).GetSource("DefaultsHost.g.cs");

		var sourceWithoutSpaces = source.Replace(" ", string.Empty, StringComparison.Ordinal);
		Assert.Contains("\"ViaFlag\",typeof(int?)", sourceWithoutSpaces, StringComparison.Ordinal);
		Assert.Contains("\"ViaType\",typeof(int?)", sourceWithoutSpaces, StringComparison.Ordinal);
		Assert.Contains("\"Text\", typeof(string)", source, StringComparison.Ordinal);
	}

	[Fact]
	public void GeneratedAccessors_RejectANullBindable()
	{
		var source = GeneratedCodeCompilation.Run(defaultsSource, "", TestContext.Current.CancellationToken).GetSource("DefaultsHost.g.cs");

		Assert.Contains("global::System.ArgumentNullException.ThrowIfNull(bindable);", source, StringComparison.Ordinal);
	}

	const string fileLocalTypeofSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace FileLocalDefaults;

		file class Secret
		{
		}

		[AttachedBindableProperty<System.Type>("Kind", DefaultValue = typeof(Secret))]
		[AttachedBindableProperty<object>("BoxedKind", DefaultValue = typeof(Secret))]
		[AttachedBindableProperty<System.Type[]>("Kinds", DefaultValue = new[] { typeof(Secret) })]
		public partial class FileLocalTypeofHost : View
		{
		}
		""";

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void FileLocalTypeInDefault_IsReportedOnTheAttribute_InsteadOfBreakingTheGeneratedFile(string cultureName)
	{
		var result = GeneratedCodeCompilation.Run(fileLocalTypeofSource, cultureName, TestContext.Current.CancellationToken);

		Assert.Equal(3, result.AllDiagnostics.Count(static diagnostic => diagnostic.Id is "MCTSG028"));
		Assert.DoesNotContain(result.Diagnostics, static diagnostic => diagnostic.Contains("CS0234", StringComparison.Ordinal));
	}
}