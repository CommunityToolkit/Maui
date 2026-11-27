using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators;

public class GeneratedBindablePropertyModifierTests : BaseTest
{
	[Fact]
	public void OverriddenBindableProperty_IsReachedThroughTheBaseTypeAndStoresIntoTheBindableProperty()
	{
		var host = new OverridingModifierHost();
		ModifierBaseHost baseReference = host;

		baseReference.Label = "set through base";

		Assert.Equal("set through base", host.Label);
		Assert.Equal("set through base", host.GetValue(OverridingModifierHost.LabelProperty));
	}

	[Fact]
	public void OverriddenBindableProperty_UsesItsInitializerAsDefault()
	{
		Assert.Equal("initial", new OverridingModifierHost().Label);
	}

	[Fact]
	public void SealedOverriddenBindableProperty_RoundTrips()
	{
		var host = new SealedOverridingModifierHost { Label = "sealed" };

		Assert.Equal("sealed", host.GetValue(SealedOverridingModifierHost.LabelProperty));
	}

	[Fact]
	public void VirtualBindableProperty_DispatchesToADerivedOverride()
	{
		var host = new DerivedVirtualModifierHost();

		host.Count = 2;

		Assert.Equal(20, host.GetValue(VirtualModifierHost.CountProperty));
	}

	[Fact]
	public void InitOnlyBindableProperty_StoresTheValueSetInAnObjectInitializer()
	{
		var host = new InitModifierHost { Size = 7 };

		Assert.Equal(7, host.GetValue(InitModifierHost.SizeProperty));
		Assert.Equal(7, host.Size);
	}

	[Fact]
	public void RequiredBindableProperty_StoresTheValueSetInAnObjectInitializer()
	{
		var host = new RequiredModifierHost { Name = "required", Tag = "tag" };

		Assert.Equal("required", host.GetValue(RequiredModifierHost.NameProperty));
		Assert.Equal("tag", host.Tag);
		Assert.Equal("tag", host.GetValue(RequiredModifierHost.TagProperty));
	}

	[Fact]
	public void NewVirtualBindableProperty_HidesTheBaseMemberAndRoundTrips()
	{
		var host = new NewVirtualModifierHost { Label = "new" };

		Assert.Equal("new", host.GetValue(NewVirtualModifierHost.LabelProperty));
		Assert.Equal("", ((ModifierBaseHost)host).Label);
	}

	[Fact]
	public void OverrideOfABaseBindableProperty_CreatesASecondBindablePropertyThatTheBasePropertyDoesNotReach()
	{
		var host = new DerivedOverridingBindableHost();

		host.Name = "derived";
		host.SetValue(BaseBindableHost.NameProperty, "through base property");

		Assert.NotSame(BaseBindableHost.NameProperty, DerivedOverridingBindableHost.NameProperty);
		Assert.Equal("derived", host.GetValue(DerivedOverridingBindableHost.NameProperty));
		Assert.Equal("derived", host.Name);
	}

	[Fact]
	public void VirtualBindablePropertyWithCreatorInitializer_GivesEveryInstanceItsOwnDefaultThroughADerivedOverrideThatCallsBase()
	{
		var first = new DerivedCreatorVirtualHost();
		var second = new DerivedCreatorVirtualHost();

		Assert.Equal(new List<int> { 1 }, first.Items);
		Assert.Equal(new List<int> { 1 }, second.Items);
		Assert.NotSame(first.Items, second.Items);
	}

	[Fact]
	public void VirtualBindablePropertyWithCreatorInitializer_ThrowsInsteadOfOverflowingTheStackWhenAnOverrideReadsGetValue()
	{
		var host = new DerivedCreatorVirtualReadingGetValueHost();

		Assert.Throws<InvalidOperationException>(() => host.Items);
		Assert.Equal(new List<int> { 1 }, new CreatorVirtualHost().Items);
	}

	[Fact]
	public void OverrideBindablePropertyWithCreatorInitializer_ReadsItsInitializerAndRoundTrips()
	{
		var host = new OverridingCreatorHost();

		Assert.Equal(new List<int> { 2 }, host.Items);

		host.Items = new List<int> { 3 };

		Assert.Equal(new List<int> { 3 }, host.GetValue(OverridingCreatorHost.ItemsProperty));
	}

	[Fact]
	public void BindablePropertyWithPrivateGetter_StoresValueThroughTheSetter()
	{
		var host = new PrivateGetterModifierHost { Size = 3 };

		Assert.Equal(3, host.GetValue(PrivateGetterModifierHost.SizeProperty));
	}

