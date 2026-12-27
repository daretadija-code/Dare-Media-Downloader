using DareMediaDownloader.Models;
using DareMediaDownloader.Services;
using DareMediaDownloader.ViewModels;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DareMediaDownloader.Views;

/// <summary>
/// Accessible secondary windows triggered from the TCA-style Menu (History, Updates, Changelog, Stats, Help/Manual, About).
/// </summary>
public static class SecondaryInfoWindows
{
    public static void ShowHistoryWindow(Window owner, MainViewModel vm)
    {
        var loc = vm.Loc;
        var win = new Window
        {
            Title = loc["TabHistory"],
            Width = 760,
            Height = 520,
            Owner = owner,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false
        };
        AutomationProperties.SetName(win, loc["TabHistory"]);

        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var filterBox = new TextBox { Text = vm.HistoryFilter, Margin = new Thickness(0, 0, 0, 10) };
        AutomationProperties.SetName(filterBox, loc["HistoryFilterLabel"]);
        filterBox.TextChanged += (_, _) => vm.HistoryFilter = filterBox.Text;
        Grid.SetRow(filterBox, 0);

        var list = new ListBox
        {
            ItemsSource = vm.HistoryItems,
            DisplayMemberPath = nameof(HistoryItem.AccessibleSummary),
            Margin = new Thickness(0, 0, 0, 10)
        };
        AutomationProperties.SetName(list, loc["TabHistory"]);
        list.SelectionChanged += (_, _) => vm.SelectedHistoryItem = list.SelectedItem as HistoryItem;
        Grid.SetRow(list, 1);

        var btns = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var playBtn = new Button { Content = loc["CtxPlayNow"], Margin = new Thickness(0, 0, 8, 0) };
        playBtn.Click += (_, _) => { if (vm.PlayHistoryItemCommand.CanExecute(null)) vm.PlayHistoryItemCommand.Execute(null); };
        var openFolderBtn = new Button { Content = loc["CtxOpenFolder"], Margin = new Thickness(0, 0, 8, 0) };
        openFolderBtn.Click += (_, _) => { if (vm.OpenHistoryFolderCommand.CanExecute(null)) vm.OpenHistoryFolderCommand.Execute(null); };
        var clearBtn = new Button { Content = loc["BtnClearHistory"], Margin = new Thickness(0, 0, 8, 0) };
        clearBtn.Click += (_, _) => { if (vm.ClearHistoryCommand.CanExecute(null)) vm.ClearHistoryCommand.Execute(null); };
        var closeBtn = new Button { Content = loc["BtnClose"], IsCancel = true };

        btns.Children.Add(playBtn);
        btns.Children.Add(openFolderBtn);
        btns.Children.Add(clearBtn);
        btns.Children.Add(closeBtn);
        Grid.SetRow(btns, 2);

        grid.Children.Add(filterBox);
        grid.Children.Add(list);
        grid.Children.Add(btns);
        win.Content = grid;
        win.Loaded += (_, _) => list.Focus();
        win.ShowDialog();
    }

    public static void ShowUpdatesWindow(Window owner, MainViewModel vm)
    {
        var loc = vm.Loc;
        var win = new Window
        {
            Title = loc["TabUpdates"],
            Width = 640,
            Height = 460,
            Owner = owner,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false
        };
        AutomationProperties.SetName(win, loc["TabUpdates"]);

        var stack = new StackPanel { Margin = new Thickness(18) };
        stack.Children.Add(new TextBlock { Text = $"{loc["AppTitle"]} — v{vm.AppVersion} ({vm.EditionModeDisplay})", FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) });
        stack.Children.Add(new TextBlock { Text = $"yt-dlp: {vm.YtDlpVersion} | FFmpeg: {vm.FfmpegStatus}", Margin = new Thickness(0, 0, 0, 10) });

