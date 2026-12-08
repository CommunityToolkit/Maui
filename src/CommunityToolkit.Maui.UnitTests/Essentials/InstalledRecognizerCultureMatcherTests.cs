using System.Globalization;
using CommunityToolkit.Maui.Media;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Essentials;

public class InstalledRecognizerCultureMatcherTests : BaseTest
{
	static readonly CultureInfo[] installedCultures = [new("en-US"), new("de-DE")];

	[Theory]
	[InlineData("en-US", true)]
	[InlineData("EN-us", true)]
	[InlineData("en-GB", true)]
	[InlineData("en", true)]
	[InlineData("de-DE", true)]
	[InlineData("fr-FR", false)]
	[InlineData("tr-TR", false)]
	[InlineData("az-Latn-AZ", false)]
	public void IsSupportedMatchesTheFullNameThenTheLanguage(string cultureName, bool expected)
	{
		Assert.Equal(expected, InstalledRecognizerCultureMatcher.IsSupported(new CultureInfo(cultureName), installedCultures));
	}

	[Theory]
	[InlineData("zh-TW", "zh-CN", false)]
	[InlineData("zh-HK", "zh-TW", true)]
	[InlineData("zh-SG", "zh-CN", true)]
	[InlineData("sr-Latn-RS", "sr-Cyrl-RS", false)]
	[InlineData("en", "en-US", true)]
	public void IsSupportedFallsBackToTheNeutralCultureOnly(string cultureName, string installedCultureName, bool expected)
	{
		Assert.Equal(expected, InstalledRecognizerCultureMatcher.IsSupported(new CultureInfo(cultureName), [new CultureInfo(installedCultureName)]));
	}

	[Fact]
	public void IsSupportedRejectsTheInvariantCulture()
	{
		Assert.False(InstalledRecognizerCultureMatcher.IsSupported(CultureInfo.InvariantCulture, installedCultures));
	}

	[Fact]
	public void IsSupportedRejectsEveryCultureWhenNothingIsInstalled()
	{
		Assert.False(InstalledRecognizerCultureMatcher.IsSupported(new CultureInfo("en-US"), []));
	}

	[Theory]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	[InlineData("en-US")]
	public void IsSupportedIgnoresTheCurrentCulture(string currentCultureName)
	{
		var originalCulture = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture = new CultureInfo(currentCultureName);

			Assert.True(InstalledRecognizerCultureMatcher.IsSupported(new CultureInfo("EN-US"), installedCultures));
			Assert.True(InstalledRecognizerCultureMatcher.IsSupported(new CultureInfo("en-GB"), [new CultureInfo("EN-us")]));
			Assert.False(InstalledRecognizerCultureMatcher.IsSupported(new CultureInfo("tr-TR"), installedCultures));
		}
		finally
		{
			CultureInfo.CurrentCulture = originalCulture;
		}
	}

	[Fact]
	public void IsSupportedMatchesTurkishRecognizerOnlyForTurkish()
	{
		CultureInfo[] turkishOnly = [new("tr-TR")];

		Assert.True(InstalledRecognizerCultureMatcher.IsSupported(new CultureInfo("TR-tr"), turkishOnly));
		Assert.False(InstalledRecognizerCultureMatcher.IsSupported(new CultureInfo("en-US"), turkishOnly));
	}
}