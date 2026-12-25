namespace DareMediaDownloader.Models;

public sealed class ReleaseAssetStat
{
    public string ReleaseTag { get; set; } = string.Empty;
    public string ReleaseName { get; set; } = string.Empty;
    public string AssetName { get; set; } = string.Empty;
    public string PackageType { get; set; } = string.Empty;
    public long DownloadCount { get; set; }
    public long SizeBytes { get; set; }
    public DateTime? PublishedAt { get; set; }

    public string SizeDisplay => SizeBytes <= 0
        ? "-"
        : $"{SizeBytes / (1024.0 * 1024.0):0.##} MB";

    public string PublishedDisplay => PublishedAt?.ToLocalTime().ToString("dd.MM.yyyy. HH:mm") ?? "-";

    public string AccessibleSummary =>
        $"Izdanje {ReleaseTag}, datoteka {AssetName}, tip {PackageType}, preuzimanja: {DownloadCount}, veličina: {SizeDisplay}.";
}

public sealed class GitHubStatsInfo
{
    public string RepositoryUrl { get; set; } = "https://github.com/daretadija-code/Dare-Media-Downloader";
    public long ExeDownloads { get; set; }
    public long PortableZipDownloads { get; set; }
    public long OtherDownloads { get; set; }
    public long TotalDownloads => ExeDownloads + PortableZipDownloads + OtherDownloads;
    public int ReleaseCount { get; set; }
    public string LatestReleaseTag { get; set; } = "-";
    public DateTime LastUpdatedUtc { get; set; } = DateTime.UtcNow;
    public bool IsFromCache { get; set; }
    public string StatusNote { get; set; } = string.Empty;
    public List<ReleaseAssetStat> Assets { get; set; } = [];

    public string LastUpdatedDisplay => LastUpdatedUtc == default
        ? "-"
        : LastUpdatedUtc.ToLocalTime().ToString("dd.MM.yyyy. HH:mm:ss");
}
