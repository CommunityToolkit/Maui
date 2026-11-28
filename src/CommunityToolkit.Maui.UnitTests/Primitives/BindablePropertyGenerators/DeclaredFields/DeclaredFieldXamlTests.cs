using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators.DeclaredFields;

// The pages are compiled by the default MAUI XAML source generator, which cannot see members that another generator writes.
// If a declared field stops being enough, these pages stop building or these values change.
public class DeclaredFieldXamlTests : BaseTest
{
	const string activeState = "Active";

	[Fact]
	public void AttachedProperty_SetInXamlAttribute_AppliesTheValue()
	{
		var page = new DeclaredFieldAttachedPage();

		Assert.Equal(4, DeclaredFieldAttachedHost.GetLevel(page.AttributeLabel));
	}

	[Fact]
	public void AttachedProperty_WithoutAValue_KeepsItsDefault()
	{
		Assert.Equal(3, DeclaredFieldAttachedHost.GetLevel(new Label()));
		Assert.Equal(3, DeclaredFieldAttachedFactoryHost.GetLevel(new Label()));
	}

	[Fact]
	public void AttachedProperty_SetByABinding_FollowsTheSource()
	{
		var page = new DeclaredFieldAttachedPage();
		var viewModel = (DeclaredFieldViewModel)page.BindingContext;

		Assert.Equal(6, DeclaredFieldAttachedHost.GetLevel(page.BindingLabel));

		viewModel.Number = 15;

		Assert.Equal(15, DeclaredFieldAttachedHost.GetLevel(page.BindingLabel));
	}

	[Fact]
	public void AttachedProperty_SetByAStyleSetter_AppliesTheValue()
	{
		var page = new DeclaredFieldAttachedPage();

		Assert.Equal(5, DeclaredFieldAttachedHost.GetLevel(page.StyleLabel));
		Assert.Equal(6, DeclaredFieldAttachedHost.GetLevel(page.BoundStyleLabel));
	}

	[Fact]
	public void AttachedProperty_SetByAPropertyElement_AppliesTheValue()
	{
		var page = new DeclaredFieldAttachedPage();

		Assert.Equal(8, DeclaredFieldAttachedHost.GetLevel(page.PropertyElementLabel));
	}

	[Fact]
	public void AttachedProperty_NamedByXStatic_IsTheGeneratedBindableProperty()
	{
		var page = new DeclaredFieldAttachedPage();

		Assert.Same(DeclaredFieldAttachedHost.LevelProperty, page.StaticLabel.BindingContext);
		Assert.Equal("Level", DeclaredFieldAttachedHost.LevelProperty.PropertyName);
		Assert.Same(typeof(DeclaredFieldAttachedHost), DeclaredFieldAttachedHost.LevelProperty.DeclaringType);
	}

	[Fact]
	public void AttachedProperty_SetByOnPlatform_AppliesTheValue()
	{
		var page = new DeclaredFieldAttachedPage();

		Assert.Equal(11, DeclaredFieldAttachedHost.GetLevel(page.OnPlatformLabel));
	}

	[Fact]
	public void AttachedProperty_SetByADataTriggerSetter_AppliesTheValueWhenTheTriggerFires()
	{
		var page = new DeclaredFieldAttachedPage();
		var viewModel = (DeclaredFieldViewModel)page.BindingContext;

		Assert.Equal(3, DeclaredFieldAttachedHost.GetLevel(page.DataTriggerLabel));

		viewModel.Flag = true;

		Assert.Equal(9, DeclaredFieldAttachedHost.GetLevel(page.DataTriggerLabel));
	}

	[Fact]
	public void AttachedProperty_SetByAVisualStateSetter_AppliesTheValueInThatState()
	{
		var page = new DeclaredFieldAttachedPage();

		VisualStateManager.GoToState(page.VisualStateLabel, activeState);

		Assert.Equal(7, DeclaredFieldAttachedHost.GetLevel(page.VisualStateLabel));
	}

	[Fact]
	public void AttachedPropertyWithFactoryInitializer_WorksInXaml()
	{
		var page = new DeclaredFieldAttachedPage();

		Assert.Equal(12, DeclaredFieldAttachedFactoryHost.GetLevel(page.FactoryLabel));

		VisualStateManager.GoToState(page.FactoryVisualStateLabel, activeState);

		Assert.Equal(13, DeclaredFieldAttachedFactoryHost.GetLevel(page.FactoryVisualStateLabel));
	}

