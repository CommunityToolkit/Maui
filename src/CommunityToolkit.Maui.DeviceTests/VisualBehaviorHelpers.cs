using System.Diagnostics;
using Xunit.Sdk;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
#if IOS || MACCATALYST
using System.Runtime.ExceptionServices;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CoreGraphics;
using UIKit;
using PlatformView = UIKit.UIView;
#elif ANDROID
using Microsoft.Maui.Platform;
using ABitmap = Android.Graphics.Bitmap;
using ACanvas = Android.Graphics.Canvas;
using PlatformView = Android.Views.View;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.FrameworkElement;
#endif

namespace CommunityToolkit.Maui.DeviceTests;

// At the app root because tests of several folders use these helpers.
static class VisualBehaviorHelpers
{
	// The pixels are polled because an image loads asynchronously.
	public static Task WaitForPixelsAsync(PlatformView platformView, IMauiContext mauiContext, Color expected, params Color[] unexpected) =>
		AssertEventually(() => ShowsAsync(platformView, mauiContext, expected, unexpected), timeout: 3000, message: $"The rendered view does not show {expected}{(unexpected.Length is 0 ? string.Empty : $" without {string.Join(", ", unexpected)}")}.");

	public static Task WaitForImageAsync(PlatformView platformView, IMauiContext mauiContext, Func<ViewImage, bool> isExpected, string message) =>
		AssertEventually(async () => isExpected(await GetImageAsync(platformView, mauiContext)), timeout: 5000, message: message);

#if ANDROID
	// ToBitmap waits for a layout pass that never comes for a view that is already laid out: it always costs one second.
	// The view is hosted in the window and laid out, so draw it directly, and read all its pixels at once (a view can be
	// as large as the screen, and one JNI call per pixel takes seconds).
	public static Task<ViewImage> GetImageAsync(PlatformView platformView, IMauiContext mauiContext)
	{
		_ = mauiContext;

		if (platformView.Width <= 0 || platformView.Height <= 0)
		{
			return Task.FromResult(new ViewImage(0, 0, [], 0));
		}

		using var bitmap = ABitmap.CreateBitmap(platformView.Width, platformView.Height, ABitmap.Config.Argb8888!)!;
		using (var canvas = new ACanvas(bitmap))
		{
			platformView.Draw(canvas);
		}

		var pixels = new int[bitmap.Width * bitmap.Height];
		bitmap.GetPixels(pixels, 0, bitmap.Width, 0, 0, bitmap.Width, bitmap.Height);

		return Task.FromResult(new ViewImage(bitmap.Width, bitmap.Height, pixels, platformView.Context.FromPixels(platformView.Height)));
	}

	static async Task<bool> ShowsAsync(PlatformView platformView, IMauiContext mauiContext, Color expected, Color[] unexpected)
	{
		var image = await GetImageAsync(platformView, mauiContext);

		return image.Contains(expected) && unexpected.All(color => !image.Contains(color));
	}
#else
#if IOS || MACCATALYST
	// ToBitmap renders the layer, and iOS 26 leaves a slider's glass thumb out of that picture
	public static Task<ViewImage> GetImageAsync(PlatformView platformView, IMauiContext mauiContext)
	{
		_ = mauiContext;

		if (platformView.Bounds.IsEmpty)
		{
			return Task.FromResult(new ViewImage(0, 0, [], 0));
		}

		// The default range on a wide-color screen changes pure colors on Mac Catalyst: 255 reads as 249
		using var format = new UIGraphicsImageRendererFormat { PreferredRange = UIGraphicsImageRendererFormatRange.Standard };
		using var renderer = new UIGraphicsImageRenderer(platformView.Bounds.Size, format);
		using var bitmap = renderer.CreateImage(_ => platformView.DrawViewHierarchy(platformView.Bounds, true));
		if (bitmap.CGImage is not CGImage cgImage)
		{
			return Task.FromResult(new ViewImage(0, 0, [], 0));
		}

		var width = (int)cgImage.Width;
		var height = (int)cgImage.Height;
		var bytes = new byte[width * height * 4];
		using var colorSpace = CGColorSpace.CreateDeviceRGB();
		using var context = new CGBitmapContext(bytes, width, height, 8, width * 4, colorSpace, CGBitmapFlags.ByteOrder32Big | CGBitmapFlags.PremultipliedLast);
		context.DrawImage(new CGRect(0, 0, width, height), cgImage);

		var pixels = new int[width * height];
		for (var i = 0; i < pixels.Length; i++)
		{
			pixels[i] = (bytes[i * 4 + 3] << 24) | (bytes[i * 4] << 16) | (bytes[i * 4 + 1] << 8) | bytes[i * 4 + 2];
		}

		return Task.FromResult(new ViewImage(width, height, pixels, platformView.Bounds.Height));
	}
#else
	public static async Task<ViewImage> GetImageAsync(PlatformView platformView, IMauiContext mauiContext)
	{
		using var bitmap = await platformView.ToBitmap(mauiContext);
		var pixels = bitmap.GetPixelColors().Select(static color => (color.A << 24) | (color.R << 16) | (color.G << 8) | color.B).ToArray();

		return new ViewImage((int)bitmap.SizeInPixels.Width, (int)bitmap.SizeInPixels.Height, pixels, platformView.ActualHeight);
	}
#endif

