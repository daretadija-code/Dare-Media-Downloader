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
            Version = "4.6",
            TagName = "v4.6",
            Title = "Dare Media Downloader 4.6",
            PublishedAtUtc = new DateTime(2026, 12, 26, 15, 30, 0, DateTimeKind.Utc),
            ReleaseUrl = $"{UpdateCheckService.RepositoryHtmlUrl}/releases/tag/v4.6",
            IsLatest = true,
            Body = """
                What's New in 4.6 (Player Fix, NVDA Context Menus & Android Inline Song Menu):
                • Fixed Windows built-in player playback: MediaElement now stays active in the visual tree (fixing silent Play bug), resolves direct progressive HTTP YouTube streams via android_vr/tv/web_embedded clients, and automatically falls back to buffered local audio if direct streaming fails.
                • Upgraded Windows context menus (Applications key, Shift+F10, Enter, Right-Click) on Search, Downloads, and Favorites with full NVDA keyboard navigation, Play, Regular Download, 10 Audio + 10 Video format submenus, Custom Format Viewer, Info/Comments, Favorites, and Share/QR.
                • Upgraded Android Search & Favorites with an inline TalkBack-accessible context menu directly below the selected song (Play, Quick Download, Audio/Video formats, Favorites, Share, Open on Web, Copy Link) without leaving the list.
                • Upgraded Android YouTube stream resolution & downloads with android_vr/tv/web_embedded client support and search result limit selector (10–500).
                • Preserved all v4.5 Dare World Radio–style tabbed settings, Windows & Android updates, What's New copy, and 20-language support.
                """
        },
        new ChangelogEntry
        {
            Version = "4.5",
            TagName = "v4.5",
            Title = "Dare Media Downloader 4.5",
            PublishedAtUtc = new DateTime(2026, 12, 26, 14, 0, 0, DateTimeKind.Utc),
            ReleaseUrl = $"{UpdateCheckService.RepositoryHtmlUrl}/releases/tag/v4.5",
            IsLatest = false,
            Body = """
                What's New in 4.5 (Dare World Radio–style organization — Windows & Android):
                • Reorganized Settings into clean, accessible tabs (General, Downloads, Player, Sound & Accessibility, Updates, What's New, Backup & Data, About & Help) with full NVDA & TalkBack support.
                • Upgraded Updates section to match Dare World Radio: check for new version, install/apply updates, update yt-dlp, copy version/diagnostics info, jump directly to What's New, and direct download links for BOTH Windows Setup EXE and Android APK.
                • Upgraded What's New section with search filter, Copy Current Version, and Copy Complete Text (All Versions) buttons for instant clipboard copy.
                • Kept all v4.4 media downloader, TCA workflow, Live Chat, Comments HTML export, FFmpeg Audio Extractor, QR Code/Share, and 20-language features intact.
                """
        },
        new ChangelogEntry
        {
            Version = "4.4",
            TagName = "v4.4",
            Title = "Dare Media Downloader 4.4",
            PublishedAtUtc = new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc),
            ReleaseUrl = $"{UpdateCheckService.RepositoryHtmlUrl}/releases/tag/v4.4",
            IsLatest = false,
            Body = """
                What's New in 4.4 (Complete TCA-MediaDownloader workflow & accessibility upgrade — Windows & Android):
                • Reorganized main window into 4 fast, screen-reader-first tabs (URL Alt+1, Search Alt+2, Downloads Alt+3, Favorites Alt+4) with persistent built-in Player & Controls (F1–F12) and full Tools & Menu bar.
                • Fixed Windows NVDA/keyboard menu navigation (ContextMenu focus now moves cleanly to the first enabled item so arrows and Enter always work).
                • Preserved keyboard & screen-reader focus during downloads (new downloads append cleanly without jumping to top of list).
                • Added YouTube Shorts, Clips, Channel search, Format Viewer (custom format ID), Video/Playlist/Channel Info viewer, Comments Viewer with accessible HTML export, FFmpeg Audio Track Extractor, YouTube Live Chat Reader, Share submenu (Twitter/X, Facebook, Telegram, WhatsApp, Mastodon, QR Code), Output Name Composition, Quick Settings, Options (General/Downloads/Player/Sound), Sound Feedback cues, Custom Video Lists in Favorites, and Database Backup/Restore.
                • Fixed Android Back-button navigation during playback and added matching TCA-4.4 tabs, tools, and TalkBack focus preservation.
                • Updated all 20 languages (English default).
                """
        },
        new ChangelogEntry
        {
            Version = "4.3",
            TagName = "v4.3",
            Title = "Dare Media Downloader 4.3",
            PublishedAtUtc = new DateTime(2026, 12, 25, 19, 30, 0, DateTimeKind.Utc),
            ReleaseUrl = $"{UpdateCheckService.RepositoryHtmlUrl}/releases/tag/v4.3",
            IsLatest = false,
            Body = """
                What's New in 4.3 (Windows & Android unified release):
                • Expanded multilingual support to 20 complete languages: English (default), Srpski (latinica), Српски (ћирилица), Hrvatski, Bosanski, Deutsch, Français, Español, Italiano, Русский, Português, Polski, Türkçe, Nederlands, Українська, Čeština, Română, Български, Ελληνικά, Magyar.
                • English is now the automatic default language on first launch on both Windows and Android.
                • Full translation coverage across all tabs, menus, submenus, settings, player, downloads, format pickers, updates, and dialogs (246 keys verified across all 20 languages).
                • Unified version 4.3 across Windows (Setup EXE + Portable ZIP) and Android (signed APK).
                """
        },
        new ChangelogEntry
        {
            Version = "4.2",
            TagName = "v4.2",
            Title = "Dare Media Downloader 4.2",
            PublishedAtUtc = new DateTime(2026, 12, 25, 17, 30, 0, DateTimeKind.Utc),
            ReleaseUrl = $"{UpdateCheckService.RepositoryHtmlUrl}/releases/tag/v4.2",
            IsLatest = false,
            Body = """
                Novo u verziji 4.2:
                • Novi kaskadni kontekstni meni (Aplikacioni taster, Shift+F10 ili desni klik miša) u svim listama sa jasnim prečicama: „Pusti“ (P) odmah pušta sadržaj u ugrađenom plejeru (jačina 50%), a „Preuzmi“ (R) otvara podmeni sa kategorijama „Audio preuzimanje“ (A) i „Video preuzimanje“ (V).
                • 10 funkcionalnih audio formata razdvojenih na Dostupne/izvorne (MP3, M4A, OPUS, AAC) i Konvertovane putem FFmpeg (FLAC, WAV, OGG, WMA, AIFF, AC3) sa brzim prečicama 1–0.
                • 10 funkcionalnih video formata razdvojenih na Dostupne/izvorne (MP4, MKV, WEBM, MOV) i Konvertovane putem FFmpeg (AVI, WMV, FLV, MPEG, TS, 3GP) sa brzim prečicama 1–0.
                • Potpuna automatska FFmpeg post-konverzija i verifikacija svih 10 audio i 10 video formata.
                • Zadržane sve funkcionalnosti iz verzije 4.1 (ugrađeni plejer sa 50% podrazumevanom jačinom, samooporavak YouTube komponente yt-dlp, Omiljeni sadržaji, 10 jezika i puna NVDA/JAWS pristupačnost).
                """
        },
        new ChangelogEntry
        {
            Version = "4.1",
            TagName = "v4.1",
            Title = "Dare Media Downloader 4.1",
            PublishedAtUtc = new DateTime(2026, 12, 25, 16, 30, 0, DateTimeKind.Utc),
            ReleaseUrl = $"{UpdateCheckService.RepositoryHtmlUrl}/releases/tag/v4.1",
            IsLatest = false,
            Body = """
                Novo u verziji 4.1:
                • Ugrađeni audio i video plejer (kartica 7. Plejer / Ctrl+P) sa podrazumevanom jačinom zvuka 50%, pamćenjem podešene jačine zvuka u bazi, premotavanjem (-10s/+10s), klizačem napretka, reprodukcijom lokalnih datoteka i direktnim strimovanjem iz pretrage, plejlista, omiljenih i istorije.
                • Automatsko ažuriranje i samooporavak YouTube komponente (yt-dlp): bezbedna atomska zamena uz SHA-256 proveru, test pokretanja (--version), automatski backup/rollback i automatsko prepoznavanje grešaka zastarele komponente uz automatski ponovni pokušaj.
                • Nova kartica „8. Omiljeni“ (Ctrl+8) za čuvanje, pretragu, reprodukciju i preuzimanje omiljenih sadržaja u lokalnoj SQLite bazi.
                • Potpuna podrška za miš i tastaturu: pouzdan kontekstni meni (Shift+F10, aplikacioni taster i desni klik miša) u svim listama, dvoklik za reprodukciju i brze prečice za plejer (Ctrl+Space, Ctrl+Up/Down, Ctrl+M).
                • Prikaz naziva videa i detalja sadržaja pre početka preuzimanja u pretrazi, plejlistama, Audio i Video kartici.
                • Unapređeno upravljanje istovremenim preuzimanjima sa prikazom broja aktivnih/u redu/završenih preuzimanja i opcijama Pauziraj sve, Nastavi sve i Pokušaj sve ponovo.
                • Potpuna NVDA, JAWS i Windows Narrator pristupačnost za sve nove funkcije i ažuriranih svih 10 jezika.
                """
        },
        new ChangelogEntry
        {
            Version = "4.0",
            TagName = "v4.0",
            Title = "Dare Media Downloader 4.0",
            PublishedAtUtc = new DateTime(2026, 12, 25, 14, 0, 0, DateTimeKind.Utc),
            ReleaseUrl = $"{UpdateCheckService.RepositoryHtmlUrl}/releases/tag/v4.0",
            IsLatest = false,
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
