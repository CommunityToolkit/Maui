namespace CommunityToolkit.Maui;

// Only Application knows the app theme, and its RequestedThemeChanged holds handlers weakly, so the control keeps this subscription
// alive while the subscription holds the control weakly. A lambda that captures the control would keep it alive.
sealed class AppThemeChangedSubscription : IDisposable
{
	readonly WeakReference<VisualElement> controlReference;
	readonly Action<IViewHandler> updateColors;
	readonly Application? application = Application.Current;

	public AppThemeChangedSubscription(VisualElement control, Action<IViewHandler> updateColors)
	{
		controlReference = new WeakReference<VisualElement>(control);
		this.updateColors = updateColors;

		if (application is not null)
		{
			application.RequestedThemeChanged += OnRequestedThemeChanged;
		}
	}

	public void Dispose()
	{
		if (application is not null)
		{
			application.RequestedThemeChanged -= OnRequestedThemeChanged;
		}
	}

	void OnRequestedThemeChanged(object? sender, AppThemeChangedEventArgs e)
	{
		if (!controlReference.TryGetTarget(out var control))
		{
			Dispose();
		}
		else if (control.Handler is IViewHandler handler)
		{
			updateColors(handler);
		}
	}
}
