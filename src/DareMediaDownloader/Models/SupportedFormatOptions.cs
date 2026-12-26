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
    YouTubeChannelsOnly,
    SoundCloud
}

public enum UrlContentType
{
    Invalid,
    YouTubeVideo,
    YouTubeShort,
    YouTubeClip,
    YouTubePlaylist,
    YouTubeChannel,
    GenericMedia
}

public enum OutputNameComposition
{
    NoNumbering = 0,
    NoNumberingSubfolder = 1,
    Numbered = 2,
    NumberedSubfolder = 3
}

public sealed record UnifiedFormatOption(
    string Id,
    string DisplayName,
    MediaDownloadKind Kind,
    string Format,
    bool IsOriginal = false,
    bool IsAdvanced = false)
{
    public override string ToString() => DisplayName;
}

public sealed record OutputNameOption(OutputNameComposition Mode, string LocKey, string FallbackName)
{
    public string DisplayName { get; set; } = FallbackName;
    public override string ToString() => DisplayName;
}

public sealed record SeekStepOption(int Seconds, string DisplayName)
{
    public override string ToString() => DisplayName;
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

public sealed class MediaFormatEntry
{
    public string FormatId { get; init; } = string.Empty;
    public string Extension { get; init; } = string.Empty;
    public string Resolution { get; init; } = string.Empty;
    public string VideoCodec { get; init; } = string.Empty;
    public string AudioCodec { get; init; } = string.Empty;
    public string BitrateDisplay { get; init; } = string.Empty;
    public string FileSizeDisplay { get; init; } = string.Empty;
    public string Note { get; init; } = string.Empty;
    public bool IsAudioOnly { get; init; }
    public bool IsVideoOnly { get; init; }

    public string Summary =>
        $"[{FormatId}] {Extension.ToUpperInvariant()} | {(IsAudioOnly ? "Audio" : (string.IsNullOrWhiteSpace(Resolution) ? "Video" : Resolution))} | {BitrateDisplay} | {FileSizeDisplay} {(string.IsNullOrWhiteSpace(Note) ? "" : $"({Note})")}";

    public string TechnicalDetails =>
        $"Format ID: {FormatId}\nExtension: {Extension}\nResolution: {Resolution}\nVideo Codec: {VideoCodec}\nAudio Codec: {AudioCodec}\nBitrate: {BitrateDisplay}\nSize: {FileSizeDisplay}\nNote: {Note}";

    public override string ToString() => Summary;
}

public sealed class VideoCommentItem
{
    public string Id { get; init; } = string.Empty;
    public string ParentId { get; init; } = "root";
    public string Author { get; init; } = string.Empty;
    public string Text { get; init; } = string.Empty;
    public string TimestampText { get; init; } = string.Empty;
    public long LikeCount { get; init; }
    public List<VideoCommentItem> Replies { get; } = [];

    public string TreeLabel
    {
        get
        {
            var flat = Text.Replace("\r", " ").Replace("\n", " ").Trim();
            if (flat.Length > 120) flat = flat[..120] + " **";
            return $"{Author}: {flat} ({LikeCount} likes)";
        }
    }

    public string FullDetails =>
        $"Author: {Author}\nDate: {TimestampText}\nLikes: {LikeCount}\n\n{Text}";
}

public sealed class AudioTrackInfo
{
    public int StreamIndex { get; init; }
    public int AudioOrderIndex { get; init; }
    public string CodecName { get; init; } = string.Empty;
    public string Language { get; init; } = "und";
    public string Title { get; init; } = string.Empty;
    public int Channels { get; init; }
    public string SampleRate { get; init; } = string.Empty;
    public string BitRate { get; init; } = string.Empty;

    public string Summary =>
        $"Track #{AudioOrderIndex + 1} (Stream {StreamIndex}) — {CodecName.ToUpperInvariant()}, {Channels}ch, {Language}" +
        (string.IsNullOrWhiteSpace(Title) ? "" : $" — {Title}");

    public string TechnicalInfo =>
        $"Stream Index: {StreamIndex}\nAudio Track: #{AudioOrderIndex + 1}\nCodec: {CodecName}\nLanguage: {Language}\nTitle: {Title}\nChannels: {Channels}\nSample Rate: {SampleRate}\nBitrate: {BitRate}";

