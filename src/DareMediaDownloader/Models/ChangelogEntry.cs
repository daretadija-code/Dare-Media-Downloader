namespace DareMediaDownloader.Models;

public sealed class ChangelogEntry
{
    public string Version { get; set; } = string.Empty;
    public string TagName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public DateTime? PublishedAtUtc { get; set; }
    public string ReleaseUrl { get; set; } = string.Empty;
    public bool IsLatest { get; set; }

    public string PublishedDateDisplay =>
        PublishedAtUtc.HasValue
            ? PublishedAtUtc.Value.ToLocalTime().ToString("dd.MM.yyyy.")
            : "-";

    public string ListHeader => IsLatest
        ? $"{Title} ({PublishedDateDisplay}) ★"
        : $"{Title} ({PublishedDateDisplay})";

    public string AccessibleSummary =>
        $"{Title}. Datum objave: {PublishedDateDisplay}. {(IsLatest ? "Najnovija verzija." : string.Empty)}";
}
