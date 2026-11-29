using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Maui.Services;
using CommunityToolkit.Maui.UnitTests.Mocks;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Controls.Shapes;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Services;

public class PopupServiceTests : BaseViewTest
{
	const string closeResult = "closed";

	readonly INavigation navigation;
	readonly ReadOnlyDictionary<string, object> shellParameters = new Dictionary<string, object>
	{
		[nameof(View.BackgroundColor)] = Colors.Green
	}.AsReadOnly();

	public PopupServiceTests()
	{
		var page = new MockPage(new MockPageViewModel());
		Assert.NotNull(Application.Current);

		Application.Current.Windows[0].Page = page;
		navigation = page.Navigation;
	}

	[Fact]
	public void HideSoftInputOnTapped_PopupShownViaWindowNavigation_InheritsFromPresentingWindowNotLastWindow()
	{
		var app = ServiceProvider.GetRequiredService<IApplication>() as MockApplication;
		Assert.NotNull(app);

		// Window 0 (presenting, NOT the last window): HideSoftInputOnTapped = true.
		var window0 = Application.Current!.Windows[0];
		var page0 = new MockPage(new MockPageViewModel());
		page0.HideSoftInputOnTapped = true;
		window0.Page = page0;

		// Open a second window (now the LAST window) with the opposite setting: HideSoftInputOnTapped = false.
		var page1 = new MockPage(new MockPageViewModel());
		page1.HideSoftInputOnTapped = false;
		app!.OpenWindow(new Window { Page = page1 });

		// Show a popup via the FIRST (non-last) window's Navigation.
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();
		popupService.ShowPopup<MockPageViewModel>(window0.Navigation);

		// The popup is pushed onto window0's modal stack; inspect the resulting PopupPage.
		var modalPage = Assert.Single(window0.Navigation.ModalStack);
		var popupPage = Assert.IsType<PopupPage>(modalPage);

		// The popup must inherit the PRESENTING window's value (true), not the last window's (false).
		Assert.True(popupPage.HideSoftInputOnTapped,
			"Expected the popup to inherit HideSoftInputOnTapped from the PRESENTING window (true). " +
			"It inherited from the LAST window instead. got: " + popupPage.HideSoftInputOnTapped +
			", expected: True.");
	}

	[Fact]
	public void AddPopup_RegistersViewInServiceCollection()
	{
		// Arrange
		var services = new ServiceCollection();

		// Act
		PopupService.AddPopup<MockPopup>(services, ServiceLifetime.Transient);

		// Assert
		var serviceDescriptor = Assert.Single(services);
		Assert.Equal(typeof(MockPopup), serviceDescriptor.ServiceType);
		Assert.Equal(ServiceLifetime.Transient, serviceDescriptor.Lifetime);
	}

	[Fact]
	public void AddPopup_WithViewModel_RegistersBothViewAndViewModel()
	{
		// Arrange
		var services = new ServiceCollection();

		// Act
		PopupService.AddPopup<MockPopup, PopupViewModel>(services, ServiceLifetime.Transient);

		// Assert
		Assert.Equal(2, services.Count);
		Assert.Contains(services, sd => sd.ServiceType == typeof(MockPopup));
		Assert.Contains(services, sd => sd.ServiceType == typeof(PopupViewModel));
	}

	[Fact(Timeout = (int)TestDuration.Medium)]
	public async Task ShowPopupAsync_UsingNavigation_WithViewType_ShowsPopup()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		// Act
		popupService.ShowPopup<MockPageViewModel>(navigation);

		// Assert
		var modalPage = Assert.Single(navigation.ModalStack);
		var popupPage = Assert.IsType<PopupPage>(modalPage);

