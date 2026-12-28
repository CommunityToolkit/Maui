using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;
using Xunit;
using static CommunityToolkit.Maui.Analyzers.UnitTests.CSharpCodeFixVerifier<CommunityToolkit.Maui.Analyzers.CancellationTokenPassedAsPopupResultAnalyzer, CommunityToolkit.Maui.Analyzers.CancellationTokenPassedAsPopupResultCodeFixProvider>;

namespace CommunityToolkit.Maui.Analyzers.UnitTests;

public class CancellationTokenPassedAsPopupResultAnalyzerTests
{
	const string usings =
		"""
		using System.Threading;
		using System.Threading.Tasks;
		using CommunityToolkit.Maui.Extensions;
		using CommunityToolkit.Maui.Views;

		""";

	[Fact]
	public void DiagnosticId_IsMCT005()
	{
		// Arrange
		const string expectedDiagnosticId = "MCT005";

		// Act
		var actualDiagnosticId = CancellationTokenPassedAsPopupResultAnalyzer.DiagnosticId;

		// Assert
		Assert.Equal(expectedDiagnosticId, actualDiagnosticId);
	}

	[Theory]
	[InlineData("object")]
	[InlineData("object?")]
	[InlineData("System.ValueType")]
	public async Task PopupOfObject_CloseAsyncWithOnlyAToken_ReportsDiagnostic(string resultType)
	{
		// Arrange
		var source = CreateSource(
			$$"""
			class Caller
			{
				public Task Close(Popup<{{resultType}}> popup, CancellationToken token) => popup.CloseAsync({|#0:token|});
			}
			""");

		// Act & Assert
		await VerifyPopupAnalyzer(source, CreateExpectedDiagnostic("token", "token"));
	}

	[Fact]
	public async Task CodeBehindOfPopupOfObject_CloseAsyncWithOnlyAToken_ReportsDiagnostic()
	{
		// Arrange
		var source = CreateSource(
			"""
			class MyPopup : Popup<object>
			{
				public Task CloseUnqualified(CancellationTokenSource cts) => CloseAsync({|#0:cts.Token|});

				public Task CloseWithThis(CancellationTokenSource cts) => this.CloseAsync({|#1:cts.Token|});
			}
			""");

		// Act & Assert
		await VerifyPopupAnalyzer(source, CreateExpectedDiagnostic("cts.Token", "token", location: 0), CreateExpectedDiagnostic("cts.Token", "token", location: 1));
	}

	[Fact]
	public async Task OverrideInPopupOfObject_BaseCloseAsyncWithOnlyAToken_ReportsDiagnostic()
	{
		// Arrange
		var source = CreateSource(
			"""
			class MyPopup : Popup<object>
			{
				public override Task CloseAsync(CancellationToken cancellationToken = default) => base.CloseAsync({|#0:cancellationToken|});
			}
			""");

		// Act & Assert
		await VerifyPopupAnalyzer(source, CreateExpectedDiagnostic("cancellationToken", "token"));
	}

	[Fact]
	public async Task PopupOfObject_CloseAsyncWithCancellationTokenNone_ReportsDiagnostic()
	{
		// Arrange
		var source = CreateSource(
			"""
			class Caller
			{
				public Task CloseWithNone(Popup<object> popup) => popup.CloseAsync({|#0:CancellationToken.None|});

				public Task CloseWithDefault(Popup<object> popup) => popup.CloseAsync({|#1:default(CancellationToken)|});
			}
			""");

		// Act & Assert
		await VerifyPopupAnalyzer(source, CreateExpectedDiagnostic("CancellationToken.None", "token", location: 0), CreateExpectedDiagnostic("default(CancellationToken)", "token", location: 1));
	}

	[Fact]
	public async Task PopupOfObject_CloseAsyncWithTheSameTokenTwice_ReportsDiagnostic()
	{
		// Arrange
		var source = CreateSource(
			"""
			class Caller
			{
				public Task Close(Popup<object> popup, CancellationToken token) => popup.CloseAsync({|#0:token|}, token);
			}
			""");

		// Act & Assert
		await VerifyPopupAnalyzer(source, CreateExpectedDiagnostic("token", "token"));
	}

