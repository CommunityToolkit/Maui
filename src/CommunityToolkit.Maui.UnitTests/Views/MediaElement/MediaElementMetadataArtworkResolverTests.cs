#pragma warning disable CS0618 // These tests pin the obsolete MetadataArtworkUrl, which keeps working
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class MediaElementMetadataArtworkResolverTests : BaseViewTest
{
	public static TheoryData<string> CultureNames { get; } = ["en-US", "tr-TR", "az-Latn-AZ"];

	[Theory]
	[MemberData(nameof(CultureNames))]
	public void BlankMetadataArtworkUrlHasNoArtwork(string cultureName)
	{
		// Arrange
		SetCurrentCulture(cultureName);

		// Act & Assert
		MetadataArtworkResolver.FromMetadataArtworkUrl(null).Should().BeNull();
		MetadataArtworkResolver.FromMetadataArtworkUrl(string.Empty).Should().BeNull();
		MetadataArtworkResolver.FromMetadataArtworkUrl("   ").Should().BeNull();
		MetadataArtworkResolver.FromMetadataArtworkUrl("\t\n").Should().BeNull();
	}

	[Theory]
	[MemberData(nameof(CultureNames))]
	public void HttpMetadataArtworkUrlBecomesAUriSource(string cultureName)
	{
		// Arrange
		SetCurrentCulture(cultureName);

		(string Url, string TrimmedUrl, string Scheme)[] rows =
		[
			("https://example.com/art.png", "https://example.com/art.png", "https"),
			("http://example.com/a%20b.png?size=2", "http://example.com/a%20b.png?size=2", "http"),
			("HTTPS://Example.COM/Art.png", "HTTPS://Example.COM/Art.png", "https"),
			// Uri.TryCreate trimmed the string in earlier releases, so padded URLs kept working
			("  https://example.com/art.png", "https://example.com/art.png", "https"),
			("https://example.com/art.png  ", "https://example.com/art.png", "https")
		];

		// Act & Assert
		foreach (var (url, trimmedUrl, scheme) in rows)
		{
			var source = MetadataArtworkResolver.FromMetadataArtworkUrl(url).Should().BeOfType<UriMediaSource>().Subject;

			source.Uri.Should().Be(new Uri(trimmedUrl));
			string.Equals(source.Uri?.Scheme, scheme, StringComparison.Ordinal).Should().BeTrue(url);
		}
	}

	[Theory]
	[MemberData(nameof(CultureNames))]
	public void FileUriMetadataArtworkUrlBecomesAFileUriSource(string cultureName)
	{
		// Arrange
		SetCurrentCulture(cultureName);
		var path = Path.Combine(Path.GetTempPath(), "art.png");
		var fileUri = new Uri(path).AbsoluteUri;
		var schemeSeparatorLength = "file:".Length;
		var uriWithoutScheme = fileUri[schemeSeparatorLength..];
		var hashPath = Path.Combine(Path.GetTempPath(), "art#1.png");

		// tr-TR lower-cases "FILE" to "fıle", so a culture-sensitive scheme check would not recognize these
		(string Url, string ExpectedLocalPath)[] rows =
		[
			(fileUri, path),
			("FILE:" + uriWithoutScheme, path),
			("File:" + uriWithoutScheme, path),
			(" " + fileUri, path),
			(new Uri(hashPath).AbsoluteUri, hashPath)
		];

		// Act & Assert
		foreach (var (url, expectedLocalPath) in rows)
		{
			var source = MetadataArtworkResolver.FromMetadataArtworkUrl(url).Should().BeOfType<UriMediaSource>().Subject;

			source.Uri?.IsFile.Should().BeTrue(url);
			source.Uri?.LocalPath.Should().Be(expectedLocalPath, url);
		}
	}

	[Theory]
	[MemberData(nameof(CultureNames))]
	public void AbsolutePathMetadataArtworkUrlKeepsThePathAsWritten(string cultureName)
	{
		// Arrange
		Assert.SkipWhen(OperatingSystem.IsWindows(), "A rooted path is relative on Windows");
		SetCurrentCulture(cultureName);

		(string Url, string ExpectedPath)[] rows =
		[
			("/data/user/0/app/cache/art.png", "/data/user/0/app/cache/art.png"),
			// "#" is part of the file name, not a fragment
			("/data/art#1.png", "/data/art#1.png"),
			("/data/IMAGES/İcon.png", "/data/IMAGES/İcon.png"),
			("/data/a\\b.png", "/data/a/b.png"),
			("  /data/art.png", "/data/art.png"),
			("/data/art.png  ", "/data/art.png")
		];

		// Act & Assert
		foreach (var (url, expectedPath) in rows)
		{
			var source = MetadataArtworkResolver.FromMetadataArtworkUrl(url).Should().BeOfType<FileMediaSource>().Subject;

			source.Path.Should().Be(expectedPath, url);
		}
	}

	[Theory]
	[MemberData(nameof(CultureNames))]
	public void DosAndUncPathMetadataArtworkUrlBecomesAFileSource(string cultureName)
	{
		// Arrange
		SetCurrentCulture(cultureName);

		string[] urls = [@"C:\Users\Public\art.png", "C:/Users/art.png", @"\\server\share\art.png"];

		// Act & Assert
		foreach (var url in urls)
		{
			var source = MetadataArtworkResolver.FromMetadataArtworkUrl(url).Should().BeOfType<FileMediaSource>().Subject;

			source.Path.Should().Be(url.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar));
		}
	}

	[Theory]
	[MemberData(nameof(CultureNames))]
	public void PaddedDosPathMetadataArtworkUrlBecomesAFileSourceOfThePathWithoutThePadding(string cultureName)
	{
		// Arrange
		SetCurrentCulture(cultureName);

		// Act & Assert
		var source = MetadataArtworkResolver.FromMetadataArtworkUrl(@"  C:\Users\Public\art.png").Should().BeOfType<FileMediaSource>().Subject;

		source.Path.Should().Be(@"C:\Users\Public\art.png".Replace('\\', Path.DirectorySeparatorChar));
	}

	[Theory]
	[MemberData(nameof(CultureNames))]
	public void RootedPathMetadataArtworkUrlIsAnAppPackagePathOnWindows(string cultureName)
	{
		// Arrange
		Assert.SkipUnless(OperatingSystem.IsWindows(), "A rooted path is an absolute file path outside of Windows");
		SetCurrentCulture(cultureName);

		// Act & Assert
		MetadataArtworkResolver.FromMetadataArtworkUrl("/art.png").Should().BeOfType<ResourceMediaSource>().Which.Path.Should().Be("/art.png");
	}

	[Theory]
	[MemberData(nameof(CultureNames))]
	public void MetadataArtworkUrlOfAnotherSchemeBecomesAUriSource(string cultureName)
	{
		// Arrange
		SetCurrentCulture(cultureName);
		var longDataUri = "data:image/png;base64," + new string('A', 70_000);

		(string Url, string Scheme)[] rows =
		[
			("ftp://127.0.0.1/art.png", "ftp"),
			("content://media/external/images/1", "content"),
			("data:image/png;base64,iVBORw0KGgo=", "data"),
			(longDataUri, "data"),
			("ms-appx:///Assets/art.png", "ms-appx"),
			("ms-appdata:///local/art.png", "ms-appdata"),
			("ht://127.0.0.1/art.png", "ht")
		];

		// Act & Assert
		foreach (var (url, scheme) in rows)
		{
			var source = MetadataArtworkResolver.FromMetadataArtworkUrl(url).Should().BeOfType<UriMediaSource>().Subject;

			source.Uri?.OriginalString.Should().Be(url);
			string.Equals(source.Uri?.Scheme, scheme, StringComparison.Ordinal).Should().BeTrue(url[..Math.Min(url.Length, 40)]);
		}
	}

	[Theory]
	[MemberData(nameof(CultureNames))]
	public void RelativeMetadataArtworkUrlBecomesAnAppPackageSource(string cultureName)
	{
		// Arrange
		SetCurrentCulture(cultureName);

		(string Url, string TrimmedUrl)[] rows =
		[
			("exoplayer/art.png", "exoplayer/art.png"),
			(@"exoplayer\art.png", @"exoplayer\art.png"),
			("Assets/art.png", "Assets/art.png"),
			("art.png", "art.png"),
			("images/İcon.png", "images/İcon.png"),
			("IMAGES/ICON.PNG", "IMAGES/ICON.PNG"),
			("not a uri at all", "not a uri at all"),
			("file:foo.png", "file:foo.png"),
			("http:/host/x.png", "http:/host/x.png"),
			// Uri.TryCreate trimmed the string in earlier releases, so padded paths kept working
			("  exoplayer/art.png", "exoplayer/art.png"),
			("art.png  ", "art.png")
		];

		// Act & Assert
		foreach (var (url, trimmedUrl) in rows)
		{
			var source = MetadataArtworkResolver.FromMetadataArtworkUrl(url).Should().BeOfType<ResourceMediaSource>().Subject;
			var expectedSource = (ResourceMediaSource)MediaSource.FromResource(trimmedUrl);

			string.Equals(source.Path, expectedSource.Path, StringComparison.Ordinal).Should().BeTrue(url);
		}
	}

	[Theory]
	[MemberData(nameof(CultureNames))]
	public void MetadataArtworkUrlThatIsNeitherAbsoluteNorRelativeHasNoArtwork(string cultureName)
	{
		// Arrange
		SetCurrentCulture(cultureName);

		// Act & Assert
		MetadataArtworkResolver.FromMetadataArtworkUrl("http://").Should().BeNull();
		MetadataArtworkResolver.FromMetadataArtworkUrl("http://[not a host/art.png").Should().BeNull();
	}

	[Fact]
	public void ResolveWithoutArtworkHasNoSource()
	{
		// Arrange
		MediaElement mediaElement = new();

		// Act
		var resolved = MetadataArtworkResolver.Resolve(mediaElement);

		// Assert
		resolved.Source.Should().BeNull();
		resolved.MetadataArtworkUrl.Should().BeEmpty();
	}

	[Fact]
	public void ResolveUsesMetadataArtworkUrlWhileMetadataArtworkSourceIsNull()
	{
		// Arrange
		MediaElement mediaElement = new() { MetadataArtworkUrl = "https://example.com/art.png" };

		// Act
		var resolved = MetadataArtworkResolver.Resolve(mediaElement);

		// Assert
		resolved.Source.Should().BeOfType<UriMediaSource>().Which.Uri.Should().Be(new Uri("https://example.com/art.png"));
		resolved.MetadataArtworkUrl.Should().Be("https://example.com/art.png");
	}

	[Fact]
	public void ResolveKeepsTheRawMetadataArtworkUrlOfAPaddedString()
	{
		// Arrange
		MediaElement mediaElement = new() { MetadataArtworkUrl = "  https://example.com/art.png  " };

		// Act
		var resolved = MetadataArtworkResolver.Resolve(mediaElement);

		// Assert
		resolved.Source.Should().BeOfType<UriMediaSource>();
		resolved.MetadataArtworkUrl.Should().Be("  https://example.com/art.png  ");
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ResolveUsesMetadataArtworkSourceWhicheverWasSetFirst(bool sourceFirst)
	{
		// Arrange
		MediaElement mediaElement = new();
		var artworkSource = MediaSource.FromFile(Path.Combine(Path.GetTempPath(), "art.png"));

		if (sourceFirst)
		{
			mediaElement.MetadataArtworkSource = artworkSource;
			mediaElement.MetadataArtworkUrl = "https://example.com/art.png";
		}
		else
		{
			mediaElement.MetadataArtworkUrl = "https://example.com/art.png";
			mediaElement.MetadataArtworkSource = artworkSource;
		}

		// Act
		var resolved = MetadataArtworkResolver.Resolve(mediaElement);

		// Assert
		resolved.Source.Should().BeSameAs(artworkSource);
		resolved.MetadataArtworkUrl.Should().BeNull();
	}

	[Fact]
	public void ClearingMetadataArtworkSourceFallsBackToMetadataArtworkUrl()
	{
		// Arrange
		MediaElement mediaElement = new()
		{
			MetadataArtworkUrl = "https://example.com/art.png",
			MetadataArtworkSource = MediaSource.FromFile(Path.Combine(Path.GetTempPath(), "art.png"))
		};

		// Act
		mediaElement.MetadataArtworkSource = null;

		var resolved = MetadataArtworkResolver.Resolve(mediaElement);

		// Assert
		resolved.Source.Should().BeOfType<UriMediaSource>();
		resolved.MetadataArtworkUrl.Should().Be("https://example.com/art.png");
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	public void ClearingMetadataArtworkUrlLeavesNoArtwork(string? clearedUrl)
	{
		// Arrange
		MediaElement mediaElement = new() { MetadataArtworkUrl = "https://example.com/art.png" };

		// Act
		mediaElement.MetadataArtworkUrl = clearedUrl!;

		var resolved = MetadataArtworkResolver.Resolve(mediaElement);

		// Assert
		resolved.Source.Should().BeNull();
		resolved.MetadataArtworkUrl.Should().Be(clearedUrl);
	}

	[Fact]
	public void SettingOneArtworkPropertyNeverChangesTheOther()
	{
		// Arrange
		MediaElement mediaElement = new();
		List<string?> changedProperties = [];
		mediaElement.PropertyChanged += (_, e) => changedProperties.Add(e.PropertyName);
		var artworkSource = MediaSource.FromUri("https://example.com/source.png");

		// Act
		mediaElement.MetadataArtworkUrl = "https://example.com/url.png";

		// Assert
		mediaElement.MetadataArtworkSource.Should().BeNull();
		changedProperties.Should().OnlyContain(name => name == nameof(MediaElement.MetadataArtworkUrl));

		// Arrange
		changedProperties.Clear();

		// Act
		mediaElement.MetadataArtworkSource = artworkSource;

		// Assert
		mediaElement.MetadataArtworkUrl.Should().Be("https://example.com/url.png");
		changedProperties.Should().OnlyContain(name => name == nameof(MediaElement.MetadataArtworkSource));

		// Arrange
		changedProperties.Clear();

		// Act
		mediaElement.MetadataArtworkSource = null;

		// Assert
		mediaElement.MetadataArtworkUrl.Should().Be("https://example.com/url.png");
		changedProperties.Should().OnlyContain(name => name == nameof(MediaElement.MetadataArtworkSource));
	}

	[Fact]
	public void MappedMetadataArtworkUrlIsANewUnparentedSourceOnEachRead()
	{
		// Arrange
		MediaElement mediaElement = new() { MetadataArtworkUrl = "https://example.com/art.png", BindingContext = new object() };

		// Act
		var first = MetadataArtworkResolver.Resolve(mediaElement).Source;
		var second = MetadataArtworkResolver.Resolve(mediaElement).Source;

		// Assert
		first.Should().NotBeNull();
		second.Should().NotBeNull();
		first.Should().NotBeSameAs(second);
		first?.Parent.Should().BeNull();
		first?.BindingContext.Should().BeNull();
	}

	[Fact]
	public void BindingsOnBothArtworkPropertiesStayIndependent()
	{
		// Arrange
		var viewModel = new ArtworkViewModel { Url = "https://example.com/bound.png" };
		MediaElement mediaElement = new();
		mediaElement.SetBinding(MediaElement.MetadataArtworkUrlProperty, nameof(ArtworkViewModel.Url), BindingMode.OneWay);
		mediaElement.SetBinding(MediaElement.MetadataArtworkSourceProperty, nameof(ArtworkViewModel.Artwork), BindingMode.OneWay);
		mediaElement.BindingContext = viewModel;

		// Act
		var urlOnly = MetadataArtworkResolver.Resolve(mediaElement);

		// Assert
		urlOnly.Source.Should().BeOfType<UriMediaSource>().Which.Uri.Should().Be(new Uri("https://example.com/bound.png"));

		// Arrange
		var boundSource = MediaSource.FromFile(Path.Combine(Path.GetTempPath(), "art.png"));

		// Act
		viewModel.Artwork = boundSource;

		// Assert
		MetadataArtworkResolver.Resolve(mediaElement).Source.Should().BeSameAs(boundSource);
		mediaElement.MetadataArtworkUrl.Should().Be("https://example.com/bound.png");

		// Act
		viewModel.Artwork = null;

		// Assert
		MetadataArtworkResolver.Resolve(mediaElement).Source.Should().BeOfType<UriMediaSource>();

		// Arrange
		viewModel.Artwork = boundSource;
		mediaElement.MetadataArtworkUrl = "https://example.com/code.png";
		var laterSource = MediaSource.FromFile(Path.Combine(Path.GetTempPath(), "later.png"));

		// Act
		viewModel.Artwork = laterSource;

		// Assert
		MetadataArtworkResolver.Resolve(mediaElement).Source.Should().BeSameAs(laterSource);
	}

	[Fact]
	public void StyleArtworkUrlIsUsedUntilAnArtworkSourceIsSet()
	{
		// Arrange
		Style style = new(typeof(MediaElement))
		{
			Setters = { new Setter { Property = MediaElement.MetadataArtworkUrlProperty, Value = "https://example.com/style.png" } }
		};
		MediaElement mediaElement = new() { Style = style };
		var artworkSource = MediaSource.FromFile(Path.Combine(Path.GetTempPath(), "art.png"));

		// Act & Assert
		MetadataArtworkResolver.Resolve(mediaElement).Source.Should().BeOfType<UriMediaSource>().Which.Uri.Should().Be(new Uri("https://example.com/style.png"));

		// Act
		mediaElement.MetadataArtworkSource = artworkSource;

		// Assert
		MetadataArtworkResolver.Resolve(mediaElement).Source.Should().BeSameAs(artworkSource);
		mediaElement.MetadataArtworkUrl.Should().Be("https://example.com/style.png");

		// Act
		mediaElement.MetadataArtworkSource = null;

		// Assert
		MetadataArtworkResolver.Resolve(mediaElement).Source.Should().BeOfType<UriMediaSource>().Which.Uri.Should().Be(new Uri("https://example.com/style.png"));
		mediaElement.MetadataArtworkUrl.Should().Be("https://example.com/style.png");
	}

	[Fact]
	public void MetadataArtworkUrlIsObsoleteAsAWarningWithOneMessage()
	{
		// Arrange
		MemberInfo?[] obsoleteMembers =
		[
			typeof(MediaElement).GetProperty(nameof(MediaElement.MetadataArtworkUrl)),
			typeof(MediaElement).GetField(nameof(MediaElement.MetadataArtworkUrlProperty)),
			typeof(IMediaElement).GetProperty(nameof(IMediaElement.MetadataArtworkUrl))
		];

		// Act
		var obsoleteAttributes = obsoleteMembers.Select(member => member?.GetCustomAttribute<ObsoleteAttribute>()).ToArray();

		// Assert
		obsoleteAttributes.Should().AllSatisfy(obsolete =>
		{
			obsolete.Should().NotBeNull();
			obsolete?.IsError.Should().BeFalse();
			obsolete?.Message.Should().Be(MetadataArtworkResolver.MetadataArtworkUrlObsoleteMessage);
		});
		MetadataArtworkResolver.MetadataArtworkUrlObsoleteMessage.Should()
			.StartWith("Use MetadataArtworkSource instead.")
			.And.Contain("MediaSource.FromResource(\"images/cover.png\")")
			.And.Contain("\"embed://images/cover.png\" in XAML")
			.And.Contain("will be removed in the next .NET major release (.NET 12)");
	}

	public static TheoryData<MediaSource> SourcesWithoutData { get; } =
	[
		new UriMediaSource(),
		new FileMediaSource(),
		new FileMediaSource { Path = "  " },
		new ResourceMediaSource(),
		new ResourceMediaSource { Path = "Assets/" },
		new StreamMediaSource()
	];

	[Theory]
	[MemberData(nameof(SourcesWithoutData), DisableDiscoveryEnumeration = true)]
	public void SourceWithoutData_ResolvesToNoArtworkAndStillHidesMetadataArtworkUrl(MediaSource artworkSource)
	{
		// Arrange
		MediaElement mediaElement = new()
		{
			MetadataArtworkSource = artworkSource,
			MetadataArtworkUrl = "https://example.com/art.png"
		};

		// Act
		var artwork = MetadataArtworkResolver.Resolve(mediaElement);

		// Assert
		artwork.Source.Should().BeNull();
		artwork.MetadataArtworkUrl.Should().BeNull();
	}

	[Theory]
	[MemberData(nameof(CultureNames))]
	public void GetLogName_LeavesOutQueryUserInfoFragmentAndData(string cultureName)
	{
		// Arrange
		SetCurrentCulture(cultureName);
		var filePath = Path.Combine(Path.GetTempPath(), "ICON.png");
		(MediaSource Source, string LogName)[] rows =
		[
			(new UriMediaSource { Uri = new Uri("HTTPS://user:password@Example.com:8443/Images/ICON.png?token=SECRET#SECRET") }, "Uri: https://example.com:8443/Images/ICON.png"),
			(new UriMediaSource { Uri = new Uri("DATA:image/png;base64,SECRET") }, "Uri: data:"),
			(new UriMediaSource { Uri = new Uri("FILE:///images/ICON.png") }, "Uri: file:///images/ICON.png"),
			(new FileMediaSource { Path = filePath }, $"File: {filePath}"),
			(new FileMediaSource { Path = "https://my host/ICON.png?token=SECRET" }, "File: https://my host/ICON.png"),
			(new ResourceMediaSource { Path = "images/ICON.png" }, "Resource: images/ICON.png"),
			(new ResourceMediaSource { Path = "cdn.example.com/ICON.png?token=SECRET" }, "Resource: cdn.example.com/ICON.png")
		];

		// Act
		var logNames = rows.Select(row => MetadataArtworkResolver.GetLogName(row.Source)).ToArray();

		// Assert
		logNames.Should().Equal(rows.Select(row => row.LogName));
	}

	static void SetCurrentCulture(string cultureName)
	{
		var culture = CultureInfo.GetCultureInfo(cultureName);
		CultureInfo.CurrentCulture = culture;
		CultureInfo.CurrentUICulture = culture;
	}

	sealed class ArtworkViewModel : INotifyPropertyChanged
	{
		string url = string.Empty;
		MediaSource? artwork;

		public event PropertyChangedEventHandler? PropertyChanged;

		public string Url
		{
			get => url;
			set => Set(ref url, value);
		}

		public MediaSource? Artwork
		{
			get => artwork;
			set => Set(ref artwork, value);
		}

		void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
		{
			field = value;
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
		}
	}
}