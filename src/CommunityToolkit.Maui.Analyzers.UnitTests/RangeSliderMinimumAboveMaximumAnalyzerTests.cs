using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;
using Xunit;
using static CommunityToolkit.Maui.Analyzers.UnitTests.CSharpAnalyzerVerifier<CommunityToolkit.Maui.Analyzers.RangeSliderMinimumAboveMaximumAnalyzer>;

namespace CommunityToolkit.Maui.Analyzers.UnitTests;

public class RangeSliderMinimumAboveMaximumAnalyzerTests
{
	// Stands in for the toolkit's control, so these tests don't reference the library
	const string rangeSliderSource =
		"""
		namespace CommunityToolkit.Maui.Views
		{
			public class RangeSlider : Microsoft.Maui.Controls.View
			{
				public double Minimum { get; set; }

				public double Maximum { get; set; }
			}
		}
		""";

	[Fact]
	public void DiagnosticId_IsMCT006()
	{
		// Arrange
		const string expectedDiagnosticId = "MCT006";

		// Act
		var actualDiagnosticId = RangeSliderMinimumAboveMaximumAnalyzer.DiagnosticId;

		// Assert
		Assert.Equal(expectedDiagnosticId, actualDiagnosticId);
	}

	[Theory]
	[InlineData("""<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:toolkit="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"><toolkit:RangeSlider {|#0:Minimum|}="100" Maximum="0" /></ContentPage>""", "100", "0")]
	[InlineData("""<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:views="clr-namespace:CommunityToolkit.Maui.Views;assembly=CommunityToolkit.Maui"><views:RangeSlider Maximum="0" {|#0:Minimum|}="100" /></ContentPage>""", "100", "0")]
	[InlineData("""<ContentPage x:Class="App.Page"><toolkit:RangeSlider {|#0:Minimum|}="100" Maximum="0" /></ContentPage>""", "100", "0")]
	[InlineData("""<toolkit:RangeSlider {|#0:Minimum|}="1.5" Maximum="-1.5" />""", "1.5", "-1.5")]
	[InlineData("""<ContentPage xmlns:views="using:CommunityToolkit.Maui.Views"><views:RangeSlider {|#0:Minimum|}="100" Maximum="0" /></ContentPage>""", "100", "0")]
	[InlineData("""<ContentPage><RangeSlider xmlns="http://schemas.microsoft.com/dotnet/2022/maui/toolkit" {|#0:Minimum|}="100" Maximum="0" /></ContentPage>""", "100", "0")]
	[InlineData("""<ContentPage xmlns:controls="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"><Grid xmlns:controls="clr-namespace:App.Controls" /><controls:RangeSlider {|#0:Minimum|}="100" Maximum="0" /></ContentPage>""", "100", "0")]
	[InlineData("""<ContentPage xmlns:controls="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"><Grid xmlns:controls="clr-namespace:App.Controls"><Label /></Grid><controls:RangeSlider {|#0:Minimum|}="100" Maximum="0" /></ContentPage>""", "100", "0")]
	[InlineData("""<CollectionView><CollectionView.ItemTemplate><DataTemplate><toolkit:RangeSlider {|#0:Minimum|}="1,000" Maximum="999.5"></toolkit:RangeSlider></DataTemplate></CollectionView.ItemTemplate></CollectionView>""", "1000", "999.5")]
	[InlineData("<ContentPage>\r\n\t<!-- ı İ -->\r\n\t<toolkit:RangeSlider\r\n\t\tMaximum=\"0\"\r\n\t\t{|#0:Minimum|}=\"5\" />\r\n</ContentPage>", "5", "0")]
	public async Task XamlWithReversedNumbers_ReportsOnMinimum(string xaml, string minimum, string maximum)
	{
		// Arrange
		var expected = CreateExpectedDiagnostic(minimum, maximum);

		// Act & Assert
		await VerifyXaml(xaml, expected);
	}

	[Theory]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	[InlineData("de-DE")]
	public async Task XamlUnderACommaDecimalCulture_IsReadAndReportedInvariant(string cultureName)
	{
		// Arrange
		var originalCulture = CultureInfo.CurrentCulture;
		CultureInfo.CurrentCulture = new CultureInfo(cultureName);

		try
		{
			// Act & Assert
			await VerifyXaml(
				"""<StackLayout><toolkit:RangeSlider Minimum="5" Maximum="1,000" /><toolkit:RangeSlider {|#0:Minimum|}="2.5" Maximum="0.5" /></StackLayout>""",
				CreateExpectedDiagnostic("2.5", "0.5"));
		}
		finally
		{
			CultureInfo.CurrentCulture = originalCulture;
		}
	}

