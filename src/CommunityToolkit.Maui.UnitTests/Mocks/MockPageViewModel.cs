using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.UnitTests.Mocks;

public class MockPageViewModel : BindableObject
{
	public bool HasLoaded { get; set; }
}

public class LongLivedMockPageViewModel : MockPageViewModel
{
}

public class ShortLivedMockPageViewModel : MockPageViewModel
{
}

// Only a test of a popup under garbage collection should show GarbageCollectionHeavySelfClosingPopup, so it has a view model of its own.
// The popup forces a full garbage collection of the test process when it opens and when it closes. That takes as long as the heap that
// every earlier test left needs, not this test: up to six seconds on the macOS CI runner, which timed out a test that only showed a popup.
public class GarbageCollectionHeavyMockPageViewModel : MockPageViewModel
{
}