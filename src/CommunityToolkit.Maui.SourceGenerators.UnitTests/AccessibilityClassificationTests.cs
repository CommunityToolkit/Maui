using System.Globalization;
using CommunityToolkit.Maui.Analyzers.BindableProperty;
using CommunityToolkit.Maui.SourceGenerators.Generators;
using CommunityToolkit.Maui.SourceGenerators.Helpers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// Classifies every Roslyn <see cref="Accessibility"/> and every CTM <see cref="AccessModifier"/> against each switch in the generators and analyzers.
/// A value that is not in the tables fails these tests, so a Roslyn or CTM update cannot add an accessibility that the generators silently mishandle.
/// </summary>
public class AccessibilityClassificationTests
{
	const string newAccessibilityAdvice = "Roslyn or CTM added an accessibility. Open a PR that adds it to the generators (BindablePropertyRules, BindablePropertyAttributeSourceGenerator, AttachedBindablePropertyRules, AttachedBindablePropertyAttributeSourceGenerator, TextColorToGenerator, EffectiveAccessibility, and in CommunityToolkit.Maui.Analyzers.CodeFixes AccessibilityDomain, DeclarationModifiers and BindablePropertyDeclarationCodeFixProvider), to the MCTSG005, MCTSG007, MCTSG009 and MCTSG013 messages, and to the classification tables in AccessibilityClassificationTests.cs.";

	// Rows for Private, PrivateProtected and Protected state what the generator does if it ever reaches them; MCTSG005 rejects such a property first.
	static readonly Dictionary<Accessibility, AccessibilityClassification> classifications = new()
	{
		[Accessibility.NotApplicable] = new(IsSupportedProperty: false, IsSupportedSetter: false, DisplayText: "notapplicable", RestrictedGetterKeywords: string.Empty, PropertyKeyword: "public", SetterIsReadOnly: false, SetterKeywords: " ", ClassKeyword: string.Empty, Modifier: null, ExtensionClassModifier: null, CodeFixKeywordKinds: [SyntaxKind.PrivateKeyword], CodeFixDomain: AccessibilityDomain.Domain.Everywhere),
		[Accessibility.Private] = new(IsSupportedProperty: false, IsSupportedSetter: true, DisplayText: "private", RestrictedGetterKeywords: "private ", PropertyKeyword: "public", SetterIsReadOnly: true, SetterKeywords: "private ", ClassKeyword: "private", Modifier: AccessModifier.Private, ExtensionClassModifier: null, CodeFixKeywordKinds: [SyntaxKind.PrivateKeyword], CodeFixDomain: AccessibilityDomain.Domain.None),
		[Accessibility.ProtectedAndInternal] = new(IsSupportedProperty: false, IsSupportedSetter: true, DisplayText: "private protected", RestrictedGetterKeywords: "private protected ", PropertyKeyword: "public", SetterIsReadOnly: true, SetterKeywords: "private protected ", ClassKeyword: "private protected", Modifier: AccessModifier.PrivateProtected, ExtensionClassModifier: null, CodeFixKeywordKinds: [SyntaxKind.PrivateKeyword, SyntaxKind.ProtectedKeyword], CodeFixDomain: AccessibilityDomain.Domain.DerivedTypesInAssembly),
		[Accessibility.Protected] = new(IsSupportedProperty: false, IsSupportedSetter: true, DisplayText: "protected", RestrictedGetterKeywords: "protected ", PropertyKeyword: "public", SetterIsReadOnly: true, SetterKeywords: "protected ", ClassKeyword: "protected", Modifier: AccessModifier.Protected, ExtensionClassModifier: null, CodeFixKeywordKinds: [SyntaxKind.ProtectedKeyword], CodeFixDomain: AccessibilityDomain.Domain.DerivedTypesInAssembly | AccessibilityDomain.Domain.DerivedTypesOutsideAssembly),
		[Accessibility.Internal] = new(IsSupportedProperty: true, IsSupportedSetter: true, DisplayText: "internal", RestrictedGetterKeywords: "internal ", PropertyKeyword: "internal", SetterIsReadOnly: false, SetterKeywords: "internal ", ClassKeyword: "internal", Modifier: AccessModifier.Internal, ExtensionClassModifier: "internal", CodeFixKeywordKinds: [SyntaxKind.InternalKeyword], CodeFixDomain: AccessibilityDomain.Domain.DerivedTypesInAssembly | AccessibilityDomain.Domain.OtherTypesInAssembly),
		[Accessibility.ProtectedOrInternal] = new(IsSupportedProperty: true, IsSupportedSetter: true, DisplayText: "protected internal", RestrictedGetterKeywords: "protected internal ", PropertyKeyword: "protected internal", SetterIsReadOnly: false, SetterKeywords: "protected internal ", ClassKeyword: "protected internal", Modifier: AccessModifier.ProtectedInternal, ExtensionClassModifier: "internal", CodeFixKeywordKinds: [SyntaxKind.ProtectedKeyword, SyntaxKind.InternalKeyword], CodeFixDomain: AccessibilityDomain.Domain.DerivedTypesInAssembly | AccessibilityDomain.Domain.DerivedTypesOutsideAssembly | AccessibilityDomain.Domain.OtherTypesInAssembly),
		[Accessibility.Public] = new(IsSupportedProperty: true, IsSupportedSetter: true, DisplayText: "public", RestrictedGetterKeywords: string.Empty, PropertyKeyword: "public", SetterIsReadOnly: false, SetterKeywords: " ", ClassKeyword: "public", Modifier: AccessModifier.Public, ExtensionClassModifier: "public", CodeFixKeywordKinds: [SyntaxKind.PublicKeyword], CodeFixDomain: AccessibilityDomain.Domain.Everywhere),
	};