    public override string ToString() => Summary;
}

public sealed class DetailedMediaInfo
{
    public string Title { get; init; } = string.Empty;
    public string Url { get; init; } = string.Empty;
    public string Author { get; init; } = string.Empty;
    public string ChannelUrl { get; init; } = string.Empty;
    public string UploadDate { get; init; } = string.Empty;
    public string DurationDisplay { get; init; } = "-";
    public long ViewCount { get; init; }
    public long LikeCount { get; init; }
    public long CommentCount { get; init; }
    public long SubscriberCount { get; init; }
    public string Category { get; init; } = string.Empty;
    public string Tags { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public bool IsLive { get; init; }
    public UrlContentType ContentType { get; init; } = UrlContentType.YouTubeVideo;
    public List<MediaSearchResult> Videos { get; } = [];
    public List<MediaSearchResult> Playlists { get; } = [];
}

public static class SupportedFormatOptions
{
    /// <summary>
    /// TCA-style unified format list for the URL tab and Quick Settings.
    /// </summary>
    public static IReadOnlyList<UnifiedFormatOption> UnifiedFormats { get; } =
    [
        // Audio formats
        new("audio:mp3", "MP3 Audio (default)", MediaDownloadKind.Audio, "mp3"),
        new("audio:m4a", "M4A Audio (AAC)", MediaDownloadKind.Audio, "m4a"),
        new("audio:opus", "Opus Audio", MediaDownloadKind.Audio, "opus"),
        new("audio:flac", "FLAC Audio (Lossless)", MediaDownloadKind.Audio, "flac"),
        new("audio:ogg", "OGG Audio (Vorbis)", MediaDownloadKind.Audio, "ogg"),
        new("audio:wav", "WAV Audio (PCM)", MediaDownloadKind.Audio, "wav"),
        new("audio:aac", "AAC Audio", MediaDownloadKind.Audio, "aac"),
        new("audio:wma", "WMA Audio", MediaDownloadKind.Audio, "wma"),
        new("audio:aiff", "AIFF Audio", MediaDownloadKind.Audio, "aiff"),
        new("audio:ac3", "AC3 Audio (Dolby)", MediaDownloadKind.Audio, "ac3"),
        // Video formats
        new("video:mp4", "MP4 Video", MediaDownloadKind.Video, "mp4"),
        new("video:mkv", "MKV Video", MediaDownloadKind.Video, "mkv"),
        new("video:webm", "WebM Video", MediaDownloadKind.Video, "webm"),
        new("video:mov", "MOV Video", MediaDownloadKind.Video, "mov"),
        new("video:avi", "AVI Video", MediaDownloadKind.Video, "avi"),
        new("video:wmv", "WMV Video", MediaDownloadKind.Video, "wmv"),
        new("video:flv", "FLV Video", MediaDownloadKind.Video, "flv"),
        new("video:mpg", "MPEG / MPG Video", MediaDownloadKind.Video, "mpg"),
        new("video:m2ts", "M2TS / TS Video", MediaDownloadKind.Video, "ts"),
        new("video:3gp", "3GP Video", MediaDownloadKind.Video, "3gp"),
        // Special TCA modes
        new("original", "Original format (no conversion)", MediaDownloadKind.Video, "original", IsOriginal: true)
    ];

    public static IReadOnlyList<SeekStepOption> SeekSteps { get; } =
    [
        new(1, "1 second"),
        new(5, "5 seconds"),
        new(10, "10 seconds"),
        new(15, "15 seconds"),
        new(30, "30 seconds"),
        new(60, "1 minute"),
        new(300, "5 minutes"),
        new(600, "10 minutes"),
        new(900, "15 minutes")
    ];

    public static IReadOnlyList<int> SearchLimits { get; } = [10, 25, 50, 75, 100, 250, 500];
    public static IReadOnlyList<int> ExtractionTimeouts { get; } = [2, 5, 10, 15];
    public static IReadOnlyList<int> UpdateIntervals { get; } = [0, 30, 45, 60, 180, 360];

    /// <summary>
    /// 10 distinct functional audio formats: 4 directly available/native + 6 FFmpeg-converted.
    /// </summary>
    public static IReadOnlyList<AudioFormatPreset> ContextAudioFormats { get; } =
    [
        new("mp3-192", "MP3 – 192 kbps", "mp3", "192K", FormatCategory.NativeAvailable, "_1. MP3 (192 kbps)"),
        new("m4a", "M4A – AAC", "m4a", "0", FormatCategory.NativeAvailable, "_2. M4A (AAC)"),
        new("opus", "OPUS", "opus", "0", FormatCategory.NativeAvailable, "_3. OPUS"),
        new("aac", "AAC", "aac", "0", FormatCategory.NativeAvailable, "_4. AAC"),
        new("flac", "FLAC (FFmpeg)", "flac", "0", FormatCategory.ConvertedFfmpeg, "_5. FLAC (FFmpeg)"),
        new("wav", "WAV (FFmpeg)", "wav", "0", FormatCategory.ConvertedFfmpeg, "_6. WAV (FFmpeg)"),
        new("ogg", "OGG Vorbis (FFmpeg)", "ogg", "0", FormatCategory.ConvertedFfmpeg, "_7. OGG Vorbis (FFmpeg)"),
        new("wma", "WMA (FFmpeg)", "wma", "192K", FormatCategory.ConvertedFfmpeg, "_8. WMA (FFmpeg)"),
        new("aiff", "AIFF (FFmpeg)", "aiff", "0", FormatCategory.ConvertedFfmpeg, "_9. AIFF (FFmpeg)"),
        new("ac3", "AC3 (FFmpeg)", "ac3", "192K", FormatCategory.ConvertedFfmpeg, "_0. AC3 (FFmpeg)")
    ];

