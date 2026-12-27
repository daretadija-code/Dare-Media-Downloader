namespace DareMediaDownloader.Models;

/// <summary>
/// Identifies the dedicated download/extraction mechanism selected automatically for a URL.
/// YouTube strictly preserves its existing mechanism; other sources use dedicated engines.
/// </summary>
public enum DownloadEngineType
{
    Invalid,
    YouTubeExisting,
    YtDlpMultiSite,
    DirectMediaHttp,
    HlsDashStream,
    PodcastRssFeed,
    UnsupportedDrm
}

public sealed record SourceDetectionResult(
    string NormalizedUrl,
    DownloadEngineType Engine,
    string PlatformName,
    string ContentKindHint,
    UrlContentType LegacyUrlType,
    bool IsSupported,
    bool MayRequireCookies = false,
    string EngineDisplayName = "",
    string Note = "",
    IReadOnlyList<string>? ExtraYtDlpArgs = null)
{
    public IReadOnlyList<string> EffectiveExtraArgs => ExtraYtDlpArgs ?? [];

    public string SummaryBanner => IsSupported
        ? $"{PlatformName} ({ContentKindHint}) — {EngineDisplayName}" +
          (string.IsNullOrWhiteSpace(Note) ? "" : $" | {Note}")
        : $"{PlatformName} — {Note}";
}

/// <summary>
/// Structured preview of found media content shown to the user before downloading.
/// </summary>
public sealed class MediaContentPreview
{
    public SourceDetectionResult Source { get; init; } = null!;
    public string Title { get; init; } = string.Empty;
    public string Author { get; init; } = string.Empty;
    public string DurationDisplay { get; init; } = "-";
    public string FileSizeDisplay { get; init; } = "-";
    public string UploadDate { get; init; } = "-";
    public string ContentType { get; init; } = "Media";
    public string FormatSummary { get; init; } = string.Empty;
    public string DescriptionSnippet { get; init; } = string.Empty;
    public string ThumbnailUrl { get; init; } = string.Empty;
    public bool IsLive { get; init; }
    public bool IsCollection { get; init; }
    public int ItemCount { get; init; }
    public bool IsSupported => Source.IsSupported;
    public string WarningMessage { get; init; } = string.Empty;
    public List<MediaSearchResult> Items { get; init; } = [];
    public List<MediaFormatEntry> SampleFormats { get; init; } = [];

    public string AccessibleSummary
    {
        get
        {
            if (!IsSupported)
                return $"{Source.PlatformName}: {WarningMessage}";

            var parts = new List<string>
            {
                $"Source: {Source.PlatformName}",
                $"Engine: {Source.EngineDisplayName}",
                $"Title: {Title}"
            };
            if (!string.IsNullOrWhiteSpace(Author)) parts.Add($"Author: {Author}");
            if (IsCollection && ItemCount > 0) parts.Add($"Items: {ItemCount}");
            else if (!string.IsNullOrWhiteSpace(DurationDisplay) && DurationDisplay != "-") parts.Add($"Duration: {DurationDisplay}");
            if (!string.IsNullOrWhiteSpace(FileSizeDisplay) && FileSizeDisplay != "-") parts.Add($"Size: {FileSizeDisplay}");
            if (!string.IsNullOrWhiteSpace(FormatSummary)) parts.Add($"Formats: {FormatSummary}");
            if (!string.IsNullOrWhiteSpace(WarningMessage)) parts.Add($"Note: {WarningMessage}");
            return string.Join(" | ", parts);
        }
    }
}
