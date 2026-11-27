namespace CommunityToolkit.Maui.DeviceTests;

// The generated default value creator is emitted code, so running it covers the trimmed and NativeAOT output.
[Category(TestCategory.BindablePropertyGenerators)]
public sealed class GeneratedBindablePropertyCreatorTests : CommunityToolkitHandlerTestBase
{
	[Fact]
	public void ReadingASetValue_IsNotAffectedByADefaultValueCreatorThatThrewForAnotherObject()
	{
		var host = new DeviceCreatorHost();
		var valueSetOnHost = new List<int> { 1 };
		host.Items = valueSetOnHost;

		// MAUI's GetValue accepts any BindableProperty on any BindableObject, so the generated creator's cast to the declaring type throws here.
		var exception = Record.Exception(() => new DeviceUnrelatedBindableObject().GetValue(DeviceCreatorHost.ItemsProperty));

		Assert.IsType<InvalidCastException>(exception);
		Assert.Same(valueSetOnHost, host.Items);
		Assert.Same(valueSetOnHost, host.GetValue(DeviceCreatorHost.ItemsProperty));
	}

	[Fact]
	public void ReadingASetValue_IsNotAffectedByLaterDefaultCreationOnAnotherInstance()
	{
		var host = new DeviceCreatorHost();
		var valueSetOnHost = new List<int> { 1 };
		host.Items = valueSetOnHost;

		AotSafeAssert.Empty(new DeviceCreatorHost().Items);
		new DeviceCreatorHost().Items = [];

		Assert.Same(valueSetOnHost, host.Items);
	}

	[Fact]
	public void EachInstance_GetsItsOwnDefault()
	{
		Assert.NotSame(new DeviceCreatorHost().Items, new DeviceCreatorHost().Items);
	}
}

public partial class DeviceCreatorHost : BindableObject
{
	[BindableProperty]
	public partial List<int> Items { get; set; } = new();
}

public class DeviceUnrelatedBindableObject : BindableObject
{
}