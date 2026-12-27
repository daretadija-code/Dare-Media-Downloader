using DareMediaDownloader.Models;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DareMediaDownloader.Services;

/// <summary>
/// Loads version history / What's New strictly showing release changes only
/// (excluding author biography, privacy policy, download links, and SHA-256 blocks).
/// </summary>
public sealed partial class ChangelogService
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
        var bundled = GetBundledFallback();

        try
        {
            using var resp = await Http.GetAsync(ReleasesApiUrl, ct);
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync(ct);
            var remote = ParseReleasesJson(json);

            if (remote.Count > 0)
            {
                var merged = MergeBundledAndRemote(bundled, remote);
                _database.SaveCachedChangelogJson(JsonSerializer.Serialize(merged));
                return (merged, false, $"Loaded release history ({merged.Count}).");
            }
        }
        catch
        {
            // Fallback to cached or bundled entries
        }

        var cached = LoadCached();
        if (cached.Count > 0)
        {
            var merged = MergeBundledAndRemote(bundled, cached);
            return (merged, true, $"Cached release history ({merged.Count}).");
        }

        return (bundled, true, $"Built-in release history ({bundled.Count}).");
    }

    public List<ChangelogEntry> LoadCached()
    {
        try
        {
            var json = _database.LoadCachedChangelogJson();
            if (string.IsNullOrWhiteSpace(json)) return [];
            var list = JsonSerializer.Deserialize<List<ChangelogEntry>>(json) ?? [];
            foreach (var e in list)
                e.Body = SanitizeReleaseNotesBody(e.Body);
            return list;
        }
        catch
        {
            return [];
        }
    }

    public static List<ChangelogEntry> MergeBundledAndRemote(
        IReadOnlyList<ChangelogEntry> bundled,
        IReadOnlyList<ChangelogEntry> remote)
    {
        var byVersion = new Dictionary<string, ChangelogEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var b in bundled)
        {
            byVersion[b.Version] = new ChangelogEntry
            {
                Version = b.Version,
                TagName = b.TagName,
                Title = b.Title,
                Body = SanitizeReleaseNotesBody(b.Body),
                PublishedAtUtc = b.PublishedAtUtc,
                ReleaseUrl = b.ReleaseUrl
            };
        }

        foreach (var r in remote)
        {
            var cleanBody = SanitizeReleaseNotesBody(r.Body);
            if (string.IsNullOrWhiteSpace(cleanBody)) continue;

            // Keep bundled current/known versions if they have richer sanitized notes, otherwise accept remote
            if (!byVersion.ContainsKey(r.Version))
            {
                byVersion[r.Version] = new ChangelogEntry
                {
                    Version = r.Version,
                    TagName = r.TagName,
                    Title = r.Title,
                    Body = cleanBody,
                    PublishedAtUtc = r.PublishedAtUtc,
                    ReleaseUrl = r.ReleaseUrl
                };
            }
        }

        var ordered = byVersion.Values
            .OrderByDescending(e => e.Version, Comparer<string>.Create(UpdateCheckService.CompareVersions))
            .ToList();

        for (int i = 0; i < ordered.Count; i++)
            ordered[i].IsLatest = (i == 0);

        return ordered;
    }

    /// <summary>
    /// Strips author biography/contact, privacy policy, download links, and SHA-256 blocks so the
    /// What's New tab shows EXCLUSIVELY version changes.
    /// </summary>
    public static string SanitizeReleaseNotesBody(string? rawBody)
    {
        if (string.IsNullOrWhiteSpace(rawBody)) return string.Empty;

        var lines = rawBody.Replace("\r\n", "\n").Split('\n');
        var sb = new StringBuilder();
        bool skipSection = false;
        bool inCodeBlock = false;

        foreach (var rawLine in lines)
        {
            var trimmed = rawLine.Trim();

            if (trimmed.StartsWith("```"))
            {
                inCodeBlock = !inCodeBlock;
                if (skipSection) continue;
                continue;
            }
            if (inCodeBlock && skipSection) continue;

            // Detect markdown headings for excluded sections
            if (trimmed.StartsWith('#'))
            {
                var heading = trimmed.TrimStart('#').Trim().ToLowerInvariant();
                if (heading.Contains("preuzimanje") ||
                    heading.Contains("download") ||
                    heading.Contains("direktni link") ||
                    heading.Contains("sha-256") ||
                    heading.Contains("checksum") ||
                    heading.Contains("kontrolni zbir") ||
                    heading.Contains("o autoru") ||
                    heading.Contains("about the author") ||
                    heading.Contains("biografij") ||
                    heading.Contains("politika privatnosti") ||
                    heading.Contains("privacy policy"))
                {
                    skipSection = true;
                    continue;
                }

                // A new valid changelog heading resumes output
                skipSection = false;
                if (heading.StartsWith("dare media downloader"))
                    continue;
            }

            if (skipSection) continue;

            // Skip individual metadata / link / author / privacy lines
            var lower = trimmed.ToLowerInvariant();
            if (trimmed == "---" || trimmed == "***") continue;
            if (lower.StartsWith("**autor") || lower.StartsWith("**author") ||
                lower.StartsWith("autor:") || lower.StartsWith("author:") ||
                lower.StartsWith("**licenca") || lower.StartsWith("**license") ||
                lower.StartsWith("**verzija") || lower.StartsWith("**version") ||
                lower.StartsWith("**minimalna verzija") || lower.StartsWith("**podrazumevani jezik") ||
                lower.Contains("dare.tadija@gmail.com") ||
                lower.Contains("t.me/dare988") ||
                lower.Contains("/releases/download/") ||
                lower.Contains("/releases/tag/") ||
                lower.Contains("politika privatnosti") ||
                lower.Contains("privacy policy") ||
                lower.Contains("nije profesionalni programer") ||
                lower.Contains("not a professional programmer"))
            {
                continue;
            }

            if (ShaLineRegex().IsMatch(trimmed)) continue;

            // Strip any remaining inline markdown links pointing to downloads
            var cleanedLine = MarkdownLinkRegex().Replace(rawLine, m =>
            {
                var url = m.Groups[2].Value;
                if (url.Contains("/releases/", StringComparison.OrdinalIgnoreCase) ||
                    url.Contains("t.me/", StringComparison.OrdinalIgnoreCase))
                    return string.Empty;
                return m.Groups[1].Value;
            }).TrimEnd();

            if (string.IsNullOrWhiteSpace(cleanedLine) && sb.Length == 0) continue;
            sb.AppendLine(cleanedLine);
        }

        var result = MultipleBlankLinesRegex().Replace(sb.ToString(), "\n\n").Trim();
        return result;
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

            var sanitized = SanitizeReleaseNotesBody(body);

            list.Add(new ChangelogEntry
            {
                Version = UpdateCheckService.NormalizeVersion(tag),
                TagName = tag,
                Title = string.IsNullOrWhiteSpace(name) ? $"Dare Media Downloader {tag}" : name,
                Body = string.IsNullOrWhiteSpace(sanitized) ? "No additional release notes." : sanitized,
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
            Version = "5.0",
            TagName = "v5.0",
            Title = "Dare Media Downloader 5.0",
            PublishedAtUtc = new DateTime(2026, 12, 27, 18, 0, 0, DateTimeKind.Utc),
            ReleaseUrl = $"{UpdateCheckService.RepositoryHtmlUrl}/releases/tag/v5.0",
            IsLatest = true,
            Body = """
                What's New in 5.0:
                • Automatic URL Source Detection & Multi-Engine Architecture: pasting a link automatically recognizes the source and selects the right download engine.
                • Existing YouTube System Preserved: YouTube downloads, Shorts, Clips, Playlists, Channels, progressive playback, and yt-dlp auto-recovery remain untouched and reliable.
                • Expanded Multi-Site Support with Dedicated Mechanisms:
                  - Multi-Site Extractor Engine (yt-dlp site profiles) for SoundCloud, Vimeo, Dailymotion, TikTok, Instagram, Facebook, X (Twitter), Twitch, Reddit, Bandcamp, Mixcloud, Rumble, Odysee, Bilibili, VK, OK.ru, Internet Archive, BBC, TED, ARTE, RTS/RTV, and 1000+ public sites.
                  - Direct HTTP Media Downloader Engine for direct audio/video URLs (.mp3, .m4a, .flac, .wav, .ogg, .opus, .mp4, .mkv, .webm, .mov, .avi) with Range resume and optional FFmpeg conversion.
                  - FFmpeg HLS/DASH Stream Engine for public .m3u8 and .mpd stream manifests.
                  - Native Podcast & RSS Feed Engine that parses RSS/Atom feeds, previews episodes, and downloads selected or all episodes directly.
                  - Honest DRM Detection: clearly informs users when a URL belongs to a DRM-protected platform (Netflix, Spotify, Disney+, Max, Prime Video, Apple TV+, etc.) instead of failing cryptically.
                • Pre-Download Content Preview: inspect and review found media title, author, source, engine, duration, file size, format summary, and collection/podcast items before starting a download.
                • Rebuilt What's New Tab: strictly shows version changes for 5.0 and previous versions with search and Copy Current / Copy All buttons (no author bio, privacy policy, or download links).
                • Reorganized About Tab: author details, biography, contact, license, privacy notice, and accessibility information moved cleanly into About.
                • Full parity across Windows (Setup EXE + Portable ZIP) and Android (APK + AAB) with updated 20-language translations and NVDA / TalkBack accessibility.
                """
        },
        new ChangelogEntry
        {
            Version = "4.6",
            TagName = "v4.6",
            Title = "Dare Media Downloader 4.6",
            PublishedAtUtc = new DateTime(2026, 12, 26, 15, 30, 0, DateTimeKind.Utc),
            ReleaseUrl = $"{UpdateCheckService.RepositoryHtmlUrl}/releases/tag/v4.6",
            IsLatest = false,
            Body = """
                What's New in 4.6:
                • Fixed Windows built-in player playback: MediaElement stays active in the visual tree, resolves direct progressive HTTP YouTube streams via android_vr/tv/web_embedded clients, and falls back to buffered local audio if direct streaming fails.
                • Upgraded Windows context menus (Applications key, Shift+F10, Enter, Right-Click) on Search, Downloads, and Favorites with full NVDA keyboard navigation.
                • Upgraded Android Search & Favorites with an inline TalkBack-accessible context menu directly below the selected item.
                • Upgraded Android YouTube stream resolution and search result limit selector (10–500).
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
                What's New in 4.5:
                • Reorganized Settings into accessible tabs (General, Downloads, Player, Sound & Accessibility, Updates, What's New, Backup & Data, About & Help) with full NVDA & TalkBack support.
                • Upgraded Updates section with version checks, yt-dlp updates, diagnostics copy, and jump to What's New.
                • Added search filter, Copy Selected Version, and Copy Complete Text buttons in What's New.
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
                What's New in 4.4:
                • Reorganized main window into 4 fast, screen-reader-first tabs (URL Alt+1, Search Alt+2, Downloads Alt+3, Favorites Alt+4) with persistent built-in Player (F1–F12).
                • Fixed Windows NVDA/keyboard menu navigation and preserved list focus during active downloads.
                • Added YouTube Shorts, Clips, Channel search, Format Viewer, Info viewer, Comments Viewer with HTML export, FFmpeg Audio Track Extractor, YouTube Live Chat Reader, Share submenu with QR Code, Output Name Composition, Quick Settings, Sound Feedback cues, Custom Video Lists, and Database Backup/Restore.
                • Fixed Android Back-button navigation during playback.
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
                What's New in 4.3:
                • Expanded multilingual support to 20 complete languages with English as default on first launch.
                • Full translation coverage across all tabs, menus, settings, player, downloads, format pickers, updates, and dialogs.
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
                What's New in 4.2:
                • Cascading context menu with keyboard shortcuts for Play and Audio/Video downloads.
                • 10 functional audio formats (4 native + 6 FFmpeg-converted) and 10 functional video formats (4 native + 6 FFmpeg-converted) verified with FFmpeg/FFprobe.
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
                What's New in 4.1:
                • Built-in audio and video player with 50% default volume and SQLite persistence.
                • Automatic safe yt-dlp self-healing update with SHA-256 verification and backup/rollback.
                • Favorites tab, improved concurrent download controls, and NVDA/JAWS/Narrator accessibility.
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
                What's New in 4.0:
                • Official Windows Setup EXE alongside Portable ZIP.
                • 10 languages, GitHub Updates tab, What's New history, Statistics, and accessible License dialog (I Agree / Alt+A).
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
                Initial public release:
                • Search and download YouTube videos, playlists, and SoundCloud audio.
                • Accessible context menus and full NVDA/JAWS support.
                """
        }
    ];

    [GeneratedRegex(@"^[0-9a-fA-F]{64}\s+\S+", RegexOptions.Compiled)]
    private static partial Regex ShaLineRegex();

    [GeneratedRegex(@"\[([^\]]+)\]\(([^)]+)\)", RegexOptions.Compiled)]
    private static partial Regex MarkdownLinkRegex();

    [GeneratedRegex(@"\n{3,}", RegexOptions.Compiled)]
    private static partial Regex MultipleBlankLinesRegex();
}
