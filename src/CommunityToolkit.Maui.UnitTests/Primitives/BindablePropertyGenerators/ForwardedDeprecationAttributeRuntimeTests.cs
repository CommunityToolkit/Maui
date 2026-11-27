using System.Reflection;
using CommunityToolkit.Maui.Views;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators;

public class ForwardedDeprecationAttributeRuntimeTests : BaseTest
{
	[Fact]
	public void RatingViewFillWhenTappedProperty_IsObsolete_LikeItsProperty()
	{
		// Reads the obsolete field on purpose to prove it is obsolete.
#pragma warning disable CS0618
		var field = typeof(RatingView).GetField(nameof(RatingView.FillWhenTappedProperty), BindingFlags.Public | BindingFlags.Static);
#pragma warning restore CS0618

		var obsolete = Assert.IsType<ObsoleteAttribute>(Assert.Single(field?.GetCustomAttributes(typeof(ObsoleteAttribute), false) ?? []));
		Assert.Equal($"Use {nameof(RatingView.FillOption)} instead", obsolete.Message);
	}
}