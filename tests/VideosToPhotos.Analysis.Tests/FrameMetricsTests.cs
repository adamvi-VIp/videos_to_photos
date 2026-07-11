using VideosToPhotos.Analysis;

namespace VideosToPhotos.Analysis.Tests;

public class FrameMetricsTests
{
    [Fact]
    public void HammingDistance_SameHash_ReturnsZero()
    {
        Assert.Equal(0, FrameMetrics.HammingDistance(0xDEADBEEF, 0xDEADBEEF));
    }

    [Fact]
    public void HammingDistance_AllBitsDifferent_Returns64()
    {
        Assert.Equal(64, FrameMetrics.HammingDistance(0UL, ulong.MaxValue));
    }

    [Fact]
    public void HammingDistance_OneBitDifferent_Returns1()
    {
        Assert.Equal(1, FrameMetrics.HammingDistance(0b0001UL, 0b0000UL));
    }

    [Fact]
    public void HammingDistance_IsSymmetric()
    {
        ulong a = 0x123456789ABCDEF0;
        ulong b = 0xFEDCBA9876543210;
        Assert.Equal(FrameMetrics.HammingDistance(a, b), FrameMetrics.HammingDistance(b, a));
    }

    [Fact]
    public void HistogramDistance_IdenticalHistograms_ReturnsZero()
    {
        var h = Enumerable.Range(0, 64).Select(_ => 1f / 64).ToArray();
        var dist = FrameMetrics.HistogramDistance(h, h);
        Assert.Equal(0.0, dist, precision: 5);
    }

    [Fact]
    public void HistogramDistance_EmptyArrays_ReturnsOne()
    {
        var dist = FrameMetrics.HistogramDistance([], []);
        Assert.Equal(1.0, dist, precision: 5);
    }

    [Fact]
    public void HistogramDistance_CompletelyDifferent_ReturnsNonZero()
    {
        var a = new float[64];
        var b = new float[64];
        a[0] = 1.0f;  // all mass at bin 0
        b[63] = 1.0f; // all mass at bin 63
        var dist = FrameMetrics.HistogramDistance(a, b);
        Assert.True(dist > 0.4, $"Expected significant distance, got {dist}");
    }

    [Fact]
    public void ComputeQualityScore_SharpBrightFrame_ScoresHigh()
    {
        var metrics = new FrameMetricsData
        {
            TimestampSeconds = 0,
            MeanLuminance = 0.5,    // not extreme
            Sharpness = 600,        // very sharp (> 500 normalised cap)
            EdgeDensity = 0.1,
            PerceptualHash = 0,
            Histogram = new float[64]  // all zeros → peak = 0 (no penalty)
        };

        var score = FrameMetrics.ComputeQualityScore(metrics, enableBlurFiltering: true);
        Assert.True(score >= 0.8, $"Expected high quality score, got {score}");
    }

    [Fact]
    public void ComputeQualityScore_VeryDarkFrame_ScoresLow()
    {
        var metrics = new FrameMetricsData
        {
            TimestampSeconds = 0,
            MeanLuminance = 0.02,   // near black
            Sharpness = 10,         // blurry
            EdgeDensity = 0.0,
            PerceptualHash = 0,
            Histogram = new float[64]
        };

        var score = FrameMetrics.ComputeQualityScore(metrics, enableBlurFiltering: true);
        Assert.True(score < 0.4, $"Expected low quality score, got {score}");
    }
}
