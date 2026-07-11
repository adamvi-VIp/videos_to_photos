namespace VideosToPhotos.Core.Models;

public sealed class ManifestFrameEntry
{
    public required string File { get; init; }
    public double TimestampSeconds { get; init; }
    public required string Type { get; init; }
    public required string Reason { get; init; }
    public double QualityScore { get; init; }
    public double? VisualDifferenceScore { get; init; }
}

public sealed class VideoManifest
{
    public required string Video { get; init; }
    public double DurationSeconds { get; init; }
    public required string Resolution { get; init; }
    public double FrameRate { get; init; }
    public DateTimeOffset ExtractionDate { get; init; }
    public int TotalExtractedFrames { get; init; }
    public List<ManifestFrameEntry> Frames { get; init; } = [];
}

public sealed class ExportedFrame
{
    public required string FilePath { get; init; }
    public required string FileName { get; init; }
    public required FrameCandidate Candidate { get; init; }
}

public sealed class VideoProcessingResult
{
    public VideoInfo Video { get; init; } = null!;
    public string OutputDirectory { get; init; } = string.Empty;
    public List<ExportedFrame> Frames { get; init; } = [];
    public VideoManifest? Manifest { get; init; }
    public string? ContactSheetPath { get; init; }
    public List<string> Warnings { get; init; } = [];
}

public sealed class VideoJob
{
    public required string FilePath { get; init; }
    public string FileName => Path.GetFileName(FilePath);
    public bool IsSelected { get; set; } = true;
    public ProcessingStatus Status { get; set; } = ProcessingStatus.Pending;
    public double Progress { get; set; }
    public string? ErrorMessage { get; set; }
    public VideoInfo? VideoInfo { get; set; }
    public int ExtractedFrameCount { get; set; }
    public VideoProcessingResult? Result { get; set; }
}

public sealed class BatchProgress
{
    public int TotalVideos { get; init; }
    public int CompletedVideos { get; init; }
    public int FailedVideos { get; init; }
    public double OverallProgress { get; init; }
    public string? CurrentVideoName { get; init; }
    public bool IsPaused { get; init; }
    public bool IsRunning { get; init; }
}
