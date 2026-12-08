using Microsoft.CodeAnalysis;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

// MetadataReference.CreateFromFile copies the whole file into native memory that only a full GC's finalizers free, and a fresh
// reference also stops Roslyn from reusing the assembly symbols it already built, so every compilation shares these.
static class SharedMetadataReferences
{
	public static IReadOnlyList<MetadataReference> TrustedPlatformAssemblies { get; } = CreateTrustedPlatformAssemblyReferences();

	public static MetadataReference CoreLibrary { get; } = MetadataReference.CreateFromFile(typeof(object).Assembly.Location);

	public static MetadataReference MauiControls { get; } = MetadataReference.CreateFromFile(typeof(Microsoft.Maui.Controls.BindableObject).Assembly.Location);

	public static MetadataReference MauiCore { get; } = MetadataReference.CreateFromFile(typeof(Microsoft.Maui.FlowDirection).Assembly.Location);

	public static MetadataReference MauiGraphics { get; } = MetadataReference.CreateFromFile(typeof(Microsoft.Maui.Graphics.Color).Assembly.Location);

	public static MetadataReference CommunityToolkitMaui { get; } = MetadataReference.CreateFromFile(typeof(CommunityToolkit.Maui.BindablePropertyAttribute).Assembly.Location);

	static List<MetadataReference> CreateTrustedPlatformAssemblyReferences()
	{
		var trustedPlatformAssemblies = (string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? throw new InvalidOperationException("TRUSTED_PLATFORM_ASSEMBLIES is not available");

		var references = new List<MetadataReference>();
		foreach (var path in trustedPlatformAssemblies.Split(Path.PathSeparator))
		{
			try
			{
				// Skips native libraries in the list
				System.Reflection.AssemblyName.GetAssemblyName(path);
				references.Add(MetadataReference.CreateFromFile(path));
			}
			catch (BadImageFormatException)
			{
			}
		}

		return references;
	}
}