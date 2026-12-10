using Microsoft.CodeAnalysis;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class InaccessibleCallbackDiagnosticTests
{
	const string attributeLineMarker = "PropertyChangedMethodName =";
	const string nothingFoundClaim = "no static method, field or property with that name";
	const string accessibilityWording = "accessible";

	public static TheoryData<string, string, string> InaccessibleCallbackCases => new()
	{
		{ "BindableProperty", "\"OnPriv\"", "OnPriv" },
		{ "BindableProperty", "\"PrivField\"", "PrivField" },
		{ "BindableProperty", "\"OtherCallbacks.Hidden\"", "OtherCallbacks.Hidden" },
		{ "BindableProperty", "\"BaseHost.OnPriv\"", "BaseHost.OnPriv" },
		{ "AttachedBindableProperty", "\"OnPriv\"", "OnPriv" },
		{ "AttachedBindableProperty", "\"PrivField\"", "PrivField" },
		{ "AttachedBindableProperty", "\"BaseHost.OnPriv\"", "BaseHost.OnPriv" },
		{ "AttachedBindableProperty", "\"OtherCallbacks.Hidden\"", "OtherCallbacks.Hidden" },
	};

	public static TheoryData<string, string> MissingCallbackCases => new()
	{
		{ "BindableProperty", "\"Misspelled\"" },
		{ "BindableProperty", "\"OtherCallbacks.Misspelled\"" },
		{ "AttachedBindableProperty", "\"Misspelled\"" },
		{ "AttachedBindableProperty", "\"OtherCallbacks.Misspelled\"" },
	};

	// The callback exists, so C# itself says CS0122 "inaccessible due to its protection level"; the toolkit's error on the attribute must not contradict that by saying nothing can be found.
	[Theory]
	[CultureMemberData(nameof(InaccessibleCallbackCases))]
	public void CallbackThatExistsButIsInaccessible_IsReportedAsInaccessibleOnTheAttribute(string cultureName, string attributeKind, string expression, string callbackName)
	{
		var source = CreateSource(attributeKind, expression);

		var toolkitDiagnostic = RunAndGetSingleToolkitDiagnostic(cultureName, source);

		Assert.Equal("MCTSG039", toolkitDiagnostic.Id);
		Assert.Equal(DiagnosticSeverity.Error, toolkitDiagnostic.Severity);
		Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, toolkitDiagnostic.FilePath);
		Assert.Equal(GetFirstLineContaining(source, attributeLineMarker), toolkitDiagnostic.LineSpan.Start.Line);
		Assert.Contains(callbackName, toolkitDiagnostic.Text, StringComparison.Ordinal);
		Assert.Contains("'Host'", toolkitDiagnostic.Text, StringComparison.Ordinal);
		Assert.Contains(accessibilityWording, toolkitDiagnostic.Text, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain(nothingFoundClaim, toolkitDiagnostic.Text, StringComparison.OrdinalIgnoreCase);
	}

	// Control: a name nobody declared must keep a "not found" message, so the fix has to tell the two cases apart instead of rewording both.
	[Theory]
	[CultureMemberData(nameof(MissingCallbackCases))]
	public void CallbackThatDoesNotExist_IsNotReportedAsInaccessible(string cultureName, string attributeKind, string expression)
	{
		var source = CreateSource(attributeKind, expression);

		var toolkitDiagnostic = RunAndGetSingleToolkitDiagnostic(cultureName, source);

		Assert.Equal("MCTSG010", toolkitDiagnostic.Id);
		Assert.Equal(DiagnosticSeverity.Error, toolkitDiagnostic.Severity);
		Assert.Equal(GetFirstLineContaining(source, attributeLineMarker), toolkitDiagnostic.LineSpan.Start.Line);
		Assert.DoesNotContain(accessibilityWording, toolkitDiagnostic.Text, StringComparison.OrdinalIgnoreCase);
	}

	static ReportedDiagnostic RunAndGetSingleToolkitDiagnostic(string cultureName, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		var report = string.Join(Environment.NewLine, result.AllDiagnostics.Select(static diagnostic => diagnostic.Text));

		Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id is "CS8785" or "AD0001"), $"[{cultureName}] A generator or analyzer crashed:{Environment.NewLine}{report}");

		var toolkitDiagnostics = result.AllDiagnostics.Where(static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal)).ToList();
		Assert.True(toolkitDiagnostics.Count is 1, $"[{cultureName}] Expected exactly one MCTSG diagnostic:{Environment.NewLine}{report}");
		return toolkitDiagnostics[0];
	}

	static string CreateSource(string attributeKind, string expression)
	{
		var host = attributeKind is "AttachedBindableProperty"
			? $$"""
				[AttachedBindableProperty<string>("Rank", PropertyChangedMethodName = {{expression}})]
				public partial class Host : BaseHost
				{
				}
				"""
			: $$"""
				public partial class Host : BaseHost
				{
				    [BindableProperty(PropertyChangedMethodName = {{expression}})]
				    public partial string Text { get; set; }
				}
				""";

		return $$"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Probe;

			public class BaseHost : View
			{
			    static void OnPriv(BindableObject bindable, object oldValue, object newValue) { }

			    static BindableProperty.BindingPropertyChangedDelegate PrivField = static (bindable, oldValue, newValue) => { };
			}

			public static class OtherCallbacks
			{
			    static void Hidden(BindableObject bindable, object oldValue, object newValue) { }
			}

			{{host}}
			""";
	}

	static int GetFirstLineContaining(string source, string marker)
	{
		var lines = source.ReplaceLineEndings("\n").Split('\n');
		var index = Array.FindIndex(lines, line => line.Contains(marker, StringComparison.Ordinal));
		Assert.True(index >= 0, $"The marker \"{marker}\" is not in the source.");
		return index;
	}
}