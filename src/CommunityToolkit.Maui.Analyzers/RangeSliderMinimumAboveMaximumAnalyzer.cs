using System.Collections.Immutable;
using System.Globalization;
using System.Xml;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace CommunityToolkit.Maui.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class RangeSliderMinimumAboveMaximumAnalyzer : DiagnosticAnalyzer
{
	public const string DiagnosticId = "MCT006";

	const string category = "Usage";
	const string helpLink = "https://learn.microsoft.com/dotnet/communitytoolkit/maui/views/range-slider";
	const string rangeSliderTypeName = "RangeSlider";
	const string minimumPropertyName = "Minimum";
	const string maximumPropertyName = "Maximum";
	const string toolkitClrNamespace = "CommunityToolkit.Maui.Views";
	const string toolkitXmlNamespace = "http://schemas.microsoft.com/dotnet/2022/maui/toolkit";
	const string toolkitXmlPrefix = "toolkit";
	const string xmlnsAttributeName = "xmlns";
	const string globalXmlNamespace = "http://schemas.microsoft.com/dotnet/maui/global";

	static readonly LocalizableString title = new LocalizableResourceString(nameof(Resources.RangeSliderMinimumAboveMaximumTitle), Resources.ResourceManager, typeof(Resources));
	static readonly LocalizableString messageFormat = new LocalizableResourceString(nameof(Resources.RangeSliderMinimumAboveMaximumMessageFormat), Resources.ResourceManager, typeof(Resources));
	static readonly LocalizableString description = new LocalizableResourceString(nameof(Resources.RangeSliderMinimumAboveMaximumDescription), Resources.ResourceManager, typeof(Resources));
	static readonly DiagnosticDescriptor rule = new(DiagnosticId, title, messageFormat, category, DiagnosticSeverity.Warning, isEnabledByDefault: true, description: description, helpLinkUri: helpLink);

	public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [rule];

	public override void Initialize(AnalysisContext context)
	{
		context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
		context.EnableConcurrentExecution();
		context.RegisterCompilationStartAction(static compilationContext =>
		{
			var rangeSliderType = compilationContext.Compilation.GetTypeByMetadataName($"{toolkitClrNamespace}.{rangeSliderTypeName}");
			if (rangeSliderType is null)
			{
				return;
			}

			compilationContext.RegisterOperationAction(operationContext => AnalyzeObjectInitializer(operationContext, rangeSliderType), OperationKind.ObjectOrCollectionInitializer);

			// The C# that .NET MAUI generates from XAML doesn't point back to it, so read the XAML files, which .NET MAUI passes as additional files
			var isToolkitInGlobalXmlNamespace = IsToolkitInGlobalXmlNamespace(compilationContext.Compilation);
			compilationContext.RegisterAdditionalFileAction(fileContext => AnalyzeXaml(fileContext, isToolkitInGlobalXmlNamespace));
		});
	}

	static void AnalyzeObjectInitializer(OperationAnalysisContext context, INamedTypeSymbol rangeSliderType)
	{
		ISimpleAssignmentOperation? minimumAssignment = null;
		double? minimum = null;
		double? maximum = null;

		foreach (var assignment in ((IObjectOrCollectionInitializerOperation)context.Operation).Initializers.OfType<ISimpleAssignmentOperation>())
		{
			if (assignment.Target is not IPropertyReferenceOperation propertyReference
				|| !SymbolEqualityComparer.Default.Equals(propertyReference.Property.ContainingType, rangeSliderType))
			{
				continue;
			}

			switch (propertyReference.Property.Name)
			{
				case minimumPropertyName:
					minimumAssignment = assignment;
					minimum = assignment.Value.ConstantValue.Value as double?;
					break;

				case maximumPropertyName:
					maximum = assignment.Value.ConstantValue.Value as double?;
					break;
			}
		}

		if (minimumAssignment is not null && minimum > maximum)
		{
			context.ReportDiagnostic(CreateDiagnostic(minimumAssignment.Syntax.GetLocation(), minimum.Value, maximum.Value));
		}
	}

	// An app can add the toolkit to .NET MAUI's global XML namespace, which needs no prefix. .NET MAUI reads this only from the app's own assembly.
	static bool IsToolkitInGlobalXmlNamespace(Compilation compilation) =>
		compilation.Assembly.GetAttributes().Any(static attribute =>
			attribute.AttributeClass?.ToDisplayString() is "Microsoft.Maui.Controls.XmlnsDefinitionAttribute"
			&& attribute.ConstructorArguments.Length is 2
			&& attribute.ConstructorArguments[0].Value is globalXmlNamespace
			&& attribute.ConstructorArguments[1].Value is toolkitXmlNamespace or toolkitClrNamespace);

	static void AnalyzeXaml(AdditionalFileAnalysisContext context, bool isToolkitInGlobalXmlNamespace)
	{
		if (!context.AdditionalFile.Path.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase)
			|| context.AdditionalFile.GetText(context.CancellationToken) is not SourceText text)
		{
			return;
		}

		var xaml = text.ToString();
		if (!xaml.Contains(rangeSliderTypeName))
		{
			return;
		}

		// .NET MAUI lets a XAML file leave out its xmlns declarations, and a reader that resolves namespaces throws there
		using var reader = new XmlTextReader(new StringReader(xaml)) { Namespaces = false, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
		var declaredNamespaces = new XmlNamespaceManager(reader.NameTable);

		try
		{
			while (reader.Read())
			{
				context.CancellationToken.ThrowIfCancellationRequested();

				if (reader.NodeType is XmlNodeType.EndElement)
				{
					declaredNamespaces.PopScope();
				}
				else if (reader.NodeType is XmlNodeType.Element)
				{
					var isEmptyElement = reader.IsEmptyElement;

					declaredNamespaces.PushScope();
					AddDeclaredNamespaces(reader, declaredNamespaces);

					if (IsToolkitRangeSlider(reader.Name, declaredNamespaces, isToolkitInGlobalXmlNamespace))
					{
						AnalyzeRangeSlider(context, text, reader);
					}

					if (isEmptyElement)
					{
						declaredNamespaces.PopScope();
					}
				}
			}
		}
		catch (XmlException)
		{
			// The developer is still typing, and the XAML compiler reports what stays invalid
		}
	}

	static void AddDeclaredNamespaces(XmlTextReader reader, XmlNamespaceManager declaredNamespaces)
	{
		while (reader.MoveToNextAttribute())
		{
			var (prefix, name) = SplitName(reader.Name);

			if (prefix.Length is 0 && name is xmlnsAttributeName)
			{
				declaredNamespaces.AddNamespace(string.Empty, reader.Value);
			}
			// The manager throws for the two prefixes that XML reserves
			else if (prefix is xmlnsAttributeName && name is not ("xml" or xmlnsAttributeName))
			{
				declaredNamespaces.AddNamespace(name, reader.Value);
			}
		}

		reader.MoveToElement();
	}

	static void AnalyzeRangeSlider(AdditionalFileAnalysisContext context, SourceText text, XmlTextReader reader)
	{
		if (!TryParseNumber(reader.GetAttribute(minimumPropertyName), out var minimum)
			|| !TryParseNumber(reader.GetAttribute(maximumPropertyName), out var maximum)
			|| !(minimum > maximum))
		{
			return;
		}

		reader.MoveToAttribute(minimumPropertyName);
		var minimumNameSpan = new TextSpan(text.Lines[reader.LineNumber - 1].Start + reader.LinePosition - 1, minimumPropertyName.Length);
		var location = Location.Create(context.AdditionalFile.Path, minimumNameSpan, text.Lines.GetLinePositionSpan(minimumNameSpan));

		context.ReportDiagnostic(CreateDiagnostic(location, minimum, maximum));
	}

	// Another library's or the app's own RangeSlider can support a Minimum above its Maximum
	static bool IsToolkitRangeSlider(string elementName, XmlNamespaceManager declaredNamespaces, bool isToolkitInGlobalXmlNamespace)
	{
		var (prefix, name) = SplitName(elementName);
		if (name is not rangeSliderTypeName)
		{
			return false;
		}

		var xmlNamespace = declaredNamespaces.LookupNamespace(prefix);
		if (string.IsNullOrEmpty(xmlNamespace))
		{
			return prefix is toolkitXmlPrefix || (prefix.Length is 0 && isToolkitInGlobalXmlNamespace);
		}

		return xmlNamespace is toolkitXmlNamespace
			|| (xmlNamespace is globalXmlNamespace && isToolkitInGlobalXmlNamespace)
			|| xmlNamespace.Split(';')[0] is $"clr-namespace:{toolkitClrNamespace}" or $"using:{toolkitClrNamespace}";
	}

	static (string Prefix, string Name) SplitName(string qualifiedName)
	{
		var separatorIndex = qualifiedName.IndexOf(':');

		return separatorIndex < 0
			? (string.Empty, qualifiedName)
			: (qualifiedName.Substring(0, separatorIndex), qualifiedName.Substring(separatorIndex + 1));
	}

	// The number style and culture of .NET MAUI's XAML compiler
	static bool TryParseNumber(string? value, out double number) => double.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out number);

	static Diagnostic CreateDiagnostic(Location location, double minimum, double maximum) =>
		Diagnostic.Create(rule, location, minimum.ToString(CultureInfo.InvariantCulture), maximum.ToString(CultureInfo.InvariantCulture));
}