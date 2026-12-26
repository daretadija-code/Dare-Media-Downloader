using DareMediaDownloader.Models;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace DareMediaDownloader.Services;

/// <summary>
/// Handles verified FFmpeg audio & video format conversions for all 10 audio and 10 video formats.
/// </summary>
public sealed class FfmpegConversionService
{
    private readonly PortablePathService _paths;

    public FfmpegConversionService(PortablePathService paths)
    {
        _paths = paths;
    }

    public string FfmpegPath => _paths.ResolveFfmpegPath();
    public string FfprobePath => _paths.ResolveToolPath("ffprobe.exe");

    /// <summary>
    /// Formats that yt-dlp cannot output directly via --audio-format or --merge-output-format
    /// (or where container codec compatibility requires FFmpeg transcoding).
    /// </summary>
    public static bool RequiresFfmpegPostConversion(MediaDownloadKind kind, string format)
    {
        var fmt = (format ?? string.Empty).Trim().ToLowerInvariant();
        if (kind == MediaDownloadKind.Audio)
        {
            return fmt is "wma" or "aiff" or "ac3" or "ogg";
        }

        // Video formats that require FFmpeg transcoding for guaranteed codec/container compatibility
        return fmt is "avi" or "wmv" or "flv" or "mpg" or "ts" or "3gp";
    }

    /// <summary>
    /// Maps a user-facing audio format name to yt-dlp's --audio-format argument when yt-dlp handles it natively.
    /// </summary>
    public static string MapToYtDlpAudioFormat(string format)
    {
        var fmt = (format ?? "mp3").Trim().ToLowerInvariant();
        return fmt switch
        {
            "ogg" => "vorbis",
            "mp3" or "m4a" or "opus" or "aac" or "flac" or "wav" => fmt,
            _ => "wav" // Intermediate lossless audio for FFmpeg post-conversion (wma, aiff, ac3)
        };
    }

    public static List<string> BuildAudioConversionArgs(string inputPath, string outputPath, string format, string? quality = null)
    {
        var fmt = (format ?? "mp3").Trim().ToLowerInvariant();
        var bitrate = NormalizeBitrate(quality, "192k");

        var args = new List<string> { "-y", "-hide_banner", "-loglevel", "error", "-i", inputPath, "-vn" };

        switch (fmt)
        {
            case "mp3":
                args.AddRange(["-c:a", "libmp3lame", "-b:a", bitrate]);
                break;
            case "m4a":
                args.AddRange(["-c:a", "aac", "-b:a", bitrate]);
                break;
            case "opus":
                args.AddRange(["-c:a", "libopus", "-b:a", "160k"]);
                break;
            case "aac":
                args.AddRange(["-c:a", "aac", "-b:a", bitrate, "-f", "adts"]);
                break;
            case "flac":
                args.AddRange(["-c:a", "flac"]);
                break;
            case "wav":
                args.AddRange(["-c:a", "pcm_s16le"]);
                break;
            case "ogg":
                args.AddRange(["-c:a", "libvorbis", "-q:a", "5"]);
                break;
            case "wma":
                args.AddRange(["-c:a", "wmav2", "-b:a", bitrate]);
                break;
            case "aiff":
                args.AddRange(["-c:a", "pcm_s16be"]);
                break;
            case "ac3":
                args.AddRange(["-c:a", "ac3", "-b:a", bitrate]);
                break;
            default:
                throw new NotSupportedException($"Audio format '{format}' nije podržan.");
        }

        args.Add(outputPath);
        return args;
    }