		var popup = (MockSelfClosingPopup)(popupPage.Content.PopupBorder.Content ?? throw new InvalidOperationException("Popup content cannot be null"));
		await popup.WaitUntilClosedAsync(TestContext.Current.CancellationToken);
	}

	[Fact]
	public void ShowPopupAsync_UsingPage_WithViewType_ShowsPopup()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		if (Application.Current?.Windows[0].Page is not Page page)
		{
			throw new InvalidOperationException("Page cannot be null");
		}

		// Act
		popupService.ShowPopup<MockPopup>(page);

		// Assert
		var modalPage = Assert.Single(navigation.ModalStack);
		Assert.IsType<PopupPage>(modalPage);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowPopup_UsingShell_WithViewType_ShowsPopup()
	{
		// Arrange
		var shell = new Shell();
		shell.Items.Add(new MockPage(new MockPageViewModel()));

		Assert.NotNull(Application.Current);
		Application.Current.Windows[0].Page = shell;

		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		// Act
		popupService.ShowPopup<ShortLivedSelfClosingPopup>(shell, PopupOptions.Empty, shellParameters);

		for (var i = 0; i < 50 && shell.Navigation.ModalStack.Count == 0; i++)
		{
			await Task.Delay(10, TestContext.Current.CancellationToken);
		}

		// Assert
		var modalPage = Assert.Single(shell.Navigation.ModalStack);
		var popupPage = Assert.IsType<PopupPage>(modalPage);

		var popup = (ShortLivedSelfClosingPopup)(popupPage.Content.PopupBorder.Content ?? throw new InvalidOperationException("Popup content cannot be null"));
		Assert.Equal((Color)shellParameters[nameof(View.BackgroundColor)], popup.BackgroundColor);

		await popup.WaitUntilClosedAsync(TestContext.Current.CancellationToken);
	}

	[Fact(Timeout = (int)TestDuration.Long)]
	public async Task ShowPopupAsync_UsingShell_WithViewType_ShowsPopupAndReturnsResult()
	{
		// Arrange
		var shell = new Shell();
		shell.Items.Add(new MockPage(new MockPageViewModel()));

		Assert.NotNull(Application.Current);
		Application.Current.Windows[0].Page = shell;

		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		// Act
		var result = await popupService.ShowPopupAsync<ShortLivedSelfClosingPopup>(shell, PopupOptions.Empty, shellParameters, TestContext.Current.CancellationToken);

		// Assert
		Assert.False(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Empty(shell.Navigation.ModalStack);
	}

	[Fact(Timeout = (int)TestDuration.Long)]
	public async Task ShowPopupAsyncT_UsingShell_WithViewType_ShowsPopupAndReturnsResult()
	{
		// Arrange
		var shell = new Shell();
		shell.Items.Add(new MockPage(new MockPageViewModel()));

		Assert.NotNull(Application.Current);
		Application.Current.Windows[0].Page = shell;

		var popupService = ServiceProvider.GetRequiredService<IPopupService>();
		var expectedPopup = ServiceProvider.GetRequiredService<ShortLivedSelfClosingPopup>();

		// Act
		var result = await popupService.ShowPopupAsync<ShortLivedSelfClosingPopup, object?>(shell, PopupOptions.Empty, shellParameters, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(expectedPopup.Result, result.Result);
		Assert.False(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Empty(shell.Navigation.ModalStack);
	}

	[Fact(Timeout = (int)TestDuration.Long)]
	public async Task ShowPopupAsync_AwaitingShowPopupAsync_EnsurePreviousPopupClosed()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		// Act
		await popupService.ShowPopupAsync<ShortLivedSelfClosingPopup>(navigation, PopupOptions.Empty, TestContext.Current.CancellationToken);
		await popupService.ShowPopupAsync<LongLivedSelfClosingPopup>(navigation, PopupOptions.Empty, TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(navigation.ModalStack);
	}

	[Fact(Timeout = (int)TestDuration.Long)]
	public async Task ShowPopupAsync_UsingPage_AwaitingShowPopupAsync_EnsurePreviousPopupClosed()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		if (Application.Current?.Windows[0].Page is not Page page)
		{
			throw new InvalidOperationException("Page cannot be null");
		}

		// Act
		await popupService.ShowPopupAsync<ShortLivedMockPageViewModel>(page, PopupOptions.Empty, TestContext.Current.CancellationToken);
		await popupService.ShowPopupAsync<LongLivedMockPageViewModel>(page, PopupOptions.Empty, TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(navigation.ModalStack);
	}

	[Fact]
	public void ShowPopup_NavigationModalStackCountIncreases()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();
		Assert.Empty(navigation.ModalStack);

		// Act
		popupService.ShowPopup<MockPopup>(navigation, PopupOptions.Empty);

		// Assert
		Assert.Single(navigation.ModalStack);
	}

	[Fact]
	public void ShowPopup_MultiplePopupsDisplayed()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		// Act
		popupService.ShowPopup<MockPopup>(navigation, PopupOptions.Empty);
		popupService.ShowPopup<MockPopup>(navigation, PopupOptions.Empty);

		// Assert
		Assert.Equal(2, navigation.ModalStack.Count);
	}

	[Fact]
	public void ShowPopupAsync_WithCustomOptions_AppliesOptions()
	{
		// Arrange
		var onTappingOutsideOfPopup = () => { };

		var popupService = ServiceProvider.GetRequiredService<IPopupService>();
		var options = new PopupOptions
		{
			PageOverlayColor = Colors.Red,
			CanBeDismissedByTappingOutsideOfPopup = false,
			Shape = new Ellipse(),
			OnTappingOutsideOfPopup = onTappingOutsideOfPopup
		};

		// Act
		popupService.ShowPopup<MockPopup>(navigation, options);

		var popupPage = (PopupPage)navigation.ModalStack[0];
		var popupPageLayout = popupPage.Content;
		var border = popupPageLayout.PopupBorder;
		var popup = (MockPopup)(border.Content ?? throw new InvalidOperationException("Content cannot be null"));

		// Assert
		Assert.NotNull(popup);

		Assert.Equal(popup.HorizontalOptions, border.HorizontalOptions);
		Assert.Equal(popup.VerticalOptions, border.VerticalOptions);
		Assert.Equal(popup.Margin, border.Margin);
		Assert.Equal(border.Padding, border.Padding);
		Assert.Equal(options.PageOverlayColor, popupPage.BackgroundColor);
		Assert.Equal(options.Shape, border.StrokeShape);
		Assert.Equal(popup.BindingContext, border.BindingContext);
		Assert.Equal(popupPageLayout.BindingContext, border.BindingContext);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowPopupAsyncWithNotRegisteredServiceShouldThrowInvalidOperationException()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		if (Application.Current?.Windows[0].Page is not Page page)
		{
			throw new InvalidOperationException("Page cannot be null");
		}

		// Act // Assert
		await Assert.ThrowsAsync<InvalidOperationException>(() => popupService.ShowPopupAsync<INotifyPropertyChanged>(page.Navigation, PopupOptions.Empty, TestContext.Current.CancellationToken));
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowPopupAsync_CancellationTokenExpired()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();
		var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(1));

		// Act
		await WaitForCancellationAsync(cts.Token, TestContext.Current.CancellationToken);

		if (Application.Current?.Windows[0].Page is not Page page)
		{
			throw new InvalidOperationException("Page cannot be null");
		}

		// Assert
		await Assert.ThrowsAsync<OperationCanceledException>(() => popupService.ShowPopupAsync<ShortLivedMockPageViewModel>(page.Navigation, PopupOptions.Empty, cts.Token));
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowPopupAsync_CancellationTokenCanceled()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();
		using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

		// Act
		await cts.CancelAsync();

		// Assert
		await Assert.ThrowsAsync<OperationCanceledException>(() => popupService.ShowPopupAsync<ShortLivedMockPageViewModel>(navigation, PopupOptions.Empty, cts.Token));
	}

	[Fact(Timeout = (int)TestDuration.Medium)]
	public async Task ShowPopupAsyncShouldValidateProperBindingContext()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();
		var popupInstance = ServiceProvider.GetRequiredService<LongLivedSelfClosingPopup>();

		if (Application.Current?.Windows[0].Page is not Page page)
		{
			throw new InvalidOperationException("Page cannot be null");
		}

		// Act
		await popupService.ShowPopupAsync<LongLivedMockPageViewModel, object?>(page.Navigation, PopupOptions.Empty, TestContext.Current.CancellationToken);

		// Assert
		Assert.NotNull(popupInstance.BindingContext);
		Assert.IsType<LongLivedMockPageViewModel>(popupInstance.BindingContext);
	}

	[Fact(Timeout = (int)TestDuration.Long)]
	public async Task ShowPopupAsyncShouldReturnResultOnceClosed()
	{
		// Arrange
		var mockPopup = ServiceProvider.GetRequiredService<ShortLivedSelfClosingPopup>();
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		if (Application.Current?.Windows[0].Page is not Page page)
		{
			throw new InvalidOperationException("Page cannot be null");
		}

		// Act
		var result = await popupService.ShowPopupAsync<ShortLivedMockPageViewModel, object?>(page.Navigation, PopupOptions.Empty, TestContext.Current.CancellationToken);

		// Assert
		Assert.Same(mockPopup.Result, result.Result);
		Assert.False(result.WasDismissedByTappingOutsideOfPopup);
	}

	[Fact(Timeout = (int)TestDuration.Medium)]
	public async Task ShowPopupTAsyncShouldReturnResultOnceClosed()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		if (Application.Current?.Windows[0].Page is not Page page)
		{
			throw new InvalidOperationException("Page cannot be null");
		}

		// Act
		var result = await popupService.ShowPopupAsync<ShortLivedMockPageViewModel>(page.Navigation, PopupOptions.Empty, TestContext.Current.CancellationToken);

		// Assert
		Assert.False(result.WasDismissedByTappingOutsideOfPopup);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowPopupAsync_UsingNavigation_ShouldThrowArgumentNullException_WhenNavigationIsNull()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		// Act // Assert
