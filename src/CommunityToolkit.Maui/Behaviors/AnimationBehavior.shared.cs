using System.ComponentModel;
using System.Diagnostics;
using CommunityToolkit.Maui.Animations;
using ToolkitDispatcherExtensions = CommunityToolkit.Maui.Core.Extensions.DispatcherExtensions;

namespace CommunityToolkit.Maui.Behaviors;

/// <summary>
/// The <see cref="AnimationBehavior"/> is a behavior that shows an animation on any <see cref="VisualElement"/> when the <see cref="AnimateCommand"/> is called.
/// </summary>
/// <remarks>
/// Before each trigger starts <see cref="AnimationType"/>, it stops the view's running .NET MAUI ...ToAsync animations, such as your FadeToAsync or TranslateToAsync, which stay where they were stopped.
/// It also stops a running <see cref="FadeAnimation"/>, <see cref="ScaleAnimation"/>, <see cref="RotateAnimation"/>, <see cref="FlipHorizontalAnimation"/> or <see cref="FlipVerticalAnimation"/>, which returns the view to its original value on the next turn of the UI thread, unless the new animation animates the same property.
/// It also stops a running <see cref="BounceAnimation"/>, <see cref="HeartbeatAnimation"/>, <see cref="RubberBandAnimation"/>, <see cref="ShakeAnimation"/>, <see cref="SwingAnimation"/>, <see cref="TadaAnimation"/> or <see cref="WobbleAnimation"/>, which returns the view to its original values at once.
/// <see cref="Microsoft.Maui.Controls.ViewExtensions.CancelAnimations(VisualElement)"/> does not stop these seven, but the trigger does.
/// Other animations, such as the Toolkit's BackgroundColorTo, keep running.
/// Besides <see cref="AnimateCommand"/>, a tap or click on the view starts the animation when <see cref="AnimateOnTap"/> is <see langword="true"/>, and so does the event that <see cref="EventToCommandBehavior.EventName"/> names.
/// The behavior catches an exception that the animation throws, and logs it to <see cref="System.Diagnostics.Trace"/>, only after you call <see cref="Options.SetShouldSuppressExceptionsInAnimations(bool)"/> with <see langword="true"/>.
/// </remarks>
public partial class AnimationBehavior : EventToCommandBehavior
{
	const string animateCommandSetterWarning =
		"""
		Do not use this setter, it only exists to enable XAML Hot reload support in your IDE.

		Instead, apps should provide a value for this OneWayToSource property by creating a binding, in XAML or C#. If done via C# use code like this:

		behavior.SetBinding(AnimationBehavior.AnimateCommandProperty, nameof(ViewModel.TriggerAnimationCommand));
		""";

	TapGestureRecognizer? tapGestureRecognizer;

	/// <summary>
	/// Gets the Command that allows the triggering of the animation.
	///
	/// NOTE: Apps should not directly set this property, treating it as read only. The setter is only public because
	/// that's currently needed to make XAML Hot Reload work. Instead, apps should provide a value for this OneWayToSource
	/// property by creating a binding, in XAML or C#. If done via C# use code like this:
	/// <c>behavior.SetBinding(AnimationBehavior.AnimateCommandProperty, nameof(ViewModel.TriggerAnimationCommand));</c>
	/// </summary>
	/// <remarks>
	/// <see cref="AnimateCommand"/> has a <see cref="Type"/> of Command&lt;CancellationToken&gt; which requires a <see cref="CancellationToken"/> as a CommandParameter. See <see cref="Command{CancellationToken}"/> and <see cref="System.Windows.Input.ICommand.Execute(object)"/> for more information on passing a <see cref="CancellationToken"/> into <see cref="Command{T}"/> as a CommandParameter.
	/// Cancelling that token stops the animation, which returns the view to its original values, and the command then ends without an exception.
	/// You can execute it from any thread: the behavior stops the view's running animations and starts the new one on the view's dispatcher, so a custom animation's <see cref="BaseAnimation{TAnimatable}.Animate"/> runs there too.
	/// It reads <see cref="AnimationType"/> only when that start runs, and does nothing if the behavior was detached, or attached to another view, by then.
	/// Executing it with a token that is already cancelled still stops the view's running animations, but starts no new one.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.OneWayToSource, PropertyChangingMethodName = nameof(OnAnimateCommandChanging), DefaultValueCreatorMethodName = nameof(CreateAnimateCommand))]
	public partial Command<CancellationToken> AnimateCommand
	{
		get;
		[Obsolete(animateCommandSetterWarning), EditorBrowsable(EditorBrowsableState.Never)]
		set;
	}

	/// <summary>
	/// The type of animation to perform.
	/// </summary>
	/// <remarks>
	/// Required: while it is <see langword="null"/>, triggering the behavior shows no animation.
	/// Use one of the Toolkit's animations, such as <see cref="FadeAnimation"/>, or your own class that derives from <see cref="BaseAnimation"/>.
	/// </remarks>
	[BindableProperty]
	public partial BaseAnimation? AnimationType { get; set; }

