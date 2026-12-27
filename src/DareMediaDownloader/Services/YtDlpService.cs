using DareMediaDownloader.Models;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DareMediaDownloader.Services;

public sealed partial class YtDlpService
{
    private readonly PortablePathService _paths;

    public YtDlpService(PortablePathService paths)
    {
        _paths = paths;
    }

    public string YtDlpPath => _paths.ResolveYtDlpPath();
    public string FfmpegDirectory => _paths.ResolveFfmpegDirectory();

    public bool IsYtDlpAvailable() => File.Exists(YtDlpPath);
    public bool IsFfmpegAvailable() => File.Exists(_paths.ResolveFfmpegPath());

    public async Task<string> GetVersionAsync(CancellationToken ct = default)
    {
        if (!IsYtDlpAvailable()) return "Nije pronađen yt-dlp.exe";

        var result = await RunCaptureAsync(["--version"], ct);
        return result.ExitCode == 0 ? result.StdOut.Trim() : $"Greška ({result.ExitCode})";
    }

    public async Task<(bool Success, string Output)> UpdateYtDlpAsync(string branch = "stable", CancellationToken ct = default)
    {
        if (!IsYtDlpAvailable())
            return (false, "yt-dlp.exe not found in tools folder.");

        var args = string.Equals(branch, "nightly", StringComparison.OrdinalIgnoreCase)
            ? new List<string> { "--update-to", "nightly" }
            : new List<string> { "-U" };
        var result = await RunCaptureAsync(args, ct);
        var combined = string.Join(Environment.NewLine, new[] { result.StdOut, result.StdErr }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return (result.ExitCode == 0, combined);
    }

    public static UrlContentType DetectUrlType(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return UrlContentType.Invalid;
        var url = input.Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return UrlContentType.Invalid;

        var host = uri.Host.ToLowerInvariant();
        bool isYt = host.Contains("youtube.com") || host.Contains("youtu.be") || host.Contains("music.youtube.com");
        if (!isYt) return UrlContentType.GenericMedia;

        var path = uri.AbsolutePath.ToLowerInvariant();
        var query = uri.Query.ToLowerInvariant();

        if (path.Contains("/shorts/")) return UrlContentType.YouTubeShort;
        if (path.Contains("/clip/")) return UrlContentType.YouTubeClip;
        if (path.StartsWith("/playlist") || (query.Contains("list=") && !path.StartsWith("/watch")))
            return UrlContentType.YouTubePlaylist;
        if (path.StartsWith("/@") || path.StartsWith("/channel/") || path.StartsWith("/c/") || path.StartsWith("/user/"))
            return UrlContentType.YouTubeChannel;
        if (path.StartsWith("/watch") || host.Contains("youtu.be") || path.StartsWith("/live/"))
            return UrlContentType.YouTubeVideo;

        return UrlContentType.GenericMedia;
    }

    public static string BuildYouTubeChannelSearchUrl(string query)
    {
        var encoded = Uri.EscapeDataString(query.Trim());
        return $"https://www.youtube.com/results?search_query={encoded}&sp=EgIQAg%253D%253D";
    }

    public async Task<List<string>> GetSupportedSitesAsync(CancellationToken ct = default)
    {
        if (!IsYtDlpAvailable()) return [];
        var res = await RunCaptureAsync(["--list-extractors"], ct);
        if (res.ExitCode != 0) return [];
        return res.StdOut
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .ToList();
    }

    public async Task<List<MediaFormatEntry>> GetAvailableFormatsAsync(string url, string? cookiesFile = null, CancellationToken ct = default)
    {
        var formats = new List<MediaFormatEntry>();
        if (string.IsNullOrWhiteSpace(url) || !IsYtDlpAvailable()) return formats;

        var args = new List<string> { "--dump-single-json", "--no-playlist", "--no-warnings", "--encoding", "utf-8" };
        AddCookiesArg(args, cookiesFile);
        args.Add(url.Trim());

        var res = await RunCaptureAsync(args, ct);
        if (string.IsNullOrWhiteSpace(res.StdOut)) return formats;

        try
        {
            using var doc = JsonDocument.Parse(res.StdOut);
            if (!doc.RootElement.TryGetProperty("formats", out var arr) || arr.ValueKind != JsonValueKind.Array)
                return formats;

            foreach (var f in arr.EnumerateArray())
            {
                var fid = GetString(f, "format_id") ?? "";
                if (string.IsNullOrWhiteSpace(fid)) continue;
                var ext = GetString(f, "ext") ?? "";
                var vcodec = GetString(f, "vcodec") ?? "none";
                var acodec = GetString(f, "acodec") ?? "none";
                var resolution = GetString(f, "resolution") ?? "";
                var note = GetString(f, "format_note") ?? "";
                double tbr = f.TryGetProperty("tbr", out var tbrP) && tbrP.ValueKind == JsonValueKind.Number ? tbrP.GetDouble() : 0;
                long size = 0;
                if (f.TryGetProperty("filesize", out var fs) && fs.ValueKind == JsonValueKind.Number) size = fs.GetInt64();
                else if (f.TryGetProperty("filesize_approx", out var fsa) && fsa.ValueKind == JsonValueKind.Number) size = fsa.GetInt64();

                bool audioOnly = vcodec == "none" && acodec != "none";
                bool videoOnly = vcodec != "none" && acodec == "none";

                formats.Add(new MediaFormatEntry
                {
                    FormatId = fid,
                    Extension = ext,
                    Resolution = resolution,
                    VideoCodec = vcodec,
                    AudioCodec = acodec,
                    BitrateDisplay = tbr > 0 ? $"{tbr:0} kbps" : "-",
                    FileSizeDisplay = size > 0 ? FormatBytes(size) : "-",
                    Note = note,
                    IsAudioOnly = audioOnly,
                    IsVideoOnly = videoOnly
                });
            }
        }
        catch { }

        return formats;
    }

    public async Task<DetailedMediaInfo?> GetDetailedInfoAsync(
        string url,
        string? cookiesFile = null,
        int timeoutMinutes = 2,
        CancellationToken ct = default,
        IReadOnlyList<string>? extraArgs = null)
    {
        if (string.IsNullOrWhiteSpace(url) || !IsYtDlpAvailable()) return null;

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        linked.CancelAfter(TimeSpan.FromMinutes(Math.Clamp(timeoutMinutes, 1, 30)));

        var detected = DetectUrlType(url);
        var args = new List<string> { "--dump-single-json", "--flat-playlist", "--no-warnings", "--ignore-errors", "--encoding", "utf-8" };
        if (extraArgs != null)
        {
            foreach (var a in extraArgs) args.Add(a);
        }
        AddCookiesArg(args, cookiesFile);
        args.Add(url.Trim());

        var res = await RunCaptureAsync(args, linked.Token);
        if (string.IsNullOrWhiteSpace(res.StdOut)) return null;

        try
        {
            using var doc = JsonDocument.Parse(res.StdOut);
            var root = doc.RootElement;

            var info = new DetailedMediaInfo
            {
                Title = GetString(root, "title") ?? GetString(root, "channel") ?? url,
                Url = GetString(root, "webpage_url") ?? url,
                Author = GetString(root, "uploader") ?? GetString(root, "channel") ?? "",
                ChannelUrl = GetString(root, "channel_url") ?? GetString(root, "uploader_url") ?? "",
                UploadDate = FormatUploadDate(GetString(root, "upload_date")),
                DurationDisplay = root.TryGetProperty("duration", out var dP) && dP.ValueKind == JsonValueKind.Number
                    ? FormatDuration(dP.GetDouble())
                    : "-",
                ViewCount = root.TryGetProperty("view_count", out var vc) && vc.ValueKind == JsonValueKind.Number ? vc.GetInt64() : 0,
                LikeCount = root.TryGetProperty("like_count", out var lc) && lc.ValueKind == JsonValueKind.Number ? lc.GetInt64() : 0,
                CommentCount = root.TryGetProperty("comment_count", out var cc) && cc.ValueKind == JsonValueKind.Number ? cc.GetInt64() : 0,
                SubscriberCount = root.TryGetProperty("channel_follower_count", out var sc) && sc.ValueKind == JsonValueKind.Number ? sc.GetInt64() : 0,
                Description = GetString(root, "description") ?? "",
                Category = root.TryGetProperty("categories", out var cats) && cats.ValueKind == JsonValueKind.Array
                    ? string.Join(", ", cats.EnumerateArray().Select(x => x.GetString()).Where(x => !string.IsNullOrWhiteSpace(x)))
                    : "",
                Tags = root.TryGetProperty("tags", out var tags) && tags.ValueKind == JsonValueKind.Array
                    ? string.Join(", ", tags.EnumerateArray().Take(20).Select(x => x.GetString()).Where(x => !string.IsNullOrWhiteSpace(x)))
                    : "",
                IsLive = root.TryGetProperty("is_live", out var il) && il.ValueKind == JsonValueKind.True,
                ContentType = detected
            };

            if (root.TryGetProperty("entries", out var entries) && entries.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in entries.EnumerateArray())
                {
                    var parsed = ParseJsonLines(entry.GetRawText(), false).FirstOrDefault();
                    if (parsed != null)
                    {
                        if (parsed.IsPlaylist) info.Playlists.Add(parsed);
                        else info.Videos.Add(parsed);
                    }
                }
            }

            return info;
        }
        catch
        {
            return null;
        }
    }

