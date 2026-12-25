using DareMediaDownloader.Models;
using DareMediaDownloader.Services;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;

namespace DareMediaDownloader.ViewModels;

public sealed class MainViewModel : ViewModelBase
{
    private readonly PortablePathService _paths;
    private readonly DatabaseService _database;
    private readonly YtDlpService _ytDlp;
    private readonly DownloadManagerService _downloadManager;
    private readonly UpdateCheckService _updateChecker;
    private readonly GitHubStatsService _statsService;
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
    private string _audioInspectedInfo = "Unesite URL adresu ili naziv pesme/izvođača i kliknite na Analiziraj ili Preuzmi Audio.";

    // Video Tab
    private string _videoUrlInput = string.Empty;
    private VideoFormatOption _selectedVideoFormat;
    private VideoResolutionOption _selectedVideoResolution;
    private bool _videoExtractAudioOnly;
    private bool _videoIsPlaylist;
    private string _videoInspectedInfo = "Unesite URL adresu videa i izaberite format i rezoluciju.";

    // Playlist Tab
    private string _playlistInput = string.Empty;
    private string _playlistStatusInfo = "Nalepite link plejliste ili ukucajte naziv izvođača za pretragu plejlista.";
    private MediaSearchResult? _selectedPlaylistItem;
    private bool _playlistDownloadAsAudio = true;
    private AudioFormatPreset _playlistAudioPreset;
    private VideoFormatOption _playlistVideoFormat;
    private VideoResolutionOption _playlistVideoResolution;

    // Downloads Tab
    private DownloadItem? _selectedDownload;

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
    private string _settingsLanguage = "sr";
    private bool _settingsAutoCheckUpdates = true;
    private bool _settingsSaveDownloadHistory = true;
    private string _settingsCookiesFilePath = string.Empty;

    // Help / About & Statistics Tab
    private string _ytDlpVersion = "Proveravanje...";
    private string _ffmpegStatus = "Proveravanje...";
    private string _updateStatusText = string.Empty;
    private GitHubStatsInfo _statsInfo = new();

    public LocalizationService Loc { get; } = new();
    public ObservableCollection<MediaSearchResult> SearchResults { get; } = [];
    public ObservableCollection<MediaSearchResult> PlaylistItems { get; } = [];
    public ObservableCollection<DownloadItem> Downloads => _downloadManager.Downloads;
    public ObservableCollection<HistoryItem> HistoryItems { get; } = [];
    public ObservableCollection<ReleaseAssetStat> StatsAssets { get; } = [];

    public IReadOnlyList<AudioFormatPreset> AudioPresets => SupportedFormatOptions.AudioPresets;
    public IReadOnlyList<string> AudioFormatNames => SupportedFormatOptions.AudioFormatNames;
    public IReadOnlyList<string> AudioBitrates => SupportedFormatOptions.AudioBitrates;
    public IReadOnlyList<VideoFormatOption> VideoFormats => SupportedFormatOptions.VideoFormats;
    public IReadOnlyList<VideoResolutionOption> VideoResolutions => SupportedFormatOptions.VideoResolutions;
    public IReadOnlyList<int> SearchLimitOptions { get; } = [10, 20, 30, 50];
    public IReadOnlyList<int> ConcurrencyOptions { get; } = [1, 2, 3, 4, 5];
    public IReadOnlyList<string> LanguageOptions { get; } = ["sr", "en"];

    public IReadOnlyList<SearchScopeOption> SearchScopes { get; } =
    [
        new(SearchScope.YouTubeVideosAndPlaylists, "YouTube – Pesme, Video i Plejliste"),
        new(SearchScope.YouTubeVideosOnly, "YouTube – Samo pesme i video"),
        new(SearchScope.YouTubePlaylistsOnly, "YouTube – Samo plejliste"),
        new(SearchScope.SoundCloud, "SoundCloud – Audio pretraga")
    ];

    public string AppVersion => UpdateCheckService.CurrentAppVersion;
    public string RepositoryUrl => UpdateCheckService.RepositoryHtmlUrl;
    public string DataStorageInfo => _paths.IsPortableDataMode
        ? $"Portabilni režim: {_paths.DataDirectory}"
        : $"Korisnički folder (rezervni režim): {_paths.DataDirectory}";

