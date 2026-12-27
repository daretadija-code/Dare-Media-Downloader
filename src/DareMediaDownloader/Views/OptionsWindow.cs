using DareMediaDownloader.Models;
using DareMediaDownloader.Services;
using DareMediaDownloader.ViewModels;
using Microsoft.Win32;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DareMediaDownloader.Views;

/// <summary>
/// Dare World Radio–style Tabbed Settings Window (v4.5) with 8 accessible single-row tabs:
/// 1. General | 2. Downloads | 3. Player | 4. Sound & Accessibility | 5. Updates (Windows & Android) |
/// 6. What's New (Copy Current & Copy Complete Text) | 7. Backup & Data | 8. About & Help
/// Fully keyboard & NVDA navigable (PositionInSet/SizeOfSet, Ctrl+Tab, Left/Right, Esc).
/// </summary>
public sealed class OptionsWindow : Window
{
    public const int TabGeneral = 0;
    public const int TabDownloads = 1;
    public const int TabPlayer = 2;
    public const int TabSound = 3;
    public const int TabUpdates = 4;
    public const int TabWhatsNew = 5;
    public const int TabBackup = 6;
    public const int TabAbout = 7;

    private const string WindowsLatestUrl = "https://github.com/daretadija-code/Dare-Media-Downloader/releases/latest";
    private const string AndroidLatestUrl = "https://github.com/daretadija-code/Dare-Media-Downloader-Android/releases/latest";

    private readonly MainViewModel _vm;
    private readonly AppSettings _settings;
    private readonly LocalizationService _loc;
    private readonly SoundFeedbackService _sound;
    private readonly AccessibilityAnnouncer _announcer;
    private readonly TabControl _tabControl;

    // General controls
    private readonly ComboBox _langCombo;
    private readonly ComboBox _startupTabCombo;
    private readonly CheckBox _minTrayCheck;
    private readonly CheckBox _saveHistCheck;

    // Downloads controls
    private readonly TextBox _folderBox;
    private readonly ComboBox _audioFmtCombo;
    private readonly ComboBox _audioBitrateCombo;
    private readonly ComboBox _videoFmtCombo;
    private readonly ComboBox _videoResCombo;
    private readonly ComboBox _namingCombo;
    private readonly ComboBox _concCombo;
    private readonly CheckBox _resumeCheck;
    private readonly ComboBox _timeoutCombo;
    private readonly TextBox _cookiesBox;

    // Player controls
    private readonly Slider _volumeSlider;
    private readonly CheckBox _bestQualCheck;
    private readonly CheckBox _showVideoCheck;
    private readonly ComboBox _rewindCombo;
    private readonly ComboBox _forwardCombo;

    // Sound controls
    private readonly CheckBox _sndStartup;
    private readonly CheckBox _sndWait;
    private readonly CheckBox _sndNew;
    private readonly CheckBox _sndDone;
    private readonly CheckBox _sndErr;
    private readonly CheckBox _srAnnounce;
    private readonly ComboBox _sndPreviewCombo;

    // Updates controls
    private readonly ComboBox _updateIntCombo;
    private readonly ComboBox _ytBranchCombo;
    private readonly CheckBox _autoYtCheck;
    private readonly TextBox _updateStatusBox;

    // What's New controls
    private readonly ListBox _changelogList;
    private readonly TextBox _changelogBodyBox;
    private readonly TextBox _changelogSearchBox;
    private List<ChangelogEntry> _allEntries;

    public bool LanguageWasChanged { get; private set; }

    public OptionsWindow(MainViewModel vm, AccessibilityAnnouncer announcer, int initialTabIndex = TabGeneral)
    {
        _vm = vm;
        _settings = vm.Settings;
        _loc = vm.Loc;
        _sound = vm.SoundService;
        _announcer = announcer;
        _allEntries = vm.ChangelogEntries.Count > 0
            ? vm.ChangelogEntries.ToList()
            : ChangelogService.GetBundledFallback();

        Title = _loc["OptionsTitle"];
        Width = 920;
        Height = 660;
        MinWidth = 760;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        AutomationProperties.SetName(this, Title);

        var root = new Grid { Margin = new Thickness(16) };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _tabControl = new TabControl { Margin = new Thickness(0, 0, 0, 12), Padding = new Thickness(12) };
        AutomationProperties.SetName(_tabControl, _loc["OptionsTitle"]);
        Grid.SetRow(_tabControl, 0);

        const int totalTabs = 8;

        // ==================== TAB 1: GENERAL ====================
        var generalStack = new StackPanel { Margin = new Thickness(4) };
        _langCombo = new ComboBox
        {
            ItemsSource = LocalizationService.SupportedLanguages,
            SelectedItem = LocalizationService.SupportedLanguages.FirstOrDefault(l => string.Equals(l.Code, _settings.Language, StringComparison.OrdinalIgnoreCase))
                           ?? LocalizationService.SupportedLanguages[0],
            Width = 320,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 10)
        };
        AutomationProperties.SetName(_langCombo, _loc["SettingsLanguageLabel"]);
        generalStack.Children.Add(new Label { Content = _loc["SettingsLanguageLabel"], Target = _langCombo });
        generalStack.Children.Add(_langCombo);

