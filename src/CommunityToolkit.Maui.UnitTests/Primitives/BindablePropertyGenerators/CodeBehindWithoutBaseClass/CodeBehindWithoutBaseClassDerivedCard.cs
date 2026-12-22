namespace CommunityToolkit.Maui.UnitTests.Primitives.BindablePropertyGenerators.CodeBehindWithoutBaseClass;

public partial class CodeBehindWithoutBaseClassDerivedCard : CodeBehindWithoutBaseClassCard
{
	[BindableProperty]
	public partial int Level { get; set; } = 2;
}