	static async Task<bool> ShowsAsync(PlatformView platformView, IMauiContext mauiContext, Color expected, Color[] unexpected)
	{
		try
		{
			var bitmap = await platformView.ToBitmap(mauiContext);
			await bitmap.AssertContainsColor(expected);

			foreach (var color in unexpected)
			{
				await bitmap.AssertDoesNotContainColor(color);
			}

			return true;
		}
		catch (XunitException)
		{
			return false;
		}
	}
#endif

	// Only for "nothing happens" assertions, which have no event to wait for: every positive wait uses AssertEventually.
	public static async Task AssertStaysFalseAsync(Func<bool> condition, string message, int windowMilliseconds = 300, int intervalMilliseconds = 25)
	{
		for (var elapsed = 0; elapsed <= windowMilliseconds; elapsed += intervalMilliseconds)
		{
			if (condition())
			{
				throw new XunitException(message);
			}

			await Task.Delay(intervalMilliseconds);
		}
	}

	// A forced collection frees what nothing holds at once; the timeout (for all rounds, and on Apple for one parked pass) only keeps a busy
	// machine from turning into a failure. What something holds stays alive whatever the time, so the wait hides no leak.
	static readonly TimeSpan collectionTimeout = TimeSpan.FromSeconds(15);

	// AssertionExtensions.WaitForGC, hardened against two things that are no leak:
	// - The Mono runtime of Android, iOS and Mac Catalyst scans the stacks of its threads conservatively, and the stack of the collecting thread
	//   includes the frames of the collector itself. On iOS the whole test runs on the main thread, which hosts the views and then runs the
	//   collections, so a stale slot left there by the code that touched a view can keep that one object alive (seen once: the Image survived 40
	//   collections, its behavior and its native view did not). So every round overwrites the unused stack of the main thread first
	//   (AssertionExtensions.ClearMainThreadStackAsync) and collects on a thread of its own, whose stack has never held a view.
	// - On Android the managed peer of a native view lives until the Java side was collected too, which takes a moment. The rounds go on for
	//   collectionTimeout, and AssertionExtensions.WaitForGC then decides and names what is still alive.
	public static async Task WaitForGCAsync(params WeakReference[] references)
	{
		Assert.NotEmpty(references);

#if ANDROID
		for (var i = 0; i < 3; i++)
		{
			Java.Lang.Runtime.GetRuntime()?.Gc();
			await AssertionExtensions.Collect();
		}
#endif
		var stopwatch = Stopwatch.StartNew();

		do
		{
			await AssertionExtensions.ClearMainThreadStackAsync();
			await CollectOnNewThreadAsync();

			if (references.All(static reference => !reference.IsAlive))
			{
				return;
			}

			await Task.Delay(50);
		}
		while (stopwatch.Elapsed < collectionTimeout);

		await AssertionExtensions.WaitForGC(references);
	}

#if IOS || MACCATALYST
	// BaseWrapper finalizers release UIKit objects off the main thread (NSRangeException in detach; dotnet/macios#27420), so the main thread
	// waits until that is fixed; the final WaitForPendingFinalizers keeps the last collection's finalizers inside that window.
	static Task CollectOnNewThreadAsync() => TestDispatcher.Current.DispatchAsync(() =>
	{
		ExceptionDispatchInfo? failure = null;

		var thread = new Thread(() =>
		{
			try
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect(2, GCCollectionMode.Forced, true);
				GC.WaitForPendingFinalizers();
				GC.Collect(2, GCCollectionMode.Forced, true);
				GC.WaitForPendingFinalizers();
			}
			catch (Exception ex)
			{
				failure = ExceptionDispatchInfo.Capture(ex);
			}
		})
		{
			IsBackground = true,
			Name = nameof(CollectOnNewThreadAsync)
		};

		AssertionExtensions.ClearStack();
		thread.Start();

		if (!thread.Join(collectionTimeout))
		{
			throw new TimeoutException($"The forced collection did not finish within {collectionTimeout}.");
		}

		failure?.Throw();
	});
#else
	// The collections of AssertionExtensions.Collect, on a thread that has run nothing else.
	static Task CollectOnNewThreadAsync()
	{
		var collected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		var thread = new Thread(() =>
		{
			try
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect(2, GCCollectionMode.Forced, true);
				GC.WaitForPendingFinalizers();
				GC.Collect(2, GCCollectionMode.Forced, true);
				collected.SetResult();
			}
			catch (Exception ex)
			{
				collected.SetException(ex);
			}
		})
		{
			IsBackground = true,
			Name = nameof(CollectOnNewThreadAsync)
		};
		thread.Start();

		return collected.Task;
	}
#endif
}