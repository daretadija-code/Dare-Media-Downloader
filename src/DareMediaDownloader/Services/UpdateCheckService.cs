using DareMediaDownloader.Models;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace DareMediaDownloader.Services;

public sealed class UpdateCheckService
{
    public const string GitHubOwner = "daretadija-code";
    public const string GitHubRepo = "Dare-Media-Downloader";
    public const string DefaultLatestReleaseApiUrl = $"https://api.github.com/repos/{GitHubOwner}/{GitHubRepo}/releases/latest";
    public const string RepositoryHtmlUrl = $"https://github.com/{GitHubOwner}/{GitHubRepo}";

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Dare-Media-Downloader/{CurrentAppVersion}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static string CurrentAppVersion
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v == null ? "3.0.3.1" : $"{v.Major}.{v.Minor}.{v.Build}.{v.Revision}";
        }
    }

    public async Task<UpdateInfo> CheckForUpdatesAsync(string? customReleaseApiUrl = null, CancellationToken ct = default)
    {
        var current = CurrentAppVersion;
        var apiUrl = string.IsNullOrWhiteSpace(customReleaseApiUrl)
            ? DefaultLatestReleaseApiUrl
            : customReleaseApiUrl.Trim();

        try
        {
            using var resp = await Http.GetAsync(apiUrl, ct);
            if ((int)resp.StatusCode == 404)
            {
                return new UpdateInfo
                {
                    CurrentVersion = current,
                    LatestVersion = current,
                    IsUpdateAvailable = false,
                    ReleasePageUrl = $"{RepositoryHtmlUrl}/releases",
                    Message = $"Koristite verziju V{current}. Još nije objavljeno novije izdanje na GitHub-u."
                };
            }

            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync(ct);
            return ParseGitHubReleaseJson(json, current);
        }
        catch (Exception ex)
        {
            return new UpdateInfo
            {
                CurrentVersion = current,
                LatestVersion = current,
                IsUpdateAvailable = false,
                ReleasePageUrl = $"{RepositoryHtmlUrl}/releases",
                Message = $"Provera ažuriranja trenutno nije uspela: {ex.Message}"
            };
        }
    }

    public static UpdateInfo ParseGitHubReleaseJson(string json, string currentVersion)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var tagName = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() ?? currentVersion : currentVersion;
        var normalizedLatest = NormalizeVersion(tagName);
        var notes = root.TryGetProperty("body", out var bodyProp) ? bodyProp.GetString() ?? string.Empty : string.Empty;
        var htmlUrl = root.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString() ?? $"{RepositoryHtmlUrl}/releases" : $"{RepositoryHtmlUrl}/releases";

        DateTime? publishedAt = null;
        if (root.TryGetProperty("published_at", out var pubProp) &&
            DateTime.TryParse(pubProp.GetString(), out var parsedDate))
        {
            publishedAt = parsedDate;
        }

        string zipUrl = string.Empty, zipName = string.Empty;
        string exeUrl = string.Empty, exeName = string.Empty;

        if (root.TryGetProperty("assets", out var assetsProp) && assetsProp.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assetsProp.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var nProp) ? nProp.GetString() ?? string.Empty : string.Empty;
                var dlUrl = asset.TryGetProperty("browser_download_url", out var dProp) ? dProp.GetString() ?? string.Empty : string.Empty;
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(dlUrl)) continue;

                if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(zipUrl))
                {
                    zipUrl = dlUrl;
                    zipName = name;
                }
                else if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(exeUrl))
                {
                    exeUrl = dlUrl;
                    exeName = name;
                }
            }
        }

        var isNewer = CompareVersions(normalizedLatest, currentVersion) > 0;
        return new UpdateInfo
        {
            CurrentVersion = currentVersion,
            LatestVersion = normalizedLatest,
            TagName = tagName,
            IsUpdateAvailable = isNewer,
            ReleaseNotes = notes,
            ReleasePageUrl = htmlUrl,
            PortableZipUrl = zipUrl,
            PortableZipFileName = zipName,
            ExeAssetUrl = exeUrl,
            ExeAssetFileName = exeName,
            PublishedAt = publishedAt,
            Message = isNewer
                ? $"Dostupna je nova verzija programa: V{normalizedLatest} (trenutna: V{currentVersion})."
                : $"Koristite najnoviju verziju programa Dare Media Downloader (V{currentVersion})."
        };
    }

    /// <summary>
    /// Safely downloads the update package to %TEMP% and launches an external detached helper script
    /// that waits for this process to exit, updates application files while preserving data/, and restarts the app.
    /// Never overwrites running executables while the app is open.
    /// </summary>
    public async Task<(bool Success, string Message)> DownloadAndStagePortableUpdateAsync(
        UpdateInfo info,
        string appDirectory,
        CancellationToken ct = default)
    {
        if (!info.CanAutoUpdate)
            return (false, "Nije pronađen paket za automatsko preuzimanje u ovom izdanju.");

        if (!PortablePathService.CanWriteToDirectory(appDirectory))
        {
            return (false, "Folder programa nema dozvolu za pisanje. Preuzmite novu verziju ručno sa GitHub Releases stranice.");
        }

        var tempRoot = Path.Combine(Path.GetTempPath(), $"DMD_Update_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);

        var fileName = string.IsNullOrWhiteSpace(info.PreferredFileName) ? "update.zip" : info.PreferredFileName;
        var downloadedFile = Path.Combine(tempRoot, fileName);

        using (var dlClient = new HttpClient { Timeout = TimeSpan.FromMinutes(15) })
        {
            dlClient.DefaultRequestHeaders.UserAgent.ParseAdd($"Dare-Media-Downloader/{CurrentAppVersion}");
            using var resp = await dlClient.GetAsync(info.PreferredDownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();

            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(downloadedFile);
            await src.CopyToAsync(dst, ct);
        }

        var currentPid = Environment.ProcessId;
        var exeName = "Dare Media Downloader.exe";
        var helperScriptPath = Path.Combine(tempRoot, "apply_update.ps1");
        var isZip = fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

        var scriptContent = BuildPortableUpdaterScript(currentPid, downloadedFile, appDirectory, exeName, tempRoot, isZip);
        await File.WriteAllTextAsync(helperScriptPath, scriptContent, Encoding.UTF8, ct);

        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-ExecutionPolicy");
        psi.ArgumentList.Add("Bypass");
        psi.ArgumentList.Add("-File");
        psi.ArgumentList.Add(helperScriptPath);

        Process.Start(psi);
        return (true, "Ažuriranje je preuzeto. Program će se zatvoriti, bezbedno zameniti datoteke (čuvajući folder data) i ponovo se pokrenuti.");
    }

    public static string BuildPortableUpdaterScript(
        int pid,
        string packagePath,
        string targetDir,
        string exeName,
        string tempRoot,
        bool isZip)
    {
        string Esc(string s) => s.Replace("'", "''");
        var sb = new StringBuilder();
        sb.AppendLine("$ErrorActionPreference = 'Stop'");
        sb.AppendLine($"$pidToWait = {pid}");
        sb.AppendLine($"$package = '{Esc(packagePath)}'");
        sb.AppendLine($"$targetDir = '{Esc(targetDir.TrimEnd('\\'))}'");
        sb.AppendLine($"$exeName = '{Esc(exeName)}'");
        sb.AppendLine($"$tempRoot = '{Esc(tempRoot)}'");
        sb.AppendLine("for ($i = 0; $i -lt 60; $i++) {");
        sb.AppendLine("    if (-not (Get-Process -Id $pidToWait -ErrorAction SilentlyContinue)) { break }");
        sb.AppendLine("    Start-Sleep -Milliseconds 500");
        sb.AppendLine("}");
        sb.AppendLine("Start-Sleep -Milliseconds 600");

        if (isZip)
        {
            sb.AppendLine("Add-Type -AssemblyName System.IO.Compression.FileSystem");
            sb.AppendLine("$extractDir = Join-Path $tempRoot 'extracted'");
            sb.AppendLine("[System.IO.Compression.ZipFile]::ExtractToDirectory($package, $extractDir)");
            sb.AppendLine("$sourceRoot = $extractDir");
            sb.AppendLine("$nested = Get-ChildItem -Path $extractDir -Directory");
            sb.AppendLine("if ($nested.Count -eq 1 -and (Test-Path (Join-Path $nested[0].FullName $exeName))) { $sourceRoot = $nested[0].FullName }");
            sb.AppendLine("Get-ChildItem -Path $sourceRoot | ForEach-Object {");
            sb.AppendLine("    if ($_.Name -ieq 'data') { return }"); // Preserve user SQLite data!
            sb.AppendLine("    $dest = Join-Path $targetDir $_.Name");
            sb.AppendLine("    Copy-Item -Path $_.FullName -Destination $dest -Recurse -Force");
            sb.AppendLine("}");
        }
        else
        {
            sb.AppendLine("Copy-Item -Path $package -Destination (Join-Path $targetDir $exeName) -Force");
        }

        sb.AppendLine("Start-Process -FilePath (Join-Path $targetDir $exeName) -WorkingDirectory $targetDir");
        sb.AppendLine("Start-Sleep -Seconds 2");
        sb.AppendLine("Remove-Item -Path $tempRoot -Recurse -Force -ErrorAction SilentlyContinue");
        return sb.ToString();
    }

    public static string NormalizeVersion(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "0.0.0.0";
        var cleaned = raw.Trim().TrimStart('v', 'V');
        var dashIdx = cleaned.IndexOf('-');
        if (dashIdx > 0) cleaned = cleaned[..dashIdx];
        return cleaned;
    }

    public static int CompareVersions(string latest, string current)
    {
        var n1 = NormalizeVersion(latest);
        var n2 = NormalizeVersion(current);
        if (Version.TryParse(n1, out var v1) && Version.TryParse(n2, out var v2))
            return v1.CompareTo(v2);
        return string.Compare(n1, n2, StringComparison.OrdinalIgnoreCase);
    }
}
