namespace CommunityToolkit.Maui.DeviceTests;

// The accessors and the default value creator cast through object, so running them covers the trimmed and NativeAOT output.
[Category(TestCategory.BindablePropertyGenerators)]
public sealed class GeneratedCodeBehindWithoutBaseClassTests : CommunityToolkitHandlerTestBase
{
	// MAUI dispatches a binding update to the UI thread, so the label is only up to date at once when the property is set there.
	[Fact]
	public Task PropertySetInCSharp_UpdatesTheXamlBinding() => InvokeOnMainThreadAsync(static () =>
	{
		// Arrange
		var card = new GeneratedCodeBehindWithoutBaseClassCard();

		// Act
		card.Caption = "from C#";

		// Assert
		Assert.Equal("from C#", card.Caption);
		Assert.Equal("from C#", card.GetValue(GeneratedCodeBehindWithoutBaseClassCard.CaptionProperty));
		Assert.Equal("from C#", card.CaptionLabel.Text);
	});

	[Fact]
	public void InitializerThatCreatesAnObject_RunsOncePerInstance()
	{
		// Arrange
		var firstCard = new GeneratedCodeBehindWithoutBaseClassCard();
		var secondCard = new GeneratedCodeBehindWithoutBaseClassCard();

		// Act
		firstCard.Tags.Add("tag");

		// Assert
		Assert.Equal("default", firstCard.Caption);
		Assert.Single(firstCard.Tags);
		Assert.Empty(secondCard.Tags);
	}
}
