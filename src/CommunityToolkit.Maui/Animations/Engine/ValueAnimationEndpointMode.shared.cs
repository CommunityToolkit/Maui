namespace CommunityToolkit.Maui.Animations.Engine;

// The frame shapes of the two .NET MAUI calls that ValueAnimation replaces
enum ValueAnimationEndpointMode
{
	// .NET MAUI's AnimateToAsync behind FadeToAsync: the Easing shapes every step, the last one included
	Eased,

	// .NET MAUI's Animate(name, callback, start, end, easing): the exact start and target, with eased steps between
	Exact,
}