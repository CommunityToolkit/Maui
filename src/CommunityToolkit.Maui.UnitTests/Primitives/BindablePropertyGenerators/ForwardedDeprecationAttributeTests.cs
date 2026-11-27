using System.Reflection;
using CommunityToolkit.Maui.Views;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators;

public class ForwardedDeprecationAttributeTests : BaseTest
{
	[Fact]
	public void RatingViewFillWhenTappedProperty_IsObsolete_LikeItsProperty()
	{
		var field = typeof(RatingView).GetField(nameof(RatingView.FillWhenTappedProperty), BindingFlags.Public | BindingFlags.Static);

		var obsolete = Assert.IsType<ObsoleteAttribute>(Assert.Single(field?.GetCustomAttributes(typeof(ObsoleteAttribute), false) ?? []));
		Assert.Equal($"Use {nameof(RatingView.FillOption)} instead", obsolete.Message);
	}
}