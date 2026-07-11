namespace VideosToPhotos.Video;

public static class FFmpegPaths
{
    private static string? _ffmpegPath;
    private static string? _ffprobePath;

    public static string FFmpegExecutable => _ffmpegPath ??= Resolve("ffmpeg.exe");
    public static string FFprobeExecutable => _ffprobePath ??= Resolve("ffprobe.exe");

    public static bool IsAvailable()
    {
        try
        {
            return File.Exists(FFmpegExecutable) && File.Exists(FFprobeExecutable);
        }
        catch
        {
            return false;
        }
    }

    public static async Task<(bool Ok, string Message)> HealthCheckAsync(CancellationToken cancellationToken = default)
    {
        if (!IsAvailable())
        {
            return (false, $"FFmpeg not found. Expected at: {FFmpegExecutable}");
        }

        var (exitCode, output, error) = await RunProcessAsync(FFmpegExecutable, "-version", cancellationToken);
        if (exitCode != 0)
        {
            return (false, $"FFmpeg failed health check: {error}");
        }

        var versionLine = output.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "unknown";
        return (true, versionLine.Trim());
    }

    public static async Task<(int ExitCode, string Output, string Error)> RunProcessAsync(
        string executable,
        string arguments,
        CancellationToken cancellationToken = default)
    {
        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = executable,
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8
        };

        using var process = new System.Diagnostics.Process { StartInfo = psi };
        process.Start();
        var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        return (process.ExitCode, await outputTask, await errorTask);
    }

    private static string Resolve(string fileName)
    {
        var candidates = new List<string>();

        var baseDir = AppContext.BaseDirectory;
        candidates.Add(Path.Combine(baseDir, "ffmpeg", "win-x64", fileName));
        candidates.Add(Path.Combine(baseDir, fileName));

        var repoRoot = FindRepoRoot();
        if (repoRoot is not null)
        {
            candidates.Add(Path.Combine(repoRoot, "Assets", "ffmpeg", "win-x64", fileName));
        }

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            candidates.Add(Path.Combine(dir.Trim(), fileName));
        }

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return candidates[0];
    }

    private static string? FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "VideosToPhotos.sln")) ||
                File.Exists(Path.Combine(dir.FullName, "VideosToPhotos.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        return null;
    }
}