	[Theory]
	[InlineData("""<ContentPage><toolkit:RangeSlider Minimum="100" Maximum="200" /></ContentPage>""")]
	[InlineData("""<ContentPage><toolkit:RangeSlider Minimum="0" Maximum="0" /></ContentPage>""")]
	[InlineData("""<ContentPage><toolkit:RangeSlider Minimum="5" /></ContentPage>""")]
	[InlineData("""<ContentPage><toolkit:RangeSlider Maximum="-5" /></ContentPage>""")]
	[InlineData("""<ContentPage><toolkit:RangeSlider Minimum="18" Maximum="{Binding MaximumAge}" /></ContentPage>""")]
	[InlineData("""<ContentPage><toolkit:RangeSlider Minimum="100" Maximum="{StaticResource Limit}" /></ContentPage>""")]
	[InlineData("""<ContentPage><toolkit:RangeSlider Minimum="{OnPlatform Default=100, iOS=0}" Maximum="10" /></ContentPage>""")]
	[InlineData("""<ContentPage><toolkit:RangeSlider><toolkit:RangeSlider.Minimum>100</toolkit:RangeSlider.Minimum><toolkit:RangeSlider.Maximum>0</toolkit:RangeSlider.Maximum></toolkit:RangeSlider></ContentPage>""")]
	[InlineData("""<Style TargetType="toolkit:RangeSlider"><Setter Property="Minimum" Value="100" /><Setter Property="Maximum" Value="0" /></Style>""")]
	[InlineData("""<ContentPage><!-- <toolkit:RangeSlider Minimum="100" Maximum="0" /> --></ContentPage>""")]
	[InlineData("""<ContentPage><toolkit:RangeSlider Minimum="100" Maxim""")]
	[InlineData("""<ContentPage><Slider Minimum="100" Maximum="0" /><Label Text="RangeSlider" /></ContentPage>""")]
	[InlineData("""<ContentPage><sliders:SfRangeSlider Minimum="100" Maximum="0" /></ContentPage>""")]
	public async Task XamlWithoutTwoReversedNumbers_ReportsNothing(string xaml)
	{
		// Act & Assert
		await VerifyXaml(xaml);
	}

	[Theory]
	[InlineData("""<ContentPage xmlns:toolkit="http://schemas.microsoft.com/dotnet/2022/maui/toolkit" xmlns:local="clr-namespace:App.Controls"><local:RangeSlider Minimum="100" Maximum="0" /></ContentPage>""")]
	[InlineData("""<ContentPage xmlns:local="using:App.Controls"><local:RangeSlider Minimum="100" Maximum="0" /></ContentPage>""")]
	[InlineData("""<ContentPage xmlns:views="clr-namespace:CommunityToolkit.Maui.Views.Custom;assembly=App"><views:RangeSlider Minimum="100" Maximum="0" /></ContentPage>""")]
	[InlineData("""<ContentPage xmlns:toolkit="http://schemas.syncfusion.com/maui/toolkit"><toolkit:RangeSlider Minimum="100" Maximum="0" /></ContentPage>""")]
	[InlineData("""<ContentPage xmlns:toolkit="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"><Grid xmlns:toolkit="clr-namespace:App.Controls"><toolkit:RangeSlider Minimum="100" Maximum="0" /></Grid></ContentPage>""")]
	[InlineData("""<ContentPage><local:RangeSlider Minimum="100" Maximum="0" /></ContentPage>""")]
	[InlineData("""<ContentPage><RangeSlider Minimum="100" Maximum="0" /></ContentPage>""")]
	[InlineData("""<ContentPage xmlns="http://schemas.microsoft.com/dotnet/maui/global"><RangeSlider Minimum="100" Maximum="0" /></ContentPage>""")]
	public async Task AnotherLibrarysRangeSliderInXaml_ReportsNothing(string xaml)
	{
		// Act & Assert
		await VerifyXaml(xaml);
	}

	[Theory]
	[InlineData("http://schemas.microsoft.com/dotnet/2022/maui/toolkit", """<ContentPage><RangeSlider {|#0:Minimum|}="100" Maximum="0" /></ContentPage>""")]
	[InlineData("http://schemas.microsoft.com/dotnet/2022/maui/toolkit", """<ContentPage xmlns="http://schemas.microsoft.com/dotnet/maui/global"><RangeSlider {|#0:Minimum|}="100" Maximum="0" /></ContentPage>""")]
	[InlineData("CommunityToolkit.Maui.Views", """<ContentPage><RangeSlider {|#0:Minimum|}="100" Maximum="0" /></ContentPage>""")]
	public async Task XamlWithoutAPrefix_ReportsOnceTheAppAddsTheToolkitToTheGlobalNamespace(string addedNamespace, string xaml)
	{
		// Arrange
		var source =
			$"""
			[assembly: Microsoft.Maui.Controls.XmlnsDefinition("http://schemas.microsoft.com/dotnet/maui/global", "{addedNamespace}")]

			{rangeSliderSource}
			""";

		// Act & Assert
		await VerifyAnalyzerAsync(source, [], [("Page.xaml", xaml)], CreateExpectedDiagnostic("100", "0"));
	}

