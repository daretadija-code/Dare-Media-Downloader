using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace DareMediaDownloader.Models;

public sealed class MediaSearchResult : INotifyPropertyChanged
{
    private bool _isSelected;

    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public string DurationDisplay { get; set; } = "-";
    public double? DurationSeconds { get; set; }
    public string ContentType { get; set; } = "Video";
    public bool IsPlaylist { get; set; }
    public bool IsChannel { get; set; }
    public bool IsLive { get; set; }
    public int? PlaylistItemCount { get; set; }
    public string ThumbnailUrl { get; set; } = string.Empty;
    public string Source { get; set; } = "YouTube";
    public string Url { get; set; } = string.Empty;
    public string FileSizeEstimate { get; set; } = string.Empty;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(AccessibleSummary));
            }
        }
    }

    public string TypePrefix => IsChannel ? "(Channel)" : (IsPlaylist ? "(Playlist)" : "(Video)");

    public string DetailsSummary
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(Author))
                parts.Add(Author);
            if (!string.IsNullOrWhiteSpace(DurationDisplay) && DurationDisplay != "-")
                parts.Add(DurationDisplay);
            if (IsPlaylist && PlaylistItemCount.HasValue && PlaylistItemCount.Value > 0)
                parts.Add($"~{PlaylistItemCount.Value} videos");
            parts.Add(ContentType);
            parts.Add(Source);
            return string.Join(" • ", parts);
        }
    }

    public string AccessibleSummary
    {
        get
        {
            var selectedText = IsSelected ? "[Selected] " : string.Empty;
            var authorText = string.IsNullOrWhiteSpace(Author) ? string.Empty : $" — {Author}";
            var durationText = IsChannel
                ? string.Empty
                : (IsPlaylist
                    ? (PlaylistItemCount.HasValue ? $" — ~{PlaylistItemCount.Value} videos" : string.Empty)
                    : (DurationDisplay == "-" ? string.Empty : $" — {DurationDisplay}"));
            return $"{selectedText}{TypePrefix} {Title}{authorText}{durationText}. {Source}.";
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
