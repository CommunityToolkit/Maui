using Microsoft.Maui.Handlers;

namespace CommunityToolkit.Maui.UnitTests.Mocks;

// A NavigationPage raises NavigatedFrom and NavigatedTo only once its handler has finished the navigation
sealed class MockNavigationPageHandler() : ViewHandler<IStackNavigationView, object>(new PropertyMapper<IStackNavigationView, MockNavigationPageHandler>(), commandMapper)
{
	static readonly CommandMapper<IStackNavigationView, MockNavigationPageHandler> commandMapper = new()
	{
		[nameof(IStackNavigation.RequestNavigation)] = static (_, navigationPage, args) =>
			navigationPage.NavigationFinished(args is NavigationRequest request ? request.NavigationStack : [])
	};

	protected override object CreatePlatformView() => new();
}