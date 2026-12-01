using CommunityToolkit.Maui.Core;
using Microsoft.Maui.Handlers;

namespace CommunityToolkit.Maui.UnitTests.Mocks;

public class MockSegmentedControlHandler : ViewHandler<ISegmentedControl, object>
{
	public static readonly PropertyMapper<ISegmentedControl, MockSegmentedControlHandler> SegmentedControlPropertyMapper = new()
	{
		[nameof(ISegmentedControl.Segments)] = MapSegments
	};

	public MockSegmentedControlHandler() : base(SegmentedControlPropertyMapper)
	{
	}

	public int SegmentsMapCount { get; private set; }

	public IReadOnlyList<string> LastMappedSegments { get; private set; } = [];

	protected override object CreatePlatformView() => new();

	static void MapSegments(MockSegmentedControlHandler handler, ISegmentedControl view)
	{
		handler.SegmentsMapCount++;
		handler.LastMappedSegments = [.. view.Segments];
	}
}
