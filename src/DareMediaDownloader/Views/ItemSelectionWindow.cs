using DareMediaDownloader.Models;
using DareMediaDownloader.Services;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace DareMediaDownloader.Views;

/// <summary>
/// TCA-style "Choose videos to download" / "Multiple search/favorites download" dialog.
/// Supports Space (check/uncheck), Ctrl+P/Ctrl+R (play), Ctrl+D (download), Ctrl+I (position), Ctrl+F (go to position).
/// </summary>
public sealed class ItemSelectionWindow : Window
{
    private readonly ListBox _listBox;
    private readonly TextBox _subfolderBox;
    private readonly List<MediaSearchResult> _items;
    private readonly LocalizationService _loc;
    private readonly AccessibilityAnnouncer _announcer;
    private readonly Action<MediaSearchResult>? _onPlayItem;
    private readonly Action<MediaSearchResult>? _onDownloadSingle;

    public List<MediaSearchResult> SelectedItems => _items.Where(i => i.IsSelected).ToList();
    public string SubfolderName => _subfolderBox.Text.Trim();

    public ItemSelectionWindow(
        string title,
        IEnumerable<MediaSearchResult> items,
        string defaultSubfolder,
        LocalizationService loc,
        AccessibilityAnnouncer announcer,
        Action<MediaSearchResult>? onPlayItem = null,
        Action<MediaSearchResult>? onDownloadSingle = null)
    {
        Title = title;
        Width = 720;
        Height = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        AutomationProperties.SetName(this, title);

        _items = items.ToList();
        _loc = loc;
        _announcer = announcer;
        _onPlayItem = onPlayItem;
        _onDownloadSingle = onDownloadSingle;

        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _listBox = new ListBox
        {
            ItemsSource = _items,
            Margin = new Thickness(0, 4, 0, 10)
        };
        AutomationProperties.SetName(_listBox, loc["SelectVideosListLabel"]);

        var dt = new DataTemplate(typeof(MediaSearchResult));
        var spFactory = new FrameworkElementFactory(typeof(StackPanel));
        spFactory.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        var cbFactory = new FrameworkElementFactory(typeof(CheckBox));
        cbFactory.SetBinding(CheckBox.IsCheckedProperty, new System.Windows.Data.Binding(nameof(MediaSearchResult.IsSelected)));
        cbFactory.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 8, 0));
        cbFactory.SetValue(UIElement.FocusableProperty, false);
        var tbFactory = new FrameworkElementFactory(typeof(TextBlock));
        tbFactory.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(MediaSearchResult.AccessibleSummary)));
        spFactory.AppendChild(cbFactory);
        spFactory.AppendChild(tbFactory);
        dt.VisualTree = spFactory;
        _listBox.ItemTemplate = dt;
        _listBox.PreviewKeyDown += ListBox_PreviewKeyDown;

        var lblList = new Label { Content = loc["SelectVideosListLabel"], Target = _listBox };
        Grid.SetRow(lblList, 0);
        Grid.SetRow(_listBox, 1);

        _subfolderBox = new TextBox { Text = defaultSubfolder ?? string.Empty, Margin = new Thickness(0, 4, 0, 12) };
        AutomationProperties.SetName(_subfolderBox, loc["MultiDownloadFolderLabel"]);
        var lblSub = new Label { Content = loc["MultiDownloadFolderLabel"], Target = _subfolderBox };
        Grid.SetRow(lblSub, 2);
        Grid.SetRow(_subfolderBox, 3);

        var btnBar = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var selAllBtn = new Button { Content = loc["BtnSelectAll"], Margin = new Thickness(0, 0, 8, 0) };
        selAllBtn.Click += (_, _) => { foreach (var i in _items) i.IsSelected = true; _announcer.Announce($"{_items.Count} selected", force: true); };

        var deselBtn = new Button { Content = loc["BtnClearSelection"], Margin = new Thickness(0, 0, 8, 0) };
        deselBtn.Click += (_, _) => { foreach (var i in _items) i.IsSelected = false; _announcer.Announce("Selection cleared", force: true); };

        var dlBtn = new Button { Content = loc["BtnDownloadSelected"], IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        dlBtn.Click += (_, _) =>
        {
            if (SelectedItems.Count == 0)
            {
                MessageBox.Show(this, loc["SelectAtLeastOneVideo"], Title, MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            DialogResult = true;
        };

        var closeBtn = new Button { Content = loc["BtnCancel"], IsCancel = true };

        btnBar.Children.Add(selAllBtn);
        btnBar.Children.Add(deselBtn);
        btnBar.Children.Add(dlBtn);
        btnBar.Children.Add(closeBtn);
        Grid.SetRow(btnBar, 4);

        grid.Children.Add(lblList);
        grid.Children.Add(_listBox);
        grid.Children.Add(lblSub);
        grid.Children.Add(_subfolderBox);
        grid.Children.Add(btnBar);
        Content = grid;

        Loaded += (_, _) =>
        {
            if (_items.Count > 0) _listBox.SelectedIndex = 0;
            _listBox.Focus();
        };
    }

    private void ListBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_listBox.SelectedItem is not MediaSearchResult item) return;

        if (e.Key == Key.Space)
        {
            item.IsSelected = !item.IsSelected;
            _announcer.Announce(item.IsSelected ? $"+ {item.Title}" : $"- {item.Title}", force: true);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && (e.Key == Key.P || e.Key == Key.R))
        {
            _onPlayItem?.Invoke(item);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.D)
        {
            _onDownloadSingle?.Invoke(item);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.I)
        {
            _announcer.Announce(string.Format(_loc["AnnouncePositionInList"], _listBox.SelectedIndex + 1, _items.Count), force: true);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F)
        {
            var idx = TextPromptWindow.ShowGoToPosition(this, _loc, _items.Count);
            if (idx.HasValue)
            {
                _listBox.SelectedIndex = idx.Value;
                _listBox.ScrollIntoView(_listBox.SelectedItem);
            }
            e.Handled = true;
        }
    }
}
