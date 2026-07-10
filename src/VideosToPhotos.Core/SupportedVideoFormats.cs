namespace VideosToPhotos.Core;

public static class SupportedVideoFormats
{
    public static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mov", ".avi", ".mkv", ".webm", ".m4v"
    };

    public static bool IsSupported(string path) =>
        Extensions.Contains(Path.GetExtension(path));
}
