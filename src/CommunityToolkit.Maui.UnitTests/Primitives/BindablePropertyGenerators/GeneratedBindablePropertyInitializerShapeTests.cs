using System.Collections.Generic;
using Microsoft.Maui.Controls;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators;

public class GeneratedBindablePropertyInitializerShapeTests : BaseTest
{
	[Fact]
	public void DoubleNegatedStaticReadOnlyField_DefaultsToThePositiveValueAndLeavesTheFieldUntouched()
	{
		var host = new DoubleNegatedStaticFieldHost();

		Assert.Equal(3, host.Count);
		Assert.Equal(3, DoubleNegatedStaticFieldHost.Source);
	}

	[Fact]
	public void DoubleNegatedLiteral_DefaultsToThePositiveValue()
	{
		var host = new DoubleNegatedLiteralHost();

		Assert.Equal(1, host.Count);
	}

	[Fact]
	public void KeywordNamedConstants_DefaultToTheirValues()
	{
		var host = new KeywordNamedFieldsHost();

		Assert.Equal(5, host.Count);
		Assert.Equal(7, host.Total);
	}

	[Fact]
	public void FileLocalTypeInsideCompositeTypes_DefaultsToTheCreatedValue()
	{
		Assert.IsType<KeyValuePair<FileLocalStruct, int>>(new FileLocalPairDefaultsHost().Pair);
		Assert.Null(new FileLocalNullableDefaultsHost().NullableValue);
		Assert.Null(new FileLocalArrayDefaultsHost().ArrayValue);
		Assert.Null(new FileLocalCastArrayDefaultsHost().CastArray);
	}

	[Fact]
	public void FileLocalTypeArgumentOfAContainingType_DefaultsToTheCreatedValueOrNull()
	{
		Assert.Null(new FileLocalOuterClassInnerDefaultsHost().Value);
		Assert.IsType<FileLocalOuterStructInner<FileLocalStruct>.Inner>(new FileLocalOuterStructInnerDefaultsHost().Value);
	}

	[Fact]
	public void NegativeEnumFoldedFromAConstantCondition_DefaultsToTheNegativeMember()
	{
		var host = new NegativeEnumHost();

		Assert.Equal(NegativeInitializerEnum.Negative, host.Mode);
	}

	[Fact]
	public void DynamicProperty_RegistersObjectAsItsReturnTypeAndRoundTripsValues()
	{
		var host = new DynamicPropertyHost { Value = 42 };

		Assert.Equal(typeof(object), DynamicPropertyHost.ValueProperty.ReturnType);
		Assert.Equal(42, host.GetValue(DynamicPropertyHost.ValueProperty));
		Assert.Equal(42, (int)host.Value!);
	}

