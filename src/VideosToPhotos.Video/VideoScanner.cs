using VideosToPhotos.Core;

namespace VideosToPhotos.Video;

public static class VideoScanner
{
    public static IReadOnlyList<string> FindVideos(
        string inputFolder,
        bool recursive,
        bool preserveStructure = false)
    {
        if (!Directory.Exists(inputFolder))
        {
            return [];
        }

        var option = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
        return Directory.EnumerateFiles(inputFolder, "*.*", option)
            .Where(SupportedVideoFormats.IsSupported)
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static IReadOnlyList<string> FindVideosFromPaths(IEnumerable<string> paths)
    {
        var results = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            if (File.Exists(path) && SupportedVideoFormats.IsSupported(path))
            {
                results.Add(Path.GetFullPath(path));
            }
            else if (Directory.Exists(path))
            {
                foreach (var video in FindVideos(path, recursive: true))
                {
                    results.Add(video);
                }
            }
        }

        return results.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
