using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class InlineCallbackGeneratedPartTests
{
	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void CallbackNamedByNameofIdentifierOrDottedName_IsPassedByNameWithoutAnExtraFile(string cultureName)
	{
		// Arrange
		const string source =
			"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Probe;

			[AttachedBindableProperty<string>("Info", PropertyChangedMethodName = nameof(OnChanged), PropertyChangingMethodName = "OnChanging")]
			public partial class Card : ContentView
			{
				[BindableProperty(PropertyChangedMethodName = nameof(OnChanged), PropertyChangingMethodName = "OnChanging")]
				public partial string Title { get; set; }

				[BindableProperty(PropertyChangedMethodName = "Badge.OnChanged")]
				public partial Badge Badge { get; set; }

				static void OnChanged(BindableObject bindable, object oldValue, object newValue) { }
				static void OnChanging(BindableObject bindable, object oldValue, object newValue) { }
			}

			public class Badge
			{
				public static void OnChanged(BindableObject bindable, object oldValue, object newValue) { }
			}
			""";

		// Act
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(result.Findings);
		Assert.DoesNotContain(result.Sources.Keys, static fileName => fileName.Contains("-InlineCallbacks", StringComparison.Ordinal));
		var createCalls = result.Sources.Values
			.SelectMany(static text => text.Split('\n'))
			.Where(static line => line.Contains("BindableProperty.Create", StringComparison.Ordinal))
			.Select(static line => line[line.IndexOf("BindableProperty.Create", StringComparison.Ordinal)..].TrimEnd())
			.Order(StringComparer.Ordinal);
		Assert.Equal(
			[
				"BindableProperty.Create(\"Badge\", typeof(global::Probe.Badge), typeof(global::Probe.Card), null, (global::Microsoft.Maui.Controls.BindingMode)0, null, Badge.OnChanged, null, null, null);",
				"BindableProperty.Create(\"Title\", typeof(string), typeof(global::Probe.Card), null, (global::Microsoft.Maui.Controls.BindingMode)0, null, OnChanged, OnChanging, null, null);",
				"BindableProperty.CreateAttached(\"Info\", typeof(string), typeof(global::Probe.Card), null, (global::Microsoft.Maui.Controls.BindingMode)0, null, OnChanged, OnChanging, null, null);",
			],
			createCalls);
	}

	[Theory]
	[InlineData("[System.Obsolete(\"Use Title\")] [BindableProperty(PropertyChangedMethodName = CODE)] public partial string Caption { get; set; }")]
	[InlineData("[System.Obsolete(\"Use Caption\", true)] public static readonly BindableProperty CaptionProperty; [BindableProperty(PropertyChangedMethodName = CODE)] public partial string Caption { get; set; }")]
	[InlineData("[System.Obsolete(\"Use GetCaption\", true)] public static readonly BindableProperty CaptionProperty; [AttachedBindableProperty<string>(\"Caption\", PropertyChangedMethodName = CODE)] public Card() { }")]
	public void CodeOfAnObsoletePropertyOrField_CanUseMembersThatAreAnError(string members)
	{
		// Arrange
		var source =
			$$"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			public partial class Card : ContentView
			{
				{{members.Replace("CODE", "\"(b, o, n) => ((Card)b).Refresh()\"", StringComparison.Ordinal)}}

				[System.Obsolete("Gone", true)]
				void Refresh() { }
			}
			""";

		// Act
		var result = GeneratedCodeCompilation.Run(source, "", TestContext.Current.CancellationToken);

		// Assert
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error);
	}

	// The callbacks are in another file than the bindable properties, and C# leaves the order of static fields across files open.
	[Fact]
	public void CodeOfEveryCallbackKind_RunsWhenThePropertyIsUsed()
	{
		// Arrange
		const string source =
			"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;
			using MyApp.Styles;

			namespace Probe
			{
				public partial class Card : BindableObject
				{
					[BindableProperty(
						ValidateValueMethodName = "(b, v) => v is not \"invalid\"",
						PropertyChangingMethodName = "(b, o, n) => Log.Add($\"changing {o} to {n} {Status.Active}\")",
						PropertyChangedMethodName = "(b, o, n) => Log.Add($\"changed {o} to {n} {Status.Active}\")",
						CoerceValueMethodName = "(b, v) => $\"{v}!\"",
						DefaultValueCreatorMethodName = "b => \"red\"")]
					public partial string Caption { get; set; }

					public static System.Collections.Generic.List<string> Log = new();

					public static string Run()
					{
						var card = new Card();
						card.Caption = "blue";
						return string.Join("|", Log) + "|" + card.Caption;
					}
				}
			}

			namespace MyApp.Styles
			{
				public enum Status { None, Active }
			}
			""";

		// Act
		var log = CompileAndCall(source, "Probe.Card", "Run");

		// Assert
		Assert.Equal("changing red to blue! Active|changed red to blue! Active|blue!", log);
	}

	static object? CompileAndCall(string source, string typeName, string methodName)
	{
		var parseOptions = new CSharpParseOptions(LanguageVersion.Preview);
		var result = GeneratedCodeCompilation.Run(source, "", TestContext.Current.CancellationToken);
		var compilation = CSharpCompilation.Create(
			"InlineCallbacksAtRunTime",
			result.Sources.Values.Append(source).Select(text => CSharpSyntaxTree.ParseText(text, parseOptions, cancellationToken: TestContext.Current.CancellationToken)),
			GeneratorCultureTests.GetReferences(),
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
		using var stream = new MemoryStream();
		var emitResult = compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(emitResult.Success, string.Join(Environment.NewLine, emitResult.Diagnostics));
		stream.Position = 0;
		return new AssemblyLoadContext("InlineCallbacksAtRunTime").LoadFromStream(stream).GetType(typeName, throwOnError: true)!.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);
	}
}