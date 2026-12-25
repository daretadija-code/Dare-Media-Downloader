using DareMediaDownloader.Models;
using System.Net.Http;
using System.Text.Json;

namespace DareMediaDownloader.Services;

/// <summary>
/// Loads version history / changelog directly from GitHub Releases (with SQLite cache and bundled fallback).
/// </summary>
public sealed class ChangelogService
{
    public const string ReleasesApiUrl =
        $"https://api.github.com/repos/{UpdateCheckService.GitHubOwner}/{UpdateCheckService.GitHubRepo}/releases?per_page=30";

    private static readonly HttpClient Http = CreateHttpClient();
    private readonly DatabaseService _database;

    public ChangelogService(DatabaseService database)
    {
        _database = database;
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Dare-Media-Downloader/{UpdateCheckService.CurrentAppVersion}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public async Task<(List<ChangelogEntry> Entries, bool FromCache, string StatusNote)> FetchChangelogAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await Http.GetAsync(ReleasesApiUrl, ct);
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync(ct);
            var entries = ParseReleasesJson(json);

            if (entries.Count > 0)
            {
                _database.SaveCachedChangelogJson(JsonSerializer.Serialize(entries));
                return (entries, false, $"Učitano sa GitHub Releases ({entries.Count}).");
            }
        }
        catch
        {
            // Fallback to cached or bundled entries
        }

        var cached = LoadCached();
        if (cached.Count > 0)
            return (cached, true, $"Prikazana keširana istorija verzija ({cached.Count}).");

        var bundled = GetBundledFallback();
        return (bundled, true, $"Prikazana ugrađena istorija verzija ({bundled.Count}).");
    }

    public List<ChangelogEntry> LoadCached()
    {
        try
        {
            var json = _database.LoadCachedChangelogJson();
            if (string.IsNullOrWhiteSpace(json)) return [];
            return JsonSerializer.Deserialize<List<ChangelogEntry>>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    public static List<ChangelogEntry> ParseReleasesJson(string json)
    {
        var list = new List<ChangelogEntry>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;

        bool first = true;
        foreach (var rel in doc.RootElement.EnumerateArray())
        {
            if (rel.TryGetProperty("draft", out var d) && d.ValueKind == JsonValueKind.True)
                continue;

            var tag = rel.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
            var name = rel.TryGetProperty("name", out var n) ? n.GetString() ?? tag : tag;
            var body = rel.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
            var htmlUrl = rel.TryGetProperty("html_url", out var u) ? u.GetString() ?? UpdateCheckService.RepositoryHtmlUrl : UpdateCheckService.RepositoryHtmlUrl;

            DateTime? pub = null;
            if (rel.TryGetProperty("published_at", out var p) && DateTime.TryParse(p.GetString(), out var dt))
                pub = dt;

            list.Add(new ChangelogEntry
            {
                Version = UpdateCheckService.NormalizeVersion(tag),
                TagName = tag,
                Title = string.IsNullOrWhiteSpace(name) ? $"Dare Media Downloader {tag}" : name,
                Body = string.IsNullOrWhiteSpace(body) ? "Nema dodatnog opisa izmena." : body.Trim(),
                PublishedAtUtc = pub,
                ReleaseUrl = htmlUrl,
                IsLatest = first
            });
            first = false;
        }

        return list;
    }

    public static List<ChangelogEntry> GetBundledFallback() =>
    [
        new ChangelogEntry
        {
            Version = "4.0",
            TagName = "v4.0",
            Title = "Dare Media Downloader 4.0",
            PublishedAtUtc = new DateTime(2026, 12, 25, 14, 0, 0, DateTimeKind.Utc),
            ReleaseUrl = $"{UpdateCheckService.RepositoryHtmlUrl}/releases/tag/v4.0",
            IsLatest = true,
            Body = """
                Novo u verziji 4.0:
                • Dodata zvanična Windows EXE instalacija (Dare Media Downloader 4.0 Setup.exe, Inno Setup) pored Portable ZIP verzije.
                • Potpuna višejezična podrška za 10 jezika (Srpski latinica, Српски ћирилица, English, Hrvatski, Bosanski, Deutsch, Français, Español, Italiano, Русский) sa automatskim pamćenjem jezika.
                • Nova kartica „Ažuriranja“ sa podrškom za bezbedno automatsko ažuriranje i instalacione i Portable verzije preko GitHub Releases.
                • Nova kartica „Šta je novo i izmenjeno“ povezana sa stvarnim GitHub izdanjima.
                • Unapređena kartica „Statistika“ sa razdvojenim brojem preuzimanja Setup EXE i Portable ZIP paketa i offline keširanjem.
                • Prozor licence (GNU GPL-3.0-only) sa pristupačnim dugmetom „I Agree“ i prečicom Alt+A (i u aplikaciji i u instalaciji).
                • Kompletna NVDA, JAWS i Windows Narrator pristupačnost za sve nove kartice i kontrole.
                """
        },
        new ChangelogEntry
        {
            Version = "3.0.3.1",
            TagName = "v3.0.3.1",
            Title = "Dare Media Downloader V3.0.3.1",
            PublishedAtUtc = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc),
            ReleaseUrl = $"{UpdateCheckService.RepositoryHtmlUrl}/releases/tag/v3.0.3.1",
            IsLatest = false,
            Body = """
                Prvo javno izdanje na GitHub-u:
                • 9 glavnih kartica (Početna, Pretraživanje, Audio, Video, Plejliste, Preuzimanja, Istorija, Podešavanja, Pomoć) + Statistika.
                • Direktna pretraga YouTube pesama, videa i celih plejlista + SoundCloud.
                • Kontekstualni meniji (Shift+F10 / aplikacioni taster) i puna NVDA/JAWS pristupačnost.
                • Portabilno .NET 10 x64 izdanje sa ugrađenim yt-dlp i FFmpeg.
                """
        }
    ];
}
