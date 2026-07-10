using VideosToPhotos.Core.Models;

namespace VideosToPhotos.Analysis;

public static class SceneDetector
{
    public static bool IsSceneChange(
        FrameMetricsData current,
        FrameMetricsData previous,
        ExtractionSettings settings,
        out double differenceScore)
    {
        var hashDist = FrameMetrics.HammingDistance(current.PerceptualHash, previous.PerceptualHash);
        var hashNorm = hashDist / 64.0;
        var histDist = FrameMetrics.HistogramDistance(current.Histogram, previous.Histogram);

        double ssim = 1.0;
        if (current.ThumbnailMat is not null && previous.ThumbnailMat is not null)
        {
            ssim = FrameMetrics.ComputeSsim(current.ThumbnailMat, previous.ThumbnailMat);
        }

        var edgeJump = Math.Abs(current.EdgeDensity - previous.EdgeDensity);
        var sensitivity = settings.SceneChangeSensitivity;

        differenceScore = Math.Max(hashNorm, Math.Max(histDist, 1.0 - ssim));
        if (settings.Preset == ExtractionPreset.UiDesignAnalysis)
        {
            differenceScore = Math.Max(differenceScore, edgeJump * 2.0);
        }

        return hashNorm > sensitivity
            || histDist > sensitivity
            || ssim < 1.0 - sensitivity
            || (settings.Preset == ExtractionPreset.UiDesignAnalysis && edgeJump > sensitivity * 0.5);
    }
}
