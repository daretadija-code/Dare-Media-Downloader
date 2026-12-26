using System.IO;
using System.Media;
using DareMediaDownloader.Models;

namespace DareMediaDownloader.Services;

public enum SoundCue
{
    Startup,
    Waiting,
    NewDownload,
    DownloadComplete,
    DownloadError
}

/// <summary>
/// Synthesizes clean, pleasant, zero-external-asset PCM WAV audio cues for screen-reader accessibility
/// (Startup, Waiting, New Download, Download Complete, Error), with individual toggles and preview.
/// </summary>
public sealed class SoundFeedbackService
{
    private readonly Func<AppSettings> _settingsAccessor;
    private readonly Dictionary<SoundCue, byte[]> _cachedWavs = new();

    public SoundFeedbackService(Func<AppSettings> settingsAccessor)
    {
        _settingsAccessor = settingsAccessor;
        PrebuildCues();
    }

    public void Play(SoundCue cue, bool forcePreview = false)
    {
        if (!forcePreview)
        {
            var s = _settingsAccessor();
            bool enabled = cue switch
            {
                SoundCue.Startup => s.SoundStartup,
                SoundCue.Waiting => s.SoundWaiting,
                SoundCue.NewDownload => s.SoundNewDownload,
                SoundCue.DownloadComplete => s.SoundDownloadComplete,
                SoundCue.DownloadError => s.SoundDownloadError,
                _ => false
            };
            if (!enabled) return;
        }

        if (!_cachedWavs.TryGetValue(cue, out var wavBytes))
            return;

        _ = Task.Run(() =>
        {
            try
            {
                using var ms = new MemoryStream(wavBytes, writable: false);
                using var player = new SoundPlayer(ms);
                player.PlaySync();
            }
            catch
            {
                // Ignore audio device errors
            }
        });
    }

    private void PrebuildCues()
    {
        // Clean musical tones (Hz, durationMs)
        _cachedWavs[SoundCue.Startup] = SynthesizeMelody([(523.25, 90), (659.25, 90), (783.99, 140)], 0.22);
        _cachedWavs[SoundCue.Waiting] = SynthesizeMelody([(440.0, 65), (554.37, 65)], 0.16);
        _cachedWavs[SoundCue.NewDownload] = SynthesizeMelody([(587.33, 80), (880.0, 110)], 0.22);
        _cachedWavs[SoundCue.DownloadComplete] = SynthesizeMelody([(523.25, 85), (659.25, 85), (783.99, 85), (1046.50, 170)], 0.24);
        _cachedWavs[SoundCue.DownloadError] = SynthesizeMelody([(330.0, 130), (246.94, 210)], 0.26);
    }

    private static byte[] SynthesizeMelody((double Freq, int DurationMs)[] notes, double amplitude)
    {
        const int sampleRate = 22050;
        const short bitsPerSample = 16;
        const short channels = 1;

        var samples = new List<short>();
        foreach (var (freq, ms) in notes)
        {
            int count = (int)(sampleRate * (ms / 1000.0));
            int fade = Math.Min(count / 6, 300);
            for (int i = 0; i < count; i++)
            {
                double env = 1.0;
                if (i < fade) env = i / (double)fade;
                else if (i > count - fade) env = (count - i) / (double)fade;

                double t = i / (double)sampleRate;
                double val = Math.Sin(2.0 * Math.PI * freq * t) * amplitude * env;
                samples.Add((short)Math.Clamp(val * short.MaxValue, short.MinValue, short.MaxValue));
            }
            // Brief 18ms silence gap between notes
            int gap = (int)(sampleRate * 0.018);
            for (int g = 0; g < gap; g++) samples.Add(0);
        }

        int dataSize = samples.Count * 2;
        using var msOut = new MemoryStream(44 + dataSize);
        using var bw = new BinaryWriter(msOut);

        bw.Write("RIFF"u8);
        bw.Write(36 + dataSize);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write(channels);
        bw.Write(sampleRate);
        bw.Write(sampleRate * channels * (bitsPerSample / 8));
        bw.Write((short)(channels * (bitsPerSample / 8)));
        bw.Write(bitsPerSample);
        bw.Write("data"u8);
        bw.Write(dataSize);
        foreach (var s in samples) bw.Write(s);

        return msOut.ToArray();
    }
}
