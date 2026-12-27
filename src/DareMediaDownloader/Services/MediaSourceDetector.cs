using DareMediaDownloader.Models;

namespace DareMediaDownloader.Services;

/// <summary>
/// Automatically detects the media source from a pasted URL and selects the appropriate
/// download/extraction mechanism. Preserves YouTube's existing mechanism untouched while
/// routing non-YouTube sources to dedicated engines (Direct HTTP, HLS/DASH FFmpeg, Podcast/RSS,
/// or site-profiled yt-dlp multi-site extractors) and honestly flagging DRM-protected platforms.
/// </summary>
public static class MediaSourceDetector
{
    private static readonly HashSet<string> DirectAudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".m4a", ".aac", ".ogg", ".opus", ".flac", ".wav", ".wma", ".aiff", ".aif", ".ac3", ".oga"
    };

    private static readonly HashSet<string> DirectVideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".webm", ".mov", ".avi", ".wmv", ".flv", ".mpg", ".mpeg", ".ts", ".m2ts", ".3gp", ".m4v", ".ogv"
    };

    private static readonly HashSet<string> StreamManifestExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".m3u8", ".mpd"
    };

    private static readonly (string HostFragment, string DisplayName)[] DrmProtectedPlatforms =
    [
        ("netflix.com", "Netflix"),
        ("open.spotify.com", "Spotify"),
        ("spotify.com", "Spotify"),
        ("disneyplus.com", "Disney+"),
        ("max.com", "Max (HBO)"),
        ("hbomax.com", "HBO Max"),
        ("primevideo.com", "Amazon Prime Video"),
        ("tv.apple.com", "Apple TV+"),
        ("hulu.com", "Hulu"),
        ("paramountplus.com", "Paramount+"),
        ("peacocktv.com", "Peacock"),
        ("tidal.com", "TIDAL"),
        ("deezer.com", "Deezer")
    ];

    public static SourceDetectionResult Detect(string? rawInput)
    {
        if (string.IsNullOrWhiteSpace(rawInput))
        {
            return new SourceDetectionResult(
                string.Empty, DownloadEngineType.Invalid, "Invalid", "Invalid",
                UrlContentType.Invalid, IsSupported: false,
                EngineDisplayName: "None", Note: "Enter a valid HTTP or HTTPS URL.");
        }

        var trimmed = rawInput.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return new SourceDetectionResult(
                trimmed, DownloadEngineType.Invalid, "Invalid", "Invalid",
                UrlContentType.Invalid, IsSupported: false,
                EngineDisplayName: "None", Note: "Only HTTP and HTTPS URLs are supported.");
        }

        var host = uri.Host.ToLowerInvariant();
        if (host.StartsWith("www.")) host = host[4..];
        var path = uri.AbsolutePath.ToLowerInvariant();
        var query = uri.Query.ToLowerInvariant();
        var ext = System.IO.Path.GetExtension(path);

        // 1. Preserve EXISTING YouTube system strictly unchanged
        if (host == "youtube.com" || host.EndsWith(".youtube.com") || host == "youtu.be")
        {
            var ytType = YtDlpService.DetectUrlType(trimmed);
            var kindHint = ytType switch
            {
                UrlContentType.YouTubeShort => "Shorts",
                UrlContentType.YouTubeClip => "Clip",
                UrlContentType.YouTubePlaylist => "Playlist",
                UrlContentType.YouTubeChannel => "Channel",
                _ => "Video / Audio"
            };
            return new SourceDetectionResult(
                trimmed, DownloadEngineType.YouTubeExisting, "YouTube", kindHint,
                ytType, IsSupported: true,
                EngineDisplayName: "YouTube Engine (Existing)");
        }

        // 2. Honestly identify DRM-protected subscription services (never promise impossible downloads)
        foreach (var (fragment, name) in DrmProtectedPlatforms)
        {
            if (host == fragment || host.EndsWith("." + fragment))
            {
                return new SourceDetectionResult(
                    trimmed, DownloadEngineType.UnsupportedDrm, $"{name} (DRM)", "DRM Protected",
                    UrlContentType.GenericMedia, IsSupported: false,
                    EngineDisplayName: "Unsupported (DRM)",
                    Note: $"{name} uses DRM / subscription protection and cannot be downloaded.");
            }
        }

        // 3. Dedicated HLS / DASH stream manifest engine (FFmpeg)
        if (StreamManifestExtensions.Contains(ext) ||
            path.Contains("/manifest.mpd") || path.Contains(".m3u8"))
        {
            var kind = ext == ".mpd" || path.Contains(".mpd") ? "DASH Stream" : "HLS Stream";
            return new SourceDetectionResult(
                trimmed, DownloadEngineType.HlsDashStream, "Streaming Media", kind,
                UrlContentType.GenericMedia, IsSupported: true,
                EngineDisplayName: "FFmpeg Stream Engine (HLS/DASH)",
                Note: "Direct manifest remux/conversion via FFmpeg.");
        }

        // 4. Dedicated Direct HTTP Audio/Video File engine (native HttpClient + resume + optional FFmpeg)
        if (DirectAudioExtensions.Contains(ext))
        {
            return new SourceDetectionResult(
                trimmed, DownloadEngineType.DirectMediaHttp, "Direct Audio File", ext.TrimStart('.').ToUpperInvariant(),
                UrlContentType.GenericMedia, IsSupported: true,
                EngineDisplayName: "Direct HTTP Engine",
                Note: "Direct file download with resume and format conversion.");
        }

        if (DirectVideoExtensions.Contains(ext))
        {
            return new SourceDetectionResult(
                trimmed, DownloadEngineType.DirectMediaHttp, "Direct Video File", ext.TrimStart('.').ToUpperInvariant(),
                UrlContentType.GenericMedia, IsSupported: true,
                EngineDisplayName: "Direct HTTP Engine",
                Note: "Direct file download with resume and format conversion.");
        }

        // 5. Dedicated Podcast / RSS Feed parser engine (native XML + Direct HTTP episode downloader)
        if (IsPodcastOrRssUrl(host, path, query, ext))
        {
            return new SourceDetectionResult(
                trimmed, DownloadEngineType.PodcastRssFeed, "Podcast / RSS Feed", "Audio Feed",
                UrlContentType.GenericMedia, IsSupported: true,
                EngineDisplayName: "Podcast & RSS Feed Engine",
                Note: "Parses RSS/Atom podcast episodes for preview, playback, and direct download.");
        }

        // 6. Site-profiled Multi-Site Extractor Engine (yt-dlp non-YouTube profiles)
        return DetectMultiSitePlatform(trimmed, host, path);
    }

    private static bool IsPodcastOrRssUrl(string host, string path, string query, string ext)
    {
        if (ext is ".rss" or ".xml" or ".atom") return true;
        if (path.EndsWith("/feed") || path.EndsWith("/feed/") || path.EndsWith("/rss") || path.EndsWith("/rss/") ||
            path.Contains("/podcast/rss") || path.Contains("/feeds/"))
            return true;
        if (query.Contains("format=rss") || query.Contains("feed=podcast"))
            return true;
        if (host.StartsWith("feeds.") ||
            host.Contains("anchor.fm") && path.Contains("/podcast/rss") ||
            host.Contains("buzzsprout.com") && ext == ".rss" ||
            host.Contains("simplecast.com") ||
            host.Contains("megaphone.fm") ||
            host.Contains("transistor.fm") && path.Contains("rss") ||
            host.Contains("podbean.com") && path.Contains("feed"))
            return true;
        return false;
    }

    private static SourceDetectionResult DetectMultiSitePlatform(string url, string host, string path)
    {
        static SourceDetectionResult Multi(
            string url,
            string platform,
            string kind,
            bool mayNeedCookies = false,
            string note = "",
            IReadOnlyList<string>? extraArgs = null) =>
            new(
                url,
                DownloadEngineType.YtDlpMultiSite,
                platform,
                kind,
                UrlContentType.GenericMedia,
                IsSupported: true,
                MayRequireCookies: mayNeedCookies,
                EngineDisplayName: "Multi-Site Extractor (yt-dlp)",
                Note: note,
                ExtraYtDlpArgs: extraArgs);

        if (host == "soundcloud.com" || host.EndsWith(".soundcloud.com") || host == "on.soundcloud.com")
            return Multi(url, "SoundCloud", path.Contains("/sets/") ? "Playlist / Set" : "Audio Track",
                note: "Public SoundCloud tracks and playlists.",
                extraArgs: ["--extractor-retries", "3"]);

        if (host == "vimeo.com" || host.EndsWith(".vimeo.com"))
            return Multi(url, "Vimeo", "Video",
                note: "Public Vimeo videos.",
                extraArgs: ["--add-header", "Referer:https://vimeo.com/", "--extractor-retries", "3"]);

        if (host == "dailymotion.com" || host.EndsWith(".dailymotion.com") || host == "dai.ly")
            return Multi(url, "Dailymotion", path.Contains("/playlist/") ? "Playlist" : "Video",
                note: "Public Dailymotion videos and playlists.",
                extraArgs: ["--extractor-retries", "3"]);

        if (host == "tiktok.com" || host.EndsWith(".tiktok.com") || host == "vm.tiktok.com" || host == "vt.tiktok.com")
            return Multi(url, "TikTok", "Short Video",
                mayNeedCookies: false,
                note: "Public TikTok videos (some regions may require cookies.txt).",
                extraArgs: ["--extractor-retries", "3", "--http-chunk-size", "10M"]);

        if (host == "instagram.com" || host.EndsWith(".instagram.com") || host == "instagr.am")
            return Multi(url, "Instagram", path.Contains("/reel") ? "Reel" : "Post / Video",
                mayNeedCookies: true,
                note: "Public posts/reels; private or rate-limited posts require cookies.txt in Settings.",
                extraArgs: ["--extractor-retries", "3"]);

        if (host == "facebook.com" || host.EndsWith(".facebook.com") || host == "fb.watch" || host == "fb.com")
            return Multi(url, "Facebook", path.Contains("/reel") ? "Reel" : "Video",
                mayNeedCookies: true,
                note: "Public Facebook videos and Reels; private posts require cookies.txt.",
                extraArgs: ["--extractor-retries", "3"]);

        if (host == "x.com" || host == "twitter.com" || host.EndsWith(".twitter.com") || host == "fxtwitter.com" || host == "vxtwitter.com")
            return Multi(url, "X (Twitter)", path.Contains("/spaces/") ? "Audio Space" : "Video / Media",
                mayNeedCookies: true,
                note: "Public X/Twitter videos and Spaces; age-restricted posts may require cookies.txt.",
                extraArgs: ["--extractor-retries", "3"]);

        if (host == "twitch.tv" || host.EndsWith(".twitch.tv") || host == "clips.twitch.tv")
            return Multi(url, "Twitch", path.Contains("/clip") || host.StartsWith("clips.") ? "Clip" : "VOD / Stream",
                note: "Public Twitch VODs and Clips (subscriber-only VODs require cookies.txt).",
                extraArgs: ["--extractor-retries", "3"]);

        if (host == "reddit.com" || host.EndsWith(".reddit.com") || host == "v.redd.it" || host == "redd.it")
            return Multi(url, "Reddit", "Video",
                note: "Public Reddit videos (auto-merges video & audio tracks).",
                extraArgs: ["--extractor-retries", "3"]);

        if (host == "bandcamp.com" || host.EndsWith(".bandcamp.com"))
            return Multi(url, "Bandcamp", path.Contains("/album/") ? "Album" : "Audio Track",
                note: "Public Bandcamp tracks and full albums.",
                extraArgs: ["--extractor-retries", "3"]);

        if (host == "mixcloud.com" || host.EndsWith(".mixcloud.com"))
            return Multi(url, "Mixcloud", "Audio Mix",
                note: "Public Mixcloud mixes and radio shows.",
                extraArgs: ["--extractor-retries", "3"]);

        if (host == "rumble.com" || host.EndsWith(".rumble.com"))
            return Multi(url, "Rumble", "Video",
                note: "Public Rumble videos.",
                extraArgs: ["--extractor-retries", "3"]);

        if (host == "odysee.com" || host.EndsWith(".odysee.com"))
            return Multi(url, "Odysee", "Video / Audio",
                note: "Public Odysee content.",
                extraArgs: ["--extractor-retries", "3"]);

        if (host == "bilibili.com" || host.EndsWith(".bilibili.com") || host == "b23.tv")
            return Multi(url, "Bilibili", "Video",
                note: "Public Bilibili videos.",
                extraArgs: ["--add-header", "Referer:https://www.bilibili.com/", "--extractor-retries", "3"]);

        if (host == "vk.com" || host.EndsWith(".vk.com") || host == "vkvideo.ru")
            return Multi(url, "VK Video", "Video",
                mayNeedCookies: true,
                note: "Public VK videos.",
                extraArgs: ["--extractor-retries", "3"]);

        if (host == "ok.ru" || host.EndsWith(".ok.ru"))
            return Multi(url, "OK.ru", "Video",
                note: "Public OK.ru videos.",
                extraArgs: ["--extractor-retries", "3"]);

        if (host == "archive.org" || host.EndsWith(".archive.org"))
            return Multi(url, "Internet Archive", "Audio / Video Archive",
                note: "Public Internet Archive items and collections.",
                extraArgs: ["--extractor-retries", "3"]);

        if (host == "bbc.co.uk" || host.EndsWith(".bbc.co.uk") || host == "bbc.com" || host.EndsWith(".bbc.com"))
            return Multi(url, "BBC", "Broadcast / Clip",
                note: "Public BBC clips (geo-restricted content depends on region).",
                extraArgs: ["--extractor-retries", "3"]);

        if (host == "ted.com" || host.EndsWith(".ted.com"))
            return Multi(url, "TED", "Talk Video",
                note: "Public TED Talks.",
                extraArgs: ["--extractor-retries", "3"]);

        if (host == "arte.tv" || host.EndsWith(".arte.tv"))
            return Multi(url, "ARTE", "Video",
                note: "Public ARTE videos (availability may vary by region).",
                extraArgs: ["--extractor-retries", "3"]);

        if (host == "rts.rs" || host.EndsWith(".rts.rs") || host == "rtv.rs" || host.EndsWith(".rtv.rs"))
            return Multi(url, "RTS / RTV", "Broadcast Media",
                note: "Public web media; embedded streams extracted on best-effort basis.",
                extraArgs: ["--extractor-retries", "3"]);

        if (host == "hearthis.at" || host.EndsWith(".hearthis.at") || host == "audiomack.com" || host.EndsWith(".audiomack.com"))
            return Multi(url, host.Contains("hearthis") ? "hearthis.at" : "Audiomack", "Audio",
                note: "Public audio tracks and sets.",
                extraArgs: ["--extractor-retries", "3"]);

        if (host == "kick.com" || host.EndsWith(".kick.com"))
            return Multi(url, "Kick", "VOD / Clip",
                note: "Public Kick VODs and clips.",
                extraArgs: ["--extractor-retries", "3"]);

        if (host == "pinterest.com" || host.EndsWith(".pinterest.com") || host == "pin.it")
            return Multi(url, "Pinterest", "Video Pin",
                note: "Public Pinterest video pins.",
                extraArgs: ["--extractor-retries", "3"]);

        if (host == "linkedin.com" || host.EndsWith(".linkedin.com"))
            return Multi(url, "LinkedIn", "Video",
                mayNeedCookies: true,
                note: "Public LinkedIn videos; private posts require cookies.txt.",
                extraArgs: ["--extractor-retries", "3"]);

        if (host == "streamable.com" || host.EndsWith(".streamable.com"))
            return Multi(url, "Streamable", "Video",
                note: "Public Streamable videos.",
                extraArgs: ["--extractor-retries", "3"]);

        // Generic fallback via yt-dlp's 1000+ extractors (honestly described as best-effort)
        return Multi(
            url,
            host,
            "Web Media",
            note: "Automatic multi-site detection (public non-DRM content only).",
            extraArgs: ["--extractor-retries", "2"]);
    }

    public static IReadOnlyList<(string Category, string Engine, string Platforms, string Notes)> GetSupportedSourcesSummary() =>
    [
        ("YouTube (Existing Engine)", "YouTube Existing Engine", "YouTube Videos, Shorts, Clips, Playlists, Channels, YouTube Music", "Preserved original mechanism with auto-recovery and progressive stream playback."),
        ("Video & Social Platforms", "Multi-Site Extractor (yt-dlp)", "Vimeo, Dailymotion, TikTok, Facebook, Instagram, X (Twitter), Twitch, Reddit, Rumble, Odysee, Bilibili, VK, OK.ru, Kick, Streamable, Pinterest, LinkedIn", "Public non-DRM content. Private or age-restricted posts may require cookies.txt."),
        ("Audio & Music Platforms", "Multi-Site Extractor (yt-dlp)", "SoundCloud, Bandcamp (tracks & albums), Mixcloud, Audiomack, hearthis.at, Internet Archive", "Supports audio extraction and conversion to all 10 audio formats."),
        ("Public Broadcasters & Talks", "Multi-Site Extractor (yt-dlp)", "BBC, TED, ARTE, RTS/RTV, Wikimedia, PeerTube & 1000+ yt-dlp sites", "Best-effort extraction; geo-restricted items depend on user region."),
        ("Direct Audio & Video Files", "Direct HTTP Engine (Native)", "Direct .mp3, .m4a, .flac, .wav, .ogg, .opus, .mp4, .mkv, .webm, .mov, .avi links", "No yt-dlp required. Supports Range resume, progress/speed/ETA, and FFmpeg conversion."),
        ("Live/VOD Stream Manifests", "FFmpeg Stream Engine", "HLS (.m3u8) and DASH (.mpd) public streams", "Direct FFmpeg remux or transcoding to chosen Audio/Video format."),
        ("Podcasts & Audio Feeds", "Podcast & RSS Feed Engine (Native)", "Standard RSS 2.0 & Atom podcast feeds (.rss, .xml, /feed)", "Lists episodes with titles, durations, and sizes for preview, play, or download."),
        ("Not Supported (DRM)", "Blocked / Honest Notice", "Netflix, Spotify, Disney+, Max/HBO, Prime Video, Apple TV+, Hulu, Paramount+, TIDAL, Deezer", "DRM-encrypted or paywalled platforms are intentionally not bypassed.")
    ];
}
