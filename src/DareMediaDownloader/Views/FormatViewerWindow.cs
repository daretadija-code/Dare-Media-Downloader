using DareMediaDownloader.Models;
using DareMediaDownloader.Services;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DareMediaDownloader.Views;

/// <summary>
/// TCA-style Format Viewer dialog: lists all yt-dlp formats for a video with technical metadata and lets the user download the chosen format ID.
/// </summary>
public sealed class FormatViewerWindow : Window
{
    private readonly ListBox _listBox;
    private readonly TextBox _detailsBox;
    public MediaFormatEntry? ChosenFormat { get; private set; }

    public FormatViewerWindow(string mediaTitle, IReadOnlyList<MediaFormatEntry> formats, LocalizationService loc)
    {
        Title = $"{loc["FormatViewerTitle"]} — {mediaTitle}";
        Width = 680;
        Height = 500;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        AutomationProperties.SetName(this, Title);

        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _listBox = new ListBox { ItemsSource = formats, Margin = new Thickness(0, 4, 0, 10) };
        AutomationProperties.SetName(_listBox, loc["FormatViewerListLabel"]);
        var lbl1 = new Label { Content = loc["FormatViewerListLabel"], Target = _listBox };
        Grid.SetRow(lbl1, 0);
        Grid.SetRow(_listBox, 1);

        _detailsBox = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 4, 0, 12) };
        AutomationProperties.SetName(_detailsBox, loc["FormatViewerInfoLabel"]);
        var lbl2 = new Label { Content = loc["FormatViewerInfoLabel"], Target = _detailsBox };
        Grid.SetRow(lbl2, 2);
        Grid.SetRow(_detailsBox, 3);

        _listBox.SelectionChanged += (_, _) =>
        {
            if (_listBox.SelectedItem is MediaFormatEntry f)
                _detailsBox.Text = $"Title: {mediaTitle}\n\n{f.TechnicalDetails}";
        };

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var dlBtn = new Button { Content = loc["BtnDownload"], IsDefault = true, MinWidth = 110 };
        var closeBtn = new Button { Content = loc["BtnClose"], IsCancel = true, MinWidth = 100, Margin = new Thickness(8, 0, 0, 0) };
        dlBtn.Click += (_, _) =>
        {
            if (_listBox.SelectedItem is MediaFormatEntry f)
            {
                ChosenFormat = f;
                DialogResult = true;
            }
        };
        btns.Children.Add(dlBtn);
        btns.Children.Add(closeBtn);
        Grid.SetRow(btns, 4);

        grid.Children.Add(lbl1);
        grid.Children.Add(_listBox);
        grid.Children.Add(lbl2);
        grid.Children.Add(_detailsBox);
        grid.Children.Add(btns);
        Content = grid;

        Loaded += (_, _) =>
        {
            if (formats.Count > 0) _listBox.SelectedIndex = 0;
            _listBox.Focus();
        };
    }
}