	[Fact]
	public async Task PopupOfObject_ConditionalCloseAsyncWithOnlyAToken_ReportsDiagnostic()
	{
		// Arrange
		var source = CreateSource(
			"""
			class Caller
			{
				public Task? Close(Popup<object>? popup, CancellationToken token) => popup?.CloseAsync({|#0:token|});
			}
			""");

		// Act & Assert
		await VerifyPopupAnalyzer(source, CreateExpectedDiagnostic("token", "token"));
	}

	[Fact]
	public async Task PopupOverridingResultClose_CloseAsyncWithOnlyAToken_ReportsDiagnostic()
	{
		// Arrange
		var source = CreateSource(
			"""
			class MyPopup : Popup<object>
			{
				public override Task CloseAsync(object result, CancellationToken token = default) => base.CloseAsync(result, token);
			}

			class Caller
			{
				public Task Close(MyPopup popup, CancellationToken token) => popup.CloseAsync({|#0:token|});
			}
			""");

		// Act & Assert
		await VerifyPopupAnalyzer(source, CreateExpectedDiagnostic("token", "token"));
	}

	[Fact]
	public async Task PopupOfStringOrInt_CloseAsyncWithOnlyAToken_ReportsNoDiagnostic()
	{
		// Arrange
		var source = CreateSource(
			"""
			class Caller
			{
				public Task CloseString(Popup<string> popup, CancellationToken token) => popup.CloseAsync(token);

				public Task CloseInt(Popup<int> popup, CancellationToken token) => popup.CloseAsync(token);
			}
			""");

		// Act & Assert
		await VerifyPopupAnalyzer(source);
	}

	[Fact]
	public async Task PopupOfObject_CloseAsyncWithNamedTokenArgument_ReportsNoDiagnostic()
	{
		// Arrange
		var source = CreateSource(
			"""
			class Caller
			{
				public Task Close(Popup<object> popup, CancellationToken token) => popup.CloseAsync(token: token);
			}
			""");

		// Act & Assert
		await VerifyPopupAnalyzer(source);
	}

	[Fact]
	public async Task PopupOfObject_CloseAsyncWithNamedResultArgument_ReportsNoDiagnostic()
	{
		// Arrange
		var source = CreateSource(
			"""
			class Caller
			{
				public Task Close(Popup<object> popup, CancellationToken token) => popup.CloseAsync(result: token);
			}
			""");

		// Act & Assert
		await VerifyPopupAnalyzer(source);
	}

	[Fact]
	public async Task PopupOfObject_CloseAsyncWithTokenCastToObject_ReportsNoDiagnostic()
	{
		// Arrange
		var source = CreateSource(
			"""
			class Caller
			{
				public Task CloseWithCast(Popup<object> popup, CancellationToken token) => popup.CloseAsync((object)token);

				public Task CloseWithObjectVariable(Popup<object> popup, CancellationToken token)
				{
					object tokenAsObject = token;
					return popup.CloseAsync(tokenAsObject);
				}
			}
			""");

		// Act & Assert
		await VerifyPopupAnalyzer(source);
	}

	[Fact]
	public async Task PopupOfObject_CloseAsyncWithAResultAndAToken_ReportsNoDiagnostic()
	{
		// Arrange
		var source = CreateSource(
			"""
			class Caller
			{
				public Task CloseWithResult(Popup<object> popup, CancellationToken token) => popup.CloseAsync("done", token);

				public Task CloseWithNullResult(Popup<object?> popup, CancellationToken token) => popup.CloseAsync(null, token);
			}
			""");

		// Act & Assert
		await VerifyPopupAnalyzer(source);
	}

	[Fact]
	public async Task PopupOfObject_CloseAsyncWithoutAToken_ReportsNoDiagnostic()
	{
		// Arrange
		var source = CreateSource(
			"""
			class Caller
			{
				public Task CloseWithoutArguments(Popup<object> popup) => popup.CloseAsync();

				public Task CloseWithDefault(Popup<object?> popup) => popup.CloseAsync(default);
			}
			""");

		// Act & Assert
		await VerifyPopupAnalyzer(source);
	}