#pragma warning disable CS8625 // Cannot convert null literal to non-nullable reference type.
		await Assert.ThrowsAsync<ArgumentNullException>(() => popupService.ShowPopupAsync<ShortLivedMockPageViewModel>((INavigation?)null, PopupOptions.Empty, TestContext.Current.CancellationToken));
#pragma warning restore CS8625 // Cannot convert null literal to non-nullable reference type.
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowPopupAsync_UsingPage_ShouldThrowArgumentNullException_WhenNavigationIsNull()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		// Act // Assert
#pragma warning disable CS8625 // Cannot convert null literal to non-nullable reference type.
		await Assert.ThrowsAsync<ArgumentNullException>(() => popupService.ShowPopupAsync<ShortLivedMockPageViewModel>((Page?)null, PopupOptions.Empty, TestContext.Current.CancellationToken));
#pragma warning restore CS8625 // Cannot convert null literal to non-nullable reference type.
	}

	[Fact]
	public void ShowPopup_UsingPage_ShouldThrowArgumentNullException_WhenNavigationIsNull()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		// Act // Assert
#pragma warning disable CS8625 // Cannot convert null literal to non-nullable reference type.
		Assert.Throws<ArgumentNullException>(() => popupService.ShowPopup<ShortLivedMockPageViewModel>((Page?)null, PopupOptions.Empty));
#pragma warning restore CS8625 // Cannot convert null literal to non-nullable reference type.
	}

	[Fact]
	public void ShowPopup_UsingShell_ShouldThrowArgumentNullException_WhenShellIsNull()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		// Act // Assert
#pragma warning disable CS8625 // Cannot convert null literal to non-nullable reference type.
		Assert.Throws<ArgumentNullException>(() => popupService.ShowPopup<ShortLivedSelfClosingPopup>((Shell?)null, PopupOptions.Empty, shellParameters));
#pragma warning restore CS8625 // Cannot convert null literal to non-nullable reference type.
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowPopupAsync_UsingShell_ShouldThrowArgumentNullException_WhenShellIsNull()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		// Act // Assert
#pragma warning disable CS8625 // Cannot convert null literal to non-nullable reference type.
		await Assert.ThrowsAsync<ArgumentNullException>(() => popupService.ShowPopupAsync<ShortLivedSelfClosingPopup>((Shell?)null, PopupOptions.Empty, shellParameters, TestContext.Current.CancellationToken));
#pragma warning restore CS8625 // Cannot convert null literal to non-nullable reference type.
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowPopupAsyncT_UsingShell_ShouldThrowArgumentNullException_WhenShellIsNull()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		// Act // Assert
#pragma warning disable CS8625 // Cannot convert null literal to non-nullable reference type.
		await Assert.ThrowsAsync<ArgumentNullException>(() => popupService.ShowPopupAsync<ShortLivedSelfClosingPopup, object?>((Shell?)null, PopupOptions.Empty, shellParameters, TestContext.Current.CancellationToken));
