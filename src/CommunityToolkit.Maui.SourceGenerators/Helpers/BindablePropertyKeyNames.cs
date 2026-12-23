namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

static class BindablePropertyKeyNames
{
	public static string Create(string propertyName) => $"{char.ToLowerInvariant(propertyName[0])}{propertyName[1..]}PropertyKey";
}