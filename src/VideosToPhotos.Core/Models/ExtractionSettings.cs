namespace VideosToPhotos.Core.Models;

public enum ImageOutputFormat
{
    Jpeg,
    Png,
    Webp
}

public enum AppThemePreference
{
    Default,
    Light,
    Dark
}

public sealed class ExtractionSettings
{
    public ExtractionPreset Preset { get; set; } = ExtractionPreset.Balanced;
    public int MaxFramesPerVideo { get; set; } = 30;
    public int MinFramesPerVideo { get; set; } = 3;
    public double MinTimeBetweenFramesSeconds { get; set; } = 0.5;
    public double PeriodicSamplingIntervalSeconds { get; set; } = 8.0;
    public double SceneChangeSensitivity { get; set; } = 0.35;
    public double DuplicateSimilarityThreshold { get; set; } = 0.92;
    public double FadeDetectionSensitivity { get; set; } = 0.08;
    public bool EnableBlurFiltering { get; set; } = true;
    public ImageOutputFormat ImageFormat { get; set; } = ImageOutputFormat.Jpeg;
    public int JpegQuality { get; set; } = 90;
    public int MaxOutputWidth { get; set; } = 1920;
    public int MaxOutputHeight { get; set; } = 1080;
    public bool GenerateContactSheets { get; set; } = true;
    public bool GenerateManifest { get; set; } = true;
    public bool ProcessSubfoldersRecursively { get; set; } = true;
    public bool PreserveFolderStructure { get; set; } = false;
    public int MaxConcurrentVideos { get; set; } = Math.Max(1, Environment.ProcessorCount / 2);
    public bool AdvancedMode { get; set; }
}

public sealed class AppSettings
{
    public string? LastInputFolder { get; set; }
    public string? LastOutputFolder { get; set; }
    public AppThemePreference Theme { get; set; } = AppThemePreference.Default;
    public ExtractionSettings Extraction { get; set; } = ExtractionPresets.Create(ExtractionPreset.Balanced);
    public double WindowWidth { get; set; } = 1280;
    public double WindowHeight { get; set; } = 800;
}
