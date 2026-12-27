using DareMediaDownloader.Models;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;

namespace DareMediaDownloader.Services;

public sealed class DownloadManagerService
{
    private readonly YtDlpService _ytDlp;
    private readonly MultiSourceDownloadService? _multiSource;
    private readonly DatabaseService _database;
    private readonly YouTubeComponentUpdaterService? _ytUpdater;
    private readonly SoundFeedbackService? _sound;
    private readonly Func<AppSettings> _settingsAccessor;
    private readonly Action<string> _announce;
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _activeTokens = new();
    private readonly ConcurrentDictionary<Guid, bool> _pauseRequested = new();
    private SemaphoreSlim _semaphore;

    public ObservableCollection<DownloadItem> Downloads { get; } = [];
    public event Action? HistoryUpdated;
    public event Action<string>? YtDlpVersionUpdated;
    public event Action? CountsChanged;

    public int ActiveCount => Downloads.Count(d => d.Status is DownloadStatus.Downloading or DownloadStatus.Converting);
    public int QueuedCount => Downloads.Count(d => d.Status == DownloadStatus.Queued);
    public int CompletedCount => Downloads.Count(d => d.Status == DownloadStatus.Completed);
    public int FailedCount => Downloads.Count(d => d.Status == DownloadStatus.Failed);

    public DownloadManagerService(
        YtDlpService ytDlp,
        DatabaseService database,
        Func<AppSettings> settingsAccessor,
        Action<string> announce,
        YouTubeComponentUpdaterService? ytUpdater = null,
        SoundFeedbackService? sound = null,
        MultiSourceDownloadService? multiSource = null)
    {
        _ytDlp = ytDlp;
        _multiSource = multiSource;
        _database = database;
        _settingsAccessor = settingsAccessor;
        _announce = announce;
        _ytUpdater = ytUpdater;
        _sound = sound;
        _semaphore = new SemaphoreSlim(Math.Clamp(_settingsAccessor().MaxConcurrentDownloads, 1, 5));
    }

    public void UpdateConcurrency(int maxConcurrent)
    {
        maxConcurrent = Math.Clamp(maxConcurrent, 1, 5);
        _semaphore = new SemaphoreSlim(maxConcurrent);
    }

    public DownloadItem Enqueue(DownloadItem item)
    {
        // Append at end so existing items keep their indices and NVDA/keyboard focus NEVER jumps!
        RunOnUi(() =>
        {
            Downloads.Add(item);
            CountsChanged?.Invoke();
        });
        _sound?.Play(SoundCue.NewDownload);
        StartItemAsync(item);
        return item;
    }

    public void Pause(DownloadItem item)
    {
        if (!item.CanPause) return;
        _pauseRequested[item.Id] = true;
        if (_activeTokens.TryGetValue(item.Id, out var cts))
        {
            cts.Cancel();
        }
        RunOnUi(() =>
        {
            item.Status = DownloadStatus.Paused;
            CountsChanged?.Invoke();
        });
        _announce($"Preuzimanje pauzirano: {item.Title}");
    }

    public void PauseAll()
    {
        foreach (var d in Downloads.Where(x => x.CanPause).ToList())
            Pause(d);
    }

    public void Resume(DownloadItem item)
    {
        if (!item.CanResume) return;
        _pauseRequested.TryRemove(item.Id, out _);
        RunOnUi(() =>
        {
            item.ErrorMessage = string.Empty;
            item.Status = DownloadStatus.Queued;
            CountsChanged?.Invoke();
        });
        _announce($"Nastavljanje preuzimanja: {item.Title}");
        StartItemAsync(item);
    }

    public void ResumeAll()
    {
        foreach (var d in Downloads.Where(x => x.CanResume).ToList())
            Resume(d);
    }

    public void Cancel(DownloadItem item)
    {
        if (!item.CanCancel) return;
        _pauseRequested.TryRemove(item.Id, out _);
        if (_activeTokens.TryGetValue(item.Id, out var cts))
        {
            cts.Cancel();
        }
        RunOnUi(() =>
        {
            item.Status = DownloadStatus.Cancelled;
            CountsChanged?.Invoke();
        });
        TryDeletePartialFile(item.OutputPath);
        _announce($"Preuzimanje otkazano: {item.Title}");
    }

    public void Retry(DownloadItem item)
    {
        if (!item.CanRetry) return;
        _pauseRequested.TryRemove(item.Id, out _);
        RunOnUi(() =>
        {
            item.ErrorMessage = string.Empty;
            item.ProgressPercent = 0;
            item.Speed = "-";
            item.Eta = "-";
            item.Status = DownloadStatus.Queued;
            CountsChanged?.Invoke();
        });
        _announce($"Ponovno pokretanje preuzimanja: {item.Title}");
        StartItemAsync(item);
    }

    public void RetryAllFailed()
    {
        foreach (var d in Downloads.Where(x => x.CanRetry).ToList())
            Retry(d);
    }

    public int ClearCompleted()
    {
        int removed = 0;
        RunOnUi(() =>
        {
            var done = Downloads.Where(d => d.Status is DownloadStatus.Completed or DownloadStatus.Cancelled).ToList();
            foreach (var d in done)
            {
                Downloads.Remove(d);
                removed++;
            }
            CountsChanged?.Invoke();
        });
        return removed;
    }

    public int ClearFailed()
    {
        int removed = 0;
        RunOnUi(() =>
        {
            var failed = Downloads.Where(d => d.Status == DownloadStatus.Failed).ToList();
            foreach (var d in failed)
            {
                Downloads.Remove(d);
                removed++;
            }
            CountsChanged?.Invoke();
        });
        return removed;
    }

