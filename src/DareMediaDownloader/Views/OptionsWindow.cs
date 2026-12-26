using DareMediaDownloader.Models;
using DareMediaDownloader.Services;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace DareMediaDownloader.Views;

/// <summary>
/// TCA-style Options dialog with left category list (General, Downloads, Player, Sound) and full keyboard/NVDA navigation.
/// </summary>
public sealed class OptionsWindow : Window
{
    private readonly AppSettings _settings;
    private readonly LocalizationService _loc;
    private readonly SoundFeedbackService _sound;
    private readonly ListBox _catList;
    private readonly StackPanel _generalPanel;
    private readonly StackPanel _downloadsPanel;
    private readonly StackPanel _playerPanel;
    private readonly StackPanel _soundPanel;

    // General controls
    private readonly ComboBox _langCombo;
    private readonly ComboBox _startupTabCombo;
    private readonly CheckBox _minTrayCheck;
    private readonly ComboBox _updateIntCombo;
    private readonly ComboBox _ytBranchCombo;
    private readonly CheckBox _autoYtCheck;
    private readonly CheckBox _saveHistCheck;

    // Downloads controls
    private readonly TextBox _folderBox;
    private readonly ComboBox _concCombo;
    private readonly CheckBox _resumeCheck;
    private readonly ComboBox _timeoutCombo;
    private readonly TextBox _cookiesBox;

    // Player controls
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

    public bool LanguageWasChanged { get; private set; }

