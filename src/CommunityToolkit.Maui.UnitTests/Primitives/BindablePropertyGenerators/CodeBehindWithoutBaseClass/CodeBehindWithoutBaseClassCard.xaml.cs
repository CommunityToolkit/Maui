namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators.CodeBehindWithoutBaseClass;

// Only the XAML names the base class: that is what these tests cover, so do not add it here.
public partial class CodeBehindWithoutBaseClassCard
{
	public CodeBehindWithoutBaseClassCard()
	{
		InitializeComponent();
	}

	[BindableProperty(PropertyChangedMethodName = nameof(OnCaptionChanged))]
	public partial string Caption { get; set; } = "default";

	[BindableProperty]
	public partial List<string> Tags { get; set; } = [];

	[BindableProperty]
	public partial int CaptionChangeCount { get; private set; }

	static void OnCaptionChanged(BindableObject bindable, object oldValue, object newValue)
	{
		var card = (CodeBehindWithoutBaseClassCard)bindable;
		card.CaptionChangeCount++;
	}
}
