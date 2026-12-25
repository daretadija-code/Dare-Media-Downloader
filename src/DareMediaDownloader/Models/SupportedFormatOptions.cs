namespace DareMediaDownloader.Models;

public enum MediaDownloadKind
{
    Audio,
    Video
}

public enum FormatCategory
{
    NativeAvailable,
    ConvertedFfmpeg
}

public enum DownloadStatus
{
    Queued,
    Downloading,
    Converting,
    Paused,
    Completed,
    Cancelled,
    Failed
}

public enum SearchScope
{
    YouTubeVideosAndPlaylists,
    YouTubeVideosOnly,
    YouTubePlaylistsOnly,
    SoundCloud
}

public sealed record AudioFormatPreset(
    string Id,
    string DisplayName,
    string Format,
    string Quality,
    FormatCategory Category = FormatCategory.NativeAvailable,
    string MenuHeader = "")
{
    public string EffectiveMenuHeader => string.IsNullOrWhiteSpace(MenuHeader) ? DisplayName : MenuHeader;
    public override string ToString() => DisplayName;
}

public sealed record VideoFormatOption(
    string Id,
    string DisplayName,
    FormatCategory Category = FormatCategory.NativeAvailable,
    string MenuHeader = "")
{
    public string EffectiveMenuHeader => string.IsNullOrWhiteSpace(MenuHeader) ? DisplayName : MenuHeader;
    public override string ToString() => DisplayName;
}

public sealed record VideoResolutionOption(string Id, string DisplayName, int? MaxHeight)
{
    public override string ToString() => DisplayName;
}

public sealed record SearchScopeOption(SearchScope Scope, string DisplayName)
{
    public override string ToString() => DisplayName;
}

public static class SupportedFormatOptions
{
    /// <summary>
    /// 10 distinct functional audio formats: 4 directly available/native + 6 FFmpeg-converted.
    /// </summary>
    public static IReadOnlyList<AudioFormatPreset> ContextAudioFormats { get; } =
    [
        // Dostupni / izvorni (4)
        new("mp3-192", "MP3 – 192 kbps (Univerzalni)", "mp3", "192K", FormatCategory.NativeAvailable, "_1. MP3 (192 kbps)"),
        new("m4a", "M4A – AAC izvorni audio", "m4a", "0", FormatCategory.NativeAvailable, "_2. M4A (AAC izvorni)"),
        new("opus", "OPUS – Visoki kvalitet (izvorni)", "opus", "0", FormatCategory.NativeAvailable, "_3. OPUS (izvorni)"),
        new("aac", "AAC – Napredni audio", "aac", "0", FormatCategory.NativeAvailable, "_4. AAC (napredni)"),

        // Konvertovani putem FFmpeg (6)
        new("flac", "FLAC – Bez gubitka (FFmpeg)", "flac", "0", FormatCategory.ConvertedFfmpeg, "_5. FLAC (FFmpeg)"),
        new("wav", "WAV – Nekomprimovani PCM (FFmpeg)", "wav", "0", FormatCategory.ConvertedFfmpeg, "_6. WAV (FFmpeg)"),
        new("ogg", "OGG – Vorbis (FFmpeg)", "ogg", "0", FormatCategory.ConvertedFfmpeg, "_7. OGG Vorbis (FFmpeg)"),
        new("wma", "WMA – Windows Media Audio (FFmpeg)", "wma", "192K", FormatCategory.ConvertedFfmpeg, "_8. WMA (FFmpeg)"),
        new("aiff", "AIFF – Studijski PCM (FFmpeg)", "aiff", "0", FormatCategory.ConvertedFfmpeg, "_9. AIFF (FFmpeg)"),
        new("ac3", "AC3 – Dolby Digital (FFmpeg)", "ac3", "192K", FormatCategory.ConvertedFfmpeg, "_0. AC3 (FFmpeg)")
    ];

    public static IReadOnlyList<AudioFormatPreset> NativeAudioFormats =>
        ContextAudioFormats.Where(f => f.Category == FormatCategory.NativeAvailable).ToList();

    public static IReadOnlyList<AudioFormatPreset> ConvertedAudioFormats =>
        ContextAudioFormats.Where(f => f.Category == FormatCategory.ConvertedFfmpeg).ToList();

