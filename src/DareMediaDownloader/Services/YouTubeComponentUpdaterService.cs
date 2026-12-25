using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DareMediaDownloader.Services;

public sealed class YouTubeComponentUpdateResult
{
    public bool Success { get; init; }
    public bool Updated { get; init; }
    public string PreviousVersion { get; init; } = string.Empty;
    public string CurrentVersion { get; init; } = string.Empty;
    public string LatestAvailableVersion { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
}

/// <summary>
/// Safe, atomic, self-healing updater for YouTube components (yt-dlp.exe).
/// Automatically detects outdated-component failures, downloads & verifies the latest official release
/// (SHA-256 + executable --version self-test), backs up the previous binary, and rolls back on any error.
/// </summary>
public sealed class YouTubeComponentUpdaterService
{
    public const string YtDlpLatestReleaseApiUrl = "https://api.github.com/repos/yt-dlp/yt-dlp/releases/latest";
    public const string YtDlpDirectFallbackUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe";

    private static readonly HttpClient ApiHttp = CreateHttpClient(TimeSpan.FromSeconds(20));
    private static readonly HttpClient DownloadHttp = CreateHttpClient(TimeSpan.FromMinutes(5));

    private static readonly string[] OutdatedYouTubeErrorMarkers =
    [
        "sign in to confirm you're not a bot",
        "http error 403",
        "unable to extract",
        "nsig extraction failed",
        "signature extraction failed",
        "requested format is not available",
        "yt-dlp is out of date",
        "sabr",
        "failed to extract any player response",
        "unable to download api page",
        "precondition check failed",
        "jsinterp",
        "cipher",
        "player response",
        "po token",
        "unable to extract uploader",
        "unable to extract video data",
        "youtube said: unable to extract",
        "this video is not available",
        "the downloaded file is empty"
    ];

    private readonly PortablePathService _paths;
    private readonly SemaphoreSlim _updateLock = new(1, 1);
    private DateTime _lastAutoRecoveryUtc = DateTime.MinValue;

    public TimeSpan AutoRecoveryCooldown { get; set; } = TimeSpan.FromMinutes(10);

    public YouTubeComponentUpdaterService(PortablePathService paths)
    {
        _paths = paths;
    }

