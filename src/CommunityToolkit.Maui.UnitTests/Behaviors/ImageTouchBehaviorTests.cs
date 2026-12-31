using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.Core;
using Xunit;
using View = Microsoft.Maui.Controls.View;

namespace CommunityToolkit.Maui.UnitTests.Behaviors;

public class ImageTouchBehaviorTests() : BaseBehaviorTest<ImageTouchBehavior, VisualElement>(new ImageTouchBehavior(), new MockView())
{
	readonly ImageTouchBehavior imageTouchBehavior = new();

	[Fact]
	public void VerifyDefaults()
	{
		Assert.Null(imageTouchBehavior.DefaultImageSource);
		Assert.Null(imageTouchBehavior.HoveredImageSource);
		Assert.Null(imageTouchBehavior.PressedImageSource);

		Assert.Null(imageTouchBehavior.DefaultImageAspect);
		Assert.Null(imageTouchBehavior.HoveredImageAspect);
		Assert.Null(imageTouchBehavior.PressedImageAspect);

		Assert.Equal(ImageTouchBehaviorDefaults.ShouldSetImageOnAnimationEnd, imageTouchBehavior.ShouldSetImageOnAnimationEnd);
	}

	[Fact]
	public async Task StateUpdateOfAnElementThatIsNotAnImage_ThrowsInvalidOperationException()
	{
		// Arrange
		// A disabled behavior attaches without the state update that this test starts itself
		imageTouchBehavior.IsEnabled = false;
		AttachTouchBehaviorToVisualElement(new MockView());
		imageTouchBehavior.IsEnabled = true;
		var gestureManager = new GestureManager();

		// Act & Assert
		await Assert.ThrowsAsync<InvalidOperationException>(() => gestureManager.ChangeStateAsync(imageTouchBehavior, false, TestContext.Current.CancellationToken));
	}