	[Fact]
	public void ReadOnlyAttachedProperty_NamedByXStatic_IsReadOnlyAndSetByItsKey()
	{
		var page = new DeclaredFieldAttachedPage();
		var label = new Label();

		DeclaredFieldReadOnlyAttachedHost.Assign(label, 6);

		Assert.Same(DeclaredFieldReadOnlyAttachedHost.StageProperty, page.ReadOnlyStaticLabel.BindingContext);
		Assert.True(DeclaredFieldReadOnlyAttachedHost.StageProperty.IsReadOnly);
		Assert.Equal(6, DeclaredFieldReadOnlyAttachedHost.GetStage(label));
	}

	[Fact]
	public void RegularProperty_SetByLiteralBindingAndStyle_AppliesTheValue()
	{
		var page = new DeclaredFieldRegularPage();

		Assert.Equal(3, page.LiteralBadge.Level);
		Assert.Equal("literal", page.LiteralBadge.Caption);
		Assert.Equal(6, page.BindingBadge.Level);
		Assert.Equal(5, page.StyleBadge.Level);
		Assert.Equal(2, new DeclaredFieldBadge().Level);
	}

	[Fact]
	public void RegularProperty_SetByADynamicResource_FollowsTheResourceBeforeAndAfterAChange()
	{
		var page = new DeclaredFieldRegularPage();

		Assert.Equal("from resource", page.DynamicCaptionBadge.Caption);
		Assert.Equal(13, page.DynamicLevelBadge.Level);

		page.Resources["CaptionText"] = "changed";
		page.Resources["LevelValue"] = 14;

		Assert.Equal("changed", page.DynamicCaptionBadge.Caption);
		Assert.Equal(14, page.DynamicLevelBadge.Level);
	}

	[Fact]
	public void RegularProperty_SetByAVisualStateSetter_AppliesTheValueInThatState()
	{
		var page = new DeclaredFieldRegularPage();

		VisualStateManager.GoToState(page.VisualStateBadge, activeState);

		Assert.Equal(7, page.VisualStateBadge.Level);
	}

	[Fact]
	public void RegularProperty_SetByADataTriggerSetter_AppliesTheValueWhenTheTriggerFires()
	{
		var page = new DeclaredFieldRegularPage();
		var viewModel = (DeclaredFieldViewModel)page.BindingContext;

		viewModel.Flag = true;

		Assert.Equal(9, page.DataTriggerBadge.Level);
	}

	[Fact]
	public void RegularProperty_NamedByXStatic_IsTheGeneratedBindableProperty()
	{
		var page = new DeclaredFieldRegularPage();

		Assert.Same(DeclaredFieldBadge.LevelProperty, page.StaticLabel.BindingContext);
		Assert.Same(DeclaredFieldBadge.LevelProperty, page.StaticProbe.Target);
		Assert.Same(DeclaredFieldScore.ScoreProperty, page.ScoreStaticLabel.BindingContext);
	}

	[Fact]
	public void RegularPropertyWithFactoryInitializer_WorksInXaml()
	{
		var page = new DeclaredFieldRegularPage();

		Assert.Equal("from resource", page.FactoryDynamicBadge.Caption);

		VisualStateManager.GoToState(page.FactoryVisualStateBadge, activeState);

		Assert.Equal(7, page.FactoryVisualStateBadge.Level);
	}

	[Fact]
	public void ReadOnlyRegularProperty_BoundOneWayToSource_PushesTheValueToTheSource()
	{
		var page = new DeclaredFieldRegularPage();
		var viewModel = (DeclaredFieldViewModel)page.BindingContext;

		page.ScoreBadge.Assign(21);

		Assert.Equal(21, viewModel.Score);
	}

	[Fact]
	public void HostWithBothGenerators_WorksInXaml()
	{
		var page = new DeclaredFieldRegularPage();

		Assert.Equal(4, DeclaredFieldMixedHost.GetRating(page.MixedHost));
		Assert.Equal("from resource", page.MixedHost.Caption);
	}
}
