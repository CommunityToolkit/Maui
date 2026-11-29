using Microsoft.CodeAnalysis;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// Get{Name} and Set{Name} default to public, so a type argument that is less accessible than those methods made the generated file fail with CS0050 and CS0051.
/// The attribute must be reported instead, so the user does not have to read the .g.cs to find that GetterAccessibility, SetterAccessibility or a more accessible type fixes it.
/// </summary>
public class AttachedPropertyTypeAccessibilityTests
{
	const string header =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace P;

		""";

	public static TheoryData<string, string, string, string, string> TypeArgumentsLessAccessibleThanTheGeneratedAccessors => new()
	{
		{
			"internal enum on a public host",
			header + """
				internal enum Mode { A, B }

				[AttachedBindableProperty<Mode>("Mode")]
				public partial class H : View
				{
				}
				""",
			"'P.Mode'",
			"GetMode and SetMode methods",
			"GetterAccessibility and SetterAccessibility"
		},
		{
			"private nested enum through a constructor attribute",
			header + """
				public partial class H : View
				{
					enum Secret { A }

					[AttachedBindableProperty<H.Secret>("S")]
					public H()
					{
					}
				}
				""",
			"'P.H.Secret'",
			"GetS and SetS methods",
			"GetterAccessibility and SetterAccessibility"
		},
		// The enum itself is public, so a fix that reads only the type's declared accessibility misses it.
		{
			"public enum nested in an internal class",
			header + """
				internal static class Modes
				{
					public enum Mode { A, B }
				}

				[AttachedBindableProperty<Modes.Mode>("Mode")]
				public partial class H : View
				{
				}
				""",
			"'P.Modes.Mode'",
			"GetMode and SetMode methods",
			"GetterAccessibility and SetterAccessibility"
		},
		{
			"public generic type with an internal type argument",
			header + """
				internal enum Mode { A, B }

				[AttachedBindableProperty<System.Collections.Generic.List<Mode>>("Modes")]
				public partial class H : View
				{
				}
				""",
			"'P.Mode'",
			"GetModes and SetModes methods",
			"GetterAccessibility and SetterAccessibility"
		},
		{
			"array of an internal enum on a public host",
			header + """
				internal enum Mode { A, B }

				[AttachedBindableProperty<Mode[]>("Modes")]
				public partial class H : View
				{
				}
				""",
			"'P.Mode'",
			"GetModes and SetModes methods",
			"GetterAccessibility and SetterAccessibility"
		},
		// Only Set{Name} is still public, so a fix that checks only the getter misses it.
		{
			"internal enum with an internal getter and the default public setter",
			header + """
				internal enum Mode { A, B }

				[AttachedBindableProperty<Mode>("Mode", GetterAccessibility = AccessModifier.Internal)]
				public partial class H : View
				{
				}
				""",
			"'P.Mode'",
			"SetMode method",
			"SetterAccessibility"
		},
		// protected internal is wider than internal, so a fix that treats it as internal misses it.
		{
			"internal enum with a protected internal getter and no setter",
			header + """
				internal enum Mode { A, B }

				[AttachedBindableProperty<Mode>("Mode", GetterAccessibility = AccessModifier.ProtectedInternal, SetterAccessibility = AccessModifier.None)]
				public partial class H : View
				{
				}
				""",
			"'P.Mode'",
			"GetMode method",
			"GetterAccessibility"
		},
		{
			"public enum nested in a public generic class with an internal type argument",
			header + """
				internal enum Mode { A, B }

				public class Box<T>
				{
					public enum Kind { A, B }
				}

				[AttachedBindableProperty<Box<Mode>.Kind>("Kind")]
				public partial class H : View
				{
				}
				""",
			"'P.Mode'",
			"GetKind and SetKind methods",
			"GetterAccessibility and SetterAccessibility"
		},
		{
			"public class nested in a public generic class with an internal type argument on a static host",
			header + """
				internal class IntT
				{
				}

				public class Pub2<T>
				{
					public class In
					{
					}
				}

