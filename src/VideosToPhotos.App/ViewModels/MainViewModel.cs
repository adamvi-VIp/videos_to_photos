using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using VideosToPhotos.App.Services;
using VideosToPhotos.Core.Models;
using VideosToPhotos.Core.Settings;
using VideosToPhotos.Video;

namespace VideosToPhotos.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly ILogger<MainViewModel> _logger;
    private readonly AppSettings _appSettings;
    private readonly BatchOrchestrator _orchestrator;
    private DispatcherQueue? _dispatcher;

    public MainViewModel(ILogger<MainViewModel> logger, AppSettings appSettings)
    {
        _logger = logger;
        _appSettings = appSettings;
        _orchestrator = new BatchOrchestrator();
        Settings = new SettingsViewModel(appSettings);

        _inputFolder = appSettings.LastInputFolder ?? string.Empty;
        _outputFolder = appSettings.LastOutputFolder ?? string.Empty;

        _orchestrator.VideoUpdated += OnVideoUpdated;
        _orchestrator.ProgressChanged += OnProgressChanged;
    }

    // ── Dispatcher (must be set from UI thread) ───────────────────────────────

    public void SetDispatcher(DispatcherQueue dispatcher) => _dispatcher = dispatcher;

    // ── Video list ────────────────────────────────────────────────────────────

    public ObservableCollection<VideoJobViewModel> Videos { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVideos))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    private int _videoCount;

    public bool HasVideos => VideoCount > 0;

    // ── Folder paths ──────────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInputFolder))]
    private string _inputFolder;

    [ObservableProperty]
    private string _outputFolder;

    public bool HasInputFolder => !string.IsNullOrWhiteSpace(InputFolder);

    partial void OnInputFolderChanged(string value)
    {
        _appSettings.LastInputFolder = value;
        SettingsStore.Save(_appSettings);
    }

    partial void OnOutputFolderChanged(string value)
    {
        _appSettings.LastOutputFolder = value;
        SettingsStore.Save(_appSettings);
    }

    // ── Batch state ───────────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    [NotifyCanExecuteChangedFor(nameof(PauseCommand))]
    [NotifyCanExecuteChangedFor(nameof(ResumeCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    [NotifyCanExecuteChangedFor(nameof(RetryFailedCommand))]
    private bool _isRunning;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PauseCommand))]
    [NotifyCanExecuteChangedFor(nameof(ResumeCommand))]
    private bool _isPaused;

    [ObservableProperty]
    private double _overallProgress;

    [ObservableProperty]
    private int _completedCount;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RetryFailedCommand))]
    private int _failedCount;

    [ObservableProperty]
    private string? _currentVideoName;

    [ObservableProperty]
    private string _statusMessage = "Ready";

    [ObservableProperty]
    private string _ffmpegStatus = "Checking FFmpeg…";

    [ObservableProperty]
    private bool _ffmpegOk;

    public bool CanStart => !IsRunning && HasVideos && !string.IsNullOrWhiteSpace(OutputFolder);

    // ── Preview ───────────────────────────────────────────────────────────────

    [ObservableProperty]
    private VideoProcessingResult? _lastResult;

    // ── Settings ──────────────────────────────────────────────────────────────

    public SettingsViewModel Settings { get; }

    // ── Warnings/log ─────────────────────────────────────────────────────────

    public ObservableCollection<string> LogMessages { get; } = [];

    // ── Commands ──────────────────────────────────────────────────────────────

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartAsync()
    {
        if (string.IsNullOrWhiteSpace(OutputFolder))
        {
            AddLog("⚠ Please set an output folder first.");
            return;
        }

        var jobs = Videos.Where(v => v.IsSelected).Select(v => v.Job).ToList();
        if (jobs.Count == 0)
        {
            AddLog("⚠ No videos selected.");
            return;
        }

        await RunBatchAsync(jobs, $"▶ Starting batch: {jobs.Count} video(s)");
    }

    private async Task RunBatchAsync(IReadOnlyList<VideoJob> jobs, string startMessage)
    {
        IsRunning = true;
        IsPaused = false;
        StatusMessage = "Processing…";
        OverallProgress = 0;
        CompletedCount = 0;
        FailedCount = 0;
        AddLog(startMessage);

        try
        {
            await _orchestrator.ProcessAsync(jobs, OutputFolder, Settings.ExtractionSettings);
            RefreshBatchCounts(jobs);
            StatusMessage = FailedCount > 0
                ? $"Done with {FailedCount} error(s). {CompletedCount} succeeded."
                : $"Done! {CompletedCount} video(s) processed.";
            AddLog($"✔ Batch complete. {CompletedCount} succeeded, {FailedCount} failed.");
        }
        catch (OperationCanceledException)
        {
            RefreshBatchCounts(jobs);
            StatusMessage = "Cancelled.";
            AddLog("⛔ Batch cancelled.");
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error: {ex.Message}";
            AddLog($"✖ Batch error: {ex.Message}");
            _logger.LogError(ex, "Batch processing failed");
        }
        finally
        {
            IsRunning = false;
        }
    }

    private void RefreshBatchCounts(IReadOnlyList<VideoJob> jobs)
    {
        CompletedCount = jobs.Count(job => job.Status == ProcessingStatus.Completed);
        FailedCount = jobs.Count(job => job.Status == ProcessingStatus.Failed);
        OverallProgress = jobs.Count == 0 ? 0 : jobs.Count(job =>
            job.Status is ProcessingStatus.Completed or ProcessingStatus.Failed or ProcessingStatus.Cancelled) / (double)jobs.Count;
    }

    [RelayCommand(CanExecute = nameof(CanPause))]
    private void Pause()
    {
        _orchestrator.Pause();
        IsPaused = true;
        StatusMessage = "Paused.";
        AddLog("⏸ Paused.");
    }

    private bool CanPause() => IsRunning && !IsPaused;

    [RelayCommand(CanExecute = nameof(CanResume))]
    private void Resume()
    {
        _orchestrator.Resume();
        IsPaused = false;
        StatusMessage = "Processing…";
        AddLog("▶ Resumed.");
    }

    private bool CanResume() => IsRunning && IsPaused;

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel()
    {
        _orchestrator.Cancel();
        StatusMessage = "Cancelling…";
        AddLog("⛔ Cancel requested.");
    }

    private bool CanCancel() => IsRunning;

    [RelayCommand]
    private void RemoveVideo(VideoJobViewModel? vm)
    {
        if (vm is null) return;
        Videos.Remove(vm);
        VideoCount = Videos.Count;
        StartCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void ClearAll()
    {
        if (IsRunning) return;
        Videos.Clear();
        VideoCount = 0;
    }

    [RelayCommand(CanExecute = nameof(CanRetryFailed))]
    private async Task RetryFailedAsync()
    {
        var failed = Videos.Where(v => v.Status == ProcessingStatus.Failed).ToList();
        if (failed.Count == 0) return;

        foreach (var vm in failed)
        {
            vm.Job.Status = ProcessingStatus.Pending;
            vm.Job.ErrorMessage = null;
            vm.Job.Progress = 0;
            vm.Job.Result = null;
            vm.Job.ExtractedFrameCount = 0;
            vm.SyncFromJob();
        }

        await RunBatchAsync(failed.Select(vm => vm.Job).ToList(), $"↻ Retrying {failed.Count} failed video(s)");
    }

    private bool CanRetryFailed() => !IsRunning && FailedCount > 0;

    [RelayCommand]
    private void OpenOutputFolder()
    {
        if (!string.IsNullOrWhiteSpace(OutputFolder) && Directory.Exists(OutputFolder))
        {
            System.Diagnostics.Process.Start("explorer.exe", OutputFolder);
        }
    }

    // ── Loading videos ────────────────────────────────────────────────────────

    public async Task AddFolderAsync(string folderPath)
    {
        InputFolder = folderPath;
        var paths = VideoScanner.FindVideos(folderPath, Settings.ExtractionSettings.ProcessSubfoldersRecursively);

        var added = 0;
        foreach (var path in paths)
        {
            if (Videos.Any(v => v.FilePath.Equals(path, StringComparison.OrdinalIgnoreCase)))
                continue;
            var job = new VideoJob { FilePath = path };
            var vm = new VideoJobViewModel(job);
            Videos.Add(vm);
            added++;
        }

        VideoCount = Videos.Count;
        AddLog($"📂 Added {added} video(s) from \"{Path.GetFileName(folderPath)}\".");
        StartCommand.NotifyCanExecuteChanged();
        await Task.CompletedTask;
    }

    public void AddVideoFiles(IEnumerable<string> paths)
    {
        var added = 0;
        foreach (var path in paths)
        {
            if (!VideosToPhotos.Core.SupportedVideoFormats.IsSupported(path)) continue;
            if (Videos.Any(v => v.FilePath.Equals(path, StringComparison.OrdinalIgnoreCase))) continue;
            var job = new VideoJob { FilePath = path };
            Videos.Add(new VideoJobViewModel(job));
            added++;
        }

        VideoCount = Videos.Count;
        if (added > 0)
        {
            AddLog($"📄 Added {added} video file(s).");
            StartCommand.NotifyCanExecuteChanged();
        }
    }

    // ── FFmpeg health check ───────────────────────────────────────────────────

    public async Task RunFfmpegHealthCheckAsync()
    {
        var (ok, message) = await VideosToPhotos.Video.FFmpegPaths.HealthCheckAsync();
        FfmpegOk = ok;
        FfmpegStatus = ok ? $"FFmpeg: {message}" : $"⚠ {message}";
        if (!ok) AddLog($"⚠ FFmpeg not found: {message}");
    }

    // ── Event handlers from orchestrator (marshalled to UI thread) ────────────

    private void OnVideoUpdated(VideoJob job)
    {
        Dispatch(() =>
        {
            var vm = Videos.FirstOrDefault(v => v.FilePath == job.FilePath);
            if (vm is null) return;

            vm.SyncFromJob();
            if (job.Status == ProcessingStatus.Completed && job.Result is { } result)
            {
                LastResult = result;
            }

            if (job.Status == ProcessingStatus.Failed && job.ErrorMessage is { } err)
            {
                AddLog($"✖ {job.FileName}: {err}");
            }
        });
    }

    private void OnProgressChanged(BatchProgress progress)
    {
        Dispatch(() =>
        {
            IsRunning = progress.IsRunning;
            IsPaused = progress.IsPaused;
            OverallProgress = progress.OverallProgress;
            CompletedCount = progress.CompletedVideos;
            FailedCount = progress.FailedVideos;
            CurrentVideoName = progress.CurrentVideoName;
        });
    }

    private void Dispatch(Action action)
    {
        if (_dispatcher is null)
        {
            action();
        }
        else
        {
            _dispatcher.TryEnqueue(() => action());
        }
    }

    private void AddLog(string message)
    {
        Dispatch(() =>
        {
            LogMessages.Add($"[{DateTime.Now:HH:mm:ss}] {message}");
            if (LogMessages.Count > 500) LogMessages.RemoveAt(0);
        });
    }
}
