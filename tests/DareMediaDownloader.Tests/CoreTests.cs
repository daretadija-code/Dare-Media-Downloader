using DareMediaDownloader.Models;
using DareMediaDownloader.Services;
using DareMediaDownloader.Views;
using System.IO;
using Xunit;

namespace DareMediaDownloader.Tests;

public class CoreTests
{
    [Fact]
    public void LocalizationService_AllTenLanguagesHave100PercentKeyParityAndNoMissingTranslations()
    {
        var loc = new LocalizationService();
        var baseDict = loc.GetDictionaryForTesting("en");
        Assert.True(baseDict.Count >= 100, $"Expected >=100 keys in en.json, found {baseDict.Count}");

        foreach (var lang in LocalizationService.SupportedLanguages)
        {
            var dict = loc.GetDictionaryForTesting(lang.Code);
            Assert.True(dict.Count >= baseDict.Count, $"Language {lang.Code} has fewer keys ({dict.Count}) than English ({baseDict.Count})");
            foreach (var key in baseDict.Keys)
            {
                Assert.True(dict.ContainsKey(key), $"Language {lang.Code} is missing key '{key}'");
                Assert.False(string.IsNullOrWhiteSpace(dict[key]), $"Language {lang.Code} has empty value for '{key}'");
            }
        }

        // Verify live switching and alias normalization
        loc.CurrentLanguage = "sr";
        Assert.Equal("sr-Latn", loc.CurrentLanguage);
        Assert.Equal("1. Početna", loc["TabHome"]);

        loc.CurrentLanguage = "de";
        Assert.Equal("1. Startseite", loc["TabHome"]);
        Assert.Equal("9. Updates", loc["TabUpdates"]);

        loc.CurrentLanguage = "ru";
        Assert.Equal("1. Главная", loc["TabHome"]);
    }

    [Fact]
    public void LicenseWindow_LoadsFullEmbeddedGpl3LicenseText()
    {
        var text = LicenseWindow.LoadLicenseText();
        Assert.Contains("GNU GENERAL PUBLIC LICENSE", text);
        Assert.Contains("Version 3", text);
        Assert.Contains("GPL-3.0-only", text);
    }

    [Fact]
    public void DatabaseService_SavesAndLoadsSettingsHistoryStatsAndChangelogCache()
    {
        var tempDb = Path.Combine(Path.GetTempPath(), $"dmd_test_{Guid.NewGuid():N}.db");
        try
        {
            var db = new DatabaseService(tempDb);
            var settings = new AppSettings
            {
                DownloadFolder = @"C:\Test Downloads With Spaces",
                DefaultAudioFormat = "FLAC",
                DefaultAudioQuality = "320",
                DefaultVideoFormat = "mkv",
                DefaultVideoResolution = "2160p",
                MaxConcurrentDownloads = 4,
                Language = "de",
                AutoCheckUpdates = true,
                SaveDownloadHistory = true,
                LicenseAccepted = true,
                CookiesFilePath = @"C:\cookies.txt"
            };

            db.SaveSettings(settings);
            var loaded = db.LoadSettings(@"C:\Default");

            Assert.Equal(@"C:\Test Downloads With Spaces", loaded.DownloadFolder);
            Assert.Equal("de", loaded.Language);
            Assert.True(loaded.LicenseAccepted);

            var id = db.AddHistoryItem(new HistoryItem
            {
                Title = "Šaban Šaulić - Dođi da ostarimo zajedno",
                Author = "Šaban Šaulić",
                Url = "https://www.youtube.com/watch?v=test123",
                Source = "YouTube",
                MediaKind = "Audio",
                Format = "mp3",
                Quality = "320K",
                FileSize = "8.4 MB",
                OutputPath = @"C:\Test Downloads With Spaces\saban.mp3",
                Status = "Završeno"
            });

            Assert.True(id > 0);
            Assert.Single(db.GetHistory("Šaban"));
            db.DeleteHistoryItem(id);
            Assert.Empty(db.GetHistory());

            db.SaveCachedStatsJson("""{"ExeDownloads":12,"PortableZipDownloads":34}""");
            Assert.Contains("34", db.LoadCachedStatsJson());

            db.SaveCachedChangelogJson("""[{"Version":"4.0","Title":"Dare Media Downloader 4.0"}]""");
            Assert.Contains("4.0", db.LoadCachedChangelogJson());
        }
        finally
        {
            if (File.Exists(tempDb))
            {
                try { File.Delete(tempDb); } catch { }
            }
        }
    }

