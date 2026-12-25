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
    public const string AuthorEmail = "dare.tadija@gmail.com";
    public const string AuthorTelegramUrl = "https://t.me/Dare988";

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
            var infoAttr = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>();
            if (!string.IsNullOrWhiteSpace(infoAttr?.InformationalVersion))
            {
                var raw = infoAttr.InformationalVersion.Split('+')[0].Trim();
                if (!string.IsNullOrWhiteSpace(raw)) return raw;
            }

            var v = Assembly.GetExecutingAssembly().GetName().Version;
            if (v == null) return "4.0";
            return v.Build == 0 && v.Revision <= 0
                ? $"{v.Major}.{v.Minor}"
                : (v.Revision <= 0 ? $"{v.Major}.{v.Minor}.{v.Build}" : $"{v.Major}.{v.Minor}.{v.Build}.{v.Revision}");
        }
    }

    public static bool IsInstalledEdition(string appDirectory)
    {
        if (File.Exists(Path.Combine(appDirectory, "portable.flag")))
            return false;
        return File.Exists(Path.Combine(appDirectory, "unins000.exe"));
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
                    Message = $"Dare Media Downloader {current} (GitHub Releases)."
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
                Message = $"Update check failed: {ex.Message}"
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
        string setupUrl = string.Empty, setupName = string.Empty;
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
                else if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    if (name.Contains("Setup", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(setupUrl))
                    {
                        setupUrl = dlUrl;
                        setupName = name;
                    }
                    else if (string.IsNullOrWhiteSpace(exeUrl))
                    {
                        exeUrl = dlUrl;
                        exeName = name;
                    }
                }
            }
        }

        var chosenExeUrl = !string.IsNullOrWhiteSpace(setupUrl) ? setupUrl : exeUrl;
        var chosenExeName = !string.IsNullOrWhiteSpace(setupName) ? setupName : exeName;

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
            ExeAssetUrl = chosenExeUrl,
            ExeAssetFileName = chosenExeName,
            PublishedAt = publishedAt,
            Message = isNewer
                ? $"Nova verzija je dostupna: {normalizedLatest} (trenutna: {currentVersion})."
                : $"Koristite najnoviju verziju programa Dare Media Downloader ({currentVersion})."
        };
    }

    public async Task<(bool Success, string Message)> DownloadAndStageUpdateAsync(
        UpdateInfo info,
        string appDirectory,
        CancellationToken ct = default)
    {
        bool installedMode = IsInstalledEdition(appDirectory);
        string downloadUrl;
        string fileName;

        if (installedMode && !string.IsNullOrWhiteSpace(info.ExeAssetUrl) &&
            info.ExeAssetFileName.Contains("Setup", StringComparison.OrdinalIgnoreCase))
        {
            downloadUrl = info.ExeAssetUrl;
            fileName = info.ExeAssetFileName;
        }
        else if (!string.IsNullOrWhiteSpace(info.PortableZipUrl))
        {
            downloadUrl = info.PortableZipUrl;
            fileName = info.PortableZipFileName;
        }
        else if (!string.IsNullOrWhiteSpace(info.ExeAssetUrl))
        {
            downloadUrl = info.ExeAssetUrl;
            fileName = info.ExeAssetFileName;
        }
        else
        {
            return (false, "Nije pronađen paket za automatsko preuzimanje u ovom izdanju.");
        }

        if (!installedMode && !PortablePathService.CanWriteToDirectory(appDirectory))
        {
            return (false, "Folder programa nema dozvolu za pisanje. Preuzmite novu verziju ručno sa GitHub Releases stranice.");
        }

        var tempRoot = Path.Combine(Path.GetTempPath(), $"DMD_Update_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        var downloadedFile = Path.Combine(tempRoot, fileName);

        using (var dlClient = new HttpClient { Timeout = TimeSpan.FromMinutes(15) })
        {
            dlClient.DefaultRequestHeaders.UserAgent.ParseAdd($"Dare-Media-Downloader/{CurrentAppVersion}");
            using var resp = await dlClient.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();

            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(downloadedFile);
            await src.CopyToAsync(dst, ct);
        }

        var currentPid = Environment.ProcessId;
        var exeName = "Dare Media Downloader.exe";
        var helperScriptPath = Path.Combine(tempRoot, "apply_update.ps1");

        string scriptContent;
        if (installedMode && fileName.Contains("Setup", StringComparison.OrdinalIgnoreCase))
        {
            scriptContent = BuildSilentSetupUpdaterScript(currentPid, downloadedFile, appDirectory, exeName, tempRoot);
        }
        else
        {
            var isZip = fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
            scriptContent = BuildPortableUpdaterScript(currentPid, downloadedFile, appDirectory, exeName, tempRoot, isZip);
        }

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
        return (true, "Ažuriranje je preuzeto. Program će se zatvoriti, bezbedno primeniti novu verziju (čuvajući sve korisničke podatke) i ponovo se pokrenuti.");
    }

    public static string BuildSilentSetupUpdaterScript(
        int pid,
        string setupExePath,
        string targetDir,
        string exeName,
        string tempRoot)
    {
        string Esc(string s) => s.Replace("'", "''");
        var sb = new StringBuilder();
        sb.AppendLine("$ErrorActionPreference = 'Stop'");
        sb.AppendLine($"$pidToWait = {pid}");
        sb.AppendLine($"$setup = '{Esc(setupExePath)}'");
        sb.AppendLine($"$targetDir = '{Esc(targetDir.TrimEnd('\\'))}'");
        sb.AppendLine($"$exeName = '{Esc(exeName)}'");
        sb.AppendLine($"$tempRoot = '{Esc(tempRoot)}'");
        sb.AppendLine("for ($i = 0; $i -lt 60; $i++) {");
        sb.AppendLine("    if (-not (Get-Process -Id $pidToWait -ErrorAction SilentlyContinue)) { break }");
        sb.AppendLine("    Start-Sleep -Milliseconds 500");
        sb.AppendLine("}");
        sb.AppendLine("Start-Process -FilePath $setup -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /AUTOUPDATE=1' -Wait");
        sb.AppendLine("Start-Process -FilePath (Join-Path $targetDir $exeName) -WorkingDirectory $targetDir");
        sb.AppendLine("Start-Sleep -Seconds 2");
        sb.AppendLine("Remove-Item -Path $tempRoot -Recurse -Force -ErrorAction SilentlyContinue");
        return sb.ToString();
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
            sb.AppendLine("    if ($_.Name -ieq 'data') { return }");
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
        if (string.IsNullOrWhiteSpace(raw)) return "0.0";
        var cleaned = raw.Trim().TrimStart('v', 'V');
        var dashIdx = cleaned.IndexOf('-');
        if (dashIdx > 0) cleaned = cleaned[..dashIdx];
        return cleaned;
    }

    public static int CompareVersions(string latest, string current)
    {
        static Version ToFourPart(string v)
        {
            var norm = NormalizeVersion(v);
            var parts = norm.Split('.');
            int a = parts.Length > 0 && int.TryParse(parts[0], out var p0) ? p0 : 0;
            int b = parts.Length > 1 && int.TryParse(parts[1], out var p1) ? p1 : 0;
            int c = parts.Length > 2 && int.TryParse(parts[2], out var p2) ? p2 : 0;
            int d = parts.Length > 3 && int.TryParse(parts[3], out var p3) ? p3 : 0;
            return new Version(a, b, c, d);
        }

        return ToFourPart(latest).CompareTo(ToFourPart(current));
    }
}
