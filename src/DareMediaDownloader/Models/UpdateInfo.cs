namespace DareMediaDownloader.Models;

public sealed class UpdateInfo
{
    public string CurrentVersion { get; set; } = "3.0.3.1";
    public string LatestVersion { get; set; } = "3.0.3.1";
    public string TagName { get; set; } = string.Empty;
    public bool IsUpdateAvailable { get; set; }
    public string ReleaseNotes { get; set; } = string.Empty;
    public string ReleasePageUrl { get; set; } = string.Empty;
    public string PortableZipUrl { get; set; } = string.Empty;
    public string PortableZipFileName { get; set; } = string.Empty;
    public string ExeAssetUrl { get; set; } = string.Empty;
    public string ExeAssetFileName { get; set; } = string.Empty;
    public DateTime? PublishedAt { get; set; }
    public string Message { get; set; } = string.Empty;

    public string PreferredDownloadUrl =>
        !string.IsNullOrWhiteSpace(PortableZipUrl) ? PortableZipUrl : ExeAssetUrl;

    public string PreferredFileName =>
        !string.IsNullOrWhiteSpace(PortableZipFileName) ? PortableZipFileName : ExeAssetFileName;

    public bool CanAutoUpdate => !string.IsNullOrWhiteSpace(PreferredDownloadUrl);
}
