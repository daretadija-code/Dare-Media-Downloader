using DareMediaDownloader.Models;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DareMediaDownloader.Services;

/// <summary>
/// Orchestrates multi-source content preview (before downloading) and dedicated non-YouTube
/// download mechanisms:
///  - Direct HTTP Media Downloader (with Range resume + optional FFmpeg conversion)
///  - HLS/DASH FFmpeg Stream Downloader
///  - Podcast / RSS Feed Parser & Episode Downloader
///  - Multi-Site yt-dlp Profiled Extractor (distinct from the preserved YouTube engine)
/// </summary>
public sealed partial class MultiSourceDownloadService
{
    private readonly YtDlpService _ytDlp;
    private readonly FfmpegConversionService _ffmpeg;
    private static readonly HttpClient Http = CreateHttpClient();

    public MultiSourceDownloadService(YtDlpService ytDlp, FfmpegConversionService ffmpeg)
    {
        _ytDlp = ytDlp;
        _ffmpeg = ffmpeg;
    }

    private static HttpClient CreateHttpClient()
    {
        var handler = new HttpClientHandler { AllowAutoRedirect = true };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Dare-Media-Downloader/{UpdateCheckService.CurrentAppVersion}");
        return client;
    }

    /// <summary>
    /// Inspects any URL and returns a rich content preview before the user downloads anything.
    /// </summary>
    public async Task<MediaContentPreview> InspectContentPreviewAsync(
        string rawUrl,
        string? cookiesFile = null,
        int timeoutMinutes = 2,
        CancellationToken ct = default)
    {
        var detected = MediaSourceDetector.Detect(rawUrl);

        if (detected.Engine == DownloadEngineType.Invalid)
        {
            return new MediaContentPreview
            {
                Source = detected,
                Title = rawUrl,
                WarningMessage = detected.Note
            };
        }

        if (detected.Engine == DownloadEngineType.UnsupportedDrm)
        {
            return new MediaContentPreview
            {
                Source = detected,
                Title = detected.PlatformName,
                ContentType = "DRM Protected",
                WarningMessage = detected.Note
            };
        }

        return detected.Engine switch
        {
            DownloadEngineType.DirectMediaHttp => await InspectDirectHttpAsync(detected, ct),
            DownloadEngineType.HlsDashStream => await InspectHlsDashAsync(detected, ct),
            DownloadEngineType.PodcastRssFeed => await InspectPodcastRssAsync(detected, ct),
            DownloadEngineType.YouTubeExisting => await InspectViaYtDlpAsync(detected, cookiesFile, timeoutMinutes, ct),
            _ => await InspectViaYtDlpAsync(detected, cookiesFile, timeoutMinutes, ct)
        };
    }

