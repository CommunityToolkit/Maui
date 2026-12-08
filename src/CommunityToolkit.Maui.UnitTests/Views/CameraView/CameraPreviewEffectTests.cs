using System.Reflection;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.UnitTests.Mocks;
using CommunityToolkit.Maui.Views;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class CameraPreviewEffectTests : BaseViewTest
{
	[Fact]
	public void PreviewEffectDefaultsToNullAndRoundTrips()
	{
		var cameraView = new CameraView();
		var previewEffect = new TestPreviewEffect();

		Assert.Null(cameraView.PreviewEffect);

		cameraView.PreviewEffect = previewEffect;
		Assert.Same(previewEffect, cameraView.PreviewEffect);
		Assert.Same(previewEffect, cameraView.GetValue(CameraView.PreviewEffectProperty));
	}

	[Fact]
	public void PreviewEffectInheritsTheViewBindingContext()
	{
		var cameraView = new CameraView();
		var initialContext = new object();
		var nextContext = new object();
		var explicitContext = new object();
		var previewEffect = new TestPreviewEffect();
		cameraView.BindingContext = initialContext;
		cameraView.PreviewEffect = previewEffect;
		Assert.Same(initialContext, previewEffect.BindingContext);

		cameraView.BindingContext = nextContext;
		Assert.Same(nextContext, previewEffect.BindingContext);

		previewEffect.BindingContext = explicitContext;
		cameraView.BindingContext = initialContext;
		cameraView.PreviewEffect = null;
		Assert.Same(explicitContext, previewEffect.BindingContext);
	}

	[Fact]
	public void ReplacedPreviewEffectLosesTheInheritedBindingContext()
	{
		var cameraView = new CameraView { BindingContext = new object() };
		var first = new TestPreviewEffect();
		var second = new TestPreviewEffect();
		cameraView.PreviewEffect = first;
		Assert.NotNull(first.BindingContext);

		cameraView.PreviewEffect = second;

		Assert.Null(first.BindingContext);
		Assert.NotNull(second.BindingContext);
	}

	[Fact]
	public void InvalidatePreviewEffectWithoutASubscriberQueuesNothing()
	{
		var dispatchedActions = new Queue<Action>();
		DispatcherProvider.SetCurrent(new QueueingDispatcherProvider(dispatchedActions));
		var previewEffect = new TestPreviewEffect();

		previewEffect.Invalidate();

		Assert.Empty(dispatchedActions);
	}

	[Fact]
	public void InvalidatePreviewEffectOnTheMainThreadUpdatesBeforeItReturns()
	{
		var dispatchedActions = new Queue<Action>();
		DispatcherProvider.SetCurrent(new MainThreadQueueingDispatcherProvider(dispatchedActions));
		var previewEffect = new TestPreviewEffect();
		var updateCount = 0;
		previewEffect.PreviewEffectInvalidated += () => updateCount++;

		previewEffect.Invalidate();
		Assert.Equal(1, updateCount);

		previewEffect.Invalidate();
		Assert.Equal(2, updateCount);
		Assert.Empty(dispatchedActions);
	}

	[Fact]
	public void InvalidatePreviewEffectFromAnotherThreadQueuesOneUpdate()
	{
		var dispatchedActions = new Queue<Action>();
		DispatcherProvider.SetCurrent(new QueueingDispatcherProvider(dispatchedActions));
		var previewEffect = new TestPreviewEffect();
		var updateCount = 0;
		previewEffect.PreviewEffectInvalidated += () => updateCount++;

		previewEffect.Invalidate();
		previewEffect.Invalidate();
		Assert.Equal(0, updateCount);
		dispatchedActions.Dequeue().Invoke();

		Assert.Equal(1, updateCount);
		Assert.Empty(dispatchedActions);

		previewEffect.Invalidate();
		Assert.Single(dispatchedActions);
	}

	[Fact]
	public void SettingChangedDuringTheUpdateQueuesAnotherUpdate()
	{
		var dispatchedActions = new Queue<Action>();
		DispatcherProvider.SetCurrent(new QueueingDispatcherProvider(dispatchedActions));
		var previewEffect = new TestPreviewEffect();
		var updateCount = 0;
		previewEffect.PreviewEffectInvalidated += () =>
		{
			updateCount++;
			if (updateCount is 1)
			{
				previewEffect.Invalidate();
			}
		};

		previewEffect.Invalidate();
		dispatchedActions.Dequeue().Invoke();

		Assert.Equal(1, updateCount);
		dispatchedActions.Dequeue().Invoke();
		Assert.Equal(2, updateCount);
	}

	[Fact]
	public void UnsubscribedViewfinderGetsNoQueuedUpdate()
	{
		var dispatchedActions = new Queue<Action>();
		DispatcherProvider.SetCurrent(new QueueingDispatcherProvider(dispatchedActions));
		var previewEffect = new TestPreviewEffect();
		var updateCount = 0;
		void OnInvalidated() => updateCount++;
		previewEffect.PreviewEffectInvalidated += OnInvalidated;
		previewEffect.Invalidate();
		previewEffect.PreviewEffectInvalidated -= OnInvalidated;

		dispatchedActions.Dequeue().Invoke();

		Assert.Equal(0, updateCount);
	}

	[Fact]
	public void CameraPreviewEffectIsAnAbstractBindableObjectOutsideTheScenarios()
	{
		const BindingFlags instanceMembers = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

		Assert.True(typeof(CameraPreviewEffect).IsAbstract);
		Assert.True(typeof(BindableObject).IsAssignableFrom(typeof(CameraPreviewEffect)));
		Assert.False(typeof(CameraScenario).IsAssignableFrom(typeof(CameraPreviewEffect)));
		Assert.False(typeof(IDisposable).IsAssignableFrom(typeof(CameraPreviewEffect)));
		Assert.True(typeof(CameraPreviewEffect).GetMethod("InvalidatePreviewEffect", instanceMembers)?.IsFamily);
	}

	[Fact]
	public void PreviewEffectPropertyHasTheEffectType()
	{
		Assert.Equal(typeof(CameraPreviewEffect), CameraView.PreviewEffectProperty.ReturnType);
		Assert.Equal(typeof(CameraView), CameraView.PreviewEffectProperty.DeclaringType);
		Assert.Equal(typeof(CameraPreviewEffect), typeof(ICameraView).GetProperty(nameof(ICameraView.PreviewEffect))?.PropertyType);
	}

	[Fact]
	public void CameraPreviewEffectExceptionCarriesTheEffectAndCause()
	{
		var previewEffect = new TestPreviewEffect();
		var cause = new InvalidOperationException("cause");

		var exception = new CameraPreviewEffectException("failed", previewEffect, cause);

		Assert.IsType<CameraException>(exception, exactMatch: false);
		Assert.Equal("failed", exception.Message);
		Assert.Same(previewEffect, exception.PreviewEffect);
		Assert.Same(cause, exception.InnerException);
		Assert.Throws<ArgumentNullException>(() => new CameraPreviewEffectException("failed", null!, cause));
	}

	[Fact]
	public void ReportPreviewEffectFailureIsDispatchedAndDroppedAfterDisconnect()
	{
		var dispatchedActions = new Queue<Action>();
		DispatcherProvider.SetCurrent(new QueueingDispatcherProvider(dispatchedActions));
		var viewWithHandler = new CameraView();
		((Element)viewWithHandler).Handler = new MockCameraViewHandler();
		var failure = new CameraPreviewEffectException("failed", new TestPreviewEffect(), new InvalidOperationException("inner"));
		var raised = new List<Exception>();
		EventHandler<ErrorOccurredEventArgs> recordingHandler = (_, args) => raised.Add(args.Exception);
		viewWithHandler.ErrorOccurred += recordingHandler;

		((ICameraView)viewWithHandler).ReportPreviewEffectFailure(failure);
		Assert.Empty(raised);
		Assert.Single(dispatchedActions).Invoke();
		Assert.Same(failure, Assert.Single(raised));

		((ICameraView)viewWithHandler).ReportPreviewEffectFailure(failure);
		((Element)viewWithHandler).Handler = null;
		dispatchedActions.Dequeue().Invoke();

		Assert.Single(raised);
		GC.KeepAlive(recordingHandler);
	}

	[Fact]
	public void ReportPreviewEffectFailureOnTheMainThreadSurvivesAThrowingHandler()
	{
		var cameraView = new CameraView();
		var failure = new CameraPreviewEffectException("failed", new TestPreviewEffect(), null);
		var raised = new List<Exception>();
		EventHandler<ErrorOccurredEventArgs> recordingHandler = (_, args) => raised.Add(args.Exception);
		EventHandler<ErrorOccurredEventArgs> throwingHandler = (_, _) => throw new InvalidOperationException("The ErrorOccurred handler failed.");
		cameraView.ErrorOccurred += recordingHandler;
		cameraView.ErrorOccurred += throwingHandler;

		var exception = Record.Exception(() => ((ICameraView)cameraView).ReportPreviewEffectFailure(failure));

		Assert.Null(exception);
		Assert.Same(failure, Assert.Single(raised));
		GC.KeepAlive(recordingHandler);
		GC.KeepAlive(throwingHandler);
	}

	// IsDispatchRequired is false like on the main thread, but a dispatched action waits: unlike MockDispatcher, it shows whether the update ran inline
	sealed class MainThreadQueueingDispatcherProvider(Queue<Action> dispatchedActions) : IDispatcherProvider
	{
		readonly MainThreadQueueingDispatcher dispatcher = new(dispatchedActions);

		public IDispatcher? GetForCurrentThread() => dispatcher;
	}

	sealed class MainThreadQueueingDispatcher(Queue<Action> dispatchedActions) : IDispatcher
	{
		public bool IsDispatchRequired => false;

		public IDispatcherTimer CreateTimer() => throw new NotSupportedException();

		public bool Dispatch(Action action)
		{
			dispatchedActions.Enqueue(action);
			return true;
		}

		public bool DispatchDelayed(TimeSpan delay, Action action) => Dispatch(action);
	}

	sealed class MockCameraViewHandler() : Microsoft.Maui.Handlers.ViewHandler<IView, object>(new PropertyMapper<IView>())
	{
		protected override object CreatePlatformView() => new();
	}

	sealed class TestPreviewEffect : CameraPreviewEffect
	{
		public event Action? PreviewEffectInvalidated
		{
			add => base.PreviewEffectInvalidated += value;
			remove => base.PreviewEffectInvalidated -= value;
		}

		public void Invalidate() => InvalidatePreviewEffect();
	}
}
