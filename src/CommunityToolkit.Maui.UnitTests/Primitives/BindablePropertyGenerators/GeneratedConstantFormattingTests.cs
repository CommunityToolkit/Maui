using Microsoft.Maui.Controls;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators;

public class GeneratedConstantFormattingTests : BaseTest
{
	[Fact]
	public void FoldedDoubleInitializers_KeepEveryBit()
	{
		var host = new FoldedDoubleInitializerHost();

		Assert.Equal(BitConverter.DoubleToInt64Bits(0.1), BitConverter.DoubleToInt64Bits(host.Tenth));
		Assert.Equal(BitConverter.DoubleToInt64Bits(1.0 / 3.0), BitConverter.DoubleToInt64Bits(host.Third));
		Assert.Equal(BitConverter.DoubleToInt64Bits(double.Epsilon), BitConverter.DoubleToInt64Bits(host.Smallest));
		Assert.Equal(BitConverter.DoubleToInt64Bits(1e308), BitConverter.DoubleToInt64Bits(host.Huge));
		Assert.Equal(BitConverter.DoubleToInt64Bits(-0.0), BitConverter.DoubleToInt64Bits(host.NegativeZero));
	}

	[Fact]
	public void FoldedFloatInitializers_KeepEveryBit()
	{
		var host = new FoldedFloatInitializerHost();

		Assert.Equal(BitConverter.SingleToInt32Bits(0.1f), BitConverter.SingleToInt32Bits(host.Tenth));
		Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(host.NegativeZero));
	}

	[Fact]
	public void DecimalInitializers_KeepTheirScale()
	{
		var host = new DecimalInitializerHost();

		Assert.Equal("1.10", host.Price.ToString(System.Globalization.CultureInfo.InvariantCulture));
		Assert.Equal("1.10", host.FoldedPrice.ToString(System.Globalization.CultureInfo.InvariantCulture));
		Assert.Equal(decimal.MaxValue, host.Largest);
	}

	[Fact]
	public void AttachedDoubleDefaults_KeepEveryBit()
	{
		var target = new Label();

		Assert.Equal(BitConverter.DoubleToInt64Bits(0.1), BitConverter.DoubleToInt64Bits(AttachedConstantDefaultsHost.GetTenth(target)));
		Assert.Equal(BitConverter.DoubleToInt64Bits(1.0 / 3.0), BitConverter.DoubleToInt64Bits(AttachedConstantDefaultsHost.GetThird(target)));
		Assert.Equal(BitConverter.DoubleToInt64Bits(double.Epsilon), BitConverter.DoubleToInt64Bits(AttachedConstantDefaultsHost.GetSmallest(target)));
		Assert.Equal(BitConverter.DoubleToInt64Bits(1e308), BitConverter.DoubleToInt64Bits(AttachedConstantDefaultsHost.GetHuge(target)));
		Assert.Equal(BitConverter.DoubleToInt64Bits(-0.0), BitConverter.DoubleToInt64Bits(AttachedConstantDefaultsHost.GetNegativeZero(target)));
	}

	[Fact]
	public void AttachedFloatDefaults_KeepEveryBit()
	{
		var target = new Label();

		Assert.Equal(BitConverter.SingleToInt32Bits(0.1f), BitConverter.SingleToInt32Bits(AttachedConstantDefaultsHost.GetTenthFloat(target)));
		Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(AttachedConstantDefaultsHost.GetNegativeFloatZero(target)));
	}
}

public partial class FoldedDoubleInitializerHost : View
{
	[BindableProperty]
	public partial double Tenth { get; set; } = checked(0.1);

	[BindableProperty]
	public partial double Third { get; set; } = checked(1.0 / 3.0);

	[BindableProperty]
	public partial double Smallest { get; set; } = checked(double.Epsilon);

	[BindableProperty]
	public partial double Huge { get; set; } = checked(1e308);

	[BindableProperty]
	public partial double NegativeZero { get; set; } = checked(-0.0);
}

public partial class FoldedFloatInitializerHost : View
{
	[BindableProperty]
	public partial float Tenth { get; set; } = checked(0.1f);

	[BindableProperty]
	public partial float NegativeZero { get; set; } = checked(-0f);
}

public partial class DecimalInitializerHost : View
{
	[BindableProperty]
	public partial decimal Price { get; set; } = checked(1.10m);

	[BindableProperty]
	public partial decimal FoldedPrice { get; set; } = checked(1.10m * 1m);

	[BindableProperty]
	public partial decimal Largest { get; set; } = checked(decimal.MaxValue);
}

[AttachedBindableProperty<double>("Tenth", DefaultValue = 0.1)]
[AttachedBindableProperty<double>("Third", DefaultValue = 1.0 / 3.0)]
[AttachedBindableProperty<double>("Smallest", DefaultValue = double.Epsilon)]
[AttachedBindableProperty<double>("Huge", DefaultValue = 1e308)]
[AttachedBindableProperty<double>("NegativeZero", DefaultValue = -0.0)]
[AttachedBindableProperty<float>("TenthFloat", DefaultValue = 0.1f)]
[AttachedBindableProperty<float>("NegativeFloatZero", DefaultValue = -0f)]
public partial class AttachedConstantDefaultsHost : View
{
}