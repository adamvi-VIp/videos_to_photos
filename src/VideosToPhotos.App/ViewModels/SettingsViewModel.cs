using CommunityToolkit.Mvvm.ComponentModel;
using VideosToPhotos.Core;
using VideosToPhotos.Core.Models;
using VideosToPhotos.Core.Settings;

namespace VideosToPhotos.App.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly AppSettings _appSettings;
    private readonly ExtractionSettings _extraction;

    public SettingsViewModel(AppSettings appSettings)
    {
        _appSettings = appSettings;
        _extraction = appSettings.Extraction;
        _selectedPresetIndex = (int)_extraction.Preset;
        _themeIndex = (int)appSettings.Theme;
    }

    // ── Preset ───────────────────────────────────────────────────────────────

    [ObservableProperty]
    private int _selectedPresetIndex;

    partial void OnSelectedPresetIndexChanged(int value)
    {
        var preset = (ExtractionPreset)value;
        ExtractionPresets.ApplyPreset(_extraction, preset);
        // Sync sliders
        MaxFrames = _extraction.MaxFramesPerVideo;
        MinTimeBetween = _extraction.MinTimeBetweenFramesSeconds;
        PeriodicInterval = _extraction.PeriodicSamplingIntervalSeconds;
        SceneSensitivity = _extraction.SceneChangeSensitivity;
        DupThreshold = _extraction.DuplicateSimilarityThreshold;
        FadeSensitivity = _extraction.FadeDetectionSensitivity;
        JpegQuality = _extraction.JpegQuality;
    }

    // ── Advanced sliders ──────────────────────────────────────────────────────

    [ObservableProperty]
    private int _maxFrames = 30;
    partial void OnMaxFramesChanged(int v) { _extraction.MaxFramesPerVideo = v; Save(); }

    [ObservableProperty]
    private double _minTimeBetween = 0.5;
    partial void OnMinTimeBetweenChanged(double v) { _extraction.MinTimeBetweenFramesSeconds = v; Save(); }

    [ObservableProperty]
    private double _periodicInterval = 8.0;
    partial void OnPeriodicIntervalChanged(double v) { _extraction.PeriodicSamplingIntervalSeconds = v; Save(); }

    [ObservableProperty]
    private double _sceneSensitivity = 0.35;
    partial void OnSceneSensitivityChanged(double v) { _extraction.SceneChangeSensitivity = v; Save(); }

    [ObservableProperty]
    private double _dupThreshold = 0.92;
    partial void OnDupThresholdChanged(double v) { _extraction.DuplicateSimilarityThreshold = v; Save(); }

    [ObservableProperty]
    private double _fadeSensitivity = 0.08;
    partial void OnFadeSensitivityChanged(double v) { _extraction.FadeDetectionSensitivity = v; Save(); }

    [ObservableProperty]
    private int _jpegQuality = 90;
    partial void OnJpegQualityChanged(int v) { _extraction.JpegQuality = v; Save(); }

    [ObservableProperty]
    private bool _generateManifest = true;
    partial void OnGenerateManifestChanged(bool v) { _extraction.GenerateManifest = v; Save(); }

    [ObservableProperty]
    private bool _generateContactSheets = true;
    partial void OnGenerateContactSheetsChanged(bool v) { _extraction.GenerateContactSheets = v; Save(); }

    [ObservableProperty]
    private bool _processSubfolders = true;
    partial void OnProcessSubfoldersChanged(bool v) { _extraction.ProcessSubfoldersRecursively = v; Save(); }

    [ObservableProperty]
    private bool _enableBlurFiltering = true;
    partial void OnEnableBlurFilteringChanged(bool v) { _extraction.EnableBlurFiltering = v; Save(); }

    [ObservableProperty]
    private int _imageFormatIndex = 0; // 0=JPEG 1=PNG 2=WEBP
    partial void OnImageFormatIndexChanged(int v) { _extraction.ImageFormat = (ImageOutputFormat)v; Save(); }

    [ObservableProperty]
    private int _maxConcurrentVideos = Math.Max(1, Environment.ProcessorCount / 2);
    partial void OnMaxConcurrentVideosChanged(int v) { _extraction.MaxConcurrentVideos = v; Save(); }

    // ── Theme ─────────────────────────────────────────────────────────────────

    [ObservableProperty]
    private int _themeIndex = 0;
    partial void OnThemeIndexChanged(int v)
    {
        _appSettings.Theme = (AppThemePreference)v;
        Save();
        if (App.MainAppWindow is { } w)
            App.ApplyTheme(w, _appSettings.Theme);
    }

    // ── Advanced mode toggle ──────────────────────────────────────────────────

    [ObservableProperty]
    private bool _advancedMode;

    public ExtractionSettings ExtractionSettings => _extraction;

    private void Save() => SettingsStore.Save(_appSettings);

    public void SyncFromSettings()
    {
        MaxFrames = _extraction.MaxFramesPerVideo;
        MinTimeBetween = _extraction.MinTimeBetweenFramesSeconds;
        PeriodicInterval = _extraction.PeriodicSamplingIntervalSeconds;
        SceneSensitivity = _extraction.SceneChangeSensitivity;
        DupThreshold = _extraction.DuplicateSimilarityThreshold;
        FadeSensitivity = _extraction.FadeDetectionSensitivity;
        JpegQuality = _extraction.JpegQuality;
        GenerateManifest = _extraction.GenerateManifest;
        GenerateContactSheets = _extraction.GenerateContactSheets;
        ProcessSubfolders = _extraction.ProcessSubfoldersRecursively;
        EnableBlurFiltering = _extraction.EnableBlurFiltering;
        ImageFormatIndex = (int)_extraction.ImageFormat;
        MaxConcurrentVideos = _extraction.MaxConcurrentVideos;
    }
}
