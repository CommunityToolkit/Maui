using CommunityToolkit.Maui.Views;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class RangeSliderTests : BaseViewTest
{
	[Fact]
	public void RecycledRow_NeverWritesToEitherItem()
	{
		// Arrange
		var cheap = new PriceFilter { Minimum = 0, Maximum = 100, Lower = 20, Upper = 80 };
		var expensive = new PriceFilter { Minimum = 500, Maximum = 1000, Lower = 600, Upper = 900 };
		var rangeSlider = new RangeSlider(true);
		rangeSlider.SetBinding(RangeSlider.MinimumValueProperty, BindingBase.Create(static (PriceFilter filter) => filter.Minimum));
		rangeSlider.SetBinding(RangeSlider.MaximumValueProperty, BindingBase.Create(static (PriceFilter filter) => filter.Maximum));
		rangeSlider.SetBinding(RangeSlider.LowerValueProperty, BindingBase.Create(static (PriceFilter filter) => filter.Lower, BindingMode.TwoWay));
		rangeSlider.SetBinding(RangeSlider.UpperValueProperty, BindingBase.Create(static (PriceFilter filter) => filter.Upper, BindingMode.TwoWay));
		rangeSlider.BindingContext = cheap;

		// Act
		rangeSlider.BindingContext = expensive;
		rangeSlider.BindingContext = cheap;

		// Assert
		(cheap.Lower, cheap.Upper).Should().Be((20, 80));
		(expensive.Lower, expensive.Upper).Should().Be((600, 900));
	}

	public sealed class PriceFilter
	{
		public double Minimum { get; set; }

		public double Maximum { get; set; }

		public double Lower { get; set; }

		public double Upper { get; set; }
	}
}