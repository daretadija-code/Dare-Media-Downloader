using DareMediaDownloader.Models;
using Microsoft.Data.Sqlite;
using System.Globalization;
using System.IO;
using System.Text.Json;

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
                    Status TEXT NOT NULL DEFAULT 'Completed',
                    DownloadedAt TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS Favorites (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Title TEXT NOT NULL,
                    Author TEXT NOT NULL DEFAULT '',
                    Url TEXT NOT NULL UNIQUE,
                    Source TEXT NOT NULL DEFAULT 'YouTube',
                    DurationDisplay TEXT NOT NULL DEFAULT '-',
                    ContentType TEXT NOT NULL DEFAULT 'Video',
                    IsPlaylist INTEGER NOT NULL DEFAULT 0,
                    IsChannel INTEGER NOT NULL DEFAULT 0,
                    Category TEXT NOT NULL DEFAULT 'video',
                    ListName TEXT NOT NULL DEFAULT 'General',
                    AddedAt TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS FavoriteVideoLists (
                    Name TEXT PRIMARY KEY,
                    CreatedAt TEXT NOT NULL
                );
                """;
            cmd.ExecuteNonQuery();

            // Safe schema migration for existing v4.0-4.3 databases
            TryAlterColumn(conn, "ALTER TABLE Favorites ADD COLUMN IsChannel INTEGER NOT NULL DEFAULT 0;");
            TryAlterColumn(conn, "ALTER TABLE Favorites ADD COLUMN Category TEXT NOT NULL DEFAULT 'video';");
            TryAlterColumn(conn, "ALTER TABLE Favorites ADD COLUMN ListName TEXT NOT NULL DEFAULT 'General';");

            using var initList = conn.CreateCommand();
            initList.CommandText = "INSERT OR IGNORE INTO FavoriteVideoLists (Name, CreatedAt) VALUES ('General', $now);";
            initList.Parameters.AddWithValue("$now", DateTime.Now.ToString("O"));
            initList.ExecuteNonQuery();
        }
    }

    private static void TryAlterColumn(SqliteConnection conn, string sql)
    {
        try
        {
            using var c = conn.CreateCommand();
            c.CommandText = sql;
            c.ExecuteNonQuery();
        }
        catch
        {
            // Column already exists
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
                dict[reader.GetString(0)] = reader.GetString(1);
        }

        if (dict.TryGetValue(nameof(AppSettings.DownloadFolder), out var folder) && !string.IsNullOrWhiteSpace(folder))
            settings.DownloadFolder = folder;
        if (dict.TryGetValue(nameof(AppSettings.UseCustomDownloadFolder), out var useCust) && bool.TryParse(useCust, out var pCust))
            settings.UseCustomDownloadFolder = pCust;
        if (dict.TryGetValue(nameof(AppSettings.DefaultAudioFormat), out var audioFmt))
            settings.DefaultAudioFormat = audioFmt;
        if (dict.TryGetValue(nameof(AppSettings.DefaultAudioQuality), out var audioQ))
            settings.DefaultAudioQuality = audioQ;
        if (dict.TryGetValue(nameof(AppSettings.DefaultVideoFormat), out var videoFmt))
            settings.DefaultVideoFormat = videoFmt.Trim().ToLowerInvariant();
        if (dict.TryGetValue(nameof(AppSettings.DefaultVideoResolution), out var videoRes))
            settings.DefaultVideoResolution = videoRes;
        if (dict.TryGetValue(nameof(AppSettings.SelectedFormatId), out var selFmt) && !string.IsNullOrWhiteSpace(selFmt))
            settings.SelectedFormatId = selFmt;
        if (dict.TryGetValue(nameof(AppSettings.OutputNameComposition), out var outName) && Enum.TryParse<OutputNameComposition>(outName, out var pOutName))
            settings.OutputNameComposition = pOutName;
        if (dict.TryGetValue(nameof(AppSettings.MaxConcurrentDownloads), out var maxConc) && int.TryParse(maxConc, out var parsedMax))
            settings.MaxConcurrentDownloads = Math.Clamp(parsedMax, 1, 5);
        if (dict.TryGetValue(nameof(AppSettings.ResumeIncompleteDownloads), out var resInc) && bool.TryParse(resInc, out var pResInc))
            settings.ResumeIncompleteDownloads = pResInc;
        if (dict.TryGetValue(nameof(AppSettings.ExtractionTimeoutMinutes), out var extMin) && int.TryParse(extMin, out var pExtMin))
            settings.ExtractionTimeoutMinutes = Math.Clamp(pExtMin, 1, 30);
        if (dict.TryGetValue(nameof(AppSettings.Language), out var lang))
            settings.Language = lang;
        if (dict.TryGetValue(nameof(AppSettings.StartupTabIndex), out var startTab) && int.TryParse(startTab, out var pStartTab))
            settings.StartupTabIndex = Math.Clamp(pStartTab, 0, 3);
        if (dict.TryGetValue(nameof(AppSettings.MinimizeToTray), out var minTray) && bool.TryParse(minTray, out var pMinTray))
            settings.MinimizeToTray = pMinTray;
        if (dict.TryGetValue(nameof(AppSettings.SearchResultLimit), out var sLim) && int.TryParse(sLim, out var pSLim))
            settings.SearchResultLimit = Math.Clamp(pSLim, 10, 500);
        if (dict.TryGetValue(nameof(AppSettings.AutoCheckUpdates), out var autoUpd) && bool.TryParse(autoUpd, out var parsedAutoUpd))
            settings.AutoCheckUpdates = parsedAutoUpd;
        if (dict.TryGetValue(nameof(AppSettings.UpdateCheckIntervalMinutes), out var updInt) && int.TryParse(updInt, out var pUpdInt))
            settings.UpdateCheckIntervalMinutes = pUpdInt;
        if (dict.TryGetValue(nameof(AppSettings.AutoUpdateYouTubeComponents), out var autoYt) && bool.TryParse(autoYt, out var parsedAutoYt))
            settings.AutoUpdateYouTubeComponents = parsedAutoYt;
        if (dict.TryGetValue(nameof(AppSettings.YtDlpBranch), out var ytBr) && !string.IsNullOrWhiteSpace(ytBr))
            settings.YtDlpBranch = ytBr;
        if (dict.TryGetValue(nameof(AppSettings.SaveDownloadHistory), out var saveHist) && bool.TryParse(saveHist, out var parsedSaveHist))
            settings.SaveDownloadHistory = parsedSaveHist;
        if (dict.TryGetValue(nameof(AppSettings.LicenseAccepted), out var licAcc) && bool.TryParse(licAcc, out var parsedLicAcc))
            settings.LicenseAccepted = parsedLicAcc;
        if (dict.TryGetValue(nameof(AppSettings.CookiesFilePath), out var cookies))
            settings.CookiesFilePath = cookies;
        if (dict.TryGetValue(nameof(AppSettings.UpdateManifestUrl), out var manifestUrl))
            settings.UpdateManifestUrl = manifestUrl;
        if (dict.TryGetValue(nameof(AppSettings.MastodonInstanceUrl), out var mastodon))
            settings.MastodonInstanceUrl = mastodon;
        if (dict.TryGetValue(nameof(AppSettings.PlayerVolume), out var volStr) && int.TryParse(volStr, out var parsedVol))
            settings.PlayerVolume = Math.Clamp(parsedVol, 0, 100);
        if (dict.TryGetValue(nameof(AppSettings.PlayerSpeed), out var spdStr) && double.TryParse(spdStr, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedSpd))
            settings.PlayerSpeed = Math.Clamp(parsedSpd, 0.5, 2.5);
        if (dict.TryGetValue(nameof(AppSettings.PlayerBestQuality), out var pBq) && bool.TryParse(pBq, out var bBq))
            settings.PlayerBestQuality = bBq;
        if (dict.TryGetValue(nameof(AppSettings.PlayerShowVideoOnPlay), out var pSv) && bool.TryParse(pSv, out var bSv))
            settings.PlayerShowVideoOnPlay = bSv;
        if (dict.TryGetValue(nameof(AppSettings.PlayerRewindSeconds), out var pRw) && int.TryParse(pRw, out var iRw))
            settings.PlayerRewindSeconds = Math.Clamp(iRw, 1, 900);
        if (dict.TryGetValue(nameof(AppSettings.PlayerForwardSeconds), out var pFw) && int.TryParse(pFw, out var iFw))
            settings.PlayerForwardSeconds = Math.Clamp(iFw, 1, 900);
        if (dict.TryGetValue(nameof(AppSettings.SoundStartup), out var s1) && bool.TryParse(s1, out var b1)) settings.SoundStartup = b1;
        if (dict.TryGetValue(nameof(AppSettings.SoundWaiting), out var s2) && bool.TryParse(s2, out var b2)) settings.SoundWaiting = b2;
        if (dict.TryGetValue(nameof(AppSettings.SoundNewDownload), out var s3) && bool.TryParse(s3, out var b3)) settings.SoundNewDownload = b3;
        if (dict.TryGetValue(nameof(AppSettings.SoundDownloadComplete), out var s4) && bool.TryParse(s4, out var b4)) settings.SoundDownloadComplete = b4;
        if (dict.TryGetValue(nameof(AppSettings.SoundDownloadError), out var s5) && bool.TryParse(s5, out var b5)) settings.SoundDownloadError = b5;
        if (dict.TryGetValue(nameof(AppSettings.ScreenReaderAnnouncements), out var s6) && bool.TryParse(s6, out var b6)) settings.ScreenReaderAnnouncements = b6;

        return settings;
    }

    public void SaveSettings(AppSettings settings)
    {
        var pairs = new Dictionary<string, string>
        {
            [nameof(AppSettings.DownloadFolder)] = settings.DownloadFolder ?? string.Empty,
            [nameof(AppSettings.UseCustomDownloadFolder)] = settings.UseCustomDownloadFolder.ToString(),
            [nameof(AppSettings.DefaultAudioFormat)] = settings.DefaultAudioFormat ?? "MP3",
            [nameof(AppSettings.DefaultAudioQuality)] = settings.DefaultAudioQuality ?? "192",
            [nameof(AppSettings.DefaultVideoFormat)] = settings.DefaultVideoFormat ?? "mp4",
            [nameof(AppSettings.DefaultVideoResolution)] = settings.DefaultVideoResolution ?? "1080p",
            [nameof(AppSettings.SelectedFormatId)] = settings.SelectedFormatId ?? "audio:mp3",
            [nameof(AppSettings.OutputNameComposition)] = settings.OutputNameComposition.ToString(),
            [nameof(AppSettings.MaxConcurrentDownloads)] = Math.Clamp(settings.MaxConcurrentDownloads, 1, 5).ToString(),
            [nameof(AppSettings.ResumeIncompleteDownloads)] = settings.ResumeIncompleteDownloads.ToString(),
            [nameof(AppSettings.ExtractionTimeoutMinutes)] = Math.Clamp(settings.ExtractionTimeoutMinutes, 1, 30).ToString(),
            [nameof(AppSettings.Language)] = settings.Language ?? "en",
            [nameof(AppSettings.StartupTabIndex)] = Math.Clamp(settings.StartupTabIndex, 0, 3).ToString(),
            [nameof(AppSettings.MinimizeToTray)] = settings.MinimizeToTray.ToString(),
            [nameof(AppSettings.SearchResultLimit)] = Math.Clamp(settings.SearchResultLimit, 10, 500).ToString(),
            [nameof(AppSettings.AutoCheckUpdates)] = settings.AutoCheckUpdates.ToString(),
            [nameof(AppSettings.UpdateCheckIntervalMinutes)] = settings.UpdateCheckIntervalMinutes.ToString(),
            [nameof(AppSettings.AutoUpdateYouTubeComponents)] = settings.AutoUpdateYouTubeComponents.ToString(),
            [nameof(AppSettings.YtDlpBranch)] = settings.YtDlpBranch ?? "stable",
            [nameof(AppSettings.SaveDownloadHistory)] = settings.SaveDownloadHistory.ToString(),
            [nameof(AppSettings.LicenseAccepted)] = settings.LicenseAccepted.ToString(),
            [nameof(AppSettings.CookiesFilePath)] = settings.CookiesFilePath ?? string.Empty,
            [nameof(AppSettings.UpdateManifestUrl)] = settings.UpdateManifestUrl ?? string.Empty,
            [nameof(AppSettings.MastodonInstanceUrl)] = settings.MastodonInstanceUrl ?? string.Empty,
            [nameof(AppSettings.PlayerVolume)] = Math.Clamp(settings.PlayerVolume, 0, 100).ToString(),
            [nameof(AppSettings.PlayerSpeed)] = Math.Clamp(settings.PlayerSpeed, 0.5, 2.5).ToString(CultureInfo.InvariantCulture),
            [nameof(AppSettings.PlayerBestQuality)] = settings.PlayerBestQuality.ToString(),
            [nameof(AppSettings.PlayerShowVideoOnPlay)] = settings.PlayerShowVideoOnPlay.ToString(),
            [nameof(AppSettings.PlayerRewindSeconds)] = Math.Clamp(settings.PlayerRewindSeconds, 1, 900).ToString(),
            [nameof(AppSettings.PlayerForwardSeconds)] = Math.Clamp(settings.PlayerForwardSeconds, 1, 900).ToString(),
            [nameof(AppSettings.SoundStartup)] = settings.SoundStartup.ToString(),
            [nameof(AppSettings.SoundWaiting)] = settings.SoundWaiting.ToString(),
            [nameof(AppSettings.SoundNewDownload)] = settings.SoundNewDownload.ToString(),
            [nameof(AppSettings.SoundDownloadComplete)] = settings.SoundDownloadComplete.ToString(),
            [nameof(AppSettings.SoundDownloadError)] = settings.SoundDownloadError.ToString(),
            [nameof(AppSettings.ScreenReaderAnnouncements)] = settings.ScreenReaderAnnouncements.ToString()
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

    // ---- Favorite Video Lists (TCA-style) ----
    public List<string> GetVideoLists()
    {
        var lists = new List<string>();
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Name FROM FavoriteVideoLists ORDER BY Name COLLATE NOCASE;";
            using var r = cmd.ExecuteReader();
            while (r.Read()) lists.Add(r.GetString(0));
        }
        if (lists.Count == 0)
        {
            CreateVideoList("General");
            lists.Add("General");
        }
        return lists;
    }

    public void CreateVideoList(string name)
    {
        name = (name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name)) return;
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT OR IGNORE INTO FavoriteVideoLists (Name, CreatedAt) VALUES ($name, $now);";
            cmd.Parameters.AddWithValue("$name", name);
            cmd.Parameters.AddWithValue("$now", DateTime.Now.ToString("O"));
            cmd.ExecuteNonQuery();
        }
    }

    public void RenameVideoList(string oldName, string newName)
    {
        oldName = (oldName ?? string.Empty).Trim();
        newName = (newName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(oldName) || string.IsNullOrWhiteSpace(newName) || oldName == newName) return;
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();
            using var c1 = conn.CreateCommand();
            c1.Transaction = tx;
            c1.CommandText = "UPDATE FavoriteVideoLists SET Name = $new WHERE Name = $old;";
            c1.Parameters.AddWithValue("$old", oldName);
            c1.Parameters.AddWithValue("$new", newName);
            c1.ExecuteNonQuery();

            using var c2 = conn.CreateCommand();
            c2.Transaction = tx;
            c2.CommandText = "UPDATE Favorites SET ListName = $new WHERE Category = 'video' AND ListName = $old;";
            c2.Parameters.AddWithValue("$old", oldName);
            c2.Parameters.AddWithValue("$new", newName);
            c2.ExecuteNonQuery();
            tx.Commit();
        }
    }

    public void ClearVideoList(string listName)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM Favorites WHERE Category = 'video' AND ListName = $list;";
            cmd.Parameters.AddWithValue("$list", listName);
            cmd.ExecuteNonQuery();
        }
    }

    public void DeleteVideoList(string listName)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();
            using var c1 = conn.CreateCommand();
            c1.Transaction = tx;
            c1.CommandText = "DELETE FROM Favorites WHERE Category = 'video' AND ListName = $list;";
            c1.Parameters.AddWithValue("$list", listName);
            c1.ExecuteNonQuery();

            using var c2 = conn.CreateCommand();
            c2.Transaction = tx;
            c2.CommandText = "DELETE FROM FavoriteVideoLists WHERE Name = $list;";
            c2.Parameters.AddWithValue("$list", listName);
            c2.ExecuteNonQuery();
            tx.Commit();
        }
    }

    public void ClearFavoritesByCategory(string category)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM Favorites WHERE Category = $cat;";
            cmd.Parameters.AddWithValue("$cat", category);
            cmd.ExecuteNonQuery();
        }
    }

    public long AddFavorite(FavoriteItem item)
    {
        if (string.IsNullOrWhiteSpace(item.Url)) return 0;
        var cat = string.IsNullOrWhiteSpace(item.Category)
            ? (item.IsChannel ? "channel" : (item.IsPlaylist ? "playlist" : "video"))
            : item.Category.Trim().ToLowerInvariant();
        var listName = string.IsNullOrWhiteSpace(item.ListName) ? "General" : item.ListName.Trim();
        if (cat == "video") CreateVideoList(listName);

        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO Favorites (Title, Author, Url, Source, DurationDisplay, ContentType, IsPlaylist, IsChannel, Category, ListName, AddedAt)
                VALUES ($title, $author, $url, $source, $duration, $contentType, $isPlaylist, $isChannel, $category, $listName, $addedAt)
                ON CONFLICT(Url) DO UPDATE SET
                    Title = excluded.Title,
                    Author = excluded.Author,
                    Source = excluded.Source,
                    DurationDisplay = excluded.DurationDisplay,
                    ContentType = excluded.ContentType,
                    IsPlaylist = excluded.IsPlaylist,
                    IsChannel = excluded.IsChannel,
                    Category = excluded.Category,
                    ListName = excluded.ListName,
                    AddedAt = excluded.AddedAt;
                SELECT Id FROM Favorites WHERE Url = $url;
                """;
            cmd.Parameters.AddWithValue("$title", string.IsNullOrWhiteSpace(item.Title) ? item.Url : item.Title);
            cmd.Parameters.AddWithValue("$author", item.Author ?? string.Empty);
            cmd.Parameters.AddWithValue("$url", item.Url.Trim());
            cmd.Parameters.AddWithValue("$source", string.IsNullOrWhiteSpace(item.Source) ? "YouTube" : item.Source);
            cmd.Parameters.AddWithValue("$duration", string.IsNullOrWhiteSpace(item.DurationDisplay) ? "-" : item.DurationDisplay);
            cmd.Parameters.AddWithValue("$contentType", string.IsNullOrWhiteSpace(item.ContentType) ? "Video" : item.ContentType);
            cmd.Parameters.AddWithValue("$isPlaylist", item.IsPlaylist ? 1 : 0);
            cmd.Parameters.AddWithValue("$isChannel", item.IsChannel ? 1 : 0);
            cmd.Parameters.AddWithValue("$category", cat);
            cmd.Parameters.AddWithValue("$listName", listName);
            cmd.Parameters.AddWithValue("$addedAt", item.AddedAt.ToString("O"));

            var id = (long)(cmd.ExecuteScalar() ?? 0L);
            item.Id = id;
            return id;
        }
    }

    public List<FavoriteItem> GetFavorites(string? filter = null, string? category = null, string? listName = null)
    {
        var list = new List<FavoriteItem>();
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            var conditions = new List<string>();
            using var cmd = conn.CreateCommand();
            if (!string.IsNullOrWhiteSpace(category))
            {
                conditions.Add("Category = $cat");
                cmd.Parameters.AddWithValue("$cat", category.Trim().ToLowerInvariant());
            }
            if (!string.IsNullOrWhiteSpace(listName))
            {
                conditions.Add("ListName = $list");
                cmd.Parameters.AddWithValue("$list", listName.Trim());
            }
            if (!string.IsNullOrWhiteSpace(filter))
            {
                conditions.Add("(Title LIKE $q OR Author LIKE $q OR Source LIKE $q OR Url LIKE $q)");
                cmd.Parameters.AddWithValue("$q", $"%{filter.Trim()}%");
            }

            var where = conditions.Count > 0 ? "WHERE " + string.Join(" AND ", conditions) : string.Empty;
            cmd.CommandText = $"""
                SELECT Id, Title, Author, Url, Source, DurationDisplay, ContentType, IsPlaylist, IsChannel, Category, ListName, AddedAt
                FROM Favorites
                {where}
                ORDER BY Id DESC
                LIMIT 1000;
                """;

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                DateTime.TryParse(reader.GetString(11), out var dt);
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
                    IsChannel = reader.GetInt32(8) != 0,
                    Category = reader.GetString(9),
                    ListName = reader.GetString(10),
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
            cmd.CommandText = "DELETE FROM Favorites; DELETE FROM FavoriteVideoLists; INSERT OR IGNORE INTO FavoriteVideoLists (Name, CreatedAt) VALUES ('General', $now);";
            cmd.Parameters.AddWithValue("$now", DateTime.Now.ToString("O"));
            cmd.ExecuteNonQuery();
        }
    }

    // ---- Backup & Restore (TCA-style DB backup without data loss) ----
    public void ExportBackup(string filePath)
    {
        var backup = new
        {
            schemaVersion = 1,
            exportedAtUtc = DateTime.UtcNow.ToString("O"),
            videoLists = GetVideoLists(),
            favorites = GetFavorites(),
            history = GetHistory()
        };
        var json = JsonSerializer.Serialize(backup, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(filePath, json);
    }

    public (int FavoritesImported, int HistoryImported) ImportBackup(string filePath)
    {
        var json = File.ReadAllText(filePath);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        int favCount = 0, histCount = 0;

        if (root.TryGetProperty("videoLists", out var vls) && vls.ValueKind == JsonValueKind.Array)
        {
            foreach (var vl in vls.EnumerateArray())
            {
                var name = vl.GetString();
                if (!string.IsNullOrWhiteSpace(name)) CreateVideoList(name);
            }
        }

        if (root.TryGetProperty("favorites", out var favs) && favs.ValueKind == JsonValueKind.Array)
        {
            foreach (var f in favs.EnumerateArray())
            {
                var url = f.TryGetProperty("Url", out var u) ? u.GetString() ?? "" : "";
                if (string.IsNullOrWhiteSpace(url)) continue;
                AddFavorite(new FavoriteItem
                {
                    Title = f.TryGetProperty("Title", out var t) ? t.GetString() ?? url : url,
                    Author = f.TryGetProperty("Author", out var a) ? a.GetString() ?? "" : "",
                    Url = url,
                    Source = f.TryGetProperty("Source", out var s) ? s.GetString() ?? "YouTube" : "YouTube",
                    DurationDisplay = f.TryGetProperty("DurationDisplay", out var d) ? d.GetString() ?? "-" : "-",
                    ContentType = f.TryGetProperty("ContentType", out var ct) ? ct.GetString() ?? "Video" : "Video",
                    IsPlaylist = f.TryGetProperty("IsPlaylist", out var ip) && ip.GetBoolean(),
                    IsChannel = f.TryGetProperty("IsChannel", out var ic) && ic.GetBoolean(),
                    Category = f.TryGetProperty("Category", out var cat) ? cat.GetString() ?? "video" : "video",
                    ListName = f.TryGetProperty("ListName", out var ln) ? ln.GetString() ?? "General" : "General",
                    AddedAt = DateTime.Now
                });
                favCount++;
            }
        }

        if (root.TryGetProperty("history", out var hists) && hists.ValueKind == JsonValueKind.Array)
        {
            foreach (var h in hists.EnumerateArray())
            {
                var url = h.TryGetProperty("Url", out var u) ? u.GetString() ?? "" : "";
                if (string.IsNullOrWhiteSpace(url)) continue;
                AddHistoryItem(new HistoryItem
                {
                    Title = h.TryGetProperty("Title", out var t) ? t.GetString() ?? url : url,
                    Author = h.TryGetProperty("Author", out var a) ? a.GetString() ?? "" : "",
                    Url = url,
                    Source = h.TryGetProperty("Source", out var s) ? s.GetString() ?? "YouTube" : "YouTube",
                    MediaKind = h.TryGetProperty("MediaKind", out var mk) ? mk.GetString() ?? "Audio" : "Audio",
                    Format = h.TryGetProperty("Format", out var fmt) ? fmt.GetString() ?? "mp3" : "mp3",
                    Quality = h.TryGetProperty("Quality", out var q) ? q.GetString() ?? "192K" : "192K",
                    FileSize = h.TryGetProperty("FileSize", out var fs) ? fs.GetString() ?? "-" : "-",
                    OutputPath = h.TryGetProperty("OutputPath", out var op) ? op.GetString() ?? "" : "",
                    Status = h.TryGetProperty("Status", out var st) ? st.GetString() ?? "Completed" : "Completed",
                    DownloadedAt = DateTime.Now
                });
                histCount++;
            }
        }

        return (favCount, histCount);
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
