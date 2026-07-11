using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using VideosToPhotos.App.ViewModels;
using VideosToPhotos.Core.Models;
using VideosToPhotos.Core.Settings;

namespace VideosToPhotos.App;

public partial class App : Application
{
    public static MainViewModel MainViewModel { get; private set; } = null!;
    public static AppSettings AppSettings { get; private set; } = null!;
    private static Window? _window;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        AppSettings = SettingsStore.Load();

        using var loggerFactory = LoggerFactory.Create(b => b.AddDebug().SetMinimumLevel(LogLevel.Debug));
        MainViewModel = new MainViewModel(
            loggerFactory.CreateLogger<MainViewModel>(),
            AppSettings);

        _window = new MainWindow();
        ApplyTheme(_window, AppSettings.Theme);
        _window.Activate();
    }

    public static void ApplyTheme(Window window, AppThemePreference preference)
    {
        if (window.Content is FrameworkElement root)
        {
            root.RequestedTheme = preference switch
            {
                AppThemePreference.Light => ElementTheme.Light,
                AppThemePreference.Dark => ElementTheme.Dark,
                _ => ElementTheme.Default
            };
        }
    }

    public static Window? MainAppWindow => _window;
}
