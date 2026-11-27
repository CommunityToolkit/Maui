using Microsoft.Maui.Controls;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Primitives;

public class GeneratedBindablePropertyDefaultValueConversionTests : BaseTest
{
	[Fact]
	public void DoubleInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new DoubleInitializerHost();

		Assert.IsType<double>(host.GetValue(DoubleInitializerHost.AmountProperty));
		Assert.Equal(1d, host.Amount);
		Assert.Equal(1d, DoubleInitializerHost.AmountProperty.DefaultValue);
	}

	[Fact]
	public void ReadOnlyDoubleInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new ReadOnlyDoubleInitializerHost();

		Assert.Equal(1d, host.Amount);
	}

	[Fact]
	public void FloatInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new FloatInitializerHost();

		Assert.IsType<float>(host.GetValue(FloatInitializerHost.AmountProperty));
		Assert.Equal(2f, host.Amount);
		Assert.Equal(2f, FloatInitializerHost.AmountProperty.DefaultValue);
	}

	[Fact]
	public void ReadOnlyFloatInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new ReadOnlyFloatInitializerHost();

		Assert.Equal(2f, host.Amount);
	}

	[Fact]
	public void LongInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new LongInitializerHost();

		Assert.IsType<long>(host.GetValue(LongInitializerHost.AmountProperty));
		Assert.Equal(1L, host.Amount);
		Assert.Equal(1L, LongInitializerHost.AmountProperty.DefaultValue);
	}

	[Fact]
	public void ReadOnlyLongInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new ReadOnlyLongInitializerHost();

		Assert.Equal(1L, host.Amount);
	}

	[Fact]
	public void DecimalInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new DecimalInitializerHost();

		Assert.IsType<decimal>(host.GetValue(DecimalInitializerHost.AmountProperty));
		Assert.Equal(3m, host.Amount);
		Assert.Equal(3m, DecimalInitializerHost.AmountProperty.DefaultValue);
	}

	[Fact]
	public void ReadOnlyDecimalInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new ReadOnlyDecimalInitializerHost();

		Assert.Equal(3m, host.Amount);
	}

	[Fact]
	public void ByteInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new ByteInitializerHost();

		Assert.IsType<byte>(host.GetValue(ByteInitializerHost.AmountProperty));
		Assert.Equal((byte)1, host.Amount);
		Assert.Equal((byte)1, ByteInitializerHost.AmountProperty.DefaultValue);
	}

	[Fact]
	public void ReadOnlyByteInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new ReadOnlyByteInitializerHost();

		Assert.Equal((byte)1, host.Amount);
	}

	[Fact]
	public void ShortInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new ShortInitializerHost();

		Assert.IsType<short>(host.GetValue(ShortInitializerHost.AmountProperty));
		Assert.Equal((short)-1, host.Amount);
		Assert.Equal((short)-1, ShortInitializerHost.AmountProperty.DefaultValue);
	}

	[Fact]
	public void ReadOnlyShortInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new ReadOnlyShortInitializerHost();

		Assert.Equal((short)-1, host.Amount);
	}

	[Fact]
	public void UIntInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new UIntInitializerHost();

		Assert.IsType<uint>(host.GetValue(UIntInitializerHost.AmountProperty));
		Assert.Equal(1u, host.Amount);
		Assert.Equal(1u, UIntInitializerHost.AmountProperty.DefaultValue);
	}

	[Fact]
	public void ReadOnlyUIntInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new ReadOnlyUIntInitializerHost();

		Assert.Equal(1u, host.Amount);
	}

	[Fact]
	public void ULongInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new ULongInitializerHost();

		Assert.IsType<ulong>(host.GetValue(ULongInitializerHost.AmountProperty));
		Assert.Equal(1UL, host.Amount);
		Assert.Equal(1UL, ULongInitializerHost.AmountProperty.DefaultValue);
	}

	[Fact]
	public void ReadOnlyULongInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new ReadOnlyULongInitializerHost();

		Assert.Equal(1UL, host.Amount);
	}

	[Fact]
	public void NativeIntInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new NativeIntInitializerHost();

		Assert.IsType<nint>(host.GetValue(NativeIntInitializerHost.AmountProperty));
		Assert.Equal((nint)1, host.Amount);
		Assert.Equal((nint)1, NativeIntInitializerHost.AmountProperty.DefaultValue);
	}

	[Fact]
	public void ReadOnlyNativeIntInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new ReadOnlyNativeIntInitializerHost();

		Assert.Equal((nint)1, host.Amount);
	}

	[Fact]
	public void NegatedDoubleInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new NegatedDoubleInitializerHost();

		Assert.IsType<double>(host.GetValue(NegatedDoubleInitializerHost.AmountProperty));
		Assert.Equal(-1d, host.Amount);
		Assert.Equal(-1d, NegatedDoubleInitializerHost.AmountProperty.DefaultValue);
	}

	[Fact]
	public void ReadOnlyNegatedDoubleInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new ReadOnlyNegatedDoubleInitializerHost();

		Assert.Equal(-1d, host.Amount);
	}

	[Fact]
	public void ArithmeticDoubleInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new ArithmeticDoubleInitializerHost();

		Assert.IsType<double>(host.GetValue(ArithmeticDoubleInitializerHost.AmountProperty));
		Assert.Equal(3d, host.Amount);
		Assert.Equal(3d, ArithmeticDoubleInitializerHost.AmountProperty.DefaultValue);
	}

	[Fact]
	public void ReadOnlyArithmeticDoubleInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new ReadOnlyArithmeticDoubleInitializerHost();

		Assert.Equal(3d, host.Amount);
	}

	[Fact]
	public void ConstantDoubleInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new ConstantDoubleInitializerHost();

		Assert.IsType<double>(host.GetValue(ConstantDoubleInitializerHost.AmountProperty));
		Assert.Equal(4d, host.Amount);
		Assert.Equal(4d, ConstantDoubleInitializerHost.AmountProperty.DefaultValue);
	}

	[Fact]
	public void ReadOnlyConstantDoubleInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new ReadOnlyConstantDoubleInitializerHost();

		Assert.Equal(4d, host.Amount);
	}

	[Fact]
	public void NullableDoubleInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new NullableDoubleInitializerHost();

		Assert.IsType<double>(host.GetValue(NullableDoubleInitializerHost.AmountProperty));
		Assert.Equal((double?)1d, host.Amount);
		Assert.Equal(1d, (double?)NullableDoubleInitializerHost.AmountProperty.DefaultValue);
	}

	[Fact]
	public void ReadOnlyNullableDoubleInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new ReadOnlyNullableDoubleInitializerHost();

		Assert.Equal((double?)1d, host.Amount);
	}

	[Fact]
	public void EnumFromZeroInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new EnumFromZeroInitializerHost();

		Assert.IsType<ConversionMode>(host.GetValue(EnumFromZeroInitializerHost.AmountProperty));
		Assert.Equal(ConversionMode.Off, host.Amount);
		Assert.Equal(ConversionMode.Off, EnumFromZeroInitializerHost.AmountProperty.DefaultValue);
	}

	[Fact]
	public void ReadOnlyEnumFromZeroInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new ReadOnlyEnumFromZeroInitializerHost();

		Assert.Equal(ConversionMode.Off, host.Amount);
	}

	[Fact]
	public void EnumMemberInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new EnumMemberInitializerHost();

		Assert.IsType<ConversionMode>(host.GetValue(EnumMemberInitializerHost.AmountProperty));
		Assert.Equal(ConversionMode.On, host.Amount);
		Assert.Equal(ConversionMode.On, EnumMemberInitializerHost.AmountProperty.DefaultValue);
	}

	[Fact]
	public void ReadOnlyEnumMemberInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new ReadOnlyEnumMemberInitializerHost();

		Assert.Equal(ConversionMode.On, host.Amount);
	}

	[Fact]
	public void ExactDoubleInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new ExactDoubleInitializerHost();

		Assert.IsType<double>(host.GetValue(ExactDoubleInitializerHost.AmountProperty));
		Assert.Equal(1d, host.Amount);
		Assert.Equal(1d, ExactDoubleInitializerHost.AmountProperty.DefaultValue);
	}

	[Fact]
	public void BoxedObjectInitializer_DefaultsToTheValueOfThePropertyType()
	{
		var host = new BoxedObjectInitializerHost();

		Assert.IsType<int>(host.GetValue(BoxedObjectInitializerHost.AmountProperty));
		Assert.Equal(1, host.Amount);
		Assert.Equal(1, BoxedObjectInitializerHost.AmountProperty.DefaultValue);
	}

	[Fact]
	public void BrushInitializer_GivesEveryInstanceItsOwnBrush()
	{
		var first = new BrushInitializerHost();
		var second = new BrushInitializerHost();

		Assert.NotNull(first.Fill);
		Assert.Equal(new SolidColorBrush(Colors.Red), first.Fill);
		Assert.NotSame(first.Fill, second.Fill);
	}

	[Fact]
	public void ReadOnlyBrushInitializer_GivesEveryInstanceItsOwnBrush()
	{
		var first = new ReadOnlyBrushInitializerHost();
		var second = new ReadOnlyBrushInitializerHost();

		Assert.NotNull(first.Fill);
		Assert.Equal(new SolidColorBrush(Colors.Red), first.Fill);
		Assert.NotSame(first.Fill, second.Fill);
	}

	[Fact]
	public void ImageSourceInitializer_GivesEveryInstanceItsOwnImageSource()
	{
		var first = new ImageSourceInitializerHost();
		var second = new ImageSourceInitializerHost();

		var firstSource = Assert.IsType<FileImageSource>(first.Source);
		Assert.Equal("a.png", firstSource.File);
		Assert.NotSame(firstSource, second.Source);
	}

	[Fact]
	public void ReadOnlyImageSourceInitializer_DefaultsToTheConvertedImageSource()
	{
		var host = new ReadOnlyImageSourceInitializerHost();

		Assert.Equal("a.png", Assert.IsType<FileImageSource>(host.Source).File);
	}

	[Fact]
	public void ThicknessInitializer_DefaultsToTheUniformThickness()
	{
		var host = new ThicknessInitializerHost();

		Assert.Equal(new Thickness(10), host.Inset);
	}

	[Fact]
	public void ReadOnlyThicknessInitializer_DefaultsToTheUniformThickness()
	{
		var host = new ReadOnlyThicknessInitializerHost();

		Assert.Equal(new Thickness(10), host.Inset);
	}
}

