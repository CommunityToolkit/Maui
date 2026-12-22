using CommunityToolkit.Maui.DeviceTests.Runners;
using CoreGraphics;
using Microsoft.Maui.Handlers;

namespace CommunityToolkit.Maui.DeviceTests;

public abstract partial class MauiWindowHostTestBase
{
	protected readonly record struct RunnerWindowGeometry(CGRect Frame, CGSize MinimumSize, CGSize MaximumSize)
	{
		public static RunnerWindowGeometry Capture()
		{
			var restrictions = RunnerScene.SizeRestrictions ?? throw new InvalidOperationException("The scene of the runner has no size restrictions.");
			return new(TestWindow.PlatformWindow.Frame, restrictions.MinimumSize, restrictions.MaximumSize);
		}

		// Mac Catalyst sets the scene's default minimum size (668x414 in CI) a while after launch, so it can first appear during a test.
		// The window handler's leak only ever writes the test window's minimum, (0, 0), so a minimum appearing where there was none is that default.
		public bool IsUnchangedIn(RunnerWindowGeometry later) =>
			Frame == later.Frame
			&& MaximumSize == later.MaximumSize
			&& (MinimumSize == later.MinimumSize || MinimumSize == CGSize.Empty);

		// The first minimum that appears becomes the one to compare with, so that a later change of it doesn't go unnoticed
		public RunnerWindowGeometry WithFirstMinimumSizeFrom(RunnerWindowGeometry later) =>
			MinimumSize == CGSize.Empty ? this with { MinimumSize = later.MinimumSize } : this;

		public override string ToString() => $"frame {Frame}, minimum size {MinimumSize}, maximum size {MaximumSize}";
	}

	sealed class GuestWindowHandler : WindowHandler
	{
		static readonly IPropertyMapper<IWindow, IWindowHandler> guestMapper = new PropertyMapper<IWindow, IWindowHandler>(Mapper)
		{
			[nameof(IWindow.X)] = static (_, _) => { },
			[nameof(IWindow.Y)] = static (_, _) => { },
			[nameof(IWindow.Width)] = static (_, _) => { },
			[nameof(IWindow.Height)] = static (_, _) => { },
			[nameof(IWindow.MinimumWidth)] = static (_, _) => { },
			[nameof(IWindow.MinimumHeight)] = static (_, _) => { },
			[nameof(IWindow.MaximumWidth)] = static (_, _) => { },
			[nameof(IWindow.MaximumHeight)] = static (_, _) => { }
		};

		public GuestWindowHandler(IMauiContext windowContext)
			: base(guestMapper)
		{
			SetMauiContext(windowContext);
		}
	}
}