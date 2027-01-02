using CommunityToolkit.Maui.Core.Extensions;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// <see cref="UIView"/> for <see cref="Alert"/>
/// </summary>
/// <param name="shouldFillAndExpandHorizontally">Should stretch container horizontally to fit the screen</param>
public class AlertView(bool shouldFillAndExpandHorizontally) : UIView
{
	const int defaultSpacing = 10;

	// The part of the safe area that a view too tall for both sides of its anchor needs on one of them to stay next to the anchor
	const double minimumRoomNextToAnchor = 1.0 / 3;

	// Just below required: the view shrinks to stay next to its anchor, but it does not follow the anchor off the screen
	const float anchorConstraintPriority = 999;

	readonly List<UIView> children = [];
	readonly bool shouldFillAndExpandHorizontally = shouldFillAndExpandHorizontally;

	NSLayoutConstraint[] verticalConstraints = [];
	UIView? placedAnchorView;
	bool isPlacedBelowAnchorView;

	/// <summary>
	/// Parent UIView: the key window, or the window of the anchor once the <see cref="Alert"/> is shown
	/// </summary>
	public UIView ParentView { get; private set; } = Microsoft.Maui.Platform.UIApplicationExtensions.GetKeyWindow(UIApplication.SharedApplication) ?? throw new InvalidOperationException("KeyWindow is not found");

	/// <summary>
	/// PopupView Children
	/// </summary>
	public IReadOnlyList<UIView> Children => children;

	/// <summary>
	/// <see cref="AlertViewVisualOptions"/>
	/// </summary>
	public AlertViewVisualOptions VisualOptions { get; } = new();

	/// <summary>
	/// <see cref="UIView"/> on which Alert will appear. When null, <see cref="AlertView"/> will appear at bottom of screen.
	/// </summary>
	public UIView? AnchorView { get; set; }

	/// <summary>
	/// Container of <see cref="AlertView"/>
	/// </summary>
	protected UIStackView Container { get; } = new()
	{
		Alignment = UIStackViewAlignment.Fill,
		Distribution = UIStackViewDistribution.EqualSpacing,
		Axis = UILayoutConstraintAxis.Horizontal,
		TranslatesAutoresizingMaskIntoConstraints = false
	};

	/// <summary>
	/// Dismisses the Popup from the screen
	/// </summary>
	public void Dismiss() => RemoveFromSuperview();

	/// <summary>
	/// Adds a <see cref="UIView"/> to <see cref="Children"/>
	/// </summary>
	/// <param name="child"></param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="child"/> is null.</exception>
	public void AddChild(UIView child)
	{
		ArgumentNullException.ThrowIfNull(child);

		children.Add(child);
		Container.AddArrangedSubview(child);
	}

	/// <summary>
	/// Initializes <see cref="AlertView"/>
	/// </summary>
	public void Setup()
	{
		Initialize();
		SetParentConstraints();
	}

	/// <inheritdoc />
	public override void LayoutSubviews()
	{
		base.LayoutSubviews();
		UpdateVerticalConstraints();
	}

	/// <summary>
	/// Shows the view in another window than the key window. Call it before <see cref="Setup"/>, which adds the constraints to <see cref="ParentView"/>.
	/// </summary>
	internal void MoveToWindow(UIWindow window)
	{
		if (window == ParentView)
		{
			return;
		}

		ParentView = window;
		window.AddSubview(this);
	}

	static NSLayoutConstraint CreateAnchorConstraint(NSLayoutYAxisAnchor edge, NSLayoutYAxisAnchor anchorEdge, nfloat spacing)
	{
		var constraint = edge.ConstraintEqualTo(anchorEdge, spacing);
		constraint.Priority = anchorConstraintPriority;

		return constraint;
	}

	// Runs on every layout pass, so the constraints are only replaced when the placement changes (or UIKit removed them together with a view
	// they referred to): constraints added on every pass pile up and contradict each other.
	void UpdateVerticalConstraints()
	{
		// UIKit throws (NSGenericException) when it activates a constraint between views that have no common ancestor, which is also why an
		// anchor that is not in the parent view is ignored
		if (!IsDescendantOfView(ParentView))
		{
			return;
		}

		var anchorView = AnchorView?.IsDescendantOfView(ParentView) is true && IsOnScreen(AnchorView) && HasRoomNextTo(AnchorView) ? AnchorView : null;
		var isBelowAnchorView = anchorView is not null && ShouldPlaceBelow(anchorView);

		if (verticalConstraints.Length > 0
			&& anchorView == placedAnchorView
			&& isBelowAnchorView == isPlacedBelowAnchorView
			&& Array.TrueForAll(verticalConstraints, static constraint => constraint.Active))
		{
			return;
		}

		NSLayoutConstraint.DeactivateConstraints(verticalConstraints);

		verticalConstraints = anchorView switch
		{
			null =>
			[
				this.SafeBottomAnchor().ConstraintEqualTo(ParentView.SafeBottomAnchor(), -defaultSpacing),
				this.SafeTopAnchor().ConstraintGreaterThanOrEqualTo(ParentView.SafeTopAnchor(), defaultSpacing)
			],
			UIView anchor when isBelowAnchorView =>
			[
				CreateAnchorConstraint(this.SafeTopAnchor(), anchor.SafeBottomAnchor(), defaultSpacing),
				TopAnchor.ConstraintGreaterThanOrEqualTo(ParentView.SafeTopAnchor()),
				BottomAnchor.ConstraintLessThanOrEqualTo(ParentView.SafeBottomAnchor())
			],
			UIView anchor =>
			[
				CreateAnchorConstraint(this.SafeBottomAnchor(), anchor.SafeTopAnchor(), 0),
				TopAnchor.ConstraintGreaterThanOrEqualTo(ParentView.SafeTopAnchor()),
				BottomAnchor.ConstraintLessThanOrEqualTo(ParentView.SafeBottomAnchor())
			]
		};

		NSLayoutConstraint.ActivateConstraints(verticalConstraints);
		placedAnchorView = anchorView;
		isPlacedBelowAnchorView = isBelowAnchorView;
	}

