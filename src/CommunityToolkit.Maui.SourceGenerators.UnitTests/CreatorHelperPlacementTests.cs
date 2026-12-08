using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class CreatorHelperPlacementTests : BaseTest
{
	[Theory]
	[InlineData("", "private", "System.Collections.Generic.List<string>", "new System.Collections.Generic.List<string>()")]
	[InlineData("", "protected", "System.Collections.Generic.List<string>", "new System.Collections.Generic.List<string>()")]
	[InlineData("", "private protected", "System.Collections.Generic.List<string>", "new System.Collections.Generic.List<string>()")]
	[InlineData("", "private", "System.Collections.Generic.List<string>", "new()")]
	[InlineData("", "private", "System.Guid", "System.Guid.NewGuid()")]
	[InlineData("", "protected", "System.TimeSpan", "System.TimeSpan.FromSeconds(1)")]
	[InlineData("tr-TR", "private", "System.Collections.Generic.List<string>", "new System.Collections.Generic.List<string>()")]
	[InlineData("tr-TR", "protected", "System.TimeSpan", "System.TimeSpan.FromSeconds(1.5)")]
	[InlineData("az-Latn-AZ", "private protected", "System.Guid", "System.Guid.NewGuid()")]
	public void GeneratedCode_Compiles_WhenNestedHostIsInaccessibleOutsideItsContainerAndInitializerCannotBeFolded(string cultureName, string hostAccessibility, string propertyType, string initializer)
	{
		var result = GeneratedCodeCompilation.Run(CreateNestedHostSource(hostAccessibility, propertyType, initializer), cultureName, TestContext.Current.CancellationToken);

		AssertGeneratedNestedHost(result);
		Assert.True(result.Diagnostics.Count == 0, string.Join(Environment.NewLine, result.Diagnostics));
	}

	// Control rows: hosts the old namespace-level helper could already reach.
	[Theory]
	[InlineData("public")]
	[InlineData("internal")]
	[InlineData("protected internal")]
	public void GeneratedCode_Compiles_WhenNestedHostIsAccessibleInsideTheAssemblyAndInitializerCannotBeFolded(string hostAccessibility)
	{
		var result = GeneratedCodeCompilation.Run(CreateNestedHostSource(hostAccessibility, "System.Collections.Generic.List<string>", "new System.Collections.Generic.List<string>()"), "", TestContext.Current.CancellationToken);

		AssertGeneratedNestedHost(result);
		Assert.True(result.Diagnostics.Count == 0, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[Theory]
	[InlineData("private")]
	[InlineData("protected")]
	[InlineData("private protected")]
	public void GeneratedCode_Compiles_WhenInaccessibleNestedHostIsGenericAndInitializerCannotBeFolded(string hostAccessibility)
	{
		var source = $$"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Probe;

			public partial class Outer
			{
				{{hostAccessibility}} partial class Inner<T> : View
				{
					[BindableProperty]
					public partial System.Collections.Generic.List<T> Items { get; set; } = new System.Collections.Generic.List<T>();
				}
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, "", TestContext.Current.CancellationToken);

		AssertGeneratedNestedHost(result);
		Assert.True(result.Diagnostics.Count == 0, string.Join(Environment.NewLine, result.Diagnostics));
	}

	static string CreateNestedHostSource(string hostAccessibility, string propertyType, string initializer) => $$"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		public partial class Outer
		{
			{{hostAccessibility}} partial class Inner : View
			{
				[BindableProperty]
				public partial {{propertyType}} Value { get; set; } = {{initializer}};
			}
		}
		""";

	// An empty diagnostics list proves nothing unless the generator actually emitted the nested host.
	static void AssertGeneratedNestedHost(GeneratedCodeResult result) =>
		Assert.True(result.Sources.Values.Any(static source => source.Contains("partial class Inner", StringComparison.Ordinal)), "No generated file declares the nested host. Generated: " + string.Join(", ", result.Sources.Keys));

	const string obsoleteAsErrorClassSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using System;
		using System.Collections.Generic;
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace ObsoleteErrorConsumer;

		[Obsolete("Use another view", true)]
		public partial class ObsoleteClassView : BindableObject
		{
			[BindableProperty]
			public partial List<int> Items { get; set; } = new();
		}
		""";

	const string obsoleteAsErrorPropertySource =
		/* language=C#-test */
		//lang=csharp
		"""
		using System;
		using System.Collections.Generic;
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace ObsoleteErrorConsumer;

		public partial class ObsoletePropertyView : BindableObject
		{
			[Obsolete("Use Items", true)]
			[BindableProperty]
			public partial List<int> LegacyItems { get; set; } = new();
		}
		""";


	const string obsoleteAsErrorPropertyInGenericClassSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using System;
		using System.Collections.Generic;
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace ObsoleteErrorConsumer;

		public partial class GenericObsoletePropertyView<T> : BindableObject
		{
			[Obsolete("Use Items", true)]
			[BindableProperty]
			public partial List<int> LegacyItems { get; set; } = new();
		}
		""";

	const string obsoleteAsErrorReadOnlyPropertiesSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using System;
		using System.Collections.Generic;
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace ObsoleteErrorConsumer;

		public partial class ObsoleteReadOnlyPropertyView : BindableObject
		{
			[Obsolete("Use Items", true)]
			[BindableProperty]
			public partial List<int> LegacyItems { get; } = new();

			[Obsolete("Use Items", true)]
			[BindableProperty]
			public partial List<int> LegacyPrivateSetItems { get; private set; } = new();
		}
		""";

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void GeneratedCode_CompilesWithoutErrors_WhenReadOnlyPropertyIsObsoleteAsErrorAndNeedsDefaultValueHelper(string cultureName)
	{
		AssertGeneratedCodeCompilesWithoutObsoleteErrors(obsoleteAsErrorReadOnlyPropertiesSource, cultureName, "ObsoleteErrorConsumer.ObsoleteReadOnlyPropertyView.g.cs");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void GeneratedCode_CompilesWithoutErrors_WhenDeclaringClassIsObsoleteAsErrorAndPropertyNeedsDefaultValueHelper(string cultureName)
	{
		AssertGeneratedCodeCompilesWithoutObsoleteErrors(obsoleteAsErrorClassSource, cultureName, "ObsoleteErrorConsumer.ObsoleteClassView.g.cs");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void GeneratedCode_CompilesWithoutErrors_WhenPropertyIsObsoleteAsErrorAndNeedsDefaultValueHelper(string cultureName)
	{
		AssertGeneratedCodeCompilesWithoutObsoleteErrors(obsoleteAsErrorPropertySource, cultureName, "ObsoleteErrorConsumer.ObsoletePropertyView.g.cs");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void GeneratedCode_CompilesWithoutErrors_WhenPropertyOfGenericClassIsObsoleteAsErrorAndNeedsDefaultValueHelper(string cultureName)
	{
		AssertGeneratedCodeCompilesWithoutObsoleteErrors(obsoleteAsErrorPropertyInGenericClassSource, cultureName, "ObsoleteErrorConsumer.GenericObsoletePropertyView-1.g.cs");
	}

	static void AssertGeneratedCodeCompilesWithoutObsoleteErrors(string source, string cultureName, string expectedGeneratedFileName)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.True(result.HasFile(expectedGeneratedFileName), $"Missing {expectedGeneratedFileName}. Generated: {string.Join(", ", result.Sources.Keys)}");
		Assert.DoesNotContain(result.Findings, static finding => finding.Id is "CS0619");
		Assert.True(result.Diagnostics.Count == 0, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[Theory]
	[InlineData("public")]
	[InlineData("private")]
	public void GeneratedCode_NestsTheCreatorHelperInTheHost_ForNonGenericHosts(string hostAccessibility)
	{
		var result = GeneratedCodeCompilation.Run(CreateNestedHostSource(hostAccessibility, "System.Collections.Generic.List<string>", "new()"), "", TestContext.Current.CancellationToken);

		var generated = string.Concat(result.Sources.Values);
		Assert.DoesNotContain("file static class", generated, StringComparison.Ordinal);
		Assert.Contains("static class __InnerBindablePropertyInitHelpers", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("static volatile", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void GeneratedCode_CompilesWithoutErrors_WhenOuterTypeIsObsoleteAsErrorAndNestedHostNeedsCreatorHelper(string cultureName)
	{
		const string source =
			/* language=C#-test */
			//lang=csharp
			"""
			using System;
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace ObsoleteErrorConsumer;

			[Obsolete("Use another view", true)]
			public partial class ObsoleteOuter
			{
				private partial class Inner : BindableObject
				{
					[BindableProperty]
					public partial System.Collections.Generic.List<int> Items { get; set; } = new();
				}
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.Findings, static finding => finding.Id is "CS0619");
		Assert.True(result.Diagnostics.Count == 0, string.Join(Environment.NewLine, result.Diagnostics));
	}
}