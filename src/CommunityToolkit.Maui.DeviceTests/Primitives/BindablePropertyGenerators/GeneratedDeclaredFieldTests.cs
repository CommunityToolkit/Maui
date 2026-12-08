namespace CommunityToolkit.Maui.DeviceTests;

// The static constructor, the factories, the key holder and the partial accessor bodies are emitted code, so running them covers the trimmed and NativeAOT output.
[Category(TestCategory.BindablePropertyGenerators)]
public sealed class GeneratedDeclaredFieldTests : CommunityToolkitHandlerTestBase
{
	const string activeState = "Active";

	[Fact]
	public void FieldWithoutInitializer_IsAssignedByTheGeneratedStaticConstructor()
	{
		Assert.NotNull(DeviceDeclaredStaticConstructorHost.LevelProperty);
		Assert.Equal("Level", DeviceDeclaredStaticConstructorHost.LevelProperty.PropertyName);
		Assert.Same(typeof(DeviceDeclaredStaticConstructorHost), DeviceDeclaredStaticConstructorHost.LevelProperty.DeclaringType);
		Assert.Equal(3, DeviceDeclaredStaticConstructorHost.GetLevel(new Label()));
	}

	[Fact]
	public void DeclaredGetterAndSetter_ReadAndWriteTheProperty()
	{
		var label = new Label();

		DeviceDeclaredStaticConstructorHost.SetLevel(label, 9);

		Assert.Equal(9, DeviceDeclaredStaticConstructorHost.GetLevel(label));
		Assert.Equal(9, label.GetValue(DeviceDeclaredStaticConstructorHost.LevelProperty));
	}

	[Fact]
	public void DeclaredAccessors_RejectANullBindable()
	{
		Assert.Throws<ArgumentNullException>(static () => DeviceDeclaredStaticConstructorHost.GetLevel(null!));
		Assert.Throws<ArgumentNullException>(static () => DeviceDeclaredStaticConstructorHost.SetLevel(null!, 1));
	}

	[Fact]
	public void FactoryInitializer_WorksNextToAStaticConstructorOfTheUser()
	{
		var label = new Label();

		Assert.NotNull(DeviceDeclaredFactoryHost.LevelProperty);
		Assert.Equal(3, DeviceDeclaredFactoryHost.GetLevel(label));

		label.SetValue(DeviceDeclaredFactoryHost.LevelProperty, 6);

		Assert.Equal(6, DeviceDeclaredFactoryHost.GetLevel(label));
	}

	[Fact]
	public void ReadOnlyDeclaredField_IsReadOnlyAndSetByItsKey()
	{
		var label = new Label();

		DeviceDeclaredReadOnlyHost.Assign(label, 4);
		label.SetValue(DeviceDeclaredReadOnlyHost.StageProperty, 99);

		Assert.True(DeviceDeclaredReadOnlyHost.StageProperty.IsReadOnly);
		Assert.Equal(4, DeviceDeclaredReadOnlyHost.GetStage(label));
	}

	[Fact]
	public void ReadOnlyDeclaredFieldWithFactory_UsesTheKeyHolder()
	{
		var label = new Label();

		DeviceDeclaredReadOnlyFactoryHost.Assign(label, 5);

		Assert.NotNull(DeviceDeclaredReadOnlyFactoryHost.StageProperty);
		Assert.True(DeviceDeclaredReadOnlyFactoryHost.StageProperty.IsReadOnly);
		Assert.Equal(5, DeviceDeclaredReadOnlyFactoryHost.GetStage(label));
	}

	[Fact]
	public void HostWithBothGenerators_AssignsBothDeclaredFields()
	{
		var host = new DeviceDeclaredMixedHost { Caption = "caption" };

		Assert.Equal("caption", host.Caption);
		Assert.NotNull(DeviceDeclaredMixedHost.CaptionProperty);
		Assert.NotNull(DeviceDeclaredMixedHost.RatingProperty);
		Assert.Equal(8, DeviceDeclaredMixedHost.GetRating(host));
	}

	[Fact]
	public void RegularDeclaredField_KeepsTheDefaultFromItsCreator()
	{
		var badge = new DeviceDeclaredBadge();

		Assert.Equal(2, badge.Level);

		badge.Level = 5;

		Assert.Equal(5, badge.Level);
	}

	[Fact]
	public void XamlPage_SetsADeclaredAttachedPropertyAndFollowsADynamicResourceAndAVisualState()
	{
		var page = new GeneratedDeclaredFieldPage();

		Assert.Equal(4, DeviceDeclaredStaticConstructorHost.GetLevel(page.AttachedLabel));
		Assert.Equal("from resource", page.DynamicBadge.Caption);

		page.Resources["CaptionText"] = "changed";
		VisualStateManager.GoToState(page.VisualStateLabel, activeState);
		VisualStateManager.GoToState(page.VisualStateBadge, activeState);

		Assert.Equal("changed", page.DynamicBadge.Caption);
		Assert.Equal(7, DeviceDeclaredStaticConstructorHost.GetLevel(page.VisualStateLabel));
		Assert.Equal(7, page.VisualStateBadge.Level);
	}
}