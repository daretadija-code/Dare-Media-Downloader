using DareMediaDownloader.Models;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;

namespace DareMediaDownloader.Services;

public sealed class DownloadManagerService
{
    private readonly YtDlpService _ytDlp;
    private readonly DatabaseService _database;
    private readonly Func<AppSettings> _settingsAccessor;
    private readonly Action<string> _announce;
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _activeTokens = new();
    private readonly ConcurrentDictionary<Guid, bool> _pauseRequested = new();
    private SemaphoreSlim _semaphore;

    public ObservableCollection<DownloadItem> Downloads { get; } = [];
    public event Action? HistoryUpdated;

    public DownloadManagerService(
        YtDlpService ytDlp,
        DatabaseService database,
        Func<AppSettings> settingsAccessor,
        Action<string> announce)
    {
        _ytDlp = ytDlp;
        _database = database;
        _settingsAccessor = settingsAccessor;
        _announce = announce;
        _semaphore = new SemaphoreSlim(Math.Clamp(_settingsAccessor().MaxConcurrentDownloads, 1, 5));
    }

    public void UpdateConcurrency(int maxConcurrent)
    {
        maxConcurrent = Math.Clamp(maxConcurrent, 1, 5);
        _semaphore = new SemaphoreSlim(maxConcurrent);
    }

    public DownloadItem Enqueue(DownloadItem item)
    {
        RunOnUi(() => Downloads.Insert(0, item));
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
        RunOnUi(() => item.Status = DownloadStatus.Paused);
        _announce($"Preuzimanje pauzirano: {item.Title}");
    }

    public void Resume(DownloadItem item)
    {
        if (!item.CanResume) return;
        _pauseRequested.TryRemove(item.Id, out _);
        RunOnUi(() =>
        {
            item.ErrorMessage = string.Empty;
            item.Status = DownloadStatus.Queued;
        });
        _announce($"Nastavljanje preuzimanja: {item.Title}");
        StartItemAsync(item);
    }

    public void Cancel(DownloadItem item)
    {
        if (!item.CanCancel) return;
        _pauseRequested.TryRemove(item.Id, out _);
        if (_activeTokens.TryGetValue(item.Id, out var cts))
        {
            cts.Cancel();
        }
        RunOnUi(() => item.Status = DownloadStatus.Cancelled);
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
        });
        _announce($"Ponovno pokretanje preuzimanja: {item.Title}");
        StartItemAsync(item);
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
                RunOnUi(() => item.Status = DownloadStatus.Downloading);
                var settings = _settingsAccessor();

                var ok = await _ytDlp.ExecuteDownloadAsync(
                    item,
                    settings.CookiesFilePath,
                    updated => RunOnUi(() => { /* Properties notify via INotifyPropertyChanged */ }),
                    cts.Token);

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
                    return;
                }

                if (ok)
                {
                    RunOnUi(() =>
                    {
                        item.Status = DownloadStatus.Completed;
                        item.CompletedAt = DateTime.Now;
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

                    _announce($"Preuzimanje završeno: {item.Title}");
                }
                else
                {
                    RunOnUi(() => item.Status = DownloadStatus.Failed);
                    _announce($"Greška pri preuzimanju: {item.Title}. {item.ErrorMessage}");
                }
            }
            catch (Exception ex)
            {
                RunOnUi(() =>
                {
                    item.ErrorMessage = ex.Message;
                    item.Status = DownloadStatus.Failed;
                });
                _announce($"Greška pri preuzimanju: {item.Title}");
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
