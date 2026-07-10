using System.Text;
using System.Text.RegularExpressions;

namespace VideosToPhotos.Output;

public static partial class PathHelper
{
    public static string SanitizeFolderName(string name)
    {
        var withoutExt = Path.GetFileNameWithoutExtension(name);
        var sanitized = InvalidChars().Replace(withoutExt, "_").Trim('.', ' ');
        return string.IsNullOrWhiteSpace(sanitized) ? "video" : sanitized;
    }

    public static string EnsureUniqueDirectory(string parent, string folderName)
    {
        var candidate = Path.Combine(parent, folderName);
        if (!Directory.Exists(candidate))
        {
            Directory.CreateDirectory(ToLongPath(candidate));
            return candidate;
        }

        var index = 2;
        while (true)
        {
            var next = Path.Combine(parent, $"{folderName}-{index}");
            if (!Directory.Exists(next))
            {
                Directory.CreateDirectory(ToLongPath(next));
                return next;
            }

            index++;
        }
    }

    public static string ToLongPath(string path)
    {
        if (path.StartsWith(@"\\?\"))
        {
            return path;
        }

        var full = Path.GetFullPath(path);
        return full.StartsWith(@"\\") ? full : @"\\?\" + full;
    }

    public static void EnsureWritableDirectory(string path)
    {
        Directory.CreateDirectory(ToLongPath(path));
        var probe = Path.Combine(path, $".write-test-{Guid.NewGuid():N}");
        File.WriteAllText(probe, "ok");
        File.Delete(probe);
    }

    [GeneratedRegex(@"[<>:""/\\|?*]")]
    private static partial Regex InvalidChars();
}