	// Each value lists every accessibility it is at least as accessible as, excluding itself. NotApplicable is not an accessibility that C# can declare.
	static readonly Dictionary<Accessibility, Accessibility[]> accessibilitiesCoveredByEach = new()
	{
		[Accessibility.Public] = [Accessibility.ProtectedOrInternal, Accessibility.Internal, Accessibility.Protected, Accessibility.ProtectedAndInternal, Accessibility.Private],
		[Accessibility.ProtectedOrInternal] = [Accessibility.Internal, Accessibility.Protected, Accessibility.ProtectedAndInternal, Accessibility.Private],
		[Accessibility.Internal] = [Accessibility.ProtectedAndInternal, Accessibility.Private],
		[Accessibility.Protected] = [Accessibility.ProtectedAndInternal, Accessibility.Private],
		[Accessibility.ProtectedAndInternal] = [Accessibility.Private],
		[Accessibility.Private] = [],
	};

	// None means "write no such method" for a getter or setter, so it is invalid only for the bindable property field.
	static readonly Dictionary<AccessModifier, AccessModifierClassification> modifierClassifications = new()
	{
		[AccessModifier.Public] = new(Accessibility.Public, "public ", IsReadOnlySetter: false, IsProtectedFamily: false, ProtectedFamilyName: null, IsValidForBindablePropertyField: true, IsValidForAccessor: true),
		[AccessModifier.Internal] = new(Accessibility.Internal, "internal ", IsReadOnlySetter: false, IsProtectedFamily: false, ProtectedFamilyName: null, IsValidForBindablePropertyField: true, IsValidForAccessor: true),
		[AccessModifier.ProtectedInternal] = new(Accessibility.ProtectedOrInternal, "protected internal ", IsReadOnlySetter: false, IsProtectedFamily: true, ProtectedFamilyName: "ProtectedInternal", IsValidForBindablePropertyField: true, IsValidForAccessor: true),
		[AccessModifier.Protected] = new(Accessibility.Protected, "protected ", IsReadOnlySetter: true, IsProtectedFamily: true, ProtectedFamilyName: "Protected", IsValidForBindablePropertyField: true, IsValidForAccessor: true),
		[AccessModifier.PrivateProtected] = new(Accessibility.ProtectedAndInternal, "private protected ", IsReadOnlySetter: true, IsProtectedFamily: true, ProtectedFamilyName: "PrivateProtected", IsValidForBindablePropertyField: true, IsValidForAccessor: true),
		[AccessModifier.Private] = new(Accessibility.Private, "private ", IsReadOnlySetter: true, IsProtectedFamily: false, ProtectedFamilyName: null, IsValidForBindablePropertyField: true, IsValidForAccessor: true),
		[AccessModifier.None] = new(Accessibility.Public, null, IsReadOnlySetter: true, IsProtectedFamily: false, ProtectedFamilyName: null, IsValidForBindablePropertyField: false, IsValidForAccessor: true),
	};