	[Fact]
	public void ReadOnlyDynamicProperty_RegistersObjectAsItsReturnType()
	{
		Assert.Equal(typeof(object), ReadOnlyDynamicPropertyHost.ValueProperty.ReturnType);
		Assert.True(ReadOnlyDynamicPropertyHost.ValueProperty.IsReadOnly);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void FoldedStringAndCharWithLineSeparators_KeepTheirExactValues(string cultureName)
	{
		using var culturescope = new CultureScope(cultureName);

		var host = new FoldedLineSeparatorHost();

		Assert.Equal("FoldedLineSeparatorHost\u2028x\u2029y\u0085z", host.Name);
		Assert.Equal('\u2028', host.Separator);
		Assert.Equal('\u0085', host.NextLine);
	}

	[Fact]
	public void FileLocalConstantsAndFields_DefaultToTheirValues()
	{
		Assert.Equal(6d, new FileLocalSpacingDefaultsHost().Spacing);
		Assert.Equal("n", new FileLocalNameDefaultsHost().Name);
		Assert.Equal(1, new FileLocalCountDefaultsHost().Count);
	}

	[Fact]
	public void BoxedFileLocalEnumInitializer_DefaultsToTheEnumMember()
	{
		var host = new FileLocalBoxedEnumDefaultsHost();

		Assert.Equal(FileLocalDefaults.Kind.B, host.Tag);
	}

	[Fact]
	public void BoxedFileLocalStructInitializer_DefaultsToTheBoxedStruct()
	{
		var host = new FileLocalBoxedStructDefaultsHost();

		Assert.IsType<FileLocalStruct>(host.Boxed);
	}

	sealed class CultureScope : IDisposable
	{
		readonly System.Globalization.CultureInfo previousCulture = System.Globalization.CultureInfo.CurrentCulture;
		readonly System.Globalization.CultureInfo previousUICulture = System.Globalization.CultureInfo.CurrentUICulture;

		public CultureScope(string cultureName)
		{
			var culture = System.Globalization.CultureInfo.GetCultureInfo(cultureName);
			System.Globalization.CultureInfo.CurrentCulture = culture;
			System.Globalization.CultureInfo.CurrentUICulture = culture;
		}

		public void Dispose()
		{
			System.Globalization.CultureInfo.CurrentCulture = previousCulture;
			System.Globalization.CultureInfo.CurrentUICulture = previousUICulture;
		}
	}
}

public enum NegativeInitializerEnum { Negative = -1, Positive = 1 }

static file class FileLocalDefaults
{
	public const double Spacing = 6;
	public static readonly string Name = "n";
	public enum Kind { A, B }
}

public partial class FileLocalSpacingDefaultsHost : View
{
	[BindableProperty]
	public partial double Spacing { get; set; } = FileLocalDefaults.Spacing;
}

public partial class FileLocalNameDefaultsHost : View
{
	[BindableProperty]
	public partial string Name { get; set; } = FileLocalDefaults.Name;
}

public partial class FileLocalCountDefaultsHost : View
{
	[BindableProperty]
	public partial int Count { get; set; } = (int)FileLocalDefaults.Kind.B;
}

file struct FileLocalStruct
{
	public int Number;
}

public partial class FileLocalBoxedEnumDefaultsHost : View
{
	[BindableProperty]
	public partial object Tag { get; set; } = FileLocalDefaults.Kind.B;
}

public partial class FileLocalBoxedStructDefaultsHost : View
{
	[BindableProperty]
	public partial object Boxed { get; set; } = default(FileLocalStruct);
}

public partial class FileLocalPairDefaultsHost : View
{
	[BindableProperty]
	public partial object Pair { get; set; } = new KeyValuePair<FileLocalStruct, int>();
}

public partial class FileLocalNullableDefaultsHost : View
{
	[BindableProperty]
	public partial object? NullableValue { get; set; } = default(FileLocalStruct?);
}

public partial class FileLocalArrayDefaultsHost : View
{
	[BindableProperty]
	public partial object? ArrayValue { get; set; } = default(FileLocalStruct[]);
}

public partial class FileLocalCastArrayDefaultsHost : View
{
	[BindableProperty]
	public partial object? CastArray { get; set; } = (FileLocalStruct[]?)null;
}

public partial class DoubleNegatedStaticFieldHost : View
{
	public static readonly int Source = 3;

	[BindableProperty]
	public partial int Count { get; set; } = - -Source;
}

public partial class DoubleNegatedLiteralHost : View
{
	[BindableProperty]
	public partial int Count { get; set; } = - -1;
}

public partial class KeywordNamedFieldsHost : BindableObject
{
	const int @event = 5;
	static readonly int @class = 7;

	[BindableProperty]
	public partial int Count { get; set; } = @event;

	[BindableProperty]
	public partial int Total { get; set; } = @class;
}

public partial class NegativeEnumHost : View
{
	const bool useNegative = true;

	[BindableProperty]
	public partial NegativeInitializerEnum Mode { get; set; } = useNegative ? NegativeInitializerEnum.Negative : NegativeInitializerEnum.Positive;
}

public partial class DynamicPropertyHost : View
{
	[BindableProperty]
	public partial dynamic? Value { get; set; }
}

public partial class ReadOnlyDynamicPropertyHost : View
{
	[BindableProperty]
	public partial dynamic? Value { get; private set; }
}

public partial class FoldedLineSeparatorHost : View
{
	[BindableProperty]
	public partial string Name { get; set; } = $"{nameof(FoldedLineSeparatorHost)}\u2028x\u2029y\u0085z";

	[BindableProperty]
	public partial char Separator { get; set; } = checked((char)0x2028);

	[BindableProperty]
	public partial char NextLine { get; set; } = checked((char)0x0085);
}

public class FileLocalOuterClassInner<T>
{
	public class Inner;
}

public class FileLocalOuterStructInner<T>
{
	public struct Inner;
}

public partial class FileLocalOuterClassInnerDefaultsHost : View
{
	[BindableProperty]
	public partial object? Value { get; set; } = default(FileLocalOuterClassInner<FileLocalStruct>.Inner);
}

public partial class FileLocalOuterStructInnerDefaultsHost : View
{
	[BindableProperty]
	public partial object? Value { get; set; } = new FileLocalOuterStructInner<FileLocalStruct>.Inner();
}