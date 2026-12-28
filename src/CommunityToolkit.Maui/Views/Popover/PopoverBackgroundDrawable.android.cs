using Android.Graphics;
using Android.Graphics.Drawables;
using AColor = Android.Graphics.Color;
using APaint = Android.Graphics.Paint;
using APath = Android.Graphics.Path;
using ARect = Android.Graphics.Rect;
using ARectF = Android.Graphics.RectF;

namespace CommunityToolkit.Maui.Views;

// Draws the rounded body and its arrow as one shape, so the arrow has the color of the body and casts the same shadow
sealed class PopoverBackgroundDrawable(float cornerRadius, float arrowLength, float arrowHalfBase) : Drawable
{
	readonly APaint paint = new(PaintFlags.AntiAlias) { Color = AColor.White };
	readonly APath path = new();
	readonly APath bodyPath = new();

	PopoverSide arrowSide = PopoverSide.Bottom;
	float arrowOffset;
	bool hasArrow = true;
	ARectF bodyRect = new();

	public APath BodyPath => bodyPath;

	public override int Opacity => (int)Format.Translucent;

	public void SetColor(AColor color)
	{
		paint.Color = color;
		InvalidateSelf();
	}

	public void SetArrow(PopoverSide side, float offset)
	{
		arrowSide = side;
		arrowOffset = offset;
		hasArrow = true;
		RebuildPaths();
		InvalidateSelf();
	}

	public void HideArrow()
	{
		hasArrow = false;
		RebuildPaths();
		InvalidateSelf();
	}

	public override void Draw(Canvas canvas) => canvas.DrawPath(path, paint);

	public override void SetAlpha(int alpha) => paint.Alpha = alpha;

	public override void SetColorFilter(ColorFilter? colorFilter) => paint.SetColorFilter(colorFilter);

	public override void GetOutline(Outline outline)
	{
		// Before API 30 an outline must be convex, so only the body casts a shadow
		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			outline.SetPath(path);
		}
		else
		{
			outline.SetRoundRect((int)bodyRect.Left, (int)bodyRect.Top, (int)bodyRect.Right, (int)bodyRect.Bottom, cornerRadius);
		}

		outline.Alpha = 1;
	}

	protected override void OnBoundsChange(ARect bounds)
	{
		base.OnBoundsChange(bounds);
		RebuildPaths();
	}

	void RebuildPaths()
	{
		var bounds = Bounds;
		bodyRect = new ARectF(
			bounds.Left + (hasArrow && arrowSide is PopoverSide.Right ? arrowLength : 0),
			bounds.Top + (hasArrow && arrowSide is PopoverSide.Bottom ? arrowLength : 0),
			bounds.Right - (hasArrow && arrowSide is PopoverSide.Left ? arrowLength : 0),
			bounds.Bottom - (hasArrow && arrowSide is PopoverSide.Top ? arrowLength : 0));

		bodyPath.Reset();
		bodyPath.AddRoundRect(bodyRect, cornerRadius, cornerRadius, APath.Direction.Cw!);

		path.Reset();
		path.AddRoundRect(bodyRect, cornerRadius, cornerRadius, APath.Direction.Cw!);
		AddArrow();
	}

	void AddArrow()
	{
		if (!hasArrow || arrowLength <= 0)
		{
			return;
		}

		var isVerticalEdge = arrowSide is PopoverSide.Left or PopoverSide.Right;
		var edgeLength = isVerticalEdge ? bodyRect.Height() : bodyRect.Width();

		// A base that is wider than the edge would be cut off at both sides, for example on a popover that shows only a small icon
		var halfBase = Math.Min(arrowHalfBase, edgeLength / 2);
		var minimumOffset = cornerRadius + halfBase;
		var offset = edgeLength < 2 * minimumOffset ? edgeLength / 2 : Math.Max(minimumOffset, Math.Min(arrowOffset, edgeLength - minimumOffset));

		// The base starts 1 px inside the body so that no seam shows between the arrow and the body
		const float overlap = 1;
		var (tipX, tipY, firstBaseX, firstBaseY, secondBaseX, secondBaseY) = arrowSide switch
		{
			PopoverSide.Bottom => (bodyRect.Left + offset, bodyRect.Top - arrowLength, bodyRect.Left + offset - halfBase, bodyRect.Top + overlap, bodyRect.Left + offset + halfBase, bodyRect.Top + overlap),
			PopoverSide.Top => (bodyRect.Left + offset, bodyRect.Bottom + arrowLength, bodyRect.Left + offset + halfBase, bodyRect.Bottom - overlap, bodyRect.Left + offset - halfBase, bodyRect.Bottom - overlap),
			PopoverSide.Right => (bodyRect.Left - arrowLength, bodyRect.Top + offset, bodyRect.Left + overlap, bodyRect.Top + offset + halfBase, bodyRect.Left + overlap, bodyRect.Top + offset - halfBase),
			_ => (bodyRect.Right + arrowLength, bodyRect.Top + offset, bodyRect.Right - overlap, bodyRect.Top + offset - halfBase, bodyRect.Right - overlap, bodyRect.Top + offset + halfBase)
		};

		// All three corners wind clockwise, as the body does, so that the overlap fills instead of cancelling out
		path.MoveTo(firstBaseX, firstBaseY);
		path.LineTo(tipX, tipY);
		path.LineTo(secondBaseX, secondBaseY);
		path.Close();
	}
}