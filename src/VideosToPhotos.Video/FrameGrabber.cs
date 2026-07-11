using Microsoft.Extensions.Logging;
using VideosToPhotos.Core.Models;

namespace VideosToPhotos.Video;

public sealed class FrameGrabber(ILogger<FrameGrabber>? logger = null)
{
    public async Task<byte[]> GrabFrameAsync(
        string videoPath,
        double timestampSeconds,
        int rotationDegrees,
        CancellationToken cancellationToken = default)
    {
        var tempFile = Path.Combine(Path.GetTempPath(), "VideosToPhotos", Guid.NewGuid().ToString("N") + ".jpg");
        Directory.CreateDirectory(Path.GetDirectoryName(tempFile)!);

        try
        {
            var vf = BuildVideoFilter(rotationDegrees);
            var ts = timestampSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            var escapedVideo = videoPath.Replace("\"", "\\\"");
            var escapedOut = tempFile.Replace("\"", "\\\"");

            var args = $"-hide_banner -loglevel error -ss {ts} -i \"{escapedVideo}\" -frames:v 1 -q:v 2";

            // Always convert to full-range JPEG YUV so the MJPEG encoder works with
            // any source pixel format (limited-range yuv420p would otherwise cause
            // "Non full-range YUV is non-standard" errors).
            var formatFilter = "format=yuvj420p";
            if (!string.IsNullOrEmpty(vf))
            {
                args += $" -vf \"{vf},{formatFilter}\"";
            }
            else
            {
                args += $" -vf \"{formatFilter}\"";
            }

            args += $" -y \"{escapedOut}\"";

            var (exitCode, _, error) = await FFmpegPaths.RunProcessAsync(FFmpegPaths.FFmpegExecutable, args, cancellationToken);
            if (exitCode != 0 || !File.Exists(tempFile))
            {
                throw new InvalidOperationException($"Failed to grab frame at {ts}s: {error.Trim()}");
            }

            return await File.ReadAllBytesAsync(tempFile, cancellationToken);
        }
        finally
        {
            try
            {
                if (File.Exists(tempFile))
                {
                    File.Delete(tempFile);
                }
            }
            catch (Exception ex)
            {
                logger?.LogDebug(ex, "Failed to delete temp frame file");
            }
        }
    }

    public async Task<List<(double Timestamp, byte[] Data)>> SampleFramesAsync(
        VideoInfo video,
        double intervalSeconds,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var results = new List<(double Timestamp, byte[] Data)>();
        if (video.DurationSeconds <= 0)
        {
            return results;
        }

        var timestamps = new List<double>();
        for (var t = 0.0; t <= video.DurationSeconds; t += intervalSeconds)
        {
            timestamps.Add(Math.Min(t, Math.Max(0, video.DurationSeconds - 0.001)));
        }

        if (timestamps.Count == 0 || timestamps[^1] < video.DurationSeconds - 0.01)
        {
            timestamps.Add(Math.Max(0, video.DurationSeconds - (1.0 / Math.Max(video.FrameRate, 1))));
        }

        for (var i = 0; i < timestamps.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var data = await GrabFrameAsync(video.FilePath, timestamps[i], video.RotationDegrees, cancellationToken);
            results.Add((timestamps[i], data));
            progress?.Report((i + 1.0) / timestamps.Count);
        }

        return results;
    }

    private static string BuildVideoFilter(int rotationDegrees) => rotationDegrees switch
    {
        90 => "transpose=1",
        180 => "transpose=1,transpose=1",
        270 => "transpose=2",
        -90 => "transpose=2",
        -270 => "transpose=1",
        _ => string.Empty
    };
}
