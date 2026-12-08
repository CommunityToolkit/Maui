namespace CommunityToolkit.Maui.DeviceTests;

// Defaults are computed in static initializers, so reading them on a device covers the trimmed and NativeAOT output.
[Category(TestCategory.BindablePropertyGenerators)]
public sealed class GeneratedBindablePropertyDefaultValueTests : CommunityToolkitHandlerTestBase
{
	[Fact]
	public void IntegerLiteralInitializer_OnDoubleProperty_DefaultsToADouble()
	{
		var host = new DeviceDoubleInitializerHost();

		Assert.IsType<double>(host.GetValue(DeviceDoubleInitializerHost.AmountProperty));
		Assert.Equal(1d, host.Amount);
	}

	[Fact]
	public void IntegerLiteralInitializer_OnByteProperty_DefaultsToAByte()
	{
		var host = new DeviceNumericInitializerHost();

		Assert.IsType<byte>(host.GetValue(DeviceNumericInitializerHost.LevelProperty));
		Assert.Equal((byte)1, host.Level);
	}

	[Fact]
	public void NegativeIntegerInitializer_OnShortProperty_DefaultsToAShort()
	{
		var host = new DeviceNumericInitializerHost();

		Assert.IsType<short>(host.GetValue(DeviceNumericInitializerHost.OffsetProperty));
		Assert.Equal((short)-1, host.Offset);
	}

	[Fact]
	public void ArithmeticInitializer_OnDoubleProperty_DefaultsToADouble()
	{
		var host = new DeviceNumericInitializerHost();

		Assert.IsType<double>(host.GetValue(DeviceNumericInitializerHost.SumProperty));
		Assert.Equal(3d, host.Sum);
	}

	[Fact]
	public void ZeroInitializer_OnEnumProperty_DefaultsToTheEnum()
	{
		var host = new DeviceNumericInitializerHost();

		Assert.IsType<DeviceDefaultMode>(host.GetValue(DeviceNumericInitializerHost.ModeProperty));
		Assert.Equal(DeviceDefaultMode.Off, host.Mode);
	}

	[Fact]
	public void ColorInitializer_OnBrushProperty_DefaultsToTheConvertedBrush()
	{
		var host = new DeviceConvertedInitializerHost();

		Assert.Equal(new SolidColorBrush(Colors.Red), host.Fill);
	}

	[Fact]
	public void StringInitializer_OnImageSourceProperty_GivesEveryInstanceItsOwnImageSource()
	{
		var first = new DeviceConvertedInitializerHost();
		var second = new DeviceConvertedInitializerHost();

		Assert.Equal("a.png", Assert.IsType<FileImageSource>(first.Source).File);
		Assert.NotSame(first.Source, second.Source);
	}

	[Fact]
	public void ExplicitCastInitializer_OnImageSourceProperty_GivesEveryInstanceItsOwnImageSource()
	{
		var first = new DeviceExplicitCastInitializerHost();
		var second = new DeviceExplicitCastInitializerHost();

		Assert.Equal("a.png", Assert.IsType<FileImageSource>(first.Source).File);
		Assert.NotSame(first.Source, second.Source);
		Assert.Null(DeviceExplicitCastInitializerHost.SourceProperty.DefaultValue);
	}

	[Fact]
	public void ExplicitCastInitializer_OnReadOnlyImageSourceProperty_GivesEveryInstanceItsOwnImageSource()
	{
		var first = new DeviceReadOnlyExplicitCastInitializerHost();
		var second = new DeviceReadOnlyExplicitCastInitializerHost();

		Assert.Equal("a.png", Assert.IsType<FileImageSource>(first.Source).File);
		Assert.NotSame(first.Source, second.Source);
		Assert.Null(DeviceReadOnlyExplicitCastInitializerHost.SourceProperty.DefaultValue);
	}

	[Fact]
	public void NumberInitializer_OnThicknessProperty_DefaultsToTheUniformThickness()
	{
		var host = new DeviceConvertedInitializerHost();

		AotSafeAssert.Equal(new Thickness(10), host.UniformSpacing);
	}

	[Fact]
	public void NamedConstructorArguments_KeepTheirOrderInTheDefault()
	{
		var host = new DeviceNamedArgumentHost();

		AotSafeAssert.Equal(new DeviceNamedArgumentPair(First: 2, Second: 1), host.Pair);
		AotSafeAssert.Equal(new Thickness(left: 2, top: 1, right: 3, bottom: 4), host.Inset);
	}

	[Fact]
	public void FieldAssignedInStaticConstructor_IsTheDefault()
	{
		var host = new DeviceStaticConstructorHost();

		Assert.Equal("set in static constructor", host.Title);
		host.Title = "changed";
		host.ClearValue(DeviceStaticConstructorHost.TitleProperty);
		Assert.Equal("set in static constructor", host.Title);
	}