	// Roslyn also names Friend, ProtectedAndFriend and ProtectedOrFriend as aliases of the Internal values, so Enum.GetValues repeats them.
	static Accessibility[] DistinctAccessibilities { get; } = [.. Enum.GetValues<Accessibility>().Distinct()];

	public static TheoryData<Accessibility> AllAccessibilities => [.. DistinctAccessibilities];

	public static TheoryData<AccessModifier> AllAccessModifiers => [.. Enum.GetValues<AccessModifier>()];

	public static TheoryData<string, Accessibility> AllAccessibilitiesInEachCulture
	{
		get
		{
			var data = new TheoryData<string, Accessibility>();
			foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
			{
				foreach (var accessibility in DistinctAccessibilities)
				{
					data.Add(cultureName, accessibility);
				}
			}

			return data;
		}
	}

	public static TheoryData<int> AccessModifierValuesOutsideTheEnum => [-1, 7, 99, int.MaxValue, int.MinValue];

	public static TheoryData<Accessibility, Accessibility> DeclarableAccessibilityPairs
	{
		get
		{
			var data = new TheoryData<Accessibility, Accessibility>();
			foreach (var first in accessibilitiesCoveredByEach.Keys)
			{
				foreach (var second in accessibilitiesCoveredByEach.Keys)
				{
					data.Add(first, second);
				}
			}

			return data;
		}
	}

	[Fact]
	public void EveryRoslynAccessibility_IsClassified()
	{
		var unclassified = DistinctAccessibilities.Where(static accessibility => !classifications.ContainsKey(accessibility)).ToList();

		Assert.True(unclassified.Count is 0, $"Not classified: {string.Join(", ", unclassified)}. {newAccessibilityAdvice}");
		Assert.Equal(DistinctAccessibilities.Length, classifications.Count);
	}

	[Fact]
	public void EveryAccessModifier_IsClassified()
	{
		var unclassified = Enum.GetValues<AccessModifier>().Where(static modifier => !modifierClassifications.ContainsKey(modifier)).ToList();

		Assert.True(unclassified.Count is 0, $"Not classified: {string.Join(", ", unclassified)}. {newAccessibilityAdvice}");
		Assert.Equal(Enum.GetValues<AccessModifier>().Length, modifierClassifications.Count);
	}

	[Fact]
	public void EveryDeclarableAccessibility_HasExactlyOneAccessModifierThatGeneratesIt()
	{
		var declarableAccessibilities = DistinctAccessibilities.Where(static accessibility => accessibility is not Accessibility.NotApplicable);

		foreach (var accessibility in declarableAccessibilities)
		{
			var modifiers = modifierClassifications.Where(pair => pair.Key is not AccessModifier.None && pair.Value.Accessibility == accessibility).ToList();
			Assert.True(modifiers.Count is 1, $"{accessibility} has {modifiers.Count} AccessModifier values. {newAccessibilityAdvice}");
			Assert.Equal(modifiers[0].Key, classifications[accessibility].Modifier);
		}
	}

	[Theory]
	[MemberData(nameof(AllAccessibilities))]
	public void IsSupportedPropertyAccessibility_MatchesTheClassification(Accessibility accessibility)
	{
		var row = GetClassification(accessibility);

		Assert.Equal(row.IsSupportedProperty, BindablePropertyRules.IsSupportedPropertyAccessibility(accessibility));
	}

	[Theory]
	[MemberData(nameof(AllAccessibilities))]
	public void IsSupportedSetterAccessibility_MatchesTheClassification(Accessibility accessibility)
	{
		var row = GetClassification(accessibility);

		Assert.Equal(row.IsSupportedSetter, BindablePropertyRules.IsSupportedSetterAccessibility(accessibility));
	}

