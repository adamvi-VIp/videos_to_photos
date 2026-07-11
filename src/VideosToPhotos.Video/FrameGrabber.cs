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
            var escapedVideo = videoPath.Replace("\"", "\\\"");
            var escapedOut = tempFile.Replace("\"", "\\\"");
            var formatFilter = "format=yuvj420p";

            async Task<(int ExitCode, string Error)> TryGrabAsync(double timestamp)
            {
                var ts = timestamp.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
                var filter = string.IsNullOrEmpty(vf) ? formatFilter : $"{vf},{formatFilter}";
                var args = $"-hide_banner -loglevel error -ss {ts} -i \"{escapedVideo}\" -frames:v 1 -q:v 2 -vf \"{filter}\" -y \"{escapedOut}\"";
                var (exitCode, _, error) = await FFmpegPaths.RunProcessAsync(
                    FFmpegPaths.FFmpegExecutable, args, cancellationToken);
                return (exitCode, error);
            }

            var (exitCode, error) = await TryGrabAsync(timestampSeconds);
            if ((exitCode != 0 || !File.Exists(tempFile)) && timestampSeconds > 0)
            {
                if (File.Exists(tempFile)) File.Delete(tempFile);
                (exitCode, error) = await TryGrabAsync(Math.Max(0, timestampSeconds - 0.1));
            }

            if (exitCode != 0 || !File.Exists(tempFile))
            {
                var ts = timestampSeconds.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
                var detail = string.IsNullOrWhiteSpace(error) ? "FFmpeg produced no image." : error.Trim();
                throw new InvalidOperationException($"Failed to grab frame at {ts}s: {detail}");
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

        if (intervalSeconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(intervalSeconds), "Frame interval must be greater than zero.");
        }

        var timestamps = new List<double>();
        var lastTimestamp = Math.Max(0, video.DurationSeconds - (1.0 / Math.Max(video.FrameRate, 1)));
        for (var t = 0.0; t < lastTimestamp; t += intervalSeconds)
        {
            timestamps.Add(t);
        }

        if (timestamps.Count == 0 || Math.Abs(timestamps[^1] - lastTimestamp) > 0.000001)
        {
            timestamps.Add(lastTimestamp);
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