	[Theory]
	[InlineData(typeof(Image))]
	[InlineData(typeof(ImageButton))]
	public async Task StateUpdateOfAnImage_DoesNotThrow(Type imageType)
	{
		// Arrange
		AttachTouchBehaviorToVisualElement((VisualElement)(Activator.CreateInstance(imageType) ?? throw new InvalidOperationException()));
		var gestureManager = new GestureManager();

		// Act
		var exception = await Record.ExceptionAsync(() => gestureManager.ChangeStateAsync(imageTouchBehavior, false, TestContext.Current.CancellationToken));

		// Assert
		Assert.Null(exception);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task VerifyPressedBackgroundImageChange()
	{
		var view = new Image();
		AttachTouchBehaviorToVisualElement(view);

		var normalImageSource = new FileImageSource();
		var pressedImageSource = new FileImageSource();

		imageTouchBehavior.DefaultImageSource = normalImageSource;
		imageTouchBehavior.PressedImageSource = pressedImageSource;

		await imageTouchBehavior.ForceUpdateState(TestContext.Current.CancellationToken, false);
		Assert.Equal(normalImageSource, view.Source);
		Assert.Same(normalImageSource, view.Source);

		imageTouchBehavior.HandleTouch(TouchStatus.Started);
		Assert.Equal(pressedImageSource, view.Source);
		Assert.Same(pressedImageSource, view.Source);

		imageTouchBehavior.HandleTouch(TouchStatus.Canceled);
		Assert.Equal(normalImageSource, view.Source);
		Assert.Same(normalImageSource, view.Source);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task VerifyPressedBackgroundImageAspectChange()
	{
		var view = new Image();
		AttachTouchBehaviorToVisualElement(view);

		var normalImageSource = new FileImageSource();
		imageTouchBehavior.DefaultImageSource = normalImageSource;
		imageTouchBehavior.DefaultImageAspect = Aspect.AspectFit;

		var pressedImageSource = new FileImageSource();
		imageTouchBehavior.PressedImageSource = pressedImageSource;
		imageTouchBehavior.PressedImageAspect = Aspect.AspectFill;

		Assert.Equal(Aspect.AspectFit, view.Aspect);

		await imageTouchBehavior.ForceUpdateState(TestContext.Current.CancellationToken, false);
		Assert.Equal(Aspect.AspectFit, view.Aspect);

		imageTouchBehavior.HandleTouch(TouchStatus.Started);
		Assert.Equal(Aspect.AspectFill, view.Aspect);

		imageTouchBehavior.HandleTouch(TouchStatus.Canceled);
		Assert.Equal(Aspect.AspectFit, view.Aspect);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task VerifyHoverBackgroundImageChange()
	{
		var view = new Image();
		AttachTouchBehaviorToVisualElement(view);

		var normalImageSource = new FileImageSource();
		var hoveredImageSource = new FileImageSource();

		imageTouchBehavior.DefaultImageSource = normalImageSource;
		imageTouchBehavior.HoveredImageSource = hoveredImageSource;

		await imageTouchBehavior.ForceUpdateState(TestContext.Current.CancellationToken, false);
		Assert.Same(normalImageSource, view.Source);
		Assert.Equal(normalImageSource, view.Source);

		imageTouchBehavior.HandleHover(HoverStatus.Entered);
		Assert.Same(hoveredImageSource, view.Source);
		Assert.Equal(hoveredImageSource, view.Source);

		imageTouchBehavior.HandleHover(HoverStatus.Exited);
		Assert.Same(normalImageSource, view.Source);
		Assert.Equal(normalImageSource, view.Source);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task VerifyHoverBackgroundImageAspectChange()
	{
		var view = new Image();
		AttachTouchBehaviorToVisualElement(view);

		var normalImageSource = new FileImageSource();
		imageTouchBehavior.DefaultImageSource = normalImageSource;
		imageTouchBehavior.DefaultImageAspect = Aspect.AspectFit;

		var hoverImageSource = new FileImageSource();
		imageTouchBehavior.HoveredImageSource = hoverImageSource;
		imageTouchBehavior.HoveredImageAspect = Aspect.AspectFill;

		await imageTouchBehavior.ForceUpdateState(TestContext.Current.CancellationToken, false);
		Assert.Equal(Aspect.AspectFit, view.Aspect);

		imageTouchBehavior.HandleHover(HoverStatus.Entered);
		Assert.Equal(Aspect.AspectFill, view.Aspect);

		imageTouchBehavior.HandleHover(HoverStatus.Exited);
		Assert.Equal(Aspect.AspectFit, view.Aspect);
	}

	[Fact]
	public void SetShouldSetImageOnAnimationEndTest()
	{
		const bool shouldSetImageOnAnimationEnd = true;
		var viewModel = new ImageTouchBehaviorViewModel();
		imageTouchBehavior.BindingContext = viewModel;

		imageTouchBehavior.SetBinding(ImageTouchBehavior.ShouldSetImageOnAnimationEndProperty, nameof(ImageTouchBehaviorViewModel.ShouldSetImageOnAnimationEnd), mode: BindingMode.TwoWay);

		imageTouchBehavior.ShouldSetImageOnAnimationEnd = shouldSetImageOnAnimationEnd;

		Assert.Equal(shouldSetImageOnAnimationEnd, viewModel.ShouldSetImageOnAnimationEnd);
	}

	[Fact]
	public void VerifyImageSourceStateMachineWhenImageSourceSetToNullWhilstActive()
	{
		var image = new Image();
		AttachTouchBehaviorToVisualElement(image);

		// Verify Default Source appears when Hover Active but not set
		imageTouchBehavior.HandleHover(HoverStatus.Entered);
		Assert.Equal(imageTouchBehavior.DefaultImageSource, image.Source);

		imageTouchBehavior.DefaultImageSource = ImageSource.FromUri(new Uri("https://www.google.com/images/branding/googlelogo/2x/googlelogo_dark_color_272x92dp.png"));
		Assert.Equal(imageTouchBehavior.DefaultImageSource, image.Source);

		imageTouchBehavior.DefaultImageSource = null;
		Assert.Equal(imageTouchBehavior.DefaultImageSource, image.Source);

		// Verify Pressed Source appears when Hover + Press simultaneously active
		imageTouchBehavior.HandleTouch(TouchStatus.Started);
		imageTouchBehavior.HandleHover(HoverStatus.Entered);
		Assert.Equal(imageTouchBehavior.PressedImageSource, image.Source);

		imageTouchBehavior.PressedImageSource = ImageSource.FromUri(new Uri("https://www.google.com/images/branding/googlelogo/2x/googlelogo_light_color_272x92dp.png"));
		Assert.Equal(imageTouchBehavior.PressedImageSource, image.Source);

		imageTouchBehavior.PressedImageSource = null;
		Assert.Equal(imageTouchBehavior.PressedImageSource, image.Source);

		// Verify Hovered Source appears when Hover active
		imageTouchBehavior.HandleTouch(TouchStatus.Completed);
		Assert.Equal(imageTouchBehavior.HoveredImageSource, image.Source);

		imageTouchBehavior.HoveredImageSource = ImageSource.FromUri(new Uri("https://www.google.com/images/branding/googlelogo/1x/googlelogo_dark_color_272x92dp.png"));
		Assert.Equal(imageTouchBehavior.HoveredImageSource, image.Source);

		imageTouchBehavior.HoveredImageSource = null;
		Assert.Equal(imageTouchBehavior.HoveredImageSource, image.Source);

		// Verify Default Source appears when neither active
		imageTouchBehavior.HandleHover(HoverStatus.Exited);
		Assert.Equal(imageTouchBehavior.DefaultImageSource, image.Source);

		imageTouchBehavior.DefaultImageSource = ImageSource.FromUri(new Uri("https://www.google.com/images/branding/googlelogo/1x/googlelogo_light_color_272x92dp.png"));
		Assert.Equal(imageTouchBehavior.DefaultImageSource, image.Source);

		imageTouchBehavior.DefaultImageSource = null;
		Assert.Equal(imageTouchBehavior.DefaultImageSource, image.Source);
	}

	[Fact]
	public void VerifyImageSourceStateMachine()
	{
		var image = new Image();
		AttachTouchBehaviorToVisualElement(image);

		imageTouchBehavior.DefaultImageSource = new UriImageSource
		{
			Uri = new Uri("https://www.google.com/images/branding/googlelogo/2x/googlelogo_light_color_272x92dp.png")
		};

		imageTouchBehavior.PressedImageSource = new UriImageSource
		{
			Uri = new Uri("https://www.google.com/images/branding/googlelogo/2x/googlelogo_dark_color_272x92dp.png")
		};

		// Verify Default Source appears when Hover Active but not set
		imageTouchBehavior.HandleHover(HoverStatus.Entered);
		Assert.Equal(imageTouchBehavior.DefaultImageSource, image.Source);

		imageTouchBehavior.HoveredImageSource = ImageSource.FromUri(new Uri("https://www.google.com/images/branding/googlelogo/1x/googlelogo_light_color_272x92dp.png"));

		// Verify Pressed Source appears when Hover + Press simultaneously active
		imageTouchBehavior.HandleTouch(TouchStatus.Started);
		imageTouchBehavior.HandleHover(HoverStatus.Entered);
		Assert.Equal(imageTouchBehavior.PressedImageSource, image.Source);

		// Verify Hovered Source appears when Hover active
		imageTouchBehavior.HandleTouch(TouchStatus.Completed);
		Assert.Equal(imageTouchBehavior.HoveredImageSource, image.Source);

		// Verify Default Source appears when neither active
		imageTouchBehavior.HandleHover(HoverStatus.Exited);
		Assert.Equal(imageTouchBehavior.DefaultImageSource, image.Source);

		imageTouchBehavior.DefaultImageSource = null;
		imageTouchBehavior.HoveredImageSource = null;
		imageTouchBehavior.PressedImageSource = null;

		// Verify Default Source appears when Hover Active but not set
		imageTouchBehavior.HandleHover(HoverStatus.Entered);
		Assert.Equal(imageTouchBehavior.DefaultImageSource, image.Source);

		imageTouchBehavior.HoveredImageSource = ImageSource.FromUri(new Uri("https://www.google.com/images/branding/googlelogo/2x/googlelogo_dark_color_272x92dp.png"));

		// Verify Pressed Source appears when Hover + Press simultaneously active
		imageTouchBehavior.HandleTouch(TouchStatus.Started);
		imageTouchBehavior.HandleHover(HoverStatus.Entered);
		Assert.Equal(imageTouchBehavior.PressedImageSource, image.Source);

		// Verify Hovered Source appears when Hover active
		imageTouchBehavior.HandleTouch(TouchStatus.Completed);
		Assert.Equal(imageTouchBehavior.HoveredImageSource, image.Source);

		// Verify Default Source appears when neither active
		imageTouchBehavior.HandleHover(HoverStatus.Exited);
		Assert.Equal(imageTouchBehavior.DefaultImageSource, image.Source);
	}

	[Fact]
	public void VerifyImageAspectStateMachine()
	{
		var image = new Image();
		AttachTouchBehaviorToVisualElement(image);

		imageTouchBehavior.DefaultImageAspect = Aspect.Center;
		imageTouchBehavior.PressedImageAspect = Aspect.Fill;

		// Verify Default Aspect appears when Hover Active but not set
		imageTouchBehavior.HandleHover(HoverStatus.Entered);
		Assert.Equal(imageTouchBehavior.DefaultImageAspect, image.Aspect);

		imageTouchBehavior.HoveredImageAspect = Aspect.AspectFit;

		// Verify Pressed Aspect appears when Hover + Press simultaneously active
		imageTouchBehavior.HandleTouch(TouchStatus.Started);
		imageTouchBehavior.HandleHover(HoverStatus.Entered);
		Assert.Equal(imageTouchBehavior.PressedImageAspect, image.Aspect);

		// Verify Hovered Aspect appears when Hover active
		imageTouchBehavior.HandleTouch(TouchStatus.Completed);
		Assert.Equal(imageTouchBehavior.HoveredImageAspect, image.Aspect);

		// Verify Default Aspect appears when neither active
		imageTouchBehavior.HandleHover(HoverStatus.Exited);
		Assert.Equal(imageTouchBehavior.DefaultImageAspect, image.Aspect);
	}

	// A binding that resolves later sets the image sources after the behavior is attached.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void VerifyImageSourcesSetAfterTheAttachShowTheSameAspectBeforeAndAfterATouch(bool isImageButton)
	{
		VisualElement view = isImageButton ? new ImageButton { Aspect = Aspect.Fill } : new Image { Aspect = Aspect.Fill };
		AttachTouchBehaviorToVisualElement(view);

		imageTouchBehavior.DefaultImageSource = new FileImageSource { File = "default.png" };
		imageTouchBehavior.PressedImageSource = new FileImageSource { File = "pressed.png" };

		Assert.Same(imageTouchBehavior.DefaultImageSource, GetSource(view));
		Assert.Equal(ImageTouchBehaviorDefaults.DefaultBackgroundImageAspect, GetAspect(view));

		imageTouchBehavior.HandleTouch(TouchStatus.Started);
		Assert.Same(imageTouchBehavior.PressedImageSource, GetSource(view));
		Assert.Equal(ImageTouchBehaviorDefaults.DefaultBackgroundImageAspect, GetAspect(view));

		imageTouchBehavior.HandleTouch(TouchStatus.Completed);
		Assert.Same(imageTouchBehavior.DefaultImageSource, GetSource(view));
		Assert.Equal(ImageTouchBehaviorDefaults.DefaultBackgroundImageAspect, GetAspect(view));

		static ImageSource? GetSource(VisualElement view) => view is ImageButton imageButton ? imageButton.Source : ((Image)view).Source;

		static Aspect GetAspect(VisualElement view) => view is ImageButton imageButton ? imageButton.Aspect : ((Image)view).Aspect;
	}

	protected override void Dispose(bool isDisposing)
	{
		base.Dispose(isDisposing);

		imageTouchBehavior.Dispose();

		Assert.Throws<ObjectDisposedException>(() => imageTouchBehavior.HandleTouch(TouchStatus.Canceled));
		Assert.Throws<ObjectDisposedException>(() => imageTouchBehavior.HandleHover(HoverStatus.Entered));
		Assert.Throws<ObjectDisposedException>(() => imageTouchBehavior.HandleUserInteraction(TouchInteractionStatus.Started));
	}

	void AttachTouchBehaviorToVisualElement(in VisualElement element)
	{
		element.Behaviors.Add(imageTouchBehavior);
		imageTouchBehavior.Element = element;
	}

	sealed class ImageTouchBehaviorViewModel
	{
		public bool ShouldSetImageOnAnimationEnd { get; set; }
	}
}