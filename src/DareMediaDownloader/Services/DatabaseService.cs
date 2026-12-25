using DareMediaDownloader.Models;
using Microsoft.Data.Sqlite;
using System.IO;

namespace DareMediaDownloader.Services;

public sealed class DatabaseService
{
    private readonly string _connectionString;
    private readonly object _dbLock = new();

    public DatabaseService(string databasePath)
    {
        var dir = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();

        InitializeSchema();
    }

    private void InitializeSchema()
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE IF NOT EXISTS Settings (
                    Key TEXT PRIMARY KEY,
                    Value TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS DownloadHistory (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Title TEXT NOT NULL,
                    Author TEXT NOT NULL DEFAULT '',
                    Url TEXT NOT NULL,
                    Source TEXT NOT NULL DEFAULT '',
                    MediaKind TEXT NOT NULL,
                    Format TEXT NOT NULL,
                    Quality TEXT NOT NULL,
                    FileSize TEXT NOT NULL DEFAULT '-',
                    OutputPath TEXT NOT NULL DEFAULT '',
                    Status TEXT NOT NULL DEFAULT 'Završeno',
                    DownloadedAt TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS Favorites (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Title TEXT NOT NULL,
                    Author TEXT NOT NULL DEFAULT '',
                    Url TEXT NOT NULL UNIQUE,
                    Source TEXT NOT NULL DEFAULT 'YouTube',
                    DurationDisplay TEXT NOT NULL DEFAULT '-',
                    ContentType TEXT NOT NULL DEFAULT 'Video / Audio',
                    IsPlaylist INTEGER NOT NULL DEFAULT 0,
                    AddedAt TEXT NOT NULL
                );
                """;
            cmd.ExecuteNonQuery();
        }
    }

    public AppSettings LoadSettings(string defaultDownloadFolder)
    {
        var settings = new AppSettings
        {
            DownloadFolder = defaultDownloadFolder,
            PlayerVolume = AppSettings.DefaultPlayerVolume,
            AutoUpdateYouTubeComponents = true
        };

        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Key, Value FROM Settings;";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                dict[reader.GetString(0)] = reader.GetString(1);
            }
        }

        if (dict.TryGetValue(nameof(AppSettings.DownloadFolder), out var folder) && !string.IsNullOrWhiteSpace(folder))
            settings.DownloadFolder = folder;
        if (dict.TryGetValue(nameof(AppSettings.DefaultAudioFormat), out var audioFmt))
            settings.DefaultAudioFormat = audioFmt;
        if (dict.TryGetValue(nameof(AppSettings.DefaultAudioQuality), out var audioQ))
            settings.DefaultAudioQuality = audioQ;
        if (dict.TryGetValue(nameof(AppSettings.DefaultVideoFormat), out var videoFmt))
            settings.DefaultVideoFormat = videoFmt.Trim().ToLowerInvariant();
        if (dict.TryGetValue(nameof(AppSettings.DefaultVideoResolution), out var videoRes))
            settings.DefaultVideoResolution = videoRes;
        if (dict.TryGetValue(nameof(AppSettings.MaxConcurrentDownloads), out var maxConc) && int.TryParse(maxConc, out var parsedMax))
            settings.MaxConcurrentDownloads = Math.Clamp(parsedMax, 1, 5);
        if (dict.TryGetValue(nameof(AppSettings.Language), out var lang))
            settings.Language = lang;
        if (dict.TryGetValue(nameof(AppSettings.AutoCheckUpdates), out var autoUpd) && bool.TryParse(autoUpd, out var parsedAutoUpd))
            settings.AutoCheckUpdates = parsedAutoUpd;
        if (dict.TryGetValue(nameof(AppSettings.AutoUpdateYouTubeComponents), out var autoYt) && bool.TryParse(autoYt, out var parsedAutoYt))
            settings.AutoUpdateYouTubeComponents = parsedAutoYt;
        if (dict.TryGetValue(nameof(AppSettings.SaveDownloadHistory), out var saveHist) && bool.TryParse(saveHist, out var parsedSaveHist))
            settings.SaveDownloadHistory = parsedSaveHist;
        if (dict.TryGetValue(nameof(AppSettings.LicenseAccepted), out var licAcc) && bool.TryParse(licAcc, out var parsedLicAcc))
            settings.LicenseAccepted = parsedLicAcc;
        if (dict.TryGetValue(nameof(AppSettings.CookiesFilePath), out var cookies))
            settings.CookiesFilePath = cookies;
        if (dict.TryGetValue(nameof(AppSettings.UpdateManifestUrl), out var manifestUrl))
            settings.UpdateManifestUrl = manifestUrl;
        if (dict.TryGetValue(nameof(AppSettings.PlayerVolume), out var volStr) && int.TryParse(volStr, out var parsedVol))
            settings.PlayerVolume = Math.Clamp(parsedVol, 0, 100);

        return settings;
    }

    public void SaveSettings(AppSettings settings)
    {
        var pairs = new Dictionary<string, string>
        {
            [nameof(AppSettings.DownloadFolder)] = settings.DownloadFolder ?? string.Empty,
            [nameof(AppSettings.DefaultAudioFormat)] = settings.DefaultAudioFormat ?? "MP3",
            [nameof(AppSettings.DefaultAudioQuality)] = settings.DefaultAudioQuality ?? "192",
            [nameof(AppSettings.DefaultVideoFormat)] = settings.DefaultVideoFormat ?? "mp4",
            [nameof(AppSettings.DefaultVideoResolution)] = settings.DefaultVideoResolution ?? "1080p",
            [nameof(AppSettings.MaxConcurrentDownloads)] = Math.Clamp(settings.MaxConcurrentDownloads, 1, 5).ToString(),
            [nameof(AppSettings.Language)] = settings.Language ?? "sr-Latn",
            [nameof(AppSettings.AutoCheckUpdates)] = settings.AutoCheckUpdates.ToString(),
            [nameof(AppSettings.AutoUpdateYouTubeComponents)] = settings.AutoUpdateYouTubeComponents.ToString(),
            [nameof(AppSettings.SaveDownloadHistory)] = settings.SaveDownloadHistory.ToString(),
            [nameof(AppSettings.LicenseAccepted)] = settings.LicenseAccepted.ToString(),
            [nameof(AppSettings.CookiesFilePath)] = settings.CookiesFilePath ?? string.Empty,
            [nameof(AppSettings.UpdateManifestUrl)] = settings.UpdateManifestUrl ?? string.Empty,
            [nameof(AppSettings.PlayerVolume)] = Math.Clamp(settings.PlayerVolume, 0, 100).ToString()
        };

        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();

            foreach (var kv in pairs)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO Settings (Key, Value)
                    VALUES ($key, $value)
                    ON CONFLICT(Key) DO UPDATE SET Value = excluded.Value;
                    """;
                cmd.Parameters.AddWithValue("$key", kv.Key);
                cmd.Parameters.AddWithValue("$value", kv.Value);
                cmd.ExecuteNonQuery();
            }

            tx.Commit();
        }
    }

    public long AddFavorite(FavoriteItem item)
    {
        if (string.IsNullOrWhiteSpace(item.Url)) return 0;

        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO Favorites (Title, Author, Url, Source, DurationDisplay, ContentType, IsPlaylist, AddedAt)
                VALUES ($title, $author, $url, $source, $duration, $contentType, $isPlaylist, $addedAt)
                ON CONFLICT(Url) DO UPDATE SET
                    Title = excluded.Title,
                    Author = excluded.Author,
                    Source = excluded.Source,
                    DurationDisplay = excluded.DurationDisplay,
                    ContentType = excluded.ContentType,
                    IsPlaylist = excluded.IsPlaylist,
                    AddedAt = excluded.AddedAt;
                SELECT Id FROM Favorites WHERE Url = $url;
                """;
            cmd.Parameters.AddWithValue("$title", string.IsNullOrWhiteSpace(item.Title) ? item.Url : item.Title);
            cmd.Parameters.AddWithValue("$author", item.Author ?? string.Empty);
            cmd.Parameters.AddWithValue("$url", item.Url.Trim());
            cmd.Parameters.AddWithValue("$source", string.IsNullOrWhiteSpace(item.Source) ? "YouTube" : item.Source);
            cmd.Parameters.AddWithValue("$duration", string.IsNullOrWhiteSpace(item.DurationDisplay) ? "-" : item.DurationDisplay);
            cmd.Parameters.AddWithValue("$contentType", string.IsNullOrWhiteSpace(item.ContentType) ? "Video / Audio" : item.ContentType);
            cmd.Parameters.AddWithValue("$isPlaylist", item.IsPlaylist ? 1 : 0);
            cmd.Parameters.AddWithValue("$addedAt", item.AddedAt.ToString("O"));

            var id = (long)(cmd.ExecuteScalar() ?? 0L);
            item.Id = id;
            return id;
        }
    }

    public List<FavoriteItem> GetFavorites(string? filter = null)
    {
        var list = new List<FavoriteItem>();
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using var cmd = conn.CreateCommand();
            if (string.IsNullOrWhiteSpace(filter))
            {
                cmd.CommandText = """
                    SELECT Id, Title, Author, Url, Source, DurationDisplay, ContentType, IsPlaylist, AddedAt
                    FROM Favorites
                    ORDER BY Id DESC
                    LIMIT 500;
                    """;
            }
            else
            {
                cmd.CommandText = """
                    SELECT Id, Title, Author, Url, Source, DurationDisplay, ContentType, IsPlaylist, AddedAt
                    FROM Favorites
                    WHERE Title LIKE $q OR Author LIKE $q OR Source LIKE $q OR Url LIKE $q
                    ORDER BY Id DESC
                    LIMIT 500;
                    """;
                cmd.Parameters.AddWithValue("$q", $"%{filter.Trim()}%");
            }

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                DateTime.TryParse(reader.GetString(8), out var dt);
                list.Add(new FavoriteItem
                {
                    Id = reader.GetInt64(0),
                    Title = reader.GetString(1),
                    Author = reader.GetString(2),
                    Url = reader.GetString(3),
                    Source = reader.GetString(4),
                    DurationDisplay = reader.GetString(5),
                    ContentType = reader.GetString(6),
                    IsPlaylist = reader.GetInt32(7) != 0,
                    AddedAt = dt == default ? DateTime.Now : dt
                });
            }
        }

        return list;
    }

    public bool IsFavorite(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(1) FROM Favorites WHERE Url = $url;";
            cmd.Parameters.AddWithValue("$url", url.Trim());
            return Convert.ToInt64(cmd.ExecuteScalar() ?? 0L) > 0;
        }
    }

    public void DeleteFavorite(long id)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM Favorites WHERE Id = $id;";
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }
    }

    public void DeleteFavoriteByUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM Favorites WHERE Url = $url;";
            cmd.Parameters.AddWithValue("$url", url.Trim());
            cmd.ExecuteNonQuery();
        }
    }

    public void ClearFavorites()
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM Favorites;";
            cmd.ExecuteNonQuery();
        }
    }

    public long AddHistoryItem(HistoryItem item)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO DownloadHistory
                (Title, Author, Url, Source, MediaKind, Format, Quality, FileSize, OutputPath, Status, DownloadedAt)
                VALUES
                ($title, $author, $url, $source, $mediaKind, $format, $quality, $fileSize, $outputPath, $status, $downloadedAt);
                SELECT last_insert_rowid();
                """;
            cmd.Parameters.AddWithValue("$title", item.Title);
            cmd.Parameters.AddWithValue("$author", item.Author);
            cmd.Parameters.AddWithValue("$url", item.Url);
            cmd.Parameters.AddWithValue("$source", item.Source);
            cmd.Parameters.AddWithValue("$mediaKind", item.MediaKind);
            cmd.Parameters.AddWithValue("$format", item.Format);
            cmd.Parameters.AddWithValue("$quality", item.Quality);
            cmd.Parameters.AddWithValue("$fileSize", item.FileSize);
            cmd.Parameters.AddWithValue("$outputPath", item.OutputPath);
            cmd.Parameters.AddWithValue("$status", item.Status);
            cmd.Parameters.AddWithValue("$downloadedAt", item.DownloadedAt.ToString("O"));

            var id = (long)(cmd.ExecuteScalar() ?? 0L);
            item.Id = id;
            return id;
        }
    }

    public List<HistoryItem> GetHistory(string? filter = null)
    {
        var list = new List<HistoryItem>();
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using var cmd = conn.CreateCommand();
            if (string.IsNullOrWhiteSpace(filter))
            {
                cmd.CommandText = """
                    SELECT Id, Title, Author, Url, Source, MediaKind, Format, Quality, FileSize, OutputPath, Status, DownloadedAt
                    FROM DownloadHistory
                    ORDER BY Id DESC
                    LIMIT 500;
                    """;
            }
            else
            {
                cmd.CommandText = """
                    SELECT Id, Title, Author, Url, Source, MediaKind, Format, Quality, FileSize, OutputPath, Status, DownloadedAt
                    FROM DownloadHistory
                    WHERE Title LIKE $q OR Author LIKE $q OR Source LIKE $q OR Format LIKE $q
                    ORDER BY Id DESC
                    LIMIT 500;
                    """;
                cmd.Parameters.AddWithValue("$q", $"%{filter.Trim()}%");
            }

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                DateTime.TryParse(reader.GetString(11), out var dt);
                list.Add(new HistoryItem
                {
                    Id = reader.GetInt64(0),
                    Title = reader.GetString(1),
                    Author = reader.GetString(2),
                    Url = reader.GetString(3),
                    Source = reader.GetString(4),
                    MediaKind = reader.GetString(5),
                    Format = reader.GetString(6),
                    Quality = reader.GetString(7),
                    FileSize = reader.GetString(8),
                    OutputPath = reader.GetString(9),
                    Status = reader.GetString(10),
                    DownloadedAt = dt == default ? DateTime.Now : dt
                });
            }
        }

        return list;
    }

    public void DeleteHistoryItem(long id)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM DownloadHistory WHERE Id = $id;";
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }
    }

    public void ClearHistory()
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM DownloadHistory;";
            cmd.ExecuteNonQuery();
        }
    }

    public void SaveCachedStatsJson(string json)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO Settings (Key, Value)
                VALUES ('__CachedGitHubStatsJson', $value)
                ON CONFLICT(Key) DO UPDATE SET Value = excluded.Value;
                """;
            cmd.Parameters.AddWithValue("$value", json);
            cmd.ExecuteNonQuery();
        }
    }

    public string? LoadCachedStatsJson()
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Value FROM Settings WHERE Key = '__CachedGitHubStatsJson';";
            return cmd.ExecuteScalar() as string;
        }
    }

    public void SaveCachedChangelogJson(string json)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO Settings (Key, Value)
                VALUES ('__CachedGitHubChangelogJson', $value)
                ON CONFLICT(Key) DO UPDATE SET Value = excluded.Value;
                """;
            cmd.Parameters.AddWithValue("$value", json);
            cmd.ExecuteNonQuery();
        }
    }

    public string? LoadCachedChangelogJson()
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Value FROM Settings WHERE Key = '__CachedGitHubChangelogJson';";
            return cmd.ExecuteScalar() as string;
        }
    }
}