public enum ConversionMode { Off, On }


public partial class DoubleInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial double Amount { get; set; } = 1;
}

public partial class ReadOnlyDoubleInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial double Amount { get; private set; } = 1;
}

public partial class FloatInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial float Amount { get; set; } = 2;
}

public partial class ReadOnlyFloatInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial float Amount { get; private set; } = 2;
}

public partial class LongInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial long Amount { get; set; } = 1;
}

public partial class ReadOnlyLongInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial long Amount { get; private set; } = 1;
}

public partial class DecimalInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial decimal Amount { get; set; } = 3;
}

public partial class ReadOnlyDecimalInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial decimal Amount { get; private set; } = 3;
}

public partial class ByteInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial byte Amount { get; set; } = 1;
}

public partial class ReadOnlyByteInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial byte Amount { get; private set; } = 1;
}

public partial class ShortInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial short Amount { get; set; } = -1;
}

public partial class ReadOnlyShortInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial short Amount { get; private set; } = -1;
}

public partial class UIntInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial uint Amount { get; set; } = 1;
}

public partial class ReadOnlyUIntInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial uint Amount { get; private set; } = 1;
}

public partial class ULongInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial ulong Amount { get; set; } = 1;
}

