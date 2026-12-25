using System.IO;

namespace DareMediaDownloader.Services;

public sealed class PortablePathService
{
    public string BaseDirectory { get; }
    public string DataDirectory { get; }
    public string ManagedToolsDirectory { get; }
    public string DatabasePath { get; }
    public string DefaultDownloadDirectory { get; }
    public bool IsPortableDataMode { get; }

    public PortablePathService(string? customBaseDirectory = null)
    {
        BaseDirectory = string.IsNullOrWhiteSpace(customBaseDirectory)
            ? AppContext.BaseDirectory
            : customBaseDirectory;

        var portableDataDir = Path.Combine(BaseDirectory, "data");
        if (CanWriteToDirectory(portableDataDir))
        {
            DataDirectory = portableDataDir;
            IsPortableDataMode = true;
        }
        else
        {
            DataDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Dare Media Downloader",
                "data");
            Directory.CreateDirectory(DataDirectory);
            IsPortableDataMode = false;
        }

        // Writable tools directory for safe yt-dlp self-healing updates:
        // Use BaseDirectory\tools if writable (portable mode), otherwise DataDirectory\tools (installed in Program Files).
        var bundledToolsDir = Path.Combine(BaseDirectory, "tools");
        if (IsPortableDataMode && CanWriteToDirectory(bundledToolsDir))
        {
            ManagedToolsDirectory = bundledToolsDir;
        }
        else
        {
            ManagedToolsDirectory = Path.Combine(DataDirectory, "tools");
            Directory.CreateDirectory(ManagedToolsDirectory);
        }

        DatabasePath = Path.Combine(DataDirectory, "dare_media_downloader.db");

        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var downloadsDir = Path.Combine(userProfile, "Downloads", "Dare Media Downloader");
        DefaultDownloadDirectory = downloadsDir;
    }

    public string ResolveYtDlpPath()
    {
        // Prefer managed updated yt-dlp.exe if present and non-empty
        var managed = Path.Combine(ManagedToolsDirectory, "yt-dlp.exe");
        if (File.Exists(managed) && new FileInfo(managed).Length > 100_000)
            return managed;

        return ResolveToolPath("yt-dlp.exe");
    }

    public string ResolveFfmpegPath() => ResolveToolPath("ffmpeg.exe");

    public string ResolveFfmpegDirectory()
    {
        var ffmpeg = ResolveFfmpegPath();
        return File.Exists(ffmpeg) ? Path.GetDirectoryName(ffmpeg) ?? string.Empty : string.Empty;
    }

    public string ResolveToolPath(string exeName)
    {
        // 1. Managed tools folder (always writable)
        var managed = Path.Combine(ManagedToolsDirectory, exeName);
        if (File.Exists(managed)) return managed;

        // 2. Portable tools folder next to executable
        var direct = Path.Combine(BaseDirectory, "tools", exeName);
        if (File.Exists(direct)) return direct;

        // 3. Same folder as executable
        var sameDir = Path.Combine(BaseDirectory, exeName);
        if (File.Exists(sameDir)) return sameDir;

        // 4. Walk up parent directories (supports running from bin/Debug or tests)
        var current = new DirectoryInfo(BaseDirectory);
        for (int i = 0; i < 6 && current != null; i++)
        {
            var candidate = Path.Combine(current.FullName, "tools", exeName);
            if (File.Exists(candidate)) return candidate;
            current = current.Parent;
        }

        // 5. System PATH fallback
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var part in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(part.Trim(), exeName);
                if (File.Exists(candidate)) return candidate;
            }
            catch
            {
                // Ignore invalid PATH segments
            }
        }

        return direct;
    }

    public static bool CanWriteToDirectory(string directoryPath)
    {
        try
        {
            Directory.CreateDirectory(directoryPath);
            var probeFile = Path.Combine(directoryPath, $".write_test_{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probeFile, "ok");
            File.Delete(probeFile);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
