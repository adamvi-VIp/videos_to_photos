using VideosToPhotos.Analysis;

namespace VideosToPhotos.Analysis.Tests;

public class ScanIntervalTests
{
    [Theory]
    [InlineData(3.0, 0.5)]       // < 5s → 0.5s
    [InlineData(4.9, 0.5)]
    [InlineData(5.0, 1.0)]       // 5–15s → 1s
    [InlineData(14.9, 1.0)]
    [InlineData(15.0, 2.0)]      // 15–60s → 2s
    [InlineData(59.9, 2.0)]
    [InlineData(60.0, 5.0)]      // 1–5 min → 5s
    [InlineData(299.9, 5.0)]
    [InlineData(300.0, 7.5)]     // > 5 min → min(15, dur/40)  300/40=7.5
    [InlineData(600.0, 15.0)]    // 600/40=15 → capped at 15
    public void GetScanInterval_ReturnsCorrectInterval(double durationSeconds, double expectedInterval)
    {
        var interval = ScanIntervalCalculator.GetScanInterval(durationSeconds);
        Assert.Equal(expectedInterval, interval, precision: 2);
    }

    [Theory]
    [InlineData(3.0, 4)]
    [InlineData(10.0, 6)]
    [InlineData(30.0, 12)]
    [InlineData(120.0, 22)]
    [InlineData(600.0, 30)]
    public void EstimateTargetFrameCount_ReturnsCorrectCount(double durationSeconds, int expectedCount)
    {
        var count = ScanIntervalCalculator.EstimateTargetFrameCount(durationSeconds);
        Assert.Equal(expectedCount, count);
    }
}
