using DareMediaDownloader.Models;
using DareMediaDownloader.Services;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace DareMediaDownloader.Views;

/// <summary>
/// TCA-style unified Info Viewer for Videos, Playlists, and Channels (with Videos + Playlists tabs, Copy, Download, Favorites, Comments).
/// </summary>
public sealed class MediaInfoWindow : Window
{
    public MediaInfoWindow(
        DetailedMediaInfo info,
        LocalizationService loc,
        AccessibilityAnnouncer announcer,
        Action<DetailedMediaInfo> onDownload,
        Action<DetailedMediaInfo> onToggleFavorite,
        Func<DetailedMediaInfo, Task>? onViewComments,
        Action<MediaSearchResult>? onPlaySubItem,
        Action<MediaSearchResult>? onDownloadSubItem,
        bool isAlreadyFavorite)
    {
        string windowTitle = info.ContentType switch
        {
            UrlContentType.YouTubeChannel => $"{loc["ChannelInfoTitle"]} — {info.Title}",
            UrlContentType.YouTubePlaylist => $"{loc["PlaylistInfoTitle"]} — {info.Title}",
            _ => $"{loc["VideoInfoTitle"]} — {info.Title}"
        };

        Title = windowTitle;
        Width = 760;
        Height = 600;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        AutomationProperties.SetName(this, windowTitle);

        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.2, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = info.Videos.Count > 0 || info.Playlists.Count > 0 ? new GridLength(1.3, GridUnitType.Star) : GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var sb = new StringBuilder();
        sb.AppendLine($"Title: {info.Title}");
        sb.AppendLine($"Direct link: {info.Url}");
        if (!string.IsNullOrWhiteSpace(info.Author)) sb.AppendLine($"Channel: {info.Author}");
        if (!string.IsNullOrWhiteSpace(info.ChannelUrl)) sb.AppendLine($"Channel link: {info.ChannelUrl}");
        if (!string.IsNullOrWhiteSpace(info.UploadDate) && info.UploadDate != "-") sb.AppendLine($"Upload date: {info.UploadDate}");
        if (!string.IsNullOrWhiteSpace(info.DurationDisplay) && info.DurationDisplay != "-") sb.AppendLine($"Duration: {info.DurationDisplay}");
        if (info.ViewCount > 0) sb.AppendLine($"Views: {info.ViewCount:N0}");
        if (info.LikeCount > 0) sb.AppendLine($"Likes: {info.LikeCount:N0}");
        if (info.CommentCount > 0) sb.AppendLine($"Comments: {info.CommentCount:N0}");
        if (info.SubscriberCount > 0) sb.AppendLine($"Subscribers: {info.SubscriberCount:N0}");
        if (info.Videos.Count > 0) sb.AppendLine($"Total videos: {info.Videos.Count}");
        if (!string.IsNullOrWhiteSpace(info.Category)) sb.AppendLine($"Category: {info.Category}");
        if (!string.IsNullOrWhiteSpace(info.Tags)) sb.AppendLine($"Tags: {info.Tags}");
        if (info.IsLive) sb.AppendLine("LIVE BROADCAST");
        sb.AppendLine();
        sb.AppendLine("Description:");
        sb.AppendLine(string.IsNullOrWhiteSpace(info.Description) ? "-" : info.Description);

        var infoBox = new TextBox
        {
            Text = sb.ToString(),
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 0, 0, 10)
        };
        AutomationProperties.SetName(infoBox, windowTitle);
        Grid.SetRow(infoBox, 0);
        grid.Children.Add(infoBox);

        if (info.Videos.Count > 0 || info.Playlists.Count > 0)
        {
            var tabs = new TabControl { Margin = new Thickness(0, 0, 0, 10) };

            var videosList = BuildSubItemList(info.Videos, loc, announcer, onPlaySubItem, onDownloadSubItem);
            tabs.Items.Add(new TabItem { Header = $"{loc["ChannelTabVideos"]} ({info.Videos.Count})", Content = videosList });

            if (info.ContentType == UrlContentType.YouTubeChannel || info.Playlists.Count > 0)
            {
                var plList = BuildSubItemList(info.Playlists, loc, announcer, onPlaySubItem, onDownloadSubItem);
                tabs.Items.Add(new TabItem { Header = $"{loc["ChannelTabPlaylists"]} ({info.Playlists.Count})", Content = plList });
            }

            Grid.SetRow(tabs, 1);
            grid.Children.Add(tabs);
        }

