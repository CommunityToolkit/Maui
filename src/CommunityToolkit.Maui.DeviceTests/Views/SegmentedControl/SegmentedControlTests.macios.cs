using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Views;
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

	static string[] GetPlatformSegmentTitles(SegmentedControlHandler handler) =>
		[.. Enumerable.Range(0, (int)handler.PlatformView.NumberOfSegments).Select(index => handler.PlatformView.TitleAt(index) ?? string.Empty)];

	static bool[] GetPlatformSegmentEnabledStates(SegmentedControlHandler handler) =>
		[.. Enumerable.Range(0, (int)handler.PlatformView.NumberOfSegments).Select(index => handler.PlatformView.Enabled && handler.PlatformView.IsEnabledForSegment(index))];

	static int GetPlatformSelectedIndex(SegmentedControlHandler handler) => (int)handler.PlatformView.SelectedSegment;

	// UIKit raises ValueChanged only for a touch, so the test sends it as a touch would
	static void SelectPlatformSegmentAsUser(SegmentedControlHandler handler, int index)
	{
		handler.PlatformView.SelectedSegment = index;
		handler.PlatformView.SendActionForControlEvents(UIControlEvent.ValueChanged);
	}
}