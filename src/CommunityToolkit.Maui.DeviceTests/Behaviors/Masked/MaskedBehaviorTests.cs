using CommunityToolkit.Maui.Behaviors;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;

namespace CommunityToolkit.Maui.DeviceTests;

// The text comes from the platform view, as typed text does. The behavior applies the mask while the Text change is handled on iOS and
// Mac Catalyst (see the .macios.cs partial) and right after it, from the dispatcher, on the other platforms
// (Android: https://github.com/CommunityToolkit/Maui/issues/460).
[Category(TestCategory.MaskedBehavior)]
[Collection(TestCollections.DisableParallelization)]
public partial class MaskedBehaviorTests : CommunityToolkitHandlerTestBase
{
	const string mask = "XX-XX-XX";

	[Theory]
	[InlineData("abcdef", "ab-cd-ef")]
	[InlineData("abc", "ab-c")]
	[InlineData("abcdefghij", "ab-cd-ef")]
	[InlineData("ab--cd-ef", "ab-cd-ef")]
	public async Task TextFromThePlatformViewIsMasked(string text, string maskedText)
	{
		SetupBuilder();
		var entry = CreateEntryWithMask();

		await AttachAndRun(entry, async handler =>
		{
			await entry.OnLoadedAsync();
			var platformView = handler.PlatformView;
			Assert.NotNull(platformView);

			SetPlatformText(platformView, text);

			await Wait(() => entry.Text == maskedText && GetPlatformText(platformView) == maskedText, timeout: 2000);
			Assert.Equal(maskedText, entry.Text);
			Assert.Equal(maskedText, GetPlatformText(platformView));
		});
	}

	[Fact]
	public async Task BackspaceDeletesTheTrailingFormatCharacterAfterTheBehaviorIsAddedAgain()
	{
		SetupBuilder();
		var entry = CreateEntryWithMask("XX-XX-XX\"");
		var maskedBehavior = entry.Behaviors.OfType<MaskedBehavior>().Single();

		await AttachAndRun(entry, async handler =>
		{
			await entry.OnLoadedAsync();
			var platformView = handler.PlatformView;
			Assert.NotNull(platformView);

			SetPlatformText(platformView, "abcdef");
			await AssertEventually(() => entry.Text == "ab-cd-ef\"" && GetPlatformText(platformView) == "ab-cd-ef\"", timeout: 2000, message: "The mask did not add the trailing format character.");

			entry.Behaviors.Remove(maskedBehavior);
			entry.Behaviors.Add(maskedBehavior);

			SetPlatformText(platformView, "ab-cd-ef");
			await WaitForTheEntryToHaveText(entry, "ab-cd-ef");
			await DrainDispatcher(entry);

			Assert.Equal("ab-cd-ef", entry.Text);
			Assert.Equal("ab-cd-ef", GetPlatformText(platformView));
		});
	}

	// Only Android turns these three sets into three Text changes, and so three queued passes: iOS and Mac Catalyst mask inside each set, and
	// Windows raises TextChanged once, later, with the latest text, so the test waits only for the final text.
	[Fact]
	public async Task QueuedPassesKeepADeletedTrailingFormatCharacterDeleted()
	{
		SetupBuilder();
		var entry = CreateEntryWithMask("XX)");

		await AttachAndRun(entry, async handler =>
		{
			await entry.OnLoadedAsync();
			var platformView = handler.PlatformView;
			Assert.NotNull(platformView);

			SetPlatformText(platformView, "12");
			await AssertEventually(() => entry.Text == "12)" && GetPlatformText(platformView) == "12)", timeout: 2000, message: "The mask did not add the trailing format character.");

			SetPlatformText(platformView, "12)x");
			SetPlatformText(platformView, "12)");
			SetPlatformText(platformView, "12");
			await WaitForTheEntryToHaveText(entry, "12");
			await DrainDispatcher(entry);

			Assert.Equal("12", entry.Text);
			Assert.Equal("12", GetPlatformText(platformView));
		});
	}

	[Fact]
	public async Task DeletedTrailingFormatCharactersStayDeletedOneAtATime()
	{
		SetupBuilder();
		var entry = CreateEntryWithMask("XX\")");

		await AttachAndRun(entry, async handler =>
		{
			await entry.OnLoadedAsync();
			var platformView = handler.PlatformView;
			Assert.NotNull(platformView);

			SetPlatformText(platformView, "ab");
			await AssertEventually(() => entry.Text == "ab\")" && GetPlatformText(platformView) == "ab\")", timeout: 2000, message: "The mask did not add the trailing format characters.");

			SetPlatformText(platformView, "ab\"");
			await WaitForTheEntryToHaveText(entry, "ab\"");
			await DrainDispatcher(entry);
			Assert.Equal("ab\"", entry.Text);
			Assert.Equal("ab\"", GetPlatformText(platformView));

			SetPlatformText(platformView, "ab");
			await WaitForTheEntryToHaveText(entry, "ab");
			await DrainDispatcher(entry);
			Assert.Equal("ab", entry.Text);
			Assert.Equal("ab", GetPlatformText(platformView));
		});
	}

	// Windows raises TextChanged asynchronously, so the Entry only has the new text after it. Android still has its passes queued when this returns.
	static async Task WaitForTheEntryToHaveText(Entry entry, string text)
	{
		await AssertEventually(() => entry.Text == text, timeout: 2000, message: $"The Entry did not get the text \"{text}\".");
	}

	static async Task DrainDispatcher(Entry entry)
	{
		// A pass that writes the text queues one more pass behind the drain
		const int dispatcherRoundTrips = 3;

		for (var i = 0; i < dispatcherRoundTrips; i++)
		{
			await entry.Dispatcher.DispatchAsync(() => { });
		}
	}

	static Entry CreateEntryWithMask(string entryMask = mask, char unmaskedCharacter = 'X') => new()
	{
		WidthRequest = 200,
		Behaviors =
		{
			new MaskedBehavior
			{
				Mask = entryMask,
				UnmaskedCharacter = unmaskedCharacter
			}
		}
	};
}