using VideosToPhotos.Core.Models;

namespace VideosToPhotos.Core;

public static class ExtractionPresets
{
    public static ExtractionSettings Create(ExtractionPreset preset) => preset switch
    {
        ExtractionPreset.Minimal => new ExtractionSettings
        {
            Preset = preset,
            MaxFramesPerVideo = 12,
            MinFramesPerVideo = 3,
            MinTimeBetweenFramesSeconds = 1.0,
            PeriodicSamplingIntervalSeconds = 15.0,
            SceneChangeSensitivity = 0.5,
            DuplicateSimilarityThreshold = 0.95,
            FadeDetectionSensitivity = 0.1,
        },
        ExtractionPreset.Detailed => new ExtractionSettings
        {
            Preset = preset,
            MaxFramesPerVideo = 60,
            MinFramesPerVideo = 5,
            MinTimeBetweenFramesSeconds = 0.3,
            PeriodicSamplingIntervalSeconds = 5.0,
            SceneChangeSensitivity = 0.25,
            DuplicateSimilarityThreshold = 0.88,
            FadeDetectionSensitivity = 0.06,
        },
        ExtractionPreset.UiDesignAnalysis => new ExtractionSettings
        {
            Preset = preset,
            MaxFramesPerVideo = 45,
            MinFramesPerVideo = 5,
            MinTimeBetweenFramesSeconds = 0.25,
            PeriodicSamplingIntervalSeconds = 6.0,
            SceneChangeSensitivity = 0.2,
            DuplicateSimilarityThreshold = 0.9,
            FadeDetectionSensitivity = 0.07,
        },
        _ => new ExtractionSettings
        {
            Preset = ExtractionPreset.Balanced,
            MaxFramesPerVideo = 30,
            MinFramesPerVideo = 3,
            MinTimeBetweenFramesSeconds = 0.5,
            PeriodicSamplingIntervalSeconds = 8.0,
            SceneChangeSensitivity = 0.35,
            DuplicateSimilarityThreshold = 0.92,
            FadeDetectionSensitivity = 0.08,
        }
    };

    public static void ApplyPreset(ExtractionSettings settings, ExtractionPreset preset)
    {
        var template = Create(preset);
        settings.Preset = template.Preset;
        settings.MaxFramesPerVideo = template.MaxFramesPerVideo;
        settings.MinFramesPerVideo = template.MinFramesPerVideo;
        settings.MinTimeBetweenFramesSeconds = template.MinTimeBetweenFramesSeconds;
        settings.PeriodicSamplingIntervalSeconds = template.PeriodicSamplingIntervalSeconds;
        settings.SceneChangeSensitivity = template.SceneChangeSensitivity;
        settings.DuplicateSimilarityThreshold = template.DuplicateSimilarityThreshold;
        settings.FadeDetectionSensitivity = template.FadeDetectionSensitivity;
    }
}
