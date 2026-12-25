using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace DareMediaDownloader.Models;

public sealed class DownloadItem : INotifyPropertyChanged
{
    private string _title = string.Empty;
    private string _author = string.Empty;
    private DownloadStatus _status = DownloadStatus.Queued;
    private double _progressPercent;
    private string _speed = "-";
    private string _eta = "-";
    private string _fileSize = "-";
    private string _outputPath = string.Empty;
    private string _errorMessage = string.Empty;
    private DateTime? _completedAt;

    public Guid Id { get; init; } = Guid.NewGuid();
    public string Url { get; init; } = string.Empty;
    public string Source { get; init; } = "YouTube";
    public MediaDownloadKind Kind { get; init; }
    public string Format { get; init; } = "mp3";
    public string Quality { get; init; } = "192K";
    public string TargetDirectory { get; init; } = string.Empty;
    public bool IsPlaylist { get; init; }
    public DateTime CreatedAt { get; init; } = DateTime.Now;

    public string Title
    {
        get => _title;
        set { if (_title != value) { _title = value; OnPropertyChanged(); OnPropertyChanged(nameof(AccessibleSummary)); } }
    }

    public string Author
    {
        get => _author;
        set { if (_author != value) { _author = value; OnPropertyChanged(); OnPropertyChanged(nameof(AccessibleSummary)); } }
    }

    public DownloadStatus Status
    {
        get => _status;
        set
        {
            if (_status != value)
            {
                _status = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(StatusDisplay));
                OnPropertyChanged(nameof(CanPause));
                OnPropertyChanged(nameof(CanResume));
                OnPropertyChanged(nameof(CanCancel));
                OnPropertyChanged(nameof(CanRetry));
                OnPropertyChanged(nameof(AccessibleSummary));
            }
        }
    }

    public double ProgressPercent
    {
        get => _progressPercent;
        set
        {
            if (Math.Abs(_progressPercent - value) > 0.01)
            {
                _progressPercent = Math.Clamp(value, 0, 100);
                OnPropertyChanged();
                OnPropertyChanged(nameof(ProgressDisplay));
                OnPropertyChanged(nameof(AccessibleSummary));
            }
        }
    }

    public string Speed
    {
        get => _speed;
        set { if (_speed != value) { _speed = value; OnPropertyChanged(); OnPropertyChanged(nameof(AccessibleSummary)); } }
    }

    public string Eta
    {
        get => _eta;
        set { if (_eta != value) { _eta = value; OnPropertyChanged(); OnPropertyChanged(nameof(AccessibleSummary)); } }
    }

    public string FileSize
    {
        get => _fileSize;
        set { if (_fileSize != value) { _fileSize = value; OnPropertyChanged(); OnPropertyChanged(nameof(AccessibleSummary)); } }
    }

    public string OutputPath
    {
        get => _outputPath;
        set { if (_outputPath != value) { _outputPath = value; OnPropertyChanged(); OnPropertyChanged(nameof(AccessibleSummary)); } }
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        set { if (_errorMessage != value) { _errorMessage = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusDisplay)); OnPropertyChanged(nameof(AccessibleSummary)); } }
    }

    public DateTime? CompletedAt
    {
        get => _completedAt;
        set { if (_completedAt != value) { _completedAt = value; OnPropertyChanged(); } }
    }

    public string FormatSummary => Kind == MediaDownloadKind.Audio
        ? $"Audio ({Format.ToUpperInvariant()} {(Quality == "0" ? "Original" : Quality)})"
        : $"Video ({Format.ToUpperInvariant()} {Quality})";

    public string ProgressDisplay => $"{ProgressPercent:0.0}%";

    public string StatusDisplay => Status switch
    {
        DownloadStatus.Queued => "U redu čekanja",
        DownloadStatus.Downloading => "Preuzimanje",
        DownloadStatus.Converting => "Konvertovanje",
        DownloadStatus.Paused => "Pauzirano",
        DownloadStatus.Completed => "Završeno",
        DownloadStatus.Cancelled => "Otkazano",
        DownloadStatus.Failed => string.IsNullOrWhiteSpace(ErrorMessage) ? "Greška" : $"Greška: {ErrorMessage}",
        _ => Status.ToString()
    };

    public bool CanPause => Status is DownloadStatus.Downloading or DownloadStatus.Queued;
    public bool CanResume => Status is DownloadStatus.Paused;
    public bool CanCancel => Status is DownloadStatus.Downloading or DownloadStatus.Converting or DownloadStatus.Queued or DownloadStatus.Paused;
    public bool CanRetry => Status is DownloadStatus.Failed or DownloadStatus.Cancelled;

    public string AccessibleSummary =>
        $"{Title}. {FormatSummary}. Status: {StatusDisplay}. Napredak: {ProgressDisplay}. Brzina: {Speed}. Preostalo: {Eta}. Veličina: {FileSize}.";

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
