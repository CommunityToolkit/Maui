using System.Globalization;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes;

/// <summary>
/// Sets CurrentCulture and CurrentUICulture, and restores both on dispose, so a code fix runs as it would on the developer's machine.
/// </summary>
sealed class CultureScope : IDisposable
{
	readonly CultureInfo originalCulture = CultureInfo.CurrentCulture;
	readonly CultureInfo originalUiCulture = CultureInfo.CurrentUICulture;

	public CultureScope(string cultureName)
	{
		CultureInfo.CurrentCulture = new CultureInfo(cultureName);
		CultureInfo.CurrentUICulture = new CultureInfo(cultureName);
	}

	public void Dispose()
	{
		CultureInfo.CurrentCulture = originalCulture;
		CultureInfo.CurrentUICulture = originalUiCulture;
	}
}
