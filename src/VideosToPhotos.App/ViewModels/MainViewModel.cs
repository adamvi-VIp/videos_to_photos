using System.Collections.ObjectModel;
using System.IO.Compression;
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
    private readonly SourceReplacementStore _replacementStore;
    private DispatcherQueue? _dispatcher;

    public MainViewModel(ILogger<MainViewModel> logger, AppSettings appSettings)
    {
        _logger = logger;
        _appSettings = appSettings;
        _replacementStore = new SourceReplacementStore();
        var expiredBackups = _replacementStore.CleanupExpired();
        _orchestrator = new BatchOrchestrator(_replacementStore);
        Settings = new SettingsViewModel(appSettings);

        _inputFolder = appSettings.LastInputFolder ?? string.Empty;
        _outputFolder = appSettings.LastOutputFolder ?? string.Empty;
        _hasRevertBackup = _replacementStore.HasRestorableVideos(_inputFolder);

        _orchestrator.VideoUpdated += OnVideoUpdated;
        _orchestrator.ProgressChanged += OnProgressChanged;
        if (expiredBackups > 0) AddLog($"🧹 Removed {expiredBackups} expired temporary video backup(s).");
    }

    // ── Dispatcher (must be set from UI thread) ───────────────────────────────

    public void SetDispatcher(DispatcherQueue dispatcher) => _dispatcher = dispatcher;

    // ── Video list ────────────────────────────────────────────────────────────

    public ObservableCollection<VideoJobViewModel> Videos { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVideos))]
    [NotifyPropertyChangedFor(nameof(CanStart))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    private int _videoCount;

    public bool HasVideos => VideoCount > 0;

    // ── Folder paths ──────────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInputFolder))]
    [NotifyPropertyChangedFor(nameof(CanStart))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    private string _inputFolder;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    private string _outputFolder;

    public bool HasInputFolder => !string.IsNullOrWhiteSpace(InputFolder);

    partial void OnInputFolderChanged(string value)
    {
        _appSettings.LastInputFolder = value;
        SettingsStore.Save(_appSettings);
        HasRevertBackup = _replacementStore.HasRestorableVideos(value);
    }

    partial void OnOutputFolderChanged(string value)
    {
        _appSettings.LastOutputFolder = value;
        SettingsStore.Save(_appSettings);
    }

    // ── Batch state ───────────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart))]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    [NotifyCanExecuteChangedFor(nameof(PauseCommand))]
    [NotifyCanExecuteChangedFor(nameof(ResumeCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    [NotifyCanExecuteChangedFor(nameof(RetryFailedCommand))]
    [NotifyCanExecuteChangedFor(nameof(RevertCommand))]
    private bool _isRunning;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PauseCommand))]
    [NotifyCanExecuteChangedFor(nameof(ResumeCommand))]
    private bool _isPaused;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart))]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    [NotifyCanExecuteChangedFor(nameof(RetryFailedCommand))]
    [NotifyCanExecuteChangedFor(nameof(RevertCommand))]
    private bool _isReverting;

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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    private bool _replaceSourceVideos;

    [ObservableProperty]
    private bool _createInputZipAfterConversion;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RevertCommand))]
    private bool _hasRevertBackup;

    public bool IsBusy => IsRunning || IsReverting;
    public bool CanStart => !IsBusy && HasVideos &&
        (ReplaceSourceVideos ? Directory.Exists(InputFolder) : !string.IsNullOrWhiteSpace(OutputFolder));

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
        if (ReplaceSourceVideos && !Directory.Exists(InputFolder))
        {
            AddLog("⚠ Please choose one input folder before replacing source videos.");
            return;
        }

        if (!ReplaceSourceVideos && string.IsNullOrWhiteSpace(OutputFolder))
        {
            AddLog("⚠ Please set an output folder first.");
            return;
        }

        if (CreateInputZipAfterConversion && !Directory.Exists(InputFolder))
        {
            AddLog("⚠ Please choose an input folder before creating its ZIP archive.");
            return;
        }

        var jobs = Videos.Where(v => v.IsSelected).Select(v => v.Job).ToList();
        if (jobs.Count == 0)
        {
            AddLog("⚠ No videos selected.");
            return;
        }

        if (ReplaceSourceVideos && jobs.Any(job => !IsInsideInputFolder(job.FilePath)))
        {
            AddLog("⚠ Every selected video must be inside the chosen input folder for replacement mode.");
            return;
        }

        var expiredBackups = _replacementStore.CleanupExpired();
        if (expiredBackups > 0) AddLog($"🧹 Removed {expiredBackups} expired temporary video backup(s).");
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
        var replaceSources = ReplaceSourceVideos;
        var inputRoot = InputFolder;
        var zipFailed = false;

        try
        {
            await _orchestrator.ProcessAsync(
                jobs,
                OutputFolder,
                Settings.ExtractionSettings,
                replaceSourceVideos: replaceSources,
                inputRoot: inputRoot);
            RefreshBatchCounts(jobs);

            if (CreateInputZipAfterConversion)
            {
                if (FailedCount == 0)
                {
                    try
                    {
                        var archive = await CreateInputArchiveAsync(inputRoot);
                        if (replaceSources) _replacementStore.RegisterArchive(inputRoot, archive);
                        AddLog($"🗜 Created {Path.GetFileName(archive)} next to the input folder.");
                    }
                    catch (Exception ex)
                    {
                        zipFailed = true;
                        AddLog($"✖ ZIP creation failed: {ex.Message}");
                    }
                }
                else
                {
                    AddLog("⚠ ZIP creation skipped because part of the batch failed.");
                }
            }

            HasRevertBackup = _replacementStore.HasRestorableVideos(inputRoot);
            StatusMessage = FailedCount > 0
                ? $"Done with {FailedCount} error(s). {CompletedCount} succeeded."
                : $"Done! {CompletedCount} video(s) processed.";
            if (zipFailed) StatusMessage += " ZIP creation failed.";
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

    private bool IsInsideInputFolder(string path)
    {
        var relative = Path.GetRelativePath(Path.GetFullPath(InputFolder), Path.GetFullPath(path));
        return !Path.IsPathRooted(relative) && relative != ".." &&
               !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
               !relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal);
    }

    private static async Task<string> CreateInputArchiveAsync(string inputFolder)
    {
        var input = Path.TrimEndingDirectorySeparator(Path.GetFullPath(inputFolder));
        var parent = Directory.GetParent(input)?.FullName ?? throw new InvalidOperationException("Cannot ZIP a drive root.");
        var archive = Path.Combine(parent,
            $"{Path.GetFileName(input)}-converted-{DateTime.Now:yyyyMMdd-HHmmssfff}.zip");
        try
        {
            await Task.Run(() => ZipFile.CreateFromDirectory(input, archive, CompressionLevel.Optimal, includeBaseDirectory: true));
            return archive;
        }
        catch
        {
            if (File.Exists(archive)) File.Delete(archive);
            throw;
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
        if (vm is null || IsBusy) return;
        Videos.Remove(vm);
        VideoCount = Videos.Count;
        StartCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void ClearAll()
    {
        if (IsBusy) return;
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

    private bool CanRetryFailed() => !IsBusy && FailedCount > 0;

    [RelayCommand(CanExecute = nameof(CanRevert))]
    private async Task RevertAsync()
    {
        if (!Directory.Exists(InputFolder)) return;
        IsReverting = true;
        StatusMessage = "Restoring source videos…";
        AddLog("↶ Restoring source videos and removing generated photos…");

        try
        {
            var result = await Task.Run(() => _replacementStore.Revert(InputFolder));
            foreach (var error in result.Errors) AddLog($"✖ {error}");
            HasRevertBackup = _replacementStore.HasRestorableVideos(InputFolder);

            if (result.RestoredVideos > 0)
            {
                Videos.Clear();
                VideoCount = 0;
                LastResult = null;
                await AddFolderAsync(InputFolder);
            }

            StatusMessage = result.Errors.Count == 0
                ? $"Restored {result.RestoredVideos} video(s)."
                : $"Restored {result.RestoredVideos} video(s) with {result.Errors.Count} error(s).";
            AddLog($"✔ Revert complete. {result.RestoredVideos} video(s) restored, {result.DeletedArchives} ZIP archive(s) removed.");
        }
        catch (Exception ex)
        {
            StatusMessage = $"Revert failed: {ex.Message}";
            AddLog($"✖ Revert failed: {ex.Message}");
            _logger.LogError(ex, "Source replacement revert failed");
        }
        finally
        {
            IsReverting = false;
        }
    }

    private bool CanRevert() => !IsBusy && HasRevertBackup && Directory.Exists(InputFolder);

    [RelayCommand]
    private void OpenOutputFolder()
    {
        var folder = ReplaceSourceVideos ? InputFolder : OutputFolder;
        if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder))
        {
            System.Diagnostics.Process.Start("explorer.exe", folder);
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
