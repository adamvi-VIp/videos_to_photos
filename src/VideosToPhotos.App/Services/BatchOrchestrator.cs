using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using VideosToPhotos.Analysis;
using VideosToPhotos.Core.Models;
using VideosToPhotos.Core.Settings;
using VideosToPhotos.Output;
using VideosToPhotos.Video;

namespace VideosToPhotos.App.Services;

public sealed class BatchOrchestrator
{
    private readonly VideoProber _prober = new();
    private readonly FrameGrabber _grabber = new();
    private readonly FrameSelectionPipeline _pipeline;
    private readonly FrameExporter _exporter = new();
    private readonly SourceReplacementStore _replacementStore;
    private readonly ILogger<BatchOrchestrator>? _logger;

    private CancellationTokenSource? _batchCts;
    private readonly SemaphoreSlim _pauseGate = new(1, 1);
    private int _completed;
    private int _failed;

    public BatchOrchestrator(SourceReplacementStore? replacementStore = null, ILogger<BatchOrchestrator>? logger = null)
    {
        _logger = logger;
        _replacementStore = replacementStore ?? new SourceReplacementStore();
        _pipeline = new FrameSelectionPipeline(_grabber, null);
    }

    public bool IsRunning { get; private set; }
    public bool IsPaused { get; private set; }

    public event Action<BatchProgress>? ProgressChanged;
    public event Action<VideoJob>? VideoUpdated;

    public async Task ProcessAsync(
        IReadOnlyList<VideoJob> jobs,
        string outputFolder,
        ExtractionSettings settings,
        bool replaceSourceVideos = false,
        string? inputRoot = null,
        CancellationToken cancellationToken = default)
    {
        if (IsRunning)
        {
            throw new InvalidOperationException("A batch is already running.");
        }

        if (replaceSourceVideos)
        {
            if (string.IsNullOrWhiteSpace(inputRoot) || !Directory.Exists(inputRoot))
                throw new DirectoryNotFoundException("A valid input folder is required for source replacement.");
            PathHelper.EnsureWritableDirectory(inputRoot);
        }
        else
        {
            PathHelper.EnsureWritableDirectory(outputFolder);
        }
        _batchCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = _batchCts.Token;
        IsRunning = true;
        IsPaused = false;
        _completed = 0;
        _failed = 0;

        var selected = jobs.Where(j => j.IsSelected).ToList();
        var channel = Channel.CreateUnbounded<VideoJob>();
        foreach (var job in selected)
        {
            await channel.Writer.WriteAsync(job, token);
        }

        channel.Writer.Complete();

        var parallelism = Math.Max(1, settings.MaxConcurrentVideos);
        var workers = Enumerable.Range(0, parallelism)
            .Select(_ => WorkerLoopAsync(channel.Reader, outputFolder, settings, replaceSourceVideos, inputRoot, selected.Count, token))
            .ToArray();

        try
        {
            await Task.WhenAll(workers);
        }
        finally
        {
            IsRunning = false;
            IsPaused = false;
            try { _pauseGate.Release(); } catch (SemaphoreFullException) { }
            ReportProgress(selected.Count, null);
        }
    }

    public void Pause()
    {
        if (!IsRunning || IsPaused)
        {
            return;
        }

        IsPaused = true;
        _pauseGate.Wait();
    }

    public void Resume()
    {
        if (!IsRunning || !IsPaused)
        {
            return;
        }

        IsPaused = false;
        _pauseGate.Release();
    }

    public void Cancel() => _batchCts?.Cancel();

    private async Task WorkerLoopAsync(
        ChannelReader<VideoJob> reader,
        string outputFolder,
        ExtractionSettings settings,
        bool replaceSourceVideos,
        string? inputRoot,
        int total,
        CancellationToken cancellationToken)
    {
        await foreach (var job in reader.ReadAllAsync(cancellationToken))
        {
            await WaitIfPausedAsync(cancellationToken);
            await ProcessSingleAsync(job, outputFolder, settings, replaceSourceVideos, inputRoot, total, cancellationToken);
        }
    }

    private async Task WaitIfPausedAsync(CancellationToken cancellationToken)
    {
        while (IsPaused && !cancellationToken.IsCancellationRequested)
        {
            await Task.Delay(100, cancellationToken);
        }
    }

    private async Task ProcessSingleAsync(
        VideoJob job,
        string outputFolder,
        ExtractionSettings settings,
        bool replaceSourceVideos,
        string? inputRoot,
        int total,
        CancellationToken cancellationToken)
    {
        try
        {
            job.Status = ProcessingStatus.Probing;
            job.Progress = 0.05;
            Notify(job, total);

            var video = await _prober.ProbeAsync(job.FilePath, cancellationToken);
            job.VideoInfo = video;

            job.Status = ProcessingStatus.Analyzing;
            job.Progress = 0.2;
            Notify(job, total);

            var progress = new Progress<double>(p => job.Progress = 0.2 + p * 0.6);
            var frames = await _pipeline.SelectFramesAsync(video, settings, progress, cancellationToken);

            job.Status = ProcessingStatus.Exporting;
            job.Progress = 0.85;
            Notify(job, total);

            var jobOutputFolder = replaceSourceVideos ? Path.GetDirectoryName(video.FilePath)! : outputFolder;
            var result = await _exporter.ExportAsync(video, frames, jobOutputFolder, settings, cancellationToken);
            if (replaceSourceVideos)
            {
                await _replacementStore.StoreReplacementAsync(inputRoot!, video.FilePath, result.OutputDirectory, cancellationToken);
            }
            job.Result = result;
            job.ExtractedFrameCount = result.Frames.Count;
            job.Status = ProcessingStatus.Completed;
            job.Progress = 1.0;
            Interlocked.Increment(ref _completed);
        }
        catch (OperationCanceledException)
        {
            job.Status = ProcessingStatus.Cancelled;
            job.ErrorMessage = "Cancelled.";
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed processing {Video}", job.FileName);
            job.Status = ProcessingStatus.Failed;
            job.ErrorMessage = ex.Message;
            Interlocked.Increment(ref _failed);
        }

        Notify(job, total);
    }

    private void Notify(VideoJob job, int total)
    {
        VideoUpdated?.Invoke(job);
        ReportProgress(total, job.FileName);
    }

    private void ReportProgress(int total, string? current)
    {
        ProgressChanged?.Invoke(new BatchProgress
        {
            TotalVideos = total,
            CompletedVideos = _completed,
            FailedVideos = _failed,
            OverallProgress = total == 0 ? 0 : (_completed + _failed) / (double)total,
            CurrentVideoName = current,
            IsPaused = IsPaused,
            IsRunning = IsRunning
        });
    }
}