public partial class ReadOnlyULongInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial ulong Amount { get; private set; } = 1;
}

public partial class NativeIntInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial nint Amount { get; set; } = 1;
}

public partial class ReadOnlyNativeIntInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial nint Amount { get; private set; } = 1;
}

public partial class NegatedDoubleInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial double Amount { get; set; } = -1;
}

public partial class ReadOnlyNegatedDoubleInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial double Amount { get; private set; } = -1;
}

public partial class ArithmeticDoubleInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial double Amount { get; set; } = 1 + 2;
}

public partial class ReadOnlyArithmeticDoubleInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial double Amount { get; private set; } = 1 + 2;
}

public partial class ConstantDoubleInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial double Amount { get; set; } = DefaultAmount;
}

public partial class ReadOnlyConstantDoubleInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial double Amount { get; private set; } = DefaultAmount;
}

public partial class NullableDoubleInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial double? Amount { get; set; } = 1;
}

public partial class ReadOnlyNullableDoubleInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial double? Amount { get; private set; } = 1;
}

public partial class EnumFromZeroInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial ConversionMode Amount { get; set; } = 0;
}

public partial class ReadOnlyEnumFromZeroInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial ConversionMode Amount { get; private set; } = 0;
}

public partial class EnumMemberInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial ConversionMode Amount { get; set; } = ConversionMode.On;
}

public partial class ReadOnlyEnumMemberInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial ConversionMode Amount { get; private set; } = ConversionMode.On;
}

public partial class ExactDoubleInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial double Amount { get; set; } = 1.0;
}

public partial class BoxedObjectInitializerHost : View
{
	public const int DefaultAmount = 4;

	[BindableProperty]
	public partial object Amount { get; set; } = 1;
}

public partial class BrushInitializerHost : View
{
	[BindableProperty]
	public partial Brush Fill { get; set; } = Colors.Red;
}

public partial class ImageSourceInitializerHost : View
{
	[BindableProperty]
	public partial ImageSource Source { get; set; } = "a.png";
}

public partial class ThicknessInitializerHost : View
{
	[BindableProperty]
	public partial Thickness Inset { get; set; } = 10;
}

public partial class ReadOnlyBrushInitializerHost : View
{
	[BindableProperty]
	public partial Brush Fill { get; private set; } = Colors.Red;
}

public partial class ReadOnlyImageSourceInitializerHost : View
{
	[BindableProperty]
	public partial ImageSource Source { get; private set; } = "a.png";
}

public partial class ReadOnlyThicknessInitializerHost : View
{
	[BindableProperty]
	public partial Thickness Inset { get; private set; } = 10;
}
