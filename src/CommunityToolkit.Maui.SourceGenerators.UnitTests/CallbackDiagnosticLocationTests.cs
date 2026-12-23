using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// The callback code fixes find the callback they edit through the additional location of the diagnostic, so a diagnostic points at one callback declared in source and at none when the fix could not know which one to edit.
/// </summary>
public class CallbackDiagnosticLocationTests
{
	const string hostHeader = "using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\n\nnamespace Shared;\n\n";
	const string changedParameters = "BindableObject bindable, object oldValue, object newValue";

	static string CreateHost(string argument, string members = "", string followingTypes = "") =>
		$"{hostHeader}public partial class Host : View\n{{\n\t[BindableProperty({argument})]\n\tpublic partial string Text {{ get; set; }}\n{members}}}\n{followingTypes}";

	public static TheoryData<string, string, string> PointedAtRows => new()
	{
		{ "MCTSG011", CreateHost("PropertyChangedMethodName = nameof(OnTextChanged)", $"\n\tvoid OnTextChanged({changedParameters}) {{ }}\n"), $"void OnTextChanged({changedParameters}) {{ }}" },
		{ "MCTSG011", CreateHost("PropertyChangedMethodName = \"OnTextChanged\"", $"\n\tvoid OnTextChanged({changedParameters}) {{ }}\n"), $"void OnTextChanged({changedParameters}) {{ }}" },
		{ "MCTSG011", CreateHost("PropertyChangedMethodName = \"Callbacks.OnChanged\"", followingTypes: $"\npublic class Callbacks\n{{\n\tpublic void OnChanged({changedParameters}) {{ }}\n}}\n"), $"public void OnChanged({changedParameters}) {{ }}" },
		{ "MCTSG012", CreateHost("PropertyChangedMethodName = nameof(OnTextChanged)", "\n\tstatic void OnTextChanged(object oldValue, object newValue) { }\n"), "static void OnTextChanged(object oldValue, object newValue) { }" },
		{ "MCTSG012", CreateHost("PropertyChangedMethodName = \"Callbacks.OnChanged\"", followingTypes: "\npublic static class Callbacks\n{\n\tpublic static void OnChanged(string oldValue) { }\n}\n"), "public static void OnChanged(string oldValue) { }" },
		{ "MCTSG025", CreateHost("PropertyChangedMethodName = nameof(OnChanged)", $"\n\tstatic partial void OnChanged({changedParameters});\n"), $"static partial void OnChanged({changedParameters});" },
		{ "MCTSG039", CreateHost("PropertyChangedMethodName = \"Helpers.OnChanged\"", followingTypes: $"\npublic static class Helpers\n{{\n\tstatic void OnChanged({changedParameters}) {{ }}\n}}\n"), $"static void OnChanged({changedParameters}) {{ }}" },
	};

	[Theory]
	[CultureMemberData(nameof(PointedAtRows))]
	public void CallbackRule_PointsAtTheCallbackDeclaration(string cultureName, string id, string source, string expectedDeclarationText)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var diagnostic = Assert.Single(result.AllDiagnostics, diagnostic => diagnostic.Id == id);
		Assert.NotNull(diagnostic.AdditionalLocationSpans);
		var callbackLocation = Assert.Single(diagnostic.AdditionalLocationSpans);
		Assert.Equal(expectedDeclarationText, GetText(source, callbackLocation));
	}

	public static TheoryData<string, string> NotPointedAtRows => new()
	{
		{ "MCTSG010", CreateHost("PropertyChangedMethodName = \"OnTextChangd\"") },
		{ "MCTSG011", CreateHost("PropertyChangedMethodName = nameof(OnTextChanged)", $"\n\tvoid OnTextChanged({changedParameters}) {{ }}\n\n\tvoid OnTextChanged(string text) {{ }}\n") },
		{ "MCTSG012", CreateHost("PropertyChangedMethodName = nameof(OnTextChanged)", "\n\tstatic void OnTextChanged(object oldValue) { }\n\n\tstatic void OnTextChanged(string oldValue) { }\n") },
		{ "MCTSG025", CreateHost("PropertyChangedMethodName = nameof(OnChanged)", $"\n\t[System.Diagnostics.Conditional(\"DEBUG\")]\n\tstatic void OnChanged({changedParameters}) {{ }}\n") },
		{ "MCTSG039", CreateHost("ValidateValueMethodName = \"System.Delegate.CombineImpl\"") },
	};

	[Theory]
	[CultureMemberData(nameof(NotPointedAtRows))]
	public void CallbackRule_PointsAtNoCallbackWhenTheFixCannotKnowWhichToEdit(string cultureName, string id, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var diagnostic = Assert.Single(result.AllDiagnostics, diagnostic => diagnostic.Id == id);
		Assert.Empty(diagnostic.AdditionalLocationSpans ?? []);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void CallbackInAnotherDocument_IsFoundThroughTheAdditionalLocation(string cultureName)
	{
		var hostSource = new UserSourceFile("/Host.cs", CreateHost("PropertyChangedMethodName = \"Callbacks.OnChanged\""));
		var callbackSource = new UserSourceFile("/Callbacks.cs", $"{hostHeader}public static class Callbacks\n{{\n\tstatic void OnChanged({changedParameters}) {{ }}\n}}\n");

		var result = GeneratedCodeCompilation.Run([hostSource, callbackSource], cultureName, TestContext.Current.CancellationToken);

		var diagnostic = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG039");
		Assert.NotNull(diagnostic.AdditionalLocationSpans);
		var callbackLocation = Assert.Single(diagnostic.AdditionalLocationSpans);
		Assert.Equal(7, callbackLocation.Start.Line);
		Assert.Equal($"static void OnChanged({changedParameters}) {{ }}", GetText(callbackSource.Text, callbackLocation));
	}

	static string GetText(string source, Microsoft.CodeAnalysis.Text.LinePositionSpan span)
	{
		var text = SourceText.From(source);
		return text.ToString(text.Lines.GetTextSpan(span));
	}
}