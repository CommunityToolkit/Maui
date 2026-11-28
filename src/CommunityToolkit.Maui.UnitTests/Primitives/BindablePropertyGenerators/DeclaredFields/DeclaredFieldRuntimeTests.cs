using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators.DeclaredFields;

public class DeclaredFieldRuntimeTests : BaseTest
{
	[Fact]
	public void DeclaredFieldWithoutInitializer_IsTheRegisteredProperty()
	{
		var badge = new DeclaredFieldBadge { Caption = "a", Level = 5 };

		Assert.Equal("a", (string)badge.GetValue(DeclaredFieldBadge.CaptionProperty));
		Assert.Equal(5, badge.Level);
		Assert.Equal("Caption", DeclaredFieldBadge.CaptionProperty.PropertyName);
		Assert.Same(typeof(DeclaredFieldBadge), DeclaredFieldBadge.CaptionProperty.DeclaringType);
	}

	[Fact]
	public void DefaultValueCreator_FlowsIntoTheDeclaredField() =>
		Assert.Equal(2, new DeclaredFieldBadge().Level);

	[Fact]
	public void DeclaredFieldWithFactoryInitializer_AndAUserStaticConstructor_Work()
	{
		var badge = new DeclaredFieldFactoryBadge { Caption = "b" };

		Assert.Equal("b", badge.Caption);
		Assert.Equal(2, badge.Level);
		Assert.NotNull(DeclaredFieldFactoryBadge.CaptionProperty);
	}

	[Fact]
	public void DeclaredReadOnlyField_IsReadOnlyAndSetByTheKey()
	{
		var score = new DeclaredFieldScore();
		score.Assign(8);

		Assert.True(DeclaredFieldScore.ScoreProperty.IsReadOnly);
		Assert.Equal(8, score.Score);
	}

	[Fact]
	public void DeclaredReadOnlyFieldWithFactoryInitializer_IsReadOnlyAndSetByTheKey()
	{
		var score = new DeclaredFieldFactoryScore();
		score.Assign(9);

		Assert.True(DeclaredFieldFactoryScore.ScoreProperty.IsReadOnly);
		Assert.Equal(9, score.Score);
	}

	[Fact]
	public void DeclaredGetOnlyField_IsRegisteredAndReadOnly()
	{
		Assert.True(DeclaredFieldStars.StarsProperty.IsReadOnly);
		Assert.Equal(0, new DeclaredFieldStars().Stars);
	}

	[Fact]
	public void HostWithBothGenerators_AssignsEveryDeclaredField()
	{
		var host = new DeclaredFieldMixedHost { Caption = "m" };
		host.SetValue(DeclaredFieldMixedHost.RatingProperty, 3);
		DeclaredFieldMixedHost.AssignRank(host, 4);

		Assert.Equal("m", host.Caption);
		Assert.Equal(3, DeclaredFieldMixedHost.GetRating(host));
		Assert.Equal(4, DeclaredFieldMixedHost.GetRank(host));
		Assert.True(DeclaredFieldMixedHost.RankProperty.IsReadOnly);
	}

	[Fact]
	public void GenericHost_AssignsItsOwnFieldPerClosedType()
	{
		var host = new DeclaredFieldOuter.DeclaredFieldGenericInner<string> { Item = "g" };

		Assert.Equal("g", host.Item);
		Assert.NotNull(DeclaredFieldOuter.DeclaredFieldGenericInner<int>.ItemProperty);
		Assert.NotSame(DeclaredFieldOuter.DeclaredFieldGenericInner<string>.ItemProperty, DeclaredFieldOuter.DeclaredFieldGenericInner<int>.ItemProperty);
	}

	[Fact]
	public void SettingFromCSharp_AppliesTheValueForSameProjectHosts()
	{
		var label = new Label();
		DeclaredFieldAttachedFactoryHost.SetLevel(label, 4);
		DeclaredFieldAttachedHost.SetLevel(label, 5);

		Assert.Equal(4, DeclaredFieldAttachedFactoryHost.GetLevel(label));
		Assert.Equal(5, DeclaredFieldAttachedHost.GetLevel(label));
	}
}
