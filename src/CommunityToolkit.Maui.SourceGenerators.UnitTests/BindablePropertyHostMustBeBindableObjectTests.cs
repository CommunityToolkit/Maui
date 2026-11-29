using Microsoft.CodeAnalysis;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class BindablePropertyHostMustBeBindableObjectTests
{
	const string sourceHeader =
		"""
		using System.ComponentModel;
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		""";

	// The test project has no CommunityToolkit.Mvvm reference; its ObservableObject is a plain INotifyPropertyChanged class, which is what matters here.
	const string observableObjectViewModelSource = sourceHeader +
		"""
		public abstract class ObservableObject : INotifyPropertyChanged
		{
			public event PropertyChangedEventHandler? PropertyChanged;

			protected void OnPropertyChanged(string? propertyName = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
		}

		public partial class MainViewModel : ObservableObject
		{
			[BindableProperty] public partial string? Title { get; set; }
		}
		""";

	const string plainClassSource = sourceHeader +
		"""
		public partial class Counter
		{
			[BindableProperty] public partial int Count { get; set; }
		}
		""";

	const string structSource = sourceHeader +
		"""
		public partial struct Counter
		{
			[BindableProperty] public partial int Count { get; set; }
		}
		""";

	const string recordClassSource = sourceHeader +
		"""
		public partial record Counter
		{
			[BindableProperty] public partial int Count { get; set; }
		}
		""";

	const string recordStructSource = sourceHeader +
		"""
		public partial record struct Counter
		{
			[BindableProperty] public partial int Count { get; set; }
		}
		""";

	// Only the outer type is a BindableObject; the generated accessors in Counter then bind to Card's instance GetValue and fail with CS0120.
	const string classNestedInViewSource = sourceHeader +
		"""
		public partial class Card : ContentView
		{
			public partial class Counter
			{
				[BindableProperty] public partial int Count { get; set; }
			}
		}
		""";

	const string indirectBindableObjectHostSource = sourceHeader +
		"""
		public class CardBase<T> : ContentView
		{
		}

		public partial class Counter : CardBase<int>
		{
			[BindableProperty] public partial int Count { get; set; }
		}
		""";

	static readonly Dictionary<string, (string Source, string HostDeclarationMarker)> hostsThatAreNotBindableObjects = new(StringComparer.Ordinal)
	{
		["ObservableObjectViewModel"] = (observableObjectViewModelSource, "partial class MainViewModel"),
		["PlainClass"] = (plainClassSource, "partial class Counter"),
		["Struct"] = (structSource, "partial struct Counter"),
		["RecordClass"] = (recordClassSource, "partial record Counter"),
		["RecordStruct"] = (recordStructSource, "partial record struct Counter"),
		["ClassNestedInView"] = (classNestedInViewSource, "partial class Counter"),
	};

	public static TheoryData<string> HostShapesThatAreNotBindableObjects => [.. hostsThatAreNotBindableObjects.Keys];

	[Theory]
	[CultureMemberData(nameof(HostShapesThatAreNotBindableObjects))]
	public void BindablePropertyOnHostThatIsNotABindableObject_IsReportedAsOneToolkitErrorInUserCode_AndGeneratedCodeHasNoErrors(string cultureName, string hostShape)
	{
		var (source, hostDeclarationMarker) = hostsThatAreNotBindableObjects[hostShape];
		var propertyLine = GetFirstLineContaining(source, "[BindableProperty]");
		var hostDeclarationLine = GetFirstLineContaining(source, hostDeclarationMarker);

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		var report = $"[{cultureName}] {hostShape}:{Environment.NewLine}{string.Join(Environment.NewLine, result.AllDiagnostics.Select(static diagnostic => diagnostic.Text))}";

		Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id is "CS8785" or "AD0001"), $"A generator or analyzer crashed. {report}");

		var toolkitDiagnostics = result.AllDiagnostics.Where(static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal)).ToList();
		Assert.True(toolkitDiagnostics.Count is 1, $"Expected one MCTSG diagnostic saying the host must derive from BindableObject, found {toolkitDiagnostics.Count}. {report}");

		var toolkitDiagnostic = toolkitDiagnostics[0];
		Assert.True(toolkitDiagnostic.Severity is DiagnosticSeverity.Error, $"{toolkitDiagnostic.Id} is {toolkitDiagnostic.Severity}; the same code fails to build on origin/main, so D5b allows an Error. {report}");
		Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, toolkitDiagnostic.FilePath);
		Assert.True(toolkitDiagnostic.LineSpan.Start.Line == propertyLine || toolkitDiagnostic.LineSpan.Start.Line == hostDeclarationLine, $"{toolkitDiagnostic.Id} is on line {toolkitDiagnostic.LineSpan.Start.Line}, expected the property (line {propertyLine}) or the host declaration (line {hostDeclarationLine}). {report}");
		Assert.Contains("BindableObject", toolkitDiagnostic.Text, StringComparison.Ordinal);

		var errorsOutsideUserCode = result.AllDiagnostics
			.Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error && diagnostic.FilePath != GeneratedCodeCompilation.DefaultSourceFilePath)
			.ToList();
		Assert.True(errorsOutsideUserCode.Count is 0, $"The generated files have errors. {report}");
	}

	// Guards the fix: the ancestry check must walk the whole base chain, including a generic base declared in user code.
	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void BindablePropertyOnHostThatDerivesFromBindableObjectThroughAGenericBase_CompilesCleanly(string cultureName)
	{
		GeneratedCodeCompilation.AssertCompilesCleanly(indirectBindableObjectHostSource, cultureName, "Probe.Counter.g.cs");
	}

	public static TheoryData<string> HostsThatDeriveFromBindableObject => new()
	{
		"BindableObject",
		"Button",
		"ContentView",
	};

	[Theory]
	[CultureMemberData(nameof(HostsThatDeriveFromBindableObject))]
	public void BindablePropertyOnHostThatDerivesFromBindableObject_IsNotReported(string cultureName, string baseTypeName)
	{
		var source = sourceHeader + $"public partial class Counter : {baseTypeName}\n{{\n\t[BindableProperty] public partial int Count {{ get; set; }}\n}}\n";

		GeneratedCodeCompilation.AssertCompilesCleanly(source, cultureName, "Probe.Counter.g.cs");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void BindablePropertyOnHostWhoseBaseTypeDoesNotResolve_IsNotReportedAsNotABindableObject(string cultureName)
	{
		var source = sourceHeader + "public partial class Counter : MissingBase\n{\n\t[BindableProperty] public partial int Count { get; set; }\n}\n";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG037");
	}

	static int GetFirstLineContaining(string source, string marker)
	{
		var lines = source.ReplaceLineEndings("\n").Split('\n');
		var index = Array.FindIndex(lines, line => line.Contains(marker, StringComparison.Ordinal));
		Assert.True(index >= 0, $"The marker \"{marker}\" is not in the source.");
		return index;
	}
}