	// An anchor in a list or a form can be scrolled off the screen
	bool IsOnScreen(UIView anchorView)
	{
		var anchorFrame = anchorView.ConvertRectToView(anchorView.Bounds, ParentView);

		return anchorFrame.Bottom > ParentView.Bounds.Top && anchorFrame.Top < ParentView.Bounds.Bottom;
	}

	// An anchor that fills the page leaves room for a line at most, or for nothing: the view is then placed as if it had no anchor
	bool HasRoomNextTo(UIView anchorView)
	{
		var (heightAbove, heightBelow) = GetHeightsNextTo(anchorView);
		var height = Math.Max(heightAbove, heightBelow);

		return height >= GetHeight() || height >= minimumRoomNextToAnchor * ParentView.SafeAreaLayoutGuide.LayoutFrame.Height;
	}

	// The view goes above its anchor unless it only fits below it, or fits on neither side and has more room below it.
	bool ShouldPlaceBelow(UIView anchorView)
	{
		var (heightAbove, heightBelow) = GetHeightsNextTo(anchorView);

		return GetHeight() > heightAbove && heightBelow > heightAbove;
	}

	// The height that the whole message needs. Not the height of a frame: a view that shrank to the room above its anchor would always fit there,
	// and shrink to nothing while the anchor is scrolled to the top. The width comes from Container, which base.LayoutSubviews has laid out.
	double GetHeight()
	{
		var fittingSize = new CGSize(Container.Frame.Width, UILayoutFittingCompressedSize.Height);

		return Container.SystemLayoutSizeFittingSize(fittingSize, (float)UILayoutPriority.Required, (float)UILayoutPriority.FittingSizeLevel).Height + (2 * defaultSpacing);
	}

	(double Above, double Below) GetHeightsNextTo(UIView anchorView)
	{
		var safeArea = ParentView.SafeAreaLayoutGuide.LayoutFrame;
		var anchorFrame = anchorView.ConvertRectToView(anchorView.Bounds, ParentView);

		return (anchorFrame.Top - safeArea.Top, safeArea.Bottom - anchorFrame.Bottom - defaultSpacing);
	}

	void SetParentConstraints()
	{
		if (shouldFillAndExpandHorizontally)
		{
			this.SafeLeadingAnchor().ConstraintEqualTo(ParentView.SafeLeadingAnchor(), defaultSpacing).Active = true;
			this.SafeTrailingAnchor().ConstraintEqualTo(ParentView.SafeTrailingAnchor(), -defaultSpacing).Active = true;
		}
		else
		{
			this.SafeLeadingAnchor().ConstraintGreaterThanOrEqualTo(ParentView.SafeLeadingAnchor(), defaultSpacing).Active = true;
			this.SafeTrailingAnchor().ConstraintLessThanOrEqualTo(ParentView.SafeTrailingAnchor(), -defaultSpacing).Active = true;
		}

		this.SafeCenterXAnchor().ConstraintEqualTo(ParentView.SafeCenterXAnchor()).Active = true;

		Container.SafeLeadingAnchor().ConstraintEqualTo(this.SafeLeadingAnchor(), defaultSpacing).Active = true;
		Container.SafeTrailingAnchor().ConstraintEqualTo(this.SafeTrailingAnchor(), -defaultSpacing).Active = true;
		Container.SafeBottomAnchor().ConstraintEqualTo(this.SafeBottomAnchor(), -defaultSpacing).Active = true;
		Container.SafeTopAnchor().ConstraintEqualTo(this.SafeTopAnchor(), defaultSpacing).Active = true;
	}

	void Initialize()
	{
		TranslatesAutoresizingMaskIntoConstraints = false;
		AddSubview(Container);

		var subView = new RoundedView(
			VisualOptions.CornerRadius.X,
			VisualOptions.CornerRadius.Y,
			VisualOptions.CornerRadius.Width,
			VisualOptions.CornerRadius.Height)
		{
			BackgroundColor = VisualOptions.BackgroundColor,
			AutoresizingMask = UIViewAutoresizing.FlexibleHeight | UIViewAutoresizing.FlexibleWidth
		};
		Subviews[0].InsertSubview(subView, atIndex: 0);
	}
}