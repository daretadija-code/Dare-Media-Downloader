using DareMediaDownloader.Models;
using DareMediaDownloader.Services;
using DareMediaDownloader.ViewModels;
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
    private bool _isDraggingSeekSlider;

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

        // Wire built-in MediaElement player
        BuiltInMediaPlayer.Volume = _viewModel.PlayerVolume / 100.0;
        BuiltInMediaPlayer.IsMuted = _viewModel.PlayerIsMuted;

        _viewModel.PlayerLoadRequested += OnPlayerLoadRequested;
        _viewModel.PlayerPlayRequested += () =>
        {
            BuiltInMediaPlayer.Play();
            _playerTimer.Start();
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
                var clamped = Math.Clamp(sec, 0, max);
                BuiltInMediaPlayer.Position = TimeSpan.FromSeconds(clamped);
            }
        };
        _viewModel.PlayerVolumeApplyRequested += (vol, muted) =>
        {
            BuiltInMediaPlayer.Volume = Math.Clamp(vol, 0.0, 1.0);
            BuiltInMediaPlayer.IsMuted = muted;
        };

        _viewModel.LanguageChanged += RebuildAllDownloadSubmenus;
        RebuildAllDownloadSubmenus();
    }

    private void RebuildAllDownloadSubmenus()
    {
        PopulateDownloadSubmenu(SearchDownloadSubmenu, _viewModel.DownloadSearchWithFormatCommand);
        PopulateDownloadSubmenu(PlaylistDownloadSubmenu, _viewModel.DownloadPlaylistWithFormatCommand);
        PopulateDownloadSubmenu(FavoritesDownloadSubmenu, _viewModel.DownloadFavoriteWithFormatCommand);
        PopulateDownloadSubmenu(HistoryDownloadSubmenu, _viewModel.DownloadHistoryWithFormatCommand);
    }

    private void PopulateDownloadSubmenu(MenuItem parentMenu, ICommand formatCommand)
    {
        parentMenu.Items.Clear();

        var audioMenu = new MenuItem { Header = _viewModel.Loc["CtxAudioSubmenu"] };
        AutomationProperties.SetName(audioMenu, _viewModel.Loc["CtxAudioSubmenu"].Replace("_", ""));

        audioMenu.Items.Add(CreateSectionHeader(_viewModel.Loc["CtxFormatsAvailableHeader"]));
        foreach (var fmt in SupportedFormatOptions.NativeAudioFormats)
        {
            var mi = new MenuItem
            {
                Header = fmt.EffectiveMenuHeader,
                Command = formatCommand,
                CommandParameter = $"audio:{fmt.Format}:{fmt.Quality}"
            };
            AutomationProperties.SetName(mi, $"{fmt.DisplayName} — {_viewModel.Loc["CtxFormatsAvailableHeader"]}");
            audioMenu.Items.Add(mi);
        }

        audioMenu.Items.Add(new Separator());
        audioMenu.Items.Add(CreateSectionHeader(_viewModel.Loc["CtxFormatsConvertedHeader"]));
        foreach (var fmt in SupportedFormatOptions.ConvertedAudioFormats)
        {
            var mi = new MenuItem
            {
                Header = fmt.EffectiveMenuHeader,
                Command = formatCommand,
                CommandParameter = $"audio:{fmt.Format}:{fmt.Quality}"
            };
            AutomationProperties.SetName(mi, $"{fmt.DisplayName} — {_viewModel.Loc["CtxFormatsConvertedHeader"]}");
            audioMenu.Items.Add(mi);
        }

        var videoMenu = new MenuItem { Header = _viewModel.Loc["CtxVideoSubmenu"] };
        AutomationProperties.SetName(videoMenu, _viewModel.Loc["CtxVideoSubmenu"].Replace("_", ""));

        videoMenu.Items.Add(CreateSectionHeader(_viewModel.Loc["CtxFormatsAvailableHeader"]));
        foreach (var fmt in SupportedFormatOptions.NativeVideoFormats)
        {
            var mi = new MenuItem
            {
                Header = fmt.EffectiveMenuHeader,
                Command = formatCommand,
                CommandParameter = $"video:{fmt.Id}"
            };
            AutomationProperties.SetName(mi, $"{fmt.DisplayName} — {_viewModel.Loc["CtxFormatsAvailableHeader"]}");
            videoMenu.Items.Add(mi);
        }

        videoMenu.Items.Add(new Separator());
        videoMenu.Items.Add(CreateSectionHeader(_viewModel.Loc["CtxFormatsConvertedHeader"]));
        foreach (var fmt in SupportedFormatOptions.ConvertedVideoFormats)
        {
            var mi = new MenuItem
            {
                Header = fmt.EffectiveMenuHeader,
                Command = formatCommand,
                CommandParameter = $"video:{fmt.Id}"
            };
            AutomationProperties.SetName(mi, $"{fmt.DisplayName} — {_viewModel.Loc["CtxFormatsConvertedHeader"]}");
            videoMenu.Items.Add(mi);
        }

        parentMenu.Items.Add(audioMenu);
        parentMenu.Items.Add(videoMenu);
    }

    private static MenuItem CreateSectionHeader(string title) => new()
    {
        Header = $"── {title} ──",
        IsEnabled = false,
        FontWeight = FontWeights.Bold
    };

    private void OnPlayerLoadRequested(Uri uri, string title, bool autoPlay)
    {
        try
        {
            BuiltInMediaPlayer.Stop();
            BuiltInMediaPlayer.Source = uri;
            BuiltInMediaPlayer.Volume = _viewModel.PlayerVolume / 100.0;
            BuiltInMediaPlayer.IsMuted = _viewModel.PlayerIsMuted;
            if (autoPlay)
            {
                BuiltInMediaPlayer.Play();
                _playerTimer.Start();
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
            ? BuiltInMediaPlayer.NaturalDuration.TimeSpan.TotalSeconds
            : 0;
        BuiltInMediaPlayer.Volume = _viewModel.PlayerVolume / 100.0;
        BuiltInMediaPlayer.IsMuted = _viewModel.PlayerIsMuted;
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
        _viewModel.OnPlayerMediaFailed(e.ErrorException?.Message ?? "Format nije podržan za direktnu reprodukciju.");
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
        {
            _viewModel.SeekPlayerAbsolute(PlayerSeekSlider.Value);
        }
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.EnsureLicenseAccepted(this))
        {
            Close();
            return;
        }

        await _viewModel.InitializeAsync();
        QuickInputBox.Focus();
    }

    protected override void OnClosed(EventArgs e)
    {
        _playerTimer.Stop();
        try { BuiltInMediaPlayer.Stop(); } catch { }
        base.OnClosed(e);
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1)
        {
            _viewModel.SelectedTabIndex = MainViewModel.TabIdxHelp;
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.N)
        {
            _viewModel.SelectedTabIndex = MainViewModel.TabIdxChangelog;
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.D1: case Key.NumPad1: _viewModel.SelectedTabIndex = MainViewModel.TabIdxHome; e.Handled = true; break;
                case Key.D2: case Key.NumPad2: _viewModel.SelectedTabIndex = MainViewModel.TabIdxSearch; e.Handled = true; break;
                case Key.D3: case Key.NumPad3: _viewModel.SelectedTabIndex = MainViewModel.TabIdxAudio; e.Handled = true; break;
                case Key.D4: case Key.NumPad4: _viewModel.SelectedTabIndex = MainViewModel.TabIdxVideo; e.Handled = true; break;
                case Key.D5: case Key.NumPad5: _viewModel.SelectedTabIndex = MainViewModel.TabIdxPlaylists; e.Handled = true; break;
                case Key.D6: case Key.NumPad6: _viewModel.SelectedTabIndex = MainViewModel.TabIdxDownloads; e.Handled = true; break;
                case Key.D7: case Key.NumPad7: _viewModel.SelectedTabIndex = MainViewModel.TabIdxPlayer; e.Handled = true; break;
                case Key.D8: case Key.NumPad8: _viewModel.SelectedTabIndex = MainViewModel.TabIdxFavorites; e.Handled = true; break;
                case Key.D9: case Key.NumPad9: _viewModel.SelectedTabIndex = MainViewModel.TabIdxHistory; e.Handled = true; break;
                case Key.D0: case Key.NumPad0: _viewModel.SelectedTabIndex = MainViewModel.TabIdxStats; e.Handled = true; break;
                case Key.P:
                    _viewModel.SelectedTabIndex = MainViewModel.TabIdxPlayer;
                    e.Handled = true;
                    break;
                case Key.OemComma:
                    _viewModel.SelectedTabIndex = MainViewModel.TabIdxSettings;
                    e.Handled = true;
                    break;
                case Key.U:
                    _viewModel.SelectedTabIndex = MainViewModel.TabIdxUpdates;
                    e.Handled = true;
                    break;
                case Key.F:
                    FocusSearch();
                    e.Handled = true;
                    break;
                case Key.Up:
                    _viewModel.PlayerVolumeUpCommand.Execute(null);
                    e.Handled = true;
                    break;
                case Key.Down:
                    _viewModel.PlayerVolumeDownCommand.Execute(null);
                    e.Handled = true;
                    break;
                case Key.M:
                    _viewModel.PlayerToggleMuteCommand.Execute(null);
                    e.Handled = true;
                    break;
                case Key.Space:
                    _viewModel.PlayerPlayPauseCommand.Execute(null);
                    e.Handled = true;
                    break;
            }
        }
    }

    private void FocusSearch()
    {
        _viewModel.SelectedTabIndex = MainViewModel.TabIdxSearch;
        Dispatcher.BeginInvoke(() =>
        {
            SearchQueryBox.Focus();
            SearchQueryBox.SelectAll();
        });
    }

    private void FocusSearchButton_Click(object sender, RoutedEventArgs e) => FocusSearch();

    private void OpenPlayerButton_Click(object sender, RoutedEventArgs e)
        => _viewModel.SelectedTabIndex = MainViewModel.TabIdxPlayer;

    private void MenuGoTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && int.TryParse(mi.Tag?.ToString(), out int idx))
        {
            _viewModel.SelectedTabIndex = idx;
        }
    }

    private void MenuExit_Click(object sender, RoutedEventArgs e) => Close();

    private void QuickInputBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _viewModel.QuickSearchCommand.CanExecute(null))
        {
            _viewModel.QuickSearchCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void SearchQueryBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _viewModel.SearchCommand.CanExecute(null))
        {
            _viewModel.SearchCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void PlaylistInputBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _viewModel.LoadPlaylistCommand.CanExecute(null))
        {
            _viewModel.LoadPlaylistCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void SelectableList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && sender is ListView lv && lv.SelectedItem is MediaSearchResult item)
        {
            item.IsSelected = !item.IsSelected;
            _announcer.Announce(item.IsSelected ? $"+ {item.Title}" : $"- {item.Title}");
            e.Handled = true;
        }
    }

    /// <summary>
    /// Ensures Shift+F10 and Applications key reliably open the ListView's ContextMenu
    /// anchored to the currently selected item for NVDA / keyboard accessibility.
    /// </summary>
    private void AccessibleListView_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        bool isContextKey = e.Key == Key.Apps ||
                            (e.Key == Key.F10 && (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift) ||
                            (e.Key == Key.System && e.SystemKey == Key.F10 && (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift);

        if (!isContextKey || sender is not ListView lv || lv.ContextMenu == null)
            return;

        if (lv.SelectedItem == null && lv.Items.Count > 0)
            lv.SelectedIndex = 0;

        if (lv.SelectedItem == null)
            return;

        var container = lv.ItemContainerGenerator.ContainerFromItem(lv.SelectedItem) as UIElement;
        lv.ContextMenu.PlacementTarget = container ?? lv;
        lv.ContextMenu.Placement = PlacementMode.Bottom;
        lv.ContextMenu.IsOpen = true;
        e.Handled = true;
    }

    /// <summary>
    /// Ensures right-clicking any row in a ListView selects that row before opening the ContextMenu.
    /// </summary>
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

    private void SearchResultsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel.SelectedSearchResult != null && _viewModel.PlaySearchItemCommand.CanExecute(null))
            _viewModel.PlaySearchItemCommand.Execute(null);
    }

    private void PlaylistItemsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel.SelectedPlaylistItem != null && _viewModel.PlayPlaylistItemCommand.CanExecute(null))
            _viewModel.PlayPlaylistItemCommand.Execute(null);
    }

    private void DownloadsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel.SelectedDownload != null && _viewModel.PlayDownloadItemCommand.CanExecute(null))
            _viewModel.PlayDownloadItemCommand.Execute(null);
    }

    private void FavoritesList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel.SelectedFavoriteItem != null && _viewModel.PlayFavoriteItemCommand.CanExecute(null))
            _viewModel.PlayFavoriteItemCommand.Execute(null);
    }

    private void HistoryList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel.SelectedHistoryItem != null && _viewModel.PlayHistoryItemCommand.CanExecute(null))
            _viewModel.PlayHistoryItemCommand.Execute(null);
    }
}