	[Fact]
	public async Task XamlInAnAppWithoutTheRangeSlider_ReportsNothing()
	{
		// Arrange
		const string xaml = """<local:RangeSlider Minimum="100" Maximum="0" />""";

		// Act & Assert
		await VerifyAnalyzerAsync("", [], [("Page.xaml", xaml)]);
	}

	[Theory]
	[InlineData("RangeSlider slider = new RangeSlider { {|#0:Minimum = 100|}, Maximum = 0 };", "100", "0")]
	[InlineData("RangeSlider slider = new() { Maximum = -0.5, {|#0:Minimum = highest|} };", "100", "-0.5")]
	[InlineData("RangeSlider slider = new PriceSlider { {|#0:Minimum = 1.5f|}, Maximum = .5 };", "1.5", "0.5")]
	public async Task ObjectInitializerWithReversedConstants_ReportsOnMinimum(string statement, string minimum, string maximum)
	{
		// Arrange
		var source = CreateSource(statement);

		// Act & Assert
		await VerifyAnalyzerAsync(source, [], CreateExpectedDiagnostic(minimum, maximum));
	}

	[Theory]
	[InlineData("var slider = new RangeSlider { Minimum = 100, Maximum = 200 };")]
	[InlineData("var slider = new RangeSlider { Minimum = 5 };")]
	[InlineData("var slider = new RangeSlider { Maximum = -5 };")]
	[InlineData("var slider = new RangeSlider { Minimum = 18, Maximum = loaded };")]
	[InlineData("var slider = new RangeSlider { Minimum = loaded, Maximum = 0 };")]
	[InlineData("var slider = new RangeSlider { Minimum = 0, Maximum = 0 };")]
	[InlineData("var slider = new Microsoft.Maui.Controls.Slider { Minimum = 100, Maximum = 0 };")]
	public async Task ObjectInitializerWithoutTwoReversedConstants_ReportsNothing(string statement)
	{
		// Arrange
		var source = CreateSource(statement);

		// Act & Assert
		await VerifyAnalyzerAsync(source, []);
	}

	[Fact]
	public async Task StatementsThatSetMinimumThenMaximum_ReportNothing()
	{
		// Arrange
		var source = CreateSource(
			"""
			var slider = new RangeSlider();
			slider.Minimum = 100;
			slider.Maximum = 0;
			""");

		// Act & Assert
		await VerifyAnalyzerAsync(source, []);
	}

	// The other tests use a stand-in, which would still pass after the toolkit renamed the control or its properties
	[Fact]
	public async Task ToolkitsRangeSliderInXaml_ReportsOnMinimum()
	{
		// Arrange
		const string xaml = """<ContentPage><toolkit:RangeSlider {|#0:Minimum|}="100" Maximum="0" /></ContentPage>""";

		// Act & Assert
		await VerifyAnalyzerAsync("", [typeof(Views.RangeSlider), typeof(Core.IRangeSlider)], [("Page.xaml", xaml)], CreateExpectedDiagnostic("100", "0"));
	}

	[Fact]
	public async Task ToolkitsRangeSliderInAnObjectInitializer_ReportsOnMinimum()
	{
		// Arrange
		const string source =
			"""
			using CommunityToolkit.Maui.Views;

			class Caller
			{
				RangeSlider Create() => new() { {|#0:Minimum = 100|}, Maximum = 0 };
			}
			""";

		// Act & Assert
		await VerifyAnalyzerAsync(source, [typeof(Views.RangeSlider), typeof(Core.IRangeSlider)], CreateExpectedDiagnostic("100", "0"));
	}

	static string CreateSource(string statements) =>
		$$"""
		using CommunityToolkit.Maui.Views;

		class PriceSlider : RangeSlider
		{
		}

		class Caller
		{
			const double highest = 100;

			void Create(double loaded)
			{
				{{statements}}
			}
		}

		{{rangeSliderSource}}
		""";

	static DiagnosticResult CreateExpectedDiagnostic(string minimum, string maximum) =>
		Diagnostic()
			.WithLocation(0)
			.WithSeverity(DiagnosticSeverity.Warning)
			.WithArguments(minimum, maximum);

	static Task VerifyXaml(string xaml, params IReadOnlyList<DiagnosticResult> expected) =>
		VerifyAnalyzerAsync(rangeSliderSource, [], [("Page.xaml", xaml)], expected);
}