using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class ErrorObsoleteDeclaredFieldTests
{
	const string usings = "using System;\nusing CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\n\nnamespace Probe;\n\n";

	static readonly Dictionary<string, (string Source, string FileFragment)> sources = new()
	{
		["RegularField"] = (usings + "public partial class Counter : BindableObject\n{\n\t[Obsolete(\"old\", true)]\n\tpublic static readonly BindableProperty CountProperty;\n\n\t[Obsolete(\"old\", true)]\n\t[BindableProperty]\n\tpublic partial int Count { get; set; }\n}\n", "Counter"),
		["ReadOnlyRegularField"] = (usings + "public partial class Counter : BindableObject\n{\n\t[Obsolete(\"old\", true)]\n\tpublic static readonly BindableProperty CountProperty;\n\n\t[Obsolete(\"old\", true)]\n\t[BindableProperty]\n\tpublic partial int Count { get; private set; }\n}\n", "Counter"),
		["RegularFieldOnly"] = (usings + "public partial class Counter : BindableObject\n{\n\t[Obsolete(\"use Count\", true)]\n\tpublic static readonly BindableProperty CountProperty;\n\n\t[BindableProperty]\n\tpublic partial int Count { get; set; }\n}\n", "Counter"),
		["RegularFieldOnlyFactory"] = (usings + "public partial class Counter : BindableObject\n{\n\t[Obsolete(\"use Count\", true)]\n\tpublic static readonly BindableProperty CountProperty = CreateCountProperty();\n\n\t[BindableProperty]\n\tpublic partial int Count { get; set; }\n}\n", "Counter"),
		["ReadOnlyRegularFieldOnly"] = (usings + "public partial class Counter : BindableObject\n{\n\t[Obsolete(\"use Count\", true)]\n\tpublic static readonly BindableProperty CountProperty;\n\n\t[BindableProperty]\n\tpublic partial int Count { get; private set; }\n}\n", "Counter"),
		["AttachedGetterDeclared"] = (usings + "[AttachedBindableProperty<int>(\"Rating\")]\npublic static partial class Stars\n{\n\t[Obsolete(\"old\", true)]\n\tpublic static readonly BindableProperty RatingProperty;\n\tpublic static partial int GetRating(BindableObject bindable);\n}\n", "Stars"),
		["AttachedSetterDeclared"] = (usings + "[AttachedBindableProperty<int>(\"Rating\")]\npublic static partial class Stars\n{\n\t[Obsolete(\"old\", true)]\n\tpublic static readonly BindableProperty RatingProperty;\n\tpublic static partial void SetRating(BindableObject bindable, int value);\n}\n", "Stars"),
		["AttachedNothingDeclared"] = (usings + "[AttachedBindableProperty<int>(\"Rating\")]\npublic static partial class Stars\n{\n\t[Obsolete(\"old\", true)]\n\tpublic static readonly BindableProperty RatingProperty;\n}\n", "Stars"),
		["AttachedAllDeclared"] = (usings + "[AttachedBindableProperty<int>(\"Rating\")]\npublic static partial class Stars\n{\n\t[Obsolete(\"old\", true)]\n\tpublic static readonly BindableProperty RatingProperty;\n\t[Obsolete(\"old\", true)]\n\tpublic static partial int GetRating(BindableObject bindable);\n\t[Obsolete(\"old\", true)]\n\tpublic static partial void SetRating(BindableObject bindable, int value);\n}\n", "Stars"),
		["AttachedReadOnly"] = (usings + "[AttachedBindableProperty<int>(\"Rating\", SetterAccessibility = AccessModifier.Private)]\npublic static partial class Stars\n{\n\t[Obsolete(\"old\", true)]\n\tpublic static readonly BindableProperty RatingProperty;\n}\n", "Stars"),
		["RegularConstructorAssignsObsoleteAttachedField"] = (usings + "[AttachedBindableProperty<int>(\"Rating\")]\npublic partial class Mixed : BindableObject\n{\n\tpublic static readonly BindableProperty CountProperty;\n\n\t[Obsolete(\"old\", true)]\n\tpublic static readonly BindableProperty RatingProperty;\n\n\t[BindableProperty]\n\tpublic partial int Count { get; set; }\n}\n", "Mixed"),
	};

	public static TheoryData<string, string> Cases()
	{
		var data = new TheoryData<string, string>();
		foreach (var shape in sources.Keys)
		{
			foreach (var culture in new[] { "", "tr-TR", "az-Latn-AZ" })
			{
				data.Add(shape, culture);
			}
		}

		return data;
	}

	[Theory]
	[MemberData(nameof(Cases))]
	public void ErrorObsoleteDeclaredFieldCompilesWithoutCompilerErrors(string shape, string cultureName)
	{
		var (source, fileFragment) = sources[shape];
		GeneratedCodeCompilation.AssertCompilesCleanly(source, cultureName, fileFragment);
	}
}