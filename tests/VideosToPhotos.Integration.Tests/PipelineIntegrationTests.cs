using VideosToPhotos.Analysis;
using VideosToPhotos.Core;
using VideosToPhotos.Core.Models;
using VideosToPhotos.Video;

namespace VideosToPhotos.Integration.Tests;

[Collection("SampleVideos")]
public class PipelineIntegrationTests : IClassFixture<SampleVideoFixture>
{
    private readonly SampleVideoFixture _fixture;

    public PipelineIntegrationTests(SampleVideoFixture fixture)
    {
        _fixture = fixture;
    }

    private void SkipIfNoFfmpeg()
    {
        if (!_fixture.FfmpegAvailable)
        {
            throw new SkipException("FFmpeg not available — skipping integration test.");
        }
    }

    private static async Task<List<FrameCandidate>> RunPipelineAsync(
        string videoPath,
        ExtractionSettings? settings = null)
    {
        var prober = new VideoProber();
        var grabber = new FrameGrabber();
        var pipeline = new FrameSelectionPipeline(grabber);

        var info = await prober.ProbeAsync(videoPath);
        settings ??= ExtractionPresets.Create(ExtractionPreset.Balanced);
        return await pipeline.SelectFramesAsync(info, settings);
    }

    // ── Static 10-second video ───────────────────────────────────────────────

    [Fact]
    public async Task Static10s_AlwaysHasAnchorFrames()
    {
        SkipIfNoFfmpeg();
        var frames = await RunPipelineAsync(_fixture.Static10s);

        Assert.Contains(frames, f => f.Type == FrameType.ExactFirst);
        Assert.Contains(frames, f => f.Type == FrameType.ExactLast);
        Assert.Contains(frames, f => f.Type == FrameType.Middle);
    }

    [Fact]
    public async Task Static10s_DoesNotExtractExcessiveFrames()
    {
        SkipIfNoFfmpeg();
        var frames = await RunPipelineAsync(_fixture.Static10s);

        // Static video should not have many scene-change frames
        var sceneChanges = frames.Count(f => f.Type == FrameType.SceneChange);
        Assert.True(sceneChanges <= 2, $"Too many scene changes for static video: {sceneChanges}");
    }

    [Fact]
    public async Task Static10s_FramesAreChronological()
    {
        SkipIfNoFfmpeg();
        var frames = await RunPipelineAsync(_fixture.Static10s);

        for (var i = 1; i < frames.Count; i++)
        {
            Assert.True(frames[i].TimestampSeconds >= frames[i - 1].TimestampSeconds,
                $"Frame {i} ({frames[i].TimestampSeconds}s) is before frame {i - 1} ({frames[i - 1].TimestampSeconds}s)");
        }
    }

    [Fact]
    public async Task Static10s_FrameCountRespectsMaxCap()
    {
        SkipIfNoFfmpeg();
        var settings = ExtractionPresets.Create(ExtractionPreset.Minimal); // max 12
        var frames = await RunPipelineAsync(_fixture.Static10s, settings);

        Assert.True(frames.Count <= settings.MaxFramesPerVideo,
            $"Frame count {frames.Count} exceeds max {settings.MaxFramesPerVideo}");
    }

    // ── Short 3-second video ─────────────────────────────────────────────────

    [Fact]
    public async Task Short3s_HasAtLeastThreeAnchorFrames()
    {
        SkipIfNoFfmpeg();
        var frames = await RunPipelineAsync(_fixture.Short3s);

        var anchorCount = frames.Count(f => f.IsProtected);
        Assert.True(anchorCount >= 3, $"Expected >= 3 anchor frames, got {anchorCount}");
    }

    // ── Fade in/out video ────────────────────────────────────────────────────

    [Fact]
    public async Task FadeInOut_AllFramesHaveImageData()
    {
        SkipIfNoFfmpeg();
        var frames = await RunPipelineAsync(_fixture.FadeInOut);

        foreach (var frame in frames)
        {
            Assert.NotNull(frame.ImageData);
            Assert.True(frame.ImageData.Length > 0, $"Frame at {frame.TimestampSeconds}s has no image data");
        }
    }

    [Fact]
    public async Task FadeInOut_QualityScoresAreInRange()
    {
        SkipIfNoFfmpeg();
        var frames = await RunPipelineAsync(_fixture.FadeInOut);

        foreach (var frame in frames)
        {
            Assert.InRange(frame.QualityScore, 0.01, 1.0);
        }
    }

    // ── Hard cuts video ──────────────────────────────────────────────────────

    [Fact]
    public async Task HardCuts_DetectsSceneChanges()
    {
        SkipIfNoFfmpeg();
        var settings = ExtractionPresets.Create(ExtractionPreset.Detailed);
        var frames = await RunPipelineAsync(_fixture.HardCuts, settings);

        // The hard-cuts video has 3 distinct colours — should detect at least 1 scene change
        var sceneChanges = frames.Count(f => f.Type == FrameType.SceneChange);
        Assert.True(sceneChanges >= 1, $"Expected at least 1 scene change, got {sceneChanges}");
    }
}

/// <summary>Minimal skip exception for xUnit v2 compatibility.</summary>
file sealed class SkipException : Exception
{
    public SkipException(string message) : base(message) { }
}

[CollectionDefinition("SampleVideos")]
public class SampleVideoCollection : ICollectionFixture<SampleVideoFixture> { }