    public static List<string> BuildVideoConversionArgs(string inputPath, string outputPath, string format)
    {
        var fmt = (format ?? "mp4").Trim().ToLowerInvariant();
        var args = new List<string> { "-y", "-hide_banner", "-loglevel", "error", "-i", inputPath };

        switch (fmt)
        {
            case "mp4":
                args.AddRange(["-c:v", "libx264", "-preset", "veryfast", "-crf", "23", "-c:a", "aac", "-b:a", "192k", "-movflags", "+faststart"]);
                break;
            case "mkv":
                args.AddRange(["-c:v", "libx264", "-preset", "veryfast", "-crf", "23", "-c:a", "aac", "-b:a", "192k"]);
                break;
            case "webm":
                args.AddRange(["-c:v", "libvpx", "-b:v", "1500k", "-c:a", "libvorbis", "-q:a", "4"]);
                break;
            case "mov":
                args.AddRange(["-c:v", "libx264", "-preset", "veryfast", "-crf", "23", "-c:a", "aac", "-b:a", "192k"]);
                break;
            case "avi":
                args.AddRange(["-c:v", "mpeg4", "-q:v", "4", "-c:a", "libmp3lame", "-b:a", "192k"]);
                break;
            case "wmv":
                args.AddRange(["-c:v", "wmv2", "-b:v", "2500k", "-c:a", "wmav2", "-b:a", "192k"]);
                break;
            case "flv":
                args.AddRange(["-c:v", "flv1", "-b:v", "2000k", "-c:a", "libmp3lame", "-ar", "44100", "-b:a", "128k"]);
                break;
            case "mpg":
                args.AddRange(["-c:v", "mpeg2video", "-b:v", "3000k", "-c:a", "mp2", "-b:a", "192k"]);
                break;
            case "ts":
                args.AddRange(["-c:v", "libx264", "-preset", "veryfast", "-crf", "23", "-c:a", "aac", "-b:a", "192k", "-f", "mpegts"]);
                break;
            case "3gp":
                args.AddRange(["-c:v", "mpeg4", "-s", "352x288", "-b:v", "400k", "-c:a", "aac", "-ar", "44100", "-ac", "1", "-b:a", "64k"]);
                break;
            default:
                throw new NotSupportedException($"Video format '{format}' nije podržan.");
        }

        args.Add(outputPath);
        return args;
    }

    public async Task<(bool Success, string OutputPath, string ErrorMessage)> ConvertMediaAsync(
        string inputPath,
        MediaDownloadKind kind,
        string targetFormat,
        string? quality = null,
        bool deleteSourceOnSuccess = false,
        CancellationToken ct = default)
    {
        if (!File.Exists(FfmpegPath))
            return (false, string.Empty, "ffmpeg.exe nije pronađen u folderu tools.");

        if (!File.Exists(inputPath))
            return (false, string.Empty, $"Ulazna datoteka nije pronađena: {inputPath}");

        var fmt = targetFormat.Trim().ToLowerInvariant();
        var dir = Path.GetDirectoryName(inputPath) ?? ".";
        var baseName = Path.GetFileNameWithoutExtension(inputPath);
        var outputPath = Path.Combine(dir, $"{baseName}.{fmt}");

        if (string.Equals(Path.GetFullPath(inputPath), Path.GetFullPath(outputPath), StringComparison.OrdinalIgnoreCase))
        {
            outputPath = Path.Combine(dir, $"{baseName}_converted.{fmt}");
        }

        var args = kind == MediaDownloadKind.Audio
            ? BuildAudioConversionArgs(inputPath, outputPath, fmt, quality)
            : BuildVideoConversionArgs(inputPath, outputPath, fmt);

        var (exitCode, _, stdErr) = await RunToolAsync(FfmpegPath, args, ct);
        if (exitCode != 0 || !File.Exists(outputPath) || new FileInfo(outputPath).Length == 0)
        {
            TryDelete(outputPath);
            return (false, string.Empty, string.IsNullOrWhiteSpace(stdErr) ? $"FFmpeg greška ({exitCode})." : stdErr.Trim());
        }

        if (deleteSourceOnSuccess && !string.Equals(inputPath, outputPath, StringComparison.OrdinalIgnoreCase))
        {
            TryDelete(inputPath);
        }

        return (true, outputPath, string.Empty);
    }

    public async Task<bool> VerifyMediaFileWithFfprobeAsync(string filePath, CancellationToken ct = default)
    {
        if (!File.Exists(filePath) || new FileInfo(filePath).Length == 0)
            return false;

        if (!File.Exists(FfprobePath))
            return true;

        var args = new List<string>
        {
            "-v", "error",
            "-show_entries", "stream=codec_type,codec_name",
            "-of", "default=noprint_wrappers=1",
            filePath
        };
        var (code, stdOut, _) = await RunToolAsync(FfprobePath, args, ct);
        return code == 0 && !string.IsNullOrWhiteSpace(stdOut);
    }

