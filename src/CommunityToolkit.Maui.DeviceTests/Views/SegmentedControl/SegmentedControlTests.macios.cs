using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Platform;
using UIKit;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class SegmentedControlTests
{
	// UIKit keeps the native view's ValueChanged handler alive, so a handler that the native view references would keep the view alive in a cycle
	[Fact]
	public async Task ViewHandlerAndPlatformViewAreCollectedWithoutDisconnectingTheHandler()
	{
		SetupBuilder();
		WeakReference viewReference = null!, handlerReference = null!, platformViewReference = null!;

		await InvokeOnMainThreadAsync(() =>
		{
			var view = new SegmentedControl
			{
				Segments = ["Day", "Week", "Month"],
				SelectedIndex = 1,
			};
			var handler = CreateHandler<SegmentedControlHandler>(view);
			viewReference = new(view);
			handlerReference = new(handler);
			platformViewReference = new(handler.PlatformView);
		});

		await VisualBehaviorHelpers.WaitForGCAsync(viewReference, handlerReference, platformViewReference);
	}

	[Fact]
	public async Task TitleAttributesAndSelectedSegmentTintFollowTheColors()
	{
		SetupBuilder();
		var view = new SegmentedControl
		{
			Segments = ["Day", "Week"],
			SelectedIndex = 0,
			TextColor = Colors.Blue,
			SelectedTextColor = Colors.White,
			SelectedSegmentColor = Colors.Red,
		};
		var handler = await CreateHandlerAsync<SegmentedControlHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			var platformView = handler.PlatformView;
			Assert.Equal(Colors.Blue, GetTitleColor(platformView, UIControlState.Normal));
			Assert.Equal(Colors.White, GetTitleColor(platformView, UIControlState.Selected));
			Assert.Equal(Colors.Red, platformView.SelectedSegmentTintColor?.ToColor());

			view.SelectedTextColor = null;
			Assert.Equal(Colors.Blue, GetTitleColor(platformView, UIControlState.Selected));

			view.TextColor = null;
			view.SelectedSegmentColor = null;
			Assert.Null(GetTitleColor(platformView, UIControlState.Normal));
			Assert.Null(GetTitleColor(platformView, UIControlState.Selected));
			Assert.NotEqual(Colors.Red, platformView.SelectedSegmentTintColor?.ToColor());
		});

		static Color? GetTitleColor(UISegmentedControl platformView, UIControlState state) => platformView.GetTitleTextAttributes(state)?.ForegroundColor?.ToColor();
	}

	static string[] GetPlatformSegmentTitles(SegmentedControlHandler handler) =>
		[.. Enumerable.Range(0, (int)handler.PlatformView.NumberOfSegments).Select(index => handler.PlatformView.TitleAt(index) ?? string.Empty)];

	static bool[] GetPlatformSegmentEnabledStates(SegmentedControlHandler handler) =>
		[.. Enumerable.Range(0, (int)handler.PlatformView.NumberOfSegments).Select(index => handler.PlatformView.Enabled && handler.PlatformView.IsEnabled(index))];

	static int GetPlatformSelectedIndex(SegmentedControlHandler handler) => (int)handler.PlatformView.SelectedSegment;

	// UIKit raises ValueChanged only for a touch, so the test sends it as a touch would
	static void SelectPlatformSegmentAsUser(SegmentedControlHandler handler, int index)
	{
		handler.PlatformView.SelectedSegment = index;
		handler.PlatformView.SendActionForControlEvents(UIControlEvent.ValueChanged);
	}
}