	/// <summary>
	/// Whether a TapGestureRecognizer is added to the control or not
	/// </summary>
	/// <remarks>
	/// When <see langword="true"/>, a tap or click on the view starts <see cref="AnimationType"/>, and once the animation ends, the behavior executes <see cref="EventToCommandBehavior.Command"/>.
	/// </remarks>
	[BindableProperty(PropertyChangedMethodName = nameof(OnAnimateOnTapPropertyChanged))]
	public partial bool AnimateOnTap { get; set; }

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="bindable"/> is <see langword="null"/>.</exception>
	protected override void OnAttachedTo(VisualElement bindable)
	{
		ArgumentNullException.ThrowIfNull(bindable);

		base.OnAttachedTo(bindable);

		if (AnimateOnTap)
		{
			AddTapGestureRecognizer();
		}
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="bindable"/> is <see langword="null"/>.</exception>
	protected override void OnDetachingFrom(VisualElement bindable)
	{
		ArgumentNullException.ThrowIfNull(bindable);

		if (tapGestureRecognizer is not null)
		{
			tapGestureRecognizer.Tapped -= OnTriggerHandled;
			tapGestureRecognizer = null;
		}

		base.OnDetachingFrom(bindable);
	}

	/// <inheritdoc/>
	protected override async void OnTriggerHandled(object? sender = null, object? eventArgs = null)
	{
		await OnAnimate(CancellationToken.None);

		base.OnTriggerHandled(sender, eventArgs);
	}

	static void OnAnimateOnTapPropertyChanged(BindableObject bindable, object oldValue, object newValue)
	{
		if (bindable is not AnimationBehavior behavior)
		{
			return;
		}

		if ((bool)newValue)
		{
			behavior.AddTapGestureRecognizer();
		}
		else
		{
			behavior.RemoveTapGestureRecognizer();
		}
	}

	static Command<CancellationToken> CreateAnimateCommand(BindableObject bindable)
	{
		var animationBehavior = (AnimationBehavior)bindable;
		return new Command<CancellationToken>(async token => await animationBehavior.OnAnimate(token).ConfigureAwait(false));
	}

	static void OnAnimateCommandChanging(BindableObject bindable, object oldValue, object newValue)
	{
		if (newValue is not Command<CancellationToken>)
		{
			var animationBehavior = (AnimationBehavior)bindable;
			throw new InvalidOperationException($"{nameof(AnimateCommand)} must of Type {animationBehavior.AnimateCommand.GetType().FullName}");
		}
	}

	static Task StopRunningAnimationsAndAnimate(VisualElement view, BaseAnimation animationType, CancellationToken token)
	{
		// A stopped run returns to rest only after both aborts returned, so MAUI's abort loop cannot end an animation that the return to rest starts
		AnimatedWriteScope.Run(() =>
		{
			view.CancelAnimations();

			// CancelAnimations stops only .NET MAUI's own animations; a running keyframe animation would keep moving the view this animation starts from
			view.AbortAnimation(KeyframeAnimationExtensions.AnimationHandle);
		});

		token.ThrowIfCancellationRequested();
		return animationType.Animate(view, token);
	}

	void AddTapGestureRecognizer()
	{
		if (View is not IGestureRecognizers gestureRecognizers)
		{
			return;
		}

		tapGestureRecognizer = new TapGestureRecognizer();
		tapGestureRecognizer.Tapped += OnTriggerHandled;
		gestureRecognizers.GestureRecognizers.Add(tapGestureRecognizer);
	}

	void RemoveTapGestureRecognizer()
	{
		if (tapGestureRecognizer is null)
		{
			return;
		}

		if (View is not IGestureRecognizers gestureRecognizers)
		{
			return;
		}

		gestureRecognizers.GestureRecognizers.Remove(tapGestureRecognizer);
		tapGestureRecognizer.Tapped -= OnTriggerHandled;
		tapGestureRecognizer = null;
	}

	async Task OnAnimate(CancellationToken token)
	{
		var view = View;
		if (view is null)
		{
			return;
		}

		try
		{
			// We must `await` `AnimationType.Animate()` here in order to properly implement `Options.ShouldSuppressExceptionsInAnimations`
			// Returning the `Task` would cause the `OnAnimate()` method to return immediately, before `AnimationType.Animate()` has completed. Returning immediately exits our try/catch block and thus negates our opportunity to handle any Exceptions which breaks `Options.ShouldSuppressExceptionsInAnimations`.
			var animationTask = Task.CompletedTask;
			// From another thread, MAUI would dispatch the aborts and the new run's start separately, letting the view return to rest for a frame in between.
			// View and AnimationType are read on the UI thread, where the start runs: the behavior can be detached or moved to another view, or its AnimationType replaced, while the start waits.
			await ToolkitDispatcherExtensions.DispatchIfRequiredAsync(view.Dispatcher, () =>
			{
				if (ReferenceEquals(View, view) && AnimationType is BaseAnimation animationType)
				{
					animationTask = StopRunningAnimationsAndAnimate(view, animationType, token);
				}
			}, CancellationToken.None);
			await animationTask;
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
			// Cancelling its own token is the caller's request to stop, and an exception escaping the async void command would crash the app
		}
		catch (Exception ex) when (Options.ShouldSuppressExceptionsInAnimations)
		{
			Trace.TraceInformation("{0}", ex);
		}
	}
}