    public OptionsWindow(AppSettings settings, LocalizationService loc, SoundFeedbackService sound)
    {
        _settings = settings;
        _loc = loc;
        _sound = sound;

        Title = loc["OptionsTitle"];
        Width = 740;
        Height = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        AutomationProperties.SetName(this, Title);

        var root = new Grid { Margin = new Thickness(16) };
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(175) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _catList = new ListBox
        {
            ItemsSource = new[]
            {
                loc["OptCatGeneral"],
                loc["OptCatDownloads"],
                loc["OptCatPlayer"],
                loc["OptCatSound"]
            },
            Margin = new Thickness(0, 0, 14, 12)
        };
        AutomationProperties.SetName(_catList, loc["OptionsTitle"]);
        Grid.SetColumn(_catList, 0);
        Grid.SetRow(_catList, 0);

        var rightScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, 0, 12) };
        var rightHost = new Grid();

        // 1. General
        _generalPanel = new StackPanel();
        _langCombo = new ComboBox
        {
            ItemsSource = LocalizationService.SupportedLanguages,
            SelectedItem = LocalizationService.SupportedLanguages.FirstOrDefault(l => string.Equals(l.Code, settings.Language, StringComparison.OrdinalIgnoreCase)) ?? LocalizationService.SupportedLanguages[0],
            Margin = new Thickness(0, 0, 0, 10)
        };
        AutomationProperties.SetName(_langCombo, loc["SettingsLanguageLabel"]);
        _generalPanel.Children.Add(new Label { Content = loc["SettingsLanguageLabel"], Target = _langCombo });
        _generalPanel.Children.Add(_langCombo);

        _startupTabCombo = new ComboBox
        {
            ItemsSource = new[] { loc["TcaTabUrl"], loc["TcaTabSearch"], loc["TcaTabDownloads"], loc["TcaTabFavorites"] },
            SelectedIndex = Math.Clamp(settings.StartupTabIndex, 0, 3),
            Margin = new Thickness(0, 0, 0, 10)
        };
        AutomationProperties.SetName(_startupTabCombo, loc["OptStartupTab"]);
        _generalPanel.Children.Add(new Label { Content = loc["OptStartupTab"], Target = _startupTabCombo });
        _generalPanel.Children.Add(_startupTabCombo);

        _minTrayCheck = new CheckBox { Content = loc["OptMinimizeToTray"], IsChecked = settings.MinimizeToTray, Margin = new Thickness(0, 4, 0, 10) };
        _generalPanel.Children.Add(_minTrayCheck);

        _updateIntCombo = new ComboBox
        {
            ItemsSource = new[] { loc["OptDisabled"], "30 min", "45 min", "1 h", "3 h", "6 h" },
            SelectedIndex = Array.IndexOf(new[] { 0, 30, 45, 60, 180, 360 }, settings.UpdateCheckIntervalMinutes) is int idx and >= 0 ? idx : 3,
            Margin = new Thickness(0, 0, 0, 10)
        };
        AutomationProperties.SetName(_updateIntCombo, loc["OptUpdateInterval"]);
        _generalPanel.Children.Add(new Label { Content = loc["OptUpdateInterval"], Target = _updateIntCombo });
        _generalPanel.Children.Add(_updateIntCombo);

        _ytBranchCombo = new ComboBox
        {
            ItemsSource = new[] { "Stable (Recommended)", "Nightly (Early)" },
            SelectedIndex = string.Equals(settings.YtDlpBranch, "nightly", StringComparison.OrdinalIgnoreCase) ? 1 : 0,
            Margin = new Thickness(0, 0, 0, 10)
        };
        AutomationProperties.SetName(_ytBranchCombo, loc["OptYtDlpBranch"]);
        _generalPanel.Children.Add(new Label { Content = loc["OptYtDlpBranch"], Target = _ytBranchCombo });
        _generalPanel.Children.Add(_ytBranchCombo);

        _autoYtCheck = new CheckBox { Content = loc["SettingsAutoYtCheck"], IsChecked = settings.AutoUpdateYouTubeComponents, Margin = new Thickness(0, 4, 0, 6) };
        _saveHistCheck = new CheckBox { Content = loc["SettingsSaveHistoryCheck"], IsChecked = settings.SaveDownloadHistory, Margin = new Thickness(0, 4, 0, 6) };
        _generalPanel.Children.Add(_autoYtCheck);
        _generalPanel.Children.Add(_saveHistCheck);

        // 2. Downloads
        _downloadsPanel = new StackPanel { Visibility = Visibility.Collapsed };
        var folderRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var browseFolderBtn = new Button { Content = loc["BtnBrowse"], Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(browseFolderBtn, Dock.Right);
        _folderBox = new TextBox { Text = settings.DownloadFolder };
        AutomationProperties.SetName(_folderBox, loc["SettingsDownloadFolderLabel"]);
        browseFolderBtn.Click += (_, _) =>
        {
            var dlg = new OpenFolderDialog { Title = loc["SettingsDownloadFolderLabel"] };
            if (dlg.ShowDialog(this) == true) _folderBox.Text = dlg.FolderName;
        };
        folderRow.Children.Add(browseFolderBtn);
        folderRow.Children.Add(_folderBox);
        _downloadsPanel.Children.Add(new Label { Content = loc["SettingsDownloadFolderLabel"], Target = _folderBox });
        _downloadsPanel.Children.Add(folderRow);

        _concCombo = new ComboBox { ItemsSource = new[] { 1, 2, 3, 4, 5 }, SelectedItem = Math.Clamp(settings.MaxConcurrentDownloads, 1, 5), Margin = new Thickness(0, 0, 0, 10) };
        AutomationProperties.SetName(_concCombo, loc["SettingsMaxConcurrentLabel"]);
        _downloadsPanel.Children.Add(new Label { Content = loc["SettingsMaxConcurrentLabel"], Target = _concCombo });
        _downloadsPanel.Children.Add(_concCombo);

        _resumeCheck = new CheckBox { Content = loc["OptResumeIncomplete"], IsChecked = settings.ResumeIncompleteDownloads, Margin = new Thickness(0, 4, 0, 10) };
        _downloadsPanel.Children.Add(_resumeCheck);

        _timeoutCombo = new ComboBox
        {
            ItemsSource = new[] { "2 min (~5,000 items)", "5 min (~10,000 items)", "10 min (~20,000 items)", "15 min (~30,000 items)" },
            SelectedIndex = Array.IndexOf(new[] { 2, 5, 10, 15 }, settings.ExtractionTimeoutMinutes) is int tIdx and >= 0 ? tIdx : 0,
            Margin = new Thickness(0, 0, 0, 10)
        };
        AutomationProperties.SetName(_timeoutCombo, loc["OptExtractionTimeout"]);
        _downloadsPanel.Children.Add(new Label { Content = loc["OptExtractionTimeout"], Target = _timeoutCombo });
        _downloadsPanel.Children.Add(_timeoutCombo);

        var cookiesRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var browseCookiesBtn = new Button { Content = loc["BtnBrowse"], Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(browseCookiesBtn, Dock.Right);
        _cookiesBox = new TextBox { Text = settings.CookiesFilePath };
        AutomationProperties.SetName(_cookiesBox, loc["SettingsCookiesLabel"]);
        browseCookiesBtn.Click += (_, _) =>
        {
            var dlg = new OpenFileDialog { Filter = "Cookies (*.txt)|*.txt|All files (*.*)|*.*" };
            if (dlg.ShowDialog(this) == true) _cookiesBox.Text = dlg.FileName;
        };
        cookiesRow.Children.Add(browseCookiesBtn);
        cookiesRow.Children.Add(_cookiesBox);
        _downloadsPanel.Children.Add(new Label { Content = loc["SettingsCookiesLabel"], Target = _cookiesBox });
        _downloadsPanel.Children.Add(cookiesRow);

        // 3. Player
        _playerPanel = new StackPanel { Visibility = Visibility.Collapsed };
        _bestQualCheck = new CheckBox { Content = loc["OptPlayerBestQuality"], IsChecked = settings.PlayerBestQuality, Margin = new Thickness(0, 4, 0, 10) };
        _showVideoCheck = new CheckBox { Content = loc["OptPlayerShowVideo"], IsChecked = settings.PlayerShowVideoOnPlay, Margin = new Thickness(0, 4, 0, 12) };
        _playerPanel.Children.Add(_bestQualCheck);
        _playerPanel.Children.Add(_showVideoCheck);

        _rewindCombo = new ComboBox { ItemsSource = SupportedFormatOptions.SeekSteps, SelectedItem = SupportedFormatOptions.SeekSteps.FirstOrDefault(s => s.Seconds == settings.PlayerRewindSeconds) ?? SupportedFormatOptions.SeekSteps[2], Margin = new Thickness(0, 0, 0, 10) };
        AutomationProperties.SetName(_rewindCombo, loc["QuickRewindStep"]);
        _playerPanel.Children.Add(new Label { Content = loc["QuickRewindStep"], Target = _rewindCombo });
        _playerPanel.Children.Add(_rewindCombo);

        _forwardCombo = new ComboBox { ItemsSource = SupportedFormatOptions.SeekSteps, SelectedItem = SupportedFormatOptions.SeekSteps.FirstOrDefault(s => s.Seconds == settings.PlayerForwardSeconds) ?? SupportedFormatOptions.SeekSteps[2], Margin = new Thickness(0, 0, 0, 10) };
        AutomationProperties.SetName(_forwardCombo, loc["QuickForwardStep"]);
        _playerPanel.Children.Add(new Label { Content = loc["QuickForwardStep"], Target = _forwardCombo });
        _playerPanel.Children.Add(_forwardCombo);

        // 4. Sound
        _soundPanel = new StackPanel { Visibility = Visibility.Collapsed };
        _sndStartup = new CheckBox { Content = loc["OptSoundStartup"], IsChecked = settings.SoundStartup, Margin = new Thickness(0, 4, 0, 6) };
        _sndWait = new CheckBox { Content = loc["OptSoundWaiting"], IsChecked = settings.SoundWaiting, Margin = new Thickness(0, 4, 0, 6) };
        _sndNew = new CheckBox { Content = loc["OptSoundNewDownload"], IsChecked = settings.SoundNewDownload, Margin = new Thickness(0, 4, 0, 6) };
        _sndDone = new CheckBox { Content = loc["OptSoundComplete"], IsChecked = settings.SoundDownloadComplete, Margin = new Thickness(0, 4, 0, 6) };
        _sndErr = new CheckBox { Content = loc["OptSoundError"], IsChecked = settings.SoundDownloadError, Margin = new Thickness(0, 4, 0, 10) };
        _srAnnounce = new CheckBox { Content = loc["OptScreenReaderMessages"], IsChecked = settings.ScreenReaderAnnouncements, Margin = new Thickness(0, 4, 0, 12) };
        _soundPanel.Children.Add(_sndStartup);
        _soundPanel.Children.Add(_sndWait);
        _soundPanel.Children.Add(_sndNew);
        _soundPanel.Children.Add(_sndDone);
        _soundPanel.Children.Add(_sndErr);
        _soundPanel.Children.Add(_srAnnounce);

        var previewRow = new DockPanel();
        var playSampleBtn = new Button { Content = loc["PlayerPlay"], Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(playSampleBtn, Dock.Right);
        _sndPreviewCombo = new ComboBox
        {
            ItemsSource = new[]
            {
                loc["OptSoundStartup"],
                loc["OptSoundWaiting"],
                loc["OptSoundNewDownload"],
                loc["OptSoundComplete"],
                loc["OptSoundError"]
            },
            SelectedIndex = 0
        };
        AutomationProperties.SetName(_sndPreviewCombo, loc["OptSoundPreview"]);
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
        _soundPanel.Children.Add(new Label { Content = loc["OptSoundPreview"], Target = _sndPreviewCombo });
        _soundPanel.Children.Add(previewRow);

        rightHost.Children.Add(_generalPanel);
        rightHost.Children.Add(_downloadsPanel);
        rightHost.Children.Add(_playerPanel);
        rightHost.Children.Add(_soundPanel);
        rightScroll.Content = rightHost;
        Grid.SetColumn(rightScroll, 1);
        Grid.SetRow(rightScroll, 0);

        _catList.SelectionChanged += (_, _) =>
        {
            _generalPanel.Visibility = _catList.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
            _downloadsPanel.Visibility = _catList.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
            _playerPanel.Visibility = _catList.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
            _soundPanel.Visibility = _catList.SelectedIndex == 3 ? Visibility.Visible : Visibility.Collapsed;
        };

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var okBtn = new Button { Content = loc["BtnOk"], IsDefault = true, MinWidth = 95 };
        var cancelBtn = new Button { Content = loc["BtnCancel"], IsCancel = true, MinWidth = 95, Margin = new Thickness(8, 0, 0, 0) };
        okBtn.Click += (_, _) => { ApplyToSettings(); DialogResult = true; };
        btns.Children.Add(okBtn);
        btns.Children.Add(cancelBtn);
        Grid.SetColumnSpan(btns, 2);
        Grid.SetRow(btns, 1);

        root.Children.Add(_catList);
        root.Children.Add(rightScroll);
        root.Children.Add(btns);
        Content = root;

        Loaded += (_, _) => { _catList.SelectedIndex = 0; _catList.Focus(); };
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
        int[] intervals = [0, 30, 45, 60, 180, 360];
        _settings.UpdateCheckIntervalMinutes = intervals[Math.Clamp(_updateIntCombo.SelectedIndex, 0, intervals.Length - 1)];
        _settings.AutoCheckUpdates = _settings.UpdateCheckIntervalMinutes > 0;
        _settings.YtDlpBranch = _ytBranchCombo.SelectedIndex == 1 ? "nightly" : "stable";
        _settings.AutoUpdateYouTubeComponents = _autoYtCheck.IsChecked == true;
        _settings.SaveDownloadHistory = _saveHistCheck.IsChecked == true;

        if (!string.IsNullOrWhiteSpace(_folderBox.Text))
            _settings.DownloadFolder = _folderBox.Text.Trim();
        if (_concCombo.SelectedItem is int mc)
            _settings.MaxConcurrentDownloads = Math.Clamp(mc, 1, 5);
        _settings.ResumeIncompleteDownloads = _resumeCheck.IsChecked == true;
        int[] timeouts = [2, 5, 10, 15];
        _settings.ExtractionTimeoutMinutes = timeouts[Math.Clamp(_timeoutCombo.SelectedIndex, 0, timeouts.Length - 1)];
        _settings.CookiesFilePath = _cookiesBox.Text.Trim();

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
    }
}
