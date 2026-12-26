using DareMediaDownloader.Models;
using DareMediaDownloader.Services;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DareMediaDownloader.Views;

/// <summary>
/// TCA-style Quick Settings dialog (Format, Audio Quality, Output Name Composition, Rewind & Forward steps).
/// </summary>
public sealed class QuickSettingsWindow : Window
{
    private readonly ComboBox _formatCombo;
    private readonly ComboBox _qualityCombo;
    private readonly ComboBox _namingCombo;
    private readonly ComboBox _rewindCombo;
    private readonly ComboBox _forwardCombo;

    public UnifiedFormatOption SelectedFormat => _formatCombo.SelectedItem as UnifiedFormatOption ?? SupportedFormatOptions.UnifiedFormats[0];
    public string SelectedAudioBitrate => _qualityCombo.SelectedItem as string ?? "192";
    public OutputNameComposition SelectedNaming => (OutputNameComposition)Math.Max(0, _namingCombo.SelectedIndex);
    public int SelectedRewindSeconds => (_rewindCombo.SelectedItem as SeekStepOption)?.Seconds ?? 10;
    public int SelectedForwardSeconds => (_forwardCombo.SelectedItem as SeekStepOption)?.Seconds ?? 10;

    public QuickSettingsWindow(AppSettings settings, LocalizationService loc)
    {
        Title = loc["QuickSettingsTitle"];
        Width = 480;
        Height = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        AutomationProperties.SetName(this, loc["QuickSettingsTitle"]);

        var stack = new StackPanel { Margin = new Thickness(18) };

        _formatCombo = new ComboBox { ItemsSource = SupportedFormatOptions.UnifiedFormats, SelectedItem = SupportedFormatOptions.FindUnifiedFormat(settings.SelectedFormatId), Margin = new Thickness(0, 0, 0, 10) };
        AutomationProperties.SetName(_formatCombo, loc["TcaSelectFormat"]);
        stack.Children.Add(new Label { Content = loc["TcaSelectFormat"], Target = _formatCombo });
        stack.Children.Add(_formatCombo);

        _qualityCombo = new ComboBox { ItemsSource = SupportedFormatOptions.AudioBitrates, SelectedItem = SupportedFormatOptions.AudioBitrates.Contains(settings.DefaultAudioQuality) ? settings.DefaultAudioQuality : "192", Margin = new Thickness(0, 0, 0, 10) };
        AutomationProperties.SetName(_qualityCombo, loc["TcaSelectAudioQuality"]);
        stack.Children.Add(new Label { Content = loc["TcaSelectAudioQuality"], Target = _qualityCombo });
        stack.Children.Add(_qualityCombo);

        _namingCombo = new ComboBox
        {
            ItemsSource = new[]
            {
                loc["NamingNoNumbering"],
                loc["NamingNoNumberingSubfolder"],
                loc["NamingNumbered"],
                loc["NamingNumberedSubfolder"]
            },
            SelectedIndex = (int)settings.OutputNameComposition,
            Margin = new Thickness(0, 0, 0, 10)
        };
        AutomationProperties.SetName(_namingCombo, loc["TcaOutputNameLabel"]);
        stack.Children.Add(new Label { Content = loc["TcaOutputNameLabel"], Target = _namingCombo });
        stack.Children.Add(_namingCombo);

        _rewindCombo = new ComboBox { ItemsSource = SupportedFormatOptions.SeekSteps, SelectedItem = SupportedFormatOptions.SeekSteps.FirstOrDefault(s => s.Seconds == settings.PlayerRewindSeconds) ?? SupportedFormatOptions.SeekSteps[2], Margin = new Thickness(0, 0, 0, 10) };
        AutomationProperties.SetName(_rewindCombo, loc["QuickRewindStep"]);
        stack.Children.Add(new Label { Content = loc["QuickRewindStep"], Target = _rewindCombo });
        stack.Children.Add(_rewindCombo);

        _forwardCombo = new ComboBox { ItemsSource = SupportedFormatOptions.SeekSteps, SelectedItem = SupportedFormatOptions.SeekSteps.FirstOrDefault(s => s.Seconds == settings.PlayerForwardSeconds) ?? SupportedFormatOptions.SeekSteps[2], Margin = new Thickness(0, 0, 0, 14) };
        AutomationProperties.SetName(_forwardCombo, loc["QuickForwardStep"]);
        stack.Children.Add(new Label { Content = loc["QuickForwardStep"], Target = _forwardCombo });
        stack.Children.Add(_forwardCombo);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var okBtn = new Button { Content = loc["BtnOk"], IsDefault = true, MinWidth = 90 };
        var cancelBtn = new Button { Content = loc["BtnClose"], IsCancel = true, MinWidth = 90, Margin = new Thickness(8, 0, 0, 0) };
        okBtn.Click += (_, _) => DialogResult = true;
        btns.Children.Add(okBtn);
        btns.Children.Add(cancelBtn);
        stack.Children.Add(btns);

        Content = stack;
        Loaded += (_, _) => _formatCombo.Focus();
    }
}
