using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

// Generated files declare the user's namespace and no usings, so a name printed without global:: is looked up through that namespace first
// and a sibling namespace or type that shares its first segment hides the real one, although the user's own code compiles.
public class NameShadowingTests : BaseTest
{
	public static TheoryData<string, string, string> ShadowingCases { get; } = CreateShadowingCases();

	[Theory]
	[MemberData(nameof(ShadowingCases))]
	public void GeneratedCode_CompilesCleanly_WhenSiblingNamespacesOrTypesShadowEmittedNames(string cultureName, string source, string expectedFileFragment)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.True(result.Sources.Keys.Any(key => key.EndsWith(expectedFileFragment, StringComparison.Ordinal)), $"No generated file ends with \"{expectedFileFragment}\". Generated: {string.Join(", ", result.Sources.Keys)}");
		Assert.True(result.Diagnostics.Count == 0, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void BindablePropertyOutput_QualifiesBindingModeWithGlobal_WhenNoModeIsSet(string cultureName)
	{
		var source = GeneratedCodeCompilation.Run(GetBindablePropertySiblingMicrosoftSource(), cultureName, TestContext.Current.CancellationToken).GetSource("MyApp.Models.Counter.g.cs");

		Assert.Contains("(global::Microsoft.Maui.Controls.BindingMode)0", source, StringComparison.Ordinal);
		Assert.DoesNotContain(" (Microsoft.Maui", source, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void ReadOnlyBindablePropertyOutput_QualifiesBindingModeWithGlobal(string cultureName)
	{
		var result = GeneratedCodeCompilation.Run(GetReadOnlyBindablePropertySiblingMicrosoftSource(), cultureName, TestContext.Current.CancellationToken);
		var generated = result.GetSource("MyApp.Models.Counter.g.cs");

		Assert.Contains("global::Microsoft.Maui.Controls.BindingMode.OneWayToSource", generated, StringComparison.Ordinal);
		Assert.True(result.Diagnostics.Count == 0, string.Join(Environment.NewLine, result.Diagnostics));
	}

	static string GetReadOnlyBindablePropertySiblingMicrosoftSource() =>
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace MyApp.Microsoft
		{
			public class Marker { }
		}

		namespace MyApp.Models
		{
			public partial class Counter : BindableObject
			{
				[BindableProperty]
				public partial int Count { get; private set; }
			}
		}
		""";

	static string GetBindablePropertySiblingMicrosoftSource() =>
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;

		namespace MyApp.Microsoft
		{
			public class Marker { }
		}

		namespace MyApp.Models
		{
			public partial class Counter : global::Microsoft.Maui.Controls.BindableObject
			{
				[BindableProperty]
				public partial int Count { get; set; }
			}
		}
		""";

	static TheoryData<string, string, string> CreateShadowingCases()
	{
		var cases = new List<(string Source, string FileFragment)>
		{
			(GetBindablePropertySiblingMicrosoftSource(), "MyApp.Models.Counter.g.cs"),
			(GetReadOnlyBindablePropertySiblingMicrosoftSource(), "MyApp.Models.Counter.g.cs"),
			(
				"""
				using CommunityToolkit.Maui;
				using Microsoft.Maui.Controls;

				namespace App.Microsoft
				{
					public class Marker { }
				}

				namespace App
				{
					public partial class Counter : View
					{
						[BindableProperty(DefaultBindingMode = BindingMode.TwoWay)]
						public partial int Count { get; set; }
					}
				}
				""", "App.Counter.g.cs"),
			(
				"""
				using CommunityToolkit.Maui;
				using Microsoft.Maui.Controls;

				namespace MyApp.System
				{
					public class Marker { }
				}

				namespace MyApp.Models
				{
					public partial class Schedule : BindableObject
					{
						[BindableProperty]
						public partial global::System.TimeSpan Delay { get; set; }

						[BindableProperty]
						public partial global::System.Collections.Generic.List<int> Values { get; set; }
					}
				}
				""", "MyApp.Models.Schedule.g.cs"),
			(
				"""
				using CommunityToolkit.Maui;
				using Microsoft.Maui.Controls;

				namespace Contoso.Models
				{
					public class Item { }
				}

				namespace App.Contoso
				{
					public class Marker { }
				}

				namespace App
				{
					public partial class ItemView : View
					{
						[BindableProperty]
						public partial global::Contoso.Models.Item Model { get; set; }
					}
				}
				""", "App.ItemView.g.cs"),
			(
				"""
				using CommunityToolkit.Maui;
				using Microsoft.Maui.Controls;

				namespace App.Controls
				{
					public class App { }

					public partial class Counter : View
					{
						[BindableProperty]
						public partial int Count { get; set; }
					}
				}
				""", "App.Controls.Counter.g.cs"),
			(
				"""
				using CommunityToolkit.Maui;
				using Microsoft.Maui.Controls;

				namespace App.Controls
				{
					public class App { }

					[AttachedBindableProperty<int>("Rank")]
					public partial class Host : View
					{
					}
				}
				""", "App.Controls.Host.g.cs"),
			(
				"""
				using CommunityToolkit.Maui;
				using Microsoft.Maui.Controls;

				namespace App.Microsoft
				{
					public class Marker { }
				}

				namespace App
				{
					[AttachedBindableProperty<int>("Rank", DefaultBindingMode = BindingMode.TwoWay)]
					public partial class Host : View
					{
					}
				}
				""", "App.Host.g.cs"),
			(
				"""
				using CommunityToolkit.Maui;
				using Microsoft.Maui.Controls;

				namespace App.System
				{
					public class Marker { }
				}

				namespace App
				{
					[AttachedBindableProperty<global::System.TimeSpan>("Delay", SetterAccessibility = AccessModifier.Private)]
					public static partial class Host
					{
					}
				}
				""", "App.Host.g.cs"),
			(
				"""
				using CommunityToolkit.Maui;
				using Microsoft.Maui.Controls;

				namespace App.System
				{
					public class Marker { }
				}

				namespace App
				{
					public partial class Gen<T> : View
					{
						[BindableProperty]
						public partial global::System.TimeSpan Delay { get; set; }

						[BindableProperty]
						public partial T? Item { get; set; }
					}

					public partial class Outer
					{
						public partial class Inner : View
						{
							[BindableProperty]
							public partial global::System.TimeSpan Delay { get; set; } = global::System.TimeSpan.FromSeconds(global::System.Environment.TickCount);
						}
					}
				}
				""", "App.Gen-1.g.cs"),
			(
				"""
				using CommunityToolkit.Maui;
				using Microsoft.Maui.Controls;

				namespace App.Microsoft
				{
					public class Marker { }
				}

				namespace App
				{
					public partial class Computed : View
					{
						[BindableProperty]
						public partial string Identifier { get; set; } = global::System.Guid.NewGuid().ToString();
					}
				}
				""", "App.Computed.g.cs"),
			(
				"""
				using CommunityToolkit.Maui;
				using Microsoft.Maui;
				using Microsoft.Maui.Controls;

				public partial class GlobalView : View
				{
					[BindableProperty]
					public partial int Count { get; set; }
				}

				[AttachedBindableProperty<int>("Rank")]
				public partial class GlobalHost : View
				{
				}
				""", "GlobalView.g.cs"),
		};

		var data = new TheoryData<string, string, string>();
		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			foreach (var (source, fileFragment) in cases)
			{
				data.Add(cultureName, source, fileFragment);
			}
		}

		return data;
	}
}