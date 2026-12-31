using System.Diagnostics.CodeAnalysis;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// Popup for iOS + MacCatalyst
/// </summary>
public class Alert
{
	NSTimer? timer;

	/// <summary>
	/// Initialize Alert
	/// </summary>
	/// <param name="shouldFillAndExpandHorizontally">Should stretch container horizontally to fit the screen</param>
	public Alert(bool shouldFillAndExpandHorizontally = false)
	{
		AlertView = new AlertView(shouldFillAndExpandHorizontally);

		AlertView.ParentView.AddSubview(AlertView);
		AlertView.ParentView.BringSubviewToFront(AlertView);
	}

	/// <summary>
	/// Duration of time before <see cref="Alert"/> disappears
	/// </summary>
	public TimeSpan Duration { get; set; }

	/// <summary>
	/// <see cref="UIView"/> on which Alert will appear, in the window of that view. When null, <see cref="Alert"/> will appear at bottom of screen.
	/// </summary>
	public UIView? Anchor { get; set; }

	/// <summary>
	/// Action to execute on popup dismissed
	/// </summary>
	public Action? OnDismissed { get; set; }

	/// <summary>
	/// Action to execute on popup shown
	/// </summary>
	public Action? OnShown { get; set; }

	/// <summary>
	/// <see cref="UIWindow"/> in which <see cref="Alert"/> will appear. When null, it is the window of <see cref="Anchor"/>, or the key window without one.
	/// </summary>
	internal UIWindow? ParentWindow { get; init; }

	/// <summary>
	/// <see cref="UIView"/> for <see cref="Alert"/>
	/// </summary>
	protected AlertView AlertView { get; }

	/// <summary>
	/// Dismiss the <see cref="Alert"/> from the screen
	/// </summary>
	public void Dismiss()
	{
		if (timer is not null)
		{
			timer.Invalidate();
			timer.Dispose();
			timer = null;
		}

		AlertView.Dismiss();
		OnDismissed?.Invoke();
	}

	/// <summary>
	/// Show the <see cref="Alert"/> on the screen
	/// </summary>
	[MemberNotNull(nameof(timer))]
	public void Show()
	{
		AlertView.AnchorView = Anchor;

		if ((ParentWindow ?? Anchor?.Window) is UIWindow parentWindow)
		{
			AlertView.MoveToWindow(parentWindow);
		}

		AlertView.Setup();

		timer = NSTimer.CreateScheduledTimer(Duration, t =>
		{
			Dismiss();
		});

		OnShown?.Invoke();
	}
}