    private static HttpClient CreateHttpClient(TimeSpan timeout)
    {
        var client = new HttpClient { Timeout = timeout };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Dare-Media-Downloader/{UpdateCheckService.CurrentAppVersion}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    /// <summary>
    /// Classifies whether an error message from yt-dlp indicates that YouTube changed its extractor/API
    /// and updating yt-dlp may resolve the issue.
    /// </summary>
    public static bool IsOutdatedYouTubeComponentError(string? errorText, string? url = null)
    {
        if (string.IsNullOrWhiteSpace(errorText))
            return false;

        var lower = errorText.ToLowerInvariant();
        foreach (var marker in OutdatedYouTubeErrorMarkers)
        {
            if (lower.Contains(marker, StringComparison.Ordinal))
                return true;
        }

        // Generic YouTube extractor error fallback
        if (!string.IsNullOrWhiteSpace(url) &&
            (url.Contains("youtube.com", StringComparison.OrdinalIgnoreCase) ||
             url.Contains("youtu.be", StringComparison.OrdinalIgnoreCase)) &&
            lower.Contains("error:", StringComparison.Ordinal) &&
            !lower.Contains("private video", StringComparison.Ordinal) &&
            !lower.Contains("video unavailable", StringComparison.Ordinal) &&
            !lower.Contains("removed by the uploader", StringComparison.Ordinal))
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// Compares two yt-dlp version strings (e.g. "2026.03.17" vs "2026.01.10").
    /// Returns > 0 if latest is newer than current.
    /// </summary>
    public static int CompareYtDlpVersions(string? latest, string? current)
    {
        static int[] ParseParts(string? v)
        {
            if (string.IsNullOrWhiteSpace(v)) return [0];
            var cleaned = v.Trim().TrimStart('v', 'V');
            var parts = cleaned.Split(['.', '-', '_'], StringSplitOptions.RemoveEmptyEntries);
            var nums = new List<int>(parts.Length);
            foreach (var p in parts)
            {
                if (int.TryParse(p, out var n)) nums.Add(n);
            }
            return nums.Count > 0 ? nums.ToArray() : [0];
        }

        var a = ParseParts(latest);
        var b = ParseParts(current);
        var len = Math.Max(a.Length, b.Length);
        for (int i = 0; i < len; i++)
        {
            int va = i < a.Length ? a[i] : 0;
            int vb = i < b.Length ? b[i] : 0;
            if (va != vb) return va.CompareTo(vb);
        }
        return 0;
    }

    /// <summary>
    /// Automatically checks and updates yt-dlp.exe safely when a YouTube failure is detected.
    /// Thread-safe and rate-limited so parallel downloads do not collide.
    /// </summary>
    public async Task<YouTubeComponentUpdateResult> TryAutoRecoverAsync(
        Action<string>? onStatus = null,
        CancellationToken ct = default)
    {
        if (DateTime.UtcNow - _lastAutoRecoveryUtc < AutoRecoveryCooldown)
        {
            var cur = await ProbeExecutableVersionAsync(_paths.ResolveYtDlpPath(), ct);
            return new YouTubeComponentUpdateResult
            {
                Success = true,
                Updated = false,
                PreviousVersion = cur,
                CurrentVersion = cur,
                Message = $"YouTube komponenta (yt-dlp {cur}) je nedavno proverena."
            };
        }

        return await CheckAndUpdateYtDlpAsync(forceUpdate: false, isAutoRecovery: true, onStatus, ct);
    }

    /// <summary>
    /// Safely checks for and installs the latest official yt-dlp.exe into the writable managed tools directory.
    /// Never damages the rest of the application: verifies SHA-256 (when available), verifies --version exit code,
    /// backs up the existing executable, and rolls back automatically on failure.
    /// </summary>
    public async Task<YouTubeComponentUpdateResult> CheckAndUpdateYtDlpAsync(
        bool forceUpdate = false,
        bool isAutoRecovery = false,
        Action<string>? onStatus = null,
        CancellationToken ct = default)
    {
        await _updateLock.WaitAsync(ct);
        try
        {
            var currentPath = _paths.ResolveYtDlpPath();
            var currentVersion = File.Exists(currentPath)
                ? await ProbeExecutableVersionAsync(currentPath, ct)
                : "0";

            onStatus?.Invoke("Proveravam najnoviju verziju YouTube komponente (yt-dlp)...");

            var (latestTag, downloadUrl, expectedSha256) = await FetchLatestReleaseInfoAsync(ct);

            if (!forceUpdate &&
                !string.IsNullOrWhiteSpace(latestTag) &&
                !string.IsNullOrWhiteSpace(currentVersion) &&
                currentVersion != "0" &&
                CompareYtDlpVersions(latestTag, currentVersion) <= 0)
            {
                if (isAutoRecovery)
                    _lastAutoRecoveryUtc = DateTime.UtcNow;

                return new YouTubeComponentUpdateResult
                {
                    Success = true,
                    Updated = false,
                    PreviousVersion = currentVersion,
                    CurrentVersion = currentVersion,
                    LatestAvailableVersion = latestTag,
                    Message = $"YouTube komponenta yt-dlp je već ažurna ({currentVersion})."
                };
            }

            var targetDir = _paths.ManagedToolsDirectory;
            Directory.CreateDirectory(targetDir);
            var targetExe = Path.Combine(targetDir, "yt-dlp.exe");
            var stagingExe = Path.Combine(targetDir, $"yt-dlp.exe.new_{Guid.NewGuid():N}");
            var backupExe = Path.Combine(targetDir, "yt-dlp.exe.bak");

            try
            {
                onStatus?.Invoke($"Preuzimam novu verziju YouTube komponente (yt-dlp {latestTag})...");

                var urlToDownload = string.IsNullOrWhiteSpace(downloadUrl) ? YtDlpDirectFallbackUrl : downloadUrl;
                using (var resp = await DownloadHttp.GetAsync(urlToDownload, HttpCompletionOption.ResponseHeadersRead, ct))
                {
                    resp.EnsureSuccessStatusCode();
                    await using var src = await resp.Content.ReadAsStreamAsync(ct);
                    await using var dst = File.Create(stagingExe);
                    await src.CopyToAsync(dst, ct);
                }

                // 1. Sanity size check (yt-dlp.exe is ~15-20 MB; reject tiny/corrupt files)
                var fi = new FileInfo(stagingExe);
                if (!fi.Exists || fi.Length < 1_000_000)
                {
                    throw new InvalidOperationException("Preuzeta yt-dlp datoteka je neispravna ili nepotpuna.");
                }

                // 2. SHA-256 verification when official checksum is available
                if (!string.IsNullOrWhiteSpace(expectedSha256))
                {
                    onStatus?.Invoke("Proveravam SHA-256 integritet preuzete yt-dlp komponente...");
                    var actualSha = await ComputeSha256Async(stagingExe, ct);
                    if (!actualSha.Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException("SHA-256 provera integriteta yt-dlp komponente nije uspela. Ažuriranje je bezbedno otkazano.");
                    }
                }

                // 3. Verify the downloaded binary actually executes and returns a valid version
                onStatus?.Invoke("Testiram novu yt-dlp komponentu pre aktivacije...");
                var newVersion = await ProbeExecutableVersionAsync(stagingExe, ct);
                if (string.IsNullOrWhiteSpace(newVersion) || newVersion == "0")
                {
                    throw new InvalidOperationException("Nova yt-dlp datoteka nije prošla sigurnosnu proveru pokretanja (--version).");
                }

                // 4. Atomic safe swap with backup and rollback
                SafeReplaceWithRollback(stagingExe, targetExe, backupExe);

                if (isAutoRecovery)
                    _lastAutoRecoveryUtc = DateTime.UtcNow;

                var msg = $"YouTube komponenta yt-dlp je uspešno i bezbedno ažurirana: {currentVersion} → {newVersion}.";
                onStatus?.Invoke(msg);

                return new YouTubeComponentUpdateResult
                {
                    Success = true,
                    Updated = true,
                    PreviousVersion = currentVersion,
                    CurrentVersion = newVersion,
                    LatestAvailableVersion = string.IsNullOrWhiteSpace(latestTag) ? newVersion : latestTag,
                    Message = msg
                };
            }
            catch (Exception ex)
            {
                // Clean up staging file without ever damaging the working binary
                TryDeleteFile(stagingExe);

                return new YouTubeComponentUpdateResult
                {
                    Success = false,
                    Updated = false,
                    PreviousVersion = currentVersion,
                    CurrentVersion = currentVersion,
                    LatestAvailableVersion = latestTag,
                    Message = $"Automatsko ažuriranje yt-dlp nije uspelo (postojeća verzija je bezbedno sačuvana): {ex.Message}"
                };
            }
        }
        finally
        {
            _updateLock.Release();
        }
    }

    public static void SafeReplaceWithRollback(string stagingFile, string targetFile, string backupFile)
    {
        bool hadExisting = File.Exists(targetFile);
        if (hadExisting)
        {
            File.Copy(targetFile, backupFile, overwrite: true);
        }

        try
        {
            File.Move(stagingFile, targetFile, overwrite: true);
        }
        catch
        {
            // Rollback if move failed
            if (hadExisting && File.Exists(backupFile) && !File.Exists(targetFile))
            {
                try { File.Copy(backupFile, targetFile, overwrite: true); } catch { }
            }
            throw;
        }
    }

    public static string? ParseSha256ForAsset(string sha256SumsContent, string assetName)
    {
        if (string.IsNullOrWhiteSpace(sha256SumsContent) || string.IsNullOrWhiteSpace(assetName))
            return null;

        using var reader = new StringReader(sha256SumsContent);
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            var parts = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
            {
                var file = parts[^1].TrimStart('*');
                if (file.Equals(assetName, StringComparison.OrdinalIgnoreCase) && parts[0].Length == 64)
                {
                    return parts[0];
                }
            }
        }
        return null;
    }

    private static async Task<(string Tag, string DownloadUrl, string? Sha256)> FetchLatestReleaseInfoAsync(CancellationToken ct)
    {
        try
        {
            using var resp = await ApiHttp.GetAsync(YtDlpLatestReleaseApiUrl, ct);
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync(ct);

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var tag = root.TryGetProperty("tag_name", out var tProp) ? tProp.GetString() ?? string.Empty : string.Empty;

            string exeUrl = string.Empty;
            string shaUrl = string.Empty;

            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var a in assets.EnumerateArray())
                {
                    var name = a.TryGetProperty("name", out var nProp) ? nProp.GetString() ?? string.Empty : string.Empty;
                    var dl = a.TryGetProperty("browser_download_url", out var dProp) ? dProp.GetString() ?? string.Empty : string.Empty;
                    if (name.Equals("yt-dlp.exe", StringComparison.OrdinalIgnoreCase))
                        exeUrl = dl;
                    else if (name.Equals("SHA2-256SUMS", StringComparison.OrdinalIgnoreCase))
                        shaUrl = dl;
                }
            }

            string? expectedSha = null;
            if (!string.IsNullOrWhiteSpace(shaUrl))
            {
                try
                {
                    var sumsText = await ApiHttp.GetStringAsync(shaUrl, ct);
                    expectedSha = ParseSha256ForAsset(sumsText, "yt-dlp.exe");
                }
                catch
                {
                    // Optional checksum fetch failed; executable self-test still runs
                }
            }

            return (tag, string.IsNullOrWhiteSpace(exeUrl) ? YtDlpDirectFallbackUrl : exeUrl, expectedSha);
        }
        catch
        {
            return (string.Empty, YtDlpDirectFallbackUrl, null);
        }
    }

    private static async Task<string> ProbeExecutableVersionAsync(string exePath, CancellationToken ct)
    {
        if (!File.Exists(exePath)) return "0";
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            psi.ArgumentList.Add("--version");

            using var proc = new Process { StartInfo = psi };
            proc.Start();
            var output = await proc.StandardOutput.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);

            if (proc.ExitCode == 0 && !string.IsNullOrWhiteSpace(output))
                return output.Trim();
        }
        catch
        {
            // Ignore probe errors
        }
        return "0";
    }

    private static async Task<string> ComputeSha256Async(string filePath, CancellationToken ct)
    {
        await using var stream = File.OpenRead(filePath);
        var hash = await SHA256.HashDataAsync(stream, ct);
        return Convert.ToHexString(hash);
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch { }
    }
}
