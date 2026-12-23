using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

// A callback string that holds code must mean in the generated file what it means in the developer's file.
public class InlineCallbackSymbolTests
{
	// Each row is a property of one host, so a failure names the property.
	static readonly (string PropertyName, string Code)[] codeForms =
	[
		("SimpleLambda", "(b, o, n) => ((Card)b).Refresh()"),
		("ParenthesizedLambda", "((b, o, n) => Apply(Status.Active))"),
		("StaticLambda", "static (b, o, n) => Apply(Status.Active)"),
		("AsyncLambda", "async (b, o, n) => { await System.Threading.Tasks.Task.Yield(); Apply(Status.Active); }"),
		("AnonymousMethod", "delegate(BindableObject b, object o, object n) { Apply(Status.Active); }"),
		("DelegateCreation", "new BindableProperty.BindingPropertyChangedDelegate((b, o, n) => Apply(Status.Active))"),
		("DelegateCreationFromAMethod", "new BindableProperty.BindingPropertyChangedDelegate(Changed<Status>)"),
		("CastLambda", "(BindableProperty.BindingPropertyChangedDelegate)((b, o, n) => Apply(Status.Active))"),
		("MethodGroupWithTypeArgument", "Changed<Status>"),
		("ImportedEnum", "(b, o, n) => Apply(Status.Active)"),
		("ObjectInitializer", "(b, o, n) => Apply(new Badge { Status = Status.Active })"),
		("NestedObjectInitializer", "(b, o, n) => Apply(new Badge { Inner = { Count = 2 } })"),
		("TargetTypedInitializer", "(b, o, n) => ((Card)b).Local = new() { Status = Status.Active }"),
		("WithExpression", "(b, o, n) => Apply(new Tag(1) with { Status = Status.Active })"),
		("CollectionExpression", "(b, o, n) => { System.Collections.Generic.List<Status> list = [Status.Active]; Apply(list); }"),
		("InterpolatedString", "(b, o, n) => Apply($\"{Palette.Primary}\")"),
		("InterpolatedStaticImport", "(b, o, n) => Apply($\"{Primary,5}\")"),
		("RawInterpolatedString", "(b, o, n) => Apply($\"\"\"\n\tfirst\n\t{Palette.Primary}\n\t\"\"\")"),
		("IsPatternVariable", "(b, o, n) => { if (n is Status status) Apply(status); }"),
		("IsHostPattern", "(b, o, n) => { if (b is Card card) card.Refresh(); }"),
		("PropertyPattern", "(b, o, n) => Apply(n is Badge { Status: Status.Active })"),
		("PositionalPattern", "(b, o, n) => Apply(n is Tag(1))"),
		("SwitchExpression", "(b, o, n) => Apply(n switch { Status.Active => 1, _ => 0 })"),
		("SwitchStatement", "(b, o, n) => { switch (n) { case Status.Active: Apply(1); break; case Badge badge: Apply(badge); break; } }"),
		("Tuple", "(b, o, n) => Apply((Status.Active, Mode.On))"),
		("Cast", "(b, o, n) => Apply((Status)1)"),
		("ConditionalAccess", "(b, o, n) => Apply((n as Badge)?.Status)"),
		("GenericCall", "(b, o, n) => Apply(Make<Status>())"),
		("TypeofOpenGeneric", "(b, o, n) => Apply(typeof(Box<>))"),
		("NameofInsideCode", "(b, o, n) => Apply(nameof(Badge.Count))"),
		("NestedLambda", "(b, o, n) => Apply(new System.Func<Status>(() => Status.Active))"),
		("LocalFunction", "(b, o, n) => { Status Next() => Status.Active; Apply(Next()); }"),
		("OutVariable", "(b, o, n) => { if (System.Enum.TryParse(\"Active\", out Status parsed)) Apply(parsed); }"),
		("AliasQualifiedName", "(b, o, n) => Apply(Models::Status.Active)"),
		("NamespaceAlias", "(b, o, n) => Apply(Models.Status.Active)"),
		("TypeAlias", "(b, o, n) => Apply(Shade.Primary)"),
		("ParameterNamedLikeAnImport", "(Palette, o, n) => Apply(Palette.ToString())"),
		("ExtensionMethod", "(b, o, n) => ((object)b).Paint()"),
		("TrailingComment", "(b, o, n) => Apply(Status.Active) // imported"),
		("CallOfAnObsoleteMethod", "(b, o, n) => Retire()"),
		// Turkish casing changes "i" and "I", which the names of the generated methods contain.
		("iconIdentifier", "(b, o, n) => Apply(Status.Active)"),
		("IsIndexed", "(b, o, n) => Apply(Mode.On)"),
	];