    public async Task<List<VideoCommentItem>> ExtractCommentsAsync(string url, string? cookiesFile = null, int maxComments = 200, CancellationToken ct = default)
    {
        var roots = new List<VideoCommentItem>();
        if (string.IsNullOrWhiteSpace(url) || !IsYtDlpAvailable()) return roots;

        var args = new List<string>
        {
            "--dump-single-json",
            "--skip-download",
            "--write-comments",
            "--extractor-args", $"youtube:max_comments={maxComments},all,100,20",
            "--no-playlist",
            "--no-warnings",
            "--encoding", "utf-8"
        };
        AddCookiesArg(args, cookiesFile);
        args.Add(url.Trim());

        var res = await RunCaptureAsync(args, ct);
        if (string.IsNullOrWhiteSpace(res.StdOut)) return roots;

        try
        {
            using var doc = JsonDocument.Parse(res.StdOut);
            if (!doc.RootElement.TryGetProperty("comments", out var arr) || arr.ValueKind != JsonValueKind.Array)
                return roots;

            var map = new Dictionary<string, VideoCommentItem>(StringComparer.Ordinal);
            var all = new List<VideoCommentItem>();
            foreach (var c in arr.EnumerateArray())
            {
                var item = new VideoCommentItem
                {
                    Id = GetString(c, "id") ?? Guid.NewGuid().ToString("N"),
                    ParentId = GetString(c, "parent") ?? "root",
                    Author = GetString(c, "author") ?? "Anonymous",
                    Text = GetString(c, "text") ?? "",
                    TimestampText = GetString(c, "_time_text") ?? "",
                    LikeCount = c.TryGetProperty("like_count", out var lc) && lc.ValueKind == JsonValueKind.Number ? lc.GetInt64() : 0
                };
                map[item.Id] = item;
                all.Add(item);
            }

            foreach (var item in all)
            {
                if (!string.Equals(item.ParentId, "root", StringComparison.OrdinalIgnoreCase) &&
                    map.TryGetValue(item.ParentId, out var parent))
                {
                    parent.Replies.Add(item);
                }
                else
                {
                    roots.Add(item);
                }
            }
        }
        catch { }

        return roots;
    }

