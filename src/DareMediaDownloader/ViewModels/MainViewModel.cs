using DareMediaDownloader.Models;
using DareMediaDownloader.Services;
using DareMediaDownloader.Views;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;

namespace DareMediaDownloader.ViewModels;

public sealed partial class MainViewModel : ViewModelBase
{
    public const int TabIdxUrl = 0;
    public const int TabIdxSearch = 1;
    public const int TabIdxDownloads = 2;
    public const int TabIdxFavorites = 3;

    // Legacy aliases retained for compatibility
    public const int TabIdxHome = 0;
    public const int TabIdxAudio = 0;
    public const int TabIdxVideo = 0;
    public const int TabIdxPlaylists = 1;
    public const int TabIdxPlayer = 0;
    public const int TabIdxHistory = 2;
    public const int TabIdxSettings = 0;
    public const int TabIdxUpdates = 0;
    public const int TabIdxChangelog = 0;
    public const int TabIdxStats = 0;
    public const int TabIdxHelp = 0;

    private readonly PortablePathService _paths;
    private readonly DatabaseService _database;
    private readonly YtDlpService _ytDlp;
    private readonly YouTubeComponentUpdaterService _ytUpdater;
    private readonly DownloadManagerService _downloadManager;
    private readonly UpdateCheckService _updateChecker;
    private readonly GitHubStatsService _statsService;
    private readonly ChangelogService _changelogService;
    private readonly AccessibilityAnnouncer _announcer;
    private AppSettings _settings;

    private int _selectedTabIndex;
    private string _statusMessage = "Spremno za rad.";
    private bool _isBusy;

    // Home Tab
    private string _quickInput = string.Empty;

    // Search Tab
    private string _searchQuery = string.Empty;
    private SearchScopeOption _selectedSearchScope;
    private int _searchResultLimit = 20;
    private MediaSearchResult? _selectedSearchResult;
    private AudioFormatPreset _searchAudioPreset;
    private VideoFormatOption _searchVideoFormat;
    private VideoResolutionOption _searchVideoResolution;

    // Audio Tab
    private string _audioUrlInput = string.Empty;
    private AudioFormatPreset _selectedAudioPreset;
    private bool _audioIsPlaylist;
    private string _audioInspectedInfo = "Unesite URL ili naziv pesme i kliknite Analiziraj link da biste videli naziv i detalje pre preuzimanja.";
    private string _lastInspectedAudioTitle = string.Empty;
    private string _lastInspectedAudioUrl = string.Empty;

    // Video Tab
    private string _videoUrlInput = string.Empty;
    private VideoFormatOption _selectedVideoFormat;
    private VideoResolutionOption _selectedVideoResolution;
    private bool _videoExtractAudioOnly;
    private bool _videoIsPlaylist;
    private string _videoInspectedInfo = "Unesite URL videa i kliknite Analiziraj link da biste videli naziv i detalje pre preuzimanja.";
    private string _lastInspectedVideoTitle = string.Empty;
    private string _lastInspectedVideoUrl = string.Empty;

    // Playlist Tab
    private string _playlistInput = string.Empty;
    private string _playlistStatusInfo = "Unesite URL plejliste ili naziv izvođača.";
    private MediaSearchResult? _selectedPlaylistItem;
    private bool _playlistDownloadAsAudio = true;
    private AudioFormatPreset _playlistAudioPreset;
    private VideoFormatOption _playlistVideoFormat;
    private VideoResolutionOption _playlistVideoResolution;

    // Downloads Tab
    private DownloadItem? _selectedDownload;

    // Built-in Media Player Tab
    private string _playerCurrentTitle = "Nema učitanog sadržaja";
    private string _playerCurrentAuthor = string.Empty;
    private string _playerCurrentSource = string.Empty;
    private string _playerStatusText = "Zaustavljeno";
    private bool _playerIsPlaying;
    private bool _playerIsMuted;
    private int _playerVolume = AppSettings.DefaultPlayerVolume;
    private double _playerPositionSeconds;
    private double _playerDurationSeconds;
    private bool _playerHasMedia;

    // Favorites Tab
    private string _favoritesFilter = string.Empty;
    private FavoriteItem? _selectedFavoriteItem;

    // History Tab
    private string _historyFilter = string.Empty;
    private HistoryItem? _selectedHistoryItem;

    // Settings Tab
    private string _settingsDownloadFolder = string.Empty;
    private string _settingsAudioFormat = "MP3";
    private string _settingsAudioQuality = "192";
    private string _settingsVideoFormat = "mp4";
    private string _settingsVideoResolution = "1080p";
    private int _settingsMaxConcurrentDownloads = 2;
    private LanguageOption _settingsSelectedLanguage;
    private bool _settingsAutoCheckUpdates = true;
    private bool _settingsAutoUpdateYouTubeComponents = true;
    private bool _settingsSaveDownloadHistory = true;
    private string _settingsCookiesFilePath = string.Empty;

    // Updates, Changelog, Stats, Help
    private string _ytDlpVersion = "...";
    private string _ytComponentStatusText = "Provera YouTube komponente (yt-dlp)...";
    private string _ffmpegStatus = "...";
    private string _updateStatusText = string.Empty;
    private UpdateInfo? _latestUpdateInfo;
    private string _latestCheckedVersionDisplay = UpdateCheckService.CurrentAppVersion;
    private string _latestReleaseNotesDisplay = string.Empty;
    private bool _canApplyUpdate;

    private ChangelogEntry? _selectedChangelogEntry;
    private string _changelogStatusNote = string.Empty;
    private GitHubStatsInfo _statsInfo = new();

    public event Action? LanguageChanged;

    // Events for MediaElement host in MainWindow
    public event Action<Uri, string, bool>? PlayerLoadRequested;
    public event Action? PlayerPlayRequested;
    public event Action? PlayerPauseRequested;
    public event Action? PlayerStopRequested;
    public event Action<double>? PlayerSeekDeltaRequested;
    public event Action<double>? PlayerSeekAbsoluteRequested;
    public event Action<double, bool>? PlayerVolumeApplyRequested;

    public LocalizationService Loc { get; } = new();
    public ObservableCollection<MediaSearchResult> SearchResults { get; } = [];
    public ObservableCollection<MediaSearchResult> PlaylistItems { get; } = [];
    public ObservableCollection<DownloadItem> Downloads => _downloadManager.Downloads;
    public ObservableCollection<FavoriteItem> Favorites { get; } = [];
    public ObservableCollection<HistoryItem> HistoryItems { get; } = [];
    public ObservableCollection<ChangelogEntry> ChangelogEntries { get; } = [];
    public ObservableCollection<ReleaseAssetStat> StatsAssets { get; } = [];

    public IReadOnlyList<AudioFormatPreset> AudioPresets => SupportedFormatOptions.AudioPresets;
    public IReadOnlyList<string> AudioFormatNames => SupportedFormatOptions.AudioFormatNames;
    public IReadOnlyList<string> AudioBitrates => SupportedFormatOptions.AudioBitrates;
    public IReadOnlyList<VideoFormatOption> VideoFormats => SupportedFormatOptions.VideoFormats;
    public IReadOnlyList<VideoResolutionOption> VideoResolutions => SupportedFormatOptions.VideoResolutions;
    public IReadOnlyList<int> SearchLimitOptions { get; } = [10, 20, 30, 50];
    public IReadOnlyList<int> ConcurrencyOptions { get; } = [1, 2, 3, 4, 5];
    public IReadOnlyList<LanguageOption> LanguageOptions => LocalizationService.SupportedLanguages;

    public IReadOnlyList<SearchScopeOption> SearchScopes { get; } =
    [
        new(SearchScope.YouTubeVideosAndPlaylists, "YouTube – Video & Playlists"),
        new(SearchScope.YouTubeVideosOnly, "YouTube – Video / Audio"),
        new(SearchScope.YouTubePlaylistsOnly, "YouTube – Playlists"),
        new(SearchScope.SoundCloud, "SoundCloud – Audio")
    ];

    public string AppVersion => UpdateCheckService.CurrentAppVersion;
    public string EditionModeDisplay => UpdateCheckService.IsInstalledEdition(_paths.BaseDirectory)
        ? "Installed (Windows Setup x64)"
        : "Portable (Self-Contained x64)";
    public string RepositoryUrl => UpdateCheckService.RepositoryHtmlUrl;
    public string DataStorageInfo => _paths.IsPortableDataMode
        ? $"Portable data: {_paths.DataDirectory} | Tools: {_paths.ManagedToolsDirectory}"
        : $"User data: {_paths.DataDirectory} | Tools: {_paths.ManagedToolsDirectory}";

    public bool IsLicenseAccepted => _settings.LicenseAccepted;

