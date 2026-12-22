using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// XAML code-behind may leave out its base class, because the XAML source generator writes it in another part of the class (https://github.com/CommunityToolkit/Maui/issues/3567).
/// No source generator sees another one's output, so the toolkit generator must generate the property without knowing the base class.
/// </summary>
public class BindablePropertyBaseClassFromAnotherGeneratorTests
{
	const string sourceHeader =
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		""";

	const string contentViewPart = "namespace Probe; partial class Card : global::Microsoft.Maui.Controls.ContentView { }";

	const string cardBaseSource =
		"""
		public class CardBase : ContentView
		{
			protected static void OnCaptionChanged(BindableObject bindable, object oldValue, object newValue) { }
		}

		""";

	static readonly Dictionary<string, (string Source, string OtherGeneratorSource)> hostsWhoseBaseClassIsGenerated = new(StringComparer.Ordinal)
	{
		["ReadWrite"] = ("public partial class Card { [BindableProperty] public partial string Caption { get; set; } }", contentViewPart),
		["ConstantInitializer"] = ("public partial class Card { [BindableProperty] public partial string Caption { get; set; } = \"text\"; }", contentViewPart),
		["InitializerPerInstance"] = ("public partial class Card { [BindableProperty] public partial System.Collections.Generic.List<string> Caption { get; set; } = new(); }", contentViewPart),
		["VirtualInitializerPerInstance"] = ("public partial class Card { [BindableProperty] public virtual partial System.Collections.Generic.List<string> Caption { get; set; } = new(); }", contentViewPart),
		["PrivateSetter"] = ("public partial class Card { [BindableProperty] public partial string Caption { get; private set; } }", contentViewPart),
		["GetOnly"] = ("public partial class Card { [BindableProperty] public partial string Caption { get; } }", contentViewPart),
		["Dynamic"] = ("public partial class Card { [BindableProperty] public partial dynamic Caption { get; set; } }", contentViewPart),
		["DeclaredField"] = ("public partial class Card { public static readonly BindableProperty CaptionProperty; [BindableProperty] public partial string Caption { get; set; } }", contentViewPart),
		["DeclaredFieldWithFactory"] = ("public partial class Card { public static readonly BindableProperty CaptionProperty = CreateCaptionProperty(); [BindableProperty] public partial string Caption { get; set; } }", contentViewPart),
		["DeclaredFieldsOfBothGenerators"] = ("[AttachedBindableProperty<int>(\"Rank\")] public partial class Card { public static readonly BindableProperty CaptionProperty; public static readonly BindableProperty RankProperty; [BindableProperty] public partial string Caption { get; set; } }", contentViewPart),
		["OnlyAnInterfaceInTheBaseList"] = ("public interface ICard { string Caption { get; } } public partial class Card : ICard { [BindableProperty] public partial string Caption { get; set; } }", contentViewPart),
		["CallbackInTheBaseClass"] = (cardBaseSource + "public partial class Card { [BindableProperty(PropertyChangedMethodName = \"OnCaptionChanged\")] public partial string Caption { get; set; } }", "namespace Probe; partial class Card : CardBase { }"),
		["CallbackInTheBaseClassNamedWithNameof"] = (cardBaseSource + "public partial class Card { [BindableProperty(PropertyChangedMethodName = nameof(OnCaptionChanged))] public partial string Caption { get; set; } }", "namespace Probe; partial class Card : CardBase { }"),
		["GenericHost"] = ("public partial class Card<T> { [BindableProperty] public partial T Caption { get; set; } }", "namespace Probe; partial class Card<T> : global::Microsoft.Maui.Controls.ContentView { }"),
		["DerivedFromAHostWhoseBaseClassIsGenerated"] = ("public partial class CardRoot { } public partial class Card : CardRoot { [BindableProperty] public partial string Caption { get; set; } }", "namespace Probe; partial class CardRoot : global::Microsoft.Maui.Controls.ContentView { }"),
		["NestedHost"] = ("public partial class Outer { public partial class Card { [BindableProperty] public partial string Caption { get; set; } } }", "namespace Probe; partial class Outer { partial class Card : global::Microsoft.Maui.Controls.ContentView { } }"),
	};

	public static TheoryData<string> HostShapesWhoseBaseClassIsGenerated => [.. hostsWhoseBaseClassIsGenerated.Keys];

	[Theory]
	[CultureMemberData(nameof(HostShapesWhoseBaseClassIsGenerated))]
	public void BaseClassWrittenByAnotherGenerator_GeneratesThePropertyWithoutDiagnostics(string cultureName, string hostShape)
	{
		// Arrange
		var (hostSource, otherGeneratorSource) = hostsWhoseBaseClassIsGenerated[hostShape];

		// Act
		var shipped = Run(hostSource, otherGeneratorSource, cultureName);
		var strict = Run(hostSource, otherGeneratorSource, cultureName, isStrict: true);

		// Assert
		var generatedSource = GetBindablePropertyGeneratorSource(shipped);
		Assert.Contains("global::Microsoft.Maui.Controls.BindableProperty.Create", generatedSource, StringComparison.Ordinal);
		Assert.DoesNotContain("throw null!", generatedSource, StringComparison.Ordinal);
		Assert.Empty(shipped.Diagnostics);
		Assert.Empty(strict.Findings.Where(static finding => finding.Id is not ("CS0108" or "CS0109" or "CS9258")).Select(static finding => finding.Text));
		Assert.DoesNotContain(shipped.AllDiagnostics, static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal));
	}

	static readonly Dictionary<string, (string Source, string OtherGeneratorSource)> hostsThatNeverBecomeABindableObject = new(StringComparer.Ordinal)
	{
		["NoGeneratedBaseClass"] = ("public partial class Card { [BindableProperty] public partial string Caption { get; set; } }", "namespace Probe; partial class Card { }"),
		["AnotherGeneratedBaseClass"] = ("public partial class Card { [BindableProperty] public partial string Caption { get; set; } }", "namespace Probe; partial class Card : global::System.Collections.ArrayList { }"),
		["SealedWithInitializerPerInstance"] = ("public sealed partial class Card { [BindableProperty] public partial System.Collections.Generic.List<string> Caption { get; set; } = new(); }", "namespace Probe; partial class Card { }"),
		["PrivateSetter"] = ("public partial class Card { [BindableProperty] public partial string Caption { get; private set; } }", "namespace Probe; partial class Card { }"),
		["ImplementedByTheUser"] = ("public partial class Card { [BindableProperty] public partial string Caption { get; set; } } partial class Card { public partial string Caption { get => string.Empty; set { } } }", "namespace Probe; partial class Card { }"),
		["DerivedFromAPartialClass"] = ("public partial class CardRoot { } public partial class Card : CardRoot { [BindableProperty] public partial string Caption { get; set; } }", "namespace Probe; partial class CardRoot { }"),
	};

	public static TheoryData<string> HostShapesThatNeverBecomeABindableObject => [.. hostsThatNeverBecomeABindableObject.Keys];

	[Theory]
	[CultureMemberData(nameof(HostShapesThatNeverBecomeABindableObject))]
	public void NoBindableObjectBaseClassFromAnotherGenerator_ReportsOnlyMCTSG037(string cultureName, string hostShape)
	{
		// Arrange
		var (hostSource, otherGeneratorSource) = hostsThatNeverBecomeABindableObject[hostShape];

		// Act
		var result = Run(hostSource, otherGeneratorSource, cultureName);

		// Assert
		var error = Assert.Single(result.CommandLineBuildDiagnostics, static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error);
		Assert.Equal("MCTSG037", error.Id);
		Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, error.FilePath);
	}

	static readonly Dictionary<string, string> hostsThatNoGeneratorCanGiveABaseClass = new(StringComparer.Ordinal)
	{
		["BaseClassFromAReferencedAssembly"] = "public partial class Card : System.Collections.ArrayList { [BindableProperty] public partial string Caption { get; set; } }",
		["BaseClassThatIsNotPartial"] = "public class CardRoot { } public partial class Card : CardRoot { [BindableProperty] public partial string Caption { get; set; } }",
		["Struct"] = "public partial struct Card { [BindableProperty] public partial string Caption { get; set; } }",
		["Record"] = "public partial record Card { [BindableProperty] public partial string Caption { get; set; } }",
	};

	public static TheoryData<string> HostShapesThatNoGeneratorCanGiveABaseClass => [.. hostsThatNoGeneratorCanGiveABaseClass.Keys];

	[Theory]
	[CultureMemberData(nameof(HostShapesThatNoGeneratorCanGiveABaseClass))]
	public void BaseClassThatNoGeneratorCanAdd_SkipsThePropertyAndReportsMCTSG037(string cultureName, string hostShape)
	{
		// Arrange
		var hostSource = hostsThatNoGeneratorCanGiveABaseClass[hostShape];

		// Act
		var result = GeneratedCodeCompilation.Run(sourceHeader + hostSource, cultureName, TestContext.Current.CancellationToken);

		// Assert
		Assert.DoesNotContain("BindableProperty.Create", GetBindablePropertyGeneratorSource(result), StringComparison.Ordinal);
		var error = Assert.Single(result.CommandLineBuildDiagnostics, static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error);
		Assert.Equal("MCTSG037", error.Id);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void StaticPropertyOfAHostWhoseBaseClassIsGenerated_ReportsOnlyItsOwnDiagnostic(string cultureName)
	{
		// Arrange
		const string hostSource = "public partial class Card { [BindableProperty] public static partial string Caption { get; set; } }";

		// Act
		var result = Run(hostSource, contentViewPart, cultureName);

		// Assert
		var error = Assert.Single(result.CommandLineBuildDiagnostics, static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error);
		Assert.Equal("MCTSG017", error.Id);
	}

	[Fact]
	public void KnownBaseClass_KeepsTheGeneratedCodeFreeOfCasts()
	{
		// Arrange
		const string hostSource = "public partial class Card : ContentView { [BindableProperty] public partial System.Collections.Generic.List<string> Caption { get; set; } = new(); }";

		// Act
		var result = GeneratedCodeCompilation.Run(sourceHeader + hostSource, string.Empty, TestContext.Current.CancellationToken);

		// Assert
		Assert.DoesNotContain("(object)", GetBindablePropertyGeneratorSource(result), StringComparison.Ordinal);
	}

	static GeneratedCodeResult Run(string hostSource, string otherGeneratorSource, string cultureName, bool isStrict = false) =>
		GeneratedCodeCompilation.Run(sourceHeader + hostSource, cultureName, TestContext.Current.CancellationToken, isStrict: isStrict, extraGenerators: [new OtherPartGenerator(otherGeneratorSource)]);

	static string GetBindablePropertyGeneratorSource(GeneratedCodeResult result) =>
		result.Sources.Single(static pair => pair.Key.StartsWith("CommunityToolkit.Maui.SourceGenerators.BindablePropertyAttributeSourceGenerator/", StringComparison.Ordinal)).Value;

	// Post-initialization output is visible to other generators, so the part is a regular source output, like the one of the XAML source generator.
	sealed class OtherPartGenerator(string source) : IIncrementalGenerator
	{
		public void Initialize(IncrementalGeneratorInitializationContext context) =>
			context.RegisterSourceOutput(context.CompilationProvider, (productionContext, _) => productionContext.AddSource("OtherPart.g.cs", SourceText.From(source, Encoding.UTF8)));
	}
}