    public async Task<List<AudioTrackInfo>> ProbeAudioTracksAsync(string filePath, CancellationToken ct = default)
    {
        var tracks = new List<AudioTrackInfo>();
        if (!File.Exists(filePath) || !File.Exists(FfprobePath))
            return tracks;

        var args = new List<string>
        {
            "-v", "error",
            "-select_streams", "a",
            "-show_entries", "stream=index,codec_name,channels,sample_rate,bit_rate:stream_tags=language,title",
            "-of", "json",
            filePath
        };
        var (code, stdOut, _) = await RunToolAsync(FfprobePath, args, ct);
        if (code != 0 || string.IsNullOrWhiteSpace(stdOut)) return tracks;

        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(stdOut);
            if (!doc.RootElement.TryGetProperty("streams", out var streams) || streams.ValueKind != System.Text.Json.JsonValueKind.Array)
                return tracks;

            int order = 0;
            foreach (var s in streams.EnumerateArray())
            {
                int idx = s.TryGetProperty("index", out var ip) && ip.TryGetInt32(out var iv) ? iv : order;
                string codec = s.TryGetProperty("codec_name", out var cp) ? cp.GetString() ?? "audio" : "audio";
                int ch = s.TryGetProperty("channels", out var chp) && chp.TryGetInt32(out var chv) ? chv : 2;
                string sr = s.TryGetProperty("sample_rate", out var srp) ? srp.GetString() ?? "" : "";
                string br = s.TryGetProperty("bit_rate", out var brp) ? brp.GetString() ?? "" : "";
                string lang = "und";
                string title = string.Empty;
                if (s.TryGetProperty("tags", out var tags) && tags.ValueKind == System.Text.Json.JsonValueKind.Object)
                {
                    if (tags.TryGetProperty("language", out var lp)) lang = lp.GetString() ?? "und";
                    if (tags.TryGetProperty("title", out var tp)) title = tp.GetString() ?? "";
                }

                tracks.Add(new AudioTrackInfo
                {
                    StreamIndex = idx,
                    AudioOrderIndex = order++,
                    CodecName = codec,
                    Channels = ch,
                    SampleRate = string.IsNullOrWhiteSpace(sr) ? "-" : $"{sr} Hz",
                    BitRate = long.TryParse(br, out var brNum) && brNum > 0 ? $"{brNum / 1000} kbps" : "-",
                    Language = lang,
                    Title = title
                });
            }
        }
        catch
        {
            // Ignore malformed probe JSON
        }

        return tracks;
    }

    public async Task<(bool Success, string ErrorMessage)> ExtractAudioTrackAsync(
        string inputPath,
        int audioOrderIndex,
        string outputPath,
        CancellationToken ct = default)
    {
        if (!File.Exists(FfmpegPath))
            return (false, "ffmpeg.exe not found.");
        if (!File.Exists(inputPath))
            return (false, "Input file not found.");

        var ext = Path.GetExtension(outputPath).TrimStart('.').ToLowerInvariant();
        var args = new List<string>
        {
            "-y", "-hide_banner", "-loglevel", "error",
            "-i", inputPath,
            "-map", $"0:a:{audioOrderIndex}",
            "-vn"
        };

        switch (ext)
        {
            case "mp3": args.AddRange(["-c:a", "libmp3lame", "-b:a", "192k"]); break;
            case "m4a": args.AddRange(["-c:a", "aac", "-b:a", "192k"]); break;
            case "flac": args.AddRange(["-c:a", "flac"]); break;
            case "wav": args.AddRange(["-c:a", "pcm_s16le"]); break;
            case "ogg": args.AddRange(["-c:a", "libvorbis", "-q:a", "5"]); break;
            case "opus": args.AddRange(["-c:a", "libopus", "-b:a", "160k"]); break;
            default: args.AddRange(["-c:a", "copy"]); break;
        }

        args.Add(outputPath);
        var (code, _, stdErr) = await RunToolAsync(FfmpegPath, args, ct);
        return code == 0 && File.Exists(outputPath)
            ? (true, string.Empty)
            : (false, string.IsNullOrWhiteSpace(stdErr) ? $"FFmpeg exited with code {code}" : stdErr.Trim());
    }

    private static async Task<(int ExitCode, string StdOut, string StdErr)> RunToolAsync(string exePath, List<string> args, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = exePath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var proc = new Process { StartInfo = psi };
        var stdOut = new StringBuilder();
        var stdErr = new StringBuilder();
        proc.OutputDataReceived += (_, e) => { if (e.Data != null) stdOut.AppendLine(e.Data); };
        proc.ErrorDataReceived += (_, e) => { if (e.Data != null) stdErr.AppendLine(e.Data); };

        proc.Start();
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();

        using var reg = ct.Register(() =>
        {
            try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
        });

        await proc.WaitForExitAsync(CancellationToken.None);
        return (proc.ExitCode, stdOut.ToString(), stdErr.ToString());
    }

    private static string NormalizeBitrate(string? quality, string fallback)
    {
        if (string.IsNullOrWhiteSpace(quality) || quality == "0") return fallback;
        var q = quality.Trim().ToLowerInvariant();
        if (q.EndsWith('k')) return q;
        return int.TryParse(q, out _) ? $"{q}k" : fallback;
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
