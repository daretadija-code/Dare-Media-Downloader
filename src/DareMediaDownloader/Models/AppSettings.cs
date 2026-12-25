namespace DareMediaDownloader.Models;

public sealed class AppSettings
{
    public const int DefaultPlayerVolume = 50;

    public string DownloadFolder { get; set; } = string.Empty;
    public string DefaultAudioFormat { get; set; } = "MP3";
    public string DefaultAudioQuality { get; set; } = "192";
    public string DefaultVideoFormat { get; set; } = "mp4";
    public string DefaultVideoResolution { get; set; } = "1080p";
    public int MaxConcurrentDownloads { get; set; } = 2;
    public string Language { get; set; } = "sr-Latn";
    public bool AutoCheckUpdates { get; set; } = true;
    public bool AutoUpdateYouTubeComponents { get; set; } = true;
    public bool SaveDownloadHistory { get; set; } = true;
    public bool LicenseAccepted { get; set; } = false;
    public string CookiesFilePath { get; set; } = string.Empty;
    public string UpdateManifestUrl { get; set; } = string.Empty;
    public int PlayerVolume { get; set; } = DefaultPlayerVolume;
}
