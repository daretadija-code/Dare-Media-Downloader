using DareMediaDownloader.Models;
using DareMediaDownloader.Services;
using DareMediaDownloader.Views;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace DareMediaDownloader.ViewModels;

public sealed partial class MainViewModel
{
    private readonly SoundFeedbackService _sound;
    private readonly FfmpegConversionService _ffmpegService;
    private readonly MultiSourceDownloadService _multiSource;

    private SourceDetectionResult _detectedUrlSource = MediaSourceDetector.Detect(null);
    private MediaContentPreview? _currentUrlPreview;
    private bool _isInspectingUrlPreview;
    private CancellationTokenSource? _urlPreviewCts;

    private UnifiedFormatOption _tcaSelectedFormat = SupportedFormatOptions.UnifiedFormats[0];
    private string _tcaSelectedAudioBitrate = "192";
    private VideoResolutionOption _tcaSelectedVideoResolution = SupportedFormatOptions.VideoResolutions[3];
    private int _tcaOutputNameIndex;
    private bool _tcaUseCustomFolder;
    private double _playerSpeed = 1.0;
    private string _selectedFavoritesCategory = "all"; // all | video | playlist | channel
    private string? _selectedVideoListName;

    public SoundFeedbackService SoundService => _sound;
    public FfmpegConversionService FfmpegService => _ffmpegService;
    public MultiSourceDownloadService MultiSourceService => _multiSource;
    public YtDlpService YtDlpService => _ytDlp;

    public SourceDetectionResult DetectedUrlSource => _detectedUrlSource;
    public bool HasDetectedUrl => _detectedUrlSource.Engine != DownloadEngineType.Invalid;
    public bool IsDetectedUrlUnsupportedDrm => _detectedUrlSource.Engine == DownloadEngineType.UnsupportedDrm;

    public string DetectedSourceBanner => HasDetectedUrl
        ? _detectedUrlSource.SummaryBanner
        : Loc["UrlSourceHintIdle"];

    public MediaContentPreview? CurrentUrlPreview
    {
        get => _currentUrlPreview;
        private set
        {
            if (SetProperty(ref _currentUrlPreview, value))
            {
                OnPropertyChanged(nameof(HasUrlPreview));
                OnPropertyChanged(nameof(UrlPreviewHeader));
                OnPropertyChanged(nameof(UrlPreviewDetails));
                OnPropertyChanged(nameof(UrlPreviewWarning));
                OnPropertyChanged(nameof(HasUrlPreviewWarning));
                OnPropertyChanged(nameof(UrlPreviewHasItems));
                OnPropertyChanged(nameof(UrlPreviewAccessibleSummary));
            }
        }
    }

    public bool IsInspectingUrlPreview
    {
        get => _isInspectingUrlPreview;
        private set
        {
            if (SetProperty(ref _isInspectingUrlPreview, value))
                OnPropertyChanged(nameof(UrlPreviewStatusText));
        }
    }

    public bool HasUrlPreview => _currentUrlPreview != null;
    public bool UrlPreviewHasItems => _currentUrlPreview?.Items.Count > 0;
    public bool HasUrlPreviewWarning => !string.IsNullOrWhiteSpace(_currentUrlPreview?.WarningMessage);
    public string UrlPreviewStatusText => IsInspectingUrlPreview ? Loc["StatusInspecting"] : string.Empty;
    public string UrlPreviewHeader => _currentUrlPreview == null
        ? string.Empty
        : $"{_currentUrlPreview.Title} [{_currentUrlPreview.Source.PlatformName}]";

