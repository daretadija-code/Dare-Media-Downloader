using DareMediaDownloader.Models;
using System.Net.Http;
using System.Text.Json;

namespace DareMediaDownloader.Services;

/// <summary>
/// Fetches real public GitHub Releases download counts without requiring authentication or tokens.
/// Excludes auxiliary metadata files (SHA256SUMS.txt, manifests) and caches the last successful result in SQLite.
/// </summary>
public sealed class GitHubStatsService
{
    public const string ReleasesApiUrl =
        $"https://api.github.com/repos/{UpdateCheckService.GitHubOwner}/{UpdateCheckService.GitHubRepo}/releases?per_page=100";

    private static readonly HttpClient Http = CreateHttpClient();
    private readonly DatabaseService _database;

    public GitHubStatsService(DatabaseService database)
    {
        _database = database;
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Dare-Media-Downloader/{UpdateCheckService.CurrentAppVersion}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public async Task<GitHubStatsInfo> FetchStatsAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await Http.GetAsync(ReleasesApiUrl, ct);
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync(ct);

            var stats = ParseReleasesJson(json);
            stats.IsFromCache = false;
            stats.StatusNote = $"GitHub Releases API ({stats.LastUpdatedDisplay})";

            var serialized = JsonSerializer.Serialize(stats);
            _database.SaveCachedStatsJson(serialized);
            return stats;
        }
        catch (Exception ex)
        {
            var cached = LoadCachedStats();
            if (cached != null)
            {
                cached.IsFromCache = true;
                cached.StatusNote = $"Offline ({ex.Message}) — cached: {cached.LastUpdatedDisplay}";
                return cached;
            }

            return new GitHubStatsInfo
            {
                IsFromCache = true,
                LastUpdatedUtc = DateTime.UtcNow,
                StatusNote = $"Offline ({ex.Message})"
            };
        }
    }

    public GitHubStatsInfo? LoadCachedStats()
    {
        try
        {
            var json = _database.LoadCachedStatsJson();
            if (string.IsNullOrWhiteSpace(json)) return null;
            return JsonSerializer.Deserialize<GitHubStatsInfo>(json);
        }
        catch
        {
            return null;
        }
    }

    public static GitHubStatsInfo ParseReleasesJson(string json)
    {
        var stats = new GitHubStatsInfo
        {
            RepositoryUrl = UpdateCheckService.RepositoryHtmlUrl,
            LastUpdatedUtc = DateTime.UtcNow
        };

        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return stats;

        foreach (var rel in doc.RootElement.EnumerateArray())
        {
            if (rel.TryGetProperty("draft", out var draftProp) && draftProp.ValueKind == JsonValueKind.True)
                continue;

            stats.ReleaseCount++;
            var tag = rel.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() ?? "-" : "-";
            var relName = rel.TryGetProperty("name", out var nameProp) ? nameProp.GetString() ?? tag : tag;

            if (stats.LatestReleaseTag == "-")
                stats.LatestReleaseTag = tag;

            DateTime? publishedAt = null;
            if (rel.TryGetProperty("published_at", out var pubProp) &&
                DateTime.TryParse(pubProp.GetString(), out var parsedDate))
            {
                publishedAt = parsedDate;
            }

            if (!rel.TryGetProperty("assets", out var assetsProp) || assetsProp.ValueKind != JsonValueKind.Array)
                continue;

            foreach (var asset in assetsProp.EnumerateArray())
            {
                var assetName = asset.TryGetProperty("name", out var aName) ? aName.GetString() ?? string.Empty : string.Empty;
                // Exclude auxiliary metadata files so automated checks never distort package download totals
                if (assetName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ||
                    assetName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                    continue;

                var dlCount = asset.TryGetProperty("download_count", out var dlProp) && dlProp.ValueKind == JsonValueKind.Number
                    ? dlProp.GetInt64()
                    : 0L;
                var sizeBytes = asset.TryGetProperty("size", out var szProp) && szProp.ValueKind == JsonValueKind.Number
                    ? szProp.GetInt64()
                    : 0L;

                string pkgType;
                if (assetName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    stats.ExeDownloads += dlCount;
                    pkgType = assetName.Contains("Setup", StringComparison.OrdinalIgnoreCase)
                        ? "Setup EXE"
                        : "Standalone EXE";
                }
                else if (assetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    stats.PortableZipDownloads += dlCount;
                    pkgType = "Portable ZIP";
                }
                else
                {
                    stats.OtherDownloads += dlCount;
                    pkgType = "Other";
                }

                stats.Assets.Add(new ReleaseAssetStat
                {
                    ReleaseTag = tag,
                    ReleaseName = relName,
                    AssetName = assetName,
                    PackageType = pkgType,
                    DownloadCount = dlCount,
                    SizeBytes = sizeBytes,
                    PublishedAt = publishedAt
                });
            }
        }

        return stats;
    }
}
