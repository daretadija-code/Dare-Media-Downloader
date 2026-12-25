namespace DareMediaDownloader.Models;

public sealed class FavoriteItem
{
    public long Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string Source { get; set; } = "YouTube";
    public string DurationDisplay { get; set; } = "-";
    public string ContentType { get; set; } = "Video / Audio";
    public bool IsPlaylist { get; set; }
    public DateTime AddedAt { get; set; } = DateTime.Now;

    public string AddedAtDisplay => AddedAt.ToString("dd.MM.yyyy HH:mm");

    public string DetailsSummary
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(Author))
                parts.Add(Author);
            if (!string.IsNullOrWhiteSpace(DurationDisplay) && DurationDisplay != "-")
                parts.Add(DurationDisplay);
            parts.Add(ContentType);
            parts.Add(Source);
            return string.Join(" • ", parts);
        }
    }

    public string AccessibleSummary =>
        $"{Title}. {(string.IsNullOrWhiteSpace(Author) ? "" : $"Izvođač: {Author}. ")}Trajanje: {DurationDisplay}. {ContentType}. Izvor: {Source}. Dodato: {AddedAtDisplay}.";
}