	static readonly Dictionary<string, string> codeInEveryHost = new(StringComparer.Ordinal)
	{
		["Initializer"] = "(b, o, n) => Use(new Badge { Status = Status.Active })",
		["Interpolation"] = "(b, o, n) => Use($\"{Palette.Primary}\")",
		["Pattern"] = "(b, o, n) => { if (n is Status status) Use(status); }",
		["Switch"] = "(b, o, n) => Use(n switch { Status.Active => 1, _ => 0 })",
		["Nameof"] = "(b, o, n) => Use(nameof(Badge.Status))",
		["Typeof"] = "(b, o, n) => Use(typeof(Box<>))",
		["GenericCall"] = "(b, o, n) => Use(Make<Status>())",
		["AliasQualified"] = "(b, o, n) => Use(Models::Status.Active)",
		["Extension"] = "(b, o, n) => b.Paint()",
		["Parenthesized"] = "((b, o, n) => Use(Status.Active))",
		["AnonymousMethod"] = "delegate(BindableObject b, object o, object n) { Use(Status.Active); }",
		["DelegateCreation"] = "new BindableProperty.BindingPropertyChangedDelegate((b, o, n) => Use(Status.Active))",
		["LocalNamedField"] = "(b, o, n) => { var field = Status.Active; Use(field); }",
		["TrailingComment"] = "(b, o, n) => Use(Status.Active) // the property Status is named like its type",
		["RawString"] = "(b, o, n) => Use(\"\"\"\n\tfirst\n\tsecond\n\t\"\"\" + Status.Active)",
		["MethodGroup"] = "Change<Status>",
	};

	const string staticHostMembers = "static void Use(object? value) { } static void Change<TValue>(BindableObject bindable, object oldValue, object newValue) { }";

	static readonly Dictionary<string, (string Host, string Property, string OtherGeneratorSource)> hostShapes = new(StringComparer.Ordinal)
	{
		["Class"] = ("public partial class Card : ContentView { PROPERTIES MEMBERS }", bindableProperty, ""),
		["ClassWhoseBaseClassIsGenerated"] = ("public partial class Card { PROPERTIES MEMBERS }", bindableProperty, "namespace Probe; partial class Card : global::Microsoft.Maui.Controls.ContentView { }"),
		["GenericClassInGenericClass"] = ("public partial class Outer<TOuter> where TOuter : class { protected partial class Card<T> : ContentView where T : new() { PROPERTIES MEMBERS } }", bindableProperty, ""),
		["DeclaredField"] = ("public partial class Card : ContentView { PROPERTIES MEMBERS }", "public static readonly BindableProperty {NAME}Property; " + bindableProperty, ""),
		["DeclaredReadOnlyFieldWithFactory"] = ("public partial class Card : ContentView { PROPERTIES MEMBERS }", "public static readonly BindableProperty {NAME}Property = Create{NAME}Property(); [BindableProperty(PropertyChangedMethodName = {CODE})] public partial string {NAME} { get; private set; }", ""),
		["KeywordNames"] = ("public partial class @event<@required> : ContentView { PROPERTIES MEMBERS }", bindableProperty, ""),
		["Attached"] = ("ATTRIBUTES public partial class Card : ContentView { MEMBERS }", attachedProperty, ""),
		["AttachedStaticClass"] = ("ATTRIBUTES public static partial class Card { STATICMEMBERS }", attachedProperty, ""),
		["AttachedRecordWithPrimaryConstructor"] = ("ATTRIBUTES public partial record Card(int Number) { MEMBERS }", attachedProperty, ""),
		["AttachedNestedInStruct"] = ("public partial struct Outer { ATTRIBUTES partial class Card { MEMBERS } }", attachedProperty, ""),
		["AttachedConstructor"] = ("public partial class Card : ContentView { ATTRIBUTES public Card() { } MEMBERS }", attachedProperty, ""),
	};

	const string bindableProperty = "[BindableProperty(PropertyChangedMethodName = {CODE})] public partial string {NAME} { get; set; }";
	const string attachedProperty = "[AttachedBindableProperty<string>(\"{NAME}\", PropertyChangedMethodName = {CODE})]";

	public static TheoryData<bool> BaseClassIsInTheDevelopersFile { get; } = [true, false];

	public static TheoryData<string> HostShapes => [.. hostShapes.Keys];

	public static TheoryData<string> Scenarios => [.. InlineCallbackScenarios.All.Keys];