#pragma warning restore CS8625 // Cannot convert null literal to non-nullable reference type.
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowPopupAsync_UsingShell_ShouldThrowOperationCanceledException_WhenTokenCanceled()
	{
		// Arrange
		var shell = new Shell();
		shell.Items.Add(new MockPage(new MockPageViewModel()));

		Assert.NotNull(Application.Current);
		Application.Current.Windows[0].Page = shell;

		var popupService = ServiceProvider.GetRequiredService<IPopupService>();
		using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		await cts.CancelAsync();

		// Act / Assert
		await Assert.ThrowsAsync<OperationCanceledException>(() => popupService.ShowPopupAsync<ShortLivedSelfClosingPopup>(shell, PopupOptions.Empty, shellParameters, cts.Token));
	}

	[Fact]
	public void Constructor_Default_ShouldResolvePopupsFromPlatformApplicationServices()
	{
		// Arrange
		var popupService = new PopupService();

		// Act
		popupService.ShowPopup<MockPopup>(navigation);

		// Assert
		Assert.IsType<PopupPage>(Assert.Single(navigation.ModalStack));
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ClosePopupAsync_UsingNavigation_ShouldThrowOperationCanceledException_WhenTokenIsCanceled()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();
		using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		await cancellationTokenSource.CancelAsync();

		// Act / Assert
		await Assert.ThrowsAsync<OperationCanceledException>(() => popupService.ClosePopupAsync(navigation, cancellationTokenSource.Token));
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ClosePopupAsyncT_UsingNavigation_ShouldThrowOperationCanceledException_WhenTokenIsCanceled()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();
		using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		await cancellationTokenSource.CancelAsync();

		// Act / Assert
		await Assert.ThrowsAsync<OperationCanceledException>(() => popupService.ClosePopupAsync(navigation, 2, cancellationTokenSource.Token));
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ClosePopupAsync_UsingPage_ShouldThrowOperationCanceledException_WhenTokenIsCanceled()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();
		using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		await cancellationTokenSource.CancelAsync();

		if (Application.Current?.Windows[0].Page is not Page page)
		{
			throw new InvalidOperationException("Page cannot be null");
		}

		// Act / Assert
		await Assert.ThrowsAsync<OperationCanceledException>(() => popupService.ClosePopupAsync(page, cancellationTokenSource.Token));
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ClosePopupAsync_UsingPage_ShouldThrowArgumentNullException_WhenPageIsNull()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		// Act // Assert
#pragma warning disable CS8625 // Cannot convert null literal to non-nullable reference type.
		await Assert.ThrowsAsync<ArgumentNullException>(() => popupService.ClosePopupAsync((Page?)null, TestContext.Current.CancellationToken));
#pragma warning restore CS8625 // Cannot convert null literal to non-nullable reference type.
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ClosePopupAsyncT_UsingPage_ShouldThrowArgumentNullException_WhenPageIsNull()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		// Act // Assert
#pragma warning disable CS8625 // Cannot convert null literal to non-nullable reference type.
		await Assert.ThrowsAsync<ArgumentNullException>(() => popupService.ClosePopupAsync((Page?)null, 2, TestContext.Current.CancellationToken));
#pragma warning restore CS8625 // Cannot convert null literal to non-nullable reference type.
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ClosePopupAsync_UsingNavigation_ShouldThrowArgumentNullException_WhenNavigationIsNull()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		// Act // Assert
#pragma warning disable CS8625 // Cannot convert null literal to non-nullable reference type.
		await Assert.ThrowsAsync<ArgumentNullException>(() => popupService.ClosePopupAsync((INavigation?)null, TestContext.Current.CancellationToken));
#pragma warning restore CS8625 // Cannot convert null literal to non-nullable reference type.
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ClosePopupAsyncT_UsingNavigation_ShouldThrowArgumentNullException_WhenNavigationIsNull()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		// Act // Assert
#pragma warning disable CS8625 // Cannot convert null literal to non-nullable reference type.
		await Assert.ThrowsAsync<ArgumentNullException>(() => popupService.ClosePopupAsync((INavigation?)null, 2, TestContext.Current.CancellationToken));
#pragma warning restore CS8625 // Cannot convert null literal to non-nullable reference type.
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowPopupAsync_ShouldThrowArgumentNullException_WhenViewModelIsNull()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		if (Application.Current?.Windows[0].Page is not Page page)
		{
			throw new InvalidOperationException("Page cannot be null");
		}

		// Act // Assert
		await Assert.ThrowsAsync<InvalidOperationException>(() => popupService.ShowPopupAsync<object>(page.Navigation, PopupOptions.Empty, TestContext.Current.CancellationToken));
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowPopupAsync_ShouldReturnDefaultResult_WhenPopupIsClosedWithoutResult()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();
		var mockPopup = ServiceProvider.GetRequiredService<ShortLivedSelfClosingPopup>();

		if (Application.Current?.Windows[0].Page is not Page page)
		{
			throw new InvalidOperationException("Page cannot be null");
		}

		// Act
		var result = await popupService.ShowPopupAsync<ShortLivedMockPageViewModel, object?>(page.Navigation, PopupOptions.Empty, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(mockPopup.Result, result.Result);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ClosePopupAsync_ShouldClosePopupUsingNavigationAndReturnResult()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();


		if (Application.Current?.Windows[0].Page is not Page page)
		{
			throw new InvalidOperationException("Page cannot be null");
		}

		// Act
		popupService.ShowPopup<MockPopup>(page.Navigation);

		// Assert
		var modalPage = Assert.Single(page.Navigation.ModalStack);
		Assert.IsType<PopupPage>(modalPage);

		// Act 
		var popupResult = await popupService.ClosePopupAsync(page.Navigation, TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(page.Navigation.ModalStack);
		Assert.False(popupResult.WasDismissedByTappingOutsideOfPopup);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ClosePopupAsync_ShouldClosePopupUsingPageAndReturnResult()
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();


		if (Application.Current?.Windows[0].Page is not Page page)
		{
			throw new InvalidOperationException("Page cannot be null");
		}

		// Act
		popupService.ShowPopup<MockPopup>(page);

		// Assert
		var modalPage = Assert.Single(page.Navigation.ModalStack);
		Assert.IsType<PopupPage>(modalPage);

		// Act 
		var popupResult = await popupService.ClosePopupAsync(page, TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(page.Navigation.ModalStack);
		Assert.False(popupResult.WasDismissedByTappingOutsideOfPopup);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ClosePopupAsyncT_ShouldClosePopupUsingNavigationAndReturnResult()
	{
		// Arrange
		const int expectedResult = 2;
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		if (Application.Current?.Windows[0].Page is not Page page)
		{
			throw new InvalidOperationException("Page cannot be null");
		}

		// Act
		popupService.ShowPopup<MockPopup>(page.Navigation);

		// Assert
		var modalPage = Assert.Single(page.Navigation.ModalStack);
		Assert.IsType<PopupPage>(modalPage);

		// Act 
		var popupResult = await popupService.ClosePopupAsync(page.Navigation, expectedResult, TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(page.Navigation.ModalStack);
		Assert.Equal(expectedResult, popupResult.Result);
		Assert.False(popupResult.WasDismissedByTappingOutsideOfPopup);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ClosePopupAsyncT_ShouldClosePopupUsingPageAndReturnResult()
	{
		// Arrange
		const int expectedResult = 2;
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		if (Application.Current?.Windows[0].Page is not Page page)
		{
			throw new InvalidOperationException("Page cannot be null");
		}

		// Act
		popupService.ShowPopup<MockPopup>(page);

		// Assert
		var modalPage = Assert.Single(page.Navigation.ModalStack);
		Assert.IsType<PopupPage>(modalPage);

		// Act 
		var popupResult = await popupService.ClosePopupAsync(page.Navigation, expectedResult, TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(page.Navigation.ModalStack);
		Assert.Equal(expectedResult, popupResult.Result);
		Assert.False(popupResult.WasDismissedByTappingOutsideOfPopup);
	}

	[Fact(Timeout = (int)TestDuration.Medium)]
	public async Task ShowPopup_WithRegisteredPopup_ShouldOnlyConstructViewModelOnce()
	{
		// Arrange
		SingleConstructionViewModel.ConstructorCallCount = 0;
		Assert.Equal(0, SingleConstructionViewModel.ConstructorCallCount);

		if (Application.Current?.Windows[0].Page is not Page page)
		{
			throw new InvalidOperationException("Page cannot be null");
		}

		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		// Act
		popupService.ShowPopup<SingleConstructionViewModel>(page.Navigation);

		// Assert
		Assert.Equal(1, SingleConstructionViewModel.ConstructorCallCount);

		var popupPage = (PopupPage)page.Navigation.ModalStack[0];
		var popup = (MockSelfClosingPopup)(popupPage.Content.PopupBorder.Content ?? throw new InvalidOperationException("Popup content cannot be null"));
		await popup.WaitUntilClosedAsync(TestContext.Current.CancellationToken);
	}

	[Fact]
	public async Task ShowPopupAsync_WithRegisteredPopup_ShouldOnlyConstructViewModelOnce()
	{
		// Arrange
		SingleConstructionViewModel.ConstructorCallCount = 0;
		Assert.Equal(0, SingleConstructionViewModel.ConstructorCallCount);

		if (Application.Current?.Windows[0].Page is not Page page)
		{
			throw new InvalidOperationException("Page cannot be null");
		}

		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		// Act
		await popupService.ShowPopupAsync<SingleConstructionViewModel>(page.Navigation, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(1, SingleConstructionViewModel.ConstructorCallCount);
	}

	public enum TryShowPopupMethod
	{
		Page,
		Navigation,
		Shell,
		PageWithResult,
		NavigationWithResult,
		ShellWithResult
	}

	public enum TryClosePopupMethod
	{
		Page,
		PageWithResult,
		Navigation,
		NavigationWithResult
	}

	public static TheoryData<TryShowPopupMethod> TryShowPopupMethods { get; } = [.. Enum.GetValues<TryShowPopupMethod>()];

	public static TheoryData<TryClosePopupMethod> TryClosePopupMethods { get; } = [.. Enum.GetValues<TryClosePopupMethod>()];

	[Theory(Timeout = (int)TestDuration.Short)]
	[MemberData(nameof(TryShowPopupMethods))]
	public async Task TryShowPopupAsync_ShouldReturnPopupResult_WhenPopupIsClosed(TryShowPopupMethod tryShowPopupMethod)
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();
		var (target, targetNavigation) = GetTarget(tryShowPopupMethod);
		var showPopupTask = TryShowPopupAsync<MockPopup>(tryShowPopupMethod, popupService, target, TestContext.Current.CancellationToken);
		var popupPage = Assert.IsType<PopupPage>(Assert.Single(targetNavigation.ModalStack));

		// Act
		await popupPage.CloseAsync(new PopupResult<string>("done", false), TestContext.Current.CancellationToken);
		var result = await showPopupTask;

		// Assert
		var popupResult = Assert.IsType<IPopupResult>(result.Value, exactMatch: false);
		Assert.False(popupResult.WasDismissedByTappingOutsideOfPopup);
		if (ReturnsResult(tryShowPopupMethod))
		{
			Assert.Equal("done", Assert.IsType<IPopupResult<string>>(result.Value, exactMatch: false).Result);
		}
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[MemberData(nameof(TryShowPopupMethods))]
	public async Task TryShowPopupAsync_ShouldReturnDismissedResult_WhenPopupIsDismissedByTappingOutsideOfPopup(TryShowPopupMethod tryShowPopupMethod)
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();
		var (target, targetNavigation) = GetTarget(tryShowPopupMethod);
		var showPopupTask = TryShowPopupAsync<MockPopup>(tryShowPopupMethod, popupService, target, TestContext.Current.CancellationToken);
		var popupPage = Assert.IsType<PopupPage>(Assert.Single(targetNavigation.ModalStack));

		// Act
		await popupPage.CloseAsync(new PopupResult(true), TestContext.Current.CancellationToken);
		var result = await showPopupTask;

		// Assert
		var popupResult = Assert.IsType<IPopupResult>(result.Value, exactMatch: false);
		Assert.True(popupResult.WasDismissedByTappingOutsideOfPopup);
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[MemberData(nameof(TryShowPopupMethods))]
	public async Task TryShowPopupAsync_ShouldReturnInvalidOperationException_WhenPopupTypeIsNotRegistered(TryShowPopupMethod tryShowPopupMethod)
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();
		var (target, targetNavigation) = GetTarget(tryShowPopupMethod);

		// Act
		var result = await TryShowPopupAsync<INotifyPropertyChanged>(tryShowPopupMethod, popupService, target, TestContext.Current.CancellationToken);

		// Assert
		Assert.IsType<InvalidOperationException>(result.Value);
		Assert.Empty(targetNavigation.ModalStack);
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[MemberData(nameof(TryShowPopupMethods))]
	public async Task TryShowPopupAsync_ShouldReturnOperationCanceledException_WhenTokenIsCanceledBeforeShowing(TryShowPopupMethod tryShowPopupMethod)
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();
		var (target, targetNavigation) = GetTarget(tryShowPopupMethod);
		using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		await cancellationTokenSource.CancelAsync();

		// Act
		var result = await TryShowPopupAsync<MockPopup>(tryShowPopupMethod, popupService, target, cancellationTokenSource.Token);

		// Assert
		Assert.IsType<OperationCanceledException>(result.Value, exactMatch: false);
		Assert.Empty(targetNavigation.ModalStack);
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[MemberData(nameof(TryShowPopupMethods))]
	public async Task TryShowPopupAsync_ShouldReturnOperationCanceledExceptionAndKeepPopupOpen_WhenTokenIsCanceledWhilePopupIsOpen(TryShowPopupMethod tryShowPopupMethod)
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();
		var (target, targetNavigation) = GetTarget(tryShowPopupMethod);
		using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		var showPopupTask = TryShowPopupAsync<MockPopup>(tryShowPopupMethod, popupService, target, cancellationTokenSource.Token);
		Assert.IsType<PopupPage>(Assert.Single(targetNavigation.ModalStack));
		Assert.False(showPopupTask.IsCompleted);

		// Act
		await cancellationTokenSource.CancelAsync();
		var result = await showPopupTask;

		// Assert
		Assert.IsType<OperationCanceledException>(result.Value, exactMatch: false);
		Assert.IsType<PopupPage>(Assert.Single(targetNavigation.ModalStack));

		var closeResult = await popupService.TryClosePopupAsync(targetNavigation, TestContext.Current.CancellationToken);
		Assert.IsType<IPopupResult>(closeResult.Value, exactMatch: false);
		Assert.Empty(targetNavigation.ModalStack);
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[MemberData(nameof(TryShowPopupMethods))]
	public void TryShowPopupAsync_ShouldThrowArgumentNullException_WhenPopupServiceIsNull(TryShowPopupMethod tryShowPopupMethod)
	{
		// Arrange
		var (target, _) = GetTarget(tryShowPopupMethod);

		// Act / Assert
		Assert.Throws<ArgumentNullException>(() =>
		{
			_ = TryShowPopupAsync<MockPopup>(tryShowPopupMethod, null!, target, TestContext.Current.CancellationToken);
		});
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[MemberData(nameof(TryShowPopupMethods))]
	public void TryShowPopupAsync_ShouldThrowArgumentNullException_WhenTargetIsNull(TryShowPopupMethod tryShowPopupMethod)
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		// Act / Assert
		Assert.Throws<ArgumentNullException>(() =>
		{
			_ = TryShowPopupAsync<MockPopup>(tryShowPopupMethod, popupService, null!, TestContext.Current.CancellationToken);
		});
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[MemberData(nameof(TryClosePopupMethods))]
	public async Task TryClosePopupAsync_ShouldReturnPopupResult_WhenPopupIsShown(TryClosePopupMethod tryClosePopupMethod)
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();
		var page = GetWindowPage();
		popupService.ShowPopup<MockPopup>(page);
		Assert.IsType<PopupPage>(Assert.Single(page.Navigation.ModalStack));

		// Act
		var result = await TryClosePopupAsync(tryClosePopupMethod, popupService, page, TestContext.Current.CancellationToken);

		// Assert
		var popupResult = Assert.IsType<IPopupResult>(result.Value, exactMatch: false);
		Assert.False(popupResult.WasDismissedByTappingOutsideOfPopup);
		Assert.Empty(page.Navigation.ModalStack);
		if (ClosesWithResult(tryClosePopupMethod))
		{
			Assert.Equal(closeResult, Assert.IsType<IPopupResult<string>>(result.Value, exactMatch: false).Result);
		}
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[MemberData(nameof(TryClosePopupMethods))]
	public async Task TryClosePopupAsync_ShouldReturnPopupNotFoundException_WhenNoPopupIsShown(TryClosePopupMethod tryClosePopupMethod)
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();
		var page = GetWindowPage();

		// Act
		var result = await TryClosePopupAsync(tryClosePopupMethod, popupService, page, TestContext.Current.CancellationToken);

		// Assert
		Assert.IsType<PopupNotFoundException>(result.Value);
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[MemberData(nameof(TryClosePopupMethods))]
	public async Task TryClosePopupAsync_ShouldReturnPopupBlockedException_WhenPopupIsBlocked(TryClosePopupMethod tryClosePopupMethod)
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();
		var page = GetWindowPage();
		popupService.ShowPopup<MockPopup>(page);
		await page.Navigation.PushModalAsync(new ContentPage());

		// Act
		var result = await TryClosePopupAsync(tryClosePopupMethod, popupService, page, TestContext.Current.CancellationToken);

		// Assert
		Assert.IsType<PopupBlockedException>(result.Value);
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[MemberData(nameof(TryClosePopupMethods))]
	public async Task TryClosePopupAsync_ShouldReturnOperationCanceledException_WhenTokenIsCanceled(TryClosePopupMethod tryClosePopupMethod)
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();
		var page = GetWindowPage();
		popupService.ShowPopup<MockPopup>(page);
		using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		await cancellationTokenSource.CancelAsync();

		// Act
		var result = await TryClosePopupAsync(tryClosePopupMethod, popupService, page, cancellationTokenSource.Token);

		// Assert
		Assert.IsType<OperationCanceledException>(result.Value, exactMatch: false);
		Assert.IsType<PopupPage>(Assert.Single(page.Navigation.ModalStack));
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[MemberData(nameof(TryClosePopupMethods))]
	public void TryClosePopupAsync_ShouldThrowArgumentNullException_WhenPopupServiceIsNull(TryClosePopupMethod tryClosePopupMethod)
	{
		// Arrange
		var page = GetWindowPage();

		// Act / Assert
		Assert.Throws<ArgumentNullException>(() =>
		{
			_ = TryClosePopupAsync(tryClosePopupMethod, null!, page, TestContext.Current.CancellationToken);
		});
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[MemberData(nameof(TryClosePopupMethods))]
	public void TryClosePopupAsync_ShouldThrowArgumentNullException_WhenPageOrNavigationIsNull(TryClosePopupMethod tryClosePopupMethod)
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		// Act / Assert
		Assert.Throws<ArgumentNullException>(() =>
		{
			_ = TryClosePopupAsync(tryClosePopupMethod, popupService, null!, TestContext.Current.CancellationToken);
		});
	}

	static bool ReturnsResult(TryShowPopupMethod tryShowPopupMethod) => tryShowPopupMethod is TryShowPopupMethod.PageWithResult or TryShowPopupMethod.NavigationWithResult or TryShowPopupMethod.ShellWithResult;

	static bool ClosesWithResult(TryClosePopupMethod tryClosePopupMethod) => tryClosePopupMethod is TryClosePopupMethod.PageWithResult or TryClosePopupMethod.NavigationWithResult;

	static Page GetWindowPage()
	{
		return Application.Current?.Windows[0].Page ?? throw new InvalidOperationException("Page cannot be null");
	}

	static Task<PopupResultOrException> TryShowPopupAsync<TPopup>(TryShowPopupMethod tryShowPopupMethod, IPopupService popupService, object target, CancellationToken cancellationToken) where TPopup : notnull
	{
		return tryShowPopupMethod switch
		{
			TryShowPopupMethod.Page => popupService.TryShowPopupAsync<TPopup>((Page)target, PopupOptions.Empty, cancellationToken),
			TryShowPopupMethod.Navigation => popupService.TryShowPopupAsync<TPopup>((INavigation)target, PopupOptions.Empty, cancellationToken),
			TryShowPopupMethod.Shell => popupService.TryShowPopupAsync<TPopup>((Shell)target, PopupOptions.Empty, null, cancellationToken),
			TryShowPopupMethod.PageWithResult => ConvertAsync(popupService.TryShowPopupAsync<TPopup, string>((Page)target, PopupOptions.Empty, cancellationToken)),
			TryShowPopupMethod.NavigationWithResult => ConvertAsync(popupService.TryShowPopupAsync<TPopup, string>((INavigation)target, PopupOptions.Empty, cancellationToken)),
			TryShowPopupMethod.ShellWithResult => ConvertAsync(popupService.TryShowPopupAsync<TPopup, string>((Shell)target, PopupOptions.Empty, null, cancellationToken)),
			_ => throw new NotSupportedException($"{tryShowPopupMethod} is not supported")
		};
	}

	static Task<PopupResultOrException> TryClosePopupAsync(TryClosePopupMethod tryClosePopupMethod, IPopupService popupService, Page page, CancellationToken cancellationToken)
	{
		return tryClosePopupMethod switch
		{
			TryClosePopupMethod.Page => popupService.TryClosePopupAsync(page, cancellationToken),
			TryClosePopupMethod.PageWithResult => ConvertAsync(popupService.TryClosePopupAsync(page, closeResult, cancellationToken)),
			TryClosePopupMethod.Navigation => popupService.TryClosePopupAsync(page?.Navigation!, cancellationToken),
			TryClosePopupMethod.NavigationWithResult => ConvertAsync(popupService.TryClosePopupAsync(page?.Navigation!, closeResult, cancellationToken)),
			_ => throw new NotSupportedException($"{tryClosePopupMethod} is not supported")
		};
	}

	static async Task<PopupResultOrException> ConvertAsync<T>(Task<PopupResultOrException<T>> resultOrExceptionTask)
	{
		return await resultOrExceptionTask;
	}

	(object Target, INavigation Navigation) GetTarget(TryShowPopupMethod tryShowPopupMethod)
	{
		if (tryShowPopupMethod is TryShowPopupMethod.Shell or TryShowPopupMethod.ShellWithResult)
		{
			var shell = new Shell();
			shell.Items.Add(new MockPage(new MockPageViewModel()));

			Assert.NotNull(Application.Current);
			Application.Current.Windows[0].Page = shell;
			return (shell, shell.Navigation);
		}

		var page = GetWindowPage();
		return tryShowPopupMethod is TryShowPopupMethod.Navigation or TryShowPopupMethod.NavigationWithResult ? (page.Navigation, page.Navigation) : (page, page.Navigation);
	}
}

sealed class GarbageCollectionHeavySelfClosingPopup(MockPageViewModel viewModel, object? result = null) : MockSelfClosingPopup(viewModel, TimeSpan.FromMilliseconds(500), result)
{
	protected override void HandlePopupOpened(object? sender, EventArgs e)
	{
		GC.Collect(); // Run Garbage Collection before closing the popup

		base.HandlePopupOpened(sender, e); // Closes the popup
	}

	protected override void HandlePopupClosed(object? sender, EventArgs e)
	{
		base.HandlePopupClosed(sender, e);

		GC.Collect(); // Run Garbage collection again after closing the Popup
	}
}

file class PopupViewModel : INotifyPropertyChanged
{
	public event PropertyChangedEventHandler? PropertyChanged;

	public Color? Color
	{
		get;
		set
		{
			if (!Equals(value, field))
			{
				field = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Color)));
			}
		}
	} = new();
}

sealed class LongLivedSelfClosingPopup(LongLivedMockPageViewModel viewModel) : MockSelfClosingPopup(viewModel, TimeSpan.FromMilliseconds(1500), "Long Lived");

sealed class ShortLivedSelfClosingPopup(ShortLivedMockPageViewModel viewModel) : MockSelfClosingPopup(viewModel, TimeSpan.FromMilliseconds(500), "Short Lived");

class MockSelfClosingPopup : Popup<object?>, IQueryAttributable, IDisposable
{
	readonly TaskCompletionSource popupClosedTCS = new(TaskCreationOptions.RunContinuationsAsynchronously);

	CancellationTokenSource? cancellationTokenSource;

	protected MockSelfClosingPopup(MockPageViewModel viewModel, TimeSpan displayDuration, object? result = null)
	{
		BackgroundColor = DefaultBackgroundColor;
		DisplayDuration = displayDuration;
		BindingContext = viewModel;
		Result = result;
		Opened += HandlePopupOpened;
		Closed += HandlePopupClosed;
	}

	~MockSelfClosingPopup()
	{
		Dispose(false);
	}

	public static Color DefaultBackgroundColor { get; } = Colors.White;

	public object? Result { get; }

	public TimeSpan DisplayDuration { get; }

	// A test that shows this popup without awaiting its result awaits this before it ends. If the popup closes itself during a later test, the Shell
	// navigation of that close resets the static routes .NET MAUI keeps for the later test's Shell, which then fails to navigate and crashes the test process.
	public Task WaitUntilClosedAsync(CancellationToken token) => popupClosedTCS.Task.WaitAsync(token);

	public void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}

	void IQueryAttributable.ApplyQueryAttributes(IDictionary<string, object> query)
	{
		BackgroundColor = (Color)query[nameof(BackgroundColor)];
	}

	protected virtual void HandlePopupClosed(object? sender, EventArgs e)
	{
		cancellationTokenSource?.Cancel();
	}

	protected virtual async void HandlePopupOpened(object? sender, EventArgs e)
	{
		if (cancellationTokenSource is not null)
		{
			await cancellationTokenSource.CancelAsync();
		}

		cancellationTokenSource = new CancellationTokenSource();

		Console.WriteLine($@"{DateTime.Now:O} HandlePopupOpened {BindingContext.GetType().Name}");

		await Task.Delay(DisplayDuration);

		if (cancellationTokenSource?.IsCancellationRequested is true)
		{
			return;
		}

		Console.WriteLine(
			$@"{DateTime.Now:O} Closing {BindingContext.GetType().Name} - {Application.Current?.Windows.FirstOrDefault()?.Page?.Navigation.ModalStack.Count}");

		await CloseAsync(Result, cancellationTokenSource?.Token ?? TestContext.Current.CancellationToken);

		Console.WriteLine(
			$@"{DateTime.Now:O} Closed {BindingContext.GetType().Name} - {Application.Current?.Windows.FirstOrDefault()?.Page?.Navigation.ModalStack.Count}");

		popupClosedTCS.SetResult();
	}

	protected virtual void Dispose(bool disposing)
	{
		if (disposing)
		{
			cancellationTokenSource?.Dispose();
		}
	}
}

sealed class MockPopup : Popup;

sealed class SingleConstructionViewModel : MockPageViewModel
{
	public SingleConstructionViewModel()
	{
		ConstructorCallCount++;
	}

	public static int ConstructorCallCount { get; set; }
}

sealed class SingleConstructionPopup : MockSelfClosingPopup
{
	public SingleConstructionPopup(SingleConstructionViewModel viewModel) : base(viewModel, TimeSpan.FromSeconds(2))
	{
		BindingContext = viewModel;
	}
}