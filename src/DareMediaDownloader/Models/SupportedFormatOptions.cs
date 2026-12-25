namespace DareMediaDownloader.Models;

public enum MediaDownloadKind
{
    Audio,
    Video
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

public sealed record AudioFormatPreset(string Id, string DisplayName, string Format, string Quality)
{
    public override string ToString() => DisplayName;
}

public sealed record VideoFormatOption(string Id, string DisplayName)
{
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
    public static IReadOnlyList<AudioFormatPreset> AudioPresets { get; } =
    [
        new("mp3-128", "MP3 – 128 kbps", "mp3", "128K"),
        new("mp3-192", "MP3 – 192 kbps (Preporučeno)", "mp3", "192K"),
        new("mp3-320", "MP3 – 320 kbps (Najviši MP3 kvalitet)", "mp3", "320K"),
        new("m4a", "M4A – AAC audio", "m4a", "0"),
        new("aac", "AAC – Napredni audio", "aac", "0"),
        new("wav", "WAV – Nekomprimovani zvuk", "wav", "0"),
        new("flac", "FLAC – Bez gubitka kvaliteta (ako izvor podržava)", "flac", "0")
    ];

    public static IReadOnlyList<string> AudioFormatNames { get; } =
    [
        "MP3", "M4A", "AAC", "WAV", "FLAC"
    ];

    public static IReadOnlyList<string> AudioBitrates { get; } =
    [
        "128", "192", "320"
    ];

    public static IReadOnlyList<VideoFormatOption> VideoFormats { get; } =
    [
        new("mp4", "MP4 (Najšira kompatibilnost)"),
        new("mkv", "MKV (Matroska)"),
        new("webm", "WebM")
    ];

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