	[Theory]
	[CultureMemberData(nameof(BaseClassIsInTheDevelopersFile))]
	public void CodeForm_UsesTheSameSymbolsAsHandWrittenCode(string cultureName, bool isBaseClassInTheDevelopersFile)
	{
		// Arrange
		var properties = string.Join(Environment.NewLine, codeForms.Select(static form => FillIn(bindableProperty, form.PropertyName, form.Code)));
		var sources = new CallbackSources(
			[
				new("Card.cs",
					$$"""
					using System;
					using CommunityToolkit.Maui;
					using Microsoft.Maui.Controls;
					using MyApp.Styles;
					using static MyApp.Styles.Palette;
					using Shade = MyApp.Styles.Palette;
					using Models = MyApp.Styles;

					namespace Probe
					{
						public partial class Card {{(isBaseClassInTheDevelopersFile ? ": ContentView" : "")}}
						{
							{{properties}}
							public LocalBadge? Local { get; set; }
							void Refresh() { }
							static void Apply(object? value) { }
							[Obsolete("Use Apply")] static void Retire() { }
							static void Changed<T>(BindableObject bindable, object oldValue, object newValue) { }
						}
					}
					"""),
				InlineCallbackScenarios.Library,
			],
			isBaseClassInTheDevelopersFile ? "" : InlineCallbackScenarios.ContentViewPart);

		// Act
		var (_, comparedCount) = HandWrittenCallbackComparison.AssertSameAsHandWritten(sources, cultureName);

		// Assert
		Assert.Equal(codeForms.Length, comparedCount);
	}

	[Theory]
	[MemberData(nameof(HostShapes))]
	public void CodeInEveryHostShape_UsesTheSameSymbolsAsHandWrittenCode(string hostShape)
	{
		// Arrange
		var (host, property, otherGeneratorSource) = hostShapes[hostShape];
		var declarations = string.Join(Environment.NewLine, codeInEveryHost.Select(pair => FillIn(property, pair.Key, pair.Value)));
		var sources = new CallbackSources(
			[
				new("Card.cs",
					$$"""
					using CommunityToolkit.Maui;
					using Microsoft.Maui.Controls;
					using MyApp.Styles;
					using static MyApp.Styles.Palette;
					using Models = MyApp.Styles;

					namespace Probe
					{
						{{host.Replace("PROPERTIES", declarations, StringComparison.Ordinal)
							.Replace("ATTRIBUTES", declarations, StringComparison.Ordinal)
							.Replace("STATICMEMBERS", staticHostMembers, StringComparison.Ordinal)
							.Replace("MEMBERS", $"public Status Status {{ get; set; }} {staticHostMembers}", StringComparison.Ordinal)}}
					}
					"""),
				InlineCallbackScenarios.Library,
			],
			otherGeneratorSource);

		// Act
		var (result, comparedCount) = HandWrittenCallbackComparison.AssertSameAsHandWritten(sources, "");

		// Assert
		Assert.Equal(codeInEveryHost.Count, comparedCount);
		var inlineCallbacks = Assert.Single(result.Sources, static pair => pair.Key.Contains("-InlineCallbacks", StringComparison.Ordinal)).Value;
		Assert.All(codeInEveryHost.Values, code => Assert.Contains(code, inlineCallbacks, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void CodeInEveryCallbackKindOfBothGenerators_UsesTheSameSymbolsInOneFilePerGenerator(string cultureName)
	{
		// Arrange
		const string callbacks =
			"""
			ValidateValueMethodName = "(b, v) => v is not Status status || status is Status.Active",
			PropertyChangedMethodName = "(b, o, n) => Use(new Badge { Status = Status.Active })",
			PropertyChangingMethodName = "(b, o, n) => Use($\"{Palette.Primary}\")",
			CoerceValueMethodName = "(b, v) => v ?? nameof(Status)",
			DefaultValueCreatorMethodName = "b => Palette.Primary"
			""";
		var sources = new CallbackSources(
			[
				new("Card.cs",
					$$"""
					using CommunityToolkit.Maui;
					using Microsoft.Maui.Controls;
					using MyApp.Styles;

					namespace Probe;

					[AttachedBindableProperty<string>("IconInfo", {{callbacks}})]
					public partial class Card : ContentView
					{
						[BindableProperty({{callbacks}})]
						public partial string IconTitle { get; set; }

						static void Use(object? value) { }
					}
					"""),
				InlineCallbackScenarios.Library,
			]);

		// Act
		var (result, comparedCount) = HandWrittenCallbackComparison.AssertSameAsHandWritten(sources, cultureName);

		// Assert
		Assert.Equal(10, comparedCount);
		Assert.Equal(2, result.Sources.Keys.Count(static fileName => fileName.Contains("-InlineCallbacks", StringComparison.Ordinal)));
	}

	[Theory]
	[MemberData(nameof(Scenarios))]
	public void ScenarioAcrossFiles_UsesTheSameSymbolsAsHandWrittenCode(string scenario)
	{
		// Arrange
		var sources = InlineCallbackScenarios.All[scenario]();

		// Act
		var (_, comparedCount) = HandWrittenCallbackComparison.AssertSameAsHandWritten(sources, "");

		// Assert
		Assert.NotEqual(0, comparedCount);
	}

	static string FillIn(string template, string propertyName, string code) =>
		template.Replace("{NAME}", propertyName, StringComparison.Ordinal).Replace("{CODE}", SymbolDisplay.FormatLiteral(code, quote: true), StringComparison.Ordinal);
}