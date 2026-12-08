using System.Runtime.Versioning;
using Android.Graphics;
using Android.OS;
using Android.Views;
using AndroidX.Camera.View;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.ApplicationModel;
using Color = Android.Graphics.Color;
using Rect = Android.Graphics.Rect;

namespace CommunityToolkit.Maui.DeviceTests;

// The test class creates and reads RecordingPreviewEffect everywhere, and its tests skip below API 31 (or run on purpose to prove the report)
[SupportedOSPlatform("android31.0")]
public partial class CameraPreviewEffectTests
{
	async Task RunAsync(Func<EffectRun, Task> verifyEffect, Action<RecordingPreviewEffect>? configureEffect = null, Action<AnalyzingScenario>? configureScenario = null,
		bool withPreviewEffect = true, bool includeRecordAudio = false, bool allowsOlderAndroid = false)
	{
		Skip.If(!allowsOlderAndroid && !OperatingSystem.IsAndroidVersionAtLeast(31), "Preview effects need Android 12 (API 31) or later.");
		SetupBuilder();
		EnsureCameraPermissions(includeRecordAudio);

		// Android reruns the body in a new activity with a new view when it recreated the runner's activity, so every attempt gets its own reports.
		var reports = new EffectReports();
		await RunWithSessionAsync(async session =>
		{
			using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
			await CameraFrameAnalysisTests.RequireCameraAsync(session.Provider, timeout.Token);
			await session.ConnectAsync(timeout.Token).WaitAsync(timeout.Token);
			Assert.True(session.LoadedCount > 0, "The camera preview did not start.");
			await verifyEffect(new EffectRun(session.Manager, session.View, reports, timeout.Token) { PlatformView = session.PreviewView, Session = session });
		}, createView: () =>
		{
			reports = new EffectReports();
			var view = CreateViewWithEffect(configureEffect, configureScenario, withPreviewEffect);
			view.ErrorOccurred += reports.Record;
			return view;
		});
	}

	static CameraView CreateViewWithEffect(Action<RecordingPreviewEffect>? configureEffect, Action<AnalyzingScenario>? configureScenario, bool withPreviewEffect = true)
	{
		var scenario = new AnalyzingScenario();
		configureScenario?.Invoke(scenario);
		var view = new CameraView { Scenario = scenario };
		if (withPreviewEffect)
		{
			var effect = new RecordingPreviewEffect();
			configureEffect?.Invoke(effect);
			view.PreviewEffect = effect;
		}

		return view;
	}

	// No handler runs here, so the manager does what the handler's mapper does when the property changes
	static async Task SetPreviewEffectAsync(EffectRun run, CameraPreviewEffect? previewEffect) =>
		await InvokeOnMainThreadAsync(() =>
		{
			run.View.PreviewEffect = previewEffect;
			run.Manager.UpdatePreviewEffect();
		});

	// The effect keeps each pixel's alpha, so only real camera pixels turn magenta, and a SurfaceView's transparent hole stays unpainted.
	// A RenderEffect can only change a TextureView, which is why the viewfinder must have switched to one.
	static async Task AssertPreviewEffectIsRunningAsync(EffectRun run)
	{
		Assert.True(run.Effect.HookCallCount >= 1);
		var previewView = Assert.IsType<PreviewView>(run.PlatformView);
		await AssertViewfinderUsesATextureViewAsync(previewView);
		await AssertHelpers.AssertEventually(async () => await IsPreviewMagentaAsync(previewView), timeout: 10000, message: "The viewfinder never showed the magenta effect.");
	}

	static async Task AssertViewfinderUsesATextureViewAsync(PreviewView previewView)
	{
		await AssertHelpers.AssertEventually(async () => await GetViewfinderSurfaceCountsAsync(previewView) == (0, 1), timeout: 10000, message: "The viewfinder does not use exactly one TextureView and no SurfaceView.");
	}

	static Task<(int SurfaceViewCount, int TextureViewCount)> GetViewfinderSurfaceCountsAsync(PreviewView previewView) =>
		InvokeOnMainThreadAsync(() => (CountDescendants<SurfaceView>(previewView), CountDescendants<TextureView>(previewView)));

	static int CountDescendants<TView>(Android.Views.View view) where TView : Android.Views.View
	{
		var count = view is TView ? 1 : 0;
		if (view is ViewGroup group)
		{
			for (var index = 0; index < group.ChildCount; index++)
			{
				count += CountDescendants<TView>(group.GetChildAt(index) ?? throw new InvalidOperationException("No child view."));
			}
		}

		return count;
	}

	static async Task AssertInvalidationFromABackgroundThreadAsync(EffectRun run)
	{
		var effect = run.Effect;
		await WaitUntilAsync(() => effect.HookCallCount > 0, "The preview effect never ran.", TimeSpan.FromSeconds(10), run.Token);
		var callsBefore = effect.HookCallCount;

		await Task.Run(effect.Invalidate, run.Token);

		await WaitUntilAsync(() => effect.HookCallCount == callsBefore + 1, "The invalidation did not create the effect again exactly once.", TimeSpan.FromSeconds(10), run.Token);
	}

	static async Task<bool> IsPreviewMagentaAsync(PreviewView previewView)
	{
		var activity = Platform.CurrentActivity ?? throw new InvalidOperationException("No activity.");
		var area = await InvokeOnMainThreadAsync(() =>
		{
			var location = new int[2];
			previewView.GetLocationInWindow(location);
			return (Left: location[0], Top: location[1], previewView.Width, previewView.Height);
		});
		if (area.Width < 10 || area.Height < 10)
		{
			return false;
		}

		using var bitmap = Bitmap.CreateBitmap(area.Width, area.Height, Bitmap.Config.Argb8888 ?? throw new InvalidOperationException("No ARGB bitmap config."))
			?? throw new InvalidOperationException("No bitmap.");
		var copyFinished = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var listener = new PixelCopyListener(copyFinished);
		using var rectangle = new Rect(area.Left, area.Top, area.Left + area.Width, area.Top + area.Height);
		using var handler = new Handler(Looper.MainLooper ?? throw new InvalidOperationException("No main looper."));
		PixelCopy.Request(activity.Window ?? throw new InvalidOperationException("No window."), rectangle, bitmap, listener, handler);
		if (await copyFinished.Task.WaitAsync(TimeSpan.FromSeconds(5)) != (int)PixelCopyResult.Success)
		{
			return false;
		}

		for (var row = 1; row <= 5; row++)
		{
			for (var column = 1; column <= 5; column++)
			{
				var pixel = new Color(bitmap.GetPixel(area.Width * column / 6, area.Height * row / 6));
				if (Math.Abs(pixel.R - 255) > 8 || pixel.G > 8 || Math.Abs(pixel.B - 255) > 8)
				{
					return false;
				}
			}
		}

		return true;
	}

	sealed class PixelCopyListener(TaskCompletionSource<int> copyFinished) : Java.Lang.Object, PixelCopy.IOnPixelCopyFinishedListener
	{
		public void OnPixelCopyFinished(int copyResult) => copyFinished.TrySetResult(copyResult);
	}

	sealed partial class RecordingPreviewEffect
	{
		static readonly float[] magenta =
		[
			0, 0, 0, 0, 255,
			0, 0, 0, 0, 0,
			0, 0, 0, 0, 255,
			0, 0, 0, 1, 0
		];

		protected override RenderEffect? CreateRenderEffect()
		{
			RecordHookCall();
			using var filter = new ColorMatrixColorFilter(magenta);
			return RenderEffect.CreateColorFilterEffect(filter);
		}
	}
}