using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using VideosToPhotos.Core.Models;

namespace VideosToPhotos.Video;

public sealed class VideoProber(ILogger<VideoProber>? logger = null)
{
    public async Task<VideoInfo> ProbeAsync(string filePath, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException("Video file not found.", filePath);
        }

        var escaped = EscapePath(filePath);
        var args = $"-v quiet -print_format json -show_format -show_streams -select_streams v:0 \"{escaped}\"";
        var (exitCode, output, error) = await FFmpegPaths.RunProcessAsync(FFmpegPaths.FFprobeExecutable, args, cancellationToken);

        if (exitCode != 0 || string.IsNullOrWhiteSpace(output))
        {
            logger?.LogWarning("ffprobe failed for {File}: {Error}", filePath, error);
            throw new InvalidOperationException($"Unable to probe video '{Path.GetFileName(filePath)}': {TrimError(error)}");
        }

        using var doc = JsonDocument.Parse(output);
        var root = doc.RootElement;
        var format = root.GetProperty("format");
        var stream = root.GetProperty("streams")[0];

        var duration = ParseDouble(format, "duration");
        var width = stream.TryGetProperty("width", out var w) ? w.GetInt32() : 0;
        var height = stream.TryGetProperty("height", out var h) ? h.GetInt32() : 0;
        var codec = stream.TryGetProperty("codec_name", out var c) ? c.GetString() ?? "unknown" : "unknown";

        var (fps, isVfr) = ParseFrameRate(stream);
        var rotation = ParseRotation(stream);

        return new VideoInfo
        {
            FilePath = filePath,
            FileName = Path.GetFileName(filePath),
            FileSizeBytes = new FileInfo(filePath).Length,
            DurationSeconds = duration,
            Width = width,
            Height = height,
            FrameRate = fps,
            IsVariableFrameRate = isVfr,
            RotationDegrees = rotation,
            Codec = codec
        };
    }

    private static (double Fps, bool IsVfr) ParseFrameRate(JsonElement stream)
    {
        var avg = ParseRational(stream, "avg_frame_rate");
        var r = ParseRational(stream, "r_frame_rate");
        if (avg <= 0 && r > 0)
        {
            avg = r;
        }

        if (avg <= 0)
        {
            avg = 30;
        }

        var isVfr = Math.Abs(avg - r) > 0.5 && r > 0;
        return (avg, isVfr);
    }

    private static int ParseRotation(JsonElement stream)
    {
        if (stream.TryGetProperty("tags", out var tags) &&
            tags.TryGetProperty("rotate", out var rotateEl) &&
            int.TryParse(rotateEl.GetString(), out var rotate))
        {
            return rotate;
        }

        if (stream.TryGetProperty("side_data_list", out var sideData))
        {
            foreach (var item in sideData.EnumerateArray())
            {
                if (item.TryGetProperty("rotation", out var rot))
                {
                    return (int)Math.Round(rot.GetDouble());
                }
            }
        }

        return 0;
    }

    private static double ParseRational(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var valueEl))
        {
            return 0;
        }

        var text = valueEl.GetString();
        if (string.IsNullOrWhiteSpace(text) || text == "0/0")
        {
            return 0;
        }

        var parts = text.Split('/');
        if (parts.Length == 2 &&
            double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var num) &&
            double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var den) &&
            den != 0)
        {
            return num / den;
        }

        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var direct) ? direct : 0;
    }

    private static double ParseDouble(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) &&
        double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var result)
            ? result
            : 0;

    private static string EscapePath(string path) => path.Replace("\"", "\\\"");

    private static string TrimError(string error)
    {
        if (string.IsNullOrWhiteSpace(error))
        {
            return "Unknown ffprobe error.";
        }

        var lines = error.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return lines.LastOrDefault()?.Trim() ?? error.Trim();
    }
}
