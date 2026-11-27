using System.Collections.Immutable;
using CommunityToolkit.Maui.SourceGenerators.Helpers;
using CommunityToolkit.Maui.SourceGenerators.Models;
using Microsoft.CodeAnalysis;

namespace CommunityToolkit.Maui.SourceGenerators;

static class BindablePropertyGeneratorDiagnostics
{
	const string category = "BindablePropertyGenerator";

	public static readonly DiagnosticDescriptor UnsupportedPropertyAccessibility = new(
		"MCTSG005",
		"[BindableProperty] property has unsupported accessibility",
		"The [BindableProperty] property '{0}' is {1}; only public, internal and protected internal properties are supported",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor ExplicitInterfaceImplementation = new(
		"MCTSG006",
		"[BindableProperty] cannot be used on an explicit interface implementation",
		"The [BindableProperty] property '{0}' explicitly implements an interface member; declare it as a public, internal or protected internal property instead",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor UnsupportedSetterAccessibility = new(
		"MCTSG007",
		"[BindableProperty] property has an unsupported setter",
		"The setter of the [BindableProperty] property '{0}' has an accessibility that is not supported",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor InvalidAttachedPropertyName = new(
		"MCTSG008",
		"[AttachedBindableProperty] name is not valid",
		"The name {0} is not valid for an attached property; use a non-empty identifier that starts with an uppercase letter",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor InvalidAttachedPropertyAccessibility = new(
		"MCTSG009",
		"[AttachedBindableProperty] accessibility is not valid",
		"{0} = {1} is not valid for the attached property '{2}'; use a defined AccessModifier ({3})",
		category,
		DiagnosticSeverity.Error,
		true);

	static readonly ImmutableDictionary<string, DiagnosticDescriptor> descriptorsById = ImmutableDictionary.CreateRange(StringComparer.Ordinal,
	[
		CreateEntry(UnsupportedPropertyAccessibility),
		CreateEntry(ExplicitInterfaceImplementation),
		CreateEntry(UnsupportedSetterAccessibility),
		CreateEntry(InvalidAttachedPropertyName),
		CreateEntry(InvalidAttachedPropertyAccessibility),
	]);

	public static void Report(SourceProductionContext context, EquatableArray<DiagnosticInfo> diagnostics)
	{
		foreach (var diagnosticInfo in diagnostics.AsSpan())
		{
			context.ReportDiagnostic(diagnosticInfo.ToDiagnostic(descriptorsById[diagnosticInfo.DescriptorId]));
		}
	}

	static KeyValuePair<string, DiagnosticDescriptor> CreateEntry(DiagnosticDescriptor descriptor) => new(descriptor.Id, descriptor);
}