	[Theory]
	[MemberData(nameof(AllAccessibilitiesInEachCulture))]
	public void GetAccessibilityDisplayText_MatchesTheClassificationInEveryCulture(string cultureName, Accessibility accessibility)
	{
		var row = GetClassification(accessibility);
		var originalCulture = CultureInfo.CurrentCulture;
		var originalUICulture = CultureInfo.CurrentUICulture;

		try
		{
			CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(cultureName);

			Assert.Equal(row.DisplayText, BindablePropertyRules.GetAccessibilityDisplayText(accessibility));
		}
		finally
		{
			CultureInfo.CurrentCulture = originalCulture;
			CultureInfo.CurrentUICulture = originalUICulture;
		}
	}

	[Theory]
	[MemberData(nameof(AllAccessibilities))]
	public void GetRestrictedGetterKeywords_MatchesTheClassification(Accessibility accessibility)
	{
		var row = GetClassification(accessibility);

		Assert.Equal(row.RestrictedGetterKeywords, BindablePropertyAttributeSourceGenerator.GetRestrictedGetterKeywords(accessibility));
	}

	[Theory]
	[MemberData(nameof(AllAccessibilities))]
	public void GetPropertyAccessibility_MatchesTheClassification(Accessibility accessibility)
	{
		var row = GetClassification(accessibility);

		Assert.Equal(row.PropertyKeyword, BindablePropertyAttributeSourceGenerator.GetPropertyAccessibility(accessibility));
	}

	[Theory]
	[MemberData(nameof(AllAccessibilities))]
	public void GetSetterAccessibilityOfAPublicProperty_MatchesTheClassification(Accessibility setterAccessibility)
	{
		var row = GetClassification(setterAccessibility);

		var (isReadOnly, keywords) = BindablePropertyRules.GetSetterAccessibility(Accessibility.Public, setterAccessibility);

		Assert.Equal(row.SetterIsReadOnly, isReadOnly);
		Assert.Equal(row.SetterKeywords, keywords);
	}

	[Theory]
	[InlineData(Accessibility.Internal)]
	[InlineData(Accessibility.ProtectedOrInternal)]
	[InlineData(Accessibility.Public)]
	public void GetSetterAccessibility_LeavesTheSetterKeywordEmptyWhenItMatchesTheProperty(Accessibility propertyAccessibility)
	{
		Assert.Equal((false, " "), BindablePropertyRules.GetSetterAccessibility(propertyAccessibility, propertyAccessibility));
	}

	[Theory]
	[MemberData(nameof(AllAccessibilities))]
	public void RoslynKeywordTextOfAClassAccessibility_MatchesTheClassification(Accessibility accessibility)
	{
		var row = GetClassification(accessibility);

		Assert.Equal(row.ClassKeyword, SyntaxFacts.GetText(accessibility));
	}

	[Theory]
	[MemberData(nameof(AllAccessModifiers))]
	public void AccessModifierAccessibility_MatchesTheClassification(AccessModifier modifier)
	{
		var row = GetClassification(modifier);

		Assert.Equal(row.Accessibility, AttachedBindablePropertyRules.GetAccessibility((int)modifier));
	}

	[Theory]
	[MemberData(nameof(AllAccessModifiers))]
	public void AccessModifierKeyword_MatchesTheClassification(AccessModifier modifier)
	{
		var row = GetClassification(modifier);

		Assert.Equal(row.Keyword, AttachedBindablePropertyAttributeSourceGenerator.GetAccessibilityKeyword((int)modifier));
	}

	[Theory]
	[MemberData(nameof(AllAccessModifiers))]
	public void IsReadOnlySetterAccessModifier_MatchesTheClassification(AccessModifier modifier)
	{
		var row = GetClassification(modifier);

		Assert.Equal(row.IsReadOnlySetter, AttachedBindablePropertyRules.IsReadOnlySetterAccessModifier((int)modifier));
	}

