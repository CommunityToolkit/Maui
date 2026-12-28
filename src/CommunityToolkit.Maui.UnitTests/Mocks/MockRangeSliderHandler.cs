using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Handlers;

namespace CommunityToolkit.Maui.UnitTests.Mocks;

// The real handler without a platform view, counting what reaches it
public class MockRangeSliderHandler : RangeSliderHandler
{
	readonly Dictionary<string, int> mapCounts = [];

	public MockRangeSliderHandler() : base(CreateCountingMapper(), CreateCountingCommandMapper())
	{
	}

	public int MeasureInvalidationCount { get; private set; }

	public int GetMapCount(string propertyName) => mapCounts.GetValueOrDefault(propertyName);

	protected override object CreatePlatformView() => new();

	static CommandMapper<IRangeSlider, RangeSliderHandler> CreateCountingCommandMapper() => new(RangeSliderCommandMapper)
	{
		[nameof(IView.InvalidateMeasure)] = static (handler, _, _) => ((MockRangeSliderHandler)handler).MeasureInvalidationCount++
	};

	static PropertyMapper<IRangeSlider, RangeSliderHandler> CreateCountingMapper()
	{
		var mapper = new PropertyMapper<IRangeSlider, RangeSliderHandler>(RangeSliderMapper);

		foreach (var key in RangeSliderMapper.GetKeys())
		{
			mapper.AppendToMapping(key, (handler, _) =>
			{
				var mockHandler = (MockRangeSliderHandler)handler;
				mockHandler.mapCounts[key] = mockHandler.GetMapCount(key) + 1;
			});
		}

		return mapper;
	}
}