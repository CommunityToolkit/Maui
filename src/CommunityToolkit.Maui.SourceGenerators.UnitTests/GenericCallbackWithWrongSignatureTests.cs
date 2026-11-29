using Microsoft.CodeAnalysis;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class GenericCallbackWithWrongSignatureTests
{
	const string attributeLineMarker = "PropertyChangedMethodName =";
	const string signatureMismatchId = "MCTSG012";
	const string callbackNotFoundId = "MCTSG010";
	const string nothingFoundClaim = "no static method, field or property with that name";
	const string wrongShapeParameters = "BindableObject bindable, T oldValue, T newValue";
	const string rightShapeParameters = "BindableObject bindable, object oldValue, object newValue";

	// Another generator may still add a matching overload or declare the name, so the generated code keeps naming the callback and C# reports one of these there.
	static readonly string[] allowedGeneratedErrorIds = ["CS0103", "CS0117", "CS0122", "CS0234", "CS0246", "CS0762", "CS0120", "CS0123", "CS0236", "CS0407", "CS1503"];

	public static TheoryData<string, string> CallbackPlacements => new()
	{
		{ "BindableProperty", "UsingStatic" },
		{ "BindableProperty", "Host" },
		{ "AttachedBindableProperty", "UsingStatic" },
		{ "AttachedBindableProperty", "Host" },
	};

	// Gen<string>(BindableObject, string, string) exists, but the delegate's object parameters cannot narrow to string; C# itself says the method does not match the delegate, so the toolkit must not say it is missing.
	[Theory]
	[CultureMemberData(nameof(CallbackPlacements))]
	public void GenericCallbackThatExistsWithTheWrongSignature_IsReportedAsSignatureMismatch(string cultureName, string attributeKind, string callbackPlacement)
	{
		var source = CreateSource(attributeKind, callbackPlacement, wrongShapeParameters, "\"Gen<string>\"");

		var toolkitDiagnostic = RunAndGetSingleToolkitDiagnostic(cultureName, source, out var report);

		Assert.True(toolkitDiagnostic.Id == signatureMismatchId, $"[{cultureName}] Expected {signatureMismatchId}:{Environment.NewLine}{report}");
		Assert.Equal(DiagnosticSeverity.Error, toolkitDiagnostic.Severity);
		Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, toolkitDiagnostic.FilePath);
		Assert.Equal(GetFirstLineContaining(source, attributeLineMarker), toolkitDiagnostic.LineSpan.Start.Line);
		Assert.Contains("Gen<string>", toolkitDiagnostic.Text, StringComparison.Ordinal);
		Assert.Contains("BindingPropertyChangedDelegate", toolkitDiagnostic.Text, StringComparison.Ordinal);
		Assert.DoesNotContain(nothingFoundClaim, toolkitDiagnostic.Text, StringComparison.OrdinalIgnoreCase);

		if (callbackPlacement is "UsingStatic")
		{
			var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
			Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error && diagnostic.FilePath != GeneratedCodeCompilation.DefaultSourceFilePath);
		}
	}

	public static TheoryData<string> HostedAttributeKinds => new()
	{
		{ "BindableProperty" },
		{ "AttachedBindableProperty" },
	};

	// An instance method cannot be the delegate target, so "not static" is reported before the shape, the same as for a non-generic callback.
	[Theory]
	[CultureMemberData(nameof(HostedAttributeKinds))]
	public void GenericInstanceCallbackWithTheWrongSignature_IsReportedAsNotStatic(string cultureName, string attributeKind)
	{
		var source = CreateSource(attributeKind, "Host", wrongShapeParameters, "\"Gen<string>\"").Replace("public static void Gen", "public void Gen", StringComparison.Ordinal);

		var toolkitDiagnostic = RunAndGetSingleToolkitDiagnostic(cultureName, source, out var report);

		Assert.True(toolkitDiagnostic.Id is "MCTSG011", $"[{cultureName}] Expected MCTSG011:{Environment.NewLine}{report}");
		Assert.Equal(DiagnosticSeverity.Error, toolkitDiagnostic.Severity);
		Assert.DoesNotContain(nothingFoundClaim, toolkitDiagnostic.Text, StringComparison.OrdinalIgnoreCase);
		Assert.Equal(GetFirstLineContaining(source, attributeLineMarker), toolkitDiagnostic.LineSpan.Start.Line);
	}

	[Theory]
	[CultureMemberData(nameof(HostedAttributeKinds))]
	public void GenericInstanceCallbackWithTheDelegateSignature_IsReportedAsNotStatic(string cultureName, string attributeKind)
	{
		var source = CreateSource(attributeKind, "Host", rightShapeParameters, "\"Gen<string>\"").Replace("public static void Gen", "public void Gen", StringComparison.Ordinal);

		var toolkitDiagnostic = RunAndGetSingleToolkitDiagnostic(cultureName, source, out var report);

		Assert.True(toolkitDiagnostic.Id is "MCTSG011", $"[{cultureName}] Expected MCTSG011:{Environment.NewLine}{report}");
		Assert.Equal(GetFirstLineContaining(source, attributeLineMarker), toolkitDiagnostic.LineSpan.Start.Line);
	}

	// Control: the same generic callback with the delegate's shape builds and reports nothing, so the sources above are set up right.
	[Theory]
	[CultureMemberData(nameof(CallbackPlacements))]
	public void GenericCallbackWithTheDelegateSignature_IsSilentAndCompiles(string cultureName, string attributeKind, string callbackPlacement)
	{
		var source = CreateSource(attributeKind, callbackPlacement, rightShapeParameters, "\"Gen<string>\"");

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		var report = FormatReport(result);

		Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal) || diagnostic.Id is "CS8785" or "AD0001"), $"[{cultureName}] Unexpected toolkit diagnostic or crash:{Environment.NewLine}{report}");
		Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error), $"[{cultureName}] The code does not compile:{Environment.NewLine}{report}");
	}

	// Control: a generic name nobody declared keeps the "not found" message, so the fix has to tell the two cases apart instead of rewording both.
	[Theory]
	[CultureMemberData(nameof(CallbackPlacements))]
	public void GenericCallbackThatDoesNotExist_IsStillReportedAsNotFound(string cultureName, string attributeKind, string callbackPlacement)
	{
		var source = CreateSource(attributeKind, callbackPlacement, wrongShapeParameters, "\"Missing<string>\"");

		var toolkitDiagnostic = RunAndGetSingleToolkitDiagnostic(cultureName, source, out var report);

		Assert.True(toolkitDiagnostic.Id == callbackNotFoundId, $"[{cultureName}] Expected {callbackNotFoundId}:{Environment.NewLine}{report}");
		Assert.Equal(GetFirstLineContaining(source, attributeLineMarker), toolkitDiagnostic.LineSpan.Start.Line);
	}

	static ReportedDiagnostic RunAndGetSingleToolkitDiagnostic(string cultureName, string source, out string report)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		report = FormatReport(result);

		Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id is "CS8785" or "AD0001"), $"[{cultureName}] A generator or analyzer crashed:{Environment.NewLine}{report}");

		var errorsInUserFile = result.AllDiagnostics.Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error && diagnostic.FilePath == GeneratedCodeCompilation.DefaultSourceFilePath && !diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal)).ToList();
		Assert.True(errorsInUserFile.Count is 0, $"[{cultureName}] The user source itself does not compile:{Environment.NewLine}{report}");

		var unexpectedGeneratedErrors = result.AllDiagnostics.Where(diagnostic => diagnostic.Severity is DiagnosticSeverity.Error && diagnostic.FilePath != GeneratedCodeCompilation.DefaultSourceFilePath && !allowedGeneratedErrorIds.Contains(diagnostic.Id)).ToList();
		Assert.True(unexpectedGeneratedErrors.Count is 0, $"[{cultureName}] The generated files have unexpected errors:{Environment.NewLine}{report}");

		var toolkitDiagnostics = result.AllDiagnostics.Where(static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal)).ToList();
		Assert.True(toolkitDiagnostics.Count is 1, $"[{cultureName}] Expected exactly one MCTSG diagnostic:{Environment.NewLine}{report}");
		return toolkitDiagnostics[0];
	}

	static string FormatReport(GeneratedCodeResult result) =>
		string.Join(Environment.NewLine, result.AllDiagnostics.Select(static diagnostic => diagnostic.Text));

	static string CreateSource(string attributeKind, string callbackPlacement, string callbackParameters, string expression)
	{
		var genericCallback = $"public static void Gen<T>({callbackParameters}) {{ }}";
		var hostMembers = callbackPlacement is "Host" ? genericCallback : string.Empty;
		var importedMembers = callbackPlacement is "UsingStatic" ? genericCallback : string.Empty;

		var host = attributeKind is "AttachedBindableProperty"
			? $$"""
				[AttachedBindableProperty<string>("D", PropertyChangedMethodName = {{expression}})]
				    public partial class V : View
				    {
				        {{hostMembers}}
				    }
				"""
			: $$"""
				public partial class V : View
				    {
				        [BindableProperty(PropertyChangedMethodName = {{expression}})]
				        public partial string D { get; set; }

				        {{hostMembers}}
				    }
				""";

		return $$"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;
			using static Other.Statics;

			namespace Other
			{
			    public static class Statics
			    {
			        {{importedMembers}}
			    }
			}

			namespace Probe
			{
			    {{host}}
			}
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