				[AttachedBindableProperty<Pub2<IntT>.In>("D")]
				public static partial class H
				{
				}
				""",
			"'P.IntT'",
			"GetD and SetD methods",
			"GetterAccessibility and SetterAccessibility"
		},
		// The generic container is two levels up, so a fix that reads only the direct container's type arguments misses it.
		{
			"public enum two levels inside a public generic class with an internal type argument",
			header + """
				internal enum Mode { A, B }

				public class Outer<T>
				{
					public class Middle
					{
						public enum Kind { A, B }
					}
				}

				[AttachedBindableProperty<Outer<Mode>.Middle.Kind>("Kind")]
				public partial class H : View
				{
				}
				""",
			"'P.Mode'",
			"GetKind and SetKind methods",
			"GetterAccessibility and SetterAccessibility"
		},
		{
			"array of a public enum nested in a public generic class with an internal type argument",
			header + """
				internal enum Mode { A, B }

				public class Box<T>
				{
					public enum Kind { A, B }
				}

				[AttachedBindableProperty<Box<Mode>.Kind[]>("Kinds")]
				public partial class H : View
				{
				}
				""",
			"'P.Mode'",
			"GetKinds and SetKinds methods",
			"GetterAccessibility and SetterAccessibility"
		},
		{
			"list of a public enum nested in a public generic class with an internal type argument",
			header + """
				internal enum Mode { A, B }

				public class Box<T>
				{
					public enum Kind { A, B }
				}

				[AttachedBindableProperty<System.Collections.Generic.List<Box<Mode>.Kind>>("Kinds")]
				public partial class H : View
				{
				}
				""",
			"'P.Mode'",
			"GetKinds and SetKinds methods",
			"GetterAccessibility and SetterAccessibility"
		},
		{
			"public enum nested in a generic class with an internal type argument, internal getter and the default public setter",
			header + """
				internal enum Mode { A, B }

				public class Box<T>
				{
					public enum Kind { A, B }
				}

				[AttachedBindableProperty<Box<Mode>.Kind>("Kind", GetterAccessibility = AccessModifier.Internal)]
				public partial class H : View
				{
				}
				""",
			"'P.Mode'",
			"SetKind method",
			"SetterAccessibility"
		},
	};

	public static TheoryData<string, string> TypeArgumentsAsAccessibleAsTheGeneratedAccessors => new()
	{
		{
			"internal enum on an internal host",
			header + """
				internal enum Mode { A, B }

				[AttachedBindableProperty<Mode>("Mode")]
				internal partial class H : View
				{
				}
				"""
		},
		// The pattern CommunityToolkit.Maui's own StateContainer uses for its internal StateContainerController.
		{
			"internal enum with internal accessors on a public host",
			header + """
				internal enum Mode { A, B }

				[AttachedBindableProperty<Mode>("Mode", GetterAccessibility = AccessModifier.Internal, SetterAccessibility = AccessModifier.Internal)]
				public partial class H : View
				{
				}
				"""
		},
		{
			"internal enum with an internal getter and no setter",
			header + """
				internal enum Mode { A, B }

				[AttachedBindableProperty<Mode>("Mode", GetterAccessibility = AccessModifier.Internal, SetterAccessibility = AccessModifier.None)]
				public partial class H : View
				{
				}
				"""
		},
		{
			"public host nested in an internal class with an internal type",
			header + """
				internal enum Mode { A, B }

				internal static partial class Outer
				{
					[AttachedBindableProperty<Mode>("Mode")]
					public partial class H : View
					{
					}
				}
				"""
		},
		{
			"protected nested type with protected accessors",
			header + """
				[AttachedBindableProperty<H.Level>("Level", GetterAccessibility = AccessModifier.Protected, SetterAccessibility = AccessModifier.Protected)]
				public partial class H : View
				{
					protected enum Level { A, B }
				}
				"""
		},
		{
			"internal accessors declared partial by the user",
			header + """
				internal enum Mode { A, B }

