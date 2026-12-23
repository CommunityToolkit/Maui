using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.Core;

// MetadataArtworkUrl is set only when the source was read from it, so that Apple keeps the NSURL fallback of earlier releases
readonly record struct ResolvedMetadataArtwork(MediaSource? Source, string? MetadataArtworkUrl);

static class MetadataArtworkResolver
{
	public const string MetadataArtworkUrlObsoleteMessage = "Use MetadataArtworkSource instead. A path in the app package, such as \"images/cover.png\", becomes MediaSource.FromResource(\"images/cover.png\"), or \"embed://images/cover.png\" in XAML. MetadataArtworkUrl will be removed in the next .NET major release (.NET 12).";

	public static ResolvedMetadataArtwork Resolve(IMediaElement mediaElement)
	{
		if (mediaElement.MetadataArtworkSource is MediaSource artworkSource)
		{
			// A source without data gives no artwork, like a null one, but the app has chosen it over MetadataArtworkUrl
			return new(HasData(artworkSource) ? artworkSource : null, null);
		}

#pragma warning disable CS0618 // MetadataArtworkUrl stays supported: it is used while MetadataArtworkSource is null
		var metadataArtworkUrl = mediaElement.MetadataArtworkUrl;
#pragma warning restore CS0618

		return new(FromMetadataArtworkUrl(metadataArtworkUrl), metadataArtworkUrl);
	}

	// Same order of checks as the Android loader of earlier releases, so every string still names the same artwork.
	// The string is trimmed first because Uri.TryCreate trimmed it in earlier releases (Windows built its poster from the parsed Uri).
	public static MediaSource? FromMetadataArtworkUrl(string? metadataArtworkUrl)
	{
		if (string.IsNullOrWhiteSpace(metadataArtworkUrl))
		{
			return null;
		}

		var trimmedUrl = metadataArtworkUrl.Trim();

		if (Uri.TryCreate(trimmedUrl, UriKind.Absolute, out var artworkUri))
		{
			// An absolute path also parses as a file URI, but earlier releases opened it as written: a "#" or "%" in its name is not URI syntax
			return artworkUri.IsFile && !trimmedUrl.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
				? MediaSource.FromFile(NormalizeFilePath(trimmedUrl))
				: MediaSource.FromUri(artworkUri);
		}

		// Earlier releases read a relative path as an Android asset: a file of the app package. FromResource adds Android's "Assets/" prefix,
		// which the asset loader strips exactly once, so "Assets/art.png" still opens the asset "Assets/art.png".
		return Uri.TryCreate(trimmedUrl, UriKind.Relative, out _)
			? MediaSource.FromResource(trimmedUrl)
			: null;
	}

	// A query can hold an access token (a presigned URL), user info a password, and a data: URI is the whole image: a log gets none of them.
	// A URL that Uri cannot parse, or one without a scheme, ends up as a file or a resource source: its query stays out too.
	public static string GetLogName(MediaSource artworkSource) => artworkSource switch
	{
		UriMediaSource { Uri: Uri { Scheme: "data" } } => "Uri: data:",
		UriMediaSource { Uri: Uri uri } => $"Uri: {uri.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped)}",
		FileMediaSource { Path: string path } => $"File: {path.Split('?')[0]}",
		ResourceMediaSource { Path: string path } => $"Resource: {path.Split('?')[0]}",
		_ => artworkSource.ToString() ?? string.Empty
	};

	static bool HasData(MediaSource artworkSource) => artworkSource switch
	{
		UriMediaSource uriSource => uriSource.Uri is not null,
		FileMediaSource fileSource => !string.IsNullOrWhiteSpace(fileSource.Path),

		// On Android the path of MediaSource.FromResource("") is the "Assets/" prefix alone
		ResourceMediaSource resourceSource => MetadataArtworkPaths.GetAndroidAssetPath(resourceSource.Path) is not null,
		StreamMediaSource streamSource => streamSource.Stream is not null,
		_ => true
	};

	static string NormalizeFilePath(string filePath) =>
		filePath.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
}