        var btnBar = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };

        var dlBtn = new Button { Content = loc["BtnDownload"], Margin = new Thickness(0, 0, 8, 6) };
        dlBtn.Click += (_, _) => onDownload(info);
        btnBar.Children.Add(dlBtn);

        var favBtn = new Button { Content = isAlreadyFavorite ? loc["CtxRemoveFromFavorites"] : loc["CtxAddToFavorites"], Margin = new Thickness(0, 0, 8, 6) };
        favBtn.Click += (_, _) =>
        {
            onToggleFavorite(info);
            isAlreadyFavorite = !isAlreadyFavorite;
            favBtn.Content = isAlreadyFavorite ? loc["CtxRemoveFromFavorites"] : loc["CtxAddToFavorites"];
        };
        btnBar.Children.Add(favBtn);

        if (onViewComments != null && info.ContentType is UrlContentType.YouTubeVideo or UrlContentType.YouTubeShort)
        {
            var cmtBtn = new Button { Content = loc["BtnViewOrSaveComments"], Margin = new Thickness(0, 0, 8, 6) };
            cmtBtn.Click += async (_, _) =>
            {
                cmtBtn.IsEnabled = false;
                try { await onViewComments(info); }
                finally { cmtBtn.IsEnabled = true; }
            };
            btnBar.Children.Add(cmtBtn);
        }

        var copyInfoBtn = new Button { Content = loc["BtnCopyInfo"], Margin = new Thickness(0, 0, 8, 6) };
        copyInfoBtn.Click += (_, _) => { Clipboard.SetText(sb.ToString()); announcer.Announce(loc["StatusInfoCopied"], force: true); };
        btnBar.Children.Add(copyInfoBtn);

        var copyLinkBtn = new Button { Content = loc["CtxCopyLink"], Margin = new Thickness(0, 0, 8, 6) };
        copyLinkBtn.Click += (_, _) => { Clipboard.SetText(info.Url); announcer.Announce(loc["StatusLinkCopied"], force: true); };
        btnBar.Children.Add(copyLinkBtn);

        if (!string.IsNullOrWhiteSpace(info.ChannelUrl))
        {
            var copyChBtn = new Button { Content = loc["BtnCopyChannelLink"], Margin = new Thickness(0, 0, 8, 6) };
            copyChBtn.Click += (_, _) => { Clipboard.SetText(info.ChannelUrl); announcer.Announce(loc["StatusLinkCopied"], force: true); };
            btnBar.Children.Add(copyChBtn);
        }

        var closeBtn = new Button { Content = loc["BtnClose"], IsCancel = true, Margin = new Thickness(0, 0, 0, 6) };
        btnBar.Children.Add(closeBtn);

        Grid.SetRow(btnBar, 2);
        grid.Children.Add(btnBar);
        Content = grid;

        Loaded += (_, _) => infoBox.Focus();
    }

    private ListBox BuildSubItemList(
        List<MediaSearchResult> items,
        LocalizationService loc,
        AccessibilityAnnouncer announcer,
        Action<MediaSearchResult>? onPlay,
        Action<MediaSearchResult>? onDownload)
    {
        var lb = new ListBox
        {
            ItemsSource = items,
            DisplayMemberPath = nameof(MediaSearchResult.AccessibleSummary)
        };
        lb.PreviewKeyDown += (_, e) =>
        {
            if (lb.SelectedItem is not MediaSearchResult item) return;
            if (Keyboard.Modifiers == ModifierKeys.Control && (e.Key == Key.P || e.Key == Key.R))
            {
                onPlay?.Invoke(item);
                e.Handled = true;
            }
            else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.D)
            {
                onDownload?.Invoke(item);
                e.Handled = true;
            }
            else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.I)
            {
                announcer.Announce(string.Format(loc["AnnouncePositionInList"], lb.SelectedIndex + 1, items.Count), force: true);
                e.Handled = true;
            }
            else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F)
            {
                var idx = TextPromptWindow.ShowGoToPosition(this, loc, items.Count);
                if (idx.HasValue) { lb.SelectedIndex = idx.Value; lb.ScrollIntoView(lb.SelectedItem); }
                e.Handled = true;
            }
        };
        return lb;
    }
}