    public int SelectedTabIndex { get => _selectedTabIndex; set => SetProperty(ref _selectedTabIndex, value); }
    public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }
    public bool IsBusy { get => _isBusy; set => SetProperty(ref _isBusy, value); }

    public string QuickInput
    {
        get => _quickInput;
        set
        {
            if (SetProperty(ref _quickInput, value))
                OnQuickInputChanged(value);
        }
    }

    public string SearchQuery { get => _searchQuery; set => SetProperty(ref _searchQuery, value); }
    public SearchScopeOption SelectedSearchScope { get => _selectedSearchScope; set => SetProperty(ref _selectedSearchScope, value); }
    public int SearchResultLimit { get => _searchResultLimit; set => SetProperty(ref _searchResultLimit, value); }
    public MediaSearchResult? SelectedSearchResult
    {
        get => _selectedSearchResult;
        set
        {
            if (SetProperty(ref _selectedSearchResult, value))
                OnPropertyChanged(nameof(SelectedSearchPreviewText));
        }
    }
    public string SelectedSearchPreviewText => SelectedSearchResult == null
        ? Loc["InfoSelectItemHint"]
        : $"{Loc["ColTitle"]}: {SelectedSearchResult.Title}  |  {SelectedSearchResult.DetailsSummary}" +
          (string.IsNullOrWhiteSpace(SelectedSearchResult.FileSizeEstimate) ? "" : $"  |  {SelectedSearchResult.FileSizeEstimate}");

    public AudioFormatPreset SearchAudioPreset { get => _searchAudioPreset; set => SetProperty(ref _searchAudioPreset, value); }
    public VideoFormatOption SearchVideoFormat { get => _searchVideoFormat; set => SetProperty(ref _searchVideoFormat, value); }
    public VideoResolutionOption SearchVideoResolution { get => _searchVideoResolution; set => SetProperty(ref _searchVideoResolution, value); }

    public string AudioUrlInput { get => _audioUrlInput; set => SetProperty(ref _audioUrlInput, value); }
    public AudioFormatPreset SelectedAudioPreset { get => _selectedAudioPreset; set => SetProperty(ref _selectedAudioPreset, value); }
    public bool AudioIsPlaylist { get => _audioIsPlaylist; set => SetProperty(ref _audioIsPlaylist, value); }
    public string AudioInspectedInfo { get => _audioInspectedInfo; set => SetProperty(ref _audioInspectedInfo, value); }

    public string VideoUrlInput { get => _videoUrlInput; set => SetProperty(ref _videoUrlInput, value); }
    public VideoFormatOption SelectedVideoFormat { get => _selectedVideoFormat; set => SetProperty(ref _selectedVideoFormat, value); }
    public VideoResolutionOption SelectedVideoResolution { get => _selectedVideoResolution; set => SetProperty(ref _selectedVideoResolution, value); }
    public bool VideoExtractAudioOnly { get => _videoExtractAudioOnly; set => SetProperty(ref _videoExtractAudioOnly, value); }
    public bool VideoIsPlaylist { get => _videoIsPlaylist; set => SetProperty(ref _videoIsPlaylist, value); }
    public string VideoInspectedInfo { get => _videoInspectedInfo; set => SetProperty(ref _videoInspectedInfo, value); }

    public string PlaylistInput { get => _playlistInput; set => SetProperty(ref _playlistInput, value); }
    public string PlaylistStatusInfo { get => _playlistStatusInfo; set => SetProperty(ref _playlistStatusInfo, value); }
    public MediaSearchResult? SelectedPlaylistItem
    {
        get => _selectedPlaylistItem;
        set
        {
            if (SetProperty(ref _selectedPlaylistItem, value))
                OnPropertyChanged(nameof(SelectedPlaylistPreviewText));
        }
    }
    public string SelectedPlaylistPreviewText => SelectedPlaylistItem == null
        ? Loc["InfoSelectItemHint"]
        : $"{Loc["ColTitle"]}: {SelectedPlaylistItem.Title}  |  {SelectedPlaylistItem.DetailsSummary}";

    public bool PlaylistDownloadAsAudio { get => _playlistDownloadAsAudio; set => SetProperty(ref _playlistDownloadAsAudio, value); }
    public AudioFormatPreset PlaylistAudioPreset { get => _playlistAudioPreset; set => SetProperty(ref _playlistAudioPreset, value); }
    public VideoFormatOption PlaylistVideoFormat { get => _playlistVideoFormat; set => SetProperty(ref _playlistVideoFormat, value); }
    public VideoResolutionOption PlaylistVideoResolution { get => _playlistVideoResolution; set => SetProperty(ref _playlistVideoResolution, value); }

    public DownloadItem? SelectedDownload { get => _selectedDownload; set => SetProperty(ref _selectedDownload, value); }
    public string DownloadsSummaryText =>
        $"{Loc["DownloadsActiveLabel"]}: {_downloadManager.ActiveCount} / {_settings.MaxConcurrentDownloads}  |  " +
        $"{Loc["DownloadsQueuedLabel"]}: {_downloadManager.QueuedCount}  |  " +
        $"{Loc["DownloadsCompletedLabel"]}: {_downloadManager.CompletedCount}";

    // Media Player properties
    public string PlayerCurrentTitle { get => _playerCurrentTitle; set => SetProperty(ref _playerCurrentTitle, value); }
    public string PlayerCurrentAuthor { get => _playerCurrentAuthor; set => SetProperty(ref _playerCurrentAuthor, value); }
    public string PlayerCurrentSource { get => _playerCurrentSource; set => SetProperty(ref _playerCurrentSource, value); }
    public string PlayerStatusText { get => _playerStatusText; set => SetProperty(ref _playerStatusText, value); }
    public bool PlayerHasMedia { get => _playerHasMedia; set => SetProperty(ref _playerHasMedia, value); }

    public bool PlayerIsPlaying
    {
        get => _playerIsPlaying;
        set
        {
            if (SetProperty(ref _playerIsPlaying, value))
                OnPropertyChanged(nameof(PlayerPlayPauseLabel));
        }
    }
    public string PlayerPlayPauseLabel => PlayerIsPlaying ? Loc["PlayerPause"] : Loc["PlayerPlay"];

    public bool PlayerIsMuted
    {
        get => _playerIsMuted;
        set
        {
            if (SetProperty(ref _playerIsMuted, value))
            {
                OnPropertyChanged(nameof(PlayerMuteLabel));
                PlayerVolumeApplyRequested?.Invoke(_playerVolume / 100.0, _playerIsMuted);
            }
        }
    }
    public string PlayerMuteLabel => PlayerIsMuted ? Loc["PlayerUnmute"] : Loc["PlayerMute"];

    public int PlayerVolume
    {
        get => _playerVolume;
        set
        {
            var clamped = Math.Clamp(value, 0, 100);
            if (SetProperty(ref _playerVolume, clamped))
            {
                OnPropertyChanged(nameof(PlayerVolumeDisplay));
                _settings.PlayerVolume = clamped;
                _database.SaveSettings(_settings);
                PlayerVolumeApplyRequested?.Invoke(clamped / 100.0, _playerIsMuted);
            }
        }
    }
    public string PlayerVolumeDisplay => $"{PlayerVolume}%";

    public double PlayerPositionSeconds
    {
        get => _playerPositionSeconds;
        set
        {
            if (SetProperty(ref _playerPositionSeconds, Math.Max(0, value)))
                OnPropertyChanged(nameof(PlayerTimeDisplay));
        }
    }

    public double PlayerDurationSeconds
    {
        get => _playerDurationSeconds;
        set
        {
            if (SetProperty(ref _playerDurationSeconds, Math.Max(0, value)))
                OnPropertyChanged(nameof(PlayerTimeDisplay));
        }
    }

    public string PlayerTimeDisplay => $"{FormatPlayerTime(PlayerPositionSeconds)} / {FormatPlayerTime(PlayerDurationSeconds)}";

    // Favorites properties
    public string FavoritesFilter
    {
        get => _favoritesFilter;
        set
        {
            if (SetProperty(ref _favoritesFilter, value))
                LoadFavorites();
        }
    }
    public FavoriteItem? SelectedFavoriteItem { get => _selectedFavoriteItem; set => SetProperty(ref _selectedFavoriteItem, value); }

    // History properties
    public string HistoryFilter
    {
        get => _historyFilter;
        set
        {
            if (SetProperty(ref _historyFilter, value))
                LoadHistory();
        }
    }
    public HistoryItem? SelectedHistoryItem { get => _selectedHistoryItem; set => SetProperty(ref _selectedHistoryItem, value); }

    // Settings properties
    public string SettingsDownloadFolder { get => _settingsDownloadFolder; set => SetProperty(ref _settingsDownloadFolder, value); }
    public string SettingsAudioFormat { get => _settingsAudioFormat; set => SetProperty(ref _settingsAudioFormat, value); }
    public string SettingsAudioQuality { get => _settingsAudioQuality; set => SetProperty(ref _settingsAudioQuality, value); }
    public string SettingsVideoFormat { get => _settingsVideoFormat; set => SetProperty(ref _settingsVideoFormat, value); }
    public string SettingsVideoResolution { get => _settingsVideoResolution; set => SetProperty(ref _settingsVideoResolution, value); }
    public int SettingsMaxConcurrentDownloads { get => _settingsMaxConcurrentDownloads; set => SetProperty(ref _settingsMaxConcurrentDownloads, value); }
    public LanguageOption SettingsSelectedLanguage
    {
        get => _settingsSelectedLanguage;
        set
        {
            if (SetProperty(ref _settingsSelectedLanguage, value) && value != null)
            {
                Loc.CurrentLanguage = value.Code;
                _settings.Language = value.Code;
                _database.SaveSettings(_settings);
                OnPropertyChanged(nameof(PlayerPlayPauseLabel));
                OnPropertyChanged(nameof(PlayerMuteLabel));
                OnPropertyChanged(nameof(DownloadsSummaryText));
                OnPropertyChanged(nameof(SelectedSearchPreviewText));
                OnPropertyChanged(nameof(SelectedPlaylistPreviewText));
                LanguageChanged?.Invoke();
                AnnounceAndSetStatus($"{Loc["SettingsLanguageLabel"].Replace("_", "")} {value.NativeName}");
            }
        }
    }
    public bool SettingsAutoCheckUpdates { get => _settingsAutoCheckUpdates; set => SetProperty(ref _settingsAutoCheckUpdates, value); }
    public bool SettingsAutoUpdateYouTubeComponents { get => _settingsAutoUpdateYouTubeComponents; set => SetProperty(ref _settingsAutoUpdateYouTubeComponents, value); }
    public bool SettingsSaveDownloadHistory { get => _settingsSaveDownloadHistory; set => SetProperty(ref _settingsSaveDownloadHistory, value); }
    public string SettingsCookiesFilePath { get => _settingsCookiesFilePath; set => SetProperty(ref _settingsCookiesFilePath, value); }

    public string YtDlpVersion { get => _ytDlpVersion; set => SetProperty(ref _ytDlpVersion, value); }
    public string YtComponentStatusText { get => _ytComponentStatusText; set => SetProperty(ref _ytComponentStatusText, value); }
    public string FfmpegStatus { get => _ffmpegStatus; set => SetProperty(ref _ffmpegStatus, value); }
    public string UpdateStatusText { get => _updateStatusText; set => SetProperty(ref _updateStatusText, value); }
    public string LatestCheckedVersionDisplay { get => _latestCheckedVersionDisplay; set => SetProperty(ref _latestCheckedVersionDisplay, value); }
    public string LatestReleaseNotesDisplay { get => _latestReleaseNotesDisplay; set => SetProperty(ref _latestReleaseNotesDisplay, value); }
    public bool CanApplyUpdate { get => _canApplyUpdate; set => SetProperty(ref _canApplyUpdate, value); }

    public ChangelogEntry? SelectedChangelogEntry { get => _selectedChangelogEntry; set => SetProperty(ref _selectedChangelogEntry, value); }
    public string ChangelogStatusNote { get => _changelogStatusNote; set => SetProperty(ref _changelogStatusNote, value); }

    public GitHubStatsInfo StatsInfo
    {
        get => _statsInfo;
        set
        {
            if (SetProperty(ref _statsInfo, value))
            {
                StatsAssets.Clear();
                foreach (var a in value.Assets)
                    StatsAssets.Add(a);
            }
        }
    }

    // Commands
    public ICommand QuickSearchCommand { get; }
    public ICommand QuickDownloadAudioCommand { get; }
    public ICommand QuickDownloadVideoCommand { get; }
    public ICommand SearchCommand { get; }
    public ICommand DownloadSearchAudioCommand { get; }
    public ICommand DownloadSearchVideoCommand { get; }
    public ICommand DownloadSearchWithFormatCommand { get; }
    public ICommand QueueSearchAudioCommand { get; }
    public ICommand QueueSearchVideoCommand { get; }
    public ICommand PlaySearchItemCommand { get; }
    public ICommand AddSearchToFavoritesCommand { get; }
    public ICommand CopySearchLinkCommand { get; }
    public ICommand ShowSearchInfoCommand { get; }
    public ICommand OpenSearchItemAsPlaylistCommand { get; }
    public ICommand SelectAllSearchCommand { get; }
    public ICommand ClearSearchSelectionCommand { get; }

    public ICommand InspectAudioUrlCommand { get; }
    public ICommand DownloadAudioTabCommand { get; }

    public ICommand InspectVideoUrlCommand { get; }
    public ICommand DownloadVideoTabCommand { get; }

    public ICommand LoadPlaylistCommand { get; }
    public ICommand SelectAllPlaylistCommand { get; }
    public ICommand ClearPlaylistSelectionCommand { get; }
    public ICommand DownloadSelectedPlaylistCommand { get; }
    public ICommand DownloadEntirePlaylistCommand { get; }
    public ICommand DownloadPlaylistWithFormatCommand { get; }
    public ICommand PlayPlaylistItemCommand { get; }
    public ICommand AddPlaylistToFavoritesCommand { get; }
    public ICommand CopyPlaylistLinkCommand { get; }
    public ICommand ShowPlaylistInfoCommand { get; }

    public ICommand PauseDownloadCommand { get; }
    public ICommand ResumeDownloadCommand { get; }
    public ICommand CancelDownloadCommand { get; }
    public ICommand RetryDownloadCommand { get; }
    public ICommand PauseAllDownloadsCommand { get; }
    public ICommand ResumeAllDownloadsCommand { get; }
    public ICommand RetryAllFailedDownloadsCommand { get; }
    public ICommand PlayDownloadItemCommand { get; }
    public ICommand OpenDownloadFolderCommand { get; }
    public ICommand ClearCompletedDownloadsCommand { get; }

    // Player Commands
    public ICommand PlayerOpenFileCommand { get; }
    public ICommand PlayerPlayPauseCommand { get; }
    public ICommand PlayerStopCommand { get; }
    public ICommand PlayerRewindCommand { get; }
    public ICommand PlayerForwardCommand { get; }
    public ICommand PlayerToggleMuteCommand { get; }
    public ICommand PlayerVolumeDownCommand { get; }
    public ICommand PlayerVolumeUpCommand { get; }
    public ICommand PlayerAddCurrentToFavoritesCommand { get; }

    // Favorites Commands
    public ICommand RefreshFavoritesCommand { get; }
    public ICommand PlayFavoriteItemCommand { get; }
    public ICommand DownloadFavoriteAudioCommand { get; }
    public ICommand DownloadFavoriteVideoCommand { get; }
    public ICommand DownloadFavoriteWithFormatCommand { get; }
    public ICommand CopyFavoriteLinkCommand { get; }
    public ICommand ShowFavoriteInfoCommand { get; }
    public ICommand RemoveFavoriteCommand { get; }
    public ICommand ClearFavoritesCommand { get; }

    // History Commands
    public ICommand RefreshHistoryCommand { get; }
    public ICommand PlayHistoryItemCommand { get; }
    public ICommand AddHistoryToFavoritesCommand { get; }
    public ICommand OpenHistoryFolderCommand { get; }
    public ICommand RedownloadHistoryCommand { get; }
    public ICommand DownloadHistoryWithFormatCommand { get; }
    public ICommand DeleteHistoryItemCommand { get; }
    public ICommand ClearHistoryCommand { get; }

    // Settings & Updates Commands
    public ICommand BrowseDownloadFolderCommand { get; }
    public ICommand BrowseCookiesFileCommand { get; }
    public ICommand SaveSettingsCommand { get; }
    public ICommand ResetSettingsCommand { get; }

    public ICommand CheckAppUpdatesCommand { get; }
    public ICommand ApplyAppUpdateCommand { get; }
    public ICommand UpdateYtDlpCommand { get; }
    public ICommand RefreshChangelogCommand { get; }
    public ICommand CopyChangelogNotesCommand { get; }
    public ICommand OpenDownloadsRootCommand { get; }
    public ICommand RefreshStatsCommand { get; }
    public ICommand OpenGitHubRepoCommand { get; }
    public ICommand OpenLicenseWindowCommand { get; }

    public MainViewModel(
        PortablePathService paths,
        DatabaseService database,
        YtDlpService ytDlp,
        AccessibilityAnnouncer announcer)
    {
        _paths = paths;
        _database = database;
        _ytDlp = ytDlp;
        _ytUpdater = new YouTubeComponentUpdaterService(_paths);
        _announcer = announcer;
        _sound = new SoundFeedbackService(() => _settings);
        _ffmpegService = new FfmpegConversionService(_paths);
        _multiSource = new MultiSourceDownloadService(_ytDlp, _ffmpegService);
        _updateChecker = new UpdateCheckService();
        _statsService = new GitHubStatsService(_database);
        _changelogService = new ChangelogService(_database);

        _settings = _database.LoadSettings(_paths.DefaultDownloadDirectory);
        if (!_settings.LicenseAccepted && File.Exists(Path.Combine(_paths.BaseDirectory, "license_accepted.flag")))
        {
            _settings.LicenseAccepted = true;
            _database.SaveSettings(_settings);
        }

        _settingsSelectedLanguage = ResolveLanguageOption(_settings.Language);
        _playerVolume = Math.Clamp(_settings.PlayerVolume, 0, 100);
        ApplySettingsToUi();

        _selectedSearchScope = SearchScopes[0];
        _searchAudioPreset = SupportedFormatOptions.FindAudioPreset(_settings.DefaultAudioFormat, _settings.DefaultAudioQuality);
        _searchVideoFormat = SupportedFormatOptions.FindVideoFormat(_settings.DefaultVideoFormat);
        _searchVideoResolution = SupportedFormatOptions.FindVideoResolution(_settings.DefaultVideoResolution);

        _selectedAudioPreset = _searchAudioPreset;
        _selectedVideoFormat = _searchVideoFormat;
        _selectedVideoResolution = _searchVideoResolution;

        _playlistAudioPreset = _searchAudioPreset;
        _playlistVideoFormat = _searchVideoFormat;
        _playlistVideoResolution = _searchVideoResolution;

        _downloadManager = new DownloadManagerService(_ytDlp, _database, () => _settings, AnnounceAndSetStatus, _ytUpdater, _sound, _multiSource);
        _downloadManager.HistoryUpdated += () => Application.Current?.Dispatcher.BeginInvoke(LoadHistory);
        _downloadManager.YtDlpVersionUpdated += ver => Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            YtDlpVersion = ver;
            YtComponentStatusText = $"YouTube component yt-dlp updated to {ver}.";
        });
        _downloadManager.CountsChanged += () => Application.Current?.Dispatcher.BeginInvoke(() =>
            OnPropertyChanged(nameof(DownloadsSummaryText)));

        InitializeTcaState();

        // Commands
        QuickSearchCommand = new AsyncRelayCommand(QuickSearchAsync);
        QuickDownloadAudioCommand = new RelayCommand(() => QuickDownload(MediaDownloadKind.Audio));
        QuickDownloadVideoCommand = new RelayCommand(() => QuickDownload(MediaDownloadKind.Video));

        SearchCommand = new AsyncRelayCommand(ExecuteSearchAsync);
        DownloadSearchAudioCommand = new RelayCommand(() => DownloadFromSearch(MediaDownloadKind.Audio, switchTab: true));
        DownloadSearchVideoCommand = new RelayCommand(() => DownloadFromSearch(MediaDownloadKind.Video, switchTab: true));
        DownloadSearchWithFormatCommand = new RelayCommand(p => DownloadSearchWithSpecificFormat(p as string));
        QueueSearchAudioCommand = new RelayCommand(() => DownloadFromSearch(MediaDownloadKind.Audio, switchTab: false));
        QueueSearchVideoCommand = new RelayCommand(() => DownloadFromSearch(MediaDownloadKind.Video, switchTab: false));
        PlaySearchItemCommand = new AsyncRelayCommand(() => PlayMediaSearchResultAsync(SelectedSearchResult));
        AddSearchToFavoritesCommand = new RelayCommand(() => AddSearchResultToFavorites(SelectedSearchResult));
        CopySearchLinkCommand = new RelayCommand(() => CopyItemLink(SelectedSearchResult));
        ShowSearchInfoCommand = new RelayCommand(() => ShowItemDetails(SelectedSearchResult));
        OpenSearchItemAsPlaylistCommand = new AsyncRelayCommand(OpenSelectedSearchPlaylistAsync);
        SelectAllSearchCommand = new RelayCommand(() => SetAllSelection(SearchResults, true, Loc["BtnSelectAll"]));
        ClearSearchSelectionCommand = new RelayCommand(() => SetAllSelection(SearchResults, false, Loc["BtnClearSelection"]));

        InspectAudioUrlCommand = new AsyncRelayCommand(() => InspectUrlForTabAsync(AudioUrlInput, isAudioTab: true));
        DownloadAudioTabCommand = new RelayCommand(DownloadFromAudioTab);

        InspectVideoUrlCommand = new AsyncRelayCommand(() => InspectUrlForTabAsync(VideoUrlInput, isAudioTab: false));
        DownloadVideoTabCommand = new RelayCommand(DownloadFromVideoTab);

        LoadPlaylistCommand = new AsyncRelayCommand(LoadPlaylistAsync);
        SelectAllPlaylistCommand = new RelayCommand(() => SetAllSelection(PlaylistItems, true, Loc["BtnSelectAll"]));
        ClearPlaylistSelectionCommand = new RelayCommand(() => SetAllSelection(PlaylistItems, false, Loc["BtnClearSelection"]));
        DownloadSelectedPlaylistCommand = new RelayCommand(DownloadSelectedPlaylistItems);
        DownloadEntirePlaylistCommand = new RelayCommand(DownloadEntirePlaylist);
        DownloadPlaylistWithFormatCommand = new RelayCommand(p => DownloadPlaylistWithSpecificFormat(p as string));
        PlayPlaylistItemCommand = new AsyncRelayCommand(() => PlayMediaSearchResultAsync(SelectedPlaylistItem));
        AddPlaylistToFavoritesCommand = new RelayCommand(() => AddSearchResultToFavorites(SelectedPlaylistItem));
        CopyPlaylistLinkCommand = new RelayCommand(() => CopyItemLink(SelectedPlaylistItem));
        ShowPlaylistInfoCommand = new RelayCommand(() => ShowItemDetails(SelectedPlaylistItem));

        PauseDownloadCommand = new RelayCommand(() => { if (SelectedDownload != null) _downloadManager.Pause(SelectedDownload); });
        ResumeDownloadCommand = new RelayCommand(() => { if (SelectedDownload != null) _downloadManager.Resume(SelectedDownload); });
        CancelDownloadCommand = new RelayCommand(() => { if (SelectedDownload != null) _downloadManager.Cancel(SelectedDownload); });
        RetryDownloadCommand = new RelayCommand(() => { if (SelectedDownload != null) _downloadManager.Retry(SelectedDownload); });
        PauseAllDownloadsCommand = new RelayCommand(() => _downloadManager.PauseAll());
        ResumeAllDownloadsCommand = new RelayCommand(() => _downloadManager.ResumeAll());
        RetryAllFailedDownloadsCommand = new RelayCommand(() => _downloadManager.RetryAllFailed());
        PlayDownloadItemCommand = new AsyncRelayCommand(PlaySelectedDownloadAsync);
        OpenDownloadFolderCommand = new RelayCommand(OpenSelectedDownloadFolder);
        ClearCompletedDownloadsCommand = new RelayCommand(() =>
        {
            var count = _downloadManager.ClearCompleted();
            AnnounceAndSetStatus($"{Loc["BtnClearCompleted"]}: {count}.");
        });

        // Player Commands
        PlayerOpenFileCommand = new RelayCommand(OpenLocalMediaFile);
        PlayerPlayPauseCommand = new RelayCommand(TogglePlayerPlayPause);
        PlayerStopCommand = new RelayCommand(StopPlayer);
        PlayerRewindCommand = new RelayCommand(() => SeekPlayerDelta(-10));
        PlayerForwardCommand = new RelayCommand(() => SeekPlayerDelta(10));
        PlayerToggleMuteCommand = new RelayCommand(() =>
        {
            PlayerIsMuted = !PlayerIsMuted;
            AnnounceAndSetStatus(PlayerIsMuted ? Loc["PlayerMute"] : $"{Loc["PlayerVolumeLabel"].Replace("_", "")} {PlayerVolume}%");
        });
        PlayerVolumeDownCommand = new RelayCommand(() =>
        {
            PlayerVolume = Math.Max(0, PlayerVolume - 5);
            AnnounceAndSetStatus($"{Loc["PlayerVolumeLabel"].Replace("_", "")} {PlayerVolume}%");
        });
        PlayerVolumeUpCommand = new RelayCommand(() =>
        {
            PlayerVolume = Math.Min(100, PlayerVolume + 5);
            AnnounceAndSetStatus($"{Loc["PlayerVolumeLabel"].Replace("_", "")} {PlayerVolume}%");
        });
        PlayerAddCurrentToFavoritesCommand = new RelayCommand(AddCurrentPlayerTrackToFavorites);

        // Favorites Commands
        RefreshFavoritesCommand = new RelayCommand(LoadFavorites);
        PlayFavoriteItemCommand = new AsyncRelayCommand(PlaySelectedFavoriteAsync);
        DownloadFavoriteAudioCommand = new RelayCommand(() => DownloadSelectedFavorite(MediaDownloadKind.Audio));
        DownloadFavoriteVideoCommand = new RelayCommand(() => DownloadSelectedFavorite(MediaDownloadKind.Video));
        DownloadFavoriteWithFormatCommand = new RelayCommand(p => DownloadFavoriteWithSpecificFormat(p as string));
        CopyFavoriteLinkCommand = new RelayCommand(() =>
        {
            if (SelectedFavoriteItem == null || string.IsNullOrWhiteSpace(SelectedFavoriteItem.Url)) return;
            try
            {
                Clipboard.SetText(SelectedFavoriteItem.Url);
                AnnounceAndSetStatus($"{Loc["CtxCopyLink"]}: {SelectedFavoriteItem.Title}");
            }
            catch { }
        });
        ShowFavoriteInfoCommand = new RelayCommand(ShowSelectedFavoriteInfo);
        RemoveFavoriteCommand = new RelayCommand(RemoveSelectedFavorite);
        ClearFavoritesCommand = new RelayCommand(ClearAllFavorites);

        // History Commands
        RefreshHistoryCommand = new RelayCommand(LoadHistory);
        PlayHistoryItemCommand = new AsyncRelayCommand(PlaySelectedHistoryAsync);
        AddHistoryToFavoritesCommand = new RelayCommand(AddSelectedHistoryToFavorites);
        OpenHistoryFolderCommand = new RelayCommand(OpenSelectedHistoryFolder);
        RedownloadHistoryCommand = new RelayCommand(RedownloadSelectedHistory);
        DownloadHistoryWithFormatCommand = new RelayCommand(p => DownloadHistoryWithSpecificFormat(p as string));
        DeleteHistoryItemCommand = new RelayCommand(DeleteSelectedHistoryItem);
        ClearHistoryCommand = new RelayCommand(ClearAllHistory);

        // Settings & Updates Commands
        BrowseDownloadFolderCommand = new RelayCommand(BrowseDownloadFolder);
        BrowseCookiesFileCommand = new RelayCommand(BrowseCookiesFile);
        SaveSettingsCommand = new RelayCommand(SaveSettings);
        ResetSettingsCommand = new RelayCommand(ResetSettings);

        CheckAppUpdatesCommand = new AsyncRelayCommand(() => CheckAppUpdatesAsync(showUpToDateDialog: true));
        ApplyAppUpdateCommand = new AsyncRelayCommand(ApplyPendingUpdateAsync);
        UpdateYtDlpCommand = new AsyncRelayCommand(UpdateYtDlpAsync);
        RefreshChangelogCommand = new AsyncRelayCommand(() => RefreshChangelogAsync(announce: true));
        CopyChangelogNotesCommand = new RelayCommand(CopySelectedChangelogNotes);
        OpenDownloadsRootCommand = new RelayCommand(() => OpenFolderInExplorer(_settings.DownloadFolder));
        RefreshStatsCommand = new AsyncRelayCommand(() => RefreshStatsAsync(announce: true));
        OpenGitHubRepoCommand = new RelayCommand(() => OpenUrlInBrowser(UpdateCheckService.RepositoryHtmlUrl));
        OpenLicenseWindowCommand = new RelayCommand(() => ShowLicenseDialog(requireAcceptance: false));

        StatusMessage = Loc["Ready"];
        LoadHistory();
        LoadFavorites();

        var cachedStats = _statsService.LoadCachedStats();
        if (cachedStats != null) StatsInfo = cachedStats;

        var cachedChangelog = _changelogService.LoadCached();
        PopulateChangelog(cachedChangelog.Count > 0 ? cachedChangelog : ChangelogService.GetBundledFallback());
    }

    public bool EnsureLicenseAccepted(Window owner)
    {
        if (_settings.LicenseAccepted) return true;
        var win = new LicenseWindow(Loc, requireAcceptance: true) { Owner = owner };
        var res = win.ShowDialog();
        if (res == true && win.Accepted)
        {
            _settings.LicenseAccepted = true;
            _database.SaveSettings(_settings);
            return true;
        }
        return false;
    }

    public void ShowLicenseDialog(bool requireAcceptance)
    {
        var win = new LicenseWindow(Loc, requireAcceptance)
        {
            Owner = Application.Current?.MainWindow
        };
        if (win.ShowDialog() == true && win.Accepted)
        {
            _settings.LicenseAccepted = true;
            _database.SaveSettings(_settings);
            AnnounceAndSetStatus("License accepted (I Agree).");
        }
    }

    public async Task InitializeAsync()
    {
        // Ensure MediaElement receives initial persisted volume (default 50%)
        PlayerVolumeApplyRequested?.Invoke(PlayerVolume / 100.0, PlayerIsMuted);

        FfmpegStatus = _ytDlp.IsFfmpegAvailable() ? "OK (bundled)" : "Missing in tools/";
        YtDlpVersion = await _ytDlp.GetVersionAsync();
        YtComponentStatusText = $"yt-dlp {YtDlpVersion} ({(_settings.AutoUpdateYouTubeComponents ? "Automatski oporavak uključen" : "Ručno ažuriranje")})";

        _ = RefreshStatsAsync(announce: false);
        _ = RefreshChangelogAsync(announce: false);

        // Background safe check for outdated YouTube component (yt-dlp) on startup
        if (_settings.AutoUpdateYouTubeComponents)
        {
            _ = CheckYouTubeComponentInBackgroundAsync();
        }

        if (_settings.AutoCheckUpdates)
        {
            await CheckAppUpdatesAsync(showUpToDateDialog: false);
        }
    }

    private async Task CheckYouTubeComponentInBackgroundAsync()
    {
        try
        {
            var res = await _ytUpdater.CheckAndUpdateYtDlpAsync(
                forceUpdate: false,
                isAutoRecovery: false,
                onStatus: msg => Application.Current?.Dispatcher.BeginInvoke(() => YtComponentStatusText = msg));

            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                if (!string.IsNullOrWhiteSpace(res.CurrentVersion) && res.CurrentVersion != "0")
                    YtDlpVersion = res.CurrentVersion;
                YtComponentStatusText = res.Message;
                if (res.Updated)
                    AnnounceAndSetStatus(res.Message);
            });
        }
        catch
        {
            // Non-fatal background check
        }
    }

    // --- Built-in Media Player ---

    public void OpenLocalMediaFile()
    {
        var dlg = new OpenFileDialog
        {
            Title = Loc["PlayerOpenFile"],
            Filter = "Audio i Video datoteke|*.mp3;*.wav;*.m4a;*.aac;*.flac;*.wma;*.mp4;*.mkv;*.webm;*.avi;*.wmv;*.mov|Sve datoteke|*.*"
        };

        if (dlg.ShowDialog() == true && File.Exists(dlg.FileName))
        {
            PlayLocalFile(dlg.FileName, Path.GetFileNameWithoutExtension(dlg.FileName));
        }
    }

    public void PlayLocalFile(string filePath, string? title = null, string? author = null)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            AnnounceAndSetStatus(Loc["PlayerFileNotFound"]);
            return;
        }

        var displayTitle = string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(filePath) : title;
        PlayerCurrentTitle = displayTitle;
        PlayerCurrentAuthor = author ?? string.Empty;
        PlayerCurrentSource = filePath;
        PlayerHasMedia = true;
        PlayerPositionSeconds = 0;
        PlayerStatusText = Loc["PlayerPlaying"];
        SelectedTabIndex = TabIdxPlayer;

        PlayerVolumeApplyRequested?.Invoke(PlayerVolume / 100.0, PlayerIsMuted);
        PlayerLoadRequested?.Invoke(new Uri(filePath, UriKind.Absolute), displayTitle, true);
        AnnounceAndSetStatus($"{Loc["PlayerPlaying"]}: {displayTitle} ({PlayerVolume}%)");
    }

    public async Task PlayStreamUrlAsync(string mediaUrl, string title, string author = "", bool audioOnly = false)
    {
        if (string.IsNullOrWhiteSpace(mediaUrl)) return;

        IsBusy = true;
        SelectedTabIndex = TabIdxPlayer;
        PlayerCurrentTitle = title;
        PlayerCurrentAuthor = author;
        PlayerCurrentSource = mediaUrl;
        PlayerStatusText = Loc["PlayerLoadingStream"];
        AnnounceAndSetStatus($"{Loc["PlayerLoadingStream"]}: {title}");

        try
        {
            var (streamUrl, err) = await _ytDlp.ResolvePlayableStreamUrlAsync(mediaUrl, audioOnly, _settings.CookiesFilePath);

            // Self-healing YouTube recovery if stream resolution failed due to outdated yt-dlp
            if (string.IsNullOrWhiteSpace(streamUrl) &&
                _settings.AutoUpdateYouTubeComponents &&
                YouTubeComponentUpdaterService.IsOutdatedYouTubeComponentError(err, mediaUrl))
            {
                AnnounceAndSetStatus("Otkriven je zastareli yt-dlp za YouTube reprodukciju. Pokrećem automatsko ažuriranje...");
                var recovery = await _ytUpdater.TryAutoRecoverAsync(AnnounceAndSetStatus);
                if (recovery.Success && recovery.Updated)
                {
                    YtDlpVersion = recovery.CurrentVersion;
                    YtComponentStatusText = recovery.Message;
                    (streamUrl, err) = await _ytDlp.ResolvePlayableStreamUrlAsync(mediaUrl, audioOnly, _settings.CookiesFilePath);
                }
            }

            if (string.IsNullOrWhiteSpace(streamUrl))
            {
                PlayerStatusText = $"{Loc["PlayerError"]}: {err}";
                AnnounceAndSetStatus(PlayerStatusText);
                return;
            }

            PlayerHasMedia = true;
            PlayerPositionSeconds = 0;
            PlayerStatusText = Loc["PlayerPlaying"];
            PlayerVolumeApplyRequested?.Invoke(PlayerVolume / 100.0, PlayerIsMuted);
            PlayerLoadRequested?.Invoke(new Uri(streamUrl, UriKind.Absolute), title, true);
            AnnounceAndSetStatus($"{Loc["PlayerPlaying"]}: {title} ({PlayerVolume}%)");
        }
        catch (Exception ex)
        {
            PlayerStatusText = $"{Loc["PlayerError"]}: {ex.Message}";
            AnnounceAndSetStatus(PlayerStatusText);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task PlayMediaSearchResultAsync(MediaSearchResult? item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.Url)) return;
        await PlayStreamUrlAsync(item.Url, item.Title, item.Author, audioOnly: false);
    }

    private async Task PlaySelectedDownloadAsync()
    {
        if (SelectedDownload == null) return;
        if (!string.IsNullOrWhiteSpace(SelectedDownload.OutputPath) && File.Exists(SelectedDownload.OutputPath))
        {
            PlayLocalFile(SelectedDownload.OutputPath, SelectedDownload.Title, SelectedDownload.Author);
            return;
        }

        if (IsHttpUrl(SelectedDownload.Url))
        {
            await PlayStreamUrlAsync(SelectedDownload.Url, SelectedDownload.Title, SelectedDownload.Author,
                audioOnly: SelectedDownload.Kind == MediaDownloadKind.Audio);
        }
    }

    private async Task PlaySelectedHistoryAsync()
    {
        if (SelectedHistoryItem == null) return;
        if (!string.IsNullOrWhiteSpace(SelectedHistoryItem.OutputPath) && File.Exists(SelectedHistoryItem.OutputPath))
        {
            PlayLocalFile(SelectedHistoryItem.OutputPath, SelectedHistoryItem.Title, SelectedHistoryItem.Author);
            return;
        }

        if (IsHttpUrl(SelectedHistoryItem.Url))
        {
            await PlayStreamUrlAsync(SelectedHistoryItem.Url, SelectedHistoryItem.Title, SelectedHistoryItem.Author);
        }
    }

    private async Task PlaySelectedFavoriteAsync()
    {
        if (SelectedFavoriteItem == null) return;
        if (File.Exists(SelectedFavoriteItem.Url))
        {
            PlayLocalFile(SelectedFavoriteItem.Url, SelectedFavoriteItem.Title, SelectedFavoriteItem.Author);
            return;
        }
        await PlayStreamUrlAsync(SelectedFavoriteItem.Url, SelectedFavoriteItem.Title, SelectedFavoriteItem.Author);
    }

    public void TogglePlayerPlayPause()
    {
        if (!PlayerHasMedia)
        {
            OpenLocalMediaFile();
            return;
        }

        if (PlayerIsPlaying)
        {
            PlayerPauseRequested?.Invoke();
            PlayerIsPlaying = false;
            PlayerStatusText = Loc["PlayerPaused"];
            AnnounceAndSetStatus(Loc["PlayerPaused"]);
        }
        else
        {
            PlayerPlayRequested?.Invoke();
            PlayerIsPlaying = true;
            PlayerStatusText = Loc["PlayerPlaying"];
            AnnounceAndSetStatus(Loc["PlayerPlaying"]);
        }
    }

    public void StopPlayer()
    {
        PlayerStopRequested?.Invoke();
        PlayerIsPlaying = false;
        PlayerPositionSeconds = 0;
        PlayerStatusText = Loc["PlayerStopped"];
        AnnounceAndSetStatus(Loc["PlayerStopped"]);
    }

    public void SeekPlayerDelta(double deltaSeconds)
    {
        if (!PlayerHasMedia) return;
        PlayerSeekDeltaRequested?.Invoke(deltaSeconds);
    }

    public void SeekPlayerAbsolute(double positionSeconds)
    {
        if (!PlayerHasMedia) return;
        PlayerSeekAbsoluteRequested?.Invoke(positionSeconds);
    }

    public void OnPlayerMediaOpened(double durationSeconds)
    {
        PlayerDurationSeconds = durationSeconds;
        PlayerIsPlaying = true;
        PlayerStatusText = Loc["PlayerPlaying"];
    }

    public void OnPlayerMediaEnded()
    {
        PlayerIsPlaying = false;
        PlayerPositionSeconds = 0;
        PlayerStatusText = Loc["PlayerStopped"];
        AnnounceAndSetStatus($"{Loc["PlayerStopped"]}: {PlayerCurrentTitle}");
    }

    public void OnPlayerMediaFailed(string error)
    {
        PlayerIsPlaying = false;
        PlayerStatusText = $"{Loc["PlayerError"]}: {error}";
        AnnounceAndSetStatus(PlayerStatusText);
    }

    public void OnPlayerPositionTick(double positionSeconds, double durationSeconds)
    {
        PlayerPositionSeconds = positionSeconds;
        if (durationSeconds > 0)
            PlayerDurationSeconds = durationSeconds;
    }

    // --- Favorites ---

    private void LoadFavorites()
    {
        var items = _database.GetFavorites(FavoritesFilter);
        Favorites.Clear();
        foreach (var f in items) Favorites.Add(f);
    }

    private void AddSearchResultToFavorites(MediaSearchResult? item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.Url)) return;
        _database.AddFavorite(new FavoriteItem
        {
            Title = item.Title,
            Author = item.Author,
            Url = item.Url,
            Source = item.Source,
            DurationDisplay = item.DurationDisplay,
            ContentType = item.ContentType,
            IsPlaylist = item.IsPlaylist,
            AddedAt = DateTime.Now
        });
        LoadFavorites();
        AnnounceAndSetStatus($"{Loc["FavAdded"]}: {item.Title}");
    }

    private void AddSelectedHistoryToFavorites()
    {
        if (SelectedHistoryItem == null) return;
        _database.AddFavorite(new FavoriteItem
        {
            Title = SelectedHistoryItem.Title,
            Author = SelectedHistoryItem.Author,
            Url = string.IsNullOrWhiteSpace(SelectedHistoryItem.Url) ? SelectedHistoryItem.OutputPath : SelectedHistoryItem.Url,
            Source = SelectedHistoryItem.Source,
            DurationDisplay = "-",
            ContentType = SelectedHistoryItem.MediaKind,
            IsPlaylist = false,
            AddedAt = DateTime.Now
        });
        LoadFavorites();
        AnnounceAndSetStatus($"{Loc["FavAdded"]}: {SelectedHistoryItem.Title}");
    }

    private void AddCurrentPlayerTrackToFavorites()
    {
        if (string.IsNullOrWhiteSpace(PlayerCurrentSource)) return;
        _database.AddFavorite(new FavoriteItem
        {
            Title = PlayerCurrentTitle,
            Author = PlayerCurrentAuthor,
            Url = PlayerCurrentSource,
            Source = IsHttpUrl(PlayerCurrentSource) ? "Web" : "Local",
            DurationDisplay = FormatPlayerTime(PlayerDurationSeconds),
            ContentType = "Audio / Video",
            IsPlaylist = false,
            AddedAt = DateTime.Now
        });
        LoadFavorites();
        AnnounceAndSetStatus($"{Loc["FavAdded"]}: {PlayerCurrentTitle}");
    }

    private void DownloadSelectedFavorite(MediaDownloadKind kind)
    {
        if (SelectedFavoriteItem == null || !IsHttpUrl(SelectedFavoriteItem.Url)) return;
        if (kind == MediaDownloadKind.Audio)
        {
            var preset = SupportedFormatOptions.FindAudioPreset(_settings.DefaultAudioFormat, _settings.DefaultAudioQuality);
            EnqueueMediaItem(SelectedFavoriteItem.Title, SelectedFavoriteItem.Url, SelectedFavoriteItem.Author,
                SelectedFavoriteItem.Source, MediaDownloadKind.Audio, preset.Format, preset.Quality, SelectedFavoriteItem.IsPlaylist);
        }
        else
        {
            EnqueueMediaItem(SelectedFavoriteItem.Title, SelectedFavoriteItem.Url, SelectedFavoriteItem.Author,
                SelectedFavoriteItem.Source, MediaDownloadKind.Video, _settings.DefaultVideoFormat, _settings.DefaultVideoResolution, SelectedFavoriteItem.IsPlaylist);
        }
        SelectedTabIndex = TabIdxDownloads;
    }

    private void ShowSelectedFavoriteInfo()
    {
        if (SelectedFavoriteItem == null) return;
        var details =
            $"{Loc["ColTitle"]}: {SelectedFavoriteItem.Title}\n" +
            $"Author: {(string.IsNullOrWhiteSpace(SelectedFavoriteItem.Author) ? "-" : SelectedFavoriteItem.Author)}\n" +
            $"Duration: {SelectedFavoriteItem.DurationDisplay}\n" +
            $"{Loc["ColKind"]}: {SelectedFavoriteItem.ContentType}\n" +
            $"Source: {SelectedFavoriteItem.Source}\n" +
            $"Added: {SelectedFavoriteItem.AddedAtDisplay}\n" +
            $"URL: {SelectedFavoriteItem.Url}";
        MessageBox.Show(details, Loc["CtxShowInfo"], MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void RemoveSelectedFavorite()
    {
        if (SelectedFavoriteItem == null) return;
        var title = SelectedFavoriteItem.Title;
        _database.DeleteFavorite(SelectedFavoriteItem.Id);
        LoadFavorites();
        AnnounceAndSetStatus($"{Loc["FavRemoved"]}: {title}");
    }

    private void ClearAllFavorites()
    {
        var res = MessageBox.Show(Loc["BtnClearFavorites"] + "?", Loc["AppTitle"], MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (res != MessageBoxResult.Yes) return;
        _database.ClearFavorites();
        LoadFavorites();
        AnnounceAndSetStatus(Loc["BtnClearFavorites"]);
    }

    // --- Changelog & Stats ---

    private async Task RefreshChangelogAsync(bool announce)
    {
        try
        {
            var (entries, _, note) = await _changelogService.FetchChangelogAsync();
            PopulateChangelog(entries);
            ChangelogStatusNote = note;
            if (announce) AnnounceAndSetStatus(note);
        }
        catch (Exception ex)
        {
            if (announce) AnnounceAndSetStatus(ex.Message);
        }
    }

    private void PopulateChangelog(List<ChangelogEntry> entries)
    {
        ChangelogEntries.Clear();
        foreach (var e in entries) ChangelogEntries.Add(e);
        if (ChangelogEntries.Count > 0)
            SelectedChangelogEntry = ChangelogEntries[0];
    }

    private void CopySelectedChangelogNotes()
    {
        if (SelectedChangelogEntry == null) return;
        try
        {
            Clipboard.SetText($"{SelectedChangelogEntry.Title} ({SelectedChangelogEntry.PublishedDateDisplay})\n\n{SelectedChangelogEntry.Body}");
            AnnounceAndSetStatus($"{Loc["BtnCopyReleaseNotes"]}: {SelectedChangelogEntry.Title}");
        }
        catch { }
    }

    private async Task RefreshStatsAsync(bool announce)
    {
        try
        {
            var stats = await _statsService.FetchStatsAsync();
            StatsInfo = stats;
            if (announce)
            {
                AnnounceAndSetStatus(
                    $"{Loc["StatsTitle"]}: EXE={stats.ExeDownloads}, ZIP={stats.PortableZipDownloads}, Total={stats.TotalDownloads}.");
            }
        }
        catch (Exception ex)
        {
            if (announce) AnnounceAndSetStatus(ex.Message);
        }
    }

    // --- Search & Download ---

    private async Task QuickSearchAsync()
    {
        if (string.IsNullOrWhiteSpace(QuickInput))
        {
            AnnounceAndSetStatus(Loc["HomeQuickLabel"].Replace("_", ""));
            return;
        }

        SearchQuery = QuickInput.Trim();
        SelectedTabIndex = TabIdxSearch;
        await ExecuteSearchAsync();
    }

    private void QuickDownload(MediaDownloadKind kind)
    {
        var input = QuickInput.Trim();
        if (string.IsNullOrWhiteSpace(input)) return;

        if (!IsHttpUrl(input))
        {
            SearchQuery = input;
            SelectedTabIndex = TabIdxSearch;
            _ = ExecuteSearchAsync();
            return;
        }

        if (kind == MediaDownloadKind.Audio)
        {
            var preset = SupportedFormatOptions.FindAudioPreset(_settings.DefaultAudioFormat, _settings.DefaultAudioQuality);
            EnqueueMediaItem(input, input, string.Empty, "Web", MediaDownloadKind.Audio, preset.Format, preset.Quality, isPlaylist: input.Contains("list=", StringComparison.OrdinalIgnoreCase));
        }
        else
        {
            EnqueueMediaItem(input, input, string.Empty, "Web", MediaDownloadKind.Video, _settings.DefaultVideoFormat.ToLowerInvariant(), _settings.DefaultVideoResolution, isPlaylist: input.Contains("list=", StringComparison.OrdinalIgnoreCase));
        }

        SelectedTabIndex = TabIdxDownloads;
    }

    private async Task ExecuteSearchAsync()
    {
        if (string.IsNullOrWhiteSpace(SearchQuery)) return;

        IsBusy = true;
        AnnounceAndSetStatus($"{Loc["BtnSearch"]}: {SearchQuery}...");

        try
        {
            var items = await _ytDlp.SearchAsync(
                SearchQuery,
                SelectedSearchScope.Scope,
                SearchResultLimit,
                _settings.CookiesFilePath);

            // If YouTube search returned 0 results unexpectedly and auto-recovery is on, try checking yt-dlp once
            if (items.Count == 0 && _settings.AutoUpdateYouTubeComponents && SelectedSearchScope.Scope != SearchScope.SoundCloud)
            {
                var recovery = await _ytUpdater.TryAutoRecoverAsync(AnnounceAndSetStatus);
                if (recovery.Success && recovery.Updated)
                {
                    YtDlpVersion = recovery.CurrentVersion;
                    YtComponentStatusText = recovery.Message;
                    items = await _ytDlp.SearchAsync(SearchQuery, SelectedSearchScope.Scope, SearchResultLimit, _settings.CookiesFilePath);
                }
            }

            SearchResults.Clear();
            foreach (var item in items)
                SearchResults.Add(item);

            if (SearchResults.Count > 0)
            {
                SelectedSearchResult = SearchResults[0];
                AnnounceAndSetStatus($"{SearchResults.Count} results.");
            }
            else
            {
                AnnounceAndSetStatus("0 results.");
            }
        }
        catch (Exception ex)
        {
            AnnounceAndSetStatus(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void DownloadFromSearch(MediaDownloadKind kind, bool switchTab)
    {
        var chosen = SearchResults.Where(r => r.IsSelected).ToList();
        if (chosen.Count == 0 && SelectedSearchResult != null)
            chosen.Add(SelectedSearchResult);

        if (chosen.Count == 0) return;

        foreach (var item in chosen)
        {
            if (kind == MediaDownloadKind.Audio)
            {
                EnqueueMediaItem(item.Title, item.Url, item.Author, item.Source, MediaDownloadKind.Audio,
                    SearchAudioPreset.Format, SearchAudioPreset.Quality, item.IsPlaylist);
            }
            else
            {
                EnqueueMediaItem(item.Title, item.Url, item.Author, item.Source, MediaDownloadKind.Video,
                    SearchVideoFormat.Id, SearchVideoResolution.Id, item.IsPlaylist);
            }
        }

        AnnounceAndSetStatus($"+{chosen.Count}");
        if (switchTab) SelectedTabIndex = TabIdxDownloads;
    }

    private static (MediaDownloadKind Kind, string Format, string Quality)? ParseFormatSpec(string? spec, string defaultVideoRes)
    {
        if (string.IsNullOrWhiteSpace(spec)) return null;
        var parts = spec.Split(':', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return null;

        var kind = parts[0].Equals("video", StringComparison.OrdinalIgnoreCase)
            ? MediaDownloadKind.Video
            : MediaDownloadKind.Audio;
        var fmt = parts[1].Trim().ToLowerInvariant();
        var quality = parts.Length >= 3
            ? parts[2].Trim()
            : (kind == MediaDownloadKind.Audio ? (fmt == "mp3" ? "192K" : "0") : defaultVideoRes);

        return (kind, fmt, quality);
    }

    private void DownloadSearchWithSpecificFormat(string? formatSpec)
    {
        var parsed = ParseFormatSpec(formatSpec, SearchVideoResolution.Id);
        if (parsed == null) return;

        var chosen = SearchResults.Where(r => r.IsSelected).ToList();
        if (chosen.Count == 0 && SelectedSearchResult != null)
            chosen.Add(SelectedSearchResult);
        if (chosen.Count == 0) return;

        foreach (var item in chosen)
        {
            EnqueueMediaItem(item.Title, item.Url, item.Author, item.Source,
                parsed.Value.Kind, parsed.Value.Format, parsed.Value.Quality, item.IsPlaylist);
        }

        AnnounceAndSetStatus($"+{chosen.Count} ({parsed.Value.Format.ToUpperInvariant()})");
        SelectedTabIndex = TabIdxDownloads;
    }

    private void DownloadPlaylistWithSpecificFormat(string? formatSpec)
    {
        var parsed = ParseFormatSpec(formatSpec, PlaylistVideoResolution.Id);
        if (parsed == null) return;

        var chosen = PlaylistItems.Where(p => p.IsSelected).ToList();
        if (chosen.Count == 0 && SelectedPlaylistItem != null)
            chosen.Add(SelectedPlaylistItem);
        if (chosen.Count == 0) return;

        foreach (var item in chosen)
        {
            EnqueueMediaItem(item.Title, item.Url, item.Author, item.Source,
                parsed.Value.Kind, parsed.Value.Format, parsed.Value.Quality, item.IsPlaylist);
        }

        AnnounceAndSetStatus($"+{chosen.Count} ({parsed.Value.Format.ToUpperInvariant()})");
        SelectedTabIndex = TabIdxDownloads;
    }

    private void DownloadFavoriteWithSpecificFormat(string? formatSpec)
    {
        var parsed = ParseFormatSpec(formatSpec, _settings.DefaultVideoResolution);
        if (parsed == null || SelectedFavoriteItem == null || !IsHttpUrl(SelectedFavoriteItem.Url)) return;

        EnqueueMediaItem(SelectedFavoriteItem.Title, SelectedFavoriteItem.Url, SelectedFavoriteItem.Author,
            SelectedFavoriteItem.Source, parsed.Value.Kind, parsed.Value.Format, parsed.Value.Quality, SelectedFavoriteItem.IsPlaylist);
        AnnounceAndSetStatus($"+1 ({parsed.Value.Format.ToUpperInvariant()}): {SelectedFavoriteItem.Title}");
        SelectedTabIndex = TabIdxDownloads;
    }

    private void DownloadHistoryWithSpecificFormat(string? formatSpec)
    {
        var parsed = ParseFormatSpec(formatSpec, _settings.DefaultVideoResolution);
        if (parsed == null || SelectedHistoryItem == null || !IsHttpUrl(SelectedHistoryItem.Url)) return;

        EnqueueMediaItem(SelectedHistoryItem.Title, SelectedHistoryItem.Url, SelectedHistoryItem.Author,
            SelectedHistoryItem.Source, parsed.Value.Kind, parsed.Value.Format, parsed.Value.Quality, false);
        AnnounceAndSetStatus($"+1 ({parsed.Value.Format.ToUpperInvariant()}): {SelectedHistoryItem.Title}");
        SelectedTabIndex = TabIdxDownloads;
    }

    private void CopyItemLink(MediaSearchResult? item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.Url)) return;
        try
        {
            Clipboard.SetText(item.Url);
            AnnounceAndSetStatus($"{Loc["CtxCopyLink"]}: {item.Title}");
        }
        catch { }
    }

    private void ShowItemDetails(MediaSearchResult? item)
    {
        if (item == null) return;
        var details =
            $"{Loc["ColTitle"]}: {item.Title}\n" +
            $"Author: {(string.IsNullOrWhiteSpace(item.Author) ? "-" : item.Author)}\n" +
            $"Duration: {item.DurationDisplay}\n" +
            $"{Loc["ColKind"]}: {item.ContentType}\n" +
            $"Source: {item.Source}\n" +
            (string.IsNullOrWhiteSpace(item.FileSizeEstimate) ? string.Empty : $"Size: {item.FileSizeEstimate}\n") +
            (item.PlaylistItemCount.HasValue ? $"Items: {item.PlaylistItemCount.Value}\n" : string.Empty) +
            $"URL: {item.Url}";

        MessageBox.Show(details, Loc["CtxShowInfo"], MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private async Task OpenSelectedSearchPlaylistAsync()
    {
        var target = SelectedSearchResult ?? SearchResults.FirstOrDefault(r => r.IsSelected);
        if (target == null) return;

        PlaylistInput = target.Url;
        SelectedTabIndex = TabIdxPlaylists;
        await LoadPlaylistAsync();
    }

    private async Task InspectUrlForTabAsync(string input, bool isAudioTab)
    {
        if (string.IsNullOrWhiteSpace(input)) return;

        IsBusy = true;
        try
        {
            var query = input.Trim();
            MediaSearchResult? info;
            if (IsHttpUrl(query))
            {
                info = await _ytDlp.InspectUrlAsync(query, _settings.CookiesFilePath);
            }
            else
            {
                var found = await _ytDlp.SearchAsync(query, SearchScope.YouTubeVideosOnly, 5, _settings.CookiesFilePath);
                info = found.FirstOrDefault();
                if (info != null)
                {
                    if (isAudioTab) AudioUrlInput = info.Url;
                    else VideoUrlInput = info.Url;
                }
            }

            if (info == null) return;

            var sizePart = string.IsNullOrWhiteSpace(info.FileSizeEstimate) ? "-" : info.FileSizeEstimate;
            var summary = $"{Loc["ColTitle"]}: {info.Title} | {(string.IsNullOrWhiteSpace(info.Author) ? "-" : info.Author)} | {info.DurationDisplay} | {sizePart} | {info.Source}";
            if (isAudioTab)
            {
                AudioInspectedInfo = summary;
                _lastInspectedAudioTitle = info.Title;
                _lastInspectedAudioUrl = info.Url;
                if (info.IsPlaylist) AudioIsPlaylist = true;
            }
            else
            {
                VideoInspectedInfo = summary;
                _lastInspectedVideoTitle = info.Title;
                _lastInspectedVideoUrl = info.Url;
                if (info.IsPlaylist) VideoIsPlaylist = true;
            }
            AnnounceAndSetStatus(info.Title);
        }
        catch (Exception ex)
        {
            AnnounceAndSetStatus(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void DownloadFromAudioTab()
    {
        var input = AudioUrlInput.Trim();
        if (string.IsNullOrWhiteSpace(input)) return;

        var url = IsHttpUrl(input) ? input : $"ytsearch1:{input}";
        var title = (!string.IsNullOrWhiteSpace(_lastInspectedAudioTitle) &&
                     string.Equals(_lastInspectedAudioUrl, input, StringComparison.OrdinalIgnoreCase))
            ? _lastInspectedAudioTitle
            : input;

        EnqueueMediaItem(title, url, string.Empty, "Audio", MediaDownloadKind.Audio,
            SelectedAudioPreset.Format, SelectedAudioPreset.Quality, AudioIsPlaylist);
        SelectedTabIndex = TabIdxDownloads;
    }

    private void DownloadFromVideoTab()
    {
        var input = VideoUrlInput.Trim();
        if (string.IsNullOrWhiteSpace(input)) return;

        var url = IsHttpUrl(input) ? input : $"ytsearch1:{input}";
        var title = (!string.IsNullOrWhiteSpace(_lastInspectedVideoTitle) &&
                     string.Equals(_lastInspectedVideoUrl, input, StringComparison.OrdinalIgnoreCase))
            ? _lastInspectedVideoTitle
            : input;

        if (VideoExtractAudioOnly)
        {
            var preset = SupportedFormatOptions.FindAudioPreset(_settings.DefaultAudioFormat, _settings.DefaultAudioQuality);
            EnqueueMediaItem($"{title} (Audio)", url, string.Empty, "Video -> Audio", MediaDownloadKind.Audio,
                preset.Format, preset.Quality, VideoIsPlaylist);
        }
        else
        {
            EnqueueMediaItem(title, url, string.Empty, "Video", MediaDownloadKind.Video,
                SelectedVideoFormat.Id, SelectedVideoResolution.Id, VideoIsPlaylist);
        }
        SelectedTabIndex = TabIdxDownloads;
    }

    private async Task LoadPlaylistAsync()
    {
        var input = PlaylistInput.Trim();
        if (string.IsNullOrWhiteSpace(input)) return;

        IsBusy = true;
        try
        {
            var items = IsHttpUrl(input)
                ? await _ytDlp.LoadPlaylistItemsAsync(input, 200, _settings.CookiesFilePath)
                : await _ytDlp.SearchAsync(input, SearchScope.YouTubePlaylistsOnly, 20, _settings.CookiesFilePath);

            PlaylistItems.Clear();
            foreach (var it in items) PlaylistItems.Add(it);

            if (PlaylistItems.Count > 0) SelectedPlaylistItem = PlaylistItems[0];
            PlaylistStatusInfo = $"{PlaylistItems.Count} items.";
            AnnounceAndSetStatus(PlaylistStatusInfo);
        }
        catch (Exception ex)
        {
            PlaylistStatusInfo = ex.Message;
            AnnounceAndSetStatus(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void DownloadSelectedPlaylistItems()
    {
        var chosen = PlaylistItems.Where(p => p.IsSelected).ToList();
        if (chosen.Count == 0 && SelectedPlaylistItem != null) chosen.Add(SelectedPlaylistItem);
        if (chosen.Count == 0) return;

        foreach (var item in chosen)
        {
            if (PlaylistDownloadAsAudio)
            {
                EnqueueMediaItem(item.Title, item.Url, item.Author, item.Source, MediaDownloadKind.Audio,
                    PlaylistAudioPreset.Format, PlaylistAudioPreset.Quality, item.IsPlaylist);
            }
            else
            {
                EnqueueMediaItem(item.Title, item.Url, item.Author, item.Source, MediaDownloadKind.Video,
                    PlaylistVideoFormat.Id, PlaylistVideoResolution.Id, item.IsPlaylist);
            }
        }
        SelectedTabIndex = TabIdxDownloads;
    }

    private void DownloadEntirePlaylist()
    {
        var input = PlaylistInput.Trim();
        if (IsHttpUrl(input))
        {
            if (PlaylistDownloadAsAudio)
                EnqueueMediaItem($"Playlist ({input})", input, string.Empty, "Playlist", MediaDownloadKind.Audio,
                    PlaylistAudioPreset.Format, PlaylistAudioPreset.Quality, isPlaylist: true);
            else
                EnqueueMediaItem($"Playlist ({input})", input, string.Empty, "Playlist", MediaDownloadKind.Video,
                    PlaylistVideoFormat.Id, PlaylistVideoResolution.Id, isPlaylist: true);
            SelectedTabIndex = TabIdxDownloads;
            return;
        }

        if (PlaylistItems.Count == 0) return;
        foreach (var item in PlaylistItems) item.IsSelected = true;
        DownloadSelectedPlaylistItems();
    }

    private void EnqueueMediaItem(string title, string url, string author, string source, MediaDownloadKind kind, string format, string quality, bool isPlaylist)
    {
        var targetDir = string.IsNullOrWhiteSpace(_settings.DownloadFolder)
            ? _paths.DefaultDownloadDirectory
            : _settings.DownloadFolder;

        var item = new DownloadItem
        {
            Title = title,
            Url = url,
            Author = author,
            Source = source,
            Kind = kind,
            Format = format,
            Quality = quality,
            TargetDirectory = targetDir,
            IsPlaylist = isPlaylist
        };

        _downloadManager.Enqueue(item);
        AnnounceAndSetStatus($"+ {title}");
    }

    private void OpenSelectedDownloadFolder()
    {
        var path = SelectedDownload?.OutputPath;
        if (!string.IsNullOrWhiteSpace(path))
        {
            var dir = File.Exists(path) ? Path.GetDirectoryName(path) : path;
            if (!string.IsNullOrWhiteSpace(dir))
            {
                OpenFolderInExplorer(dir);
                return;
            }
        }
        OpenFolderInExplorer(SelectedDownload?.TargetDirectory ?? _settings.DownloadFolder);
    }

    private void LoadHistory()
    {
        var items = _database.GetHistory(HistoryFilter);
        HistoryItems.Clear();
        foreach (var h in items) HistoryItems.Add(h);
    }

    private void OpenSelectedHistoryFolder()
    {
        if (SelectedHistoryItem == null)
        {
            OpenFolderInExplorer(_settings.DownloadFolder);
            return;
        }
        var path = SelectedHistoryItem.OutputPath;
        var dir = File.Exists(path) ? Path.GetDirectoryName(path) : path;
        OpenFolderInExplorer(string.IsNullOrWhiteSpace(dir) ? _settings.DownloadFolder : dir);
    }

    private void RedownloadSelectedHistory()
    {
        if (SelectedHistoryItem == null) return;
        var kind = string.Equals(SelectedHistoryItem.MediaKind, "Video", StringComparison.OrdinalIgnoreCase)
            ? MediaDownloadKind.Video
            : MediaDownloadKind.Audio;

        EnqueueMediaItem(SelectedHistoryItem.Title, SelectedHistoryItem.Url, SelectedHistoryItem.Author,
            SelectedHistoryItem.Source, kind, SelectedHistoryItem.Format, SelectedHistoryItem.Quality, false);
        SelectedTabIndex = TabIdxDownloads;
    }

    private void DeleteSelectedHistoryItem()
    {
        if (SelectedHistoryItem == null) return;
        _database.DeleteHistoryItem(SelectedHistoryItem.Id);
        LoadHistory();
    }

    private void ClearAllHistory()
    {
        var res = MessageBox.Show(Loc["BtnClearHistory"] + "?", Loc["AppTitle"], MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (res != MessageBoxResult.Yes) return;
        _database.ClearHistory();
        LoadHistory();
    }

    private void BrowseDownloadFolder()
    {
        var dlg = new OpenFolderDialog
        {
            Title = Loc["SettingsFolderLabel"].Replace("_", ""),
            InitialDirectory = Directory.Exists(SettingsDownloadFolder) ? SettingsDownloadFolder : _paths.DefaultDownloadDirectory
        };
        if (dlg.ShowDialog() == true)
            SettingsDownloadFolder = dlg.FolderName;
    }

    private void BrowseCookiesFile()
    {
        var dlg = new OpenFileDialog
        {
            Title = Loc["SettingsCookiesLabel"].Replace("_", ""),
            Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*"
        };
        if (dlg.ShowDialog() == true)
            SettingsCookiesFilePath = dlg.FileName;
    }

    private void SaveSettings()
    {
        _settings.DownloadFolder = string.IsNullOrWhiteSpace(SettingsDownloadFolder)
            ? _paths.DefaultDownloadDirectory
            : SettingsDownloadFolder.Trim();
        _settings.DefaultAudioFormat = SettingsAudioFormat;
        _settings.DefaultAudioQuality = SettingsAudioQuality;
        _settings.DefaultVideoFormat = SettingsVideoFormat;
        _settings.DefaultVideoResolution = SettingsVideoResolution;
        _settings.MaxConcurrentDownloads = Math.Clamp(SettingsMaxConcurrentDownloads, 1, 5);
        _settings.Language = SettingsSelectedLanguage?.Code ?? "sr-Latn";
        _settings.AutoCheckUpdates = SettingsAutoCheckUpdates;
        _settings.AutoUpdateYouTubeComponents = SettingsAutoUpdateYouTubeComponents;
        _settings.SaveDownloadHistory = SettingsSaveDownloadHistory;
        _settings.CookiesFilePath = SettingsCookiesFilePath?.Trim() ?? string.Empty;
        _settings.PlayerVolume = Math.Clamp(PlayerVolume, 0, 100);

        _database.SaveSettings(_settings);
        _downloadManager.UpdateConcurrency(_settings.MaxConcurrentDownloads);
        OnPropertyChanged(nameof(DownloadsSummaryText));
        Loc.CurrentLanguage = _settings.Language;

        var defaultAudio = SupportedFormatOptions.FindAudioPreset(_settings.DefaultAudioFormat, _settings.DefaultAudioQuality);
        SelectedAudioPreset = defaultAudio;
        SearchAudioPreset = defaultAudio;
        PlaylistAudioPreset = defaultAudio;

        var defaultVideoFmt = SupportedFormatOptions.FindVideoFormat(_settings.DefaultVideoFormat);
        var defaultVideoRes = SupportedFormatOptions.FindVideoResolution(_settings.DefaultVideoResolution);
        SelectedVideoFormat = defaultVideoFmt;
        SelectedVideoResolution = defaultVideoRes;
        SearchVideoFormat = defaultVideoFmt;
        SearchVideoResolution = defaultVideoRes;
        PlaylistVideoFormat = defaultVideoFmt;
        PlaylistVideoResolution = defaultVideoRes;

        AnnounceAndSetStatus(Loc["BtnSaveSettings"] + " — OK.");
    }

    private void ResetSettings()
    {
        _settings = new AppSettings
        {
            DownloadFolder = _paths.DefaultDownloadDirectory,
            LicenseAccepted = _settings.LicenseAccepted,
            PlayerVolume = AppSettings.DefaultPlayerVolume,
            AutoUpdateYouTubeComponents = true
        };
        _database.SaveSettings(_settings);
        PlayerVolume = AppSettings.DefaultPlayerVolume;
        ApplySettingsToUi();
        AnnounceAndSetStatus(Loc["BtnResetSettings"] + " — OK.");
    }

    private void ApplySettingsToUi()
    {
        SettingsDownloadFolder = _settings.DownloadFolder;
        SettingsAudioFormat = _settings.DefaultAudioFormat;
        SettingsAudioQuality = _settings.DefaultAudioQuality;
        SettingsVideoFormat = _settings.DefaultVideoFormat;
        SettingsVideoResolution = _settings.DefaultVideoResolution;
        SettingsMaxConcurrentDownloads = _settings.MaxConcurrentDownloads;
        _settingsSelectedLanguage = ResolveLanguageOption(_settings.Language);
        OnPropertyChanged(nameof(SettingsSelectedLanguage));
        SettingsAutoCheckUpdates = _settings.AutoCheckUpdates;
        SettingsAutoUpdateYouTubeComponents = _settings.AutoUpdateYouTubeComponents;
        SettingsSaveDownloadHistory = _settings.SaveDownloadHistory;
        SettingsCookiesFilePath = _settings.CookiesFilePath;
        Loc.CurrentLanguage = _settingsSelectedLanguage.Code;
    }

    private static LanguageOption ResolveLanguageOption(string? code)
    {
        var norm = LocalizationService.NormalizeLanguageCode(code);
        return LocalizationService.SupportedLanguages.FirstOrDefault(l => l.Code.Equals(norm, StringComparison.OrdinalIgnoreCase))
               ?? LocalizationService.SupportedLanguages[0];
    }

    private async Task CheckAppUpdatesAsync(bool showUpToDateDialog)
    {
        IsBusy = true;
        try
        {
            var info = await _updateChecker.CheckForUpdatesAsync(_settings.UpdateManifestUrl);
            _latestUpdateInfo = info;
            LatestCheckedVersionDisplay = info.LatestVersion;
            LatestReleaseNotesDisplay = string.IsNullOrWhiteSpace(info.ReleaseNotes) ? info.Message : info.ReleaseNotes;
            CanApplyUpdate = info.IsUpdateAvailable && info.CanAutoUpdate;
            UpdateStatusText = info.Message;
            AnnounceAndSetStatus(info.Message);

            if (info.IsUpdateAvailable)
            {
                var answer = MessageBox.Show(
                    $"{info.Message}\n\n{info.ReleaseNotes}\n\n{Loc["BtnInstallUpdate"]}?",
                    Loc["UpdatesTitle"],
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);

                if (answer == MessageBoxResult.Yes)
                {
                    await ApplyPendingUpdateAsync();
                }
            }
            else if (showUpToDateDialog)
            {
                MessageBox.Show(info.Message, Loc["UpdatesTitle"], MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ApplyPendingUpdateAsync()
    {
        if (_latestUpdateInfo == null || !_latestUpdateInfo.IsUpdateAvailable)
        {
            await CheckAppUpdatesAsync(showUpToDateDialog: true);
            return;
        }

        if (!_latestUpdateInfo.CanAutoUpdate)
        {
            OpenUrlInBrowser(_latestUpdateInfo.ReleasePageUrl);
            return;
        }

        IsBusy = true;
        try
        {
            var (ok, msg) = await _updateChecker.DownloadAndStageUpdateAsync(_latestUpdateInfo, _paths.BaseDirectory);
            UpdateStatusText = msg;
            AnnounceAndSetStatus(msg);

            if (ok)
            {
                MessageBox.Show(msg, Loc["UpdatesTitle"], MessageBoxButton.OK, MessageBoxImage.Information);
                Application.Current?.Shutdown();
            }
            else
            {
                var openPage = MessageBox.Show($"{msg}\n\n{Loc["StatsOpenRepoBtn"]}?", Loc["UpdatesTitle"], MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (openPage == MessageBoxResult.Yes)
                    OpenUrlInBrowser(_latestUpdateInfo.ReleasePageUrl);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task UpdateYtDlpAsync()
    {
        IsBusy = true;
        try
        {
            var result = await _ytUpdater.CheckAndUpdateYtDlpAsync(
                forceUpdate: false,
                isAutoRecovery: false,
                onStatus: msg => Application.Current?.Dispatcher.BeginInvoke(() =>
                {
                    YtComponentStatusText = msg;
                    AnnounceAndSetStatus(msg);
                }));

            YtDlpVersion = await _ytDlp.GetVersionAsync();
            YtComponentStatusText = result.Message;
            UpdateStatusText = result.Message;
            AnnounceAndSetStatus(result.Message);

            MessageBox.Show(result.Message, "YouTube komponenta (yt-dlp)",
                MessageBoxButton.OK, result.Success ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void SetAllSelection(ObservableCollection<MediaSearchResult> collection, bool selected, string announcement)
    {
        foreach (var item in collection) item.IsSelected = selected;
        AnnounceAndSetStatus(announcement);
    }

    private void AnnounceAndSetStatus(string message)
    {
        StatusMessage = message;
        _announcer.Announce(message);
    }

    public static string FormatPlayerTime(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
            return "00:00";
        var ts = TimeSpan.FromSeconds(seconds);
        return ts.TotalHours >= 1
            ? $"{(int)ts.TotalHours:D2}:{ts.Minutes:D2}:{ts.Seconds:D2}"
            : $"{ts.Minutes:D2}:{ts.Seconds:D2}";
    }

    private static bool IsHttpUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    private static void OpenUrlInBrowser(string url)
    {
        if (!IsHttpUrl(url)) return;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private static void OpenFolderInExplorer(string folderPath)
    {
        try
        {
            Directory.CreateDirectory(folderPath);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folderPath}\"") { UseShellExecute = true });
        }
        catch { }
    }
}
