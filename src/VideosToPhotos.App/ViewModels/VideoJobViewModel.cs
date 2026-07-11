using CommunityToolkit.Mvvm.ComponentModel;
using VideosToPhotos.Core.Models;

namespace VideosToPhotos.App.ViewModels;

/// <summary>Wraps a <see cref="VideoJob"/> and exposes observable properties for UI binding.</summary>
public sealed partial class VideoJobViewModel : ObservableObject
{
    private readonly VideoJob _job;

    public VideoJobViewModel(VideoJob job)
    {
        _job = job;
    }

    public VideoJob Job => _job;

    public string FileName => _job.FileName;
    public string FilePath => _job.FilePath;

    [ObservableProperty]
    private ProcessingStatus _status = ProcessingStatus.Pending;

    [ObservableProperty]
    private double _progress;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private int _extractedFrameCount;

    [ObservableProperty]
    private bool _isSelected = true;

    [ObservableProperty]
    private string? _duration;

    [ObservableProperty]
    private string? _resolution;

    [ObservableProperty]
    private string? _fileSize;

    public string StatusLabel => Status switch
    {
        ProcessingStatus.Pending => "Waiting",
        ProcessingStatus.Probing => "Probing…",
        ProcessingStatus.Analyzing => "Analysing…",
        ProcessingStatus.Exporting => "Exporting…",
        ProcessingStatus.Completed => $"Done ({ExtractedFrameCount} frames)",
        ProcessingStatus.Failed => $"Failed",
        ProcessingStatus.Cancelled => "Cancelled",
        _ => "Unknown"
    };

    public bool IsBusy => Status is ProcessingStatus.Probing or ProcessingStatus.Analyzing or ProcessingStatus.Exporting;
    public bool IsCompleted => Status is ProcessingStatus.Completed;
    public bool IsFailed => Status is ProcessingStatus.Failed;

    public void SyncFromJob()
    {
        Status = _job.Status;
        Progress = _job.Progress;
        ErrorMessage = _job.ErrorMessage;
        ExtractedFrameCount = _job.ExtractedFrameCount;
        IsSelected = _job.IsSelected;

        if (_job.VideoInfo is { } info)
        {
            var totalSec = (int)info.DurationSeconds;
            Duration = $"{totalSec / 60}:{totalSec % 60:00}";
            Resolution = info.Resolution;
            FileSize = FormatBytes(info.FileSizeBytes);
        }

        OnPropertyChanged(nameof(StatusLabel));
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(IsCompleted));
        OnPropertyChanged(nameof(IsFailed));
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes >= 1_073_741_824) return $"{bytes / 1_073_741_824.0:F1} GB";
        if (bytes >= 1_048_576) return $"{bytes / 1_048_576.0:F1} MB";
        return $"{bytes / 1024.0:F0} KB";
    }
}
