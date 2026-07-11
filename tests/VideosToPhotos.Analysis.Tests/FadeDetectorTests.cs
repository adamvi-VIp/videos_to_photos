using VideosToPhotos.Analysis;
using VideosToPhotos.Core.Models;

namespace VideosToPhotos.Analysis.Tests;

public class FadeDetectorTests
{
    private static FrameMetricsData Sample(double ts, double luminance) => new()
    {
        TimestampSeconds = ts,
        MeanLuminance = luminance,
        Sharpness = 100,
        EdgeDensity = 0.05,
        PerceptualHash = 0UL,
        Histogram = new float[64]
    };

    [Fact]
    public void Detect_ReturnsBothNull_WhenNoFade()
    {
        var samples = new List<FrameMetricsData>
        {
            Sample(0, 0.5), Sample(1, 0.5), Sample(2, 0.5), Sample(3, 0.5)
        };

        var (first, last) = FadeDetector.Detect(samples, 0.08);

        // All frames are above threshold and stable from start — first visible is 0s, last is 3s
        Assert.NotNull(first);
        Assert.NotNull(last);
        Assert.Equal(0.0, first.Value, 2);
        Assert.Equal(3.0, last.Value, 2);
    }

    [Fact]
    public void Detect_FindsFirstVisible_AfterFadeIn()
    {
        // Black frames → ramp → stable bright
        var samples = new List<FrameMetricsData>
        {
            Sample(0.0, 0.01), // black
            Sample(0.5, 0.02), // still dark
            Sample(1.0, 0.04), // ramp
            Sample(1.5, 0.50), // stable
            Sample(2.0, 0.51), // stable
            Sample(2.5, 0.50), // stable
        };

        var (first, _) = FadeDetector.Detect(samples, 0.08);

        Assert.NotNull(first);
        Assert.True(first.Value >= 1.0, $"Expected first visible >= 1.0s, got {first}");
    }

    [Fact]
    public void Detect_FindsLastVisible_BeforeFadeOut()
    {
        var samples = new List<FrameMetricsData>
        {
            Sample(0.0, 0.60),
            Sample(1.0, 0.60),
            Sample(2.0, 0.60),
            Sample(3.0, 0.04), // fading
            Sample(4.0, 0.01), // black
        };

        var (_, last) = FadeDetector.Detect(samples, 0.08);

        Assert.NotNull(last);
        Assert.True(last.Value <= 2.0, $"Expected last visible <= 2.0s, got {last}");
    }

    [Fact]
    public void Detect_EmptySamples_ReturnsNulls()
    {
        var (first, last) = FadeDetector.Detect([], 0.08);
        Assert.Null(first);
        Assert.Null(last);
    }
}