	[Theory]
	[MemberData(nameof(AllAccessModifiers))]
	public void IsProtectedFamily_MatchesTheClassification(AccessModifier modifier)
	{
		var row = GetClassification(modifier);

		Assert.Equal(row.IsProtectedFamily, AttachedBindablePropertyRules.IsProtectedFamily((int)modifier));
	}

	[Theory]
	[MemberData(nameof(AllAccessModifiers))]
	public void GetAccessModifierName_NamesEveryProtectedFamilyModifier(AccessModifier modifier)
	{
		var row = GetClassification(modifier);
		if (!row.IsProtectedFamily)
		{
			return;
		}

		Assert.Equal(row.ProtectedFamilyName, AttachedBindablePropertyRules.GetAccessModifierName((int)modifier));
		Assert.Equal(modifier.ToString(), AttachedBindablePropertyRules.GetAccessModifierName((int)modifier));
	}

	[Theory]
	[MemberData(nameof(AllAccessModifiers))]
	public void IsValidAccessModifier_MatchesTheClassification(AccessModifier modifier)
	{
		var row = GetClassification(modifier);

		Assert.Equal(row.IsValidForBindablePropertyField, AttachedBindablePropertyRules.IsValidAccessModifier((int)modifier, isBindablePropertyField: true));
		Assert.Equal(row.IsValidForAccessor, AttachedBindablePropertyRules.IsValidAccessModifier((int)modifier, isBindablePropertyField: false));
	}

	[Theory]
	[MemberData(nameof(AccessModifierValuesOutsideTheEnum))]
	public void IsValidAccessModifier_RejectsEveryValueOutsideTheEnum(int value)
	{
		Assert.False(AttachedBindablePropertyRules.IsValidAccessModifier(value, isBindablePropertyField: true));
		Assert.False(AttachedBindablePropertyRules.IsValidAccessModifier(value, isBindablePropertyField: false));
	}

	[Theory]
	[MemberData(nameof(AllAccessModifiers))]
	public void IsNoneAccessModifier_IsTrueOnlyForNone(AccessModifier modifier)
	{
		Assert.Equal(modifier is AccessModifier.None, AttachedBindablePropertyRules.IsNoneAccessModifier((int)modifier));
	}

	[Fact]
	public void Mctsg009ValidNameLists_EqualTheClassifiedNamesInEnumOrder()
	{
		var fieldNames = Enum.GetValues<AccessModifier>().Where(static modifier => modifierClassifications[modifier].IsValidForBindablePropertyField).Select(static modifier => modifier.ToString());
		var accessorNames = Enum.GetValues<AccessModifier>().Where(static modifier => modifierClassifications[modifier].IsValidForAccessor).Select(static modifier => modifier.ToString());

		Assert.Equal(AttachedBindablePropertyRules.ValidBindablePropertyAccessModifierNames, string.Join(", ", fieldNames));
		Assert.Equal(AttachedBindablePropertyRules.ValidAccessModifierNames, string.Join(", ", accessorNames));
	}

	[Fact]
	public void Mctsg013Alternatives_ListEveryValidModifierThatIsNotProtectedFamily()
	{
		var allowedForField = GetNamesAllowedOnStaticHost(static row => row.IsValidForBindablePropertyField);
		var allowedForAccessor = GetNamesAllowedOnStaticHost(static row => row.IsValidForAccessor);

		Assert.Equal(AttachedBindablePropertyRules.BindablePropertyFieldHostAlternatives, JoinWithOr(allowedForField));
		Assert.Equal(AttachedBindablePropertyRules.AccessorHostAlternatives, JoinWithOr(allowedForAccessor));
	}

	[Fact]
	public void AccessibilitiesCoveredByEach_ListsEveryClassifiedDeclarableAccessibility()
	{
		var declarable = classifications.Keys.Where(static accessibility => accessibility is not Accessibility.NotApplicable).ToHashSet();

		Assert.True(declarable.SetEquals(accessibilitiesCoveredByEach.Keys), $"EffectiveAccessibility table is out of step with the classification. {newAccessibilityAdvice}");
		foreach (var covered in accessibilitiesCoveredByEach.Values.SelectMany(static values => values))
		{
			Assert.Contains(covered, declarable);
		}
	}