    private void StartItemAsync(DownloadItem item)
    {
        var cts = new CancellationTokenSource();
        _activeTokens[item.Id] = cts;

        _ = Task.Run(async () =>
        {
            var sem = _semaphore;
            try
            {
                await sem.WaitAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
                _activeTokens.TryRemove(item.Id, out _);
                return;
            }

            try
            {
                RunOnUi(() =>
                {
                    item.Status = DownloadStatus.Downloading;
                    CountsChanged?.Invoke();
                });
                var settings = _settingsAccessor();
                var detected = MediaSourceDetector.Detect(item.Url);
                RunOnUi(() => item.EngineName = detected.EngineDisplayName);

                bool ok;
                if (detected.Engine == DownloadEngineType.YouTubeExisting || _multiSource == null)
                {
                    // Preserve existing YouTube mechanism completely intact!
                    ok = await _ytDlp.ExecuteDownloadAsync(
                        item,
                        settings.CookiesFilePath,
                        updated => RunOnUi(() => { /* Properties notify via INotifyPropertyChanged */ }),
                        cts.Token);

                    // Automatic self-healing recovery if YouTube download failed due to outdated yt-dlp
                    if (!ok && !cts.IsCancellationRequested &&
                        settings.AutoUpdateYouTubeComponents &&
                        _ytUpdater != null &&
                        YouTubeComponentUpdaterService.IsOutdatedYouTubeComponentError(item.ErrorMessage, item.Url))
                    {
                        _announce("Otkriven je problem sa YouTube komponentom (yt-dlp). Pokrećem bezbedno automatsko ažuriranje...");
                        var recovery = await _ytUpdater.TryAutoRecoverAsync(_announce, cts.Token);
                        if (recovery.Success && recovery.Updated && !cts.IsCancellationRequested)
                        {
                            YtDlpVersionUpdated?.Invoke(recovery.CurrentVersion);
                            RunOnUi(() =>
                            {
                                item.ErrorMessage = string.Empty;
                                item.Status = DownloadStatus.Downloading;
                            });
                            _announce($"YouTube komponenta ažurirana na {recovery.CurrentVersion}. Ponovo pokrećem preuzimanje: {item.Title}");

                            ok = await _ytDlp.ExecuteDownloadAsync(
                                item,
                                settings.CookiesFilePath,
                                updated => RunOnUi(() => { }),
                                cts.Token);
                        }
                    }
                }
                else
                {
                    // Route non-YouTube sources to their dedicated engines (Direct HTTP, HLS/DASH, Podcast RSS, Multi-Site yt-dlp, or honest DRM block)
                    ok = await _multiSource.ExecuteNonYouTubeDownloadAsync(
                        item,
                        detected,
                        settings.CookiesFilePath,
                        updated => RunOnUi(() => { }),
                        cts.Token);
                }

                if (cts.IsCancellationRequested)
                {
                    if (_pauseRequested.TryRemove(item.Id, out var paused) && paused)
                    {
                        RunOnUi(() => item.Status = DownloadStatus.Paused);
                    }
                    else
                    {
                        RunOnUi(() => item.Status = DownloadStatus.Cancelled);
                    }
                    RunOnUi(() => CountsChanged?.Invoke());
                    return;
                }

                if (ok)
                {
                    RunOnUi(() =>
                    {
                        item.Status = DownloadStatus.Completed;
                        item.CompletedAt = DateTime.Now;
                        CountsChanged?.Invoke();
                    });

                    if (settings.SaveDownloadHistory)
                    {
                        _database.AddHistoryItem(new HistoryItem
                        {
                            Title = item.Title,
                            Author = item.Author,
                            Url = item.Url,
                            Source = item.Source,
                            MediaKind = item.Kind == MediaDownloadKind.Audio ? "Audio" : "Video",
                            Format = item.Format,
                            Quality = item.Quality,
                            FileSize = item.FileSize,
                            OutputPath = string.IsNullOrWhiteSpace(item.OutputPath) ? item.TargetDirectory : item.OutputPath,
                            Status = "Završeno",
                            DownloadedAt = DateTime.Now
                        });
                        HistoryUpdated?.Invoke();
                    }

                    _sound?.Play(SoundCue.DownloadComplete);
                    _announce($"Download completed: {item.Title}");
                }
                else
                {
                    RunOnUi(() =>
                    {
                        item.Status = DownloadStatus.Failed;
                        CountsChanged?.Invoke();
                    });
                    _sound?.Play(SoundCue.DownloadError);
                    _announce($"Download failed: {item.Title}. {item.ErrorMessage}");
                }
            }
            catch (Exception ex)
            {
                RunOnUi(() =>
                {
                    item.ErrorMessage = ex.Message;
                    item.Status = DownloadStatus.Failed;
                    CountsChanged?.Invoke();
                });
                _sound?.Play(SoundCue.DownloadError);
                _announce($"Download failed: {item.Title}");
            }
            finally
            {
                sem.Release();
                _activeTokens.TryRemove(item.Id, out _);
                cts.Dispose();
            }
        });
    }

    private static void TryDeletePartialFile(string outputPath)
    {
        if (string.IsNullOrWhiteSpace(outputPath)) return;
        try
        {
            var partPath = outputPath + ".part";
            if (File.Exists(partPath)) File.Delete(partPath);
        }
        catch
        {
            // Ignore cleanup errors
        }
    }

    private static void RunOnUi(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.CheckAccess())
            action();
        else
            dispatcher.Invoke(action);
    }
}
