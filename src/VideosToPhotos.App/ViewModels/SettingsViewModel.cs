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
        _maxFrames = _extraction.MaxFramesPerVideo;
        _minTimeBetween = _extraction.MinTimeBetweenFramesSeconds;
        _periodicInterval = _extraction.PeriodicSamplingIntervalSeconds;
        _sceneSensitivity = _extraction.SceneChangeSensitivity;
        _dupThreshold = _extraction.DuplicateSimilarityThreshold;
        _fadeSensitivity = _extraction.FadeDetectionSensitivity;
        _jpegQuality = _extraction.JpegQuality;
        _generateManifest = _extraction.GenerateManifest;
        _generateContactSheets = _extraction.GenerateContactSheets;
        _processSubfolders = _extraction.ProcessSubfoldersRecursively;
        _enableBlurFiltering = _extraction.EnableBlurFiltering;
        _imageFormatIndex = (int)_extraction.ImageFormat;
        _maxConcurrentVideos = _extraction.MaxConcurrentVideos;
        _advancedMode = _extraction.AdvancedMode;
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
        Save();
    }

    // ── Advanced sliders ──────────────────────────────────────────────────────

    [ObservableProperty]
    private int _maxFrames = 30;
    partial void OnMaxFramesChanged(int value) { _extraction.MaxFramesPerVideo = value; Save(); }

    [ObservableProperty]
    private double _minTimeBetween = 0.5;
    partial void OnMinTimeBetweenChanged(double value) { _extraction.MinTimeBetweenFramesSeconds = value; Save(); }

    [ObservableProperty]
    private double _periodicInterval = 8.0;
    partial void OnPeriodicIntervalChanged(double value) { _extraction.PeriodicSamplingIntervalSeconds = value; Save(); }

    [ObservableProperty]
    private double _sceneSensitivity = 0.35;
    partial void OnSceneSensitivityChanged(double value) { _extraction.SceneChangeSensitivity = value; Save(); }

    [ObservableProperty]
    private double _dupThreshold = 0.92;
    partial void OnDupThresholdChanged(double value) { _extraction.DuplicateSimilarityThreshold = value; Save(); }

    [ObservableProperty]
    private double _fadeSensitivity = 0.08;
    partial void OnFadeSensitivityChanged(double value) { _extraction.FadeDetectionSensitivity = value; Save(); }

    [ObservableProperty]
    private int _jpegQuality = 90;
    partial void OnJpegQualityChanged(int value) { _extraction.JpegQuality = value; Save(); }

    [ObservableProperty]
    private bool _generateManifest = true;
    partial void OnGenerateManifestChanged(bool value) { _extraction.GenerateManifest = value; Save(); }

    [ObservableProperty]
    private bool _generateContactSheets = true;
    partial void OnGenerateContactSheetsChanged(bool value) { _extraction.GenerateContactSheets = value; Save(); }

    [ObservableProperty]
    private bool _processSubfolders = true;
    partial void OnProcessSubfoldersChanged(bool value) { _extraction.ProcessSubfoldersRecursively = value; Save(); }

    [ObservableProperty]
    private bool _enableBlurFiltering = true;
    partial void OnEnableBlurFilteringChanged(bool value) { _extraction.EnableBlurFiltering = value; Save(); }

    [ObservableProperty]
    private int _imageFormatIndex = 0; // 0=JPEG 1=PNG 2=WEBP
    partial void OnImageFormatIndexChanged(int value) { _extraction.ImageFormat = (ImageOutputFormat)value; Save(); }

    [ObservableProperty]
    private int _maxConcurrentVideos = Math.Max(1, Environment.ProcessorCount / 2);
    partial void OnMaxConcurrentVideosChanged(int value) { _extraction.MaxConcurrentVideos = value; Save(); }

    // ── Theme ─────────────────────────────────────────────────────────────────

    [ObservableProperty]
    private int _themeIndex = 0;
    partial void OnThemeIndexChanged(int value)
    {
        _appSettings.Theme = (AppThemePreference)value;
        Save();
        if (App.MainAppWindow is { } w)
            App.ApplyTheme(w, _appSettings.Theme);
    }

    // ── Advanced mode toggle ──────────────────────────────────────────────────

    [ObservableProperty]
    private bool _advancedMode;
    partial void OnAdvancedModeChanged(bool value) { _extraction.AdvancedMode = value; Save(); }

    public ExtractionSettings ExtractionSettings => _extraction;

    private void Save() => SettingsStore.Save(_appSettings);

}
