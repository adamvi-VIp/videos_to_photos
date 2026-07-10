using System.Text.Json;
using System.Text.Json.Serialization;
using VideosToPhotos.Core.Models;

namespace VideosToPhotos.Output;

public static class FrameFileNaming
{
    public static string BuildFileName(int index, FrameType type, ImageOutputFormat format)
    {
        var ext = format switch
        {
            ImageOutputFormat.Png => "png",
            ImageOutputFormat.Webp => "webp",
            _ => "jpg"
        };

        var suffix = type switch
        {
            FrameType.ExactFirst => "first_exact",
            FrameType.FirstVisible => "first_visible",
            FrameType.Middle => "middle",
            FrameType.SceneChange => "scene",
            FrameType.Periodic => "periodic",
            FrameType.LastVisible => "last_visible",
            FrameType.ExactLast => "last_exact",
            _ => "frame"
        };

        return $"{index:0000}_{suffix}.{ext}";
    }

    public static string ToManifestType(FrameType type) => type switch
    {
        FrameType.ExactFirst => "exact-first",
        FrameType.FirstVisible => "first-visible",
        FrameType.Middle => "middle",
        FrameType.SceneChange => "scene-change",
        FrameType.Periodic => "periodic",
        FrameType.LastVisible => "last-visible",
        FrameType.ExactLast => "exact-last",
        _ => "other"
    };
}

public static class ManifestWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static VideoManifest BuildManifest(VideoInfo video, IReadOnlyList<ExportedFrame> frames)
    {
        return new VideoManifest
        {
            Video = video.FileName,
            DurationSeconds = video.DurationSeconds,
            Resolution = video.Resolution,
            FrameRate = video.FrameRate,
            ExtractionDate = DateTimeOffset.Now,
            TotalExtractedFrames = frames.Count,
            Frames = frames.Select(f => new ManifestFrameEntry
            {
                File = f.FileName,
                TimestampSeconds = f.Candidate.TimestampSeconds,
                Type = FrameFileNaming.ToManifestType(f.Candidate.Type),
                Reason = f.Candidate.Reason,
                QualityScore = f.Candidate.QualityScore,
                VisualDifferenceScore = f.Candidate.VisualDifferenceScore
            }).ToList()
        };
    }

    public static async Task WriteAsync(string outputDirectory, VideoManifest manifest, CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(outputDirectory, "manifest.json");
        var json = JsonSerializer.Serialize(manifest, JsonOptions);
        await File.WriteAllTextAsync(path, json, cancellationToken);
    }
}
