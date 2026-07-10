namespace VideosToPhotos.Core.Models;

public sealed class FrameCandidate
{
    public required double TimestampSeconds { get; init; }
    public FrameType Type { get; set; }
    public string Reason { get; set; } = string.Empty;
    public double QualityScore { get; set; } = 1.0;
    public double? VisualDifferenceScore { get; set; }
    public ulong PerceptualHash { get; set; }
    public double MeanLuminance { get; set; }
    public double Sharpness { get; set; }
    public double EdgeDensity { get; set; }
    public byte[]? ImageData { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public bool IsProtected => Type is FrameType.ExactFirst or FrameType.ExactLast or FrameType.Middle
        or FrameType.FirstVisible or FrameType.LastVisible;

    public int Priority => Type switch
    {
        FrameType.ExactFirst => 100,
        FrameType.ExactLast => 99,
        FrameType.FirstVisible => 98,
        FrameType.LastVisible => 97,
        FrameType.Middle => 96,
        FrameType.SceneChange => 80,
        FrameType.Periodic => 50,
        _ => 40
    };
}
