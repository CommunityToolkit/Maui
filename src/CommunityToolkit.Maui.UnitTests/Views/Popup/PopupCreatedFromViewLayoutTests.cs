using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Handlers;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class PopupCreatedFromViewLayoutTests : BaseViewTest
{
	static readonly Size labelSize = new(100, 20);

	[Theory]
	[InlineData(0, 0, 130, 50, 30, 15)]
	[InlineData(10, 0, 120, 40, 30, 0)]
	[InlineData(0, 40, 130, 50, 40, 15)]
	[InlineData(10, 40, 120, 40, 40, 0)]
	public void PaddingAndMarginOfAView_AreAppliedOnce(double padding, double margin, double expectedWidth, double expectedHeight, double expectedPopupMargin, double expectedViewOffset)
	{
		// Arrange
		var view = new ContentView { Padding = padding, Margin = margin, Content = new Label() };
		var popupPage = new PopupPage(view, PopupOptions.Empty);

		// Act
		var popupSize = LayOutPopup(popupPage);

		// Assert
		Assert.Equal(new Size(expectedWidth, expectedHeight), popupSize);
		Assert.Equal(new Thickness(expectedPopupMargin), popupPage.Content.PopupBorder.Margin);
		Assert.Equal(new Point(expectedViewOffset, expectedViewOffset), view.Frame.Location);
		Assert.Equal(new Thickness(padding), view.Padding);
		Assert.Equal(new Thickness(margin), view.Margin);
	}

	[Fact]
	public void PaddingAndMarginThatDifferPerSide_AreAppliedOnce()
	{
		// Arrange
		var view = new ContentView { Padding = new Thickness(1, 2, 3, 4), Margin = new Thickness(5, 6, 7, 8), Content = new Label() };
		var popupPage = new PopupPage(view, PopupOptions.Empty);

		// Act
		var popupSize = LayOutPopup(popupPage);

		// Assert
		Assert.Equal(new Size(104, 26), popupSize);
		Assert.Equal(new Thickness(5, 6, 7, 8), popupPage.Content.PopupBorder.Margin);
		Assert.Equal(Point.Zero, view.Frame.Location);
	}

	[Theory]
	[InlineData(10, 0)]
	[InlineData(0, 40)]
	[InlineData(10, 40)]
	public void View_HasTheSizeAndMarginOfAPopupWithTheSameValues(double padding, double margin)
	{
		// Arrange
		var popup = new Popup { Content = new Label() };
		var view = new ContentView { Content = new Label() };

		if (padding > 0)
		{
			popup.Padding = view.Padding = padding;
		}

		if (margin > 0)
		{
			popup.Margin = view.Margin = margin;
		}

		var popupPage = new PopupPage(popup, PopupOptions.Empty);
		var viewPopupPage = new PopupPage<string>(view, PopupOptions.Empty);

		// Act
		var popupSize = LayOutPopup(popupPage);
		var viewPopupSize = LayOutPopup(viewPopupPage);

		// Assert
		Assert.Equal(popupSize, viewPopupSize);
		Assert.Equal(popupPage.Content.PopupBorder.Margin, viewPopupPage.Content.PopupBorder.Margin);
	}

	[Fact]
	public void PaddingAndMarginThatChangeWhileThePopupIsShown_AreAppliedOnce()
	{
		// Arrange
		var view = new ContentView { Content = new Label() };
		var popupPage = new PopupPage(view, PopupOptions.Empty);
		LayOutPopup(popupPage);

		// Act
		view.Padding = 10;
		view.Margin = 40;
		var popupSizeWithSpacing = LayOutPopup(popupPage);

		// Assert
		Assert.Equal(new Size(120, 40), popupSizeWithSpacing);
		Assert.Equal(new Thickness(40), popupPage.Content.PopupBorder.Margin);

		// Act
		view.Padding = 0;
		view.Margin = 0;
		var popupSizeWithoutSpacing = LayOutPopup(popupPage);

		// Assert
		Assert.Equal(new Size(130, 50), popupSizeWithoutSpacing);
		Assert.Equal(new Thickness(30), popupPage.Content.PopupBorder.Margin);
	}

	[Theory]
	[InlineData(0, 0, 108, 28, 72)]
	[InlineData(10, 0, 120, 40, 72)]
	[InlineData(0, 40, 108, 28, 40)]
	public void DefaultPopupSettings_ApplyOnlyToTheSpacingThatTheViewDoesNotSet(double padding, double margin, double expectedWidth, double expectedHeight, double expectedPopupMargin)
	{
		// Arrange
		MauiApp.CreateBuilder().UseMauiCommunityToolkit(options => options.SetPopupDefaults(new DefaultPopupSettings { Padding = 4, Margin = 72 }));
		var view = new ContentView { Padding = padding, Margin = margin, Content = new Label() };
		var popupPage = new PopupPage(view, PopupOptions.Empty);

		// Act
		var popupSize = LayOutPopup(popupPage);

		// Assert
		Assert.Equal(new Size(expectedWidth, expectedHeight), popupSize);
		Assert.Equal(new Thickness(expectedPopupMargin), popupPage.Content.PopupBorder.Margin);
	}

	[Fact]
	public void HiddenViewWithAMargin_LeavesOnlyThePaddingOfThePopup()
	{
		// Arrange
		var view = new ContentView { Margin = 40, IsVisible = false, Content = new Label() };
		var popupPage = new PopupPage(view, PopupOptions.Empty);

		// Act
		var popupSize = LayOutPopup(popupPage);

		// Assert
		Assert.Equal(new Size(30, 30), popupSize);
	}

	[Fact]
	public void ButtonWithoutPadding_GetsTheDefaultPaddingOfThePopup()
	{
		// Arrange
		var popupPage = new PopupPage(new Button(), PopupOptions.Empty);

		// Act
		var popupSize = LayOutPopup(popupPage);

		// Assert
		Assert.Equal(new Size(130, 50), popupSize);
	}

	[Fact]
	public void ButtonWithPadding_FillsThePopup()
	{
		// Arrange
		var button = new Button { Padding = 10 };
		var popupPage = new PopupPage(button, PopupOptions.Empty);

		// Act
		var popupSize = LayOutPopup(popupPage);

		// Assert
		Assert.Equal(popupSize, button.Frame.Size);
	}

	[Fact]
	public void MarginOfTheContentOfAPopup_StaysInsideThePopup()
	{
		// Arrange
		var popup = new Popup { Content = new Label { Margin = 40 } };
		var popupPage = new PopupPage(popup, PopupOptions.Empty);

		// Act
		var popupSize = LayOutPopup(popupPage);

		// Assert
		Assert.Equal(new Size(210, 130), popupSize);
		Assert.Equal(new Thickness(30), popupPage.Content.PopupBorder.Margin);
	}

	static Size LayOutPopup(PopupPage popupPage)
	{
		var popup = (Popup)(popupPage.Content.PopupBorder.Content ?? throw new InvalidOperationException("The PopupBorder has no Content"));

		foreach (var element in popup.GetVisualTreeDescendants().OfType<VisualElement>())
		{
			element.Handler ??= new LayoutViewHandler();
		}

		var popupSize = ((IContentView)popup).CrossPlatformMeasure(1000, 1000);
		((IContentView)popup).CrossPlatformArrange(new Rect(Point.Zero, popupSize));

		return popupSize;
	}

	// Lays out the content of a ContentView with .NET MAUI's cross-platform layout, and gives every other view the size of the label
	sealed class LayoutViewHandler() : ViewHandler<IView, object>(new PropertyMapper<IView>())
	{
		public override Size GetDesiredSize(double widthConstraint, double heightConstraint) => VirtualView is IContentView contentView
			? contentView.CrossPlatformMeasure(widthConstraint, heightConstraint)
			: labelSize;

		public override void PlatformArrange(Rect frame)
		{
		}

		protected override object CreatePlatformView() => new();
	}
}
