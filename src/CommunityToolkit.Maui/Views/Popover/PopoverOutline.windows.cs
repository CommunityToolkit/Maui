using System.Diagnostics.CodeAnalysis;
using Microsoft.UI.Xaml.Markup;
using WArcSegment = Microsoft.UI.Xaml.Media.ArcSegment;
using WCanvas = Microsoft.UI.Xaml.Controls.Canvas;
using WFlyoutPresenter = Microsoft.UI.Xaml.Controls.FlyoutPresenter;
using WLineSegment = Microsoft.UI.Xaml.Media.LineSegment;
using WPath = Microsoft.UI.Xaml.Shapes.Path;
using WPathFigure = Microsoft.UI.Xaml.Media.PathFigure;
using WPathGeometry = Microsoft.UI.Xaml.Media.PathGeometry;
using WPoint = Windows.Foundation.Point;
using WSize = Windows.Foundation.Size;
using WStyle = Microsoft.UI.Xaml.Style;
using WSweepDirection = Microsoft.UI.Xaml.Media.SweepDirection;
using WVisualTreeHelper = Microsoft.UI.Xaml.Media.VisualTreeHelper;

namespace CommunityToolkit.Maui.Views;

// ArrowRoom surrounds the body on every side. ArrowOffset is measured from the left or top edge of the body
readonly record struct PopoverOutlineShape(double ArrowRoom, double BodyWidth, double BodyHeight, double CornerRadius, double BorderThickness, PopoverSide? ArrowSide, double ArrowOffset);

// One Path draws the body, its border and the arrow, so a translucent color is painted once and no seam shows
static class PopoverOutline
{
	public const double ArrowLength = 13;
	public const double ArrowHalfBase = 13;

	// A Canvas asks for no size, so an outline drawn for larger content can't keep the popover from shrinking
	const string presenterStyleXaml = """
		<Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
		       xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
		       TargetType="FlyoutPresenter">
			<Setter Property="IsDefaultShadowEnabled" Value="False" />
			<Setter Property="Template">
				<Setter.Value>
					<ControlTemplate TargetType="FlyoutPresenter">
						<Grid>
							<Canvas Margin="{TemplateBinding Padding}" FlowDirection="LeftToRight" Translation="0,0,32">
								<Canvas.Shadow>
									<ThemeShadow />
								</Canvas.Shadow>
								<Path Fill="{TemplateBinding Background}" Stroke="{TemplateBinding BorderBrush}" />
							</Canvas>
							<ScrollViewer x:Name="ScrollViewer"
							              Margin="{TemplateBinding Padding}"
							              BorderThickness="{TemplateBinding BorderThickness}"
							              CornerRadius="{TemplateBinding CornerRadius}"
							              ZoomMode="{TemplateBinding ScrollViewer.ZoomMode}"
							              HorizontalScrollMode="{TemplateBinding ScrollViewer.HorizontalScrollMode}"
							              HorizontalScrollBarVisibility="{TemplateBinding ScrollViewer.HorizontalScrollBarVisibility}"
							              VerticalScrollMode="{TemplateBinding ScrollViewer.VerticalScrollMode}"
							              VerticalScrollBarVisibility="{TemplateBinding ScrollViewer.VerticalScrollBarVisibility}"
							              AutomationProperties.AccessibilityView="Raw">
								<ContentPresenter Content="{TemplateBinding Content}"
								                  ContentTemplate="{TemplateBinding ContentTemplate}"
								                  ContentTransitions="{TemplateBinding ContentTransitions}"
								                  HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}"
								                  VerticalAlignment="{TemplateBinding VerticalContentAlignment}" />
							</ScrollViewer>
						</Grid>
					</ControlTemplate>
				</Setter.Value>
			</Setter>
		</Style>
		""";

	public static WStyle CreatePresenterStyle() => (WStyle)XamlReader.Load(presenterStyleXaml);

	public static bool TryFind(WFlyoutPresenter presenter, [NotNullWhen(true)] out WPath? outline)
	{
		outline = null;

		// WinUI applies the template in the first layout pass
		if (WVisualTreeHelper.GetChildrenCount(presenter) is 0)
		{
			return false;
		}

		var templateRoot = WVisualTreeHelper.GetChild(presenter, 0);
		var canvas = WVisualTreeHelper.GetChild(templateRoot, 0);
		outline = WVisualTreeHelper.GetChild(canvas, 0) as WPath;
		return outline is not null;
	}

	public static void Draw(WPath outline, PopoverOutlineShape shape)
	{
		var (room, bodyWidth, bodyHeight, cornerRadius, borderThickness, arrowSide, arrowOffset) = shape;

		// A stroke is centered on its line, so the line runs half a border inside the edge. At the right angle of the tip the stroke reaches the square root of 2 times as far
		var inset = borderThickness / 2;
		var tipInset = inset * Math.Sqrt(2);

		var (left, top, right, bottom) = (room + inset, room + inset, room + bodyWidth - inset, room + bodyHeight - inset);
		var radius = Math.Max(0, Math.Min(cornerRadius - inset, Math.Min(right - left, bottom - top) / 2));

		// An edge shorter than the arrow and two corners gets a narrower arrow, which stays off the corners
		var edgeLength = arrowSide is PopoverSide.Left or PopoverSide.Right ? bodyHeight : bodyWidth;
		var halfBase = Math.Max(0, Math.Min(ArrowHalfBase, (edgeLength / 2) - cornerRadius));
		var tip = room + arrowOffset;
		var (baseStart, baseEnd) = (tip - halfBase, tip + halfBase);

		var figure = new WPathFigure { StartPoint = new WPoint(left + radius, top), IsClosed = true };

		AddArrow(PopoverSide.Bottom, new(baseStart, top), new(tip, tipInset), new(baseEnd, top));
		AddRoundedCorner(new(right - radius, top), new(right, top + radius));
		AddArrow(PopoverSide.Left, new(right, baseStart), new(room + bodyWidth + room - tipInset, tip), new(right, baseEnd));
		AddRoundedCorner(new(right, bottom - radius), new(right - radius, bottom));
		AddArrow(PopoverSide.Top, new(baseEnd, bottom), new(tip, room + bodyHeight + room - tipInset), new(baseStart, bottom));
		AddRoundedCorner(new(left + radius, bottom), new(left, bottom - radius));
		AddArrow(PopoverSide.Right, new(left, baseEnd), new(tipInset, tip), new(left, baseStart));
		AddRoundedCorner(new(left, top + radius), new(left + radius, top));

		// Moved out over the arrow room instead of drawn at negative coordinates, which WinUI's composition renderer for shapes cuts off
		WCanvas.SetLeft(outline, -room);
		WCanvas.SetTop(outline, -room);
		outline.StrokeThickness = borderThickness;
		outline.Data = new WPathGeometry { Figures = { figure } };

		void AddArrow(PopoverSide side, WPoint firstBase, WPoint arrowTip, WPoint secondBase)
		{
			if (arrowSide != side)
			{
				return;
			}

			figure.Segments.Add(new WLineSegment { Point = firstBase });
			figure.Segments.Add(new WLineSegment { Point = arrowTip });
			figure.Segments.Add(new WLineSegment { Point = secondBase });
		}

		void AddRoundedCorner(WPoint start, WPoint end)
		{
			figure.Segments.Add(new WLineSegment { Point = start });
			figure.Segments.Add(new WArcSegment { Point = end, Size = new WSize(radius, radius), SweepDirection = WSweepDirection.Clockwise });
		}
	}
}
