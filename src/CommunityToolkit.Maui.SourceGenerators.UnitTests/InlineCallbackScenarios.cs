namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

static class InlineCallbackScenarios
{
	public const string ContentViewPart = "namespace Probe; partial class Card : global::Microsoft.Maui.Controls.ContentView { }";

	public static UserSourceFile Library { get; } = new("Library.cs",
		"""
		#nullable enable
		namespace MyApp.Styles
		{
			public enum Status { None, Active }
			public enum Mode { Off, On }
			public class Badge { public Status Status { get; set; } public int Count { get; set; } public Badge? Inner { get; set; } }
			public record Tag(int Count) { public Status Status { get; init; } }
			public class Box<T> { }
			public static class Palette { public static string Primary => "red"; public const string Name = "p"; public static T Make<T>() => default!; public static void Touch(object? o) { } }
			public class Count { }
			public class Inner { }
			public static class CardExtensions { public static void Paint(this object card) { } public static string Describe(this Status status) => ""; }
			public class Outer { public class Nested { } }
		}
		namespace Probe
		{
			public class LocalBadge { public MyApp.Styles.Status Status { get; set; } }
		}
		""");

	public static Dictionary<string, Func<CallbackSources>> All { get; } = new(StringComparer.Ordinal)
	{
		["GlobalUsingAndFileAliasShareAName"] = static () => new(
			[
				new("GlobalUsings.cs",
					"""
					global using MyApp.Media;
					"""),
				new("Card.cs",
					"""
					using CommunityToolkit.Maui;
					using Microsoft.Maui.Controls;
					using Shade = MyApp.Styles.Palette;
					using Status = MyApp.Styles.Status;

					namespace Probe
					{
						public partial class Card : ContentView
						{
							[BindableProperty(
								PropertyChangedMethodName = "(b, o, n) => Apply(Shade.Primary)",
								PropertyChangingMethodName = "(b, o, n) => { if (n is Status status) Apply(status); }")]
							public partial string Caption { get; set; }

							static void Apply(object? value) { }
						}
					}
					namespace MyApp.Media { public static class Shade { public static string Primary => ""; } public enum Status { None, Active } }
					"""),
				Library,
			]),
		["FileImportHasTheBetterExtensionMethodThanAGlobalImport"] = static () => new(
			[
				new("GlobalUsings.cs",
					"""
					global using MyApp.Media;
					"""),
				new("Card.cs",
					"""
					using CommunityToolkit.Maui;
					using Microsoft.Maui.Controls;
					using MyApp.Styles;

					namespace Probe
					{
						public partial class Card : ContentView
						{
							[BindableProperty(PropertyChangedMethodName = "(b, o, n) => Apply(Status.Active.Describe())")]
							public partial string Caption { get; set; }

							static void Apply(object? value) { }
						}
					}
					namespace MyApp.Media { public static class ObjectExtensions { public static string Describe(this object value) => ""; } }
					"""),
				Library,
			]),
		["TypeOfTheOuterNamespaceHidesAFileUsing"] = static () => new(
			[
				new("Card.cs",
					"""
					using CommunityToolkit.Maui;
					using Microsoft.Maui.Controls;
					using MyApp.Styles;

					namespace MyApp { public enum Status { Off, Active } public static class ObjectExtensions { public static void Paint(this object card) { } } }
					namespace MyApp.Controls
					{
						public partial class Card : ContentView
						{
							[BindableProperty(PropertyChangedMethodName = "(b, o, n) => Apply(Status.Active)", PropertyChangingMethodName = "(b, o, n) => ((Card)b).Paint()")]
							public partial string Caption { get; set; }

							static void Apply(object? value) { }
						}
					}
					"""),
				Library,
			]),
		["UsingInsideNamespaceHidesATypeOfTheOuterNamespace"] = static () => new(
			[
				new("Card.cs",
					"""
					namespace MyApp { public enum Status { Off, Active } }
					namespace MyApp.Controls
					{
						using CommunityToolkit.Maui;
						using Microsoft.Maui.Controls;
						using MyApp.Styles;

						public partial class Card : ContentView
						{
							[BindableProperty(
								PropertyChangedMethodName = "(b, o, n) => Apply(Status.Active)",
								PropertyChangingMethodName = "(b, o, n) => { if (n is Status status) Apply(status); }",
								CoerceValueMethodName = "(b, v) => v switch { Status.Active => v, _ => Status.Active }")]
							public partial string Caption { get; set; }

							static void Apply(object? value) { }
						}
					}
					"""),
				Library,
			]),
		["GeneratedBaseClassHasMembersNamedLikeImports"] = static () => new(
			[
				new("Card.xaml.cs",
					"""
					using CommunityToolkit.Maui;
					using Microsoft.Maui.Controls;
					using MyApp.Styles;
					using static MyApp.Styles.Palette;

					namespace Probe
					{
						public partial class Card
						{
							[BindableProperty(
								PropertyChangedMethodName = "(b, o, n) => ((Card)b).Status = Status.Active",
								PropertyChangingMethodName = "(b, o, n) => ((Card)b).SetValue(OpacityProperty, 1d)",
								CoerceValueMethodName = "(b, v) => { ((Card)b).Refresh(); Touch(v); return v; }")]
							public partial string Caption { get; set; }

							void Refresh() { }
						}
					}
					namespace MyApp.Bases
					{
						public class StatusView : ContentView { public MyApp.Styles.Status Status { get; set; } protected static void Touch(object? value) { } }
					}
					"""),
				Library,
			],
			OtherGeneratorSource:
				"""
				namespace Probe; partial class Card : global::MyApp.Bases.StatusView { }
				"""),
		["NamedXamlElementWithKnownBaseClass"] = static () => new(
			[
				new("Card.xaml.cs",
					"""
					using CommunityToolkit.Maui;
					using Microsoft.Maui.Controls;

					namespace Probe;

					public partial class Card : ContentView
					{
						[BindableProperty(PropertyChangedMethodName = "(b, o, n) => ((Card)b).TitleLabel.Text = (string)n")]
						public partial string Title { get; set; }
					}
					"""),
				Library,
			],
			OtherGeneratorSource:
				"""
				namespace Probe; partial class Card : global::Microsoft.Maui.Controls.ContentView { global::Microsoft.Maui.Controls.Label TitleLabel = new(); }
				"""),
		["BindablePropertyFieldWrittenByThisGenerator"] = static () => new(
			[
				new("Card.cs",
					"""
					using CommunityToolkit.Maui;
					using Microsoft.Maui.Controls;

					namespace Probe;

					public partial class Card : ContentView
					{
						[BindableProperty(PropertyChangedMethodName = "(b, o, n) => b.CoerceValue(ValueProperty)")]
						public partial double Maximum { get; set; }

						[BindableProperty]
						public partial double Value { get; set; }
					}
					"""),
				Library,
			]),
		["PartsWithConflictingUsingDirectives"] = static () => new(
			[
				new("Card.cs",
					"""
					using CommunityToolkit.Maui;
					using Microsoft.Maui.Controls;
					using MyApp.Styles;
					using Shade = MyApp.Styles.Palette;
					namespace Probe;
					public partial class Card : ContentView
					{
						[BindableProperty(PropertyChangedMethodName = "(b, o, n) => ((Card)b).Paint()", PropertyChangingMethodName = "(b, o, n) => Shade.Touch(Shade.Primary)")]
						public partial string First { get; set; }
					}
					"""),
				new("Card.Media.cs",
					"""
					using CommunityToolkit.Maui;
					using MyApp.Media;
					using Shade = MyApp.Media.Curtain;
					namespace Probe
					{
						public partial class Card
						{
							[BindableProperty(PropertyChangedMethodName = "(b, o, n) => ((Card)b).Paint()", PropertyChangingMethodName = "(b, o, n) => Shade.Close()")]
							public partial string Second { get; set; }
						}
					}
					namespace MyApp.Media { public static class Curtain { public static void Close() { } public static void Paint(this object wall) { } } }
					"""),
				Library,
			]),
		["ExternAliasImport"] = static () => new(
			[
				new("Card.cs",
					"""
					extern alias Vendor;
					using CommunityToolkit.Maui;
					using Microsoft.Maui.Controls;
					using Vendor::Vendor.Controls;

					namespace Probe;

					public partial class Card : ContentView
					{
						[BindableProperty(PropertyChangedMethodName = "(b, o, n) => Apply(Theme.Primary)")]
						public partial string Caption { get; set; }

						static void Apply(object? value) { }
					}
					"""),
				Library,
			],
			References: [ModifierAndHostKeywordTests.CompileToMetadataReference(
				"""
				namespace Vendor.Controls { public static class Theme { public static string Primary => ""; } public enum Status { Active } }
				""").WithAliases(["Vendor"])]),
		["GlobalUsingDirectives"] = static () => new(
			[
				new("Card.cs",
					"""
					global using System;
					global using System.Linq;
					global using System.Collections.Generic;
					global using CommunityToolkit.Maui;
					global using Microsoft.Maui.Controls;
					global using MyApp.Styles;
					global using static MyApp.Styles.Palette;
					global using Shade = MyApp.Styles.Palette;

					namespace Probe;

					public partial class Card : ContentView
					{
						[BindableProperty(
							ValidateValueMethodName = "(b, v) => v is Status status && status >= Status.None",
							PropertyChangedMethodName = "(b, o, n) => { if (b is Card card) card.Apply($\"{Shade.Primary}{Primary}{nameof(Status)}\"); }",
							PropertyChangingMethodName = "(b, o, n) => ((Card)b).Apply(from status in new List<Status> { Status.Active } where status == Status.Active select status)",
							CoerceValueMethodName = "(b, v) => new[] { (Status)v }.Where(status => status > Status.None).FirstOrDefault()",
							DefaultValueCreatorMethodName = "b => new Badge { Status = Status.Active }.Status")]
						public partial Status Level { get; set; }

						void Apply(object? value) { }
					}
					"""),
				Library,
			]),
		["SeveralNamespacesInOneFile"] = static () => new(
			[
				new("Card.cs",
					"""
					using CommunityToolkit.Maui;
					using Microsoft.Maui.Controls;
					namespace Probe.One
					{
						using MyApp.Styles;
						public partial class Card : ContentView
						{
							[BindableProperty(PropertyChangedMethodName = "(b, o, n) => { Status status = n is Status.Active ? Status.Active : Status.None; Palette.Touch(status); }")]
							public partial string Caption { get; set; }
						}
					}
					namespace Probe.Two
					{
						using Status = MyApp.Styles.Mode;
						using static MyApp.Styles.Palette;
						public partial class Card : ContentView
						{
							[BindableProperty(PropertyChangedMethodName = "(b, o, n) => { Status status = n is Status.On ? Status.On : Status.Off; Touch(status); }", DefaultValueCreatorMethodName = "static _ => Primary")]
							public partial string Caption { get; set; }
						}
					}
					"""),
				Library,
			]),
		["UnsafeAndObsoleteHost"] = static () => new(
			[
				new("Card.cs",
					"""
					using System;
					using CommunityToolkit.Maui;
					using Microsoft.Maui.Controls;
					using MyApp.Styles;
					namespace Probe;
					public unsafe partial class Card : ContentView
					{
						[Obsolete("old")] static void Old(object? value) { }
						[Obsolete("old")]
						[BindableProperty(PropertyChangedMethodName = "(b, o, n) => { var value = 1; int* pointer = &value; Old(*pointer + (int)Status.Active); }")]
						public partial string Caption { get; set; }
					}
					"""),
				Library,
			],
			AllowUnsafe: true),
		["DocumentationGenericAttributeAndNamespaceAlias"] = static () => new(
			[
				new("Card.cs",
					"""
					using System;
					using CommunityToolkit.Maui;
					using Microsoft.Maui.Controls;
					using MyApp.Styles;
					using MyApp.Markers;
					using Marks = MyApp.Markers;

					namespace Probe
					{
						[AttachedBindableProperty<string>("Caption",
							BindablePropertyXmlDocumentation = "[Kind<Status>(typeof(Badge), Text = Palette.Name)]",
							GetterMethodXmlDocumentation = "[Marks.Kind(new[] { typeof(Badge), typeof(Status) })]",
							SetterMethodXmlDocumentation = "[\nMarks::Kind(\n\ttypeof(Outer.Nested),\n\tText = nameof(Status.Active))]")]
						public static partial class CardOptions { }
					}
					namespace MyApp.Markers
					{
						public sealed class KindAttribute : Attribute { public KindAttribute(params Type[] types) { } public string Text { get; set; } = ""; }
						public sealed class KindAttribute<T> : Attribute { public KindAttribute(params Type[] types) { } public string Text { get; set; } = ""; }
					}
					"""),
				Library,
			]),
		["DocumentationAliasesFlagsAndKeywordNames"] = static () => new(
			[
				new("Card.cs",
					"""
					using System;
					using System.ComponentModel;
					using System.Diagnostics.CodeAnalysis;
					using CommunityToolkit.Maui;
					using Microsoft.Maui.Controls;
					using MyApp.Styles;
					using MyApp.Markers;
					using static MyApp.Styles.Palette;
					using static MyApp.Markers.Flags;
					using Mark = MyApp.Markers.KindAttribute;
					using IntBox = MyApp.Styles.Box<int>;
					namespace Probe
					{
						[AttachedBindableProperty<string>("Caption",
							BindablePropertyXmlDocumentation = "[Mark(typeof(IntBox), typeof(Outer.Nested), typeof(Box<>), typeof(Box<Status>), Text = Name)]",
							GetterMethodXmlDocumentation = "[Kind(typeof(@event), Flags = One | Flags.Two, Text = $\"{Name}{nameof(Count)}{nameof(Outer.Nested)}\")]\n[SuppressMessage(\"a\", \"b\", Justification = nameof(CardExtensions.Paint))]",
							SetterMethodXmlDocumentation = "[Obsolete(nameof(Status) + \"x\" + nameof(IntBox)), Description(true ? Name : null)]\n[Kind(new Type[] { typeof(Status[]), typeof((Status, Badge)), typeof(Status?) })]")]
						public partial class Card : ContentView
						{
							public Status Status { get; set; }
							public Count Count { get; set; } = new();
						}
					}
					namespace MyApp.Markers
					{
						[System.Flags] public enum Flags { None, One, Two }
						public class @event { }
						public sealed class KindAttribute : Attribute { public KindAttribute(params Type[] types) { } public string? Text { get; set; } public Flags Flags { get; set; } }
					}
					"""),
				Library,
			]),
		["UsingDirectivesInNestedNamespaces"] = static () => new(
			[
				new("Card.cs",
					"""
					using System;
					using CommunityToolkit.Maui;
					using Microsoft.Maui.Controls;

					namespace Company
					{
						using Shared; // Company.Shared, not the global Shared

						namespace App.Pages
						{
							using static Shared.Theme;
							using Tone = Shared.Theme;

							public partial class Card : ContentView
							{
								[BindableProperty(PropertyChangedMethodName = "(b, o, n) => { Company.Shared.Theme.Kind tone = Tone.Accent; tone = Accent; Theme.Use(tone); }")]
								public partial string Caption { get; set; }
							}
						}
					}

					namespace Company.Shared
					{
						public static class Theme { public enum Kind { Accent } public static Kind Accent => Kind.Accent; public static void Use(Kind kind) { } }
					}

					namespace Shared
					{
						public static class Theme { public static int Accent => 1; }
					}
					"""),
			]),
		["UsingDirectiveOfAFileLocalTypeThatTheCodeDoesNotUse"] = static () => new(
			[
				new("Card.cs",
					"""
					using static FileLocalHelpers;
					using FileLocalAlias = FileLocalHelpers;
					using CommunityToolkit.Maui;
					using Microsoft.Maui.Controls;
					using MyApp.Styles;

					public partial class Card : ContentView
					{
						[BindableProperty(PropertyChangedMethodName = "(b, o, n) => { _ = Status.Active; }")]
						public partial string Caption { get; set; }
					}

					file static class FileLocalHelpers { }
					"""),
				Library,
			]),
	};
}