        var statusBox = new TextBox
        {
            Text = $"{vm.UpdateStatusText}\n\n{vm.LatestReleaseNotesDisplay}".Trim(),
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 220,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 0, 0, 12)
        };
        AutomationProperties.SetName(statusBox, loc["TabUpdates"]);
        stack.Children.Add(statusBox);

        var btns = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var checkAppBtn = new Button { Content = loc["MenuCheckUpdates"], Margin = new Thickness(0, 0, 8, 6) };
        checkAppBtn.Click += async (_, _) =>
        {
            checkAppBtn.IsEnabled = false;
            try
            {
                await vm.CheckAppUpdatesPublicAsync();
                statusBox.Text = $"{vm.UpdateStatusText}\n\n{vm.LatestReleaseNotesDisplay}".Trim();
            }
            finally { checkAppBtn.IsEnabled = true; }
        };

        var applyBtn = new Button { Content = loc["BtnApplyUpdate"], Margin = new Thickness(0, 0, 8, 6) };
        applyBtn.Click += (_, _) => { if (vm.ApplyAppUpdateCommand.CanExecute(null)) vm.ApplyAppUpdateCommand.Execute(null); };

        var updYtBtn = new Button { Content = loc["MenuUpdateYtDlp"], Margin = new Thickness(0, 0, 8, 6) };
        updYtBtn.Click += async (_, _) =>
        {
            updYtBtn.IsEnabled = false;
            try
            {
                await vm.UpdateYtDlpPublicAsync();
                statusBox.Text = $"yt-dlp: {vm.YtDlpVersion}\n{vm.StatusMessage}";
            }
            finally { updYtBtn.IsEnabled = true; }
        };

        var closeBtn = new Button { Content = loc["BtnClose"], IsCancel = true, Margin = new Thickness(0, 0, 0, 6) };
        btns.Children.Add(checkAppBtn);
        btns.Children.Add(applyBtn);
        btns.Children.Add(updYtBtn);
        btns.Children.Add(closeBtn);
        stack.Children.Add(btns);

        win.Content = stack;
        win.Loaded += (_, _) => checkAppBtn.Focus();
        win.ShowDialog();
    }

    public static void ShowChangelogWindow(Window owner, MainViewModel vm)
    {
        var loc = vm.Loc;
        var win = new Window
        {
            Title = loc["TabChangelog"],
            Width = 740,
            Height = 520,
            Owner = owner,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false
        };
        AutomationProperties.SetName(win, loc["TabChangelog"]);

        var grid = new Grid { Margin = new Thickness(16) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var list = new ListBox { ItemsSource = vm.ChangelogEntries, DisplayMemberPath = nameof(ChangelogEntry.Title), Margin = new Thickness(0, 0, 12, 12) };
        var body = new TextBox { IsReadOnly = true, IsReadOnlyCaretVisible = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, 0, 12) };
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is ChangelogEntry e)
                body.Text = OptionsWindow.FormatSingleChangelogEntry(e);
        };
        Grid.SetColumn(list, 0);
        Grid.SetColumn(body, 1);

        var btns = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var copyCurr = new Button { Content = loc["WhatsNewBtnCopyCurrent"], Margin = new Thickness(0, 0, 8, 0) };
        copyCurr.Click += (_, _) => { if (!string.IsNullOrWhiteSpace(body.Text)) Clipboard.SetText(body.Text); };
        var copyAll = new Button { Content = loc["WhatsNewBtnCopyAll"], Margin = new Thickness(0, 0, 8, 0) };
        copyAll.Click += (_, _) => Clipboard.SetText(OptionsWindow.BuildCompleteChangelogText(vm.ChangelogEntries));
        var closeBtn = new Button { Content = loc["BtnClose"], IsCancel = true, MinWidth = 100 };
        btns.Children.Add(copyCurr);
        btns.Children.Add(copyAll);
        btns.Children.Add(closeBtn);
        Grid.SetRow(btns, 1);
        Grid.SetColumnSpan(btns, 2);

        grid.Children.Add(list);
        grid.Children.Add(body);
        grid.Children.Add(btns);
        win.Content = grid;
        win.Loaded += (_, _) => { if (vm.ChangelogEntries.Count > 0) list.SelectedIndex = 0; list.Focus(); };
        win.ShowDialog();
    }

    public static void ShowStatsWindow(Window owner, MainViewModel vm)
    {
        var loc = vm.Loc;
        var s = vm.StatsInfo;
        var text = $"Repository: {vm.RepositoryUrl}\n" +
                   $"Total Downloads: {s.TotalDownloads:N0}\n" +
                   $"Setup EXE Downloads: {s.ExeDownloads:N0}\n" +
                   $"Portable ZIP Downloads: {s.PortableZipDownloads:N0}\n" +
                   $"Releases: {s.ReleaseCount}\n" +
                   $"Latest Tag: {s.LatestReleaseTag}\n" +
                   $"Updated: {s.LastUpdatedDisplay}\n" +
                   $"Status: {s.StatusNote}";
        ShowReadOnlyTextWindow(owner, loc["TabStats"], text, loc["BtnClose"]);
    }

    public static void ShowManualWindow(Window owner, MainViewModel vm)
    {
        var loc = vm.Loc;
        var text =
            $"{loc["AppTitle"]} — {loc["TabHelp"]}\n" +
            "==================================================\n\n" +
            "MULTI-SOURCE ENGINES (v5.0):\n" +
            "  • YouTube: Preserved existing engine (Video, Shorts, Clip, Playlist, Channel, Auto-Recovery)\n" +
            "  • Multi-Site Extractor (yt-dlp): SoundCloud, Vimeo, Dailymotion, TikTok, Instagram, Facebook, X, Twitch, Reddit, Bandcamp, Mixcloud, Rumble, Odysee, Bilibili, VK, OK.ru, BBC, TED, ARTE, Internet Archive & 1000+ public sites\n" +
            "  • Direct HTTP Engine: Direct .mp3/.m4a/.flac/.wav/.mp4/.mkv/.webm links with Range resume\n" +
            "  • FFmpeg Stream Engine: Public HLS (.m3u8) & DASH (.mpd) manifests\n" +
            "  • Podcast / RSS Feed Engine: Native RSS/Atom episode preview & direct download\n" +
            "  • Honest DRM Notice: DRM-protected platforms (Netflix, Spotify, Disney+, etc.) are not supported\n\n" +
            "TABS:\n" +
            "  Alt+1  URL Tab (Paste YouTube Video, Shorts, Clip, Playlist, Channel, or any supported URL)\n" +
            "  Alt+2  Search Tab (Search Videos, Playlists, Channels, SoundCloud; 10–500 results)\n" +
            "  Alt+3  Downloads Tab (Monitor progress, pause/resume/cancel/retry, view errors)\n" +
            "  Alt+4  Favorites Tab (Custom Video Lists, Playlists, Channels, Backup/Restore DB)\n" +
            "  Ctrl+Space  Announce current tab\n\n" +
            "URL & LIST SHORTCUTS:\n" +
            "  Enter / Apps / Shift+F10  Open accessible context menu\n" +
            "  Ctrl+R or Ctrl+P  Play immediately\n" +
            "  Ctrl+D  Download immediately\n" +
            "  Ctrl+B  Clear URL / Search / Filter box\n" +
            "  Ctrl+I  Announce current position in list (X of Y)\n" +
            "  Ctrl+F  Go to position dialog (jump to item number)\n" +
            "  Space   Check/uncheck item in selection lists\n\n" +
            "GLOBAL PLAYER SHORTCUTS (work from any tab):\n" +
            "  F1   Rewind (Apps/Shift+F10 on Rewind button to change step)\n" +
            "  F2   Play / Pause\n" +
            "  F3   Fast-Forward (Apps/Shift+F10 on Forward button to change step)\n" +
            "  F4   Stop\n" +
            "  F5 / F6  Volume Down / Up\n" +
            "  F7 / F8  Playback Speed Down / Up\n" +
            "  F9   Announce elapsed / total time\n" +
            "  F10  Announce current track title\n" +
            "  F11  Toggle Video Screen (Esc closes video window while keeping audio)\n" +
            "  F12  Toggle Screen Reader action announcements\n\n" +
            "GLOBAL STATUS & TOOLS:\n" +
            "  Ctrl+O  Announce current download format, quality, naming & folder\n" +
            "  Ctrl+S  Announce active, completed, and failed download counts\n" +
            "  Ctrl+Q  Open Quick Settings\n" +
            "  Ctrl+,  Open Options\n\n" +
            $"Author: Darko Tadić ({UpdateCheckService.AuthorEmail})\n" +
            $"GitHub: {UpdateCheckService.RepositoryHtmlUrl}\n" +
            "License: GNU GPL-3.0-only";

        ShowReadOnlyTextWindow(owner, loc["MenuManual"], text, loc["BtnClose"]);
    }

    public static void ShowAboutWindow(Window owner, MainViewModel vm)
    {
        var loc = vm.Loc;
        var text =
            $"Dare Media Downloader {vm.AppVersion}\n" +
            $"Edition: {vm.EditionModeDisplay}\n\n" +
            $"{loc["AboutAuthorSectionTitle"]}\n" +
            $"{loc["HelpAuthorInfo"]}\n" +
            $"{loc["HelpAuthorBio"]}\n\n" +
            $"{loc["AboutPrivacyTitle"]}\n" +
            $"{loc["AboutPrivacyBody"]}\n\n" +
            $"GitHub: {UpdateCheckService.RepositoryHtmlUrl}\n" +
            $"License: GNU GPL-3.0-only\n\n" +
            $"yt-dlp: {vm.YtDlpVersion}\n" +
            $"FFmpeg: {vm.FfmpegStatus}\n" +
            $".NET Runtime: {Environment.Version}\n" +
            $"Data: {vm.DataStorageInfo}";

        ShowReadOnlyTextWindow(owner, loc["MenuAbout"], text, loc["BtnClose"]);
    }

    public static void ShowReadOnlyTextWindow(Window owner, string title, string text, string closeText)
    {
        var win = new Window
        {
            Title = title,
            Width = 680,
            Height = 500,
            Owner = owner,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false
        };
        AutomationProperties.SetName(win, title);

        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var tb = new TextBox
        {
            Text = text,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 0, 0, 12)
        };
        AutomationProperties.SetName(tb, title);
        Grid.SetRow(tb, 0);

        var closeBtn = new Button { Content = closeText, IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 100 };
        Grid.SetRow(closeBtn, 1);

        grid.Children.Add(tb);
        grid.Children.Add(closeBtn);
        win.Content = grid;
        win.Loaded += (_, _) => tb.Focus();
        win.ShowDialog();
    }
}