    private async Task<MediaContentPreview> InspectDirectHttpAsync(SourceDetectionResult detected, CancellationToken ct)
    {
        try
        {
            using var headReq = new HttpRequestMessage(HttpMethod.Head, detected.NormalizedUrl);
            using var resp = await Http.SendAsync(headReq, HttpCompletionOption.ResponseHeadersRead, ct);

            long? contentLen = resp.Content.Headers.ContentLength;
            string? mediaType = resp.Content.Headers.ContentType?.MediaType;
            string? fileName = resp.Content.Headers.ContentDisposition?.FileNameStar
                ?? resp.Content.Headers.ContentDisposition?.FileName?.Trim('"');

            if (string.IsNullOrWhiteSpace(fileName))
            {
                var uri = new Uri(detected.NormalizedUrl);
                fileName = Uri.UnescapeDataString(Path.GetFileName(uri.AbsolutePath));
            }
            var title = string.IsNullOrWhiteSpace(fileName) ? detected.PlatformName : Path.GetFileNameWithoutExtension(fileName);
            var ext = Path.GetExtension(fileName).TrimStart('.').ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(ext)) ext = detected.ContentKindHint;

            var supportsResume = resp.Headers.AcceptRanges.Any(r => r.Equals("bytes", StringComparison.OrdinalIgnoreCase));
            var fmtSummary = $"{ext}" +
                             (string.IsNullOrWhiteSpace(mediaType) ? "" : $" ({mediaType})") +
                             (supportsResume ? " • Resume supported" : "");

            return new MediaContentPreview
            {
                Source = detected,
                Title = title,
                Author = new Uri(detected.NormalizedUrl).Host,
                FileSizeDisplay = contentLen.HasValue ? YtDlpService.FormatBytes(contentLen.Value) : "-",
                ContentType = detected.PlatformName,
                FormatSummary = fmtSummary,
                WarningMessage = resp.IsSuccessStatusCode ? string.Empty : $"Server returned HTTP {(int)resp.StatusCode}."
            };
        }
        catch (Exception ex)
        {
            var uri = new Uri(detected.NormalizedUrl);
            var fallbackTitle = Path.GetFileNameWithoutExtension(Uri.UnescapeDataString(Path.GetFileName(uri.AbsolutePath)));
            return new MediaContentPreview
            {
                Source = detected,
                Title = string.IsNullOrWhiteSpace(fallbackTitle) ? detected.NormalizedUrl : fallbackTitle,
                Author = uri.Host,
                ContentType = detected.PlatformName,
                FormatSummary = detected.ContentKindHint,
                WarningMessage = $"HEAD probe unavailable ({ex.Message}); direct download can still be attempted."
            };
        }
    }

    private async Task<MediaContentPreview> InspectHlsDashAsync(SourceDetectionResult detected, CancellationToken ct)
    {
        var uri = new Uri(detected.NormalizedUrl);
        var defaultTitle = Path.GetFileNameWithoutExtension(Uri.UnescapeDataString(Path.GetFileName(uri.AbsolutePath)));
        if (string.IsNullOrWhiteSpace(defaultTitle)) defaultTitle = $"{uri.Host} ({detected.ContentKindHint})";

        if (!File.Exists(_ffmpeg.FfprobePath))
        {
            return new MediaContentPreview
            {
                Source = detected,
                Title = defaultTitle,
                Author = uri.Host,
                ContentType = detected.ContentKindHint,
                FormatSummary = "HLS/DASH via FFmpeg"
            };
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = _ffmpeg.FfprobePath,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            foreach (var a in new[] { "-v", "error", "-show_entries", "format=duration:stream=codec_type,codec_name,width,height", "-of", "json", detected.NormalizedUrl })
                psi.ArgumentList.Add(a);

            using var proc = Process.Start(psi)!;
            var outTask = proc.StandardOutput.ReadToEndAsync(ct);
            using var reg = ct.Register(() => { try { if (!proc.HasExited) proc.Kill(true); } catch { } });
            await proc.WaitForExitAsync(CancellationToken.None);
            var json = await outTask;

            string durationDisplay = "-";
            var streamTags = new List<string>();
            if (!string.IsNullOrWhiteSpace(json))
            {
                using var doc = System.Text.Json.JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("format", out var fmt) &&
                    fmt.TryGetProperty("duration", out var dur) &&
                    double.TryParse(dur.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var sec))
                {
                    durationDisplay = YtDlpService.FormatDuration(sec);
                }
                if (doc.RootElement.TryGetProperty("streams", out var streams) && streams.ValueKind == System.Text.Json.JsonValueKind.Array)
                {
                    foreach (var s in streams.EnumerateArray().Take(4))
                    {
                        var ctType = s.TryGetProperty("codec_type", out var cp) ? cp.GetString() : "";
                        var codec = s.TryGetProperty("codec_name", out var cn) ? cn.GetString() : "";
                        if (ctType == "video" && s.TryGetProperty("height", out var hp) && hp.TryGetInt32(out var h) && h > 0)
                            streamTags.Add($"{codec} {h}p");
                        else if (!string.IsNullOrWhiteSpace(codec))
                            streamTags.Add($"{ctType}:{codec}");
                    }
                }
            }

            return new MediaContentPreview
            {
                Source = detected,
                Title = defaultTitle,
                Author = uri.Host,
                DurationDisplay = durationDisplay,
                ContentType = detected.ContentKindHint,
                FormatSummary = streamTags.Count > 0 ? string.Join(", ", streamTags.Distinct()) : detected.ContentKindHint
            };
        }
        catch
        {
            return new MediaContentPreview
            {
                Source = detected,
                Title = defaultTitle,
                Author = uri.Host,
                ContentType = detected.ContentKindHint,
                FormatSummary = detected.ContentKindHint
            };
        }
    }

    public async Task<MediaContentPreview> InspectPodcastRssAsync(SourceDetectionResult detected, CancellationToken ct)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(20));
            var xmlText = await Http.GetStringAsync(detected.NormalizedUrl, cts.Token);
            return ParsePodcastRssXml(xmlText, detected);
        }
        catch (Exception ex)
        {
            return new MediaContentPreview
            {
                Source = detected,
                Title = detected.NormalizedUrl,
                ContentType = "Podcast / RSS Feed",
                WarningMessage = $"Failed to load RSS feed: {ex.Message}"
            };
        }
    }

    public static MediaContentPreview ParsePodcastRssXml(string xmlText, SourceDetectionResult detected)
    {
        var doc = XDocument.Parse(xmlText);
        XNamespace itunes = "http://www.itunes.com/dtds/podcast-1.0.dtd";

        var channel = doc.Root?.Element("channel") ?? doc.Root;
        var feedTitle = channel?.Element("title")?.Value?.Trim() ?? "Podcast Feed";
        var feedAuthor = channel?.Element(itunes + "author")?.Value?.Trim()
            ?? channel?.Element("author")?.Value?.Trim()
            ?? channel?.Element("managingEditor")?.Value?.Trim()
            ?? string.Empty;
        var feedDesc = StripHtml(channel?.Element("description")?.Value ?? string.Empty);

        var episodes = new List<MediaSearchResult>();
        if (channel != null)
        {
            foreach (var itemEl in channel.Elements("item"))
            {
                var enclosure = itemEl.Element("enclosure");
                var mediaUrl = enclosure?.Attribute("url")?.Value?.Trim();
                if (string.IsNullOrWhiteSpace(mediaUrl)) continue;

                var epTitle = itemEl.Element("title")?.Value?.Trim() ?? "Episode";
                var dur = itemEl.Element(itunes + "duration")?.Value?.Trim() ?? "-";
                if (double.TryParse(dur, NumberStyles.Float, CultureInfo.InvariantCulture, out var durSec))
                    dur = YtDlpService.FormatDuration(durSec);

                long.TryParse(enclosure?.Attribute("length")?.Value, out var lenBytes);
                var epType = enclosure?.Attribute("type")?.Value ?? "audio/mpeg";

                episodes.Add(new MediaSearchResult
                {
                    Id = itemEl.Element("guid")?.Value?.Trim() ?? mediaUrl,
                    Title = epTitle,
                    Author = string.IsNullOrWhiteSpace(feedAuthor) ? feedTitle : feedAuthor,
                    DurationDisplay = string.IsNullOrWhiteSpace(dur) ? "-" : dur,
                    ContentType = epType.StartsWith("video", StringComparison.OrdinalIgnoreCase) ? "Podcast Video" : "Podcast Audio",
                    Source = "Podcast RSS",
                    Url = mediaUrl,
                    FileSizeEstimate = lenBytes > 0 ? YtDlpService.FormatBytes(lenBytes) : string.Empty
                });
            }
        }

        return new MediaContentPreview
        {
            Source = detected,
            Title = feedTitle,
            Author = feedAuthor,
            ContentType = "Podcast / RSS Feed",
            IsCollection = true,
            ItemCount = episodes.Count,
            FormatSummary = episodes.Count > 0 ? $"{episodes.Count} episodes (Direct HTTP)" : "No audio enclosures found",
            DescriptionSnippet = feedDesc.Length > 260 ? feedDesc[..260] + "..." : feedDesc,
            Items = episodes,
            WarningMessage = episodes.Count == 0 ? "No downloadable audio/video enclosures found in this RSS feed." : string.Empty
        };
    }

    private async Task<MediaContentPreview> InspectViaYtDlpAsync(
        SourceDetectionResult detected,
        string? cookiesFile,
        int timeoutMinutes,
        CancellationToken ct)
    {
        var extraArgs = detected.Engine == DownloadEngineType.YouTubeExisting
            ? null
            : detected.EffectiveExtraArgs;

        var info = await _ytDlp.GetDetailedInfoAsync(detected.NormalizedUrl, cookiesFile, timeoutMinutes, ct, extraArgs);
        if (info == null)
        {
            return new MediaContentPreview
            {
                Source = detected,
                Title = detected.NormalizedUrl,
                ContentType = detected.ContentKindHint,
                WarningMessage = detected.MayRequireCookies
                    ? "Could not load metadata. If this post is private or login-gated, configure cookies.txt in Options."
                    : "Could not load metadata preview, but you may still attempt downloading."
            };
        }

        var items = new List<MediaSearchResult>();
        items.AddRange(info.Videos);
        items.AddRange(info.Playlists);
        bool isCollection = items.Count > 0 ||
                            detected.LegacyUrlType is UrlContentType.YouTubePlaylist or UrlContentType.YouTubeChannel;

        var snippet = StripHtml(info.Description);
        if (snippet.Length > 260) snippet = snippet[..260] + "...";

        var note = info.IsLive
            ? "Live stream detected (direct download is blocked while broadcast is live)."
            : (detected.MayRequireCookies ? detected.Note : string.Empty);

        return new MediaContentPreview
        {
            Source = detected,
            Title = info.Title,
            Author = info.Author,
            DurationDisplay = info.DurationDisplay,
            UploadDate = info.UploadDate,
            ContentType = detected.ContentKindHint,
            IsLive = info.IsLive,
            IsCollection = isCollection,
            ItemCount = items.Count,
            FormatSummary = isCollection ? $"{items.Count} items" : $"{detected.PlatformName} ({detected.ContentKindHint})",
            DescriptionSnippet = snippet,
            WarningMessage = note,
            Items = items
        };
    }

    /// <summary>
    /// Executes a non-YouTube download using the dedicated engine chosen by MediaSourceDetector.
    /// </summary>
    public async Task<bool> ExecuteNonYouTubeDownloadAsync(
        DownloadItem item,
        SourceDetectionResult detected,
        string? cookiesFile,
        Action<DownloadItem>? onProgress,
        CancellationToken ct)
    {
        if (!detected.IsSupported)
        {
            item.ErrorMessage = detected.Note;
            return false;
        }

        return detected.Engine switch
        {
            DownloadEngineType.DirectMediaHttp => await ExecuteDirectHttpDownloadAsync(item, onProgress, ct),
            DownloadEngineType.HlsDashStream => await ExecuteHlsDashDownloadAsync(item, onProgress, ct),
            DownloadEngineType.PodcastRssFeed => await ExecutePodcastFeedDownloadAsync(item, detected, onProgress, ct),
            _ => await _ytDlp.ExecuteDownloadAsync(item, cookiesFile, onProgress, ct, detected.EffectiveExtraArgs)
        };
    }

    private async Task<bool> ExecuteDirectHttpDownloadAsync(
        DownloadItem item,
        Action<DownloadItem>? onProgress,
        CancellationToken ct)
    {
        Directory.CreateDirectory(item.TargetDirectory);
        var uri = new Uri(item.Url);
        var rawFileName = Uri.UnescapeDataString(Path.GetFileName(uri.AbsolutePath));
        var srcExt = Path.GetExtension(rawFileName);
        if (string.IsNullOrWhiteSpace(srcExt))
            srcExt = item.Kind == MediaDownloadKind.Audio ? ".mp3" : ".mp4";

        var baseTitle = !string.IsNullOrWhiteSpace(item.Title) && !item.Title.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? SanitizeFileName(item.Title)
            : SanitizeFileName(Path.GetFileNameWithoutExtension(rawFileName));
        if (string.IsNullOrWhiteSpace(baseTitle)) baseTitle = $"media_{DateTime.Now:yyyyMMdd_HHmmss}";

        var destPath = Path.Combine(item.TargetDirectory, baseTitle + srcExt);
        var partPath = destPath + ".part";
        long existingBytes = item.ResumeIncomplete && File.Exists(partPath) ? new FileInfo(partPath).Length : 0;

        using var req = new HttpRequestMessage(HttpMethod.Get, uri);
        if (existingBytes > 0)
            req.Headers.Range = new RangeHeaderValue(existingBytes, null);

        using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (existingBytes > 0 && resp.StatusCode == System.Net.HttpStatusCode.OK)
        {
            // Server ignored Range header; restart cleanly
            existingBytes = 0;
        }
        resp.EnsureSuccessStatusCode();

        var totalBytes = resp.Content.Headers.ContentLength.HasValue
            ? resp.Content.Headers.ContentLength.Value + existingBytes
            : -1L;

        item.OutputPath = destPath;
        item.Status = DownloadStatus.Downloading;
        if (totalBytes > 0) item.FileSize = YtDlpService.FormatBytes(totalBytes);
        onProgress?.Invoke(item);

        await using (var src = await resp.Content.ReadAsStreamAsync(ct))
        await using (var dst = new FileStream(partPath, existingBytes > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            var buffer = new byte[81920];
            long downloaded = existingBytes;
            var sw = Stopwatch.StartNew();
            var lastUi = TimeSpan.Zero;
            int read;

            while ((read = await src.ReadAsync(buffer, ct)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, read), ct);
                downloaded += read;

                if (sw.Elapsed - lastUi >= TimeSpan.FromMilliseconds(250))
                {
                    lastUi = sw.Elapsed;
                    var bps = (downloaded - existingBytes) / Math.Max(0.1, sw.Elapsed.TotalSeconds);
                    item.Speed = $"{YtDlpService.FormatBytes((long)bps)}/s";
                    if (totalBytes > 0)
                    {
                        item.ProgressPercent = downloaded * 100.0 / totalBytes;
                        var remainSec = bps > 0 ? (totalBytes - downloaded) / bps : 0;
                        item.Eta = YtDlpService.FormatDuration(remainSec);
                    }
                    else
                    {
                        item.FileSize = YtDlpService.FormatBytes(downloaded);
                    }
                    onProgress?.Invoke(item);
                }
            }
        }

        if (File.Exists(destPath)) File.Delete(destPath);
        File.Move(partPath, destPath);

        // Optional FFmpeg conversion if user selected a different target format
        var desiredExt = "." + item.Format.Trim().TrimStart('.').ToLowerInvariant();
        if (!item.IsOriginalFormat &&
            string.IsNullOrWhiteSpace(item.CustomFormatId) &&
            !string.Equals(srcExt, desiredExt, StringComparison.OrdinalIgnoreCase) &&
            File.Exists(_ffmpeg.FfmpegPath))
        {
            item.Status = DownloadStatus.Converting;
            onProgress?.Invoke(item);

            var conv = await _ffmpeg.ConvertMediaAsync(destPath, item.Kind, item.Format, item.Quality, deleteSourceOnSuccess: true, ct);
            if (!conv.Success)
            {
                item.ErrorMessage = $"FFmpeg conversion failed: {conv.ErrorMessage}";
                return false;
            }
            destPath = conv.OutputPath;
        }

        item.OutputPath = destPath;
        item.ProgressPercent = 100;
        item.Eta = "00:00";
        if (File.Exists(destPath))
            item.FileSize = YtDlpService.FormatBytes(new FileInfo(destPath).Length);
        return true;
    }

    private async Task<bool> ExecuteHlsDashDownloadAsync(
        DownloadItem item,
        Action<DownloadItem>? onProgress,
        CancellationToken ct)
    {
        if (!File.Exists(_ffmpeg.FfmpegPath))
        {
            item.ErrorMessage = "ffmpeg.exe not found in tools folder.";
            return false;
        }

        Directory.CreateDirectory(item.TargetDirectory);
        var baseName = SanitizeFileName(item.Title.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? $"stream_{DateTime.Now:yyyyMMdd_HHmmss}"
            : item.Title);
        var targetFmt = item.IsOriginalFormat ? "mp4" : item.Format.Trim().ToLowerInvariant();
        var outPath = Path.Combine(item.TargetDirectory, $"{baseName}.{targetFmt}");

        var args = new List<string> { "-y", "-hide_banner", "-i", item.Url };
        if (item.IsOriginalFormat || (item.Kind == MediaDownloadKind.Video && targetFmt is "mp4" or "mkv" or "ts"))
        {
            args.AddRange(["-c", "copy"]);
            if (targetFmt == "mp4") args.AddRange(["-bsf:a", "aac_adtstoasc"]);
            args.Add(outPath);
        }
        else if (item.Kind == MediaDownloadKind.Audio)
        {
            var convArgs = FfmpegConversionService.BuildAudioConversionArgs(item.Url, outPath, targetFmt, item.Quality);
            args = convArgs;
        }
        else
        {
            var convArgs = FfmpegConversionService.BuildVideoConversionArgs(item.Url, outPath, targetFmt);
            args = convArgs;
        }

        item.OutputPath = outPath;
        item.Status = DownloadStatus.Downloading;
        onProgress?.Invoke(item);

        var psi = new ProcessStartInfo
        {
            FileName = _ffmpeg.FfmpegPath,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var proc = new Process { StartInfo = psi };
        var errors = new List<string>();
        proc.ErrorDataReceived += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data)) return;
            lock (errors) errors.Add(e.Data);
            var m = FfmpegTimeRegex().Match(e.Data);
            if (m.Success)
            {
                item.Speed = m.Groups["time"].Value;
                onProgress?.Invoke(item);
            }
        };

        proc.Start();
        proc.BeginErrorReadLine();
        using var reg = ct.Register(() => { try { if (!proc.HasExited) proc.Kill(true); } catch { } });
        await proc.WaitForExitAsync(CancellationToken.None);

        if (ct.IsCancellationRequested) return false;
        if (proc.ExitCode == 0 && File.Exists(outPath) && new FileInfo(outPath).Length > 0)
        {
            item.ProgressPercent = 100;
            item.Eta = "00:00";
            item.FileSize = YtDlpService.FormatBytes(new FileInfo(outPath).Length);
            return true;
        }

        lock (errors) item.ErrorMessage = errors.LastOrDefault() ?? $"FFmpeg stream download failed ({proc.ExitCode}).";
        return false;
    }

    private async Task<bool> ExecutePodcastFeedDownloadAsync(
        DownloadItem item,
        SourceDetectionResult detected,
        Action<DownloadItem>? onProgress,
        CancellationToken ct)
    {
        var preview = await InspectPodcastRssAsync(detected, ct);
        if (preview.Items.Count == 0)
        {
            item.ErrorMessage = string.IsNullOrWhiteSpace(preview.WarningMessage)
                ? "No downloadable episodes found in RSS feed."
                : preview.WarningMessage;
            return false;
        }

        // Download latest episode if single download, or first 50 episodes in feed subfolder if playlist mode
        var targets = item.IsPlaylist ? preview.Items.Take(50).ToList() : [preview.Items[0]];
        var subDir = item.IsPlaylist
            ? Path.Combine(item.TargetDirectory, SanitizeFileName(preview.Title))
            : item.TargetDirectory;
        Directory.CreateDirectory(subDir);

        int done = 0;
        string lastOutput = string.Empty;
        foreach (var ep in targets)
        {
            ct.ThrowIfCancellationRequested();
            var epItem = new DownloadItem
            {
                Title = ep.Title,
                Author = ep.Author,
                Url = ep.Url,
                Source = "Podcast RSS",
                Kind = item.Kind,
                Format = item.Format,
                Quality = item.Quality,
                TargetDirectory = subDir,
                IsOriginalFormat = item.IsOriginalFormat,
                ResumeIncomplete = item.ResumeIncomplete
            };
            var ok = await ExecuteDirectHttpDownloadAsync(epItem, sub =>
            {
                if (!item.IsPlaylist)
                {
                    item.ProgressPercent = sub.ProgressPercent;
                    item.Speed = sub.Speed;
                    item.Eta = sub.Eta;
                    item.FileSize = sub.FileSize;
                    item.OutputPath = sub.OutputPath;
                    onProgress?.Invoke(item);
                }
            }, ct);
            if (!ok)
            {
                if (!item.IsPlaylist)
                {
                    item.ErrorMessage = epItem.ErrorMessage;
                    return false;
                }
                continue;
            }
            done++;
            lastOutput = epItem.OutputPath;
            if (item.IsPlaylist)
            {
                item.ProgressPercent = done * 100.0 / targets.Count;
                item.OutputPath = subDir;
                onProgress?.Invoke(item);
            }
        }

        if (done == 0)
        {
            item.ErrorMessage = "Failed to download episodes from RSS feed.";
            return false;
        }

        item.OutputPath = item.IsPlaylist ? subDir : lastOutput;
        item.ProgressPercent = 100;
        item.Eta = "00:00";
        return true;
    }

    public static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()).Trim();
        return cleaned.Length > 120 ? cleaned[..120].Trim() : cleaned;
    }

    private static string StripHtml(string html)
    {
        if (string.IsNullOrWhiteSpace(html)) return string.Empty;
        var noTags = HtmlTagRegex().Replace(html, " ");
        return WhitespaceRegex().Replace(System.Net.WebUtility.HtmlDecode(noTags), " ").Trim();
    }

    [GeneratedRegex(@"time=(?<time>\d{2}:\d{2}:\d{2}(?:\.\d+)?)", RegexOptions.Compiled)]
    private static partial Regex FfmpegTimeRegex();

    [GeneratedRegex(@"<[^>]+>", RegexOptions.Compiled)]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"\s+", RegexOptions.Compiled)]
    private static partial Regex WhitespaceRegex();
}