	[Fact]
	public async Task PopupOfCancellationToken_CloseAsyncWithOnlyAToken_ReportsNoDiagnostic()
	{
		// Arrange
		var source = CreateSource(
			"""
			class Caller
			{
				public Task Close(Popup<CancellationToken> popup, CancellationToken token) => popup.CloseAsync(token);
			}
			""");

		// Act & Assert
		await VerifyPopupAnalyzer(source);
	}

	[Fact]
	public async Task PopupOfObjectCastToPopup_CloseAsyncWithOnlyAToken_ReportsNoDiagnostic()
	{
		// Arrange
		var source = CreateSource(
			"""
			class Caller
			{
				public Task Close(Popup<object> popup, CancellationToken token) => ((Popup)popup).CloseAsync(token);
			}
			""");

		// Act & Assert
		await VerifyPopupAnalyzer(source);
	}

	[Fact]
	public async Task PopupOfObject_CloseAsyncWithNullableToken_ReportsNoDiagnostic()
	{
		// Arrange
		var source = CreateSource(
			"""
			class Caller
			{
				public Task Close(Popup<object?> popup, CancellationToken? token) => popup.CloseAsync(token);
			}
			""");

		// Act & Assert
		await VerifyPopupAnalyzer(source);
	}

	[Fact]
	public async Task ClosePopupAsyncExtension_CloseWithOnlyAToken_ReportsNoDiagnostic()
	{
		// Arrange
		var source = CreateSource(
			"""
			class Caller
			{
				public Task Close(Microsoft.Maui.Controls.Page page, CancellationToken token) => page.ClosePopupAsync(token);
			}
			""");

		// Act & Assert
		await VerifyPopupAnalyzer(source);
	}

	[Fact]
	public async Task PopupOfObject_CloseAsyncWithOnlyAToken_FixNamesTheTokenArgument()
	{
		// Arrange
		var source = CreateSource(
			"""
			class Caller
			{
				public Task Close(Popup<object> popup, CancellationToken token) => popup.CloseAsync({|#0:token|});
			}
			""");
		var fixedSource = CreateSource(
			"""
			class Caller
			{
				public Task Close(Popup<object> popup, CancellationToken token) => popup.CloseAsync(token: token);
			}
			""");

		// Act & Assert
		await VerifyPopupCodeFix(source, fixedSource, CreateExpectedDiagnostic("token", "token"));
	}

	[Fact]
	public async Task CodeBehindOfPopupOfObject_CloseAsyncWithOnlyAToken_FixNamesTheTokenArgument()
	{
		// Arrange
		var source = CreateSource(
			"""
			class MyPopup : Popup<object>
			{
				public Task Close(CancellationTokenSource cts) => CloseAsync({|#0:cts.Token|});
			}
			""");
		var fixedSource = CreateSource(
			"""
			class MyPopup : Popup<object>
			{
				public Task Close(CancellationTokenSource cts) => CloseAsync(token: cts.Token);
			}
			""");

		// Act & Assert
		await VerifyPopupCodeFix(source, fixedSource, CreateExpectedDiagnostic("cts.Token", "token"));
	}

	[Fact]
	public async Task OverrideInPopupOfObject_BaseCloseAsyncWithOnlyAToken_FixNamesTheTokenArgument()
	{
		// Arrange
		var source = CreateSource(
			"""
			class MyPopup : Popup<object>
			{
				public override Task CloseAsync(CancellationToken cancellationToken = default) => base.CloseAsync({|#0:cancellationToken|});
			}
			""");
		var fixedSource = CreateSource(
			"""
			class MyPopup : Popup<object>
			{
				public override Task CloseAsync(CancellationToken cancellationToken = default) => base.CloseAsync(token: cancellationToken);
			}
			""");

		// Act & Assert
		await VerifyPopupCodeFix(source, fixedSource, CreateExpectedDiagnostic("cancellationToken", "token"));
	}