	[Theory]
	[MemberData(nameof(AllAccessibilities))]
	public void TextColorToExposure_MatchesTheClassification(Accessibility accessibility)
	{
		var row = GetClassification(accessibility);

		var isExposed = TextColorToGenerator.TryGetExposureToExtensionClass(accessibility, out var isInternal);

		Assert.Equal(row.ExtensionClassModifier is not null, isExposed);
		Assert.Equal(row.ExtensionClassModifier is "internal", isInternal);
	}

	[Theory]
	[MemberData(nameof(AllAccessibilities))]
	public void CodeFixAccessibilityKeywords_MatchTheClassification(Accessibility accessibility)
	{
		var row = GetClassification(accessibility);

		Assert.Equal(row.CodeFixKeywordKinds, DeclarationModifiers.GetAccessibilityKeywordKinds(accessibility));
	}

	[Theory]
	[MemberData(nameof(AllAccessibilities))]
	public void CodeFixAccessibilityDomain_MatchesTheClassification(Accessibility accessibility)
	{
		var row = GetClassification(accessibility);

		Assert.Equal(row.CodeFixDomain, AccessibilityDomain.GetDomain(accessibility));
	}

	[Theory]
	[MemberData(nameof(DeclarableAccessibilityPairs))]
	public void IsAtLeastAsAccessibleAs_MatchesTheAccessibilityDomains(Accessibility candidate, Accessibility other)
	{
		var expected = candidate == other || accessibilitiesCoveredByEach[candidate].Contains(other);

		Assert.Equal(expected, EffectiveAccessibility.IsAtLeastAsAccessibleAs(candidate, other));
	}

	[Theory]
	[MemberData(nameof(DeclarableAccessibilityPairs))]
	public void GetLeastAccessible_ReturnsTheNarrowerAccessibilityOrPrivateProtectedWhenTheyCannotBeOrdered(Accessibility first, Accessibility second)
	{
		var firstCoversSecond = first == second || accessibilitiesCoveredByEach[first].Contains(second);
		var secondCoversFirst = first == second || accessibilitiesCoveredByEach[second].Contains(first);
		var expected = firstCoversSecond ? second : secondCoversFirst ? first : Accessibility.ProtectedAndInternal;

		Assert.Equal(expected, EffectiveAccessibility.GetLeastAccessible(first, second));
	}

	static List<string> GetNamesAllowedOnStaticHost(Func<AccessModifierClassification, bool> isValid) =>
		[.. Enum.GetValues<AccessModifier>().Where(modifier => isValid(modifierClassifications[modifier]) && !modifierClassifications[modifier].IsProtectedFamily).Select(static modifier => modifier.ToString())];

	static string JoinWithOr(List<string> names) =>
		$"{string.Join(", ", names.Take(names.Count - 1))} or {names[^1]}";

	static AccessibilityClassification GetClassification(Accessibility accessibility) =>
		classifications.TryGetValue(accessibility, out var row) ? row : throw new Xunit.Sdk.XunitException($"{accessibility} is not classified. {newAccessibilityAdvice}");

	static AccessModifierClassification GetClassification(AccessModifier modifier) =>
		modifierClassifications.TryGetValue(modifier, out var row) ? row : throw new Xunit.Sdk.XunitException($"{modifier} is not classified. {newAccessibilityAdvice}");

	sealed record AccessibilityClassification(bool IsSupportedProperty, bool IsSupportedSetter, string DisplayText, string RestrictedGetterKeywords, string PropertyKeyword, bool SetterIsReadOnly, string SetterKeywords, string ClassKeyword, AccessModifier? Modifier, string? ExtensionClassModifier, SyntaxKind[] CodeFixKeywordKinds, AccessibilityDomain.Domain CodeFixDomain);

	sealed record AccessModifierClassification(Accessibility Accessibility, string? Keyword, bool IsReadOnlySetter, bool IsProtectedFamily, string? ProtectedFamilyName, bool IsValidForBindablePropertyField, bool IsValidForAccessor);
}