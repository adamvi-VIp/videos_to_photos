using VideosToPhotos.Analysis;
using VideosToPhotos.Core.Models;

namespace VideosToPhotos.Analysis.Tests;

public class DuplicateRemoverTests
{
    private static ExtractionSettings DefaultSettings() => new()
    {
        MinTimeBetweenFramesSeconds = 0.5,
        DuplicateSimilarityThreshold = 0.90
    };

    private static FrameCandidate Candidate(double ts, FrameType type, ulong hash, double quality = 0.8) => new()
    {
        TimestampSeconds = ts,
        Type = type,
        Reason = "test",
        QualityScore = quality,
        PerceptualHash = hash
    };

    [Fact]
    public void RemoveDuplicates_SingleCandidate_ReturnsSame()
    {
        var c = Candidate(0, FrameType.Periodic, 0xFFFF);
        var result = DuplicateRemover.RemoveDuplicates([c], DefaultSettings());
        Assert.Single(result);
    }

    [Fact]
    public void RemoveDuplicates_IdenticalHash_KeepsHigherQuality()
    {
        // Same hash, very close timestamps → duplicate cluster
        var low = Candidate(1.0, FrameType.Periodic, 0xAAAA, quality: 0.5);
        var high = Candidate(1.2, FrameType.Periodic, 0xAAAA, quality: 0.9);

        var result = DuplicateRemover.RemoveDuplicates([low, high], DefaultSettings());

        Assert.Single(result);
        Assert.Equal(0.9, result[0].QualityScore);
    }

    [Fact]
    public void RemoveDuplicates_ProtectedFramePreserved_EvenIfDuplicate()
    {
        var settings = DefaultSettings();
        // Anchor at t=0 with same hash as a periodic just after
        var anchor = Candidate(0.0, FrameType.ExactFirst, 0xAAAA, quality: 0.5);
        var periodic = Candidate(0.3, FrameType.Periodic, 0xAAAA, quality: 0.9);

        var result = DuplicateRemover.RemoveDuplicates([anchor, periodic], settings);

        // Anchor is protected; periodic should be dropped, not the anchor
        Assert.Contains(result, r => r.Type == FrameType.ExactFirst);
        Assert.DoesNotContain(result, r => r.Type == FrameType.Periodic);
    }

    [Fact]
    public void RemoveDuplicates_DifferentHash_KeepsBoth()
    {
        var a = Candidate(1.0, FrameType.SceneChange, 0x00FF);
        var b = Candidate(1.2, FrameType.SceneChange, 0xFF00); // Hamming 8 bits different

        var result = DuplicateRemover.RemoveDuplicates([a, b], DefaultSettings());

        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void RemoveDuplicates_FarApart_KeepsBothEvenIfSameHash()
    {
        // Same hash but > MinTimeBetweenFrames — NOT a duplicate
        var settings = new ExtractionSettings { MinTimeBetweenFramesSeconds = 1.0, DuplicateSimilarityThreshold = 0.99 };
        var a = Candidate(0.0, FrameType.Periodic, 0xAAAA);
        var b = Candidate(5.0, FrameType.Periodic, 0xAAAA);

        var result = DuplicateRemover.RemoveDuplicates([a, b], settings);

        Assert.Equal(2, result.Count);
    }
}