    public static void ExportCommentsToAccessibleHtml(string videoTitle, IReadOnlyList<VideoCommentItem> comments, string filePath)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang=\"en\"><head><meta charset=\"utf-8\">");
        sb.AppendLine($"<title>{System.Net.WebUtility.HtmlEncode(videoTitle)} - Comments</title>");
        sb.AppendLine("<style>body{font-family:Segoe UI,Arial,sans-serif;max-width:900px;margin:24px auto;line-height:1.5;color:#111}h2{margin-top:24px;border-bottom:1px solid #ddd}h3{margin-left:24px;color:#333}.reply{margin-left:24px;padding-left:12px;border-left:3px solid #cbd5e1}</style>");
        sb.AppendLine("</head><body>");
        sb.AppendLine($"<h1>{System.Net.WebUtility.HtmlEncode(videoTitle)}</h1>");
        sb.AppendLine($"<p>Total main comments: {comments.Count}</p>");

        foreach (var c in comments)
        {
            sb.AppendLine($"<h2>{System.Net.WebUtility.HtmlEncode(c.Author)} ({System.Net.WebUtility.HtmlEncode(c.TimestampText)} — {c.LikeCount} likes)</h2>");
            sb.AppendLine($"<p>{System.Net.WebUtility.HtmlEncode(c.Text).Replace("\n", "<br>")}</p>");
            foreach (var r in c.Replies)
            {
                sb.AppendLine("<div class=\"reply\">");
                sb.AppendLine($"<h3>Reply by {System.Net.WebUtility.HtmlEncode(r.Author)} ({System.Net.WebUtility.HtmlEncode(r.TimestampText)} — {r.LikeCount} likes)</h3>");
                sb.AppendLine($"<p>{System.Net.WebUtility.HtmlEncode(r.Text).Replace("\n", "<br>")}</p>");
                sb.AppendLine("</div>");
            }
        }

        sb.AppendLine("</body></html>");
        File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
    }

    private static string FormatUploadDate(string? yyyymmdd)
    {
        if (string.IsNullOrWhiteSpace(yyyymmdd) || yyyymmdd.Length != 8) return yyyymmdd ?? "-";
        return $"{yyyymmdd[6..8]}.{yyyymmdd[4..6]}.{yyyymmdd[0..4]}";
    }

    /// <summary>
    /// Resolves a direct playable stream URL (MP4/M4A preferred for native Windows MediaElement playback).
    /// Supports qualityTier: "best", "high", "medium", "low".
    /// </summary>
    public async Task<(string? StreamUrl, string ErrorMessage)> ResolvePlayableStreamUrlAsync(
        string mediaUrl,
        bool audioOnly = false,
        string? cookiesFile = null,
        string qualityTier = "best",
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(mediaUrl) || !IsYtDlpAvailable())
            return (null, "yt-dlp.exe not found in tools folder.");

        // Progressive HTTP(S) formats only (exclude m3u8/HLS so WPF MediaElement plays natively on Windows 11)
        const string noHls = "[protocol^=http][protocol!=m3u8][protocol!=m3u8_native]";
        string formatExpr = qualityTier.ToLowerInvariant() switch
        {
            "low" => audioOnly
                ? $"worstaudio[ext=m4a]{noHls}/worstaudio{noHls}/worst{noHls}/worst"
                : $"best[height<=360][ext=mp4][vcodec!=none][acodec!=none]{noHls}/best[ext=mp4][vcodec!=none][acodec!=none]{noHls}/bestaudio[ext=m4a]{noHls}/best",
            "medium" => audioOnly
                ? $"bestaudio[abr<=128][ext=m4a]{noHls}/bestaudio[ext=m4a]{noHls}/bestaudio{noHls}/best"
                : $"best[height<=480][ext=mp4][vcodec!=none][acodec!=none]{noHls}/best[height<=720][ext=mp4][vcodec!=none][acodec!=none]{noHls}/best[ext=mp4][vcodec!=none][acodec!=none]{noHls}/best",
            _ => audioOnly
                ? $"bestaudio[ext=m4a]{noHls}/bestaudio[ext=mp3]{noHls}/best[ext=mp4][vcodec!=none][acodec!=none]{noHls}/bestaudio/best"
                : $"best[ext=mp4][vcodec!=none][acodec!=none]{noHls}/best[vcodec!=none][acodec!=none]{noHls}/bestaudio[ext=m4a]{noHls}/best"
        };

        var trimmed = mediaUrl.Trim();
        bool isYt = trimmed.Contains("youtube.com", StringComparison.OrdinalIgnoreCase) ||
                    trimmed.Contains("youtu.be", StringComparison.OrdinalIgnoreCase);

        // First attempt: use android_vr,tv,web_embedded clients on YouTube (bypasses bot-check & returns direct progressive MP4/M4A)
        var attempts = new List<string?>();
        if (isYt && string.IsNullOrWhiteSpace(cookiesFile))
            attempts.Add("youtube:player_client=android_vr,tv,web_embedded");
        attempts.Add(null);

        string lastErr = string.Empty;
        foreach (var extractorArgs in attempts)
        {
            var args = new List<string>
            {
                "-f", formatExpr,
                "-g",
                "--no-playlist",
                "--no-warnings",
                "--encoding", "utf-8"
            };
            if (!string.IsNullOrWhiteSpace(extractorArgs))
            {
                args.Add("--extractor-args");
                args.Add(extractorArgs);
            }
            AddCookiesArg(args, cookiesFile);
            args.Add(trimmed);

            var res = await RunCaptureAsync(args, ct);
            var firstUrl = res.StdOut
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .FirstOrDefault(l => l.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                                     l.StartsWith("https://", StringComparison.OrdinalIgnoreCase));

            if (res.ExitCode == 0 && !string.IsNullOrWhiteSpace(firstUrl))
                return (firstUrl, string.Empty);

            lastErr = res.StdErr
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .LastOrDefault(l => l.Contains("ERROR", StringComparison.OrdinalIgnoreCase))
                ?? res.StdErr.Trim();
        }

        return (null, string.IsNullOrWhiteSpace(lastErr) ? "Unable to resolve playable stream URL." : lastErr);
    }

    /// <summary>
    /// Fallback local-buffer playback helper: downloads a fast M4A/MP3 audio file to temp cache when direct streaming fails.
    /// </summary>
    public async Task<(string? LocalPath, string ErrorMessage)> DownloadPlayableTempAudioAsync(
        string mediaUrl,
        string? cookiesFile = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(mediaUrl) || !IsYtDlpAvailable())
            return (null, "yt-dlp.exe not found.");

        var cacheDir = Path.Combine(Path.GetTempPath(), "DareMediaDownloader_PlayCache");
        Directory.CreateDirectory(cacheDir);
        var baseId = $"play_{Guid.NewGuid():N}";
        var outTemplate = Path.Combine(cacheDir, $"{baseId}.%(ext)s");

        var trimmed = mediaUrl.Trim();
        bool isYt = trimmed.Contains("youtube.com", StringComparison.OrdinalIgnoreCase) ||
                    trimmed.Contains("youtu.be", StringComparison.OrdinalIgnoreCase);

        var args = new List<string>
        {
            "-f", "bestaudio[ext=m4a]/bestaudio/best",
            "--no-playlist",
            "--no-warnings",
            "--encoding", "utf-8",
            "-o", outTemplate
        };
        if (isYt && string.IsNullOrWhiteSpace(cookiesFile))
        {
            args.Add("--extractor-args");
            args.Add("youtube:player_client=android_vr,tv,web_embedded");
        }
        if (Directory.Exists(FfmpegDirectory))
        {
            args.Add("--ffmpeg-location");
            args.Add(FfmpegDirectory);
        }
        AddCookiesArg(args, cookiesFile);
        args.Add(trimmed);

        var res = await RunCaptureAsync(args, ct);
        var file = Directory.GetFiles(cacheDir, $"{baseId}.*").FirstOrDefault();
        if (res.ExitCode == 0 && !string.IsNullOrWhiteSpace(file) && File.Exists(file))
            return (file, string.Empty);

        return (null, string.IsNullOrWhiteSpace(res.StdErr) ? $"Playback buffer error ({res.ExitCode})" : res.StdErr.Trim());
    }

    public async Task<List<MediaSearchResult>> SearchAsync(
        string query,
        SearchScope scope,
        int maxResults = 15,
        string? cookiesFile = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query))
            return [];

        if (!IsYtDlpAvailable())
            throw new FileNotFoundException("yt-dlp.exe nije pronađen u folderu tools.", YtDlpPath);

        query = query.Trim();

        // Direct URL inspection if the user entered a link in the search bar
        if (Uri.TryCreate(query, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            var inspected = await InspectUrlAsync(query, cookiesFile, ct);
            return inspected != null ? [inspected] : [];
        }

        maxResults = Math.Clamp(maxResults, 5, 500);

        if (scope == SearchScope.YouTubeVideosOnly)
        {
            return await ExecuteSearchQueryAsync($"ytsearch{maxResults}:{query}", false, cookiesFile, ct);
        }

        if (scope == SearchScope.YouTubePlaylistsOnly)
        {
            var plUrl = BuildYouTubePlaylistSearchUrl(query);
            return await ExecutePlaylistSearchAsync(plUrl, maxResults, cookiesFile, ct);
        }

        if (scope == SearchScope.YouTubeChannelsOnly)
        {
            var chUrl = BuildYouTubeChannelSearchUrl(query);
            var chItems = await ExecutePlaylistSearchAsync(chUrl, maxResults, cookiesFile, ct);
            foreach (var c in chItems)
            {
                c.IsChannel = true;
                c.IsPlaylist = false;
                c.ContentType = "Channel";
                c.DurationDisplay = "-";
            }
            return chItems;
        }

        if (scope == SearchScope.SoundCloud)
        {
            return await ExecuteSearchQueryAsync($"scsearch{maxResults}:{query}", false, cookiesFile, ct);
        }

        // Default: YouTube Videos AND Playlists in parallel!
        var videoCount = Math.Max(5, (int)Math.Ceiling(maxResults * 0.7));
        var playlistCount = Math.Max(3, maxResults - videoCount);

        var videoTask = ExecuteSearchQueryAsync($"ytsearch{videoCount}:{query}", false, cookiesFile, ct);
        var playlistTask = ExecutePlaylistSearchAsync(BuildYouTubePlaylistSearchUrl(query), playlistCount, cookiesFile, ct);

        await Task.WhenAll(videoTask, playlistTask);

        var merged = new List<MediaSearchResult>();
        var videos = videoTask.Result;
        var playlists = playlistTask.Result;

        // Interleave playlists prominently so the user can find full playlists right alongside songs
        int vi = 0, pi = 0;
        while (vi < videos.Count || pi < playlists.Count)
        {
            for (int k = 0; k < 3 && vi < videos.Count; k++)
                merged.Add(videos[vi++]);
            if (pi < playlists.Count)
                merged.Add(playlists[pi++]);
        }

        return merged;
    }

    public static string BuildYouTubePlaylistSearchUrl(string query)
    {
        // sp=EgIQAw%3D%3D filters YouTube search specifically to Playlists
        var encoded = Uri.EscapeDataString(query.Trim());
        return $"https://www.youtube.com/results?search_query={encoded}&sp=EgIQAw%253D%253D";
    }

    private async Task<List<MediaSearchResult>> ExecuteSearchQueryAsync(
        string searchSpec,
        bool forcePlaylistFlag,
        string? cookiesFile,
        CancellationToken ct)
    {
        var args = new List<string>
        {
            "--flat-playlist",
            "--dump-json",
            "--no-warnings",
            "--ignore-errors",
            "--encoding", "utf-8"
        };
        AddCookiesArg(args, cookiesFile);
        args.Add(searchSpec);

        var res = await RunCaptureAsync(args, ct);
        return ParseJsonLines(res.StdOut, forcePlaylistFlag);
    }

    private async Task<List<MediaSearchResult>> ExecutePlaylistSearchAsync(
        string playlistSearchUrl,
        int maxPlaylists,
        string? cookiesFile,
        CancellationToken ct)
    {
        var args = new List<string>
        {
            "--flat-playlist",
            "--dump-json",
            "--playlist-end", maxPlaylists.ToString(CultureInfo.InvariantCulture),
            "--no-warnings",
            "--ignore-errors",
            "--encoding", "utf-8"
        };
        AddCookiesArg(args, cookiesFile);
        args.Add(playlistSearchUrl);

        var res = await RunCaptureAsync(args, ct);
        return ParseJsonLines(res.StdOut, forcePlaylistFlag: true);
    }

    public async Task<MediaSearchResult?> InspectUrlAsync(string url, string? cookiesFile = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(url) || !IsYtDlpAvailable()) return null;

        var args = new List<string>
        {
            "--dump-single-json",
            "--flat-playlist",
            "--no-warnings",
            "--encoding", "utf-8"
        };
        AddCookiesArg(args, cookiesFile);
        args.Add(url.Trim());

        var res = await RunCaptureAsync(args, ct);
        if (string.IsNullOrWhiteSpace(res.StdOut)) return null;

        var items = ParseJsonLines(res.StdOut, forcePlaylistFlag: false);
        return items.FirstOrDefault();
    }

    public async Task<List<MediaSearchResult>> LoadPlaylistItemsAsync(
        string playlistUrl,
        int maxItems = 100,
        string? cookiesFile = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(playlistUrl) || !IsYtDlpAvailable())
            return [];

        var args = new List<string>
        {
            "--flat-playlist",
            "--dump-json",
            "--yes-playlist",
            "--playlist-end", Math.Clamp(maxItems, 1, 500).ToString(CultureInfo.InvariantCulture),
            "--no-warnings",
            "--ignore-errors",
            "--encoding", "utf-8"
        };
        AddCookiesArg(args, cookiesFile);
        args.Add(playlistUrl.Trim());

        var res = await RunCaptureAsync(args, ct);
        return ParseJsonLines(res.StdOut, forcePlaylistFlag: false);
    }

    public static List<MediaSearchResult> ParseJsonLines(string jsonLines, bool forcePlaylistFlag = false)
    {
        var results = new List<MediaSearchResult>();
        if (string.IsNullOrWhiteSpace(jsonLines)) return results;

        using var reader = new StringReader(jsonLines);
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            line = line.Trim();
            if (!line.StartsWith('{')) continue;

            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;

                var title = GetString(root, "title") ?? GetString(root, "fulltitle") ?? "Bez naziva";
                var id = GetString(root, "id") ?? string.Empty;
                var url = GetString(root, "webpage_url") ?? GetString(root, "url") ?? string.Empty;
                var ieKey = GetString(root, "ie_key") ?? GetString(root, "extractor_key") ?? GetString(root, "extractor") ?? "Web";
                var typeField = GetString(root, "_type") ?? string.Empty;

                var isPlaylist = forcePlaylistFlag
                    || string.Equals(typeField, "playlist", StringComparison.OrdinalIgnoreCase)
                    || url.Contains("list=", StringComparison.OrdinalIgnoreCase) && !url.Contains("watch?v=", StringComparison.OrdinalIgnoreCase);

                // Normalize relative YouTube IDs from flat-playlist
                if (!string.IsNullOrWhiteSpace(url) && !url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                {
                    if (isPlaylist)
                        url = $"https://www.youtube.com/playlist?list={url}";
                    else
                        url = $"https://www.youtube.com/watch?v={url}";
                }
                else if (string.IsNullOrWhiteSpace(url) && !string.IsNullOrWhiteSpace(id))
                {
                    url = isPlaylist
                        ? $"https://www.youtube.com/playlist?list={id}"
                        : $"https://www.youtube.com/watch?v={id}";
                }

                var author = GetString(root, "uploader")
                    ?? GetString(root, "channel")
                    ?? GetString(root, "artist")
                    ?? GetString(root, "creator")
                    ?? string.Empty;

                double? durationSec = null;
                if (root.TryGetProperty("duration", out var durProp) && durProp.ValueKind == JsonValueKind.Number)
                {
                    durationSec = durProp.GetDouble();
                }

                var durationStr = GetString(root, "duration_string");
                if (string.IsNullOrWhiteSpace(durationStr))
                {
                    durationStr = FormatDuration(durationSec);
                }

                int? playlistCount = null;
                if (root.TryGetProperty("playlist_count", out var pcProp) && pcProp.ValueKind == JsonValueKind.Number)
                    playlistCount = pcProp.GetInt32();
                else if (root.TryGetProperty("entries", out var entriesProp) && entriesProp.ValueKind == JsonValueKind.Array)
                    playlistCount = entriesProp.GetArrayLength();

                var thumb = GetString(root, "thumbnail") ?? string.Empty;
                if (string.IsNullOrWhiteSpace(thumb) && root.TryGetProperty("thumbnails", out var thumbs) && thumbs.ValueKind == JsonValueKind.Array)
                {
                    foreach (var t in thumbs.EnumerateArray())
                    {
                        var tUrl = GetString(t, "url");
                        if (!string.IsNullOrWhiteSpace(tUrl))
                        {
                            thumb = tUrl;
                            break;
                        }
                    }
                }

                var fileSizeEst = string.Empty;
                if (root.TryGetProperty("filesize_approx", out var fsProp) && fsProp.ValueKind == JsonValueKind.Number)
                    fileSizeEst = FormatBytes(fsProp.GetInt64());
                else if (root.TryGetProperty("filesize", out var fsExact) && fsExact.ValueKind == JsonValueKind.Number)
                    fileSizeEst = FormatBytes(fsExact.GetInt64());

                var source = NormalizeSourceName(ieKey, url);

                results.Add(new MediaSearchResult
                {
                    Id = id,
                    Title = title,
                    Author = author,
                    DurationSeconds = durationSec,
                    DurationDisplay = isPlaylist ? "Plejlista" : durationStr,
                    ContentType = isPlaylist ? "Plejlista" : (source == "SoundCloud" ? "Audio" : "Video / Audio"),
                    IsPlaylist = isPlaylist,
                    PlaylistItemCount = playlistCount,
                    ThumbnailUrl = thumb,
                    Source = source,
                    Url = url,
                    FileSizeEstimate = fileSizeEst
                });
            }
            catch
            {
                // Skip malformed JSON lines safely
            }
        }

        return results;
    }

    public static List<string> BuildDownloadArguments(
        DownloadItem item,
        string? ffmpegDirectory,
        string? cookiesFile = null,
        IReadOnlyList<string>? extraArgs = null)
    {
        var args = new List<string>
        {
            "--newline",
            "--progress",
            item.ResumeIncomplete ? "--continue" : "--no-continue",
            "--no-warnings",
            "--encoding", "utf-8",
            "--windows-filenames"
        };

        if (!string.IsNullOrWhiteSpace(ffmpegDirectory) && Directory.Exists(ffmpegDirectory))
        {
            args.Add("--ffmpeg-location");
            args.Add(ffmpegDirectory);
        }

        AddCookiesArg(args, cookiesFile);
        if (string.IsNullOrWhiteSpace(cookiesFile) &&
            (item.Url.Contains("youtube.com", StringComparison.OrdinalIgnoreCase) ||
             item.Url.Contains("youtu.be", StringComparison.OrdinalIgnoreCase)))
        {
            args.Add("--extractor-args");
            args.Add("youtube:player_client=android_vr,tv,web_embedded");
        }
        else if (extraArgs != null)
        {
            foreach (var a in extraArgs) args.Add(a);
        }

        bool isMulti = item.IsPlaylist || item.IsChannel;
        if (isMulti)
        {
            args.Add("--yes-playlist");
            args.Add("--ignore-errors");
        }
        else
        {
            args.Add("--no-playlist");
        }

        var outputTemplate = item.OutputNameMode switch
        {
            OutputNameComposition.NoNumberingSubfolder =>
                Path.Combine(item.TargetDirectory, "%(playlist_title,uploader,title)s", "%(title)s.%(ext)s"),
            OutputNameComposition.Numbered =>
                isMulti
                    ? Path.Combine(item.TargetDirectory, "%(playlist_index)02d - %(title)s.%(ext)s")
                    : Path.Combine(item.TargetDirectory, "%(autonumber)02d - %(title)s.%(ext)s"),
            OutputNameComposition.NumberedSubfolder =>
                isMulti
                    ? Path.Combine(item.TargetDirectory, "%(playlist_title,uploader,title)s", "%(playlist_index)02d - %(title)s.%(ext)s")
                    : Path.Combine(item.TargetDirectory, "%(uploader,title)s", "%(autonumber)02d - %(title)s.%(ext)s"),
            _ => isMulti
                ? Path.Combine(item.TargetDirectory, "%(playlist_title,title)s", "%(title)s.%(ext)s")
                : Path.Combine(item.TargetDirectory, "%(title)s.%(ext)s")
        };

        args.Add("-o");
        args.Add(outputTemplate);

        if (!string.IsNullOrWhiteSpace(item.CustomFormatId))
        {
            args.Add("-f");
            args.Add(item.CustomFormatId);
        }
        else if (item.IsOriginalFormat)
        {
            args.Add("-f");
            args.Add("bestvideo+bestaudio/best");
        }
        else if (item.Kind == MediaDownloadKind.Audio)
        {
            var fmt = (item.Format ?? "mp3").Trim().ToLowerInvariant();
            var ytAudioFmt = FfmpegConversionService.MapToYtDlpAudioFormat(fmt);
            args.Add("-f");
            args.Add("bestaudio/best");
            args.Add("-x");
            args.Add("--audio-format");
            args.Add(ytAudioFmt);

            if (ytAudioFmt == "mp3")
            {
                var q = string.IsNullOrWhiteSpace(item.Quality) ? "192K" : item.Quality.Trim();
                if (!q.EndsWith("K", StringComparison.OrdinalIgnoreCase) && q != "0")
                    q += "K";
                args.Add("--audio-quality");
                args.Add(q);
            }
            else
            {
                args.Add("--audio-quality");
                args.Add("0");
            }

            if (!FfmpegConversionService.RequiresFfmpegPostConversion(MediaDownloadKind.Audio, fmt))
            {
                args.Add("--embed-metadata");
            }
        }
        else
        {
            var fmt = (item.Format ?? "mp4").Trim().ToLowerInvariant();
            var res = SupportedFormatOptions.FindVideoResolution(item.Quality);

            string formatSelector = res.MaxHeight.HasValue
                ? $"bestvideo[height<={res.MaxHeight.Value}]+bestaudio/best[height<={res.MaxHeight.Value}]/best"
                : "bestvideo+bestaudio/best";

            args.Add("-f");
            args.Add(formatSelector);

            var mergeContainer = FfmpegConversionService.RequiresFfmpegPostConversion(MediaDownloadKind.Video, fmt)
                ? "mkv"
                : fmt;
            args.Add("--merge-output-format");
            args.Add(mergeContainer);
        }

        args.Add(item.Url);
        return args;
    }

    public async Task<bool> ExecuteDownloadAsync(
        DownloadItem item,
        string? cookiesFile,
        Action<DownloadItem>? onProgress,
        CancellationToken ct,
        IReadOnlyList<string>? extraArgs = null)
    {
        if (!IsYtDlpAvailable())
        {
            item.ErrorMessage = "yt-dlp.exe nije pronađen u folderu tools.";
            return false;
        }

        Directory.CreateDirectory(item.TargetDirectory);
        var args = BuildDownloadArguments(item, FfmpegDirectory, cookiesFile, extraArgs);

        var psi = new ProcessStartInfo
        {
            FileName = YtDlpPath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var process = new Process { StartInfo = psi };
        var stderrLines = new List<string>();

        process.OutputDataReceived += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data)) return;
            ParseProgressLine(e.Data, item);
            onProgress?.Invoke(item);
        };

        process.ErrorDataReceived += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data)) return;
            lock (stderrLines) stderrLines.Add(e.Data);
        };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var reg = ct.Register(() =>
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch
            {
                // Ignore kill race
            }
        });

        await process.WaitForExitAsync(CancellationToken.None);

        if (ct.IsCancellationRequested)
            return false;

        if (process.ExitCode == 0)
        {
            // If target format requires FFmpeg post-conversion (skip for original or custom format IDs)
            if (!item.IsOriginalFormat &&
                string.IsNullOrWhiteSpace(item.CustomFormatId) &&
                FfmpegConversionService.RequiresFfmpegPostConversion(item.Kind, item.Format) &&
                !string.IsNullOrWhiteSpace(item.OutputPath) &&
                File.Exists(item.OutputPath))
            {
                item.Status = DownloadStatus.Converting;
                onProgress?.Invoke(item);

                var converter = new FfmpegConversionService(_paths);
                var conv = await converter.ConvertMediaAsync(
                    item.OutputPath,
                    item.Kind,
                    item.Format,
                    item.Quality,
                    deleteSourceOnSuccess: true,
                    ct);

                if (!conv.Success)
                {
                    item.ErrorMessage = $"FFmpeg konverzija u {item.Format.ToUpperInvariant()} nije uspela: {conv.ErrorMessage}";
                    return false;
                }

                item.OutputPath = conv.OutputPath;
            }

            item.ProgressPercent = 100;
            item.Eta = "00:00";
            if (!string.IsNullOrWhiteSpace(item.OutputPath) && File.Exists(item.OutputPath))
            {
                var fi = new FileInfo(item.OutputPath);
                item.FileSize = FormatBytes(fi.Length);
            }
            return true;
        }

        lock (stderrLines)
        {
            item.ErrorMessage = stderrLines.LastOrDefault(l => l.Contains("ERROR", StringComparison.OrdinalIgnoreCase))
                ?? stderrLines.LastOrDefault()
                ?? $"yt-dlp je završio sa kodom {process.ExitCode}.";
        }

        return false;
    }

    public static void ParseProgressLine(string line, DownloadItem item)
    {
        if (string.IsNullOrWhiteSpace(line)) return;

        var destMatch = DestinationRegex().Match(line);
        if (destMatch.Success)
        {
            var path = !string.IsNullOrWhiteSpace(destMatch.Groups[1].Value)
                ? destMatch.Groups[1].Value
                : destMatch.Groups[2].Value;
            if (!string.IsNullOrWhiteSpace(path))
                item.OutputPath = path.Trim().Trim('"');
            if (line.StartsWith("[ExtractAudio]", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("[Merger]", StringComparison.OrdinalIgnoreCase))
            {
                item.Status = DownloadStatus.Converting;
            }
            return;
        }

        var alreadyMatch = AlreadyDownloadedRegex().Match(line);
        if (alreadyMatch.Success)
        {
            item.OutputPath = alreadyMatch.Groups[1].Value.Trim();
            item.ProgressPercent = 100;
            return;
        }

        var progMatch = ProgressRegex().Match(line);
        if (progMatch.Success)
        {
            if (double.TryParse(progMatch.Groups["pct"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var pct))
                item.ProgressPercent = pct;
            if (progMatch.Groups["size"].Success)
                item.FileSize = progMatch.Groups["size"].Value.Trim();
            if (progMatch.Groups["speed"].Success)
                item.Speed = progMatch.Groups["speed"].Value.Trim();
            if (progMatch.Groups["eta"].Success)
                item.Eta = progMatch.Groups["eta"].Value.Trim();
            item.Status = DownloadStatus.Downloading;
            return;
        }

        if (line.StartsWith("[ExtractAudio]", StringComparison.OrdinalIgnoreCase) ||
            line.StartsWith("[Merger]", StringComparison.OrdinalIgnoreCase) ||
            line.StartsWith("[Metadata]", StringComparison.OrdinalIgnoreCase))
        {
            item.Status = DownloadStatus.Converting;
        }
    }

    private async Task<(int ExitCode, string StdOut, string StdErr)> RunCaptureAsync(List<string> args, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = YtDlpPath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var process = new Process { StartInfo = psi };
        var stdOut = new StringBuilder();
        var stdErr = new StringBuilder();

        process.OutputDataReceived += (_, e) => { if (e.Data != null) stdOut.AppendLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data != null) stdErr.AppendLine(e.Data); };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var reg = ct.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
        });

        await process.WaitForExitAsync(CancellationToken.None);
        return (process.ExitCode, stdOut.ToString(), stdErr.ToString());
    }

    private static void AddCookiesArg(List<string> args, string? cookiesFile)
    {
        if (!string.IsNullOrWhiteSpace(cookiesFile) && File.Exists(cookiesFile))
        {
            args.Add("--cookies");
            args.Add(cookiesFile);
        }
    }

    private static string? GetString(JsonElement el, string prop)
    {
        if (el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String)
            return v.GetString();
        return null;
    }

    public static string FormatDuration(double? seconds)
    {
        if (!seconds.HasValue || seconds.Value <= 0) return "-";
        var ts = TimeSpan.FromSeconds(seconds.Value);
        return ts.TotalHours >= 1
            ? $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}"
            : $"{ts.Minutes}:{ts.Seconds:D2}";
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "-";
        string[] units = ["B", "KB", "MB", "GB"];
        double val = bytes;
        int idx = 0;
        while (val >= 1024 && idx < units.Length - 1)
        {
            val /= 1024;
            idx++;
        }
        return $"{val:0.##} {units[idx]}";
    }

    private static string NormalizeSourceName(string ieKey, string url)
    {
        var detected = MediaSourceDetector.Detect(url);
        if (detected.Engine != DownloadEngineType.Invalid &&
            !string.IsNullOrWhiteSpace(detected.PlatformName))
        {
            var host = new Uri(detected.NormalizedUrl).Host.ToLowerInvariant();
            if (host.StartsWith("www.")) host = host[4..];
            if (!string.Equals(detected.PlatformName, host, StringComparison.OrdinalIgnoreCase))
                return detected.PlatformName;
        }

        var lower = (ieKey + " " + url).ToLowerInvariant();
        if (lower.Contains("youtube") || lower.Contains("youtu.be")) return "YouTube";
        if (lower.Contains("dailymotion")) return "Dailymotion";
        if (lower.Contains("vimeo")) return "Vimeo";
        if (lower.Contains("tiktok")) return "TikTok";
        if (lower.Contains("facebook") || lower.Contains("fb.watch")) return "Facebook";
        if (lower.Contains("instagram")) return "Instagram";
        if (lower.Contains("twitter") || lower.Contains("x.com")) return "X (Twitter)";
        if (lower.Contains("twitch")) return "Twitch";
        if (lower.Contains("reddit") || lower.Contains("redd.it")) return "Reddit";
        if (lower.Contains("bandcamp")) return "Bandcamp";
        if (lower.Contains("mixcloud")) return "Mixcloud";
        if (lower.Contains("rumble")) return "Rumble";
        if (lower.Contains("odysee")) return "Odysee";
        if (lower.Contains("bbc")) return "BBC";
        if (lower.Contains("soundcloud")) return "SoundCloud";
        if (lower.Contains("archive.org")) return "Internet Archive";
        return string.IsNullOrWhiteSpace(ieKey) ? "Web" : ieKey;
    }

    [GeneratedRegex(@"\[download\]\s+(?<pct>\d+(?:\.\d+)?)%\s+of\s+~?(?<size>\S+)(?:\s+at\s+(?<speed>\S+))?(?:\s+ETA\s+(?<eta>\S+))?", RegexOptions.Compiled)]
    private static partial Regex ProgressRegex();

    [GeneratedRegex(@"^(?:\[download\]|\[ExtractAudio\])\s+Destination:\s+(.+)$|^\[Merger\]\s+Merging formats into\s+""?(.+?)""?$", RegexOptions.Compiled)]
    private static partial Regex DestinationRegex();

    [GeneratedRegex(@"^\[download\]\s+(.+?)\s+has already been downloaded$", RegexOptions.Compiled)]
    private static partial Regex AlreadyDownloadedRegex();
}
