using DareMediaDownloader.Models;
using DareMediaDownloader.Services;
using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DareMediaDownloader.Views;

/// <summary>
/// TCA-style FFmpeg Audio Track Extractor tool: opens a local MP4/MKV file, probes all audio streams,
/// lets the user inspect/copy track info, and extracts the chosen track to MP3/M4A/FLAC/WAV/OGG/OPUS/Original.
/// </summary>
public sealed class AudioExtractorWindow : Window
{
    private readonly FfmpegConversionService _ffmpeg;
    private readonly LocalizationService _loc;
    private readonly AccessibilityAnnouncer _announcer;
    private readonly TextBox _fileBox;
    private readonly ListBox _tracksList;
    private readonly TextBlock _statusText;
    private string _currentFile = string.Empty;

    public AudioExtractorWindow(FfmpegConversionService ffmpeg, LocalizationService loc, AccessibilityAnnouncer announcer)
    {
        _ffmpeg = ffmpeg;
        _loc = loc;
        _announcer = announcer;

        Title = loc["AudioExtractorTitle"];
        Width = 640;
        Height = 460;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        AutomationProperties.SetName(this, Title);

        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var fileRow = new DockPanel { Margin = new Thickness(0, 4, 0, 10) };
        var openBtn = new Button { Content = loc["BtnOpenFile"], MinWidth = 100, Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(openBtn, Dock.Right);
        _fileBox = new TextBox { IsReadOnly = true };
        AutomationProperties.SetName(_fileBox, loc["AudioExtractorChooseFile"]);
        openBtn.Click += async (_, _) => await OpenFileAsync();
        fileRow.Children.Add(openBtn);
        fileRow.Children.Add(_fileBox);

        var lbl1 = new Label { Content = loc["AudioExtractorChooseFile"], Target = _fileBox };
        Grid.SetRow(lbl1, 0);
        Grid.SetRow(fileRow, 1);

        _tracksList = new ListBox { Margin = new Thickness(0, 4, 0, 10) };
        AutomationProperties.SetName(_tracksList, loc["AudioExtractorTrackList"]);
        var lbl2 = new Label { Content = loc["AudioExtractorTrackList"], Target = _tracksList };
        Grid.SetRow(lbl2, 2);
        Grid.SetRow(_tracksList, 3);

        _statusText = new TextBlock { Text = loc["AudioExtractorNoTracks"], Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap };
        Grid.SetRow(_statusText, 4);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var copyBtn = new Button { Content = loc["BtnCopyTrackInfo"], Margin = new Thickness(0, 0, 8, 0) };
        copyBtn.Click += (_, _) =>
        {
            if (_tracksList.SelectedItem is AudioTrackInfo t)
            {
                Clipboard.SetText(t.TechnicalInfo);
                _announcer.Announce(loc["StatusInfoCopied"], force: true);
            }
        };
        var extractBtn = new Button { Content = loc["BtnExtractTrack"], IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        extractBtn.Click += async (_, _) => await ExtractSelectedAsync();
        var closeBtn = new Button { Content = loc["BtnClose"], IsCancel = true };

        btns.Children.Add(copyBtn);
        btns.Children.Add(extractBtn);
        btns.Children.Add(closeBtn);
        Grid.SetRow(btns, 5);

        grid.Children.Add(lbl1);
        grid.Children.Add(fileRow);
        grid.Children.Add(lbl2);
        grid.Children.Add(_tracksList);
        grid.Children.Add(_statusText);
        grid.Children.Add(btns);
        Content = grid;

        Loaded += (_, _) => openBtn.Focus();
    }

    private async Task OpenFileAsync()
    {
        var dlg = new OpenFileDialog
        {
            Title = _loc["AudioExtractorChooseFile"],
            Filter = "Video / Media Files (*.mp4;*.mkv;*.mov;*.webm;*.avi)|*.mp4;*.mkv;*.mov;*.webm;*.avi|All Files (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) != true) return;

        _currentFile = dlg.FileName;
        _fileBox.Text = _currentFile;
        _statusText.Text = _loc["StatusLoading"];
        var tracks = await _ffmpeg.ProbeAudioTracksAsync(_currentFile);
        _tracksList.ItemsSource = tracks;
        if (tracks.Count > 0)
        {
            _tracksList.SelectedIndex = 0;
            _statusText.Text = $"{tracks.Count} audio track(s) found.";
            _tracksList.Focus();
        }
        else
        {
            _statusText.Text = _loc["AudioExtractorNoTracks"];
        }
        _announcer.Announce(_statusText.Text, force: true);
    }

    private async Task ExtractSelectedAsync()
    {
        if (string.IsNullOrWhiteSpace(_currentFile) || _tracksList.SelectedItem is not AudioTrackInfo track)
            return;

        var baseName = Path.GetFileNameWithoutExtension(_currentFile);
        var saveDlg = new SaveFileDialog
        {
            Title = _loc["BtnExtractTrack"],
            FileName = $"{baseName}_track{track.AudioOrderIndex + 1}.mp3",
            Filter = "MP3 (*.mp3)|*.mp3|M4A (*.m4a)|*.m4a|FLAC (*.flac)|*.flac|WAV (*.wav)|*.wav|OGG (*.ogg)|*.ogg|OPUS (*.opus)|*.opus"
        };
        if (saveDlg.ShowDialog(this) != true) return;

        _statusText.Text = _loc["AudioExtractorExtracting"];
        _announcer.Announce(_statusText.Text, force: true);

        var (ok, err) = await _ffmpeg.ExtractAudioTrackAsync(_currentFile, track.AudioOrderIndex, saveDlg.FileName);
        _statusText.Text = ok ? _loc["AudioExtractorDone"] : $"Error: {err}";
        _announcer.Announce(_statusText.Text, force: true);
    }
}