    /// <summary>
    /// Full audio preset list for combo boxes (includes MP3 128/192/320 + all other 9 formats).
    /// </summary>
    public static IReadOnlyList<AudioFormatPreset> AudioPresets { get; } =
    [
        new("mp3-128", "MP3 – 128 kbps", "mp3", "128K", FormatCategory.NativeAvailable),
        new("mp3-192", "MP3 – 192 kbps (Preporučeno)", "mp3", "192K", FormatCategory.NativeAvailable),
        new("mp3-320", "MP3 – 320 kbps (Najviši MP3 kvalitet)", "mp3", "320K", FormatCategory.NativeAvailable),
        new("m4a", "M4A – AAC izvorni audio", "m4a", "0", FormatCategory.NativeAvailable),
        new("opus", "OPUS – Visoki kvalitet (izvorni)", "opus", "0", FormatCategory.NativeAvailable),
        new("aac", "AAC – Napredni audio", "aac", "0", FormatCategory.NativeAvailable),
        new("flac", "FLAC – Bez gubitka kvaliteta (FFmpeg)", "flac", "0", FormatCategory.ConvertedFfmpeg),
        new("wav", "WAV – Nekomprimovani PCM (FFmpeg)", "wav", "0", FormatCategory.ConvertedFfmpeg),
        new("ogg", "OGG – Vorbis (FFmpeg)", "ogg", "0", FormatCategory.ConvertedFfmpeg),
        new("wma", "WMA – Windows Media Audio (FFmpeg)", "wma", "192K", FormatCategory.ConvertedFfmpeg),
        new("aiff", "AIFF – Studijski PCM (FFmpeg)", "aiff", "0", FormatCategory.ConvertedFfmpeg),
        new("ac3", "AC3 – Dolby Digital (FFmpeg)", "ac3", "192K", FormatCategory.ConvertedFfmpeg)
    ];

    public static IReadOnlyList<string> AudioFormatNames { get; } =
    [
        "MP3", "M4A", "OPUS", "AAC", "FLAC", "WAV", "OGG", "WMA", "AIFF", "AC3"
    ];

    public static IReadOnlyList<string> AudioBitrates { get; } =
    [
        "128", "192", "320"
    ];

    /// <summary>
    /// 10 distinct functional video formats: 4 directly available/remux + 6 FFmpeg-converted.
    /// </summary>
    public static IReadOnlyList<VideoFormatOption> VideoFormats { get; } =
    [
        // Dostupni / izvorni (4)
        new("mp4", "MP4 (Najšira kompatibilnost)", FormatCategory.NativeAvailable, "_1. MP4 (univerzalni)"),
        new("mkv", "MKV (Matroska – bez gubitka)", FormatCategory.NativeAvailable, "_2. MKV (Matroska)"),
        new("webm", "WEBM (Izvorni web video)", FormatCategory.NativeAvailable, "_3. WEBM (izvorni)"),
        new("mov", "MOV (QuickTime / Apple)", FormatCategory.NativeAvailable, "_4. MOV (QuickTime)"),

        // Konvertovani putem FFmpeg (6)
        new("avi", "AVI (MPEG-4 / MP3 – FFmpeg)", FormatCategory.ConvertedFfmpeg, "_5. AVI (FFmpeg)"),
        new("wmv", "WMV (Windows Media Video – FFmpeg)", FormatCategory.ConvertedFfmpeg, "_6. WMV (FFmpeg)"),
        new("flv", "FLV (Flash Video – FFmpeg)", FormatCategory.ConvertedFfmpeg, "_7. FLV (FFmpeg)"),
        new("mpg", "MPEG (MPEG-2 DVD/TV – FFmpeg)", FormatCategory.ConvertedFfmpeg, "_8. MPEG (FFmpeg)"),
        new("ts", "TS (MPEG Transport Stream – FFmpeg)", FormatCategory.ConvertedFfmpeg, "_9. TS (FFmpeg)"),
        new("3gp", "3GP (Mobilni video – FFmpeg)", FormatCategory.ConvertedFfmpeg, "_0. 3GP (FFmpeg)")
    ];

    public static IReadOnlyList<VideoFormatOption> NativeVideoFormats =>
        VideoFormats.Where(f => f.Category == FormatCategory.NativeAvailable).ToList();

    public static IReadOnlyList<VideoFormatOption> ConvertedVideoFormats =>
        VideoFormats.Where(f => f.Category == FormatCategory.ConvertedFfmpeg).ToList();

    public static IReadOnlyList<VideoResolutionOption> VideoResolutions { get; } =
    [
        new("360p", "360p", 360),
        new("480p", "480p", 480),
        new("720p", "720p HD", 720),
        new("1080p", "1080p Full HD", 1080),
        new("1440p", "1440p Quad HD", 1440),
        new("2160p", "2160p 4K Ultra HD", 2160),
        new("best", "Najbolji dostupan kvalitet", null)
    ];

    public static AudioFormatPreset FindAudioPreset(string format, string quality)
    {
        var fmt = (format ?? "mp3").Trim().ToLowerInvariant();
        var q = (quality ?? "192").Trim().Replace("K", "", StringComparison.OrdinalIgnoreCase);

        if (fmt == "mp3")
        {
            return AudioPresets.FirstOrDefault(p => p.Format == "mp3" && p.Quality.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                   ?? AudioPresets[1];
        }

        return AudioPresets.FirstOrDefault(p => p.Format == fmt) ?? AudioPresets[1];
    }

    public static VideoResolutionOption FindVideoResolution(string id)
    {
        return VideoResolutions.FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase))
               ?? VideoResolutions[3];
    }

    public static VideoFormatOption FindVideoFormat(string id)
    {
        return VideoFormats.FirstOrDefault(f => string.Equals(f.Id, id, StringComparison.OrdinalIgnoreCase))
               ?? VideoFormats[0];
    }
}
