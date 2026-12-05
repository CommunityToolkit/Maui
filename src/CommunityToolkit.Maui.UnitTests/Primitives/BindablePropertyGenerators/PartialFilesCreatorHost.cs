namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators;

public partial class PartialFilesCreatorHost : BindableObject
{
	[BindableProperty]
	public partial int Count { get; set; } = SeedValue;

	[BindableProperty]
	public partial List<int> Seeded { get; set; } = [SeedValue];
}