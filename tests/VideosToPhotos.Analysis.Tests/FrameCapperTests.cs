using VideosToPhotos.Analysis;
using VideosToPhotos.Core.Models;

namespace VideosToPhotos.Analysis.Tests;

public class FrameCapperTests
{
    private static ExtractionSettings Settings(int max, int min = 1) => new()
    {
        MaxFramesPerVideo = max,
        MinFramesPerVideo = min
    };

    private static FrameCandidate Mk(double ts, FrameType type, double quality = 0.8) => new()
    {
        TimestampSeconds = ts,
        Type = type,
        Reason = "test",
        QualityScore = quality
    };

    [Fact]
    public void ApplyCap_BelowMax_ReturnsAll()
    {
        var list = new List<FrameCandidate>
        {
            Mk(0, FrameType.ExactFirst),
            Mk(5, FrameType.Middle),
            Mk(10, FrameType.ExactLast)
        };

        var result = FrameCapper.ApplyCap(list, Settings(30));

        Assert.Equal(3, result.Count);
    }

    [Fact]
    public void ApplyCap_NeverDropsProtectedFrames()
    {
        var list = new List<FrameCandidate>
        {
            Mk(0, FrameType.ExactFirst, quality: 0.1),
            Mk(5, FrameType.Middle, quality: 0.1),
            Mk(10, FrameType.ExactLast, quality: 0.1),
        };
        // Add many low-priority frames
        for (var i = 1; i < 20; i++)
        {
            list.Add(Mk(i * 0.5, FrameType.Periodic, quality: 0.5));
        }

        var result = FrameCapper.ApplyCap(list, Settings(max: 5));

        // All 3 protected must survive
        Assert.Contains(result, c => c.Type == FrameType.ExactFirst);
        Assert.Contains(result, c => c.Type == FrameType.Middle);
        Assert.Contains(result, c => c.Type == FrameType.ExactLast);
        Assert.True(result.Count <= 5, $"Cap exceeded: {result.Count}");
    }

    [Fact]
    public void ApplyCap_PreferHighPriorityOverLow()
    {
        var list = new List<FrameCandidate>
        {
            Mk(0, FrameType.ExactFirst),
            Mk(5, FrameType.SceneChange, quality: 0.9),
            Mk(6, FrameType.Periodic, quality: 0.3),
            Mk(10, FrameType.ExactLast),
        };

        // Cap to 3 — should keep anchors + SceneChange, drop Periodic
        var result = FrameCapper.ApplyCap(list, Settings(max: 3));

        Assert.Equal(3, result.Count);
        Assert.DoesNotContain(result, c => c.Type == FrameType.Periodic);
    }

    [Fact]
    public void ApplyCap_ResultIsChronological()
    {
        var list = new List<FrameCandidate>
        {
            Mk(10, FrameType.ExactLast),
            Mk(0, FrameType.ExactFirst),
            Mk(5, FrameType.Middle),
        };

        var result = FrameCapper.ApplyCap(list, Settings(max: 30));

        for (var i = 1; i < result.Count; i++)
        {
            Assert.True(result[i].TimestampSeconds >= result[i - 1].TimestampSeconds);
        }
    }
}
