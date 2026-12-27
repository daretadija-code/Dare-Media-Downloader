using DareMediaDownloader.Models;
using DareMediaDownloader.Services;
using DareMediaDownloader.ViewModels;
using DareMediaDownloader.Views;
using Microsoft.Win32;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace DareMediaDownloader;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly AccessibilityAnnouncer _announcer;
    private readonly DispatcherTimer _playerTimer;
    private readonly SystemTrayService _trayService;
    private VideoScreenWindow? _videoScreenWindow;
    private bool _isDraggingSeekSlider;
    private bool _isUpdatingCustomFolderUi;

    public MainWindow()
    {
        InitializeComponent();

        var paths = new PortablePathService();
        var database = new DatabaseService(paths.DatabasePath);
        var ytDlp = new YtDlpService(paths);
        _announcer = new AccessibilityAnnouncer();
        _announcer.AttachLiveRegion(LiveStatusTextBlock);

        _viewModel = new MainViewModel(paths, database, ytDlp, _announcer);
        DataContext = _viewModel;

        _trayService = new SystemTrayService(this, RestoreFromTray, () => Dispatcher.BeginInvoke(Close));

        _playerTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _playerTimer.Tick += (_, _) =>
        {
            if (!_isDraggingSeekSlider && BuiltInMediaPlayer.NaturalDuration.HasTimeSpan)
            {
                _viewModel.OnPlayerPositionTick(
                    BuiltInMediaPlayer.Position.TotalSeconds,
                    BuiltInMediaPlayer.NaturalDuration.TimeSpan.TotalSeconds);
            }
        };

        BuiltInMediaPlayer.Volume = _viewModel.PlayerVolume / 100.0;
        BuiltInMediaPlayer.IsMuted = _viewModel.PlayerIsMuted;
        BuiltInMediaPlayer.SpeedRatio = _viewModel.PlayerSpeed;

        _viewModel.PlayerLoadRequested += OnPlayerLoadRequested;
        _viewModel.PlayerPlayRequested += () =>
        {
            BuiltInMediaPlayer.Play();
            _playerTimer.Start();
            if (_viewModel.Settings.PlayerShowVideoOnPlay && _videoScreenWindow == null)
                OpenVideoScreen();
        };
        _viewModel.PlayerPauseRequested += () =>
        {
            BuiltInMediaPlayer.Pause();
            _playerTimer.Stop();
        };
        _viewModel.PlayerStopRequested += () =>
        {
            BuiltInMediaPlayer.Stop();
            _playerTimer.Stop();
            CloseVideoScreen();
        };
        _viewModel.PlayerSeekDeltaRequested += delta =>
        {
            if (BuiltInMediaPlayer.NaturalDuration.HasTimeSpan)
            {
                var target = BuiltInMediaPlayer.Position + TimeSpan.FromSeconds(delta);
                if (target < TimeSpan.Zero) target = TimeSpan.Zero;
                var max = BuiltInMediaPlayer.NaturalDuration.TimeSpan;
                if (target > max) target = max;
                BuiltInMediaPlayer.Position = target;
                _viewModel.OnPlayerPositionTick(target.TotalSeconds, max.TotalSeconds);
            }
        };
        _viewModel.PlayerSeekAbsoluteRequested += sec =>
        {
            if (BuiltInMediaPlayer.NaturalDuration.HasTimeSpan)
            {
                var max = BuiltInMediaPlayer.NaturalDuration.TimeSpan.TotalSeconds;
                BuiltInMediaPlayer.Position = TimeSpan.FromSeconds(Math.Clamp(sec, 0, max));
            }
        };
        _viewModel.PlayerVolumeApplyRequested += (vol, muted) =>
        {
            BuiltInMediaPlayer.Volume = Math.Clamp(vol, 0.0, 1.0);
            BuiltInMediaPlayer.IsMuted = muted;
        };
        _viewModel.PlayerSpeedApplyRequested += spd =>
        {
            try { BuiltInMediaPlayer.SpeedRatio = Math.Clamp(spd, 0.5, 2.5); } catch { }
        };

        _viewModel.LanguageChanged += RebuildFavoritesTree;
        RebuildFavoritesTree();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.EnsureLicenseAccepted(this))
        {
            Close();
            return;
        }

        await _viewModel.InitializeAsync();
        RebuildFavoritesTree();
        FocusActiveTabPrimaryControl();
    }

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized && _viewModel.Settings.MinimizeToTray)
        {
            Hide();
            _trayService.ShowInTray($"Dare Media Downloader {_viewModel.AppVersion}");
        }
    }

    private void RestoreFromTray()
    {
        Dispatcher.BeginInvoke(() =>
        {
            _trayService.HideFromTray();
            Show();
            WindowState = WindowState.Normal;
            Activate();
        });
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_viewModel.DownloadManager.ActiveCount > 0 || _viewModel.DownloadManager.QueuedCount > 0)
        {
            var res = MessageBox.Show(
                this,
                _viewModel.Loc["ConfirmExitActiveDownloads"],
                _viewModel.Loc["AppTitle"],
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (res != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _playerTimer.Stop();
        CloseVideoScreen();
        _trayService.Dispose();
        try { BuiltInMediaPlayer.Stop(); } catch { }
        base.OnClosed(e);
    }

    // ======================== GLOBAL KEYBOARD SHORTCUTS (TCA F1-F12, Alt+1..4, Ctrl+Space/O/S/Q/,) ========================
    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // CRITICAL NVDA FIX: Never intercept keys while a Menu, MenuItem, or ContextMenu popup has focus!
        if (AccessibleContextMenuHelper.IsMenuFocused())
            return;

        // Global TCA Player Function Keys (F1–F12)
        if (Keyboard.Modifiers == ModifierKeys.None && e.Key is >= Key.F1 and <= Key.F12)
        {
            HandleGlobalFunctionKey(e.Key);
            e.Handled = true;
            return;
        }

        // Alt+1..4 switch tabs, Alt+I/F/Q/N/U/S/R/L/E/C/B/V/P jump directly to controls
        if (Keyboard.Modifiers == ModifierKeys.Alt)
        {
            switch (e.SystemKey)
            {
                case Key.D1: _viewModel.SelectedTabIndex = 0; FocusActiveTabPrimaryControl(); e.Handled = true; return;
                case Key.D2: _viewModel.SelectedTabIndex = 1; FocusActiveTabPrimaryControl(); e.Handled = true; return;
                case Key.D3: _viewModel.SelectedTabIndex = 2; FocusActiveTabPrimaryControl(); e.Handled = true; return;
                case Key.D4: _viewModel.SelectedTabIndex = 3; FocusActiveTabPrimaryControl(); e.Handled = true; return;
                case Key.I: _viewModel.SelectedTabIndex = 0; UrlInputBox.Focus(); e.Handled = true; return;
                case Key.F:
                    if (_viewModel.SelectedTabIndex == 3) FavoritesTree.Focus();
                    else { _viewModel.SelectedTabIndex = 0; TcaFormatCombo.Focus(); }
                    e.Handled = true; return;
                case Key.Q:
                    _viewModel.SelectedTabIndex = 0;
                    if (_viewModel.IsTcaAudioSelected) TcaAudioBitrateCombo.Focus(); else TcaVideoResCombo.Focus();
                    e.Handled = true; return;
                case Key.N: _viewModel.SelectedTabIndex = 0; TcaOutputNameCombo.Focus(); e.Handled = true; return;
                case Key.U: _viewModel.SelectedTabIndex = 0; CustomLocationCheckBox.Focus(); e.Handled = true; return;
                case Key.S: _viewModel.SelectedTabIndex = 1; SearchQueryBox.Focus(); e.Handled = true; return;
                case Key.R: _viewModel.SelectedTabIndex = 1; SearchResultsList.Focus(); e.Handled = true; return;
                case Key.L: _viewModel.SelectedTabIndex = 2; DownloadsList.Focus(); e.Handled = true; return;
                case Key.E: _viewModel.SelectedTabIndex = 2; DownloadStatusBox.Focus(); e.Handled = true; return;
                case Key.C: _viewModel.SelectedTabIndex = 3; FavoritesList.Focus(); e.Handled = true; return;
                case Key.B: _viewModel.SelectedTabIndex = 3; FavoritesSearchBox.Focus(); e.Handled = true; return;
                case Key.V:
                    if (VolumeSlider.IsKeyboardFocusWithin) SpeedSlider.Focus(); else VolumeSlider.Focus();
                    e.Handled = true; return;
                case Key.P: VideoScreenCheckBox.Focus(); e.Handled = true; return;
            }
        }

        // Ctrl combinations
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.Space: _viewModel.AnnounceCurrentTab(); e.Handled = true; return;
                case Key.O: _viewModel.AnnounceDownloadOptions(); e.Handled = true; return;
                case Key.S: _viewModel.AnnounceDownloadStats(); e.Handled = true; return;
                case Key.Q: OpenQuickSettingsDialog(); e.Handled = true; return;
                case Key.OemComma: OpenOptionsDialog(); e.Handled = true; return;
            }
        }
    }

    private void HandleGlobalFunctionKey(Key key)
    {
        switch (key)
        {
            case Key.F1: _viewModel.PlayerRewindByStep(); break;
            case Key.F2: if (_viewModel.PlayerPlayPauseCommand.CanExecute(null)) _viewModel.PlayerPlayPauseCommand.Execute(null); break;
            case Key.F3: _viewModel.PlayerForwardByStep(); break;
            case Key.F4: if (_viewModel.PlayerStopCommand.CanExecute(null)) _viewModel.PlayerStopCommand.Execute(null); break;
            case Key.F5: _viewModel.PlayerVolume -= 5; _announcer.Announce($"{_viewModel.Loc["PlayerVolumeLabel"]} {_viewModel.PlayerVolumeDisplay}"); break;
            case Key.F6: _viewModel.PlayerVolume += 5; _announcer.Announce($"{_viewModel.Loc["PlayerVolumeLabel"]} {_viewModel.PlayerVolumeDisplay}"); break;
            case Key.F7: _viewModel.PlayerSpeedDown(); break;
            case Key.F8: _viewModel.PlayerSpeedUp(); break;
            case Key.F9: _viewModel.AnnouncePlayerTime(); break;
            case Key.F10: _viewModel.AnnouncePlayerTitle(); break;
            case Key.F11: ToggleVideoScreen(); break;
            case Key.F12: _viewModel.ToggleScreenReaderMessages(); break;
        }
    }

    private void FocusActiveTabPrimaryControl()
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            switch (_viewModel.SelectedTabIndex)
            {
                case 0: UrlInputBox.Focus(); break;
                case 1: SearchQueryBox.Focus(); break;
                case 2: DownloadsList.Focus(); break;
                case 3: FavoritesTree.Focus(); break;
            }
        });
    }

    // ======================== TOP MENU HANDLERS ========================
    private void MenuLiveChat_Click(object sender, RoutedEventArgs e)
    {
        var initial = YtDlpService.DetectUrlType(_viewModel.QuickInput) is UrlContentType.YouTubeVideo ? _viewModel.QuickInput : "";
        var win = new LiveChatWindow(_viewModel.Loc, _announcer, initial) { Owner = this };
        win.ShowDialog();
    }

    private void MenuAudioExtractor_Click(object sender, RoutedEventArgs e)
    {
        var win = new AudioExtractorWindow(_viewModel.FfmpegService, _viewModel.Loc, _announcer) { Owner = this };
        win.ShowDialog();
    }

    private void MenuQuickSettings_Click(object sender, RoutedEventArgs e) => OpenQuickSettingsDialog();

    private void OpenQuickSettingsDialog()
    {
        var win = new QuickSettingsWindow(_viewModel.Settings, _viewModel.Loc) { Owner = this };
        if (win.ShowDialog() == true)
        {
            _viewModel.TcaSelectedFormat = win.SelectedFormat;
            _viewModel.TcaSelectedAudioBitrate = win.SelectedAudioBitrate;
            _viewModel.TcaOutputNameIndex = (int)win.SelectedNaming;
            _viewModel.Settings.PlayerRewindSeconds = win.SelectedRewindSeconds;
            _viewModel.Settings.PlayerForwardSeconds = win.SelectedForwardSeconds;
            _viewModel.Database.SaveSettings(_viewModel.Settings);
            _announcer.Announce(_viewModel.Loc["StatusSettingsSaved"], force: true);
        }
    }

    private async void MenuSupportedSites_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.SoundService.Play(SoundCue.Waiting);
        var sites = await _viewModel.YtDlpService.GetSupportedSitesAsync();
        var win = new SupportedSitesWindow(sites, _viewModel.Loc) { Owner = this };
        win.ShowDialog();
    }

    private void MenuCreateBackup_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = _viewModel.Loc["MenuCreateBackup"],
            Filter = "Dare Media Downloader Backup (*.dmd-backup.json)|*.dmd-backup.json|JSON (*.json)|*.json",
            FileName = $"DareMediaDownloader_Backup_{DateTime.Now:yyyyMMdd_HHmm}.dmd-backup.json"
        };
        if (dlg.ShowDialog(this) == true)
        {
            _viewModel.Database.ExportBackup(dlg.FileName);
            _announcer.Announce(_viewModel.Loc["StatusBackupCreated"], force: true);
        }
    }

    private void MenuRestoreBackup_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = _viewModel.Loc["MenuRestoreBackup"],
            Filter = "Dare Media Downloader Backup (*.dmd-backup.json;*.json)|*.dmd-backup.json;*.json|All files (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) == true)
        {
            var (favs, hists) = _viewModel.Database.ImportBackup(dlg.FileName);
            _viewModel.ReloadVideoLists();
            RebuildFavoritesTree();
            _viewModel.FilterFavoritesByTree("all");
            _announcer.Announce(string.Format(_viewModel.Loc["StatusBackupRestored"], favs, hists), force: true);
        }
    }

    private void MenuOptions_Click(object sender, RoutedEventArgs e) => OpenOptionsDialog(OptionsWindow.TabGeneral);

    private void OpenOptionsDialog(int initialTabIndex = OptionsWindow.TabGeneral)
    {
        bool wasPlaying = _viewModel.PlayerIsPlaying;
        if (wasPlaying) BuiltInMediaPlayer.Pause();

        var win = new OptionsWindow(_viewModel, _announcer, initialTabIndex) { Owner = this };
        if (win.ShowDialog() == true)
        {
            _viewModel.ApplySettingsChangesAfterDialog(win.LanguageWasChanged);
        }

        if (wasPlaying) BuiltInMediaPlayer.Play();
    }

    private void MenuUpdates_Click(object sender, RoutedEventArgs e) => OpenOptionsDialog(OptionsWindow.TabUpdates);
    private void MenuHistory_Click(object sender, RoutedEventArgs e) => SecondaryInfoWindows.ShowHistoryWindow(this, _viewModel);
    private void MenuChangelog_Click(object sender, RoutedEventArgs e) => OpenOptionsDialog(OptionsWindow.TabWhatsNew);
    private void MenuStats_Click(object sender, RoutedEventArgs e) => SecondaryInfoWindows.ShowStatsWindow(this, _viewModel);
    private void MenuManual_Click(object sender, RoutedEventArgs e) => SecondaryInfoWindows.ShowManualWindow(this, _viewModel);
    private void MenuAbout_Click(object sender, RoutedEventArgs e) => OpenOptionsDialog(OptionsWindow.TabAbout);
    private void MenuExit_Click(object sender, RoutedEventArgs e) => Close();

    // ======================== TAB 1: URL HANDLERS ========================
    private void UrlInputBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            OpenUrlContextMenu(UrlInputBox);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.B)
        {
            _viewModel.QuickInput = string.Empty;
            _announcer.Announce(_viewModel.Loc["StatusUrlCleared"]);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && (e.Key == Key.R || e.Key == Key.P))
        {
            _ = PlayWithOptionalQualityPromptAsync(_viewModel.QuickInput, _viewModel.QuickInput);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.D)
        {
            _ = DownloadUrlDirectAsync(_viewModel.QuickInput);
            e.Handled = true;
        }
    }

    private void UrlPreviewBtn_Click(object sender, RoutedEventArgs e) => _ = _viewModel.InspectCurrentUrlPreviewAsync(announceResult: true);

    private void UrlPreviewChooseItems_Click(object sender, RoutedEventArgs e)
    {
        var preview = _viewModel.CurrentUrlPreview;
        if (preview == null || preview.Items.Count == 0) return;
        OpenMultipleSelectionDialog($"{_viewModel.Loc["BtnPreviewChooseItems"]} — {preview.Title}", preview.Items, preview.Title);
    }

    private void UrlOptionsBtn_Click(object sender, RoutedEventArgs e) => OpenUrlContextMenu(UrlOptionsBtn);
    private void UrlPlayNow_Click(object sender, RoutedEventArgs e)
    {
        var preview = _viewModel.CurrentUrlPreview;
        if (preview?.Source.Engine == DownloadEngineType.PodcastRssFeed && preview.Items.Count > 0)
        {
            var firstEp = preview.Items[0];
            _ = PlayWithOptionalQualityPromptAsync(firstEp.Url, firstEp.Title);
            return;
        }
        _ = PlayWithOptionalQualityPromptAsync(_viewModel.QuickInput, preview?.Title ?? _viewModel.QuickInput);
    }
    private void UrlDownloadNow_Click(object sender, RoutedEventArgs e) => _ = DownloadUrlDirectAsync(_viewModel.QuickInput);
    private void UrlClear_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.QuickInput = string.Empty;
        _announcer.Announce(_viewModel.Loc["StatusUrlCleared"]);
        UrlInputBox.Focus();
    }

    private void OpenUrlContextMenu(UIElement target)
    {
        var url = _viewModel.QuickInput.Trim();
        var detected = MediaSourceDetector.Detect(url);
        if (detected.Engine == DownloadEngineType.Invalid)
        {
            _announcer.Announce(_viewModel.Loc["ErrorInvalidUrl"], force: true);
            return;
        }
        if (detected.Engine == DownloadEngineType.UnsupportedDrm)
        {
            MessageBox.Show(this, detected.Note, detected.PlatformName, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var preview = _viewModel.CurrentUrlPreview;
        var title = preview != null && string.Equals(preview.Source.NormalizedUrl, detected.NormalizedUrl, StringComparison.OrdinalIgnoreCase)
            ? preview.Title
            : url;
        var cm = BuildDynamicMediaContextMenu(url, title, detected.LegacyUrlType, includeMultipleSearch: false, includeRemoveFav: false,
            author: preview?.Author ?? "", duration: preview?.DurationDisplay ?? "-", source: detected.PlatformName);
        AccessibleContextMenuHelper.OpenAccessible(cm, target);
    }

    private async Task DownloadUrlDirectAsync(string url)
    {
        var detected = MediaSourceDetector.Detect(url);
        if (detected.Engine == DownloadEngineType.Invalid)
        {
            _announcer.Announce(_viewModel.Loc["ErrorInvalidUrl"], force: true);
            return;
        }
        if (detected.Engine == DownloadEngineType.UnsupportedDrm)
        {
            MessageBox.Show(this, detected.Note, detected.PlatformName, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var type = detected.LegacyUrlType;
        if (detected.Engine == DownloadEngineType.YouTubeExisting)
        {
            // Existing YouTube flow preserved untouched!
            if (type is UrlContentType.YouTubeVideo or UrlContentType.YouTubeShort)
            {
                var info = await _viewModel.YtDlpService.GetDetailedInfoAsync(url, _viewModel.Settings.CookiesFilePath, 1);
                if (info?.IsLive == true)
                {
                    MessageBox.Show(this, _viewModel.Loc["ErrorLiveStreamBlocked"], _viewModel.Loc["AppTitle"], MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                _viewModel.EnqueueWithTcaOptions(url, info?.Title ?? url, info?.Author ?? "", "YouTube");
            }
            else
            {
                _viewModel.EnqueueWithTcaOptions(url, url, source: "YouTube", isPlaylist: type == UrlContentType.YouTubePlaylist, isChannel: type == UrlContentType.YouTubeChannel);
            }
            return;
        }

        // Non-YouTube multi-source flow: use existing preview or quickly inspect title before queueing
        var preview = _viewModel.CurrentUrlPreview;
        if (preview == null || !string.Equals(preview.Source.NormalizedUrl, detected.NormalizedUrl, StringComparison.OrdinalIgnoreCase))
        {
            preview = await _viewModel.InspectCurrentUrlPreviewAsync(announceResult: false);
        }
        if (preview?.IsLive == true)
        {
            MessageBox.Show(this, _viewModel.Loc["ErrorLiveStreamBlocked"], _viewModel.Loc["AppTitle"], MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _viewModel.EnqueueWithTcaOptions(
            url,
            preview?.Title ?? url,
            preview?.Author ?? "",
            detected.PlatformName,
            isPlaylist: preview?.IsCollection == true && detected.Engine != DownloadEngineType.PodcastRssFeed);
    }

    private void BrowseCustomFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = _viewModel.Loc["SettingsDownloadFolderLabel"] };
        if (dlg.ShowDialog(this) == true)
        {
            _isUpdatingCustomFolderUi = true;
            _viewModel.SetCustomDownloadFolder(dlg.FolderName);
            _isUpdatingCustomFolderUi = false;
        }
    }

    private void CustomLocationCheckBox_Checked(object sender, RoutedEventArgs e)
    {
        if (_isUpdatingCustomFolderUi) return;
        BrowseCustomFolder_Click(sender, e);
    }

    private void CustomLocationCheckBox_Unchecked(object sender, RoutedEventArgs e)
    {
        if (_isUpdatingCustomFolderUi) return;
        _viewModel.ResetDefaultDownloadFolder();
    }

    // ======================== TAB 2: SEARCH HANDLERS ========================
    private void SearchQueryBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            OpenSearchOptionsMenu(SearchQueryBox);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.B)
        {
            ClearSearch();
            e.Handled = true;
        }
    }

    private void SearchMenuBtn_Click(object sender, RoutedEventArgs e) => OpenSearchOptionsMenu(SearchMenuBtn);

    private void OpenSearchOptionsMenu(UIElement target)
    {
        var loc = _viewModel.Loc;
        var cm = new ContextMenu();
        var hasText = !string.IsNullOrWhiteSpace(_viewModel.SearchQuery);

        if (hasText)
        {
            cm.Items.Add(MakeMenuItem(loc["SearchMenuVideos"], () => _ = _viewModel.ExecuteSearchWithScopeAsync(SearchScope.YouTubeVideosOnly)));
            cm.Items.Add(MakeMenuItem(loc["SearchMenuPlaylists"], () => _ = _viewModel.ExecuteSearchWithScopeAsync(SearchScope.YouTubePlaylistsOnly)));
            cm.Items.Add(MakeMenuItem(loc["SearchMenuChannels"], () => _ = _viewModel.ExecuteSearchWithScopeAsync(SearchScope.YouTubeChannelsOnly)));
            cm.Items.Add(MakeMenuItem(loc["SearchMenuSoundCloud"], () => _ = _viewModel.ExecuteSearchWithScopeAsync(SearchScope.SoundCloud)));
            cm.Items.Add(new Separator());
        }

        if (hasText || _viewModel.SearchResults.Count > 0)
            cm.Items.Add(MakeMenuItem(loc["SearchMenuClear"], ClearSearch));

        var limitMenu = new MenuItem { Header = $"{loc["SearchMenuLimit"]} ({_viewModel.Settings.SearchResultLimit})" };
        foreach (int lim in SupportedFormatOptions.SearchLimits)
        {
            int captured = lim;
            var mi = new MenuItem { Header = $"{lim}", IsChecked = _viewModel.Settings.SearchResultLimit == lim };
            mi.Click += (_, _) => _viewModel.SetSearchResultLimit(captured);
            limitMenu.Items.Add(mi);
        }
        cm.Items.Add(limitMenu);

        AccessibleContextMenuHelper.OpenAccessible(cm, target);
    }

    private void ClearSearch()
    {
        _viewModel.SearchQuery = string.Empty;
        _viewModel.SearchResults.Clear();
        _announcer.Announce(_viewModel.Loc["StatusSearchCleared"]);
        SearchQueryBox.Focus();
    }

    private void SearchResultsList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        e.Handled = true;
        OpenSearchResultContextMenu();
    }

    private void OpenSearchResultContextMenu()
    {
        if (SearchResultsList.SelectedItem is not MediaSearchResult item)
        {
            if (_viewModel.SearchResults.Count == 0) return;
            SearchResultsList.SelectedIndex = 0;
            item = (MediaSearchResult)SearchResultsList.SelectedItem;
        }

        var type = item.IsChannel ? UrlContentType.YouTubeChannel
            : (item.IsPlaylist ? UrlContentType.YouTubePlaylist : YtDlpService.DetectUrlType(item.Url));
        var cm = BuildDynamicMediaContextMenu(item.Url, item.Title, type, includeMultipleSearch: _viewModel.SearchResults.Count > 1, includeRemoveFav: false, author: item.Author, duration: item.DurationDisplay, source: item.Source);
        SearchResultsList.ContextMenu = cm;
        var container = SearchResultsList.ItemContainerGenerator.ContainerFromItem(item) as UIElement ?? SearchResultsList;
        AccessibleContextMenuHelper.OpenAccessible(cm, container);
    }

    private void DownloadsList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        e.Handled = true;
        OpenDownloadsContextMenu();
    }

    private void FavoritesList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        e.Handled = true;
        if (FavoritesList.SelectedItem is not FavoriteItem fav)
        {
            if (_viewModel.Favorites.Count == 0) return;
            FavoritesList.SelectedIndex = 0;
            fav = (FavoriteItem)FavoritesList.SelectedItem;
        }
        OpenFavoriteContextMenu(fav);
    }

    private void OpenFavoriteContextMenu(FavoriteItem fav)
    {
        var type = fav.IsChannel ? UrlContentType.YouTubeChannel
            : (fav.IsPlaylist ? UrlContentType.YouTubePlaylist : YtDlpService.DetectUrlType(fav.Url));
        var cm = BuildDynamicMediaContextMenu(fav.Url, fav.Title, type, includeMultipleSearch: false, includeRemoveFav: true, favId: fav.Id, author: fav.Author, duration: fav.DurationDisplay, source: fav.Source);
        if (_viewModel.Favorites.Count > 1)
        {
            cm.Items.Add(new Separator());
            cm.Items.Add(MakeMenuItem(_viewModel.Loc["CtxMultipleFavoritesDownload"], () =>
            {
                var asResults = _viewModel.Favorites.Select(f => new MediaSearchResult
                {
                    Title = f.Title, Author = f.Author, Url = f.Url, Source = f.Source, DurationDisplay = f.DurationDisplay, IsPlaylist = f.IsPlaylist, IsChannel = f.IsChannel
                });
                OpenMultipleSelectionDialog(_viewModel.Loc["CtxMultipleFavoritesDownload"], asResults, "Favorites");
            }));
        }
        FavoritesList.ContextMenu = cm;
        var container = FavoritesList.ItemContainerGenerator.ContainerFromItem(fav) as UIElement ?? FavoritesList;
        AccessibleContextMenuHelper.OpenAccessible(cm, container);
    }

    private void SearchResultsList_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (SearchResultsList.SelectedItem is not MediaSearchResult item)
        {
            if (_viewModel.SearchResults.Count > 0 && (e.Key == Key.Enter || IsContextTriggerKey(e)))
            {
                SearchResultsList.SelectedIndex = 0;
                item = (MediaSearchResult)SearchResultsList.SelectedItem;
            }
            else return;
        }

        if (e.Key == Key.Enter || IsContextTriggerKey(e))
        {
            OpenSearchResultContextMenu();
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && (e.Key == Key.P || e.Key == Key.R))
        {
            _ = PlayWithOptionalQualityPromptAsync(item.Url, item.Title);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.D)
        {
            _viewModel.EnqueueWithTcaOptions(item.Url, item.Title, item.Author, item.Source, item.IsPlaylist, item.IsChannel);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.I)
        {
            _announcer.Announce(string.Format(_viewModel.Loc["AnnouncePositionInList"], SearchResultsList.SelectedIndex + 1, _viewModel.SearchResults.Count), force: true);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F)
        {
            var idx = TextPromptWindow.ShowGoToPosition(this, _viewModel.Loc, _viewModel.SearchResults.Count);
            if (idx.HasValue) { SearchResultsList.SelectedIndex = idx.Value; SearchResultsList.ScrollIntoView(SearchResultsList.SelectedItem); }
            e.Handled = true;
        }
    }

    private void SearchResultsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel.SelectedSearchResult is MediaSearchResult item)
            _ = PlayWithOptionalQualityPromptAsync(item.Url, item.Title);
    }

    private void SearchPlaySelected_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedSearchResult is MediaSearchResult item)
            _ = PlayWithOptionalQualityPromptAsync(item.Url, item.Title);
    }

    private void SearchDownloadSelected_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedSearchResult is MediaSearchResult item)
            _viewModel.EnqueueWithTcaOptions(item.Url, item.Title, item.Author, item.Source, item.IsPlaylist, item.IsChannel);
    }

    private void SearchMultipleDownload_Click(object sender, RoutedEventArgs e) => OpenMultipleSelectionDialog(_viewModel.Loc["CtxMultipleSearchDownload"], _viewModel.SearchResults, _viewModel.SearchQuery);

    private void SearchInfoSelected_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedSearchResult is MediaSearchResult item)
            _ = OpenMediaInfoAsync(item.Url);
    }

    private void SearchClear_Click(object sender, RoutedEventArgs e) => ClearSearch();

    // ======================== TAB 3: DOWNLOADS HANDLERS ========================
    private void DownloadsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        => _viewModel.NotifySelectedDownloadChanged();

    private void DownloadsList_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter || IsContextTriggerKey(e))
        {
            OpenDownloadsContextMenu();
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.I && _viewModel.Downloads.Count > 0)
        {
            _announcer.Announce(string.Format(_viewModel.Loc["AnnouncePositionInList"], DownloadsList.SelectedIndex + 1, _viewModel.Downloads.Count), force: true);
            e.Handled = true;
        }
    }

    private void OpenDownloadsContextMenu()
    {
        var loc = _viewModel.Loc;
        var cm = new ContextMenu();
        var sel = _viewModel.SelectedDownload;

        if (sel != null)
        {
            if (sel.Status == DownloadStatus.Completed && !string.IsNullOrWhiteSpace(sel.OutputPath) && File.Exists(sel.OutputPath))
            {
                cm.Items.Add(MakeMenuItem(loc["CtxPlayNow"], () => { if (_viewModel.PlayDownloadItemCommand.CanExecute(null)) _viewModel.PlayDownloadItemCommand.Execute(null); }));
                cm.Items.Add(MakeMenuItem(loc["CtxOpenFolder"], () => _viewModel.OpenFolderPublic(Path.GetDirectoryName(sel.OutputPath) ?? sel.TargetDirectory)));
            }
            else if (!sel.IsPlaylist && !sel.IsChannel)
            {
                cm.Items.Add(MakeMenuItem(loc["CtxPlayNow"], () => _ = PlayWithOptionalQualityPromptAsync(sel.Url, sel.Title)));
            }

            if (sel.CanPause) cm.Items.Add(MakeMenuItem(loc["BtnPause"], () => _viewModel.DownloadManager.Pause(sel)));
            if (sel.CanResume) cm.Items.Add(MakeMenuItem(loc["BtnResume"], () => _viewModel.DownloadManager.Resume(sel)));
            if (sel.CanCancel) cm.Items.Add(MakeMenuItem(loc["BtnCancel"], () => _viewModel.DownloadManager.Cancel(sel)));
            if (sel.CanRetry) cm.Items.Add(MakeMenuItem(loc["BtnRetry"], () => _viewModel.DownloadManager.Retry(sel)));

            if (sel.Status == DownloadStatus.Failed)
            {
                cm.Items.Add(MakeMenuItem(loc["CtxSeeError"], () =>
                {
                    var errText = string.IsNullOrWhiteSpace(sel.ErrorMessage) ? "Unknown error." : sel.ErrorMessage;
                    var res = MessageBox.Show(this, $"{errText}\n\n{loc["CtxCopyLink"]}?", loc["CtxSeeError"], MessageBoxButton.YesNo, MessageBoxImage.Error);
                    if (res == MessageBoxResult.Yes) Clipboard.SetText(errText);
                }));
            }

            cm.Items.Add(new Separator());
            cm.Items.Add(MakeMenuItem(loc["CtxOpenOnWeb"], () => _viewModel.OpenInBrowserPublic(sel.Url)));
            cm.Items.Add(MakeMenuItem(loc["CtxCopyLink"], () => { Clipboard.SetText(sel.Url); _announcer.Announce(loc["StatusLinkCopied"], force: true); }));
        }

        var genMenu = new MenuItem { Header = loc["CtxGeneralActions"] };
        genMenu.Items.Add(MakeMenuItem(loc["CtxClearFinished"], () => _viewModel.DownloadManager.ClearCompleted()));
        genMenu.Items.Add(MakeMenuItem(loc["CtxClearFailed"], () => _viewModel.DownloadManager.ClearFailed()));
        cm.Items.Add(new Separator());
        cm.Items.Add(genMenu);

        var container = sel != null ? DownloadsList.ItemContainerGenerator.ContainerFromItem(sel) as UIElement ?? DownloadsList : DownloadsList;
        AccessibleContextMenuHelper.OpenAccessible(cm, container);
    }

    // ======================== TAB 4: FAVORITES TREE & LIST HANDLERS ========================
    private void RebuildFavoritesTree()
    {
        if (FavoritesTree == null) return;
        var loc = _viewModel.Loc;
        FavoritesTree.Items.Clear();

        var root = new TreeViewItem { Header = loc["TcaTabFavorites"], Tag = "root", IsExpanded = true };
        var videosNode = new TreeViewItem { Header = loc["FavBranchVideos"], Tag = "branch:video", IsExpanded = true };
        foreach (var listName in _viewModel.FavoriteVideoLists)
        {
            videosNode.Items.Add(new TreeViewItem { Header = listName, Tag = $"videolist:{listName}" });
        }
        var playlistsNode = new TreeViewItem { Header = loc["FavBranchPlaylists"], Tag = "branch:playlist" };
        var channelsNode = new TreeViewItem { Header = loc["FavBranchChannels"], Tag = "branch:channel" };

        root.Items.Add(videosNode);
        root.Items.Add(playlistsNode);
        root.Items.Add(channelsNode);
        FavoritesTree.Items.Add(root);
    }

    private void FavoritesTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (FavoritesTree.SelectedItem is not TreeViewItem tvi || tvi.Tag is not string tag) return;
        if (tag == "root") _viewModel.FilterFavoritesByTree("all");
        else if (tag == "branch:video") _viewModel.FilterFavoritesByTree("video");
        else if (tag.StartsWith("videolist:")) _viewModel.FilterFavoritesByTree("video", tag["videolist:".Length..]);
        else if (tag == "branch:playlist") _viewModel.FilterFavoritesByTree("playlist");
        else if (tag == "branch:channel") _viewModel.FilterFavoritesByTree("channel");
    }

    private void FavoritesTree_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter && !IsContextTriggerKey(e)) return;
        if (FavoritesTree.SelectedItem is not TreeViewItem tvi || tvi.Tag is not string tag) return;

        var loc = _viewModel.Loc;
        var cm = new ContextMenu();

        if (tag == "root")
        {
            cm.Items.Add(MakeMenuItem(loc["MenuCreateBackup"], () => MenuCreateBackup_Click(sender, e)));
            cm.Items.Add(MakeMenuItem(loc["MenuRestoreBackup"], () => MenuRestoreBackup_Click(sender, e)));
            cm.Items.Add(new Separator());
            cm.Items.Add(MakeMenuItem(loc["FavClearDatabase"], () =>
            {
                if (MessageBox.Show(this, loc["FavClearDatabase"] + "?", loc["TcaTabFavorites"], MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                {
                    _viewModel.Database.ClearFavorites();
                    _viewModel.ReloadVideoLists();
                    RebuildFavoritesTree();
                    _viewModel.FilterFavoritesByTree("all");
                }
            }));
        }
        else if (tag == "branch:video")
        {
            cm.Items.Add(MakeMenuItem(loc["FavNewVideoList"], CreateNewVideoList));
        }
        else if (tag.StartsWith("videolist:"))
        {
            var listName = tag["videolist:".Length..];
            cm.Items.Add(MakeMenuItem(loc["FavRenameVideoList"], () =>
            {
                var next = TextPromptWindow.ShowTextPrompt(this, loc["FavRenameVideoList"], loc["FavVideoListNamePrompt"], listName, loc);
                if (!string.IsNullOrWhiteSpace(next))
                {
                    _viewModel.Database.RenameVideoList(listName, next);
                    _viewModel.ReloadVideoLists();
                    RebuildFavoritesTree();
                }
            }));
            cm.Items.Add(MakeMenuItem(loc["FavClearVideoList"], () =>
            {
                _viewModel.Database.ClearVideoList(listName);
                _viewModel.FilterFavoritesByTree("video", listName);
            }));
            cm.Items.Add(MakeMenuItem(loc["FavDeleteVideoList"], () =>
            {
                _viewModel.Database.DeleteVideoList(listName);
                _viewModel.ReloadVideoLists();
                RebuildFavoritesTree();
                _viewModel.FilterFavoritesByTree("all");
            }));
        }
        else if (tag == "branch:playlist")
        {
            cm.Items.Add(MakeMenuItem(loc["FavClearAllPlaylists"], () =>
            {
                _viewModel.Database.ClearFavoritesByCategory("playlist");
                _viewModel.FilterFavoritesByTree("playlist");
            }));
        }
        else if (tag == "branch:channel")
        {
            cm.Items.Add(MakeMenuItem(loc["FavClearAllChannels"], () =>
            {
                _viewModel.Database.ClearFavoritesByCategory("channel");
                _viewModel.FilterFavoritesByTree("channel");
            }));
        }

        if (cm.Items.Count > 0)
        {
            AccessibleContextMenuHelper.OpenAccessible(cm, tvi);
            e.Handled = true;
        }
    }

    private void CreateNewVideoList()
    {
        var loc = _viewModel.Loc;
        var name = TextPromptWindow.ShowTextPrompt(this, loc["FavNewVideoList"], loc["FavVideoListNamePrompt"], "", loc);
        if (!string.IsNullOrWhiteSpace(name))
        {
            _viewModel.Database.CreateVideoList(name);
            _viewModel.ReloadVideoLists();
            RebuildFavoritesTree();
            _announcer.Announce($"{loc["FavNewVideoList"]}: {name}", force: true);
        }
    }

    private void FavNewVideoList_Click(object sender, RoutedEventArgs e) => CreateNewVideoList();

    private void FavoritesSearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.B)
        {
            _viewModel.FavoritesFilter = string.Empty;
            _announcer.Announce(_viewModel.Loc["StatusSearchCleared"]);
            e.Handled = true;
        }
    }

    private void FavoritesList_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (FavoritesList.SelectedItem is not FavoriteItem fav) return;

        if (e.Key == Key.Enter || IsContextTriggerKey(e))
        {
            var type = fav.IsChannel ? UrlContentType.YouTubeChannel
                : (fav.IsPlaylist ? UrlContentType.YouTubePlaylist : YtDlpService.DetectUrlType(fav.Url));
            var cm = BuildDynamicMediaContextMenu(fav.Url, fav.Title, type, includeMultipleSearch: false, includeRemoveFav: true, favId: fav.Id, author: fav.Author, duration: fav.DurationDisplay, source: fav.Source);
            if (_viewModel.Favorites.Count > 1)
            {
                cm.Items.Add(new Separator());
                cm.Items.Add(MakeMenuItem(_viewModel.Loc["CtxMultipleFavoritesDownload"], () =>
                {
                    var asResults = _viewModel.Favorites.Select(f => new MediaSearchResult
                    {
                        Title = f.Title, Author = f.Author, Url = f.Url, Source = f.Source, DurationDisplay = f.DurationDisplay, IsPlaylist = f.IsPlaylist, IsChannel = f.IsChannel
                    });
                    OpenMultipleSelectionDialog(_viewModel.Loc["CtxMultipleFavoritesDownload"], asResults, "Favorites");
                }));
            }
            var container = FavoritesList.ItemContainerGenerator.ContainerFromItem(fav) as UIElement ?? FavoritesList;
            AccessibleContextMenuHelper.OpenAccessible(cm, container);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && (e.Key == Key.P || e.Key == Key.R))
        {
            _ = PlayWithOptionalQualityPromptAsync(fav.Url, fav.Title);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.D)
        {
            _viewModel.EnqueueWithTcaOptions(fav.Url, fav.Title, fav.Author, fav.Source, fav.IsPlaylist, fav.IsChannel);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.I)
        {
            _announcer.Announce(string.Format(_viewModel.Loc["AnnouncePositionInList"], FavoritesList.SelectedIndex + 1, _viewModel.Favorites.Count), force: true);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F)
        {
            var idx = TextPromptWindow.ShowGoToPosition(this, _viewModel.Loc, _viewModel.Favorites.Count);
            if (idx.HasValue) { FavoritesList.SelectedIndex = idx.Value; FavoritesList.ScrollIntoView(FavoritesList.SelectedItem); }
            e.Handled = true;
        }
    }

    private void FavoritesList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel.SelectedFavoriteItem is FavoriteItem fav)
            _ = PlayWithOptionalQualityPromptAsync(fav.Url, fav.Title);
    }

    private void FavDownloadSelected_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedFavoriteItem is FavoriteItem fav)
            _viewModel.EnqueueWithTcaOptions(fav.Url, fav.Title, fav.Author, fav.Source, fav.IsPlaylist, fav.IsChannel);
    }

    // ======================== DYNAMIC TCA CONTEXT MENU BUILDER ========================
    private ContextMenu BuildDynamicMediaContextMenu(
        string url,
        string title,
        UrlContentType type,
        bool includeMultipleSearch,
        bool includeRemoveFav,
        long favId = 0,
        string author = "",
        string duration = "-",
        string source = "YouTube")
    {
        var loc = _viewModel.Loc;
        var cm = new ContextMenu();

        if (type is UrlContentType.YouTubeVideo or UrlContentType.YouTubeShort)
        {
            cm.Items.Add(MakeMenuItem(loc["CtxPlayNow"], () => _ = PlayWithOptionalQualityPromptAsync(url, title)));
            cm.Items.Add(MakeMenuItem(loc["CtxRegularDownload"], () => _ = DownloadUrlDirectAsync(url)));

            // Direct Audio (10 formats) & Video (10 formats) submenus — all items enabled for NVDA arrows
            var audioSub = new MenuItem { Header = loc["CtxAudioSubmenu"] };
            AutomationProperties.SetName(audioSub, loc["CtxAudioSubmenu"].Replace("_", ""));
            foreach (var fmt in SupportedFormatOptions.ContextAudioFormats)
            {
                var captured = fmt;
                audioSub.Items.Add(MakeMenuItem(captured.EffectiveMenuHeader, () =>
                    _viewModel.EnqueueWithExplicitFormat(url, title, MediaDownloadKind.Audio, captured.Format, captured.Quality, author, source)));
            }
            cm.Items.Add(audioSub);

            var videoSub = new MenuItem { Header = loc["CtxVideoSubmenu"] };
            AutomationProperties.SetName(videoSub, loc["CtxVideoSubmenu"].Replace("_", ""));
            foreach (var fmt in SupportedFormatOptions.VideoFormats)
            {
                var captured = fmt;
                videoSub.Items.Add(MakeMenuItem(captured.EffectiveMenuHeader, () =>
                    _viewModel.EnqueueWithExplicitFormat(url, title, MediaDownloadKind.Video, captured.Id, _viewModel.Settings.DefaultVideoResolution, author, source)));
            }
            cm.Items.Add(videoSub);

            cm.Items.Add(MakeMenuItem(loc["CtxCustomDownload"], () => _ = OpenFormatViewerAsync(url, title)));
            cm.Items.Add(MakeMenuItem(loc["VideoInfoTitle"], () => _ = OpenMediaInfoAsync(url)));
            if (includeMultipleSearch)
                cm.Items.Add(MakeMenuItem(loc["CtxMultipleSearchDownload"], () => OpenMultipleSelectionDialog(loc["CtxMultipleSearchDownload"], _viewModel.SearchResults, _viewModel.SearchQuery)));
        }
        else if (type == UrlContentType.YouTubeClip)
        {
            cm.Items.Add(MakeMenuItem(loc["CtxDownloadWithFormat"], () => _viewModel.EnqueueWithTcaOptions(url, title, author, source)));
            cm.Items.Add(MakeMenuItem(loc["CtxDownloadOriginal"], () => _viewModel.EnqueueWithTcaOptions(url, title, author, source, forceOriginal: true)));
            cm.Items.Add(MakeMenuItem(loc["VideoInfoTitle"], () => _ = OpenMediaInfoAsync(url)));
        }
        else if (type == UrlContentType.YouTubePlaylist)
        {
            cm.Items.Add(MakeMenuItem(loc["CtxDownloadEntirePlaylist"], () => _viewModel.EnqueueWithTcaOptions(url, title, author, source, isPlaylist: true)));
            cm.Items.Add(MakeMenuItem(loc["CtxChooseVideosToDownload"], () => _ = OpenChooseVideosForCollectionAsync(url, title)));
            cm.Items.Add(MakeMenuItem(loc["PlaylistInfoTitle"], () => _ = OpenMediaInfoAsync(url)));
        }
        else if (type == UrlContentType.YouTubeChannel)
        {
            cm.Items.Add(MakeMenuItem(loc["CtxDownloadEntireChannel"], () => _viewModel.EnqueueWithTcaOptions(url, title, author, source, isChannel: true)));
            cm.Items.Add(MakeMenuItem(loc["CtxChooseVideosToDownload"], () => _ = OpenChooseVideosForCollectionAsync(url, title)));
            cm.Items.Add(MakeMenuItem(loc["ChannelInfoTitle"], () => _ = OpenMediaInfoAsync(url)));
        }
        else
        {
            var detected = MediaSourceDetector.Detect(url);
            cm.Items.Add(MakeMenuItem(loc["BtnPreviewContent"], () => _ = _viewModel.InspectCurrentUrlPreviewAsync(announceResult: true)));
            cm.Items.Add(MakeMenuItem(loc["CtxPlayNow"], () => _ = PlayWithOptionalQualityPromptAsync(url, title)));
            cm.Items.Add(MakeMenuItem(loc["CtxDownloadWithFormat"], () => _viewModel.EnqueueWithTcaOptions(url, title, author, detected.PlatformName)));
            cm.Items.Add(MakeMenuItem(loc["CtxDownloadOriginal"], () => _viewModel.EnqueueWithTcaOptions(url, title, author, detected.PlatformName, forceOriginal: true)));

            var audioSub = new MenuItem { Header = loc["CtxAudioSubmenu"] };
            AutomationProperties.SetName(audioSub, loc["CtxAudioSubmenu"].Replace("_", ""));
            foreach (var fmt in SupportedFormatOptions.ContextAudioFormats)
            {
                var captured = fmt;
                audioSub.Items.Add(MakeMenuItem(captured.EffectiveMenuHeader, () =>
                    _viewModel.EnqueueWithExplicitFormat(url, title, MediaDownloadKind.Audio, captured.Format, captured.Quality, author, detected.PlatformName)));
            }
            cm.Items.Add(audioSub);

            var videoSub = new MenuItem { Header = loc["CtxVideoSubmenu"] };
            AutomationProperties.SetName(videoSub, loc["CtxVideoSubmenu"].Replace("_", ""));
            foreach (var fmt in SupportedFormatOptions.VideoFormats)
            {
                var captured = fmt;
                videoSub.Items.Add(MakeMenuItem(captured.EffectiveMenuHeader, () =>
                    _viewModel.EnqueueWithExplicitFormat(url, title, MediaDownloadKind.Video, captured.Id, _viewModel.Settings.DefaultVideoResolution, author, detected.PlatformName)));
            }
            cm.Items.Add(videoSub);

            if (detected.Engine == DownloadEngineType.YtDlpMultiSite)
                cm.Items.Add(MakeMenuItem(loc["CtxCustomDownload"], () => _ = OpenFormatViewerAsync(url, title)));
            if (detected.Engine == DownloadEngineType.PodcastRssFeed)
                cm.Items.Add(MakeMenuItem(loc["CtxDownloadEntirePlaylist"], () => _viewModel.EnqueueWithTcaOptions(url, title, author, detected.PlatformName, isPlaylist: true)));
        }

        cm.Items.Add(new Separator());
        cm.Items.Add(MakeMenuItem(loc["CtxOpenOnWeb"], () => _viewModel.OpenInBrowserPublic(url)));
        cm.Items.Add(MakeMenuItem(loc["CtxCopyLink"], () => { Clipboard.SetText(url); _announcer.Announce(loc["StatusLinkCopied"], force: true); }));

        // Share Submenu (Twitter, Facebook, Telegram, WhatsApp, Mastodon, QR Code)
        var shareMenu = new MenuItem { Header = loc["CtxShare"] };
        var encodedUrl = Uri.EscapeDataString(url);
        var encodedText = Uri.EscapeDataString($"Check this out: {url}");
        shareMenu.Items.Add(MakeMenuItem(loc["ShareQrCode"], () => new QrCodeWindow(url, loc) { Owner = this }.ShowDialog()));
        shareMenu.Items.Add(MakeMenuItem("Twitter / X", () => _viewModel.OpenInBrowserPublic($"https://twitter.com/intent/tweet?text={encodedText}")));
        shareMenu.Items.Add(MakeMenuItem("Facebook", () => _viewModel.OpenInBrowserPublic($"https://www.facebook.com/sharer/sharer.php?u={encodedUrl}")));
        shareMenu.Items.Add(MakeMenuItem("Telegram", () => _viewModel.OpenInBrowserPublic($"https://t.me/share/url?url={encodedUrl}&text={Uri.EscapeDataString(title)}")));
        shareMenu.Items.Add(MakeMenuItem("WhatsApp", () => _viewModel.OpenInBrowserPublic($"https://api.whatsapp.com/send?text={encodedText}")));
        shareMenu.Items.Add(MakeMenuItem("Mastodon", () => ShareToMastodon(url)));
        cm.Items.Add(shareMenu);

        // Favorites interaction
        if (type != UrlContentType.YouTubeClip)
        {
            cm.Items.Add(new Separator());
            if (includeRemoveFav && favId > 0)
            {
                cm.Items.Add(MakeMenuItem(loc["CtxRemoveFromFavorites"], () =>
                {
                    _viewModel.Database.DeleteFavorite(favId);
                    _viewModel.FilterFavoritesByTree("all");
                    _announcer.Announce(loc["CtxRemoveFromFavorites"], force: true);
                }));
            }
            else if (type is UrlContentType.YouTubePlaylist or UrlContentType.YouTubeChannel)
            {
                bool exists = _viewModel.Database.IsFavorite(url);
                cm.Items.Add(MakeMenuItem(exists ? loc["CtxRemoveFromFavorites"] : loc["CtxAddToFavorites"], () =>
                {
                    if (exists) _viewModel.Database.DeleteFavoriteByUrl(url);
                    else _viewModel.Database.AddFavorite(new FavoriteItem
                    {
                        Title = title, Author = author, Url = url, Source = source, DurationDisplay = duration,
                        IsPlaylist = type == UrlContentType.YouTubePlaylist,
                        IsChannel = type == UrlContentType.YouTubeChannel,
                        Category = type == UrlContentType.YouTubeChannel ? "channel" : "playlist",
                        ContentType = type == UrlContentType.YouTubeChannel ? "Channel" : "Playlist"
                    });
                    _viewModel.FilterFavoritesByTree("all");
                }));
            }
            else
            {
                var addListMenu = new MenuItem { Header = loc["CtxAddToVideoList"] };
                foreach (var vl in _viewModel.FavoriteVideoLists)
                {
                    string capturedList = vl;
                    addListMenu.Items.Add(MakeMenuItem(capturedList, () =>
                    {
                        _viewModel.Database.AddFavorite(new FavoriteItem
                        {
                            Title = title, Author = author, Url = url, Source = source, DurationDisplay = duration,
                            Category = "video", ListName = capturedList, ContentType = "Video"
                        });
                        _announcer.Announce($"{loc["CtxAddToVideoList"]}: {capturedList}", force: true);
                    }));
                }
                addListMenu.Items.Add(new Separator());
                addListMenu.Items.Add(MakeMenuItem(loc["FavNewVideoList"], () =>
                {
                    var name = TextPromptWindow.ShowTextPrompt(this, loc["FavNewVideoList"], loc["FavVideoListNamePrompt"], "", loc);
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        _viewModel.Database.AddFavorite(new FavoriteItem
                        {
                            Title = title, Author = author, Url = url, Source = source, DurationDisplay = duration,
                            Category = "video", ListName = name, ContentType = "Video"
                        });
                        _viewModel.ReloadVideoLists();
                        RebuildFavoritesTree();
                    }
                }));
                cm.Items.Add(addListMenu);
            }
        }

        return cm;
    }

    private void ShareToMastodon(string url)
    {
        var inst = TextPromptWindow.ShowTextPrompt(this, "Mastodon", _viewModel.Loc["ShareMastodonPrompt"], _viewModel.Settings.MastodonInstanceUrl, _viewModel.Loc);
        if (string.IsNullOrWhiteSpace(inst)) return;
        inst = inst.Trim().TrimEnd('/');
        if (!inst.StartsWith("http", StringComparison.OrdinalIgnoreCase)) inst = "https://" + inst;
        _viewModel.Settings.MastodonInstanceUrl = inst;
        _viewModel.Database.SaveSettings(_viewModel.Settings);
        _viewModel.OpenInBrowserPublic($"{inst}/share?text={Uri.EscapeDataString(url)}");
    }

    private async Task OpenFormatViewerAsync(string url, string title)
    {
        _viewModel.SoundService.Play(SoundCue.Waiting);
        var formats = await _viewModel.YtDlpService.GetAvailableFormatsAsync(url, _viewModel.Settings.CookiesFilePath);
        if (formats.Count == 0)
        {
            _announcer.Announce(_viewModel.Loc["StatusNoResults"], force: true);
            return;
        }
        var win = new FormatViewerWindow(title, formats, _viewModel.Loc) { Owner = this };
        if (win.ShowDialog() == true && win.ChosenFormat != null)
        {
            _viewModel.EnqueueWithTcaOptions(url, title, customFormatId: win.ChosenFormat.FormatId);
        }
    }

    private async Task OpenChooseVideosForCollectionAsync(string url, string title)
    {
        _viewModel.SoundService.Play(SoundCue.Waiting);
        var items = await _viewModel.YtDlpService.LoadPlaylistItemsAsync(url, 500, _viewModel.Settings.CookiesFilePath);
        if (items.Count == 0)
        {
            _announcer.Announce(_viewModel.Loc["StatusNoResults"], force: true);
            return;
        }
        OpenMultipleSelectionDialog($"{_viewModel.Loc["CtxChooseVideosToDownload"]} — {title}", items, title);
    }

    private void OpenMultipleSelectionDialog(string title, IEnumerable<MediaSearchResult> items, string defaultSubfolder)
    {
        var win = new ItemSelectionWindow(
            title,
            items,
            defaultSubfolder,
            _viewModel.Loc,
            _announcer,
            onPlayItem: it => _ = PlayWithOptionalQualityPromptAsync(it.Url, it.Title),
            onDownloadSingle: it => _viewModel.EnqueueWithTcaOptions(it.Url, it.Title, it.Author, it.Source))
        { Owner = this };

        if (win.ShowDialog() == true)
        {
            foreach (var sel in win.SelectedItems)
                _viewModel.EnqueueWithTcaOptions(sel.Url, sel.Title, sel.Author, sel.Source, subfolderOverride: win.SubfolderName);
        }
    }

    private async Task OpenMediaInfoAsync(string url)
    {
        _viewModel.SoundService.Play(SoundCue.Waiting);
        var info = await _viewModel.YtDlpService.GetDetailedInfoAsync(url, _viewModel.Settings.CookiesFilePath, _viewModel.Settings.ExtractionTimeoutMinutes);
        if (info == null)
        {
            _announcer.Announce(_viewModel.Loc["StatusNoResults"], force: true);
            return;
        }

        bool isFav = _viewModel.Database.IsFavorite(info.Url);
        var win = new MediaInfoWindow(
            info,
            _viewModel.Loc,
            _announcer,
            onDownload: d => _viewModel.EnqueueWithTcaOptions(d.Url, d.Title, d.Author, isPlaylist: d.ContentType == UrlContentType.YouTubePlaylist, isChannel: d.ContentType == UrlContentType.YouTubeChannel),
            onToggleFavorite: d =>
            {
                if (_viewModel.Database.IsFavorite(d.Url)) _viewModel.Database.DeleteFavoriteByUrl(d.Url);
                else _viewModel.Database.AddFavorite(new FavoriteItem
                {
                    Title = d.Title, Author = d.Author, Url = d.Url, DurationDisplay = d.DurationDisplay,
                    IsPlaylist = d.ContentType == UrlContentType.YouTubePlaylist,
                    IsChannel = d.ContentType == UrlContentType.YouTubeChannel,
                    Category = d.ContentType == UrlContentType.YouTubeChannel ? "channel" : (d.ContentType == UrlContentType.YouTubePlaylist ? "playlist" : "video")
                });
            },
            onViewComments: async d =>
            {
                _viewModel.SoundService.Play(SoundCue.Waiting);
                var comments = await _viewModel.YtDlpService.ExtractCommentsAsync(d.Url, _viewModel.Settings.CookiesFilePath);
                if (comments.Count == 0) { _announcer.Announce(_viewModel.Loc["CommentsNoneFound"], force: true); return; }
                new CommentsViewerWindow(d.Title, comments, _viewModel.Loc, _announcer) { Owner = this }.ShowDialog();
            },
            onPlaySubItem: it => _ = PlayWithOptionalQualityPromptAsync(it.Url, it.Title),
            onDownloadSubItem: it => _viewModel.EnqueueWithTcaOptions(it.Url, it.Title, it.Author, it.Source),
            isAlreadyFavorite: isFav)
        { Owner = this };

        win.ShowDialog();
    }

    private async Task PlayWithOptionalQualityPromptAsync(string url, string title)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        if (_viewModel.Settings.PlayerBestQuality)
        {
            await _viewModel.PlayUrlWithQualityAsync(url, title, "best");
            return;
        }

        var cm = new ContextMenu();
        cm.Items.Add(MakeMenuItem(_viewModel.Loc["PlayQualityLow"], () => _ = _viewModel.PlayUrlWithQualityAsync(url, title, "low")));
        cm.Items.Add(MakeMenuItem(_viewModel.Loc["PlayQualityMedium"], () => _ = _viewModel.PlayUrlWithQualityAsync(url, title, "medium")));
        cm.Items.Add(MakeMenuItem(_viewModel.Loc["PlayQualityHigh"], () => _ = _viewModel.PlayUrlWithQualityAsync(url, title, "high")));
        AccessibleContextMenuHelper.OpenAccessible(cm, this, PlacementMode.Center);
    }

    // ======================== PLAYER & VIDEO SCREEN (F11) ========================
    private void RewindBtn_Click(object sender, RoutedEventArgs e) => _viewModel.PlayerRewindByStep();
    private void ForwardBtn_Click(object sender, RoutedEventArgs e) => _viewModel.PlayerForwardByStep();

    private void RewindBtn_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (IsContextTriggerKey(e) || (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.M))
        {
            OpenSeekStepMenu(RewindBtn, isRewind: true);
            e.Handled = true;
        }
    }

    private void ForwardBtn_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (IsContextTriggerKey(e) || (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.M))
        {
            OpenSeekStepMenu(ForwardBtn, isRewind: false);
            e.Handled = true;
        }
    }

    private void OpenSeekStepMenu(UIElement target, bool isRewind)
    {
        var cm = new ContextMenu();
        int current = isRewind ? _viewModel.Settings.PlayerRewindSeconds : _viewModel.Settings.PlayerForwardSeconds;
        foreach (var step in SupportedFormatOptions.SeekSteps)
        {
            int sec = step.Seconds;
            var mi = new MenuItem { Header = step.DisplayName, IsChecked = current == sec };
            mi.Click += (_, _) =>
            {
                if (isRewind) _viewModel.Settings.PlayerRewindSeconds = sec;
                else _viewModel.Settings.PlayerForwardSeconds = sec;
                _viewModel.Database.SaveSettings(_viewModel.Settings);
                _announcer.Announce(step.DisplayName, force: true);
            };
            cm.Items.Add(mi);
        }
        AccessibleContextMenuHelper.OpenAccessible(cm, target);
    }

    private void VideoScreenCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (VideoScreenCheckBox.IsChecked == true) OpenVideoScreen();
        else CloseVideoScreen();
    }

    private void ToggleVideoScreen()
    {
        if (_videoScreenWindow != null) CloseVideoScreen();
        else OpenVideoScreen();
    }

    private void OpenVideoScreen()
    {
        if (_videoScreenWindow != null) return;
        MediaPlayerHostGrid.Children.Remove(BuiltInMediaPlayer);
        _videoScreenWindow = new VideoScreenWindow(_viewModel.PlayerCurrentTitle, _viewModel.Loc, HandleGlobalFunctionKey);
        _videoScreenWindow.AttachVisual(BuiltInMediaPlayer);
        _videoScreenWindow.Closed += (_, _) =>
        {
            if (_videoScreenWindow != null)
            {
                _videoScreenWindow.DetachVisual(BuiltInMediaPlayer);
                if (!MediaPlayerHostGrid.Children.Contains(BuiltInMediaPlayer))
                    MediaPlayerHostGrid.Children.Add(BuiltInMediaPlayer);
                _videoScreenWindow = null;
                VideoScreenCheckBox.IsChecked = false;
            }
        };
        VideoScreenCheckBox.IsChecked = true;
        _videoScreenWindow.Show();
    }

    private void CloseVideoScreen()
    {
        if (_videoScreenWindow != null)
        {
            var w = _videoScreenWindow;
            w.Close();
        }
    }

    private void OnPlayerLoadRequested(Uri uri, string title, bool autoPlay)
    {
        try
        {
            BuiltInMediaPlayer.Stop();
            BuiltInMediaPlayer.Source = uri;
            BuiltInMediaPlayer.Volume = _viewModel.PlayerVolume / 100.0;
            BuiltInMediaPlayer.IsMuted = _viewModel.PlayerIsMuted;
            try { BuiltInMediaPlayer.SpeedRatio = _viewModel.PlayerSpeed; } catch { }
            if (autoPlay)
            {
                BuiltInMediaPlayer.Play();
                _playerTimer.Start();
                if (_viewModel.Settings.PlayerShowVideoOnPlay && _videoScreenWindow == null)
                    OpenVideoScreen();
            }
        }
        catch (Exception ex)
        {
            _viewModel.OnPlayerMediaFailed(ex.Message);
        }
    }

    private void BuiltInMediaPlayer_MediaOpened(object sender, RoutedEventArgs e)
    {
        var dur = BuiltInMediaPlayer.NaturalDuration.HasTimeSpan
            ? BuiltInMediaPlayer.NaturalDuration.TimeSpan.TotalSeconds : 0;
        BuiltInMediaPlayer.Volume = _viewModel.PlayerVolume / 100.0;
        BuiltInMediaPlayer.IsMuted = _viewModel.PlayerIsMuted;
        try { BuiltInMediaPlayer.SpeedRatio = _viewModel.PlayerSpeed; } catch { }
        _viewModel.OnPlayerMediaOpened(dur);
        _playerTimer.Start();
    }

    private void BuiltInMediaPlayer_MediaEnded(object sender, RoutedEventArgs e)
    {
        _playerTimer.Stop();
        BuiltInMediaPlayer.Stop();
        _viewModel.OnPlayerMediaEnded();
    }

    private void BuiltInMediaPlayer_MediaFailed(object? sender, ExceptionRoutedEventArgs e)
    {
        _playerTimer.Stop();
        // Automatic fallback to local buffered audio if direct HTTP streaming failed
        if (BuiltInMediaPlayer.Source != null && BuiltInMediaPlayer.Source.Scheme is "http" or "https")
        {
            _ = _viewModel.PlayViaLocalTempBufferAsync();
            return;
        }
        _viewModel.OnPlayerMediaFailed(e.ErrorException?.Message ?? "Media playback failed.");
    }

    private void PlayerSeekSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e) => _isDraggingSeekSlider = true;
    private void PlayerSeekSlider_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        _isDraggingSeekSlider = false;
        _viewModel.SeekPlayerAbsolute(PlayerSeekSlider.Value);
    }

    private void PlayerSeekSlider_KeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Left or Key.Right or Key.PageUp or Key.PageDown or Key.Home or Key.End)
            _viewModel.SeekPlayerAbsolute(PlayerSeekSlider.Value);
    }

    private void AccessibleListView_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ListView lv) return;
        var dep = e.OriginalSource as DependencyObject;
        while (dep != null && dep is not ListViewItem)
            dep = VisualTreeHelper.GetParent(dep);
        if (dep is ListViewItem item)
        {
            item.IsSelected = true;
            item.Focus();
        }
    }

    private static bool IsContextTriggerKey(KeyEventArgs e) =>
        e.Key == Key.Apps ||
        (e.Key == Key.F10 && (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift) ||
        (e.Key == Key.System && e.SystemKey == Key.F10 && (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift);

    private static MenuItem MakeMenuItem(string header, Action onClick)
    {
        var mi = new MenuItem { Header = header };
        AutomationProperties.SetName(mi, header.Replace("_", ""));
        mi.Click += (_, _) => onClick();
        return mi;
    }
}