    public static IReadOnlyList<AudioFormatPreset> NativeAudioFormats =>
        ContextAudioFormats.Where(f => f.Category == FormatCategory.NativeAvailable).ToList();

    public static IReadOnlyList<AudioFormatPreset> ConvertedAudioFormats =>
        ContextAudioFormats.Where(f => f.Category == FormatCategory.ConvertedFfmpeg).ToList();

    public static IReadOnlyList<AudioFormatPreset> AudioPresets { get; } =
    [
        new("mp3-64", "MP3 – 64 kbps (Data Saver)", "mp3", "64K", FormatCategory.NativeAvailable),
        new("mp3-128", "MP3 – 128 kbps", "mp3", "128K", FormatCategory.NativeAvailable),
        new("mp3-192", "MP3 – 192 kbps (Recommended)", "mp3", "192K", FormatCategory.NativeAvailable),
        new("mp3-256", "MP3 – 256 kbps", "mp3", "256K", FormatCategory.NativeAvailable),
        new("mp3-320", "MP3 – 320 kbps (Highest MP3)", "mp3", "320K", FormatCategory.NativeAvailable),
        new("m4a", "M4A – AAC", "m4a", "0", FormatCategory.NativeAvailable),
        new("opus", "OPUS", "opus", "0", FormatCategory.NativeAvailable),
        new("aac", "AAC", "aac", "0", FormatCategory.NativeAvailable),
        new("flac", "FLAC – Lossless (FFmpeg)", "flac", "0", FormatCategory.ConvertedFfmpeg),
        new("wav", "WAV – PCM (FFmpeg)", "wav", "0", FormatCategory.ConvertedFfmpeg),
        new("ogg", "OGG – Vorbis (FFmpeg)", "ogg", "0", FormatCategory.ConvertedFfmpeg),
        new("wma", "WMA (FFmpeg)", "wma", "192K", FormatCategory.ConvertedFfmpeg),
        new("aiff", "AIFF (FFmpeg)", "aiff", "0", FormatCategory.ConvertedFfmpeg),
        new("ac3", "AC3 (FFmpeg)", "ac3", "192K", FormatCategory.ConvertedFfmpeg)
    ];

    public static IReadOnlyList<string> AudioFormatNames { get; } =
    [
        "MP3", "M4A", "OPUS", "AAC", "FLAC", "WAV", "OGG", "WMA", "AIFF", "AC3"
    ];

    public static IReadOnlyList<string> AudioBitrates { get; } =
    [
        "64", "128", "192", "256", "320"
    ];

    public static IReadOnlyList<VideoFormatOption> VideoFormats { get; } =
    [
        new("mp4", "MP4", FormatCategory.NativeAvailable, "_1. MP4"),
        new("mkv", "MKV (Matroska)", FormatCategory.NativeAvailable, "_2. MKV"),
        new("webm", "WEBM", FormatCategory.NativeAvailable, "_3. WEBM"),
        new("mov", "MOV (QuickTime)", FormatCategory.NativeAvailable, "_4. MOV"),
        new("avi", "AVI (FFmpeg)", FormatCategory.ConvertedFfmpeg, "_5. AVI (FFmpeg)"),
        new("wmv", "WMV (FFmpeg)", FormatCategory.ConvertedFfmpeg, "_6. WMV (FFmpeg)"),
        new("flv", "FLV (FFmpeg)", FormatCategory.ConvertedFfmpeg, "_7. FLV (FFmpeg)"),
        new("mpg", "MPEG (FFmpeg)", FormatCategory.ConvertedFfmpeg, "_8. MPEG (FFmpeg)"),
        new("ts", "M2TS / TS (FFmpeg)", FormatCategory.ConvertedFfmpeg, "_9. M2TS / TS (FFmpeg)"),
        new("3gp", "3GP (FFmpeg)", FormatCategory.ConvertedFfmpeg, "_0. 3GP (FFmpeg)")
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
        new("best", "Best Available", null)
    ];

    public static UnifiedFormatOption FindUnifiedFormat(string id) =>
        UnifiedFormats.FirstOrDefault(u => string.Equals(u.Id, id, StringComparison.OrdinalIgnoreCase))
        ?? UnifiedFormats[0];

    public static AudioFormatPreset FindAudioPreset(string format, string quality)
    {
        var fmt = (format ?? "mp3").Trim().ToLowerInvariant();
        var q = (quality ?? "192").Trim().Replace("K", "", StringComparison.OrdinalIgnoreCase);

        if (fmt == "mp3")
        {
            return AudioPresets.FirstOrDefault(p => p.Format == "mp3" && p.Quality.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                   ?? AudioPresets[2];
        }

        return AudioPresets.FirstOrDefault(p => p.Format == fmt) ?? AudioPresets[2];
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
