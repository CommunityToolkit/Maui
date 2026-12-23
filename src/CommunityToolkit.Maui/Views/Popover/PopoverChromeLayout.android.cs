using Android.Content;
using Android.Graphics;
using Android.Widget;
using AColor = Android.Graphics.Color;

namespace CommunityToolkit.Maui.Views;

// Native, not a MAUI layout, so it adds no measure or arrange pass of its own
sealed class PopoverChromeLayout : FrameLayout
{
	readonly PopoverBackgroundDrawable backgroundDrawable;
	bool isArrowSet;

	public PopoverChromeLayout(Context context, int arrowLength, float arrowHalfBase, float cornerRadius) : base(context)
	{
		ArrowLength = arrowLength;
		backgroundDrawable = new PopoverBackgroundDrawable(cornerRadius, arrowLength, arrowHalfBase);
		Background = backgroundDrawable;
	}

	public int ArrowLength { get; }

	public PopoverSide ArrowSide { get; private set; } = PopoverSide.Bottom;

	public int ArrowOffset { get; private set; }

	public bool HasArrow { get; private set; } = true;

	public void SetColor(AColor color) => backgroundDrawable.SetColor(color);

	public void SetArrow(PopoverSide side, int arrowOffset)
	{
		if (isArrowSet && HasArrow && side == ArrowSide && arrowOffset == ArrowOffset)
		{
			return;
		}

		isArrowSet = true;
		HasArrow = true;
		ArrowSide = side;
		ArrowOffset = arrowOffset;

		var length = ArrowLength;
		SetPadding(
			side is PopoverSide.Right ? length : 0,
			side is PopoverSide.Bottom ? length : 0,
			side is PopoverSide.Left ? length : 0,
			side is PopoverSide.Top ? length : 0);

		backgroundDrawable.SetArrow(side, arrowOffset);
		InvalidateOutline();
	}

	public void HideArrow()
	{
		if (isArrowSet && !HasArrow)
		{
			return;
		}

		isArrowSet = true;
		HasArrow = false;
		SetPadding(0, 0, 0, 0);
		backgroundDrawable.HideArrow();
		InvalidateOutline();
	}

	protected override void DispatchDraw(Canvas canvas)
	{
		// A gradient Background, or the content, would otherwise paint square corners over the rounded body
		canvas.Save();
		canvas.ClipPath(backgroundDrawable.BodyPath);
		base.DispatchDraw(canvas);
		canvas.Restore();
	}
}