	[Fact]
	public void AttachedBindablePropertyOnRecordHost_RoundTrips()
	{
		var target = new Microsoft.Maui.Controls.Label();

		RecordAttachedModifierHost.SetRank(target, 5);

		Assert.Equal(5, RecordAttachedModifierHost.GetRank(target));
		Assert.Equal(5, target.GetValue(RecordAttachedModifierHost.RankProperty));
	}

	[Fact]
	public void AttachedBindablePropertyOnRecordConstructorHost_RoundTrips()
	{
		var target = new Microsoft.Maui.Controls.Label();

		RecordConstructorAttachedModifierHost.SetRank(target, 6);

		Assert.Equal(6, RecordConstructorAttachedModifierHost.GetRank(target));
	}

	[Fact]
	public void AttachedBindablePropertyOnStructConstructorHost_RoundTrips()
	{
		var target = new Microsoft.Maui.Controls.Label();

		StructConstructorAttachedModifierHost.SetRank(target, 8);

		Assert.Equal(8, StructConstructorAttachedModifierHost.GetRank(target));
	}

	[Fact]
	public void AttachedBindablePropertyOnRecordStructConstructorHost_RoundTrips()
	{
		var target = new Microsoft.Maui.Controls.Label();

		RecordStructConstructorAttachedModifierHost.SetRank(target, 9);

		Assert.Equal(9, RecordStructConstructorAttachedModifierHost.GetRank(target));
	}
}

public class ModifierBaseHost : BindableObject
{
	public virtual string Label { get; set; } = "";
}

public partial class OverridingModifierHost : ModifierBaseHost
{
	[BindableProperty]
	public override partial string Label { get; set; } = "initial";
}

public partial class SealedOverridingModifierHost : ModifierBaseHost
{
	[BindableProperty]
	public sealed override partial string Label { get; set; } = "";
}

public partial class VirtualModifierHost : BindableObject
{
	[BindableProperty]
	public virtual partial int Count { get; set; }
}

public class DerivedVirtualModifierHost : VirtualModifierHost
{
	public override int Count
	{
		get => base.Count;
		set => base.Count = value * 10;
	}
}

public partial class InitModifierHost : BindableObject
{
	[BindableProperty]
	public partial int Size { get; init; }
}

public partial class RequiredModifierHost : BindableObject
{
	[BindableProperty]
	public required partial string Name { get; set; }

	[BindableProperty]
	public required partial string Tag { get; init; }
}

public partial class NewVirtualModifierHost : ModifierBaseHost
{
	[BindableProperty]
	public new virtual partial string Label { get; set; } = "";
}

public partial class BaseBindableHost : BindableObject
{
	[BindableProperty]
	public virtual partial string Name { get; set; } = "";
}

public partial class DerivedOverridingBindableHost : BaseBindableHost
{
#pragma warning disable MCTSG027 // The test characterizes exactly the shape this warning flags
	[BindableProperty]
	public override partial string Name { get; set; } = "";
#pragma warning restore MCTSG027
}

public partial class CreatorVirtualHost : BindableObject
{
	[BindableProperty]
	public virtual partial List<int> Items { get; set; } = new List<int> { 1 };
}

public class DerivedCreatorVirtualHost : CreatorVirtualHost
{
	public override List<int> Items
	{
		get => base.Items;
		set => base.Items = value;
	}
}

public class DerivedCreatorVirtualReadingGetValueHost : CreatorVirtualHost
{
	public override List<int> Items
	{
		get => (List<int>)GetValue(ItemsProperty);
		set => SetValue(ItemsProperty, value);
	}
}

public class CreatorOverrideBase : BindableObject
{
	public virtual List<int> Items { get; set; } = [];
}

public partial class OverridingCreatorHost : CreatorOverrideBase
{
	[BindableProperty]
	public override partial List<int> Items { get; set; } = new List<int> { 2 };
}

public partial class PrivateGetterModifierHost : BindableObject
{
	[BindableProperty]
	public partial int Size { private get; set; }
}

[AttachedBindableProperty<int>("Rank")]
public partial record RecordAttachedModifierHost;

public partial record RecordConstructorAttachedModifierHost
{
	[AttachedBindableProperty<int>("Rank")]
	public RecordConstructorAttachedModifierHost()
	{
	}
}

public partial struct StructConstructorAttachedModifierHost
{
	[AttachedBindableProperty<int>("Rank")]
	public StructConstructorAttachedModifierHost(int unused)
	{
	}
}

public partial record struct RecordStructConstructorAttachedModifierHost
{
	[AttachedBindableProperty<int>("Rank")]
	public RecordStructConstructorAttachedModifierHost(int unused) : this()
	{
	}
}