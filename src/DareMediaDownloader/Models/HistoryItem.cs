namespace DareMediaDownloader.Models;

public sealed class HistoryItem
{
    public long Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string MediaKind { get; set; } = "Audio";
    public string Format { get; set; } = string.Empty;
    public string Quality { get; set; } = string.Empty;
    public string FileSize { get; set; } = "-";
    public string OutputPath { get; set; } = string.Empty;
    public string Status { get; set; } = "Završeno";
    public DateTime DownloadedAt { get; set; } = DateTime.Now;

    public string DownloadedAtDisplay => DownloadedAt.ToString("dd.MM.yyyy. HH:mm");

    public string AccessibleSummary =>
        $"{Title}. {MediaKind}, {Format.ToUpperInvariant()} {Quality}. Veličina: {FileSize}. Status: {Status}. Datum: {DownloadedAtDisplay}.";
}
