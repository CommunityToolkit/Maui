namespace CommunityToolkit.Maui.Behaviors;

/// <summary>
/// A behavior that selects all the text of an <see cref="Entry"/>, an <see cref="Editor"/> or a <see cref="SearchBar"/> when it gets the focus.
/// </summary>
/// <remarks>
/// Has no effect on this target framework: it exists so that projects that also target the platform-agnostic target framework, e.g. a library tested by a unit test project, can use the behavior.
/// </remarks>
public class SelectAllTextBehavior : BasePlatformBehavior<InputView>
{
}