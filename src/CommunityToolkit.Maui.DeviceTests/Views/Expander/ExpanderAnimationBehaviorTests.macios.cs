#pragma warning disable CS0618 // ListView is obsolete, but Expander still supports it
using UIKit;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class ExpanderAnimationBehaviorTests
{
	// The view that .NET MAUI positions: the container when the handler has one, as for a view with a Shadow
	static UIView? FindOutermostPlatformView(IView view) => (view.Handler?.ContainerView ?? view.Handler?.PlatformView) as UIView;

	static UIView GetOutermostPlatformView(IView view) => FindOutermostPlatformView(view) ?? throw new InvalidOperationException($"{view.GetType().Name} has no platform view.");

	internal static bool IsPlatformViewVisible(IView view) => !GetOutermostPlatformView(view).Hidden;

	internal static Rect GetPlatformRect(IView view) => GetRectInWindow(GetOutermostPlatformView(view));

	// UIKit draws a subview only inside every ancestor that clips to its bounds
	static Rect? GetVisibleRect(IView view)
	{
		var platformView = GetOutermostPlatformView(view);

		if (platformView.Window is null || platformView.Hidden)
		{
			return null;
		}

		Rect? visibleRect = GetRectInWindow(platformView);

		for (var ancestor = platformView.Superview; ancestor is not null && visibleRect is Rect rect; ancestor = ancestor.Superview)
		{
			if (ancestor.ClipsToBounds)
			{
				var ancestorRect = GetRectInWindow(ancestor);
				visibleRect = rect.IntersectsWith(ancestorRect) ? rect.Intersect(ancestorRect) : null;
			}
		}

		return visibleRect;
	}

	static Rect? GetPlatformClip(IView view)
	{
		var platformView = GetOutermostPlatformView(view);
		return platformView.ClipsToBounds ? new Rect(0, 0, platformView.Bounds.Width, platformView.Bounds.Height) : null;
	}

	static bool IsDirectPlatformChild(IView child, IView parent) =>
		FindOutermostPlatformView(child) is UIView childView && FindOutermostPlatformView(parent) is UIView parentView && childView.Superview?.Equals(parentView) is true;

	static Rect GetRectInWindow(UIView platformView)
	{
		var rect = platformView.ConvertRectToView(platformView.Bounds, null);
		return new Rect(rect.X, rect.Y, rect.Width, rect.Height);
	}

	[Fact]
	public async Task TwoTapsMidRunInAListViewReloadTheTableOnceAfterTheLastTransition()
	{
		// Arrange
		SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<ListView, ExpanderTests.ReloadCountingListViewHandler>()));
		var rig = CreateRig(CreateExpander());
		var expander = rig.Expander;
		var listView = new ListView();

		await RunRigAsync(rig, async _ =>
		{
			var table = CreateHandler<ExpanderTests.ReloadCountingListViewHandler>(listView).PlatformView;

			// The Expander walks up its parents to the ListView that a row would sit in. The table here has no rows, so the Expander is hosted on screen and only its parent is the ListView
			expander.Parent = listView;

			using var sampler = new FractionSampler<int>(expander, () => table.ReloadCount);
			var reloadCountAtTheSecondTap = 0;
			var sampleCountBeforeTheSecondTap = 0;

			// Act
			var runTask = await StartTransitionAndActMidRunAsync(expander, () =>
			{
				reloadCountAtTheSecondTap = table.ReloadCount;
				sampleCountBeforeTheSecondTap = sampler.Samples.Count;

				// Act
				Tap(expander);

				// Assert
				AotSafeAssert.Equal(reloadCountAtTheSecondTap, table.ReloadCount);
			});
			await runTask.WaitAsync(waitTimeout);

			// Assert
			// A table reloaded mid-run sizes the row at a height the Expander is about to leave
			var samplesOfTheLastTransition = sampler.Samples.Skip(sampleCountBeforeTheSecondTap).Where(static sample => sample.IsInTransition).ToList();
			AotSafeAssert.NotEmpty(samplesOfTheLastTransition);

			foreach (var sample in samplesOfTheLastTransition)
			{
				Assert.False(sample.Value > reloadCountAtTheSecondTap, $"The table was reloaded {sample.Value - reloadCountAtTheSecondTap} times while the last transition still ran, at a shown fraction of {sample.Fraction}.");
			}

			await AssertionExtensions.AssertEventually(() => table.ReloadCount == reloadCountAtTheSecondTap + 1, timeout: layoutTimeout, message: $"The table was reloaded {table.ReloadCount - reloadCountAtTheSecondTap} times after the last transition instead of once.");

			// Act
			await WaitForTickerFramesAsync(GetGrid(expander));

			// Assert
			AotSafeAssert.Equal(reloadCountAtTheSecondTap + 1, table.ReloadCount);
		});
	}
}