				[AttachedBindableProperty<Mode>("Mode")]
				public partial class H : View
				{
					internal static partial Mode GetMode(BindableObject bindable);

					internal static partial void SetMode(BindableObject bindable, Mode value);
				}
				"""
		},
		{
			"public enum nested in a public generic class with a public type argument",
			header + """
				public enum Mode { A, B }

				public class Box<T>
				{
					public enum Kind { A, B }
				}

				[AttachedBindableProperty<Box<Mode>.Kind>("Kind")]
				public partial class H : View
				{
				}
				"""
		},
		// The fix MCTSG036 tells the user to apply must compile.
		{
			"public enum nested in a generic class with an internal type argument and internal accessors",
			header + """
				internal enum Mode { A, B }

				public class Box<T>
				{
					public enum Kind { A, B }
				}

				[AttachedBindableProperty<Box<Mode>.Kind>("Kind", GetterAccessibility = AccessModifier.Internal, SetterAccessibility = AccessModifier.Internal)]
				public partial class H : View
				{
				}
				"""
		},
		{
			"public enum nested in a generic class with an internal type argument on an internal host",
			header + """
				internal enum Mode { A, B }

				public class Box<T>
				{
					public enum Kind { A, B }
				}

				[AttachedBindableProperty<Box<Mode>.Kind>("Kind")]
				internal partial class H : View
				{
				}
				"""
		},
	};

	[Theory]
	[CultureMemberData(nameof(TypeArgumentsLessAccessibleThanTheGeneratedAccessors))]
	public void TypeArgumentLessAccessibleThanTheGeneratedAccessors_IsReportedOnTheAttribute_InsteadOfBreakingTheGeneratedFile(string cultureName, string caseName, string source, string quotedLeastAccessibleTypeName, string expectedGeneratedMethods, string expectedSettingNames)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var compilerErrors = result.Findings.Where(static finding => finding.Id.StartsWith("CS", StringComparison.Ordinal)).Select(static finding => finding.Text).ToList();
		Assert.True(compilerErrors.Count is 0, $"{caseName}: {string.Join(Environment.NewLine, compilerErrors)}");

		var attributeLine = source.Split('\n').ToList().FindIndex(static line => line.TrimStart().StartsWith("[AttachedBindableProperty", StringComparison.Ordinal));
		var toolkitDiagnostics = result.AllDiagnostics.Where(static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal)).ToList();

		Assert.True(toolkitDiagnostics.Count is 1, $"{caseName}: expected one MCTSG diagnostic. All diagnostics: {string.Join("; ", result.AllDiagnostics.Select(static diagnostic => diagnostic.Text))}");
		Assert.Equal("MCTSG036", toolkitDiagnostics[0].Id);
		Assert.All(toolkitDiagnostics, diagnostic =>
		{
			Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
			Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, diagnostic.FilePath);
			Assert.Equal(attributeLine, diagnostic.LineSpan.Start.Line);
			Assert.Contains($"The type {quotedLeastAccessibleTypeName} used by", diagnostic.Text, StringComparison.Ordinal);
			Assert.Contains($"less accessible than the generated {expectedGeneratedMethods}; set {expectedSettingNames} to", diagnostic.Text, StringComparison.Ordinal);
		});
	}

	[Theory]
	[CultureMemberData(nameof(TypeArgumentsAsAccessibleAsTheGeneratedAccessors))]
	public void TypeArgumentAsAccessibleAsTheGeneratedAccessors_CompilesCleanlyWithoutToolkitDiagnostics(string cultureName, string caseName, string source)
	{
		GeneratedCodeCompilation.AssertCompilesCleanly(source, cultureName, "H.g.cs");

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		var toolkitDiagnostics = result.AllDiagnostics.Where(static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal)).Select(static diagnostic => diagnostic.Text).ToList();
		Assert.True(toolkitDiagnostics.Count is 0, $"{caseName}: {string.Join(Environment.NewLine, toolkitDiagnostics)}");
	}
}