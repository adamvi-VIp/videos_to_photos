namespace VideosToPhotos.Core.Models;

public sealed class VideoInfo
{
    public required string FilePath { get; init; }
    public required string FileName { get; init; }
    public long FileSizeBytes { get; init; }
    public double DurationSeconds { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public double FrameRate { get; init; }
    public bool IsVariableFrameRate { get; init; }
    public int RotationDegrees { get; init; }
    public string Codec { get; init; } = string.Empty;
    public string Resolution => $"{Width}x{Height}";
}
