using DareMediaDownloader.Models;
using DareMediaDownloader.Services;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace DareMediaDownloader.Views;

/// <summary>
/// TCA-style accessible Comment Viewer with expandable TreeView, Ctrl+T speak comment, full detail box, and accessible HTML export.
/// </summary>
public sealed class CommentsViewerWindow : Window
{
    private readonly TreeView _tree;
    private readonly TextBox _detailsBox;
    private readonly string _videoTitle;
    private readonly IReadOnlyList<VideoCommentItem> _comments;
    private readonly LocalizationService _loc;
    private readonly AccessibilityAnnouncer _announcer;

    public CommentsViewerWindow(string videoTitle, IReadOnlyList<VideoCommentItem> comments, LocalizationService loc, AccessibilityAnnouncer announcer)
    {
        _videoTitle = videoTitle;
        _comments = comments;
        _loc = loc;
        _announcer = announcer;

        Title = $"{loc["CommentsViewerTitle"]} — {videoTitle}";
        Width = 760;
        Height = 580;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        AutomationProperties.SetName(this, Title);

        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.2, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _tree = new TreeView { Margin = new Thickness(0, 4, 0, 10) };
        AutomationProperties.SetName(_tree, loc["CommentsListLabel"]);
        foreach (var c in comments)
        {
            var node = new TreeViewItem { Header = c.TreeLabel, Tag = c };
            foreach (var r in c.Replies)
                node.Items.Add(new TreeViewItem { Header = r.TreeLabel, Tag = r });
            _tree.Items.Add(node);
        }
        _tree.SelectedItemChanged += (_, _) =>
        {
            if (_tree.SelectedItem is TreeViewItem tvi && tvi.Tag is VideoCommentItem item)
                _detailsBox.Text = item.FullDetails;
        };

        var lbl1 = new Label { Content = $"{loc["CommentsListLabel"]} ({comments.Count})", Target = _tree };
        Grid.SetRow(lbl1, 0);
        Grid.SetRow(_tree, 1);

        _detailsBox = new TextBox
        {
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 4, 0, 12)
        };
        AutomationProperties.SetName(_detailsBox, loc["CommentsDetailsLabel"]);
        var lbl2 = new Label { Content = loc["CommentsDetailsLabel"], Target = _detailsBox };
        Grid.SetRow(lbl2, 2);
        Grid.SetRow(_detailsBox, 3);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var saveBtn = new Button { Content = loc["BtnSaveCommentsHtml"], MinWidth = 140 };
        saveBtn.Click += (_, _) => SaveHtml();
        var closeBtn = new Button { Content = loc["BtnClose"], IsCancel = true, MinWidth = 100, Margin = new Thickness(8, 0, 0, 0) };
        btns.Children.Add(saveBtn);
        btns.Children.Add(closeBtn);
        Grid.SetRow(btns, 4);

        grid.Children.Add(lbl1);
        grid.Children.Add(_tree);
        grid.Children.Add(lbl2);
        grid.Children.Add(_detailsBox);
        grid.Children.Add(btns);
        Content = grid;

        PreviewKeyDown += OnPreviewKeyDown;
        Loaded += (_, _) => _tree.Focus();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.T)
        {
            if (_tree.SelectedItem is TreeViewItem tvi && tvi.Tag is VideoCommentItem item)
                _announcer.Announce(item.FullDetails, force: true);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Alt && e.SystemKey == Key.L) { _tree.Focus(); e.Handled = true; }
        else if (Keyboard.Modifiers == ModifierKeys.Alt && e.SystemKey == Key.D) { _detailsBox.Focus(); e.Handled = true; }
        else if (Keyboard.Modifiers == ModifierKeys.Alt && e.SystemKey == Key.G) { SaveHtml(); e.Handled = true; }
    }

    private void SaveHtml()
    {
        var dlg = new SaveFileDialog
        {
            Title = _loc["BtnSaveCommentsHtml"],
            Filter = "HTML file (*.html)|*.html",
            FileName = $"comments_{DateTime.Now:yyyyMMdd_HHmmss}.html"
        };
        if (dlg.ShowDialog(this) == true)
        {
            YtDlpService.ExportCommentsToAccessibleHtml(_videoTitle, _comments, dlg.FileName);
            _announcer.Announce($"Saved HTML: {dlg.FileName}", force: true);
        }
    }
}