    public string UrlPreviewDetails
    {
        get
        {
            var p = _currentUrlPreview;
            if (p == null) return string.Empty;
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(p.Author)) parts.Add(p.Author);
            if (p.IsCollection && p.ItemCount > 0) parts.Add($"{p.ItemCount} items");
            else if (!string.IsNullOrWhiteSpace(p.DurationDisplay) && p.DurationDisplay != "-") parts.Add(p.DurationDisplay);
            if (!string.IsNullOrWhiteSpace(p.FileSizeDisplay) && p.FileSizeDisplay != "-") parts.Add(p.FileSizeDisplay);
            if (!string.IsNullOrWhiteSpace(p.FormatSummary)) parts.Add(p.FormatSummary);
            if (!string.IsNullOrWhiteSpace(p.Source.EngineDisplayName)) parts.Add(p.Source.EngineDisplayName);
            var line1 = string.Join(" • ", parts);
            return string.IsNullOrWhiteSpace(p.DescriptionSnippet) ? line1 : $"{line1}\n{p.DescriptionSnippet}";
        }
    }

    public string UrlPreviewWarning => _currentUrlPreview?.WarningMessage ?? string.Empty;
    public string UrlPreviewAccessibleSummary => _currentUrlPreview?.AccessibleSummary ?? DetectedSourceBanner;

    private void OnQuickInputChanged(string value)
    {
        _detectedUrlSource = MediaSourceDetector.Detect(value);
        OnPropertyChanged(nameof(DetectedUrlSource));
        OnPropertyChanged(nameof(HasDetectedUrl));
        OnPropertyChanged(nameof(IsDetectedUrlUnsupportedDrm));
        OnPropertyChanged(nameof(DetectedSourceBanner));

        if (!string.Equals(_currentUrlPreview?.Source.NormalizedUrl, _detectedUrlSource.NormalizedUrl, StringComparison.OrdinalIgnoreCase))
        {
            CurrentUrlPreview = null;
        }

        _urlPreviewCts?.Cancel();
        if (_detectedUrlSource.Engine == DownloadEngineType.UnsupportedDrm)
        {
            CurrentUrlPreview = new MediaContentPreview
            {
                Source = _detectedUrlSource,
                Title = _detectedUrlSource.PlatformName,
                ContentType = "DRM Protected",
                WarningMessage = _detectedUrlSource.Note
            };
        }
    }

    public async Task<MediaContentPreview?> InspectCurrentUrlPreviewAsync(bool announceResult = true)
    {
        var url = QuickInput.Trim();
        var detected = MediaSourceDetector.Detect(url);
        if (detected.Engine == DownloadEngineType.Invalid)
        {
            if (announceResult) AnnounceAndSetStatus(Loc["ErrorInvalidUrl"]);
            return null;
        }

        _urlPreviewCts?.Cancel();
        _urlPreviewCts = new CancellationTokenSource();
        var ct = _urlPreviewCts.Token;

        IsInspectingUrlPreview = true;
        if (announceResult) AnnounceAndSetStatus($"{Loc["StatusInspecting"]} ({detected.PlatformName})");
        try
        {
            var preview = await _multiSource.InspectContentPreviewAsync(url, _settings.CookiesFilePath, _settings.ExtractionTimeoutMinutes, ct);
            if (ct.IsCancellationRequested) return null;
            CurrentUrlPreview = preview;
            if (announceResult)
                AnnounceAndSetStatus(preview.AccessibleSummary);
            return preview;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            if (!ct.IsCancellationRequested)
                IsInspectingUrlPreview = false;
        }
    }
    public DatabaseService Database => _database;
    public AppSettings Settings => _settings;
    public DownloadManagerService DownloadManager => _downloadManager;

    public event Action<double>? PlayerSpeedApplyRequested;

    public ObservableCollection<string> FavoriteVideoLists { get; } = [];
    public IReadOnlyList<UnifiedFormatOption> TcaFormats => SupportedFormatOptions.UnifiedFormats;
    public IReadOnlyList<int> TcaSearchLimits => SupportedFormatOptions.SearchLimits;

    public IReadOnlyList<string> TcaOutputNameModes =>
    [
        Loc["NamingNoNumbering"],
        Loc["NamingNoNumberingSubfolder"],
        Loc["NamingNumbered"],
        Loc["NamingNumberedSubfolder"]
    ];

    public UnifiedFormatOption TcaSelectedFormat
    {
        get => _tcaSelectedFormat;
        set
        {
            if (SetProperty(ref _tcaSelectedFormat, value) && value != null)
            {
                _settings.SelectedFormatId = value.Id;
                if (value.Kind == MediaDownloadKind.Audio) _settings.DefaultAudioFormat = value.Format.ToUpperInvariant();
                else if (!value.IsOriginal) _settings.DefaultVideoFormat = value.Format;
                _database.SaveSettings(_settings);
                OnPropertyChanged(nameof(IsTcaAudioSelected));
                OnPropertyChanged(nameof(IsTcaVideoSelected));
            }
        }
    }

    public bool IsTcaAudioSelected => TcaSelectedFormat.Kind == MediaDownloadKind.Audio && !TcaSelectedFormat.IsOriginal;
    public bool IsTcaVideoSelected => TcaSelectedFormat.Kind == MediaDownloadKind.Video && !TcaSelectedFormat.IsOriginal;

    public string TcaSelectedAudioBitrate
    {
        get => _tcaSelectedAudioBitrate;
        set
        {
            if (SetProperty(ref _tcaSelectedAudioBitrate, value) && !string.IsNullOrWhiteSpace(value))
            {
                _settings.DefaultAudioQuality = value;
                _database.SaveSettings(_settings);
            }
        }
    }

    public VideoResolutionOption TcaSelectedVideoResolution
    {
        get => _tcaSelectedVideoResolution;
        set
        {
            if (SetProperty(ref _tcaSelectedVideoResolution, value) && value != null)
            {
                _settings.DefaultVideoResolution = value.Id;
                _database.SaveSettings(_settings);
            }
        }
    }

    public int TcaOutputNameIndex
    {
        get => _tcaOutputNameIndex;
        set
        {
            var clamped = Math.Clamp(value, 0, 3);
            if (SetProperty(ref _tcaOutputNameIndex, clamped))
            {
                _settings.OutputNameComposition = (OutputNameComposition)clamped;
                _database.SaveSettings(_settings);
            }
        }
    }

    public bool TcaUseCustomFolder
    {
        get => _tcaUseCustomFolder;
        set
        {
            if (SetProperty(ref _tcaUseCustomFolder, value))
            {
                _settings.UseCustomDownloadFolder = value;
                _database.SaveSettings(_settings);
                OnPropertyChanged(nameof(EffectiveDownloadFolder));
            }
        }
    }

    public string EffectiveDownloadFolder =>
        TcaUseCustomFolder && !string.IsNullOrWhiteSpace(_settings.DownloadFolder)
            ? _settings.DownloadFolder
            : _paths.DefaultDownloadDirectory;

    public double PlayerSpeed
    {
        get => _playerSpeed;
        set
        {
            var clamped = Math.Round(Math.Clamp(value, 0.5, 2.5), 2);
            if (SetProperty(ref _playerSpeed, clamped))
            {
                _settings.PlayerSpeed = clamped;
                _database.SaveSettings(_settings);
                OnPropertyChanged(nameof(PlayerSpeedDisplay));
                PlayerSpeedApplyRequested?.Invoke(clamped);
            }
        }
    }

    public string PlayerSpeedDisplay => $"{PlayerSpeed:0.0}x";

    public string SelectedDownloadDetailText => SelectedDownload?.StatusDetailText ?? Loc["DownloadsEmptyHint"];

    private void InitializeTcaState()
    {
        _announcer.Enabled = _settings.ScreenReaderAnnouncements;
        _tcaSelectedFormat = SupportedFormatOptions.FindUnifiedFormat(_settings.SelectedFormatId);
        _tcaSelectedAudioBitrate = SupportedFormatOptions.AudioBitrates.Contains(_settings.DefaultAudioQuality)
            ? _settings.DefaultAudioQuality : "192";
        _tcaSelectedVideoResolution = SupportedFormatOptions.FindVideoResolution(_settings.DefaultVideoResolution);
        _tcaOutputNameIndex = (int)_settings.OutputNameComposition;
        _tcaUseCustomFolder = _settings.UseCustomDownloadFolder;
        _playerSpeed = Math.Clamp(_settings.PlayerSpeed, 0.5, 2.5);
        _searchResultLimit = Math.Clamp(_settings.SearchResultLimit, 10, 500);
        _selectedTabIndex = Math.Clamp(_settings.StartupTabIndex, 0, 3);

        ReloadVideoLists();
        _sound.Play(SoundCue.Startup);
    }

    public void ReloadVideoLists()
    {
        FavoriteVideoLists.Clear();
        foreach (var l in _database.GetVideoLists())
            FavoriteVideoLists.Add(l);
    }

    public void FilterFavoritesByTree(string category, string? listName = null)
    {
        _selectedFavoritesCategory = category;
        _selectedVideoListName = listName;
        Favorites.Clear();
        var items = category == "all"
            ? _database.GetFavorites(FavoritesFilter)
            : _database.GetFavorites(FavoritesFilter, category, listName);
        foreach (var f in items) Favorites.Add(f);
    }

    public void NotifySelectedDownloadChanged() => OnPropertyChanged(nameof(SelectedDownloadDetailText));

    public void SetCustomDownloadFolder(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath)) return;
        _settings.DownloadFolder = folderPath.Trim();
        _settings.UseCustomDownloadFolder = true;
        _tcaUseCustomFolder = true;
        SettingsDownloadFolder = _settings.DownloadFolder;
        _database.SaveSettings(_settings);
        OnPropertyChanged(nameof(TcaUseCustomFolder));
        OnPropertyChanged(nameof(EffectiveDownloadFolder));
        AnnounceAndSetStatus($"{Loc["TcaLocationCustom"]} {_settings.DownloadFolder}");
    }

    public void ResetDefaultDownloadFolder()
    {
        _settings.UseCustomDownloadFolder = false;
        _tcaUseCustomFolder = false;
        _database.SaveSettings(_settings);
        OnPropertyChanged(nameof(TcaUseCustomFolder));
        OnPropertyChanged(nameof(EffectiveDownloadFolder));
        AnnounceAndSetStatus($"{Loc["TcaLocationDefault"]} {_paths.DefaultDownloadDirectory}");
    }

    public void ApplySettingsChangesAfterDialog(bool languageChanged)
    {
        _database.SaveSettings(_settings);
        _announcer.Enabled = _settings.ScreenReaderAnnouncements;
        _downloadManager.UpdateConcurrency(_settings.MaxConcurrentDownloads);
        SettingsDownloadFolder = _settings.DownloadFolder;
        OnPropertyChanged(nameof(EffectiveDownloadFolder));

        if (languageChanged)
        {
            Loc.CurrentLanguage = _settings.Language;
            _settingsSelectedLanguage = LocalizationService.SupportedLanguages.FirstOrDefault(l => string.Equals(l.Code, _settings.Language, StringComparison.OrdinalIgnoreCase))
                                        ?? LocalizationService.SupportedLanguages[0];
            OnPropertyChanged(nameof(SettingsSelectedLanguage));
            OnPropertyChanged(nameof(TcaOutputNameModes));
            OnPropertyChanged(nameof(PlayerPlayPauseLabel));
            OnPropertyChanged(nameof(PlayerMuteLabel));
            OnPropertyChanged(nameof(DownloadsSummaryText));
            LanguageChanged?.Invoke();
        }
        AnnounceAndSetStatus(Loc["StatusSettingsSaved"]);
    }

    /// <summary>
    /// Enqueues a download using current TCA global settings (without stealing focus or switching tabs!).
    /// </summary>
    public void EnqueueWithTcaOptions(
        string url,
        string title,
        string author = "",
        string source = "YouTube",
        bool isPlaylist = false,
        bool isChannel = false,
        bool forceOriginal = false,
        string? customFormatId = null,
        string? subfolderOverride = null)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        var fmtOpt = TcaSelectedFormat;
        var targetDir = EffectiveDownloadFolder;
        if (!string.IsNullOrWhiteSpace(subfolderOverride))
        {
            var safeSub = string.Concat(subfolderOverride.Split(Path.GetInvalidFileNameChars())).Trim();
            if (!string.IsNullOrWhiteSpace(safeSub))
                targetDir = Path.Combine(targetDir, safeSub);
        }

        var detected = MediaSourceDetector.Detect(url);
        var resolvedSource = string.IsNullOrWhiteSpace(source) || source == "YouTube"
            ? (detected.Engine == DownloadEngineType.Invalid ? source : detected.PlatformName)
            : source;

        var item = new DownloadItem
        {
            Title = string.IsNullOrWhiteSpace(title) ? url : title,
            Author = author,
            Url = url.Trim(),
            Source = resolvedSource,
            EngineName = detected.EngineDisplayName,
            Kind = fmtOpt.Kind,
            Format = fmtOpt.Format,
            Quality = fmtOpt.Kind == MediaDownloadKind.Audio ? $"{TcaSelectedAudioBitrate}K" : TcaSelectedVideoResolution.Id,
            TargetDirectory = targetDir,
            IsPlaylist = isPlaylist,
            IsChannel = isChannel,
            IsOriginalFormat = forceOriginal || fmtOpt.IsOriginal,
            CustomFormatId = customFormatId ?? string.Empty,
            OutputNameMode = _settings.OutputNameComposition,
            ResumeIncomplete = _settings.ResumeIncompleteDownloads
        };

        _downloadManager.Enqueue(item);
        // Keep focus on user's current item! Only announce politely.
        AnnounceAndSetStatus($"{Loc["StatusDownloadStarted"]}: {item.Title}");
    }

    public async Task ExecuteSearchWithScopeAsync(SearchScope scope)
    {
        if (string.IsNullOrWhiteSpace(SearchQuery)) return;
        SelectedSearchScope = SearchScopes.FirstOrDefault(s => s.Scope == scope)
                              ?? new SearchScopeOption(scope, scope.ToString());
        _sound.Play(SoundCue.Waiting);
        IsBusy = true;
        try
        {
            AnnounceAndSetStatus(Loc["StatusSearching"]);
            var results = await _ytDlp.SearchAsync(SearchQuery, scope, _settings.SearchResultLimit, _settings.CookiesFilePath);
            SearchResults.Clear();
            foreach (var r in results) SearchResults.Add(r);
            if (SearchResults.Count > 0) SelectedSearchResult = SearchResults[0];
            AnnounceAndSetStatus(results.Count == 0
                ? Loc["StatusNoResults"]
                : string.Format(Loc["StatusSearchDone"], results.Count));
        }
        catch (Exception ex)
        {
            _sound.Play(SoundCue.DownloadError);
            AnnounceAndSetStatus($"Error: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void SetSearchResultLimit(int limit)
    {
        limit = Math.Clamp(limit, 10, 500);
        _settings.SearchResultLimit = limit;
        SearchResultLimit = limit;
        _database.SaveSettings(_settings);
        AnnounceAndSetStatus($"{Loc["SearchLimitLabel"]}: {limit}");
    }

    public void EnqueueWithExplicitFormat(
        string url,
        string title,
        MediaDownloadKind kind,
        string format,
        string quality,
        string author = "",
        string source = "YouTube",
        bool isPlaylist = false)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        var item = new DownloadItem
        {
            Title = string.IsNullOrWhiteSpace(title) ? url : title,
            Author = author,
            Url = url.Trim(),
            Source = source,
            Kind = kind,
            Format = format.Trim().ToLowerInvariant(),
            Quality = quality,
            TargetDirectory = EffectiveDownloadFolder,
            IsPlaylist = isPlaylist,
            OutputNameMode = _settings.OutputNameComposition,
            ResumeIncomplete = _settings.ResumeIncompleteDownloads
        };
        _downloadManager.Enqueue(item);
        AnnounceAndSetStatus($"{Loc["StatusDownloadStarted"]}: {item.Title} ({format.ToUpperInvariant()})");
    }

    private bool _usedTempPlaybackFallback;

    public async Task PlayViaLocalTempBufferAsync()
    {
        if (_usedTempPlaybackFallback || string.IsNullOrWhiteSpace(PlayerCurrentSource)) return;
        _usedTempPlaybackFallback = true;
        AnnounceAndSetStatus($"{Loc["PlayerLoadingStream"]}: {PlayerCurrentTitle}");
        var (localPath, err) = await _ytDlp.DownloadPlayableTempAudioAsync(PlayerCurrentSource, _settings.CookiesFilePath);
        if (!string.IsNullOrWhiteSpace(localPath) && File.Exists(localPath))
        {
            PlayerHasMedia = true;
            PlayerIsPlaying = true;
            PlayerStatusText = Loc["PlayerPlaying"];
            PlayerLoadRequested?.Invoke(new Uri(localPath, UriKind.Absolute), PlayerCurrentTitle, true);
            PlayerSpeedApplyRequested?.Invoke(PlayerSpeed);
            AnnounceAndSetStatus($"{Loc["PlayerPlaying"]}: {PlayerCurrentTitle}");
        }
        else
        {
            _sound.Play(SoundCue.DownloadError);
            AnnounceAndSetStatus($"Playback error: {err}");
        }
    }

    public async Task PlayUrlWithQualityAsync(string url, string title, string qualityTier = "best")
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        var detected = MediaSourceDetector.Detect(url);
        if (detected.Engine == DownloadEngineType.UnsupportedDrm)
        {
            AnnounceAndSetStatus(detected.Note);
            return;
        }
        if (YtDlpService.DetectUrlType(url) == UrlContentType.YouTubeClip)
        {
            AnnounceAndSetStatus(Loc["ErrorClipCannotPlay"]);
            return;
        }

        // Direct HTTP audio/video URLs play immediately without spawning yt-dlp
        if (detected.Engine == DownloadEngineType.DirectMediaHttp)
        {
            PlayerCurrentTitle = string.IsNullOrWhiteSpace(title) ? url : title;
            PlayerCurrentSource = url;
            PlayerHasMedia = true;
            PlayerIsPlaying = true;
            PlayerStatusText = Loc["PlayerPlaying"];
            PlayerLoadRequested?.Invoke(new Uri(url), PlayerCurrentTitle, true);
            PlayerSpeedApplyRequested?.Invoke(PlayerSpeed);
            AnnounceAndSetStatus($"{Loc["PlayerPlaying"]}: {PlayerCurrentTitle}");
            return;
        }

        _usedTempPlaybackFallback = false;
        _sound.Play(SoundCue.Waiting);
        IsBusy = true;
        try
        {
            AnnounceAndSetStatus($"{Loc["PlayerLoadingStream"]}: {title}");
            var (streamUrl, err) = await _ytDlp.ResolvePlayableStreamUrlAsync(url, audioOnly: false, _settings.CookiesFilePath, qualityTier);
            if (string.IsNullOrWhiteSpace(streamUrl))
            {
                // Automatic fallback to local buffered audio so playback works even on restricted streams
                PlayerCurrentTitle = string.IsNullOrWhiteSpace(title) ? url : title;
                PlayerCurrentSource = url;
                await PlayViaLocalTempBufferAsync();
                return;
            }
            PlayerCurrentTitle = string.IsNullOrWhiteSpace(title) ? url : title;
            PlayerCurrentSource = url;
            PlayerHasMedia = true;
            PlayerIsPlaying = true;
            PlayerStatusText = Loc["PlayerPlaying"];
            PlayerLoadRequested?.Invoke(new Uri(streamUrl), PlayerCurrentTitle, true);
            PlayerSpeedApplyRequested?.Invoke(PlayerSpeed);
            AnnounceAndSetStatus($"{Loc["PlayerPlaying"]}: {PlayerCurrentTitle}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void PlayerRewindByStep()
    {
        PlayerSeekDeltaRequested?.Invoke(-_settings.PlayerRewindSeconds);
        _announcer.Announce($"{Loc["PlayerRewind"]} {_settings.PlayerRewindSeconds}s");
    }

    public void PlayerForwardByStep()
    {
        PlayerSeekDeltaRequested?.Invoke(_settings.PlayerForwardSeconds);
        _announcer.Announce($"{Loc["PlayerForward"]} {_settings.PlayerForwardSeconds}s");
    }

    public void PlayerSpeedDown()
    {
        PlayerSpeed -= 0.1;
        _announcer.Announce($"{Loc["PlayerSpeedLabel"]} {PlayerSpeedDisplay}");
    }

    public void PlayerSpeedUp()
    {
        PlayerSpeed += 0.1;
        _announcer.Announce($"{Loc["PlayerSpeedLabel"]} {PlayerSpeedDisplay}");
    }

    public void AnnounceCurrentTab()
    {
        string tabName = SelectedTabIndex switch
        {
            0 => Loc["TcaTabUrl"],
            1 => Loc["TcaTabSearch"],
            2 => Loc["TcaTabDownloads"],
            3 => Loc["TcaTabFavorites"],
            _ => Loc["TcaTabUrl"]
        };
        _announcer.Announce(string.Format(Loc["AnnounceCurrentTab"], tabName), force: true);
    }

    public void AnnounceDownloadOptions()
    {
        string quality = IsTcaAudioSelected ? $"{TcaSelectedAudioBitrate} kbps" : TcaSelectedVideoResolution.DisplayName;
        string naming = TcaOutputNameModes[Math.Clamp(TcaOutputNameIndex, 0, 3)];
        _announcer.Announce($"{TcaSelectedFormat.DisplayName}, {quality}, {naming}, {EffectiveDownloadFolder}", force: true);
    }

    public void AnnounceDownloadStats()
    {
        if (Downloads.Count == 0)
        {
            _announcer.Announce(Loc["DownloadsEmptyHint"], force: true);
            return;
        }
        _announcer.Announce(
            $"{Loc["DownloadsActiveLabel"]}: {_downloadManager.ActiveCount}, " +
            $"{Loc["DownloadsQueuedLabel"]}: {_downloadManager.QueuedCount}, " +
            $"{Loc["DownloadsCompletedLabel"]}: {_downloadManager.CompletedCount}, " +
            $"{Loc["DownloadsFailedLabel"]}: {_downloadManager.FailedCount}",
            force: true);
    }

    public void AnnouncePlayerTime()
    {
        if (!PlayerHasMedia) { _announcer.Announce(Loc["PlayerNothingPlaying"], force: true); return; }
        _announcer.Announce($"{Loc["PlayerElapsedTime"]}: {FormatPlayerTime(PlayerPositionSeconds)} / {FormatPlayerTime(PlayerDurationSeconds)}", force: true);
    }

    public void AnnouncePlayerTitle()
    {
        if (!PlayerHasMedia) { _announcer.Announce(Loc["PlayerNothingPlaying"], force: true); return; }
        _announcer.Announce(PlayerCurrentTitle, force: true);
    }

    public void ToggleScreenReaderMessages()
    {
        _settings.ScreenReaderAnnouncements = !_settings.ScreenReaderAnnouncements;
        _announcer.Enabled = _settings.ScreenReaderAnnouncements;
        _database.SaveSettings(_settings);
        _announcer.Announce(_settings.ScreenReaderAnnouncements ? Loc["AnnounceMessagesEnabled"] : Loc["AnnounceMessagesDisabled"], force: true);
    }

    public void OpenInBrowserPublic(string url) => OpenUrlInBrowser(url);
    public void OpenFolderPublic(string path) => OpenFolderInExplorer(path);
    public Task CheckAppUpdatesPublicAsync() => CheckAppUpdatesAsync(showUpToDateDialog: false);
    public Task UpdateYtDlpPublicAsync() => UpdateYtDlpAsync();
}