	[Fact]
	public async Task PopupWithRenamedTokenParameter_CloseAsyncWithOnlyAToken_FixUsesTheOverrideParameterName()
	{
		// Arrange
		var source = CreateSource(
			"""
			class MyPopup : Popup<object>
			{
				public override Task CloseAsync(CancellationToken cancellationToken = default) => base.CloseAsync(token: cancellationToken);
			}

			class Caller
			{
				public Task Close(MyPopup popup, CancellationToken token) => popup.CloseAsync({|#0:token|});
			}
			""");
		var fixedSource = CreateSource(
			"""
			class MyPopup : Popup<object>
			{
				public override Task CloseAsync(CancellationToken cancellationToken = default) => base.CloseAsync(token: cancellationToken);
			}

			class Caller
			{
				public Task Close(MyPopup popup, CancellationToken token) => popup.CloseAsync(cancellationToken: token);
			}
			""");

		// Act & Assert
		await VerifyPopupCodeFix(source, fixedSource, CreateExpectedDiagnostic("token", "cancellationToken"));
	}

	[Fact]
	public async Task PopupOfObject_CloseAsyncWithTheSameTokenTwice_FixKeepsOneNamedToken()
	{
		// Arrange
		var source = CreateSource(
			"""
			class Caller
			{
				public Task Close(Popup<object> popup, CancellationToken token) => popup.CloseAsync({|#0:token|}, token);
			}
			""");
		var fixedSource = CreateSource(
			"""
			class Caller
			{
				public Task Close(Popup<object> popup, CancellationToken token) => popup.CloseAsync(token: token);
			}
			""");

		// Act & Assert
		await VerifyPopupCodeFix(source, fixedSource, CreateExpectedDiagnostic("token", "token"));
	}

	[Fact]
	public async Task PopupOfObject_TwoTrappedCalls_FixAllNamesBothTokenArguments()
	{
		// Arrange
		var source = CreateSource(
			"""
			class Caller
			{
				public async Task Close(Popup<object> popup, CancellationToken token)
				{
					await popup.CloseAsync({|#0:token|});
					await popup.CloseAsync({|#1:token|});
				}
			}
			""");
		var fixedSource = CreateSource(
			"""
			class Caller
			{
				public async Task Close(Popup<object> popup, CancellationToken token)
				{
					await popup.CloseAsync(token: token);
					await popup.CloseAsync(token: token);
				}
			}
			""");

		// Act & Assert
		await VerifyPopupCodeFix(source, fixedSource, CreateExpectedDiagnostic("token", "token", location: 0), CreateExpectedDiagnostic("token", "token", location: 1));
	}

	[Fact]
	public async Task PopupOfObject_TokenOnItsOwnTabIndentedLine_FixKeepsTheTabIndent()
	{
		// Arrange
		var source = CreateSource(
			"""
			class Caller
			{
				public async Task Close(Popup<object> popup, CancellationToken token)
				{
					await popup.CloseAsync(
						{|#0:token|});
				}
			}
			""");
		var fixedSource = CreateSource(
			"""
			class Caller
			{
				public async Task Close(Popup<object> popup, CancellationToken token)
				{
					await popup.CloseAsync(
						token: token);
				}
			}
			""");

		// Act & Assert
		await VerifyPopupCodeFix(source, fixedSource, CreateExpectedDiagnostic("token", "token", location: 0));
	}

	static string CreateSource(string body) =>
		/* language=C#-test */
		//lang=csharp
		$"""
		#nullable enable
		{usings}
		{body}
		""";

	static DiagnosticResult CreateExpectedDiagnostic(string argumentText, string tokenParameterName, int location = 0) =>
		Diagnostic()
			.WithLocation(location)
			.WithSeverity(DiagnosticSeverity.Warning)
			.WithArguments(argumentText, tokenParameterName);

	static Task VerifyPopupAnalyzer(string source, params IReadOnlyList<DiagnosticResult> expected) =>
		VerifyAnalyzerAsync(
			source,
			[
				typeof(Options), // CommunityToolkit.Maui
				typeof(Core.Options), // CommunityToolkit.Maui.Core
			],
			expected);

	static Task VerifyPopupCodeFix(string source, string fixedSource, params DiagnosticResult[] expected) =>
		VerifyCodeFixAsync(
			source,
			expected,
			fixedSource,
			typeof(Options), // CommunityToolkit.Maui
			typeof(Core.Options)); // CommunityToolkit.Maui.Core
}