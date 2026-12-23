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
			var rangeSliderType = compilationContext.Compilation.GetTypeByMetadataName($"CommunityToolkit.Maui.Views.{rangeSliderTypeName}");
			if (rangeSliderType is null)
			{
				return;
			}

			compilationContext.RegisterOperationAction(operationContext => AnalyzeObjectInitializer(operationContext, rangeSliderType), OperationKind.ObjectOrCollectionInitializer);

			// The C# that .NET MAUI generates from XAML doesn't point back to it, so read the XAML files, which .NET MAUI passes as additional files
			compilationContext.RegisterAdditionalFileAction(AnalyzeXaml);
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

	static void AnalyzeXaml(AdditionalFileAnalysisContext context)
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

		try
		{
			while (reader.Read())
			{
				context.CancellationToken.ThrowIfCancellationRequested();

				if (reader.NodeType is not XmlNodeType.Element
					|| !IsRangeSlider(reader.Name)
					|| !TryParseNumber(reader.GetAttribute(minimumPropertyName), out var minimum)
					|| !TryParseNumber(reader.GetAttribute(maximumPropertyName), out var maximum)
					|| !(minimum > maximum))
				{
					continue;
				}

				reader.MoveToAttribute(minimumPropertyName);
				var minimumNameSpan = new TextSpan(text.Lines[reader.LineNumber - 1].Start + reader.LinePosition - 1, minimumPropertyName.Length);
				var location = Location.Create(context.AdditionalFile.Path, minimumNameSpan, text.Lines.GetLinePositionSpan(minimumNameSpan));

				context.ReportDiagnostic(CreateDiagnostic(location, minimum, maximum));
			}
		}
		catch (XmlException)
		{
			// The developer is still typing, and the XAML compiler reports what stays invalid
		}
	}

	static bool IsRangeSlider(string elementName) => elementName.Substring(elementName.IndexOf(':') + 1) is rangeSliderTypeName;

	// The number style and culture of .NET MAUI's XAML compiler
	static bool TryParseNumber(string? value, out double number) => double.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out number);

	static Diagnostic CreateDiagnostic(Location location, double minimum, double maximum) =>
		Diagnostic.Create(rule, location, minimum.ToString(CultureInfo.InvariantCulture), maximum.ToString(CultureInfo.InvariantCulture));
}