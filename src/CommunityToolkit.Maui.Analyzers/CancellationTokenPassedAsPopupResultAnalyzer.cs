using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace CommunityToolkit.Maui.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class CancellationTokenPassedAsPopupResultAnalyzer : DiagnosticAnalyzer
{
	public const string DiagnosticId = "MCT005";
	public const string TokenParameterNameProperty = "TokenParameterName";

	const string category = "Usage";
	const string closeAsyncMethodName = "CloseAsync";
	const string defaultTokenParameterName = "token";

	static readonly LocalizableString title = new LocalizableResourceString(nameof(Resources.CancellationTokenPassedAsPopupResultTitle), Resources.ResourceManager, typeof(Resources));
	static readonly LocalizableString messageFormat = new LocalizableResourceString(nameof(Resources.CancellationTokenPassedAsPopupResultMessageFormat), Resources.ResourceManager, typeof(Resources));
	static readonly LocalizableString description = new LocalizableResourceString(nameof(Resources.CancellationTokenPassedAsPopupResultDescription), Resources.ResourceManager, typeof(Resources));
	static readonly DiagnosticDescriptor rule = new(DiagnosticId, title, messageFormat, category, DiagnosticSeverity.Warning, isEnabledByDefault: true, description: description);

	public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [rule];

	public override void Initialize(AnalysisContext context)
	{
		context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
		context.EnableConcurrentExecution();
		context.RegisterCompilationStartAction(static compilationContext =>
		{
			var popupOfResultType = compilationContext.Compilation.GetTypeByMetadataName("CommunityToolkit.Maui.Views.Popup`1");
			var cancellationTokenType = compilationContext.Compilation.GetTypeByMetadataName("System.Threading.CancellationToken");
			if (popupOfResultType is null || cancellationTokenType is null)
			{
				return;
			}

			var closeWithResultMethod = popupOfResultType.GetMembers(closeAsyncMethodName)
				.OfType<IMethodSymbol>()
				.FirstOrDefault(method => method.Parameters.Length is 2
					&& SymbolEqualityComparer.Default.Equals(method.Parameters[0].Type, popupOfResultType.TypeParameters[0])
					&& SymbolEqualityComparer.Default.Equals(method.Parameters[1].Type, cancellationTokenType));
			if (closeWithResultMethod is null)
			{
				return;
			}

			compilationContext.RegisterOperationAction(
				operationContext => AnalyzeInvocation(operationContext, closeWithResultMethod, cancellationTokenType),
				OperationKind.Invocation);
		});
	}

	static void AnalyzeInvocation(OperationAnalysisContext context, IMethodSymbol closeWithResultMethod, INamedTypeSymbol cancellationTokenType)
	{
		var invocation = (IInvocationOperation)context.Operation;
		if (!string.Equals(invocation.TargetMethod.Name, closeAsyncMethodName, StringComparison.Ordinal))
		{
			return;
		}

		// An override in the receiver's type is the TargetMethod, so only the root method identifies Popup<T>.CloseAsync(T, CancellationToken).
		var rootMethod = invocation.TargetMethod;
		while (rootMethod.OverriddenMethod is not null)
		{
			rootMethod = rootMethod.OverriddenMethod;
		}

		if (!SymbolEqualityComparer.Default.Equals(rootMethod.OriginalDefinition, closeWithResultMethod))
		{
			return;
		}

		var resultArgument = invocation.Arguments.FirstOrDefault(static argument => argument.Parameter?.Ordinal is 0);
		if (resultArgument is null
			|| resultArgument.ArgumentKind is not ArgumentKind.Explicit
			|| resultArgument.Syntax is not ArgumentSyntax { NameColon: null }
			|| resultArgument.Value is not IConversionOperation { IsImplicit: true } conversion
			|| !SymbolEqualityComparer.Default.Equals(conversion.Operand.Type, cancellationTokenType))
		{
			return;
		}

		var tokenParameterName = GetTokenParameterName(invocation.Instance?.Type, cancellationTokenType);
		var properties = ImmutableDictionary<string, string?>.Empty.Add(TokenParameterNameProperty, tokenParameterName);

		context.ReportDiagnostic(Diagnostic.Create(
			rule,
			resultArgument.Syntax.GetLocation(),
			properties,
			conversion.Operand.Syntax.ToString(),
			tokenParameterName));
	}

	// Named arguments bind to the parameter names of the most derived declaration the receiver can see, and an app override may rename the parameter.
	static string GetTokenParameterName(ITypeSymbol? receiverType, INamedTypeSymbol cancellationTokenType)
	{
		for (var type = receiverType; type is not null; type = type.BaseType)
		{
			var tokenOnlyCloseMethod = type.GetMembers(closeAsyncMethodName)
				.OfType<IMethodSymbol>()
				.FirstOrDefault(method => method.Parameters.Length is 1
					&& SymbolEqualityComparer.Default.Equals(method.Parameters[0].Type, cancellationTokenType));

			if (tokenOnlyCloseMethod is not null)
			{
				return tokenOnlyCloseMethod.Parameters[0].Name;
			}
		}

		return defaultTokenParameterName;
	}
}