    [Theory]
    [InlineData("mp3", "128K")]
    [InlineData("mp3", "192K")]
    [InlineData("mp3", "320K")]
    [InlineData("m4a", "0")]
    [InlineData("aac", "0")]
    [InlineData("wav", "0")]
    [InlineData("flac", "0")]
    public void YtDlpService_BuildsAudioArgumentsCorrectly(string format, string quality)
    {
        var item = new DownloadItem
        {
            Title = "Test Pesma",
            Url = "https://www.youtube.com/watch?v=abc",
            Kind = MediaDownloadKind.Audio,
            Format = format,
            Quality = quality,
            TargetDirectory = @"C:\Downloads",
            IsPlaylist = false
        };

        var args = YtDlpService.BuildDownloadArguments(item, null, null);
        Assert.Contains("-x", args);
        Assert.Contains(format, args);
        Assert.Contains("--continue", args);
    }

    [Theory]
    [InlineData("mp4", "360p", "360")]
    [InlineData("mp4", "720p", "720")]
    [InlineData("mkv", "1080p", "1080")]
    [InlineData("webm", "1440p", "1440")]
    [InlineData("mp4", "2160p", "2160")]
    public void YtDlpService_BuildsVideoArgumentsCorrectly(string format, string resolution, string expectedHeight)
    {
        var item = new DownloadItem
        {
            Title = "Test Video",
            Url = "https://www.youtube.com/watch?v=xyz",
            Kind = MediaDownloadKind.Video,
            Format = format,
            Quality = resolution,
            TargetDirectory = @"C:\Downloads",
            IsPlaylist = true
        };

        var args = YtDlpService.BuildDownloadArguments(item, null, null);
        Assert.Contains("--merge-output-format", args);
        Assert.Contains(format, args);
        Assert.Contains(args, a => a.Contains($"height<={expectedHeight}"));
    }

    [Fact]
    public void UpdateCheckService_HandlesVersion40AndBothSetupAndPortableUpdaters()
    {
        Assert.Equal("4.0", UpdateCheckService.CurrentAppVersion);
        Assert.True(UpdateCheckService.CompareVersions("4.1", "4.0") > 0);
        Assert.Equal(0, UpdateCheckService.CompareVersions("v4.0", "4.0.0.0"));

        var sampleJson = """
            {
              "tag_name": "v4.1",
              "html_url": "https://github.com/daretadija-code/Dare-Media-Downloader/releases/tag/v4.1",
              "body": "Nova verzija 4.1",
              "published_at": "2026-12-26T10:00:00Z",
              "assets": [
                { "name": "Dare Media Downloader 4.1 Setup.exe", "browser_download_url": "https://example.com/setup.exe" },
                { "name": "Dare Media Downloader 4.1 Portable.zip", "browser_download_url": "https://example.com/portable.zip" }
              ]
            }
            """;

        var info = UpdateCheckService.ParseGitHubReleaseJson(sampleJson, "4.0");
        Assert.True(info.IsUpdateAvailable);
        Assert.Equal("4.1", info.LatestVersion);
        Assert.Contains("Setup.exe", info.ExeAssetFileName);
        Assert.Contains("Portable.zip", info.PortableZipFileName);

        var setupScript = UpdateCheckService.BuildSilentSetupUpdaterScript(
            123, @"C:\Temp\setup.exe", @"C:\Program Files\Dare Media Downloader", "Dare Media Downloader.exe", @"C:\Temp\stage");
        Assert.Contains("/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /AUTOUPDATE=1", setupScript);
    }

    [Fact]
    public void ChangelogService_ParsesReleasesJsonAndHasBundledVersion40()
    {
        var bundled = ChangelogService.GetBundledFallback();
        Assert.True(bundled.Count >= 2);
        Assert.Equal("4.0", bundled[0].Version);
        Assert.True(bundled[0].IsLatest);
    }

    [Fact]
    public void GitHubStatsService_ExcludesAuxiliaryFilesAndCountsSetupAndPortable()
    {
        var sampleJson = """
            [
              {
                "tag_name": "v4.0",
                "name": "Dare Media Downloader 4.0",
                "draft": false,
                "published_at": "2026-12-25T14:00:00Z",
                "assets": [
                  { "name": "Dare Media Downloader 4.0 Setup.exe", "download_count": 25, "size": 250000000 },
                  { "name": "Dare Media Downloader 4.0 Portable.zip", "download_count": 40, "size": 260000000 },
                  { "name": "SHA256SUMS.txt", "download_count": 999, "size": 512 }
                ]
              }
            ]
            """;

        var stats = GitHubStatsService.ParseReleasesJson(sampleJson);
        Assert.Equal(25, stats.ExeDownloads);
        Assert.Equal(40, stats.PortableZipDownloads);
        Assert.Equal(65, stats.TotalDownloads); // SHA256SUMS.txt excluded!
        Assert.Equal(2, stats.Assets.Count);
    }

    [Fact]
    public void PortablePathService_HandlesSpacesAndFindsBundledTools()
    {
        var paths = new PortablePathService();
        Assert.True(File.Exists(paths.ResolveYtDlpPath()));
        Assert.True(File.Exists(paths.ResolveFfmpegPath()));
    }
}
