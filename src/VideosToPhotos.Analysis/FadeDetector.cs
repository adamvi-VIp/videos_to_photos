using VideosToPhotos.Core.Models;

namespace VideosToPhotos.Analysis;

public static class FadeDetector
{
    public static (double? FirstVisible, double? LastVisible) Detect(
        IReadOnlyList<FrameMetricsData> samples,
        double fadeSensitivity)
    {
        if (samples.Count == 0)
        {
            return (null, null);
        }

        var threshold = Math.Clamp(fadeSensitivity, 0.02, 0.3);
        var stableDelta = threshold * 0.5;
        const int stableCount = 2;

        double? firstVisible = null;
        for (var i = 0; i < samples.Count; i++)
        {
            if (samples[i].MeanLuminance < threshold)
            {
                continue;
            }

            if (IsStable(samples, i, stableCount, stableDelta))
            {
                firstVisible = samples[i].TimestampSeconds;
                break;
            }
        }

        double? lastVisible = null;
        for (var i = samples.Count - 1; i >= 0; i--)
        {
            if (samples[i].MeanLuminance < threshold)
            {
                continue;
            }

            if (IsStable(samples, i, stableCount, stableDelta, forward: false))
            {
                lastVisible = samples[i].TimestampSeconds;
                break;
            }
        }

        return (firstVisible, lastVisible);
    }

    private static bool IsStable(
        IReadOnlyList<FrameMetricsData> samples,
        int index,
        int count,
        double delta,
        bool forward = true)
    {
        var baseLum = samples[index].MeanLuminance;
        var step = forward ? 1 : -1;
        for (var c = 1; c <= count; c++)
        {
            var next = index + c * step;
            if (next < 0 || next >= samples.Count)
            {
                return false;
            }

            if (Math.Abs(samples[next].MeanLuminance - baseLum) > delta)
            {
                return false;
            }
        }

        return true;
    }
}