	[Fact]
	public void NegativeZeroDefault_OnAttachedDoubleProperty_KeepsTheSignOfZero()
	{
		var target = new Label();

		Assert.True(double.IsNegative(Assert.IsType<double>(DeviceNegativeZeroHost.ZeroProperty.DefaultValue)));
		Assert.True(double.IsNegative(DeviceNegativeZeroHost.GetZero(target)));
		Assert.True(float.IsNegative(DeviceNegativeZeroHost.GetFloatZero(target)));
	}

	[Fact]
	public void NullableAttachedValueType_DefaultsToNull_AndStoresNullAndValues()
	{
		var target = new Label();

		Assert.Null(DeviceNullableAttachedHost.GetViaFlag(target));
		DeviceNullableAttachedHost.SetViaFlag(target, 5);
		AotSafeAssert.Equal<int?>(5, DeviceNullableAttachedHost.GetViaFlag(target));
		DeviceNullableAttachedHost.SetViaFlag(target, null);
		Assert.Null(DeviceNullableAttachedHost.GetViaFlag(target));

		Assert.Null(DeviceNullableAttachedHost.GetViaType(target));
		DeviceNullableAttachedHost.SetViaType(target, 7);
		AotSafeAssert.Equal<int?>(7, DeviceNullableAttachedHost.GetViaType(target));
		DeviceNullableAttachedHost.SetViaType(target, null);
		Assert.Null(DeviceNullableAttachedHost.GetViaType(target));
	}

	[Fact]
	public void NullableAttachedValueType_WithExplicitDefault_UsesIt()
	{
		var target = new Label();

		AotSafeAssert.Equal<int?>(3, DeviceNullableAttachedHost.GetWithDefault(target));
		Assert.Equal(0, DeviceNullableAttachedHost.GetPlain(target));
	}

	[Fact]
	public void GeneratedAttachedAccessors_WithNullBindable_ThrowArgumentNullException()
	{
		var getterException = Assert.Throws<ArgumentNullException>(() => DeviceNullableAttachedHost.GetPlain(null!));
		var setterException = Assert.Throws<ArgumentNullException>(() => DeviceNullableAttachedHost.SetPlain(null!, 1));

		Assert.Equal("bindable", getterException.ParamName);
		Assert.Equal("bindable", setterException.ParamName);
	}
}

public enum DeviceDefaultMode
{
	Off,
	On
}

public readonly record struct DeviceNamedArgumentPair(int First, int Second);

public partial class DeviceDoubleInitializerHost : View
{
	[BindableProperty]
	public partial double Amount { get; set; } = 1;
}

public partial class DeviceNumericInitializerHost : View
{
	[BindableProperty]
	public partial byte Level { get; set; } = 1;

	[BindableProperty]
	public partial short Offset { get; set; } = -1;

	[BindableProperty]
	public partial double Sum { get; set; } = 1 + 2;

	[BindableProperty]
	public partial DeviceDefaultMode Mode { get; set; } = 0;
}

public partial class DeviceConvertedInitializerHost : View
{
	[BindableProperty]
	public partial Brush Fill { get; set; } = Colors.Red;

	[BindableProperty]
	public partial ImageSource Source { get; set; } = "a.png";

	[BindableProperty]
	public partial Thickness UniformSpacing { get; set; } = 10;
}

public partial class DeviceExplicitCastInitializerHost : View
{
	[BindableProperty]
	public partial ImageSource Source { get; set; } = (ImageSource)"a.png";
}

public partial class DeviceReadOnlyExplicitCastInitializerHost : View
{
	[BindableProperty]
	public partial ImageSource Source { get; private set; } = (ImageSource)"a.png";
}

public partial class DeviceNamedArgumentHost : View
{
	[BindableProperty]
	public partial DeviceNamedArgumentPair Pair { get; set; } = new DeviceNamedArgumentPair(Second: 1, First: 2);

	[BindableProperty]
	public partial Thickness Inset { get; set; } = new Thickness(top: 1, left: 2, right: 3, bottom: 4);
}

public partial class DeviceStaticConstructorHost : View
{
	static readonly string title;

	static DeviceStaticConstructorHost()
	{
		title = "set in static constructor";
	}

	[BindableProperty]
	public partial string Title { get; set; } = title;
}

[AttachedBindableProperty<double>("Zero", DefaultValue = -0.0)]
[AttachedBindableProperty<float>("FloatZero", DefaultValue = -0f)]
public partial class DeviceNegativeZeroHost : View
{
}

[AttachedBindableProperty<int>("ViaFlag", IsNullable = true)]
[AttachedBindableProperty<int>("WithDefault", IsNullable = true, DefaultValue = 3)]
// The attribute constrains T to notnull, but the generator supports int? as a type argument.
#pragma warning disable CS8714
[AttachedBindableProperty<int?>("ViaType")]
#pragma warning restore CS8714
[AttachedBindableProperty<int>("Plain")]
public partial class DeviceNullableAttachedHost : View
{
}