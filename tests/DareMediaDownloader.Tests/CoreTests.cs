using DareMediaDownloader.Models;
using DareMediaDownloader.Services;
using DareMediaDownloader.ViewModels;
using DareMediaDownloader.Views;
using System.IO;
using Xunit;

namespace DareMediaDownloader.Tests;

public class CoreTests
{
    [Fact]
    public void LocalizationService_AllTwentyLanguagesHave100PercentKeyParityAndEnglishIsDefault()
    {
        var loc = new LocalizationService();
        Assert.Equal("en", loc.CurrentLanguage);
        Assert.Equal("en", new AppSettings().Language);
        Assert.Equal(20, LocalizationService.SupportedLanguages.Count);
        Assert.Equal("en", LocalizationService.SupportedLanguages[0].Code);

        var baseDict = loc.GetDictionaryForTesting("en");
        Assert.True(baseDict.Count >= 240, $"Expected >=240 keys in en.json, found {baseDict.Count}");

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

        // Verify live switching and alias normalization across existing and new languages
        loc.CurrentLanguage = "sr";
        Assert.Equal("sr-Latn", loc.CurrentLanguage);
        Assert.Equal("1. Početna", loc["TabHome"]);
        Assert.Equal("7. Plejer", loc["TabPlayer"]);
        Assert.Equal("8. Omiljeni", loc["TabFavorites"]);

        loc.CurrentLanguage = "de";
        Assert.Equal("1. Startseite", loc["TabHome"]);

        loc.CurrentLanguage = "pt";
        Assert.Equal("1. Início", loc["TabHome"]);

        loc.CurrentLanguage = "pl";
        Assert.Equal("1. Start", loc["TabHome"]);

        loc.CurrentLanguage = "tr";
        Assert.Equal("1. Ana Sayfa", loc["TabHome"]);

        loc.CurrentLanguage = "hu";
        Assert.Equal("1. Kezdőlap", loc["TabHome"]);

        loc.CurrentLanguage = "el";
        Assert.Equal("1. Αρχική", loc["TabHome"]);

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
    public void AppSettings_DefaultPlayerVolumeIs50PercentAndPersistsInDatabase()
    {
        Assert.Equal(50, AppSettings.DefaultPlayerVolume);
        Assert.Equal(50, new AppSettings().PlayerVolume);

        var tempDb = Path.Combine(Path.GetTempPath(), $"dmd_vol_{Guid.NewGuid():N}.db");
        try
        {
            var db = new DatabaseService(tempDb);

            // Fresh database must default to 50% (never 75% or 100%)
            var initial = db.LoadSettings(@"C:\Default");
            Assert.Equal(50, initial.PlayerVolume);
            Assert.True(initial.AutoUpdateYouTubeComponents);

            // User changes volume -> persisted across restarts
            initial.PlayerVolume = 35;
            initial.AutoUpdateYouTubeComponents = false;
            db.SaveSettings(initial);

            var reloaded = db.LoadSettings(@"C:\Default");
            Assert.Equal(35, reloaded.PlayerVolume);
            Assert.False(reloaded.AutoUpdateYouTubeComponents);

            // Out-of-bounds values are safely clamped
            reloaded.PlayerVolume = 250;
            db.SaveSettings(reloaded);
            Assert.Equal(100, db.LoadSettings(@"C:\Default").PlayerVolume);
        }
        finally
        {
            if (File.Exists(tempDb))
            {
                try { File.Delete(tempDb); } catch { }
            }
        }
    }

    [Fact]
    public void DatabaseService_FavoritesCrudAndFiltering()
    {
        var tempDb = Path.Combine(Path.GetTempPath(), $"dmd_fav_{Guid.NewGuid():N}.db");
        try
        {
            var db = new DatabaseService(tempDb);
            var id1 = db.AddFavorite(new FavoriteItem
            {
                Title = "Toma Zdravković - Kafana je moja sudbina",
                Author = "Toma Zdravković",
                Url = "https://www.youtube.com/watch?v=fav001",
                Source = "YouTube",
                DurationDisplay = "4:12",
                ContentType = "Video / Audio"
            });

            Assert.True(id1 > 0);
            Assert.True(db.IsFavorite("https://www.youtube.com/watch?v=fav001"));
            Assert.Single(db.GetFavorites());
            Assert.Single(db.GetFavorites("Toma"));
            Assert.Empty(db.GetFavorites("Nepostojece"));

            // Upsert same URL updates rather than duplicating
            db.AddFavorite(new FavoriteItem
            {
                Title = "Toma Zdravković - Kafana je moja sudbina (HD)",
                Author = "Toma Zdravković",
                Url = "https://www.youtube.com/watch?v=fav001",
                Source = "YouTube"
            });
            var all = db.GetFavorites();
            Assert.Single(all);
            Assert.Contains("(HD)", all[0].Title);

            db.DeleteFavorite(all[0].Id);
            Assert.Empty(db.GetFavorites());
            Assert.False(db.IsFavorite("https://www.youtube.com/watch?v=fav001"));
        }
        finally
        {
            if (File.Exists(tempDb))
            {
                try { File.Delete(tempDb); } catch { }
            }
        }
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
                AutoUpdateYouTubeComponents = true,
                SaveDownloadHistory = true,
                LicenseAccepted = true,
                CookiesFilePath = @"C:\cookies.txt",
                PlayerVolume = 50
            };

            db.SaveSettings(settings);
            var loaded = db.LoadSettings(@"C:\Default");

            Assert.Equal(@"C:\Test Downloads With Spaces", loaded.DownloadFolder);
            Assert.Equal("de", loaded.Language);
            Assert.True(loaded.LicenseAccepted);
            Assert.Equal(50, loaded.PlayerVolume);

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

            db.SaveCachedChangelogJson("""[{"Version":"4.1","Title":"Dare Media Downloader 4.1"}]""");
            Assert.Contains("4.1", db.LoadCachedChangelogJson());
        }
        finally
        {
            if (File.Exists(tempDb))
            {
                try { File.Delete(tempDb); } catch { }
            }
        }
    }

    [Fact]
    public void YouTubeComponentUpdaterService_DetectsOutdatedErrorsComparesVersionsAndReplacesSafely()
    {
        // Outdated component error detection
        Assert.True(YouTubeComponentUpdaterService.IsOutdatedYouTubeComponentError("ERROR: HTTP Error 403: Forbidden"));
        Assert.True(YouTubeComponentUpdaterService.IsOutdatedYouTubeComponentError("WARNING: nsig extraction failed: Some formats may be missing"));
        Assert.True(YouTubeComponentUpdaterService.IsOutdatedYouTubeComponentError("ERROR: Unable to extract uploader id"));
        Assert.True(YouTubeComponentUpdaterService.IsOutdatedYouTubeComponentError("ERROR: Sign in to confirm you're not a bot"));
        Assert.False(YouTubeComponentUpdaterService.IsOutdatedYouTubeComponentError("ERROR: Private video. Sign in if you've been granted access", "https://www.youtube.com/watch?v=123"));
        Assert.False(YouTubeComponentUpdaterService.IsOutdatedYouTubeComponentError(""));

        // yt-dlp version comparison
        Assert.True(YouTubeComponentUpdaterService.CompareYtDlpVersions("2026.03.17", "2026.01.10") > 0);
        Assert.Equal(0, YouTubeComponentUpdaterService.CompareYtDlpVersions("2026.03.17", "2026.03.17"));
        Assert.True(YouTubeComponentUpdaterService.CompareYtDlpVersions("2025.12.01", "2026.01.10") < 0);

        // SHA-256 parsing
        var shaSample = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa  yt-dlp.exe\n" +
                        "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb  yt-dlp_linux";
        Assert.Equal("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            YouTubeComponentUpdaterService.ParseSha256ForAsset(shaSample, "yt-dlp.exe"));

        // Safe atomic replace + backup
        var tempDir = Path.Combine(Path.GetTempPath(), $"dmd_swap_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var target = Path.Combine(tempDir, "yt-dlp.exe");
            var staging = Path.Combine(tempDir, "yt-dlp.exe.new");
            var backup = Path.Combine(tempDir, "yt-dlp.exe.bak");
            File.WriteAllText(target, "old-binary");
            File.WriteAllText(staging, "new-binary");

            YouTubeComponentUpdaterService.SafeReplaceWithRollback(staging, target, backup);

            Assert.Equal("new-binary", File.ReadAllText(target));
            Assert.Equal("old-binary", File.ReadAllText(backup));
            Assert.False(File.Exists(staging));
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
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
    public void UpdateCheckService_HandlesVersion50AndBothSetupAndPortableUpdaters()
    {
        Assert.Equal("5.0", UpdateCheckService.CurrentAppVersion);
        Assert.True(UpdateCheckService.CompareVersions("5.1", "5.0") > 0);
        Assert.Equal(0, UpdateCheckService.CompareVersions("v5.0", "5.0.0.0"));

        var sampleJson = """
            {
              "tag_name": "v5.1",
              "html_url": "https://github.com/daretadija-code/Dare-Media-Downloader/releases/tag/v5.1",
              "body": "New version 5.1",
              "published_at": "2026-12-28T10:00:00Z",
              "assets": [
                { "name": "Dare Media Downloader 5.1 Setup.exe", "browser_download_url": "https://example.com/setup.exe" },
                { "name": "Dare Media Downloader 5.1 Portable.zip", "browser_download_url": "https://example.com/portable.zip" }
              ]
            }
            """;

        var info = UpdateCheckService.ParseGitHubReleaseJson(sampleJson, "5.0");
        Assert.True(info.IsUpdateAvailable);
        Assert.Equal("5.1", info.LatestVersion);
        Assert.Contains("Setup.exe", info.ExeAssetFileName);
        Assert.Contains("Portable.zip", info.PortableZipFileName);

        var setupScript = UpdateCheckService.BuildSilentSetupUpdaterScript(
            123, @"C:\Temp\setup.exe", @"C:\Program Files\Dare Media Downloader", "Dare Media Downloader.exe", @"C:\Temp\stage");
        Assert.Contains("/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /AUTOUPDATE=1", setupScript);
    }

    [Fact]
    public void ChangelogService_ParsesReleasesJsonAndHasBundledVersion50AndSanitizesWhatsNew()
    {
        var bundled = ChangelogService.GetBundledFallback();
        Assert.True(bundled.Count >= 9);
        Assert.Equal("5.0", bundled[0].Version);
        Assert.True(bundled[0].IsLatest);

        var complete = DareMediaDownloader.Views.OptionsWindow.BuildCompleteChangelogText(bundled);
        Assert.Contains("Dare Media Downloader 5.0", complete);
        Assert.Contains("Dare Media Downloader 4.6", complete);

        // Verify What's New sanitizer strips author bio, privacy policy, download links, and SHA-256
        var dirtyBody = """
            # Dare Media Downloader 5.0

            **Autor:** Darko Tadić (`dare.tadija@gmail.com` | https://t.me/Dare988)

            ## Preuzimanje / Download
            - [Setup EXE](https://github.com/daretadija-code/Dare-Media-Downloader/releases/download/v5.0/setup.exe)

            ## Šta je novo u verziji 5.0
            - Automatsko prepoznavanje izvora prema URL adresi.
            - Pregled sadržaja pre preuzimanja.

            ## Politika privatnosti
            Aplikacija ne prikuplja lične podatke.

            ## SHA-256 kontrolni zbir
            ```text
            e1d6ba23317e621e0a8268a459a0e763a641bc0d85abcdef0123456789abcdef  setup.exe
            ```
            """;

        var clean = ChangelogService.SanitizeReleaseNotesBody(dirtyBody);
        Assert.Contains("Automatsko prepoznavanje izvora", clean);
        Assert.Contains("Pregled sadržaja pre preuzimanja", clean);
        Assert.DoesNotContain("Darko Tadić", clean);
        Assert.DoesNotContain("dare.tadija@gmail.com", clean);
        Assert.DoesNotContain("releases/download", clean);
        Assert.DoesNotContain("Politika privatnosti", clean);
        Assert.DoesNotContain("e1d6ba23317e621e", clean);
    }

    [Fact]
    public void MediaSourceDetector_PreservesYouTubeRoutesMultiSiteAndFlagsDrmHonestly()
    {
        // Existing YouTube engine strictly preserved
        var yt = MediaSourceDetector.Detect("https://www.youtube.com/watch?v=dQw4w9WgXcQ");
        Assert.Equal(DownloadEngineType.YouTubeExisting, yt.Engine);
        Assert.Equal("YouTube", yt.PlatformName);
        Assert.True(yt.IsSupported);

        var ytShort = MediaSourceDetector.Detect("https://www.youtube.com/shorts/abc12345678");
        Assert.Equal(DownloadEngineType.YouTubeExisting, ytShort.Engine);
        Assert.Equal(UrlContentType.YouTubeShort, ytShort.LegacyUrlType);

        // Multi-site platforms route to dedicated YtDlpMultiSite engine
        Assert.Equal("SoundCloud", MediaSourceDetector.Detect("https://soundcloud.com/artist/track").PlatformName);
        Assert.Equal(DownloadEngineType.YtDlpMultiSite, MediaSourceDetector.Detect("https://www.tiktok.com/@user/video/123").Engine);
        Assert.Equal("Instagram", MediaSourceDetector.Detect("https://www.instagram.com/reel/abc123/").PlatformName);
        Assert.Equal("Facebook", MediaSourceDetector.Detect("https://fb.watch/abc123/").PlatformName);
        Assert.Equal("X (Twitter)", MediaSourceDetector.Detect("https://x.com/user/status/123").PlatformName);
        Assert.Equal("Vimeo", MediaSourceDetector.Detect("https://vimeo.com/123456789").PlatformName);
        Assert.Equal("Twitch", MediaSourceDetector.Detect("https://clips.twitch.tv/FunClip").PlatformName);
        Assert.Equal("Reddit", MediaSourceDetector.Detect("https://www.reddit.com/r/videos/comments/abc/test/").PlatformName);
        Assert.Equal("Bandcamp", MediaSourceDetector.Detect("https://artist.bandcamp.com/album/demo").PlatformName);

        // Dedicated non-yt-dlp engines
        Assert.Equal(DownloadEngineType.DirectMediaHttp, MediaSourceDetector.Detect("https://example.com/audio/episode01.mp3").Engine);
        Assert.Equal(DownloadEngineType.DirectMediaHttp, MediaSourceDetector.Detect("https://example.com/video/clip.mp4").Engine);
        Assert.Equal(DownloadEngineType.HlsDashStream, MediaSourceDetector.Detect("https://cdn.example.com/live/master.m3u8").Engine);
        Assert.Equal(DownloadEngineType.HlsDashStream, MediaSourceDetector.Detect("https://cdn.example.com/vod/manifest.mpd").Engine);
        Assert.Equal(DownloadEngineType.PodcastRssFeed, MediaSourceDetector.Detect("https://feeds.example.com/podcast.rss").Engine);

        // Honest DRM blocking
        var netflix = MediaSourceDetector.Detect("https://www.netflix.com/watch/12345");
        Assert.Equal(DownloadEngineType.UnsupportedDrm, netflix.Engine);
        Assert.False(netflix.IsSupported);
        Assert.Contains("DRM", netflix.Note);

        var spotify = MediaSourceDetector.Detect("https://open.spotify.com/track/4cOdK2wGLETKBW3PvgPWqT");
        Assert.Equal(DownloadEngineType.UnsupportedDrm, spotify.Engine);
        Assert.False(spotify.IsSupported);
    }

    [Fact]
    public void MultiSourceDownloadService_ParsesPodcastRssXmlCorrectly()
    {
        var xml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <rss version="2.0" xmlns:itunes="http://www.itunes.com/dtds/podcast-1.0.dtd">
              <channel>
                <title>Tech Accessibility Podcast</title>
                <itunes:author>Dare Audio</itunes:author>
                <description><![CDATA[<p>Accessible tech weekly show.</p>]]></description>
                <item>
                  <title>Episode 1: Screen Readers</title>
                  <guid>ep-1</guid>
                  <itunes:duration>1805</itunes:duration>
                  <enclosure url="https://cdn.example.com/ep1.mp3" length="15728640" type="audio/mpeg" />
                </item>
                <item>
                  <title>Episode 2: Multi-Source Media</title>
                  <guid>ep-2</guid>
                  <itunes:duration>42:10</itunes:duration>
                  <enclosure url="https://cdn.example.com/ep2.mp3" length="20971520" type="audio/mpeg" />
                </item>
              </channel>
            </rss>
            """;

        var detected = MediaSourceDetector.Detect("https://feeds.example.com/tech.rss");
        var preview = MultiSourceDownloadService.ParsePodcastRssXml(xml, detected);

        Assert.Equal("Tech Accessibility Podcast", preview.Title);
        Assert.Equal("Dare Audio", preview.Author);
        Assert.True(preview.IsCollection);
        Assert.Equal(2, preview.ItemCount);
        Assert.Equal("Episode 1: Screen Readers", preview.Items[0].Title);
        Assert.Equal("https://cdn.example.com/ep1.mp3", preview.Items[0].Url);
        Assert.Equal("30:05", preview.Items[0].DurationDisplay);
        Assert.Equal("15 MB", preview.Items[0].FileSizeEstimate);
        Assert.Equal("42:10", preview.Items[1].DurationDisplay);
    }

    [Fact]
    public void YtDlpService_KeepsYouTubeArgsAndAppliesSeparateMultiSiteArgs()
    {
        var ytItem = new DownloadItem
        {
            Title = "YT Song",
            Url = "https://www.youtube.com/watch?v=dQw4w9WgXcQ",
            Kind = MediaDownloadKind.Audio,
            Format = "mp3",
            Quality = "192K",
            TargetDirectory = @"C:\Downloads"
        };
        var ytArgs = YtDlpService.BuildDownloadArguments(ytItem, null, null);
        Assert.Contains("youtube:player_client=android_vr,tv,web_embedded", ytArgs);

        var vimeoDet = MediaSourceDetector.Detect("https://vimeo.com/123456789");
        var vimeoItem = new DownloadItem
        {
            Title = "Vimeo Clip",
            Url = vimeoDet.NormalizedUrl,
            Kind = MediaDownloadKind.Video,
            Format = "mp4",
            Quality = "1080p",
            TargetDirectory = @"C:\Downloads"
        };
        var vimeoArgs = YtDlpService.BuildDownloadArguments(vimeoItem, null, null, vimeoDet.EffectiveExtraArgs);
        Assert.DoesNotContain("youtube:player_client=android_vr,tv,web_embedded", vimeoArgs);
        Assert.Contains("Referer:https://vimeo.com/", vimeoArgs);
    }

    [Fact]
    public void YtDlpService_DetectsAllTcaUrlTypes()
    {
        Assert.Equal(UrlContentType.YouTubeVideo, YtDlpService.DetectUrlType("https://www.youtube.com/watch?v=dQw4w9WgXcQ"));
        Assert.Equal(UrlContentType.YouTubeShort, YtDlpService.DetectUrlType("https://www.youtube.com/shorts/abc12345678"));
        Assert.Equal(UrlContentType.YouTubeClip, YtDlpService.DetectUrlType("https://www.youtube.com/clip/Ugkx12345"));
        Assert.Equal(UrlContentType.YouTubePlaylist, YtDlpService.DetectUrlType("https://www.youtube.com/playlist?list=PL12345"));
        Assert.Equal(UrlContentType.YouTubeChannel, YtDlpService.DetectUrlType("https://www.youtube.com/@SomeChannel"));
        Assert.Equal(UrlContentType.GenericMedia, YtDlpService.DetectUrlType("https://vimeo.com/123456789"));
        Assert.Equal(UrlContentType.Invalid, YtDlpService.DetectUrlType("not a url"));
    }

    [Fact]
    public void QrCodeGeneratorService_EncodesValidMatrix()
    {
        var matrix = QrCodeGeneratorService.Encode("https://www.youtube.com/watch?v=dQw4w9WgXcQ");
        Assert.True(matrix.GetLength(0) >= 25);
        Assert.Equal(matrix.GetLength(0), matrix.GetLength(1));
    }

    [Fact]
    public void DatabaseService_SupportsVideoListsAndBackupRestore()
    {
        var tmpDir = Path.Combine(Path.GetTempPath(), $"dmd_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpDir);
        try
        {
            var db = new DatabaseService(Path.Combine(tmpDir, "test.db"));
            db.CreateVideoList("Music");
            Assert.Contains("Music", db.GetVideoLists());

            db.AddFavorite(new FavoriteItem { Title = "Song 1", Url = "https://youtu.be/abc", Category = "video", ListName = "Music" });
            Assert.Single(db.GetFavorites(null, "video", "Music"));

            var backupPath = Path.Combine(tmpDir, "backup.json");
            db.ExportBackup(backupPath);
            Assert.True(File.Exists(backupPath));

            db.ClearFavorites();
            Assert.Empty(db.GetFavorites());

            var (favs, _) = db.ImportBackup(backupPath);
            Assert.Equal(1, favs);
            Assert.Single(db.GetFavorites(null, "video", "Music"));
        }
        finally
        {
            try { Directory.Delete(tmpDir, true); } catch { }
        }
    }

    [Fact]
    public void SupportedFormatOptions_Has10AudioAnd10VideoFormatsSeparatedByCategoryWithShortcuts()
    {
        Assert.Equal(10, SupportedFormatOptions.ContextAudioFormats.Count);
        Assert.Equal(4, SupportedFormatOptions.NativeAudioFormats.Count);
        Assert.Equal(6, SupportedFormatOptions.ConvertedAudioFormats.Count);
        Assert.All(SupportedFormatOptions.ContextAudioFormats, f => Assert.Contains("_", f.EffectiveMenuHeader));

        Assert.Equal(10, SupportedFormatOptions.VideoFormats.Count);
        Assert.Equal(4, SupportedFormatOptions.NativeVideoFormats.Count);
        Assert.Equal(6, SupportedFormatOptions.ConvertedVideoFormats.Count);
        Assert.All(SupportedFormatOptions.VideoFormats, f => Assert.Contains("_", f.EffectiveMenuHeader));
    }

    [Fact]
    public async Task FfmpegConversionService_AllTenAudioFormatsConvertAndVerifyWithFfprobeAsync()
    {
        var paths = new PortablePathService();
        var converter = new FfmpegConversionService(paths);
        Assert.True(File.Exists(converter.FfmpegPath), "Bundled ffmpeg.exe must exist");

        var tempDir = Path.Combine(Path.GetTempPath(), $"dmd_audio10_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var srcWav = Path.Combine(tempDir, "source.wav");
            await GenerateTestSampleAsync(converter.FfmpegPath,
                ["-y", "-f", "lavfi", "-i", "sine=frequency=440:duration=1", "-ar", "44100", "-ac", "2", srcWav]);
            Assert.True(File.Exists(srcWav));

            foreach (var preset in SupportedFormatOptions.ContextAudioFormats)
            {
                var res = await converter.ConvertMediaAsync(srcWav, MediaDownloadKind.Audio, preset.Format, preset.Quality, deleteSourceOnSuccess: false);
                Assert.True(res.Success, $"Audio format '{preset.Format}' failed: {res.ErrorMessage}");
                Assert.True(File.Exists(res.OutputPath), $"Missing output for audio format '{preset.Format}'");
                Assert.True(new FileInfo(res.OutputPath).Length > 0, $"Empty output for audio format '{preset.Format}'");
                Assert.True(await converter.VerifyMediaFileWithFfprobeAsync(res.OutputPath), $"ffprobe failed for audio format '{preset.Format}'");
            }
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public async Task FfmpegConversionService_AllTenVideoFormatsConvertAndVerifyWithFfprobeAsync()
    {
        var paths = new PortablePathService();
        var converter = new FfmpegConversionService(paths);
        Assert.True(File.Exists(converter.FfmpegPath), "Bundled ffmpeg.exe must exist");

        var tempDir = Path.Combine(Path.GetTempPath(), $"dmd_video10_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var srcMp4 = Path.Combine(tempDir, "source.mp4");
            await GenerateTestSampleAsync(converter.FfmpegPath,
                ["-y", "-f", "lavfi", "-i", "testsrc=duration=1:size=320x240:rate=25", "-f", "lavfi", "-i", "sine=frequency=440:duration=1",
                 "-c:v", "libx264", "-preset", "ultrafast", "-c:a", "aac", "-shortest", srcMp4]);
            Assert.True(File.Exists(srcMp4));

            foreach (var vfmt in SupportedFormatOptions.VideoFormats)
            {
                var res = await converter.ConvertMediaAsync(srcMp4, MediaDownloadKind.Video, vfmt.Id, null, deleteSourceOnSuccess: false);
                Assert.True(res.Success, $"Video format '{vfmt.Id}' failed: {res.ErrorMessage}");
                Assert.True(File.Exists(res.OutputPath), $"Missing output for video format '{vfmt.Id}'");
                Assert.True(new FileInfo(res.OutputPath).Length > 0, $"Empty output for video format '{vfmt.Id}'");
                Assert.True(await converter.VerifyMediaFileWithFfprobeAsync(res.OutputPath), $"ffprobe failed for video format '{vfmt.Id}'");
            }
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    private static async Task GenerateTestSampleAsync(string ffmpegPath, string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = ffmpegPath,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        var err = await p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        Assert.True(p.ExitCode == 0, $"ffmpeg sample generation failed ({p.ExitCode}): {err}");
    }

    [Fact]
    public void GitHubStatsService_ExcludesAuxiliaryFilesAndCountsSetupAndPortable()
    {
        var sampleJson = """
            [
              {
                "tag_name": "v4.1",
                "name": "Dare Media Downloader 4.1",
                "draft": false,
                "published_at": "2026-12-25T16:30:00Z",
                "assets": [
                  { "name": "Dare Media Downloader 4.1 Setup.exe", "download_count": 25, "size": 250000000 },
                  { "name": "Dare Media Downloader 4.1 Portable.zip", "download_count": 40, "size": 260000000 },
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
    public void PortablePathService_HandlesSpacesAndFindsBundledToolsAndManagedToolsDir()
    {
        var paths = new PortablePathService();
        Assert.True(File.Exists(paths.ResolveYtDlpPath()));
        Assert.True(File.Exists(paths.ResolveFfmpegPath()));
        Assert.True(PortablePathService.CanWriteToDirectory(paths.ManagedToolsDirectory));
    }

    [Fact]
    public void MainViewModel_FormatsPlayerTimeCorrectly()
    {
        Assert.Equal("00:00", MainViewModel.FormatPlayerTime(0));
        Assert.Equal("01:05", MainViewModel.FormatPlayerTime(65));
        Assert.Equal("01:01:01", MainViewModel.FormatPlayerTime(3661));
    }
}
