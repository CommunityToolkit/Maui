namespace CommunityToolkit.Maui.DeviceTests;

// Only the XAML names the base class: that is what these tests cover, so do not add it here.
public partial class GeneratedCodeBehindWithoutBaseClassCard
{
	public GeneratedCodeBehindWithoutBaseClassCard()
	{
		InitializeComponent();
	}

	[BindableProperty]
	public partial string Caption { get; set; } = "default";

	[BindableProperty]
	public partial List<string> Tags { get; set; } = [];
}
