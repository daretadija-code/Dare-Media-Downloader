namespace DareMediaDownloader.Models;

public sealed class AppSettings
{
    public const int DefaultPlayerVolume = 50;

    // Storage & Download Defaults
    public string DownloadFolder { get; set; } = string.Empty;
    public bool UseCustomDownloadFolder { get; set; } = false;
    public string DefaultAudioFormat { get; set; } = "MP3";
    public string DefaultAudioQuality { get; set; } = "192";
    public string DefaultVideoFormat { get; set; } = "mp4";
    public string DefaultVideoResolution { get; set; } = "1080p";
    public string SelectedFormatId { get; set; } = "audio:mp3";
    public OutputNameComposition OutputNameComposition { get; set; } = OutputNameComposition.NoNumbering;
    public int MaxConcurrentDownloads { get; set; } = 2;
    public bool ResumeIncompleteDownloads { get; set; } = true;
    public int ExtractionTimeoutMinutes { get; set; } = 2;

    // General & UI
    public string Language { get; set; } = "en";
    public int StartupTabIndex { get; set; } = 0; // 0=URL, 1=Search, 2=Downloads, 3=Favorites
    public bool MinimizeToTray { get; set; } = false;
    public int SearchResultLimit { get; set; } = 25;
    public bool AutoCheckUpdates { get; set; } = true;
    public int UpdateCheckIntervalMinutes { get; set; } = 60; // 0=disabled, 30, 45, 60, 180, 360
    public bool AutoUpdateYouTubeComponents { get; set; } = true;
    public string YtDlpBranch { get; set; } = "stable"; // stable | nightly
    public bool SaveDownloadHistory { get; set; } = true;
    public bool LicenseAccepted { get; set; } = false;
    public string CookiesFilePath { get; set; } = string.Empty;
    public string UpdateManifestUrl { get; set; } = string.Empty;
    public string MastodonInstanceUrl { get; set; } = string.Empty;

    // Player
    public int PlayerVolume { get; set; } = DefaultPlayerVolume;
    public double PlayerSpeed { get; set; } = 1.0;
    public bool PlayerBestQuality { get; set; } = true;
    public bool PlayerShowVideoOnPlay { get; set; } = false;
    public int PlayerRewindSeconds { get; set; } = 10;
    public int PlayerForwardSeconds { get; set; } = 10;

    // Sound & Screen Reader Feedback (TCA-style)
    public bool SoundStartup { get; set; } = true;
    public bool SoundWaiting { get; set; } = true;
    public bool SoundNewDownload { get; set; } = true;
    public bool SoundDownloadComplete { get; set; } = true;
    public bool SoundDownloadError { get; set; } = true;
    public bool ScreenReaderAnnouncements { get; set; } = true;
}
