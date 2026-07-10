using Microsoft.Extensions.Logging;
using OpenCvSharp;
using VideosToPhotos.Core.Models;
using VideosToPhotos.Video;

namespace VideosToPhotos.Analysis;

public sealed class FrameSelectionPipeline(
    FrameGrabber frameGrabber,
    ILogger<FrameSelectionPipeline>? logger = null)
{
    public async Task<List<FrameCandidate>> SelectFramesAsync(
        VideoInfo video,
        ExtractionSettings settings,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var interval = ScanIntervalCalculator.GetScanInterval(video.DurationSeconds);
        var samples = await SampleVideoAsync(video, interval, progress, cancellationToken);

        var metrics = new List<FrameMetricsData>();
        foreach (var (timestamp, data) in samples)
        {
            cancellationToken.ThrowIfCancellationRequested();
            metrics.Add(FrameMetrics.Compute(data, timestamp));
        }

        var candidates = BuildAnchorCandidates(video, metrics);
        AddSceneChangeCandidates(candidates, metrics, settings);
        AddFadeCandidates(candidates, metrics, settings);
        AddPeriodicCandidates(candidates, metrics, settings);

        await AttachImagesAsync(candidates, video, samples, cancellationToken);

        foreach (var candidate in candidates)
        {
            var metric = metrics.FirstOrDefault(m => Math.Abs(m.TimestampSeconds - candidate.TimestampSeconds) < 0.01);
            if (metric is not null)
            {
                candidate.QualityScore = FrameMetrics.ComputeQualityScore(metric, settings.EnableBlurFiltering);
                candidate.PerceptualHash = metric.PerceptualHash;
                candidate.MeanLuminance = metric.MeanLuminance;
                candidate.Sharpness = metric.Sharpness;
                candidate.EdgeDensity = metric.EdgeDensity;
            }
        }

        ApplyLoadingPenalties(candidates, metrics, settings);

        var deduped = DuplicateRemover.RemoveDuplicates(candidates, settings);
        var capped = FrameCapper.ApplyCap(deduped, settings);

        foreach (var m in metrics)
        {
            m.ThumbnailMat?.Dispose();
        }

        logger?.LogInformation("Selected {Count} frames for {Video}", capped.Count, video.FileName);
        return capped.OrderBy(c => c.TimestampSeconds).ToList();
    }

    private async Task<List<(double Timestamp, byte[] Data)>> SampleVideoAsync(
        VideoInfo video,
        double interval,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        return await frameGrabber.SampleFramesAsync(video, interval, progress, cancellationToken);
    }

    private static List<FrameCandidate> BuildAnchorCandidates(VideoInfo video, List<FrameMetricsData> metrics)
    {
        var lastTs = Math.Max(0, video.DurationSeconds - (1.0 / Math.Max(video.FrameRate, 1)));
        var middleTs = video.DurationSeconds / 2.0;

        return
        [
            CreateCandidate(0, FrameType.ExactFirst, "Required first frame"),
            CreateCandidate(middleTs, FrameType.Middle, "Middle timeline frame"),
            CreateCandidate(lastTs, FrameType.ExactLast, "Required last frame")
        ];
    }

    private static void AddSceneChangeCandidates(
        List<FrameCandidate> candidates,
        List<FrameMetricsData> metrics,
        ExtractionSettings settings)
    {
        for (var i = 1; i < metrics.Count; i++)
        {
            if (SceneDetector.IsSceneChange(metrics[i], metrics[i - 1], settings, out var diff))
            {
                if (candidates.Any(c => Math.Abs(c.TimestampSeconds - metrics[i].TimestampSeconds) < settings.MinTimeBetweenFramesSeconds))
                {
                    continue;
                }

                candidates.Add(CreateCandidate(
                    metrics[i].TimestampSeconds,
                    FrameType.SceneChange,
                    "Major visual change detected",
                    diff));
            }
        }
    }

    private static void AddFadeCandidates(
        List<FrameCandidate> candidates,
        List<FrameMetricsData> metrics,
        ExtractionSettings settings)
    {
        var (firstVisible, lastVisible) = FadeDetector.Detect(metrics, settings.FadeDetectionSensitivity);
        if (firstVisible is not null && !HasNear(candidates, firstVisible.Value, 0.2))
        {
            candidates.Add(CreateCandidate(firstVisible.Value, FrameType.FirstVisible,
                "First fully visible frame after fade-in"));
        }

        if (lastVisible is not null && !HasNear(candidates, lastVisible.Value, 0.2))
        {
            candidates.Add(CreateCandidate(lastVisible.Value, FrameType.LastVisible,
                "Last fully visible frame before fade-out"));
        }
    }

    private static void AddPeriodicCandidates(
        List<FrameCandidate> candidates,
        List<FrameMetricsData> metrics,
        ExtractionSettings settings)
    {
        if (metrics.Count < 2)
        {
            return;
        }

        var selectedTimes = candidates.Select(c => c.TimestampSeconds).OrderBy(t => t).ToList();
        for (var i = 0; i < selectedTimes.Count - 1; i++)
        {
            var gap = selectedTimes[i + 1] - selectedTimes[i];
            if (gap <= settings.PeriodicSamplingIntervalSeconds)
            {
                continue;
            }

            var midpoint = selectedTimes[i] + gap / 2.0;
            var regionMetrics = metrics.Where(m => m.TimestampSeconds >= selectedTimes[i] && m.TimestampSeconds <= selectedTimes[i + 1]).ToList();
            if (regionMetrics.Count < 2)
            {
                continue;
            }

            var hashVariance = ComputeHashVariance(regionMetrics);
            if (hashVariance > 0.05)
            {
                continue;
            }

            if (HasNear(candidates, midpoint, settings.MinTimeBetweenFramesSeconds))
            {
                continue;
            }

            candidates.Add(CreateCandidate(midpoint, FrameType.Periodic,
                "Periodic timeline coverage for stable region"));
        }
    }

    private static double ComputeHashVariance(List<FrameMetricsData> metrics)
    {
        if (metrics.Count < 2)
        {
            return 0;
        }

        var distances = new List<double>();
        for (var i = 1; i < metrics.Count; i++)
        {
            distances.Add(FrameMetrics.HammingDistance(metrics[i].PerceptualHash, metrics[i - 1].PerceptualHash) / 64.0);
        }

        var avg = distances.Average();
        return distances.Sum(d => Math.Abs(d - avg)) / distances.Count;
    }

    private static void ApplyLoadingPenalties(
        List<FrameCandidate> candidates,
        List<FrameMetricsData> metrics,
        ExtractionSettings settings)
    {
        foreach (var candidate in candidates.Where(c => !c.IsProtected))
        {
            var later = metrics.Where(m =>
                m.TimestampSeconds > candidate.TimestampSeconds &&
                m.TimestampSeconds <= candidate.TimestampSeconds + 2.0).ToList();

            if (later.Count == 0)
            {
                continue;
            }

            var currentMetric = metrics.FirstOrDefault(m => Math.Abs(m.TimestampSeconds - candidate.TimestampSeconds) < 0.05);
            if (currentMetric is null)
            {
                continue;
            }

            if (later.Any(l => l.EdgeDensity > currentMetric.EdgeDensity * 1.25))
            {
                candidate.QualityScore *= 0.6;
                candidate.Reason += " (partial UI state)";
            }
        }
    }

    private async Task AttachImagesAsync(
        List<FrameCandidate> candidates,
        VideoInfo video,
        List<(double Timestamp, byte[] Data)> samples,
        CancellationToken cancellationToken)
    {
        foreach (var candidate in candidates)
        {
            var sample = samples.FirstOrDefault(s => Math.Abs(s.Timestamp - candidate.TimestampSeconds) < 0.05);
            if (sample.Data is { Length: > 0 })
            {
                candidate.ImageData = sample.Data;
                using var mat = Mat.FromImageData(sample.Data, ImreadModes.Color);
                candidate.Width = mat.Width;
                candidate.Height = mat.Height;
            }
            else
            {
                candidate.ImageData = await frameGrabber.GrabFrameAsync(
                    video.FilePath, candidate.TimestampSeconds, video.RotationDegrees, cancellationToken);
                using var mat = Mat.FromImageData(candidate.ImageData, ImreadModes.Color);
                candidate.Width = mat.Width;
                candidate.Height = mat.Height;
            }
        }
    }

    private static FrameCandidate CreateCandidate(
        double timestamp,
        FrameType type,
        string reason,
        double? visualDiff = null) => new()
    {
        TimestampSeconds = Math.Max(0, timestamp),
        Type = type,
        Reason = reason,
        VisualDifferenceScore = visualDiff
    };

    private static bool HasNear(IEnumerable<FrameCandidate> candidates, double timestamp, double tolerance) =>
        candidates.Any(c => Math.Abs(c.TimestampSeconds - timestamp) < tolerance);
}