    public int SelectedTabIndex { get => _selectedTabIndex; set => SetProperty(ref _selectedTabIndex, value); }
    public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }
    public bool IsBusy { get => _isBusy; set => SetProperty(ref _isBusy, value); }

    public string QuickInput { get => _quickInput; set => SetProperty(ref _quickInput, value); }

    public string SearchQuery { get => _searchQuery; set => SetProperty(ref _searchQuery, value); }
    public SearchScopeOption SelectedSearchScope { get => _selectedSearchScope; set => SetProperty(ref _selectedSearchScope, value); }
    public int SearchResultLimit { get => _searchResultLimit; set => SetProperty(ref _searchResultLimit, value); }
    public MediaSearchResult? SelectedSearchResult { get => _selectedSearchResult; set => SetProperty(ref _selectedSearchResult, value); }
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
    public MediaSearchResult? SelectedPlaylistItem { get => _selectedPlaylistItem; set => SetProperty(ref _selectedPlaylistItem, value); }
    public bool PlaylistDownloadAsAudio { get => _playlistDownloadAsAudio; set => SetProperty(ref _playlistDownloadAsAudio, value); }
    public AudioFormatPreset PlaylistAudioPreset { get => _playlistAudioPreset; set => SetProperty(ref _playlistAudioPreset, value); }
    public VideoFormatOption PlaylistVideoFormat { get => _playlistVideoFormat; set => SetProperty(ref _playlistVideoFormat, value); }
    public VideoResolutionOption PlaylistVideoResolution { get => _playlistVideoResolution; set => SetProperty(ref _playlistVideoResolution, value); }

    public DownloadItem? SelectedDownload { get => _selectedDownload; set => SetProperty(ref _selectedDownload, value); }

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

    public string SettingsDownloadFolder { get => _settingsDownloadFolder; set => SetProperty(ref _settingsDownloadFolder, value); }
    public string SettingsAudioFormat { get => _settingsAudioFormat; set => SetProperty(ref _settingsAudioFormat, value); }
    public string SettingsAudioQuality { get => _settingsAudioQuality; set => SetProperty(ref _settingsAudioQuality, value); }
    public string SettingsVideoFormat { get => _settingsVideoFormat; set => SetProperty(ref _settingsVideoFormat, value); }
    public string SettingsVideoResolution { get => _settingsVideoResolution; set => SetProperty(ref _settingsVideoResolution, value); }
    public int SettingsMaxConcurrentDownloads { get => _settingsMaxConcurrentDownloads; set => SetProperty(ref _settingsMaxConcurrentDownloads, value); }
    public string SettingsLanguage { get => _settingsLanguage; set => SetProperty(ref _settingsLanguage, value); }
    public bool SettingsAutoCheckUpdates { get => _settingsAutoCheckUpdates; set => SetProperty(ref _settingsAutoCheckUpdates, value); }
    public bool SettingsSaveDownloadHistory { get => _settingsSaveDownloadHistory; set => SetProperty(ref _settingsSaveDownloadHistory, value); }
    public string SettingsCookiesFilePath { get => _settingsCookiesFilePath; set => SetProperty(ref _settingsCookiesFilePath, value); }

    public string YtDlpVersion { get => _ytDlpVersion; set => SetProperty(ref _ytDlpVersion, value); }
    public string FfmpegStatus { get => _ffmpegStatus; set => SetProperty(ref _ffmpegStatus, value); }
    public string UpdateStatusText { get => _updateStatusText; set => SetProperty(ref _updateStatusText, value); }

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
    public ICommand QueueSearchAudioCommand { get; }
    public ICommand QueueSearchVideoCommand { get; }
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
    public ICommand CopyPlaylistLinkCommand { get; }
    public ICommand ShowPlaylistInfoCommand { get; }

    public ICommand PauseDownloadCommand { get; }
    public ICommand ResumeDownloadCommand { get; }
    public ICommand CancelDownloadCommand { get; }
    public ICommand RetryDownloadCommand { get; }
    public ICommand OpenDownloadFolderCommand { get; }
    public ICommand ClearCompletedDownloadsCommand { get; }

    public ICommand RefreshHistoryCommand { get; }
    public ICommand OpenHistoryFolderCommand { get; }
    public ICommand RedownloadHistoryCommand { get; }
    public ICommand DeleteHistoryItemCommand { get; }
    public ICommand ClearHistoryCommand { get; }

    public ICommand BrowseDownloadFolderCommand { get; }
    public ICommand BrowseCookiesFileCommand { get; }
    public ICommand SaveSettingsCommand { get; }
    public ICommand ResetSettingsCommand { get; }

    public ICommand CheckAppUpdatesCommand { get; }
    public ICommand UpdateYtDlpCommand { get; }
    public ICommand OpenDownloadsRootCommand { get; }
    public ICommand RefreshStatsCommand { get; }
    public ICommand OpenGitHubRepoCommand { get; }

    public MainViewModel(
        PortablePathService paths,
        DatabaseService database,
        YtDlpService ytDlp,
        AccessibilityAnnouncer announcer)
    {
        _paths = paths;
        _database = database;
        _ytDlp = ytDlp;
        _announcer = announcer;
        _updateChecker = new UpdateCheckService();
        _statsService = new GitHubStatsService(_database);

        _settings = _database.LoadSettings(_paths.DefaultDownloadDirectory);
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

        _downloadManager = new DownloadManagerService(_ytDlp, _database, () => _settings, AnnounceAndSetStatus);
        _downloadManager.HistoryUpdated += () => Application.Current?.Dispatcher.BeginInvoke(LoadHistory);

        // Bind commands
        QuickSearchCommand = new AsyncRelayCommand(QuickSearchAsync);
        QuickDownloadAudioCommand = new RelayCommand(() => QuickDownload(MediaDownloadKind.Audio));
        QuickDownloadVideoCommand = new RelayCommand(() => QuickDownload(MediaDownloadKind.Video));

        SearchCommand = new AsyncRelayCommand(ExecuteSearchAsync);
        DownloadSearchAudioCommand = new RelayCommand(() => DownloadFromSearch(MediaDownloadKind.Audio, switchTab: true));
        DownloadSearchVideoCommand = new RelayCommand(() => DownloadFromSearch(MediaDownloadKind.Video, switchTab: true));
        QueueSearchAudioCommand = new RelayCommand(() => DownloadFromSearch(MediaDownloadKind.Audio, switchTab: false));
        QueueSearchVideoCommand = new RelayCommand(() => DownloadFromSearch(MediaDownloadKind.Video, switchTab: false));
        CopySearchLinkCommand = new RelayCommand(() => CopyItemLink(SelectedSearchResult));
        ShowSearchInfoCommand = new RelayCommand(() => ShowItemDetails(SelectedSearchResult));
        OpenSearchItemAsPlaylistCommand = new AsyncRelayCommand(OpenSelectedSearchPlaylistAsync);
        SelectAllSearchCommand = new RelayCommand(() => SetAllSelection(SearchResults, true, "Izabrani su svi rezultati pretrage."));
        ClearSearchSelectionCommand = new RelayCommand(() => SetAllSelection(SearchResults, false, "Poništen je izbor rezultata pretrage."));

        InspectAudioUrlCommand = new AsyncRelayCommand(() => InspectUrlForTabAsync(AudioUrlInput, isAudioTab: true));
        DownloadAudioTabCommand = new RelayCommand(DownloadFromAudioTab);

        InspectVideoUrlCommand = new AsyncRelayCommand(() => InspectUrlForTabAsync(VideoUrlInput, isAudioTab: false));
        DownloadVideoTabCommand = new RelayCommand(DownloadFromVideoTab);

        LoadPlaylistCommand = new AsyncRelayCommand(LoadPlaylistAsync);
        SelectAllPlaylistCommand = new RelayCommand(() => SetAllSelection(PlaylistItems, true, "Izabrane su sve stavke u plejlisti."));
        ClearPlaylistSelectionCommand = new RelayCommand(() => SetAllSelection(PlaylistItems, false, "Poništen je izbor u plejlisti."));
        DownloadSelectedPlaylistCommand = new RelayCommand(DownloadSelectedPlaylistItems);
        DownloadEntirePlaylistCommand = new RelayCommand(DownloadEntirePlaylist);
        CopyPlaylistLinkCommand = new RelayCommand(() => CopyItemLink(SelectedPlaylistItem));
        ShowPlaylistInfoCommand = new RelayCommand(() => ShowItemDetails(SelectedPlaylistItem));

        PauseDownloadCommand = new RelayCommand(() => { if (SelectedDownload != null) _downloadManager.Pause(SelectedDownload); });
        ResumeDownloadCommand = new RelayCommand(() => { if (SelectedDownload != null) _downloadManager.Resume(SelectedDownload); });
        CancelDownloadCommand = new RelayCommand(() => { if (SelectedDownload != null) _downloadManager.Cancel(SelectedDownload); });
        RetryDownloadCommand = new RelayCommand(() => { if (SelectedDownload != null) _downloadManager.Retry(SelectedDownload); });
        OpenDownloadFolderCommand = new RelayCommand(OpenSelectedDownloadFolder);
        ClearCompletedDownloadsCommand = new RelayCommand(() =>
        {
            var count = _downloadManager.ClearCompleted();
            AnnounceAndSetStatus($"Uklonjeno završenih stavki iz liste: {count}.");
        });

        RefreshHistoryCommand = new RelayCommand(LoadHistory);
        OpenHistoryFolderCommand = new RelayCommand(OpenSelectedHistoryFolder);
        RedownloadHistoryCommand = new RelayCommand(RedownloadSelectedHistory);
        DeleteHistoryItemCommand = new RelayCommand(DeleteSelectedHistoryItem);
        ClearHistoryCommand = new RelayCommand(ClearAllHistory);

        BrowseDownloadFolderCommand = new RelayCommand(BrowseDownloadFolder);
        BrowseCookiesFileCommand = new RelayCommand(BrowseCookiesFile);
        SaveSettingsCommand = new RelayCommand(SaveSettings);
        ResetSettingsCommand = new RelayCommand(ResetSettings);

        CheckAppUpdatesCommand = new AsyncRelayCommand(() => CheckAppUpdatesAsync(showUpToDateDialog: true));
        UpdateYtDlpCommand = new AsyncRelayCommand(UpdateYtDlpAsync);
        OpenDownloadsRootCommand = new RelayCommand(() => OpenFolderInExplorer(_settings.DownloadFolder));
        RefreshStatsCommand = new AsyncRelayCommand(() => RefreshStatsAsync(announce: true));
        OpenGitHubRepoCommand = new RelayCommand(() => OpenUrlInBrowser(UpdateCheckService.RepositoryHtmlUrl));

        LoadHistory();
        var cachedStats = _statsService.LoadCachedStats();
        if (cachedStats != null)
            StatsInfo = cachedStats;
    }

    public async Task InitializeAsync()
    {
        FfmpegStatus = _ytDlp.IsFfmpegAvailable() ? "Dostupan (ugrađen)" : "Nije pronađen u tools folderu";
        YtDlpVersion = await _ytDlp.GetVersionAsync();

        // Auto-refresh public GitHub statistics in background
        _ = RefreshStatsAsync(announce: false);

        if (_settings.AutoCheckUpdates)
        {
            await CheckAppUpdatesAsync(showUpToDateDialog: false);
        }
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
                    $"Statistika osvežena. EXE preuzimanja: {stats.ExeDownloads}, Portable ZIP preuzimanja: {stats.PortableZipDownloads}, ukupno: {stats.TotalDownloads}.");
            }
        }
        catch (Exception ex)
        {
            if (announce)
                AnnounceAndSetStatus($"Greška pri učitavanju statistike: {ex.Message}");
        }
    }

    private async Task QuickSearchAsync()
    {
        if (string.IsNullOrWhiteSpace(QuickInput))
        {
            AnnounceAndSetStatus("Unesite naziv pevača, pesme, plejliste ili link.");
            return;
        }

        SearchQuery = QuickInput.Trim();
        SelectedTabIndex = 1; // Pretraživanje
        await ExecuteSearchAsync();
    }

    private void QuickDownload(MediaDownloadKind kind)
    {
        var input = QuickInput.Trim();
        if (string.IsNullOrWhiteSpace(input))
        {
            AnnounceAndSetStatus("Unesite URL adresu ili pojam za pretragu.");
            return;
        }

        if (!IsHttpUrl(input))
        {
            SearchQuery = input;
            SelectedTabIndex = 1;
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

        SelectedTabIndex = 5; // Preuzimanja
    }

    private async Task ExecuteSearchAsync()
    {
        if (string.IsNullOrWhiteSpace(SearchQuery))
        {
            AnnounceAndSetStatus("Unesite pojam za pretragu (pevač, pesma, album, plejlista ili emisija).");
            return;
        }

        IsBusy = true;
        AnnounceAndSetStatus($"Pretraživanje u toku za: {SearchQuery}...");

        try
        {
            var items = await _ytDlp.SearchAsync(
                SearchQuery,
                SelectedSearchScope.Scope,
                SearchResultLimit,
                _settings.CookiesFilePath);

            SearchResults.Clear();
            foreach (var item in items)
                SearchResults.Add(item);

            if (SearchResults.Count > 0)
            {
                SelectedSearchResult = SearchResults[0];
                AnnounceAndSetStatus($"Pretraga završena. Pronađeno rezultata: {SearchResults.Count}.");
            }
            else
            {
                AnnounceAndSetStatus("Nisu pronađeni rezultati za zadati upit.");
            }
        }
        catch (Exception ex)
        {
            AnnounceAndSetStatus($"Greška pri pretrazi: {ex.Message}");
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

        if (chosen.Count == 0)
        {
            AnnounceAndSetStatus("Izaberite bar jedan rezultat pretrage za preuzimanje.");
            return;
        }

        foreach (var item in chosen)
        {
            if (kind == MediaDownloadKind.Audio)
            {
                EnqueueMediaItem(
                    item.Title, item.Url, item.Author, item.Source,
                    MediaDownloadKind.Audio,
                    SearchAudioPreset.Format, SearchAudioPreset.Quality,
                    item.IsPlaylist);
            }
            else
            {
                EnqueueMediaItem(
                    item.Title, item.Url, item.Author, item.Source,
                    MediaDownloadKind.Video,
                    SearchVideoFormat.Id, SearchVideoResolution.Id,
                    item.IsPlaylist);
            }
        }

        AnnounceAndSetStatus($"Dodato u listu preuzimanja: {chosen.Count} stavki.");
        if (switchTab)
            SelectedTabIndex = 5; // Preuzimanja
    }

    private void CopyItemLink(MediaSearchResult? item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.Url))
        {
            AnnounceAndSetStatus("Nije izabrana nijedna stavka za kopiranje linka.");
            return;
        }

        try
        {
            Clipboard.SetText(item.Url);
            AnnounceAndSetStatus($"Link je kopiran u privremenu memoriju: {item.Title}");
        }
        catch (Exception ex)
        {
            AnnounceAndSetStatus($"Kopiranje linka nije uspelo: {ex.Message}");
        }
    }

    private void ShowItemDetails(MediaSearchResult? item)
    {
        if (item == null)
        {
            AnnounceAndSetStatus("Izaberite stavku za prikaz informacija.");
            return;
        }

        var details =
            $"Naziv: {item.Title}\n" +
            $"Izvođač / Autor: {(string.IsNullOrWhiteSpace(item.Author) ? "-" : item.Author)}\n" +
            $"Trajanje: {item.DurationDisplay}\n" +
            $"Vrsta sadržaja: {item.ContentType}\n" +
            $"Izvor: {item.Source}\n" +
            (item.PlaylistItemCount.HasValue ? $"Broj stavki u plejlisti: {item.PlaylistItemCount.Value}\n" : string.Empty) +
            $"URL: {item.Url}";

        MessageBox.Show(details, "Informacije o sadržaju – Dare Media Downloader", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private async Task OpenSelectedSearchPlaylistAsync()
    {
        var target = SelectedSearchResult ?? SearchResults.FirstOrDefault(r => r.IsSelected);
        if (target == null)
        {
            AnnounceAndSetStatus("Izaberite plejlistu iz rezultata pretrage.");
            return;
        }

        PlaylistInput = target.Url;
        SelectedTabIndex = 4; // Plejliste
        await LoadPlaylistAsync();
    }

    private async Task InspectUrlForTabAsync(string input, bool isAudioTab)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            AnnounceAndSetStatus("Unesite URL adresu za analizu.");
            return;
        }

        IsBusy = true;
        AnnounceAndSetStatus("Analiziranje sadržaja u toku...");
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

            if (info == null)
            {
                var msg = "Nije moguće učitati podatke za uneti link.";
                if (isAudioTab) AudioInspectedInfo = msg;
                else VideoInspectedInfo = msg;
                AnnounceAndSetStatus(msg);
                return;
            }

            var sizePart = string.IsNullOrWhiteSpace(info.FileSizeEstimate) ? "Nije dostupna unapred" : info.FileSizeEstimate;
            var summary = $"Naziv: {info.Title} | Izvođač/Autor: {(string.IsNullOrWhiteSpace(info.Author) ? "-" : info.Author)} | Trajanje: {info.DurationDisplay} | Veličina: {sizePart} | Izvor: {info.Source}";
            if (isAudioTab)
            {
                AudioInspectedInfo = summary;
                if (info.IsPlaylist) AudioIsPlaylist = true;
            }
            else
            {
                VideoInspectedInfo = summary;
                if (info.IsPlaylist) VideoIsPlaylist = true;
            }
            AnnounceAndSetStatus($"Analiza završena: {info.Title}");
        }
        catch (Exception ex)
        {
            AnnounceAndSetStatus($"Greška pri analizi: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void DownloadFromAudioTab()
    {
        var input = AudioUrlInput.Trim();
        if (string.IsNullOrWhiteSpace(input))
        {
            AnnounceAndSetStatus("Unesite URL adresu u kartici Audio.");
            return;
        }

        var url = IsHttpUrl(input) ? input : $"ytsearch1:{input}";
        EnqueueMediaItem(
            input, url, string.Empty, "Audio",
            MediaDownloadKind.Audio,
            SelectedAudioPreset.Format,
            SelectedAudioPreset.Quality,
            AudioIsPlaylist);

        SelectedTabIndex = 5;
    }

    private void DownloadFromVideoTab()
    {
        var input = VideoUrlInput.Trim();
        if (string.IsNullOrWhiteSpace(input))
        {
            AnnounceAndSetStatus("Unesite URL adresu u kartici Video.");
            return;
        }

        var url = IsHttpUrl(input) ? input : $"ytsearch1:{input}";

        if (VideoExtractAudioOnly)
        {
            var preset = SupportedFormatOptions.FindAudioPreset(_settings.DefaultAudioFormat, _settings.DefaultAudioQuality);
            EnqueueMediaItem(
                $"{input} (Izdvojen zvuk)", url, string.Empty, "Video -> Audio",
                MediaDownloadKind.Audio,
                preset.Format,
                preset.Quality,
                VideoIsPlaylist);
        }
        else
        {
            EnqueueMediaItem(
                input, url, string.Empty, "Video",
                MediaDownloadKind.Video,
                SelectedVideoFormat.Id,
                SelectedVideoResolution.Id,
                VideoIsPlaylist);
        }

        SelectedTabIndex = 5;
    }

    private async Task LoadPlaylistAsync()
    {
        var input = PlaylistInput.Trim();
        if (string.IsNullOrWhiteSpace(input))
        {
            AnnounceAndSetStatus("Unesite link plejliste ili pojam za pretragu plejlista.");
            return;
        }

        IsBusy = true;
        AnnounceAndSetStatus("Učitavanje plejliste u toku...");
        try
        {
            List<MediaSearchResult> items;
            if (IsHttpUrl(input))
            {
                items = await _ytDlp.LoadPlaylistItemsAsync(input, 200, _settings.CookiesFilePath);
            }
            else
            {
                items = await _ytDlp.SearchAsync(input, SearchScope.YouTubePlaylistsOnly, 20, _settings.CookiesFilePath);
            }

            PlaylistItems.Clear();
            foreach (var it in items)
                PlaylistItems.Add(it);

            if (PlaylistItems.Count > 0)
            {
                SelectedPlaylistItem = PlaylistItems[0];
                PlaylistStatusInfo = $"Učitano stavki: {PlaylistItems.Count}. Označite željene stavke ili preuzmite celu plejlistu.";
                AnnounceAndSetStatus(PlaylistStatusInfo);
            }
            else
            {
                PlaylistStatusInfo = "Nisu pronađene stavke u zadatoj plejlisti.";
                AnnounceAndSetStatus(PlaylistStatusInfo);
            }
        }
        catch (Exception ex)
        {
            PlaylistStatusInfo = $"Greška pri učitavanju plejliste: {ex.Message}";
            AnnounceAndSetStatus(PlaylistStatusInfo);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void DownloadSelectedPlaylistItems()
    {
        var chosen = PlaylistItems.Where(p => p.IsSelected).ToList();
        if (chosen.Count == 0 && SelectedPlaylistItem != null)
            chosen.Add(SelectedPlaylistItem);

        if (chosen.Count == 0)
        {
            AnnounceAndSetStatus("Izaberite bar jednu stavku iz plejliste.");
            return;
        }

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

        AnnounceAndSetStatus($"Dodato stavki iz plejliste u preuzimanja: {chosen.Count}.");
        SelectedTabIndex = 5;
    }

    private void DownloadEntirePlaylist()
    {
        var input = PlaylistInput.Trim();
        if (IsHttpUrl(input))
        {
            if (PlaylistDownloadAsAudio)
            {
                EnqueueMediaItem($"Plejlista ({input})", input, string.Empty, "Plejlista",
                    MediaDownloadKind.Audio, PlaylistAudioPreset.Format, PlaylistAudioPreset.Quality, isPlaylist: true);
            }
            else
            {
                EnqueueMediaItem($"Plejlista ({input})", input, string.Empty, "Plejlista",
                    MediaDownloadKind.Video, PlaylistVideoFormat.Id, PlaylistVideoResolution.Id, isPlaylist: true);
            }

            SelectedTabIndex = 5;
            return;
        }

        if (PlaylistItems.Count == 0)
        {
            AnnounceAndSetStatus("Prvo učitajte plejlistu.");
            return;
        }

        foreach (var item in PlaylistItems)
            item.IsSelected = true;

        DownloadSelectedPlaylistItems();
    }

    private void EnqueueMediaItem(
        string title,
        string url,
        string author,
        string source,
        MediaDownloadKind kind,
        string format,
        string quality,
        bool isPlaylist)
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
        AnnounceAndSetStatus($"Dodato u red za preuzimanje: {title}");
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
        foreach (var h in items)
            HistoryItems.Add(h);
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

        EnqueueMediaItem(
            SelectedHistoryItem.Title,
            SelectedHistoryItem.Url,
            SelectedHistoryItem.Author,
            SelectedHistoryItem.Source,
            kind,
            SelectedHistoryItem.Format,
            SelectedHistoryItem.Quality,
            isPlaylist: false);

        SelectedTabIndex = 5;
    }

    private void DeleteSelectedHistoryItem()
    {
        if (SelectedHistoryItem == null) return;
        _database.DeleteHistoryItem(SelectedHistoryItem.Id);
        LoadHistory();
        AnnounceAndSetStatus("Stavka je obrisana iz istorije.");
    }

    private void ClearAllHistory()
    {
        var res = MessageBox.Show(
            "Da li ste sigurni da želite da obrišete celu istoriju preuzimanja?",
            "Dare Media Downloader",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (res != MessageBoxResult.Yes) return;

        _database.ClearHistory();
        LoadHistory();
        AnnounceAndSetStatus("Istorija preuzimanja je obrisana.");
    }

    private void BrowseDownloadFolder()
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Izaberite podrazumevani folder za preuzimanje",
            InitialDirectory = Directory.Exists(SettingsDownloadFolder) ? SettingsDownloadFolder : _paths.DefaultDownloadDirectory
        };
        if (dlg.ShowDialog() == true)
        {
            SettingsDownloadFolder = dlg.FolderName;
            AnnounceAndSetStatus($"Izabran folder: {SettingsDownloadFolder}");
        }
    }

    private void BrowseCookiesFile()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Izaberite cookies.txt datoteku (opciono)",
            Filter = "Tekstualne datoteke (*.txt)|*.txt|Sve datoteke (*.*)|*.*"
        };
        if (dlg.ShowDialog() == true)
        {
            SettingsCookiesFilePath = dlg.FileName;
        }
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
        _settings.Language = SettingsLanguage;
        _settings.AutoCheckUpdates = SettingsAutoCheckUpdates;
        _settings.SaveDownloadHistory = SettingsSaveDownloadHistory;
        _settings.CookiesFilePath = SettingsCookiesFilePath?.Trim() ?? string.Empty;

        _database.SaveSettings(_settings);
        _downloadManager.UpdateConcurrency(_settings.MaxConcurrentDownloads);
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

        AnnounceAndSetStatus("Podešavanja su uspešno sačuvana.");
    }

    private void ResetSettings()
    {
        _settings = new AppSettings { DownloadFolder = _paths.DefaultDownloadDirectory };
        _database.SaveSettings(_settings);
        ApplySettingsToUi();
        AnnounceAndSetStatus("Podešavanja su vraćena na podrazumevane vrednosti.");
    }

    private void ApplySettingsToUi()
    {
        SettingsDownloadFolder = _settings.DownloadFolder;
        SettingsAudioFormat = _settings.DefaultAudioFormat;
        SettingsAudioQuality = _settings.DefaultAudioQuality;
        SettingsVideoFormat = _settings.DefaultVideoFormat;
        SettingsVideoResolution = _settings.DefaultVideoResolution;
        SettingsMaxConcurrentDownloads = _settings.MaxConcurrentDownloads;
        SettingsLanguage = _settings.Language;
        SettingsAutoCheckUpdates = _settings.AutoCheckUpdates;
        SettingsSaveDownloadHistory = _settings.SaveDownloadHistory;
        SettingsCookiesFilePath = _settings.CookiesFilePath;
        Loc.CurrentLanguage = _settings.Language;
    }

    private async Task CheckAppUpdatesAsync(bool showUpToDateDialog)
    {
        IsBusy = true;
        AnnounceAndSetStatus("Provera dostupnosti nove verzije na GitHub-u...");
        try
        {
            var info = await _updateChecker.CheckForUpdatesAsync(_settings.UpdateManifestUrl);
            UpdateStatusText = info.Message;
            AnnounceAndSetStatus(info.Message);

            if (info.IsUpdateAvailable)
            {
                var prompt = info.CanAutoUpdate
                    ? $"{info.Message}\n\n{info.ReleaseNotes}\n\nDa li želite da program automatski preuzme novu Portable verziju, bezbedno je ažurira (čuvajući sva podešavanja i istoriju) i ponovo se pokrene?"
                    : $"{info.Message}\n\n{info.ReleaseNotes}\n\nDa li želite da otvorite GitHub Releases stranicu za preuzimanje nove verzije?";

                var answer = MessageBox.Show(
                    prompt,
                    "Dostupno ažuriranje – Dare Media Downloader",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);

                if (answer == MessageBoxResult.Yes)
                {
                    if (info.CanAutoUpdate)
                    {
                        AnnounceAndSetStatus("Preuzimanje ažuriranja u toku...");
                        var (ok, msg) = await _updateChecker.DownloadAndStagePortableUpdateAsync(info, _paths.BaseDirectory);
                        UpdateStatusText = msg;
                        AnnounceAndSetStatus(msg);

                        if (ok)
                        {
                            MessageBox.Show(msg, "Ažuriranje spremno – Dare Media Downloader", MessageBoxButton.OK, MessageBoxImage.Information);
                            Application.Current?.Shutdown();
                            return;
                        }
                        else
                        {
                            var openPage = MessageBox.Show(
                                $"{msg}\n\nŽelite li da otvorite GitHub stranicu izdanja u pregledaču?",
                                "Ažuriranje – Dare Media Downloader",
                                MessageBoxButton.YesNo,
                                MessageBoxImage.Warning);
                            if (openPage == MessageBoxResult.Yes)
                                OpenUrlInBrowser(info.ReleasePageUrl);
                        }
                    }
                    else
                    {
                        OpenUrlInBrowser(info.ReleasePageUrl);
                    }
                }
            }
            else if (showUpToDateDialog)
            {
                MessageBox.Show(info.Message, "Provera ažuriranja – Dare Media Downloader", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task UpdateYtDlpAsync()
    {
        var confirm = MessageBox.Show(
            "Da li želite da proverite i ažurirate ugrađenu yt-dlp komponentu?",
            "Ažuriranje yt-dlp – Dare Media Downloader",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes) return;

        IsBusy = true;
        AnnounceAndSetStatus("Ažuriranje yt-dlp komponente u toku...");
        try
        {
            var (ok, output) = await _ytDlp.UpdateYtDlpAsync();
            YtDlpVersion = await _ytDlp.GetVersionAsync();
            UpdateStatusText = output;
            AnnounceAndSetStatus(ok ? $"yt-dlp ažuriran. Trenutna verzija: {YtDlpVersion}" : "Ažuriranje yt-dlp nije uspelo.");
            MessageBox.Show(string.IsNullOrWhiteSpace(output) ? $"Trenutna verzija: {YtDlpVersion}" : output,
                "yt-dlp ažuriranje", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void SetAllSelection(ObservableCollection<MediaSearchResult> collection, bool selected, string announcement)
    {
        foreach (var item in collection)
            item.IsSelected = selected;
        AnnounceAndSetStatus(announcement);
    }

    private void AnnounceAndSetStatus(string message)
    {
        StatusMessage = message;
        _announcer.Announce(message);
    }

    private static bool IsHttpUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    private static void OpenUrlInBrowser(string url)
    {
        if (!IsHttpUrl(url)) return;
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch { }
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