        _startupTabCombo = new ComboBox
        {
            ItemsSource = new[] { _loc["TcaTabUrl"], _loc["TcaTabSearch"], _loc["TcaTabDownloads"], _loc["TcaTabFavorites"] },
            SelectedIndex = Math.Clamp(_settings.StartupTabIndex, 0, 3),
            Width = 320,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 10)
        };
        AutomationProperties.SetName(_startupTabCombo, _loc["OptStartupTab"]);
        generalStack.Children.Add(new Label { Content = _loc["OptStartupTab"], Target = _startupTabCombo });
        generalStack.Children.Add(_startupTabCombo);

        _minTrayCheck = new CheckBox { Content = _loc["OptMinimizeToTray"], IsChecked = _settings.MinimizeToTray, Margin = new Thickness(0, 6, 0, 8) };
        _saveHistCheck = new CheckBox { Content = _loc["SettingsSaveHistoryCheck"], IsChecked = _settings.SaveDownloadHistory, Margin = new Thickness(0, 4, 0, 8) };
        generalStack.Children.Add(_minTrayCheck);
        generalStack.Children.Add(_saveHistCheck);
        _tabControl.Items.Add(MakeTab(_loc["OptCatGeneral"], generalStack, 1, totalTabs));

        // ==================== TAB 2: DOWNLOADS ====================
        var dlStack = new StackPanel { Margin = new Thickness(4) };
        var folderRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var browseFolderBtn = new Button { Content = _loc["BtnBrowse"], Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(browseFolderBtn, Dock.Right);
        _folderBox = new TextBox { Text = _settings.DownloadFolder };
        AutomationProperties.SetName(_folderBox, _loc["SettingsDownloadFolderLabel"]);
        browseFolderBtn.Click += (_, _) =>
        {
            var dlg = new OpenFolderDialog { Title = _loc["SettingsDownloadFolderLabel"] };
            if (dlg.ShowDialog(this) == true) _folderBox.Text = dlg.FolderName;
        };
        folderRow.Children.Add(browseFolderBtn);
        folderRow.Children.Add(_folderBox);
        dlStack.Children.Add(new Label { Content = _loc["SettingsDownloadFolderLabel"], Target = _folderBox });
        dlStack.Children.Add(folderRow);

        var fmtGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        fmtGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        fmtGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var leftFmt = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
        _audioFmtCombo = new ComboBox { ItemsSource = SupportedFormatOptions.AudioFormatNames, SelectedItem = _settings.DefaultAudioFormat.ToUpperInvariant(), Margin = new Thickness(0, 0, 0, 8) };
        AutomationProperties.SetName(_audioFmtCombo, _loc["SettingsAudioFmtLabel"]);
        leftFmt.Children.Add(new Label { Content = _loc["SettingsAudioFmtLabel"], Target = _audioFmtCombo });
        leftFmt.Children.Add(_audioFmtCombo);

        _audioBitrateCombo = new ComboBox { ItemsSource = SupportedFormatOptions.AudioBitrates, SelectedItem = SupportedFormatOptions.AudioBitrates.Contains(_settings.DefaultAudioQuality) ? _settings.DefaultAudioQuality : "192" };
        AutomationProperties.SetName(_audioBitrateCombo, _loc["SettingsAudioQualityLabel"]);
        leftFmt.Children.Add(new Label { Content = _loc["SettingsAudioQualityLabel"], Target = _audioBitrateCombo });
        leftFmt.Children.Add(_audioBitrateCombo);
        Grid.SetColumn(leftFmt, 0);

        var rightFmt = new StackPanel();
        _videoFmtCombo = new ComboBox { ItemsSource = SupportedFormatOptions.VideoFormats, SelectedItem = SupportedFormatOptions.FindVideoFormat(_settings.DefaultVideoFormat), Margin = new Thickness(0, 0, 0, 8) };
        AutomationProperties.SetName(_videoFmtCombo, _loc["SettingsVideoFmtLabel"]);
        rightFmt.Children.Add(new Label { Content = _loc["SettingsVideoFmtLabel"], Target = _videoFmtCombo });
        rightFmt.Children.Add(_videoFmtCombo);

        _videoResCombo = new ComboBox { ItemsSource = SupportedFormatOptions.VideoResolutions, SelectedItem = SupportedFormatOptions.FindVideoResolution(_settings.DefaultVideoResolution) };
        AutomationProperties.SetName(_videoResCombo, _loc["SettingsVideoResLabel"]);
        rightFmt.Children.Add(new Label { Content = _loc["SettingsVideoResLabel"], Target = _videoResCombo });
        rightFmt.Children.Add(_videoResCombo);
        Grid.SetColumn(rightFmt, 1);

        fmtGrid.Children.Add(leftFmt);
        fmtGrid.Children.Add(rightFmt);
        dlStack.Children.Add(fmtGrid);

        _namingCombo = new ComboBox
        {
            ItemsSource = new[] { _loc["NamingNoNumbering"], _loc["NamingNoNumberingSubfolder"], _loc["NamingNumbered"], _loc["NamingNumberedSubfolder"] },
            SelectedIndex = (int)_settings.OutputNameComposition,
            Margin = new Thickness(0, 0, 0, 10)
        };
        AutomationProperties.SetName(_namingCombo, _loc["TcaOutputNameLabel"]);
        dlStack.Children.Add(new Label { Content = _loc["TcaOutputNameLabel"], Target = _namingCombo });
        dlStack.Children.Add(_namingCombo);

        _concCombo = new ComboBox { ItemsSource = new[] { 1, 2, 3, 4, 5 }, SelectedItem = Math.Clamp(_settings.MaxConcurrentDownloads, 1, 5), Width = 140, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
        AutomationProperties.SetName(_concCombo, _loc["SettingsMaxConcurrentLabel"]);
        dlStack.Children.Add(new Label { Content = _loc["SettingsMaxConcurrentLabel"], Target = _concCombo });
        dlStack.Children.Add(_concCombo);

        _resumeCheck = new CheckBox { Content = _loc["OptResumeIncomplete"], IsChecked = _settings.ResumeIncompleteDownloads, Margin = new Thickness(0, 4, 0, 8) };
        dlStack.Children.Add(_resumeCheck);

        _timeoutCombo = new ComboBox
        {
            ItemsSource = new[] { "2 min (~5,000 items)", "5 min (~10,000 items)", "10 min (~20,000 items)", "15 min (~30,000 items)" },
            SelectedIndex = Array.IndexOf(new[] { 2, 5, 10, 15 }, _settings.ExtractionTimeoutMinutes) is int tIdx and >= 0 ? tIdx : 0,
            Margin = new Thickness(0, 0, 0, 10)
        };
        AutomationProperties.SetName(_timeoutCombo, _loc["OptExtractionTimeout"]);
        dlStack.Children.Add(new Label { Content = _loc["OptExtractionTimeout"], Target = _timeoutCombo });
        dlStack.Children.Add(_timeoutCombo);

        var cookiesRow = new DockPanel();
        var browseCookiesBtn = new Button { Content = _loc["BtnBrowse"], Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(browseCookiesBtn, Dock.Right);
        _cookiesBox = new TextBox { Text = _settings.CookiesFilePath };
        AutomationProperties.SetName(_cookiesBox, _loc["SettingsCookiesLabel"]);
        browseCookiesBtn.Click += (_, _) =>
        {
            var dlg = new OpenFileDialog { Filter = "Cookies (*.txt)|*.txt|All files (*.*)|*.*" };
            if (dlg.ShowDialog(this) == true) _cookiesBox.Text = dlg.FileName;
        };
        cookiesRow.Children.Add(browseCookiesBtn);
        cookiesRow.Children.Add(_cookiesBox);
        dlStack.Children.Add(new Label { Content = _loc["SettingsCookiesLabel"], Target = _cookiesBox });
        dlStack.Children.Add(cookiesRow);
        _tabControl.Items.Add(MakeTab(_loc["OptCatDownloads"], dlStack, 2, totalTabs));

        // ==================== TAB 3: PLAYER ====================
        var playerStack = new StackPanel { Margin = new Thickness(4) };
        _volumeSlider = new Slider { Minimum = 0, Maximum = 100, Value = _settings.PlayerVolume, Width = 300, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10) };
        AutomationProperties.SetName(_volumeSlider, _loc["PlayerVolumeLabel"]);
        playerStack.Children.Add(new Label { Content = $"{_loc["PlayerVolumeLabel"]} ({_settings.PlayerVolume}%)", Target = _volumeSlider });
        playerStack.Children.Add(_volumeSlider);

        _bestQualCheck = new CheckBox { Content = _loc["OptPlayerBestQuality"], IsChecked = _settings.PlayerBestQuality, Margin = new Thickness(0, 4, 0, 8) };
        _showVideoCheck = new CheckBox { Content = _loc["OptPlayerShowVideo"], IsChecked = _settings.PlayerShowVideoOnPlay, Margin = new Thickness(0, 4, 0, 12) };
        playerStack.Children.Add(_bestQualCheck);
        playerStack.Children.Add(_showVideoCheck);

        _rewindCombo = new ComboBox { ItemsSource = SupportedFormatOptions.SeekSteps, SelectedItem = SupportedFormatOptions.SeekSteps.FirstOrDefault(s => s.Seconds == _settings.PlayerRewindSeconds) ?? SupportedFormatOptions.SeekSteps[2], Width = 260, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10) };
        AutomationProperties.SetName(_rewindCombo, _loc["QuickRewindStep"]);
        playerStack.Children.Add(new Label { Content = _loc["QuickRewindStep"], Target = _rewindCombo });
        playerStack.Children.Add(_rewindCombo);

        _forwardCombo = new ComboBox { ItemsSource = SupportedFormatOptions.SeekSteps, SelectedItem = SupportedFormatOptions.SeekSteps.FirstOrDefault(s => s.Seconds == _settings.PlayerForwardSeconds) ?? SupportedFormatOptions.SeekSteps[2], Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(_forwardCombo, _loc["QuickForwardStep"]);
        playerStack.Children.Add(new Label { Content = _loc["QuickForwardStep"], Target = _forwardCombo });
        playerStack.Children.Add(_forwardCombo);
        _tabControl.Items.Add(MakeTab(_loc["OptCatPlayer"], playerStack, 3, totalTabs));

        // ==================== TAB 4: SOUND & ACCESSIBILITY ====================
        var soundStack = new StackPanel { Margin = new Thickness(4) };
        _sndStartup = new CheckBox { Content = _loc["OptSoundStartup"], IsChecked = _settings.SoundStartup, Margin = new Thickness(0, 4, 0, 6) };
        _sndWait = new CheckBox { Content = _loc["OptSoundWaiting"], IsChecked = _settings.SoundWaiting, Margin = new Thickness(0, 4, 0, 6) };
        _sndNew = new CheckBox { Content = _loc["OptSoundNewDownload"], IsChecked = _settings.SoundNewDownload, Margin = new Thickness(0, 4, 0, 6) };
        _sndDone = new CheckBox { Content = _loc["OptSoundComplete"], IsChecked = _settings.SoundDownloadComplete, Margin = new Thickness(0, 4, 0, 6) };
        _sndErr = new CheckBox { Content = _loc["OptSoundError"], IsChecked = _settings.SoundDownloadError, Margin = new Thickness(0, 4, 0, 10) };
        _srAnnounce = new CheckBox { Content = _loc["OptScreenReaderMessages"], IsChecked = _settings.ScreenReaderAnnouncements, Margin = new Thickness(0, 4, 0, 14) };
        soundStack.Children.Add(_sndStartup);
        soundStack.Children.Add(_sndWait);
        soundStack.Children.Add(_sndNew);
        soundStack.Children.Add(_sndDone);
        soundStack.Children.Add(_sndErr);
        soundStack.Children.Add(_srAnnounce);

        var previewRow = new DockPanel { MaxWidth = 480, HorizontalAlignment = HorizontalAlignment.Left };
        var playSampleBtn = new Button { Content = _loc["PlayerPlay"], Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(playSampleBtn, Dock.Right);
        _sndPreviewCombo = new ComboBox
        {
            ItemsSource = new[] { _loc["OptSoundStartup"], _loc["OptSoundWaiting"], _loc["OptSoundNewDownload"], _loc["OptSoundComplete"], _loc["OptSoundError"] },
            SelectedIndex = 0,
            Width = 320
        };
        AutomationProperties.SetName(_sndPreviewCombo, _loc["OptSoundPreview"]);
        void PlaySample() => _sound.Play((SoundCue)Math.Clamp(_sndPreviewCombo.SelectedIndex, 0, 4), forcePreview: true);
        playSampleBtn.Click += (_, _) => PlaySample();
        _sndPreviewCombo.PreviewKeyDown += (_, e) =>
        {
            if (Keyboard.Modifiers == ModifierKeys.Control && (e.Key == Key.R || e.Key == Key.Space))
            {
                PlaySample();
                e.Handled = true;
            }
        };
        previewRow.Children.Add(playSampleBtn);
        previewRow.Children.Add(_sndPreviewCombo);
        soundStack.Children.Add(new Label { Content = _loc["OptSoundPreview"], Target = _sndPreviewCombo });
        soundStack.Children.Add(previewRow);
        _tabControl.Items.Add(MakeTab(_loc["OptCatSound"], soundStack, 4, totalTabs));

        // ==================== TAB 5: UPDATES (EXACT DARE WORLD RADIO STYLE) ====================
        var updStack = new StackPanel { Margin = new Thickness(4) };
        updStack.Children.Add(new TextBlock { Text = $"{_loc["UpdatesCurrentVersion"]}: Dare Media Downloader {_vm.AppVersion} ({_vm.EditionModeDisplay})", FontWeight = FontWeights.Bold, FontSize = 14, Margin = new Thickness(0, 0, 0, 4) });
        updStack.Children.Add(new TextBlock { Text = $"yt-dlp: {_vm.YtDlpVersion}  |  FFmpeg: {_vm.FfmpegStatus}", Margin = new Thickness(0, 0, 0, 10) });

        _updateIntCombo = new ComboBox
        {
            ItemsSource = new[] { _loc["OptDisabled"], "30 min", "45 min", "1 h", "3 h", "6 h" },
            SelectedIndex = Array.IndexOf(new[] { 0, 30, 45, 60, 180, 360 }, _settings.UpdateCheckIntervalMinutes) is int uIdx and >= 0 ? uIdx : 3,
            Width = 260,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 8)
        };
        AutomationProperties.SetName(_updateIntCombo, _loc["OptUpdateInterval"]);
        updStack.Children.Add(new Label { Content = _loc["OptUpdateInterval"], Target = _updateIntCombo });
        updStack.Children.Add(_updateIntCombo);

        _ytBranchCombo = new ComboBox
        {
            ItemsSource = new[] { "Stable (Recommended)", "Nightly (Early)" },
            SelectedIndex = string.Equals(_settings.YtDlpBranch, "nightly", StringComparison.OrdinalIgnoreCase) ? 1 : 0,
            Width = 260,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 8)
        };
        AutomationProperties.SetName(_ytBranchCombo, _loc["OptYtDlpBranch"]);
        updStack.Children.Add(new Label { Content = _loc["OptYtDlpBranch"], Target = _ytBranchCombo });
        updStack.Children.Add(_ytBranchCombo);

        _autoYtCheck = new CheckBox { Content = _loc["SettingsAutoYtCheck"], IsChecked = _settings.AutoUpdateYouTubeComponents, Margin = new Thickness(0, 2, 0, 12) };
        updStack.Children.Add(_autoYtCheck);

        var updBtns = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        var checkNowBtn = new Button { Content = _loc["MenuCheckUpdates"], Margin = new Thickness(0, 0, 8, 6) };
        var applyUpdBtn = new Button { Content = _loc["BtnApplyUpdate"], Margin = new Thickness(0, 0, 8, 6) };
        var updYtBtn = new Button { Content = _loc["MenuUpdateYtDlp"], Margin = new Thickness(0, 0, 8, 6) };
        var jumpWhatsNewBtn = new Button { Content = _loc["TabChangelog"], Margin = new Thickness(0, 0, 8, 6) };
        var copyDiagBtn = new Button { Content = _loc["BtnCopyVersionInfo"], Margin = new Thickness(0, 0, 8, 6) };

        _updateStatusBox = new TextBox
        {
            Text = string.IsNullOrWhiteSpace(_vm.UpdateStatusText) ? $"Dare Media Downloader {_vm.AppVersion} — {_loc["StatusReady"]}" : $"{_vm.UpdateStatusText}\n\n{_vm.LatestReleaseNotesDisplay}".Trim(),
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 110,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 0, 0, 12)
        };
        AutomationProperties.SetName(_updateStatusBox, _loc["TabUpdates"]);

        checkNowBtn.Click += async (_, _) =>
        {
            checkNowBtn.IsEnabled = false;
            _updateStatusBox.Text = _loc["StatusLoading"];
            try
            {
                await _vm.CheckAppUpdatesPublicAsync();
                _updateStatusBox.Text = $"{_vm.UpdateStatusText}\n\n{_vm.LatestReleaseNotesDisplay}".Trim();
                _announcer.Announce(_vm.UpdateStatusText, force: true);
            }
            finally { checkNowBtn.IsEnabled = true; }
        };
        applyUpdBtn.Click += (_, _) => { if (_vm.ApplyAppUpdateCommand.CanExecute(null)) _vm.ApplyAppUpdateCommand.Execute(null); };
        updYtBtn.Click += async (_, _) =>
        {
            updYtBtn.IsEnabled = false;
            try
            {
                await _vm.UpdateYtDlpPublicAsync();
                _updateStatusBox.Text = $"yt-dlp: {_vm.YtDlpVersion}\n{_vm.StatusMessage}";
            }
            finally { updYtBtn.IsEnabled = true; }
        };
        jumpWhatsNewBtn.Click += (_, _) => _tabControl.SelectedIndex = TabWhatsNew;
        copyDiagBtn.Click += (_, _) =>
        {
            var diag = $"Dare Media Downloader {_vm.AppVersion}\nEdition: {_vm.EditionModeDisplay}\nyt-dlp: {_vm.YtDlpVersion}\nFFmpeg: {_vm.FfmpegStatus}\nOS: {Environment.OSVersion}\n.NET: {Environment.Version}";
            Clipboard.SetText(diag);
            _announcer.Announce(_loc["StatusInfoCopied"], force: true);
        };

        updBtns.Children.Add(checkNowBtn);
        updBtns.Children.Add(applyUpdBtn);
        updBtns.Children.Add(updYtBtn);
        updBtns.Children.Add(jumpWhatsNewBtn);
        updBtns.Children.Add(copyDiagBtn);
        updStack.Children.Add(updBtns);
        updStack.Children.Add(_updateStatusBox);

        // Direct Download Links Card for BOTH Windows & Android (just like Dare World Radio)
        var linksBorder = new Border { Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)), BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(12) };
        var linksStack = new StackPanel();
        linksStack.Children.Add(new TextBlock { Text = _loc["UpdateDirectLinksHeading"], FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) });
        var dlLinkBtns = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        var openWinBtn = new Button { Content = _loc["UpdateBtnDirectWindows"], Margin = new Thickness(0, 0, 8, 4) };
        openWinBtn.Click += (_, _) => _vm.OpenInBrowserPublic(WindowsLatestUrl);
        var openAndBtn = new Button { Content = _loc["UpdateBtnDirectAndroid"], Margin = new Thickness(0, 0, 0, 4) };
        openAndBtn.Click += (_, _) => _vm.OpenInBrowserPublic(AndroidLatestUrl);
        dlLinkBtns.Children.Add(openWinBtn);
        dlLinkBtns.Children.Add(openAndBtn);
        linksStack.Children.Add(dlLinkBtns);

        linksStack.Children.Add(new TextBox { Text = $"Windows: {WindowsLatestUrl}", IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 4) });
        linksStack.Children.Add(new TextBox { Text = $"Android: {AndroidLatestUrl}", IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent });
        linksBorder.Child = linksStack;
        updStack.Children.Add(linksBorder);
        _tabControl.Items.Add(MakeTab(_loc["TabUpdates"], updStack, 5, totalTabs));

        // ==================== TAB 6: WHAT'S NEW (STRICTLY RELEASE CHANGES ONLY) ====================
        var wnGrid = new Grid { Margin = new Thickness(4) };
        wnGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        wnGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        wnGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var wnTopRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        _changelogSearchBox = new TextBox { Width = 240 };
        AutomationProperties.SetName(_changelogSearchBox, _loc["FavoritesFilterLabel"]);
        var wnSearchLbl = new Label { Content = _loc["FavoritesFilterLabel"], Target = _changelogSearchBox, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        wnTopRow.Children.Add(wnSearchLbl);
        wnTopRow.Children.Add(_changelogSearchBox);
        Grid.SetRow(wnTopRow, 0);

        var wnBtns = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        var copyCurrBtn = new Button { Content = _loc["WhatsNewBtnCopyCurrent"], Margin = new Thickness(0, 0, 8, 4) };
        var copyAllBtn = new Button { Content = _loc["WhatsNewBtnCopyAll"], Margin = new Thickness(0, 0, 8, 4) };
        wnBtns.Children.Add(copyCurrBtn);
        wnBtns.Children.Add(copyAllBtn);
        Grid.SetRow(wnBtns, 1);

        var wnSplit = new Grid();
        wnSplit.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        wnSplit.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        _changelogList = new ListBox { ItemsSource = _allEntries, DisplayMemberPath = nameof(ChangelogEntry.Title), Margin = new Thickness(0, 0, 10, 0) };
        AutomationProperties.SetName(_changelogList, _loc["TabChangelog"]);
        _changelogBodyBox = new TextBox { IsReadOnly = true, IsReadOnlyCaretVisible = true, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(10) };
        AutomationProperties.SetName(_changelogBodyBox, _loc["TabChangelog"]);

        _changelogList.SelectionChanged += (_, _) =>
        {
            if (_changelogList.SelectedItem is ChangelogEntry entry)
                _changelogBodyBox.Text = FormatSingleChangelogEntry(entry);
        };
        _changelogSearchBox.TextChanged += (_, _) =>
        {
            var q = _changelogSearchBox.Text.Trim();
            var filtered = string.IsNullOrWhiteSpace(q)
                ? _allEntries
                : _allEntries.Where(e => e.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || e.Body.Contains(q, StringComparison.OrdinalIgnoreCase) || e.Version.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
            _changelogList.ItemsSource = filtered;
            if (filtered.Count > 0) _changelogList.SelectedIndex = 0;
        };

        copyCurrBtn.Click += (_, _) =>
        {
            var text = _changelogList.SelectedItem is ChangelogEntry entry
                ? FormatSingleChangelogEntry(entry)
                : _changelogBodyBox.Text;
            if (!string.IsNullOrWhiteSpace(text))
            {
                Clipboard.SetText(text);
                _announcer.Announce(_loc["WhatsNewCopiedCurrent"], force: true);
            }
        };
        copyAllBtn.Click += (_, _) =>
        {
            var completeText = BuildCompleteChangelogText(_allEntries);
            Clipboard.SetText(completeText);
            _announcer.Announce(_loc["WhatsNewCopiedAll"], force: true);
        };

        Grid.SetColumn(_changelogList, 0);
        Grid.SetColumn(_changelogBodyBox, 1);
        wnSplit.Children.Add(_changelogList);
        wnSplit.Children.Add(_changelogBodyBox);
        Grid.SetRow(wnSplit, 2);

        wnGrid.Children.Add(wnTopRow);
        wnGrid.Children.Add(wnBtns);
        wnGrid.Children.Add(wnSplit);
        _tabControl.Items.Add(MakeTabNoScroll(_loc["TabChangelog"], wnGrid, 6, totalTabs));

        // ==================== TAB 7: BACKUP & DATA ====================
        var dataStack = new StackPanel { Margin = new Thickness(4) };
        dataStack.Children.Add(new TextBlock { Text = _vm.DataStorageInfo, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        var dataBtns = new WrapPanel();
        var createBakBtn = new Button { Content = _loc["MenuCreateBackup"], Margin = new Thickness(0, 0, 8, 8) };
        createBakBtn.Click += (_, _) =>
        {
            var dlg = new SaveFileDialog { Filter = "Backup (*.dmd-backup.json)|*.dmd-backup.json", FileName = $"DareMediaDownloader_Backup_{DateTime.Now:yyyyMMdd_HHmm}.dmd-backup.json" };
            if (dlg.ShowDialog(this) == true)
            {
                _vm.Database.ExportBackup(dlg.FileName);
                _announcer.Announce(_loc["StatusBackupCreated"], force: true);
            }
        };
        var restoreBakBtn = new Button { Content = _loc["MenuRestoreBackup"], Margin = new Thickness(0, 0, 8, 8) };
        restoreBakBtn.Click += (_, _) =>
        {
            var dlg = new OpenFileDialog { Filter = "Backup (*.dmd-backup.json;*.json)|*.dmd-backup.json;*.json" };
            if (dlg.ShowDialog(this) == true)
            {
                var (f, h) = _vm.Database.ImportBackup(dlg.FileName);
                _announcer.Announce(string.Format(_loc["StatusBackupRestored"], f, h), force: true);
            }
        };
        var openDlBtn = new Button { Content = _loc["BtnOpenFolder"], Margin = new Thickness(0, 0, 8, 8) };
        openDlBtn.Click += (_, _) => _vm.OpenFolderPublic(_vm.EffectiveDownloadFolder);
        dataBtns.Children.Add(createBakBtn);
        dataBtns.Children.Add(restoreBakBtn);
        dataBtns.Children.Add(openDlBtn);
        dataStack.Children.Add(dataBtns);
        _tabControl.Items.Add(MakeTab(_loc["OptCatBackupData"], dataStack, 7, totalTabs));

        // ==================== TAB 8: ABOUT & HELP (AUTHOR INFO, BIO, PRIVACY, LICENSE, ACCESSIBILITY) ====================
        var aboutStack = new StackPanel { Margin = new Thickness(4) };
        aboutStack.Children.Add(new TextBlock
        {
            Text = $"Dare Media Downloader {_vm.AppVersion} ({_vm.EditionModeDisplay})",
            FontSize = 16,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 0, 8)
        });

        var authorBorder = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 0, 10)
        };
        var authorInner = new StackPanel();
        authorInner.Children.Add(new TextBlock { Text = _loc["AboutAuthorSectionTitle"], FontWeight = FontWeights.Bold, FontSize = 13.5, Margin = new Thickness(0, 0, 0, 4) });
        authorInner.Children.Add(new TextBlock { Text = _loc["HelpAuthorInfo"], TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
        authorInner.Children.Add(new TextBlock { Text = _loc["HelpAuthorBio"], TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
        authorBorder.Child = authorInner;
        aboutStack.Children.Add(authorBorder);

        var privacyBorder = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 0, 10)
        };
        var privacyInner = new StackPanel();
        privacyInner.Children.Add(new TextBlock { Text = _loc["AboutPrivacyTitle"], FontWeight = FontWeights.Bold, FontSize = 13.5, Margin = new Thickness(0, 0, 0, 4) });
        privacyInner.Children.Add(new TextBlock { Text = _loc["AboutPrivacyBody"], TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
        privacyInner.Children.Add(new TextBlock { Text = _loc["HelpPlatformsTitle"], FontWeight = FontWeights.Bold, FontSize = 13.5, Margin = new Thickness(0, 4, 0, 4) });
        privacyInner.Children.Add(new TextBlock { Text = _loc["HelpPlatformsBody"], TextWrapping = TextWrapping.Wrap });
        privacyBorder.Child = privacyInner;
        aboutStack.Children.Add(privacyBorder);

        aboutStack.Children.Add(new TextBlock
        {
            Text = $"{_loc["HelpLicenseInfo"]}  |  yt-dlp: {_vm.YtDlpVersion}  |  FFmpeg: {_vm.FfmpegStatus}  |  .NET: {Environment.Version}",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12.5,
            Margin = new Thickness(0, 0, 0, 12)
        });

        var aboutBtns = new WrapPanel();
        var manualBtn = new Button { Content = _loc["MenuManual"], Margin = new Thickness(0, 0, 8, 8) };
        manualBtn.Click += (_, _) => SecondaryInfoWindows.ShowManualWindow(this, _vm);
        var licBtn = new Button { Content = _loc["MenuLicense"], Margin = new Thickness(0, 0, 8, 8) };
        licBtn.Click += (_, _) => { if (_vm.OpenLicenseWindowCommand.CanExecute(null)) _vm.OpenLicenseWindowCommand.Execute(null); };
        var repoBtn = new Button { Content = _loc["MenuOpenRepo"], Margin = new Thickness(0, 0, 8, 8) };
        repoBtn.Click += (_, _) => _vm.OpenInBrowserPublic(UpdateCheckService.RepositoryHtmlUrl);
        var tgBtn = new Button { Content = "Telegram: @Dare988", Margin = new Thickness(0, 0, 8, 8) };
        tgBtn.Click += (_, _) => _vm.OpenInBrowserPublic(UpdateCheckService.AuthorTelegramUrl);
        aboutBtns.Children.Add(manualBtn);
        aboutBtns.Children.Add(licBtn);
        aboutBtns.Children.Add(repoBtn);
        aboutBtns.Children.Add(tgBtn);
        aboutStack.Children.Add(aboutBtns);
        _tabControl.Items.Add(MakeTab(_loc["OptCatAboutHelp"], aboutStack, 8, totalTabs));

        // Footer OK / Cancel
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var okBtn = new Button { Content = _loc["BtnOk"], IsDefault = true, MinWidth = 100 };
        var cancelBtn = new Button { Content = _loc["BtnCancel"], IsCancel = true, MinWidth = 100, Margin = new Thickness(8, 0, 0, 0) };
        okBtn.Click += (_, _) => { ApplyToSettings(); DialogResult = true; };
        footer.Children.Add(okBtn);
        footer.Children.Add(cancelBtn);
        Grid.SetRow(footer, 1);

        root.Children.Add(_tabControl);
        root.Children.Add(footer);
        Content = root;

        Loaded += (_, _) =>
        {
            _tabControl.SelectedIndex = Math.Clamp(initialTabIndex, 0, totalTabs - 1);
            if (_allEntries.Count > 0) _changelogList.SelectedIndex = 0;
            (_tabControl.SelectedItem as TabItem)?.Focus();
        };
    }

    public static string FormatSingleChangelogEntry(ChangelogEntry e)
    {
        var cleanBody = ChangelogService.SanitizeReleaseNotesBody(e.Body);
        return $"{e.Title} ({e.TagName})\n{new string('=', 48)}\n{cleanBody}".Trim();
    }

    public static string BuildCompleteChangelogText(IEnumerable<ChangelogEntry> entries)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Dare Media Downloader — Complete Version History / What's New");
        sb.AppendLine(new string('=', 60));
        sb.AppendLine();
        foreach (var e in entries)
        {
            sb.AppendLine(FormatSingleChangelogEntry(e));
            sb.AppendLine();
            sb.AppendLine(new string('-', 48));
            sb.AppendLine();
        }
        return sb.ToString().Trim();
    }

    private static TabItem MakeTab(string header, UIElement content, int pos, int total)
    {
        var tab = new TabItem
        {
            Header = header,
            Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = content }
        };
        AutomationProperties.SetName(tab, header.Replace("_", ""));
        AutomationProperties.SetPositionInSet(tab, pos);
        AutomationProperties.SetSizeOfSet(tab, total);
        return tab;
    }

    private static TabItem MakeTabNoScroll(string header, UIElement content, int pos, int total)
    {
        var tab = new TabItem { Header = header, Content = content };
        AutomationProperties.SetName(tab, header.Replace("_", ""));
        AutomationProperties.SetPositionInSet(tab, pos);
        AutomationProperties.SetSizeOfSet(tab, total);
        return tab;
    }

    private void ApplyToSettings()
    {
        var oldLang = _settings.Language;
        if (_langCombo.SelectedItem is LanguageOption lo)
        {
            _settings.Language = lo.Code;
            LanguageWasChanged = !string.Equals(oldLang, lo.Code, StringComparison.OrdinalIgnoreCase);
        }

        _settings.StartupTabIndex = Math.Clamp(_startupTabCombo.SelectedIndex, 0, 3);
        _settings.MinimizeToTray = _minTrayCheck.IsChecked == true;
        _settings.SaveDownloadHistory = _saveHistCheck.IsChecked == true;

        if (!string.IsNullOrWhiteSpace(_folderBox.Text)) _settings.DownloadFolder = _folderBox.Text.Trim();
        if (_audioFmtCombo.SelectedItem is string af) _settings.DefaultAudioFormat = af;
        if (_audioBitrateCombo.SelectedItem is string ab) _settings.DefaultAudioQuality = ab;
        if (_videoFmtCombo.SelectedItem is VideoFormatOption vf) _settings.DefaultVideoFormat = vf.Id;
        if (_videoResCombo.SelectedItem is VideoResolutionOption vr) _settings.DefaultVideoResolution = vr.Id;
        _settings.OutputNameComposition = (OutputNameComposition)Math.Clamp(_namingCombo.SelectedIndex, 0, 3);
        if (_concCombo.SelectedItem is int mc) _settings.MaxConcurrentDownloads = Math.Clamp(mc, 1, 5);
        _settings.ResumeIncompleteDownloads = _resumeCheck.IsChecked == true;
        int[] timeouts = [2, 5, 10, 15];
        _settings.ExtractionTimeoutMinutes = timeouts[Math.Clamp(_timeoutCombo.SelectedIndex, 0, timeouts.Length - 1)];
        _settings.CookiesFilePath = _cookiesBox.Text.Trim();

        _settings.PlayerVolume = (int)Math.Clamp(_volumeSlider.Value, 0, 100);
        _settings.PlayerBestQuality = _bestQualCheck.IsChecked == true;
        _settings.PlayerShowVideoOnPlay = _showVideoCheck.IsChecked == true;
        if (_rewindCombo.SelectedItem is SeekStepOption rw) _settings.PlayerRewindSeconds = rw.Seconds;
        if (_forwardCombo.SelectedItem is SeekStepOption fw) _settings.PlayerForwardSeconds = fw.Seconds;

        _settings.SoundStartup = _sndStartup.IsChecked == true;
        _settings.SoundWaiting = _sndWait.IsChecked == true;
        _settings.SoundNewDownload = _sndNew.IsChecked == true;
        _settings.SoundDownloadComplete = _sndDone.IsChecked == true;
        _settings.SoundDownloadError = _sndErr.IsChecked == true;
        _settings.ScreenReaderAnnouncements = _srAnnounce.IsChecked == true;

        int[] intervals = [0, 30, 45, 60, 180, 360];
        _settings.UpdateCheckIntervalMinutes = intervals[Math.Clamp(_updateIntCombo.SelectedIndex, 0, intervals.Length - 1)];
        _settings.AutoCheckUpdates = _settings.UpdateCheckIntervalMinutes > 0;
        _settings.YtDlpBranch = _ytBranchCombo.SelectedIndex == 1 ? "nightly" : "stable";
        _settings.AutoUpdateYouTubeComponents = _autoYtCheck.IsChecked == true;
    }
}
