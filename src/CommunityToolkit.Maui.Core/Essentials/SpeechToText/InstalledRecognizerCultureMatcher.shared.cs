using System.Globalization;

namespace CommunityToolkit.Maui.Media;

static class InstalledRecognizerCultureMatcher
{
	// The SpeechRecognitionEngine constructor takes the recognizer of the exact culture, else one with the same neutral culture (en-US for en-GB, but not zh-CN for zh-TW)
	public static bool IsSupported(CultureInfo culture, IEnumerable<CultureInfo> installedCultures)
	{
		// The invariant culture has no language, and the engine rejects it
		if (culture.Equals(CultureInfo.InvariantCulture))
		{
			return false;
		}

		var neutralCulture = GetNeutralCulture(culture);
		return installedCultures.Any(installedCulture => installedCulture.Equals(culture) || GetNeutralCulture(installedCulture).Equals(neutralCulture));
	}

	static CultureInfo GetNeutralCulture(CultureInfo culture)
	{
		while (!culture.IsNeutralCulture && !culture.Equals(CultureInfo.InvariantCulture))
		{
			culture = culture.Parent;
		}

		return culture;
	}
}