using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.DeviceTests;

// The callbacks are code strings that the generator copies into a second generated file, so running them covers the trimmed and NativeAOT output.
[Category(TestCategory.BindablePropertyGenerators)]
public sealed class GeneratedInlineCallbackTests : CommunityToolkitHandlerTestBase
{
	[Fact]
	public Task CallbackThatUsesAnXamlElement_UpdatesTheElement() => InvokeOnMainThreadAsync(static () =>
	{
		// Arrange
		var card = new GeneratedInlineCallbackCard();

		// Act
		card.Title = "title";

		// Assert
		Assert.Equal("title", card.TitleLabel.Text);
	});

	[Fact]
	public Task CallbackThatMatchesAnImportedEnum_ShowsTheValue() => InvokeOnMainThreadAsync(static () =>
	{
		// Arrange
		var card = new GeneratedInlineCallbackCard();

		// Act
		card.State = MediaElementState.Playing;

		// Assert
		Assert.Equal(nameof(MediaElementState.Playing), card.StateLabel.Text);
	});

	[Fact]
	public Task CallbackThatCallsAnImportedExtensionMethod_PicksAReadableTextColor() => InvokeOnMainThreadAsync(static () =>
	{
		// Arrange
		var card = new GeneratedInlineCallbackCard();

		// Act
		card.AccentColor = Colors.Navy;

		// Assert
		Assert.Equal(Colors.Navy, card.BackgroundColor);
		Assert.Equal(Colors.White, card.TitleLabel.TextColor);
	});

	[Fact]
	public Task CallbackThatReadsItsGeneratedFieldAndAnImportedMember_ShowsThePercentage() => InvokeOnMainThreadAsync(static () =>
	{
		// Arrange
		var meter = new GeneratedInlineCallbackMeter();

		// Act
		meter.Percent = 45;

		// Assert
		Assert.Equal("45%", meter.PercentLabel.Text);
	});

	[Fact]
	public Task AttachedPropertyWithACodeCallback_UpdatesTheElement() => InvokeOnMainThreadAsync(static () =>
	{
		// Arrange
		var label = new Label();

		// Act
		GeneratedInlineCallbackPlayback.SetPlaybackState(label, MediaElementState.Failed);

		// Assert
		Assert.Equal(Colors.Red, label.TextColor);
	});
}