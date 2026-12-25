using DareMediaDownloader.Models;
using DareMediaDownloader.Services;
using System.IO;
using Xunit;

namespace DareMediaDownloader.Tests;

public class CoreTests
{
    [Fact]
    public void DatabaseService_SavesAndLoadsSettingsHistoryAndStatsCache()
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
                Language = "en",
                AutoCheckUpdates = true,
                SaveDownloadHistory = true,
                CookiesFilePath = @"C:\cookies.txt"
            };

            db.SaveSettings(settings);
            var loaded = db.LoadSettings(@"C:\Default");

            Assert.Equal(@"C:\Test Downloads With Spaces", loaded.DownloadFolder);
            Assert.Equal("FLAC", loaded.DefaultAudioFormat);
            Assert.Equal("320", loaded.DefaultAudioQuality);
            Assert.Equal("mkv", loaded.DefaultVideoFormat);
            Assert.Equal("2160p", loaded.DefaultVideoResolution);
            Assert.Equal(4, loaded.MaxConcurrentDownloads);
            Assert.Equal("en", loaded.Language);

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
        Assert.Contains("--audio-format", args);
        Assert.Contains(format, args);
        Assert.Contains("--audio-quality", args);
        Assert.Contains("--no-playlist", args);
        Assert.Contains("--continue", args);
        Assert.Contains("--embed-metadata", args);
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
        Assert.Contains("--yes-playlist", args);
        Assert.Contains(args, a => a.Contains($"height<={expectedHeight}"));
    }

    [Fact]
    public void YtDlpService_ParsesProgressAndDestinationLines()
    {
        var item = new DownloadItem { Title = "Test" };

        YtDlpService.ParseProgressLine(@"[download] Destination: C:\Downloads\Zdravko Colic.webm", item);
        Assert.Equal(@"C:\Downloads\Zdravko Colic.webm", item.OutputPath);

        YtDlpService.ParseProgressLine("[download]  67.4% of ~14.50MiB at 2.45MiB/s ETA 00:03", item);
        Assert.Equal(67.4, item.ProgressPercent, 1);
        Assert.Equal("14.50MiB", item.FileSize);
        Assert.Equal("2.45MiB/s", item.Speed);
        Assert.Equal("00:03", item.Eta);
        Assert.Equal(DownloadStatus.Downloading, item.Status);

        YtDlpService.ParseProgressLine(@"[ExtractAudio] Destination: C:\Downloads\Zdravko Colic.mp3", item);
        Assert.Equal(@"C:\Downloads\Zdravko Colic.mp3", item.OutputPath);
        Assert.Equal(DownloadStatus.Converting, item.Status);

        YtDlpService.ParseProgressLine(@"[Merger] Merging formats into ""C:\Downloads\Koncert.mp4""", item);
        Assert.Equal(@"C:\Downloads\Koncert.mp4", item.OutputPath);
        Assert.Equal(DownloadStatus.Converting, item.Status);
    }

    [Fact]
    public void UpdateCheckService_ParsesGitHubReleaseAndBuildsSafePortableScript()
    {
        var sampleJson = """
            {
              "tag_name": "v3.1.0.0",
              "html_url": "https://github.com/daretadija-code/Dare-Media-Downloader/releases/tag/v3.1.0.0",
              "body": "Nova verzija sa unapređenjima.",
              "published_at": "2026-12-26T10:00:00Z",
              "assets": [
                {
                  "name": "Dare Media Downloader.exe",
                  "browser_download_url": "https://example.com/Dare%20Media%20Downloader.exe"
                },
                {
                  "name": "Dare-Media-Downloader-V3.1.0.0-Portable-x64.zip",
                  "browser_download_url": "https://example.com/Dare-Media-Downloader-V3.1.0.0-Portable-x64.zip"
                }
              ]
            }
            """;

        var info = UpdateCheckService.ParseGitHubReleaseJson(sampleJson, "3.0.3.1");
        Assert.True(info.IsUpdateAvailable);
        Assert.Equal("3.1.0.0", info.LatestVersion);
        Assert.True(info.CanAutoUpdate);
        Assert.EndsWith(".zip", info.PreferredFileName);

        var script = UpdateCheckService.BuildPortableUpdaterScript(
            12345,
            @"C:\Temp\update.zip",
            @"C:\My Folder With Spaces\Dare Media Downloader",
            "Dare Media Downloader.exe",
            @"C:\Temp\stage",
            isZip: true);

        Assert.Contains("if ($_.Name -ieq 'data') { return }", script);
        Assert.Contains("C:\\My Folder With Spaces\\Dare Media Downloader", script);
    }

    [Fact]
    public void GitHubStatsService_ParsesRealReleaseDownloadCounts()
    {
        var sampleJson = """
            [
              {
                "tag_name": "v3.0.3.1",
                "name": "Dare Media Downloader V3.0.3.1",
                "draft": false,
                "published_at": "2026-12-25T13:00:00Z",
                "assets": [
                  { "name": "Dare Media Downloader.exe", "download_count": 15, "size": 150000000 },
                  { "name": "Dare-Media-Downloader-V3.0.3.1-Portable-x64.zip", "download_count": 42, "size": 270000000 }
                ]
              }
            ]
            """;

        var stats = GitHubStatsService.ParseReleasesJson(sampleJson);
        Assert.Equal(15, stats.ExeDownloads);
        Assert.Equal(42, stats.PortableZipDownloads);
        Assert.Equal(57, stats.TotalDownloads);
        Assert.Equal("v3.0.3.1", stats.LatestReleaseTag);
        Assert.Equal(2, stats.Assets.Count);
    }

    [Fact]
    public void LocalizationService_SwitchesBetweenSerbianAndEnglish()
    {
        var loc = new LocalizationService();
        Assert.Equal("1. Početna", loc["TabHome"]);

        loc.CurrentLanguage = "en";
        Assert.Equal("1. Home", loc["TabHome"]);
        Assert.Equal("Statistics", loc["TabStats"]);
    }

    [Fact]
    public void PortablePathService_HandlesSpacesAndFindsBundledTools()
    {
        var paths = new PortablePathService();
        Assert.True(File.Exists(paths.ResolveYtDlpPath()), $"Expected yt-dlp.exe at {paths.ResolveYtDlpPath()}");
        Assert.True(File.Exists(paths.ResolveFfmpegPath()), $"Expected ffmpeg.exe at {paths.ResolveFfmpegPath()}");
        Assert.Contains("Dare Media Downloader", paths.BaseDirectory);
    }
}
